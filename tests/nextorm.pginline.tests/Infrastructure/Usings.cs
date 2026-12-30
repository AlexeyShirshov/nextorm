global using Xunit;
using Xunit.Sdk;
using Xunit.v3;

// PgInline admits one engine lifetime per process, and every live test in this assembly
// opens its own engine on a fresh temp data directory. Running test collections in parallel
// therefore raced concurrent opens and failed with "An engine lifetime is already active
// in this process" (57 failures in the solution-wide coverage step, which serializes test
// modules but not collections within a module). Serialize collections in this assembly only;
// engine sharing for contexts on one data directory stays refcounted as before.
[assembly: Parallelization(Mode = ParallelMode.None)]
