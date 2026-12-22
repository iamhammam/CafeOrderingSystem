using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using CafeOrdering.Api.Endpoints;
using CafeOrdering.Api.Hubs;
using CafeOrdering.Api.Infrastructure;
using CafeOrdering.Application.Abstractions;
using CafeOrdering.Application.Analytics;
using CafeOrdering.Application.Management;
using CafeOrdering.Application.Orders;
using CafeOrdering.Application.Payments;
using CafeOrdering.Application.Pricing;
using CafeOrdering.Domain.Billing;
using CafeOrdering.Application.Security;
using CafeOrdering.Application.Sessions;
using CafeOrdering.Infrastructure.Payments;
using CafeOrdering.Infrastructure.Persistence;
using CafeOrdering.Infrastructure.Security;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.UseUrls("http://192.168.100.86:5080;http://localhost:5080");
var config = builder.Configuration;
var env = builder.Environment;

// ------------------------------------------------------------------ configuration (secrets come from env vars / secret store)
T Bind<T>(string section) where T : new() => config.GetSection(section).Get<T>() ?? new T();

var jwt = Bind<JwtOptions>("Jwt");
var security = Bind<SecurityOptions>("Security");
var rate = Bind<RateLimitOptions>("RateLimiting");
var cliq = Bind<CliQOptions>("CliQ");
var payments = Bind<PaymentOptions>("Payments");
var seed = Bind<SeedOptions>("Seed");
var bootstrap = Bind<BootstrapOptions>("Bootstrap");
var cors = Bind<CorsOptionsSection>("Cors");
var forwarded = Bind<ForwardedHeadersSection>("ForwardedHeaders");
var appOptions = Bind<AppOptions>("App");
var pricing = config.GetSection("Pricing").Get<PricingOptions>() ?? new PricingOptions();

var relaxed = env.IsDevelopment() || env.EnvironmentName == "Testing";
if (jwt.Key.Length < 32) throw new InvalidOperationException("Jwt:Key must be at least 32 characters (set the Jwt__Key environment variable).");
if (!relaxed && (jwt.Key.Contains("DEV-ONLY") || payments.WebhookSecret.Contains("DEV-ONLY")))
    throw new InvalidOperationException("Development secrets must not be used outside Development. Configure Jwt__Key and Payments__WebhookSecret.");
if (!Uri.TryCreate(appOptions.PublicBaseUrl, UriKind.Absolute, out var publicUri) || (publicUri.Scheme != "http" && publicUri.Scheme != "https"))
    throw new InvalidOperationException("App:PublicBaseUrl must be an absolute http(s) URL (it is printed inside the table QR codes).");
if (!relaxed && publicUri.Scheme != "https")
    throw new InvalidOperationException("App:PublicBaseUrl must use https outside Development.");
if (payments.WebhookSecret.Length < 32)
    throw new InvalidOperationException("Payments:WebhookSecret must be at least 32 characters (set the Payments__WebhookSecret environment variable).");
if (env.IsProduction() && (seed.Enabled || payments.EnableSimulator))
    throw new InvalidOperationException("Seed:Enabled and Payments:EnableSimulator must be false in Production.");

// ------------------------------------------------------------------ logging: structured JSON with correlation id scope
builder.Logging.ClearProviders();
builder.Logging.AddJsonConsole(o =>
{
    o.IncludeScopes = true;
    o.UseUtcTimestamp = true;
    o.TimestampFormat = "O";
});

builder.WebHost.ConfigureKestrel(o =>
{
    o.AddServerHeader = false;
    o.Limits.MaxRequestBodySize = 10 * 1024 * 1024; // 10 MB to allow photo uploads
});

// ------------------------------------------------------------------ services
builder.Services.AddSingleton(jwt);
builder.Services.AddSingleton(appOptions);
builder.Services.AddSingleton(rate);
builder.Services.AddSingleton(cliq);
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<JwtTokenService>();

