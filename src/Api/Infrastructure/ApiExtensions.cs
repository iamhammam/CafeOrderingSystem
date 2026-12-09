using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;

namespace CafeOrdering.Api.Infrastructure;

public static class ClaimsExtensions
{
    public static Guid UserId(this ClaimsPrincipal user) =>
        Guid.TryParse(user.FindFirst("sub")?.Value, out var id) ? id : throw new UnauthorizedAccessException();
}

public static class Problems
{
    public static ProblemDetails Build(HttpContext ctx, int status, string code, string title)
    {
        var problem = new ProblemDetails { Status = status, Title = title, Type = $"https://cafe.example/errors/{code}" };
        problem.Extensions["code"] = code;
        problem.Extensions["correlationId"] = ctx.TraceIdentifier;
        return problem;
    }

    public static IResult Result(HttpContext ctx, int status, string code, string title) =>
        Results.Json(Build(ctx, status, code, title), statusCode: status, contentType: "application/problem+json");
}

public static class SessionHeader
{
    public const string Name = "X-Session-Token";

    /// <summary>The guest's session token. Missing/oversized -> 401. Unknown/expired is a 404 raised by the use case.</summary>
    public static string Require(HttpContext ctx)
    {
        var value = ctx.Request.Headers[Name].ToString().Trim();
        if (value.Length == 0 || value.Length > 128) throw new UnauthorizedAccessException();
        return value;
    }
}
