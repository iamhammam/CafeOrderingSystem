using CafeOrdering.Application.Common;
using CafeOrdering.Application.Payments;
using CafeOrdering.Domain.Common;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.EntityFrameworkCore;

namespace CafeOrdering.Api.Infrastructure;

/// <summary>One place that turns exceptions into RFC 7807 problem responses. Unexpected errors never leak details.</summary>
public sealed class ApiExceptionHandler : IExceptionHandler
{
    private readonly ILogger<ApiExceptionHandler> _logger;

    public ApiExceptionHandler(ILogger<ApiExceptionHandler> logger) => _logger = logger;

    public async ValueTask<bool> TryHandleAsync(HttpContext ctx, Exception exception, CancellationToken ct)
    {
        var (status, code, title) = Map(exception);

        if (status >= 500) _logger.LogError(exception, "Unhandled exception");
        else _logger.LogWarning("Request failed: {Code} ({Status}) {Message}", code, status, exception.Message);

        ctx.Response.StatusCode = status;
        await ctx.Response.WriteAsJsonAsync(Problems.Build(ctx, status, code, title), options: null, contentType: "application/problem+json", cancellationToken: ct);
        return true;
    }

    public static (int Status, string Code, string Title) Map(Exception ex) => ex switch
    {
        DomainException d => (StatusFor(d.Code), d.Code, d.Message),
        NotFoundException n => (StatusCodes.Status404NotFound, "not_found", n.Message),
        InvalidWebhookException => (StatusCodes.Status400BadRequest, "invalid_webhook", "Invalid webhook."),
        UnauthorizedAccessException => (StatusCodes.Status401Unauthorized, "unauthorized", "Authentication is required."),
        DbUpdateConcurrencyException => (StatusCodes.Status409Conflict, "conflict", "The data changed while you were working. Please retry."),
        DbUpdateException => (StatusCodes.Status409Conflict, "conflict", "The request conflicts with the current state. Please retry."),
        BadHttpRequestException b => (b.StatusCode, "bad_request", "The request is malformed."),
        _ => (StatusCodes.Status500InternalServerError, "internal_error", "An unexpected error occurred.")
    };

    private static int StatusFor(string code) => code switch
    {
        DomainErrors.Validation => StatusCodes.Status400BadRequest,
        DomainErrors.Forbidden => StatusCodes.Status403Forbidden,
        DomainErrors.NoCurrentSession => StatusCodes.Status404NotFound,
        _ => StatusCodes.Status409Conflict
    };
}