builder.Services.AddDbContext<CafeDbContext>(o => o.UseSqlite(config.GetConnectionString("Default") ?? "Data Source=cafe.db"));
builder.Services.AddScoped<ITableRepository, TableRepository>();
builder.Services.AddScoped<IMenuRepository, MenuRepository>();
builder.Services.AddScoped<IUserRepository, UserRepository>();
builder.Services.AddScoped<IUnitOfWork>(sp => sp.GetRequiredService<CafeDbContext>());
builder.Services.AddScoped<TableSessionService>();
builder.Services.AddScoped<OrderWorkflowService>();
builder.Services.AddScoped<IAuditTrail>(sp => sp.GetRequiredService<CafeDbContext>());
builder.Services.AddScoped<MenuAdminService>();
builder.Services.AddScoped<TableAdminService>();
builder.Services.AddScoped<IUserAdminService, UserAdminService>();
builder.Services.AddScoped<AnalyticsService>();
builder.Services.AddSingleton(CafeTimeZone.Resolve(appOptions.TimeZone));

builder.Services.AddSingleton<ITokenGenerator, SecureTokenGenerator>();
builder.Services.AddSingleton<IPricingCalculator>(new PricingEngine(pricing));
builder.Services.AddSingleton<IPasswordHasher>(new Pbkdf2PasswordHasher(security.Pbkdf2Iterations));
builder.Services.AddSingleton(new AuthenticatorOptions
{
    MaxFailedAttempts = security.LoginMaxFailedAttempts,
    Lockout = TimeSpan.FromMinutes(security.LoginLockoutMinutes)
});
builder.Services.AddScoped<IAuthenticator, Authenticator>();

// Card gateway: the signed fake for dev/test. Production: register an adapter implementing IPaymentGateway here.
builder.Services.AddSingleton(sp => new FakeVisaGateway(
    new FakeVisaGatewayOptions { WebhookSecret = payments.WebhookSecret, CheckoutBaseUrl = payments.CheckoutBaseUrl },
    sp.GetRequiredService<TimeProvider>()));
builder.Services.AddSingleton<IPaymentGateway>(sp => sp.GetRequiredService<FakeVisaGateway>());
builder.Services.AddScoped<IVisaPaymentService, VisaPaymentService>();

builder.Services.AddSingleton<IDomainEventDispatcher, SignalRDomainEventDispatcher>();
builder.Services.AddSignalR().AddJsonProtocol(o => o.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter()));

builder.Services.ConfigureHttpJsonOptions(o =>
{
    o.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
    o.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
});
builder.Services.AddExceptionHandler<ApiExceptionHandler>();
builder.Services.AddProblemDetails(o => o.CustomizeProblemDetails = c =>
{
    c.ProblemDetails.Extensions["correlationId"] = c.HttpContext.TraceIdentifier;
    if (c.ProblemDetails.Status == StatusCodes.Status400BadRequest && !c.ProblemDetails.Extensions.ContainsKey("code"))
        c.ProblemDetails.Extensions["code"] = "bad_request";
});

builder.Services.Configure<ForwardedHeadersOptions>(o =>
{
    o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    foreach (var proxy in forwarded.KnownProxies)
        if (IPAddress.TryParse(proxy, out var ip)) o.KnownProxies.Add(ip);
});

if (cors.Origins.Length > 0)
{
    // Bearer tokens live in memory/headers (no cookies), so CSRF does not apply; CORS only allows our own front-ends.
    builder.Services.AddCors(o => o.AddPolicy("spa", p =>
        p.WithOrigins(cors.Origins).AllowAnyHeader().AllowAnyMethod().AllowCredentials()));
}

