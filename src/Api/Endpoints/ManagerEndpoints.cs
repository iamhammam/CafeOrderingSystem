using System.Security.Claims;
using CafeOrdering.Api.Infrastructure;
using CafeOrdering.Api.Queries;
using CafeOrdering.Application.Analytics;
using CafeOrdering.Application.Management;
using CafeOrdering.Domain.Audit;
using CafeOrdering.Domain.Enums;
using CafeOrdering.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CafeOrdering.Api.Endpoints;

public sealed record QrTableDto(Guid Id, int TableNumber, string Zone, string TableCode, string QrUrl);
public sealed record AnalyticsResponse(string From, string To, string TimeZone, int ServiceDelayThresholdMinutes, AnalyticsReport Report);

public sealed record CreateMenuItemRequest(string? Name, string? Category, decimal Price, int PrepTimeMinutes);
public sealed record PriceRequest(decimal Price);
public sealed record AvailabilityRequest(bool IsAvailable);
public sealed record ChangeNameRequest(string? Name);
public sealed record ChangeDiscountRequest(decimal DiscountPercent);
public sealed record PhotoUploadResponse(Guid ItemId, string ImageUrl);
public sealed record CreateTableRequest(string? Zone, int? Number);
public sealed record AssignStaffRequest(Guid? StaffId);
public sealed record CreateUserRequest(string? Name, UserRole Role, string? Username, string? Password);
public sealed record RoleRequest(UserRole Role);
public sealed record ActiveRequest(bool IsActive);
public sealed record PasswordRequest(string? Password);

public static class ManagerEndpoints
{
    public const int MaxRangeDays = 93;

