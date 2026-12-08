using CafeOrdering.Domain.Menu;

namespace CafeOrdering.Domain.Ordering;

public static class OrderingRules
{
    public const int MaxLinesPerOrder = 30;
    public const int MaxQuantityPerLine = 20;
    public const int MaxNoteLength = 200;
    public const int MaxOrdersPerSession = 50;
}

/// <summary>A requested line: only the item and quantity come from the client. The price is read from the menu.</summary>
public sealed record OrderLine(MenuItem Item, int Quantity, string? Notes = null);
