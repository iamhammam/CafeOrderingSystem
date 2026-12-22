namespace CafeOrdering.Domain.Common;

public class DomainException : Exception
{
    public string Code { get; }

    public DomainException(string code, string message) : base(message)
    {
        Code = code;
    }
}

public sealed class InvalidStateTransitionException : DomainException
{
    public string Machine { get; }
    public string From { get; }
    public string To { get; }

    public InvalidStateTransitionException(string machine, string from, string to)
        : base(DomainErrors.InvalidStateTransition, $"{machine}: transition {from} -> {to} is not allowed.")
    {
        Machine = machine;
        From = from;
        To = to;
    }
}
