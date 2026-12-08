namespace CafeOrdering.Domain.Common;

/// <summary>Explicit, data-driven state machine. Every status change in the domain goes through one of these.</summary>
public sealed class StateMachine<TState> where TState : struct, Enum
{
    private readonly Dictionary<TState, HashSet<TState>> _map = new();

    public string Name { get; }

    public StateMachine(string name, params (TState From, TState To)[] transitions)
    {
        Name = name;
        foreach (var (from, to) in transitions)
        {
            if (!_map.TryGetValue(from, out var set))
            {
                set = new HashSet<TState>();
                _map[from] = set;
            }
            set.Add(to);
        }
    }

    public bool CanTransition(TState from, TState to) =>
        _map.TryGetValue(from, out var set) && set.Contains(to);

    public IReadOnlyCollection<TState> NextStates(TState from)
    {
        if (_map.TryGetValue(from, out var set)) return set;
        return Array.Empty<TState>();
    }

    public bool IsTerminal(TState state) => NextStates(state).Count == 0;

    public void EnsureCanTransition(TState from, TState to)
    {
        if (!CanTransition(from, to))
            throw new InvalidStateTransitionException(Name, from.ToString(), to.ToString());
    }
}