    public static void Map(IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/manager").WithTags("Manager").RequireAuthorization("ManagerOnly");

        // ------------------------------------------------------------ QR codes
        // QR codes encode only the permanent table URL (/t/{tableCode}) without a PIN.
        // The PIN rotates internally on each reset; a stale QR with an old PIN is rejected by the backend.
        group.MapGet("/tables/qr", async (CafeDbContext db, AppOptions options, CancellationToken ct) =>
        {
            var baseUrl = options.PublicBaseUrl.TrimEnd('/');
            var rows = await db.Tables.AsNoTracking()
                .OrderBy(t => t.TableNumber)
                .Select(t => new { t.Id, t.TableNumber, t.Zone, t.TableCode })
                .ToListAsync(ct);
            return Results.Ok(rows.Select(r => new QrTableDto(r.Id, r.TableNumber, r.Zone, r.TableCode, $"{baseUrl}/t/{r.TableCode}")).ToList());
        });

        // ------------------------------------------------------------ analytics
        group.MapGet("/analytics", async (
            HttpContext http, [FromQuery(Name = "from")] DateOnly? fromDate, [FromQuery(Name = "to")] DateOnly? toDate, Guid? staffId, PaymentMethod? method, PaymentStatus? paymentStatus,
            OrderStatus? orderStatus, AnalyticsService analytics, AppOptions options, TimeZoneInfo zone, TimeProvider clock, CancellationToken ct) =>
        {
            var today = DateRange.LocalDate(clock.GetUtcNow(), zone);
            var fromDay = fromDate ?? today;
            var toDay = toDate ?? fromDay;
            if (toDay < fromDay) return Problems.Result(http, 400, "validation_failed", "'to' must not be before 'from'.");
            if (toDay.DayNumber - fromDay.DayNumber >= MaxRangeDays)
                return Problems.Result(http, 400, "validation_failed", $"The range can be at most {MaxRangeDays} days.");

            var (fromUtc, toUtc) = DateRange.FromLocalDates(fromDay, toDay, zone);
            var report = await analytics.GetReportAsync(
                new AnalyticsFilter(fromUtc, toUtc, staffId, method, paymentStatus, orderStatus),
                zone, TimeSpan.FromMinutes(options.ServiceDelayThresholdMinutes), ct);
            return Results.Ok(new AnalyticsResponse(fromDay.ToString("yyyy-MM-dd"), toDay.ToString("yyyy-MM-dd"), zone.Id,
                options.ServiceDelayThresholdMinutes, report));
        });

        // ------------------------------------------------------------ audit log
        group.MapGet("/audit", async (
            HttpContext http, [FromQuery(Name = "from")] DateOnly? fromDate, [FromQuery(Name = "to")] DateOnly? toDate, Guid? actorId, string? action, string? entityType, int? page, int? pageSize,
            CafeDbContext db, TimeZoneInfo zone, TimeProvider clock, CancellationToken ct) =>
        {
            DateTimeOffset? fromUtc = null, toUtc = null;
            if (fromDate is not null) fromUtc = DateRange.FromLocalDates(fromDate.Value, fromDate.Value, zone).FromUtc;
            if (toDate is not null) toUtc = DateRange.FromLocalDates(toDate.Value, toDate.Value, zone).ToUtc;
            if (fromUtc is not null && toUtc is not null && toUtc < fromUtc)
                return Problems.Result(http, 400, "validation_failed", "'to' must not be before 'from'.");

            return Results.Ok(await ReadModels.AuditAsync(db, fromUtc, toUtc, actorId, action, entityType, page ?? 1, pageSize ?? 25, ct));
        });

        group.MapGet("/audit/actions", () => Results.Ok(KnownAuditActions));

        // ------------------------------------------------------------ menu
        group.MapGet("/menu", async (CafeDbContext db, CancellationToken ct) => Results.Ok(await ReadModels.MenuAsync(db, ct)));

        group.MapPost("/menu", async (CreateMenuItemRequest body, ClaimsPrincipal user, MenuAdminService svc, CancellationToken ct) =>
        {
            var id = await svc.CreateAsync(user.UserId(), body.Name ?? string.Empty, body.Category ?? string.Empty, body.Price, body.PrepTimeMinutes, ct);
            return Results.Ok(new { id });
        });

        group.MapPost("/menu/{id:guid}/price", async (Guid id, PriceRequest body, ClaimsPrincipal user, MenuAdminService svc, CancellationToken ct) =>
        {
            await svc.ChangePriceAsync(user.UserId(), id, body.Price, ct);
            return Results.NoContent();
        });

        group.MapPost("/menu/{id:guid}/availability", async (Guid id, AvailabilityRequest body, ClaimsPrincipal user, MenuAdminService svc, CancellationToken ct) =>
        {
            await svc.SetAvailabilityAsync(user.UserId(), id, body.IsAvailable, ct);
            return Results.NoContent();
        });

        group.MapPost("/menu/{id:guid}/name", async (Guid id, ChangeNameRequest body, ClaimsPrincipal user, MenuAdminService svc, HttpContext http, CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(body.Name)) return Results.BadRequest(Problems.Build(http, 400, "validation_failed", "Name is required."));
            await svc.ChangeNameAsync(user.UserId(), id, body.Name!, ct);
            return Results.NoContent();
        });

        group.MapPost("/menu/{id:guid}/discount", async (Guid id, ChangeDiscountRequest body, ClaimsPrincipal user, MenuAdminService svc, HttpContext http, CancellationToken ct) =>
        {
            if (body.DiscountPercent < 0 || body.DiscountPercent > 100)
                return Results.BadRequest(Problems.Build(http, 400, "validation_failed", "Discount percent must be between 0 and 100."));
            await svc.ChangeDiscountAsync(user.UserId(), id, body.DiscountPercent, ct);
            return Results.NoContent();
        });

        group.MapPost("/menu/{id:guid}/photo", async (Guid id, ClaimsPrincipal user, MenuAdminService svc, IWebHostEnvironment env, AppOptions options, HttpRequest request, HttpContext http, CancellationToken ct) =>
        {
            if (!request.HasFormContentType) return Results.BadRequest(Problems.Build(http, 400, "validation_failed", "Expected multipart/form-data."));
            var form = await request.ReadFormAsync(ct);
            var file = form.Files.GetFile("photo");
            if (file is null || file.Length == 0)
                return Results.BadRequest(Problems.Build(http, 400, "validation_failed", "No photo file provided."));

            var uploadsDir = Path.Combine(env.WebRootPath ?? Path.Combine(Directory.GetCurrentDirectory(), "wwwroot"), "uploads", "menu");
            Directory.CreateDirectory(uploadsDir);
            var fileName = $"{id:N}-{Path.GetRandomFileName()}{Path.GetExtension(file.FileName)}";
            var filePath = Path.Combine(uploadsDir, fileName);
            await using var fs = new FileStream(filePath, FileMode.Create);
            await file.CopyToAsync(fs, ct);

            var baseUrl = options.PublicBaseUrl.TrimEnd('/');
            var imageUrl = $"{baseUrl}/uploads/menu/{fileName}";
            await svc.UploadPhotoAsync(user.UserId(), id, imageUrl, ct);
            return Results.Ok(new PhotoUploadResponse(id, imageUrl));
        });

