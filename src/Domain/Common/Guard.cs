namespace CafeOrdering.Domain.Common;

internal static class Guard
{
    public static DomainException Invalid(string message) => new(DomainErrors.Validation, message);

    /// <summary>Required single-line text. Trims, enforces max length, rejects control characters.</summary>
    public static string NotBlank(string? value, string field, int maxLength)
    {
        var v = value?.Trim();
        if (string.IsNullOrEmpty(v)) throw Invalid($"{field} is required.");
        if (v.Length > maxLength) throw Invalid($"{field} must be at most {maxLength} characters.");
        if (v.Any(char.IsControl)) throw Invalid($"{field} contains invalid characters.");
        return v;
    }

    /// <summary>Optional free text (notes). Null when blank. Allows line breaks/tabs, rejects other control characters.</summary>
    public static string? OptionalText(string? value, string field, int maxLength)
    {
        var v = value?.Trim();
        if (string.IsNullOrEmpty(v)) return null;
        if (v.Length > maxLength) throw Invalid($"{field} must be at most {maxLength} characters.");
        if (v.Any(c => char.IsControl(c) && c != '\n' && c != '\r' && c != '\t'))
            throw Invalid($"{field} contains invalid characters.");
        return v;
    }

    public static void NotEmpty(Guid value, string field)
    {
        if (value == Guid.Empty) throw Invalid($"{field} is required.");
    }
}