// ------------------------------------------------------------------ authentication / authorization (JWT + roles)
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(o =>
{
    o.MapInboundClaims = false;
    o.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuer = true,
        ValidIssuer = jwt.Issuer,
        ValidateAudience = true,
        ValidAudience = jwt.Audience,
        ValidateLifetime = true,
        ValidateIssuerSigningKey = true,
        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.Key)),
        ValidAlgorithms = new[] { SecurityAlgorithms.HmacSha256 },
        ClockSkew = TimeSpan.FromSeconds(30),
        NameClaimType = "name",
        RoleClaimType = "role"
    };
    o.Events = new JwtBearerEvents
    {
        // SignalR (WebSockets/SSE) can not send an Authorization header: accept ?access_token= on hub URLs only.
        OnMessageReceived = ctx =>
        {
            var token = ctx.Request.Query["access_token"];
            if (!string.IsNullOrEmpty(token) && ctx.HttpContext.Request.Path.StartsWithSegments("/hubs"))
                ctx.Token = token;
            return Task.CompletedTask;
        },
        // Deactivation and role changes take effect immediately, not when the token expires.
        OnTokenValidated = async ctx =>
        {
            var sub = ctx.Principal?.FindFirst("sub")?.Value;
            var role = ctx.Principal?.FindFirst("role")?.Value;
            if (!Guid.TryParse(sub, out var userId)) { ctx.Fail("Invalid token."); return; }

            var db = ctx.HttpContext.RequestServices.GetRequiredService<CafeDbContext>();
            var user = await db.Users.AsNoTracking().Where(u => u.Id == userId)
                .Select(u => new { u.IsActive, u.Role }).FirstOrDefaultAsync();
            if (user is null || !user.IsActive || user.Role.ToString() != role)
                ctx.Fail("The account is no longer active or its role changed.");
        }
    };
});
builder.Services.AddAuthorizationBuilder()
    .AddPolicy("KitchenView", p => p.RequireRole("Barista", "Staff", "Manager"))
    .AddPolicy("Prepare", p => p.RequireRole("Barista", "Manager"))
    .AddPolicy("Floor", p => p.RequireRole("Staff", "Manager"))
    .AddPolicy("ManagerOnly", p => p.RequireRole("Manager"));

// ------------------------------------------------------------------ rate limiting (per client IP, fixed windows)
static string ClientKey(HttpContext ctx) => ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown";

builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.OnRejected = async (context, ct) =>
    {
        var http = context.HttpContext;
        if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
            http.Response.Headers.RetryAfter = ((int)Math.Ceiling(retryAfter.TotalSeconds)).ToString();
        http.Response.StatusCode = StatusCodes.Status429TooManyRequests;
        await http.Response.WriteAsJsonAsync(
            Problems.Build(http, 429, "rate_limited", "Too many requests. Please slow down."),
            options: null, contentType: "application/problem+json", cancellationToken: ct);
    };

    void Policy(string name, int permits, Func<HttpContext, string>? suffix = null) =>
        o.AddPolicy(name, ctx => RateLimitPartition.GetFixedWindowLimiter(
            ClientKey(ctx) + (suffix is null ? string.Empty : ":" + suffix(ctx)),
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = permits,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true
            }));

    Policy("login", rate.LoginPerMinute);
    Policy("scan", rate.ScanPerMinute);
    Policy("join", rate.JoinPerMinute, ctx => ctx.Request.RouteValues["code"]?.ToString() ?? string.Empty); // brute-force guard for the PIN
    Policy("public", rate.PublicPerMinute);
    Policy("webhook", rate.WebhookPerMinute);
});

// ------------------------------------------------------------------ pipeline
var app = builder.Build();

app.UseForwardedHeaders();

// Correlation id: accepted from the caller when well-formed, otherwise generated; echoed back and added to every log line.
app.Use(async (ctx, next) =>
{
    var incoming = ctx.Request.Headers["X-Correlation-Id"].ToString();
    var valid = incoming.Length is >= 8 and <= 64 && incoming.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');
    var id = valid ? incoming : Guid.NewGuid().ToString("N");
    ctx.TraceIdentifier = id;
    // Set when the response starts: UseExceptionHandler clears headers, and 401/403 are produced late in the pipeline.
    ctx.Response.OnStarting(() =>
    {
        ctx.Response.Headers["X-Correlation-Id"] = id;
        return Task.CompletedTask;
    });

    var logger = ctx.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("Request");
    using (logger.BeginScope(new Dictionary<string, object> { ["CorrelationId"] = id }))
        await next();
});

