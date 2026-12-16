using Xunit;

// Tracing options are process-wide, so the tracing and registration tests must not run in parallel.
[assembly: CollectionBehavior(DisableTestParallelization = true)]
