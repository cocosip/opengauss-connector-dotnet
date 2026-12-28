using Xunit.Sdk;
using Xunit.v3;

// Tracing options are process-wide, so the tracing and registration tests must not run in parallel.
[assembly: Parallelization(Mode = ParallelMode.None)]