app.Use(async (ctx, next) =>
{
    ctx.Response.OnStarting(() =>
    {
        var h = ctx.Response.Headers;
        h["X-Content-Type-Options"] = "nosniff";
        h["X-Frame-Options"] = "DENY";
        h["Referrer-Policy"] = "no-referrer";
        var path = ctx.Request.Path;
        var isApi = path.StartsWithSegments("/api") || path.StartsWithSegments("/hubs") || path.StartsWithSegments("/health");
        h["Content-Security-Policy"] = isApi
            ? "default-src 'none'; frame-ancestors 'none'"
            : "default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data:; connect-src 'self' ws: wss:; frame-ancestors 'none'; base-uri 'self'; form-action 'self'";
        h["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
        if (!h.ContainsKey("Cache-Control")) h["Cache-Control"] = "no-store";
        return Task.CompletedTask;
    });
    await next();
});

app.UseExceptionHandler();

// Model-binding failures (e.g. an unknown enum value) can end as an empty 400: give them the standard problem body.
app.Use(async (ctx, next) =>
{
    await next();
    if (ctx.Response.StatusCode == StatusCodes.Status400BadRequest && !ctx.Response.HasStarted
        && ctx.Response.ContentLength is null && string.IsNullOrEmpty(ctx.Response.ContentType))
    {
        await ctx.Response.WriteAsJsonAsync(
            Problems.Build(ctx, 400, "bad_request", "The request is malformed."),
            options: null, contentType: "application/problem+json", cancellationToken: ctx.RequestAborted);
    }
});

// The React app (built into wwwroot) is served by the API itself in production: one origin, no CORS needed.
// Static files (including uploaded menu photos in wwwroot/uploads) should be served unconditionally.
app.UseDefaultFiles();
app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = ctx =>
    {
        if (ctx.Context.Request.Path.StartsWithSegments("/assets"))
            ctx.Context.Response.Headers["Cache-Control"] = "public,max-age=31536000,immutable"; // hashed file names
    }
});
if (!env.IsDevelopment() && env.EnvironmentName != "Testing") app.UseHsts();
if (cors.Origins.Length > 0) app.UseCors("spa");
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

AuthEndpoints.Map(app);
PublicEndpoints.Map(app);
StaffEndpoints.Map(app);
ManagerEndpoints.Map(app);
WebhookEndpoints.Map(app, payments.EnableSimulator);
app.MapHub<CafeHub>("/hubs/cafe");
// Client-side routes (/t/{code}, /staff/login, ...) fall back to index.html; unknown API paths stay 404.
app.MapFallback(async ctx =>
{
    if (ctx.Request.Path.StartsWithSegments("/api") || ctx.Request.Path.StartsWithSegments("/hubs"))
    {
        ctx.Response.StatusCode = StatusCodes.Status404NotFound;
        return;
    }
    if (!string.IsNullOrEmpty(env.WebRootPath) && File.Exists(Path.Combine(env.WebRootPath, "index.html")))
    {
        ctx.Response.ContentType = "text/html; charset=utf-8";
        await ctx.Response.SendFileAsync(Path.Combine(env.WebRootPath, "index.html"));
    }
    else
    {
        ctx.Response.StatusCode = StatusCodes.Status404NotFound;
    }
});
app.MapGet("/health", () => Results.Ok(new { status = "ok" })).AllowAnonymous();

// ------------------------------------------------------------------ database
using (var scope = app.Services.CreateScope())
{
    var sp = scope.ServiceProvider;
    var db = sp.GetRequiredService<CafeDbContext>();
    if (config.GetValue("Database:AutoMigrate", true)) await DbInitializer.MigrateAsync(db);

    var hasher = sp.GetRequiredService<IPasswordHasher>();
    var clock = sp.GetRequiredService<TimeProvider>();
    if (seed.Enabled)
        await DbInitializer.SeedDemoDataAsync(db, sp.GetRequiredService<ITokenGenerator>(), clock, hasher, seed.DemoPassword);
    if (!string.IsNullOrWhiteSpace(bootstrap.ManagerUsername) && !string.IsNullOrEmpty(bootstrap.ManagerPassword))
        await DbInitializer.EnsureBootstrapManagerAsync(db, hasher, clock, bootstrap.ManagerUsername, bootstrap.ManagerPassword);

    if (seed.Enabled && env.IsDevelopment())
    {
        var seedLog = sp.GetRequiredService<ILoggerFactory>().CreateLogger("Seed");
        var demo = await db.Tables.AsNoTracking().OrderBy(t => t.TableNumber).Take(3)
            .Select(t => new { t.TableNumber, t.TableCode }).ToListAsync();
        foreach (var t in demo)
            seedLog.LogInformation("Demo table {Number}: {Url}", t.TableNumber, $"{appOptions.PublicBaseUrl.TrimEnd('/')}/t/{t.TableCode}");
    }
}

app.Run();

public partial class Program { }