        // ------------------------------------------------------------ tables
        group.MapGet("/tables", async (CafeDbContext db, CancellationToken ct) => Results.Ok(await ReadModels.AdminTablesAsync(db, ct)));

        group.MapPost("/tables", async (CreateTableRequest body, ClaimsPrincipal user, TableAdminService svc, CancellationToken ct) =>
            Results.Ok(await svc.CreateAsync(user.UserId(), body.Zone ?? string.Empty, body.Number, ct)));

        group.MapPost("/tables/{id:guid}/assign-staff", async (Guid id, AssignStaffRequest body, ClaimsPrincipal user, TableAdminService svc, CancellationToken ct) =>
        {
            await svc.AssignStaffAsync(user.UserId(), id, body.StaffId, ct);
            return Results.NoContent();
        });

        group.MapDelete("/tables/{id:guid}", async (Guid id, ClaimsPrincipal user, TableAdminService svc, CancellationToken ct) =>
        {
            await svc.DeleteAsync(user.UserId(), id, ct);
            return Results.NoContent();
        });

        group.MapPost("/tables/{id:guid}/disable", async (Guid id, ClaimsPrincipal user, TableAdminService svc, CancellationToken ct) =>
        {
            await svc.DisableAsync(user.UserId(), id, ct);
            return Results.NoContent();
        });

        group.MapPost("/tables/{id:guid}/enable", async (Guid id, ClaimsPrincipal user, TableAdminService svc, CancellationToken ct) =>
        {
            await svc.EnableAsync(user.UserId(), id, ct);
            return Results.NoContent();
        });

        group.MapPost("/tables/{id:guid}/force-stop", async (Guid id, ClaimsPrincipal user, TableAdminService svc, CancellationToken ct) =>
        {
            await svc.ForceStopSessionAsync(user.UserId(), id, ct);
            return Results.NoContent();
        });

        // ------------------------------------------------------------ users
        group.MapGet("/users", async (CafeDbContext db, CancellationToken ct) => Results.Ok(await ReadModels.UsersAsync(db, ct)));

        group.MapPost("/users", async (CreateUserRequest body, ClaimsPrincipal user, IUserAdminService svc, CancellationToken ct) =>
            Results.Ok(await svc.CreateAsync(user.UserId(), body.Name ?? string.Empty, body.Role, body.Username ?? string.Empty, body.Password ?? string.Empty, ct)));

        group.MapPost("/users/{id:guid}/role", async (Guid id, RoleRequest body, ClaimsPrincipal user, IUserAdminService svc, CancellationToken ct) =>
        {
            await svc.ChangeRoleAsync(user.UserId(), id, body.Role, ct);
            return Results.NoContent();
        });

        group.MapPost("/users/{id:guid}/active", async (Guid id, ActiveRequest body, ClaimsPrincipal user, IUserAdminService svc, CancellationToken ct) =>
        {
            await svc.SetActiveAsync(user.UserId(), id, body.IsActive, ct);
            return Results.NoContent();
        });

        group.MapPost("/users/{id:guid}/password", async (Guid id, PasswordRequest body, ClaimsPrincipal user, IUserAdminService svc, CancellationToken ct) =>
        {
            await svc.ResetPasswordAsync(user.UserId(), id, body.Password ?? string.Empty, ct);
            return Results.NoContent();
        });
    }

    private static readonly string[] KnownAuditActions = typeof(AuditActions)
        .GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)
        .Where(f => f.IsLiteral && f.FieldType == typeof(string))
        .Select(f => (string)f.GetRawConstantValue()!)
        .OrderBy(a => a, StringComparer.Ordinal)
        .ToArray();
}
