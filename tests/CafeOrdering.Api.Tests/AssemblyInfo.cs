using Xunit;

// Each test class boots its own API (own in-memory database). Configuration is passed through environment variables,
// which are process-wide, so the classes run one after another.
[assembly: CollectionBehavior(DisableTestParallelization = true)]
