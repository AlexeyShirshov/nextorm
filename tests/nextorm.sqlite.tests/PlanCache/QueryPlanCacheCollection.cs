namespace NextORM.Sqlite.Tests;

/// <summary>
/// Runs tests that depend on the process-wide plan cache without other tests running concurrently.
/// </summary>
/// <remarks>
/// A <c>PurgeQueryCache()</c> in another test can clear the shared store between two preparations.
/// Use this collection for tests that assert plan identity, cache hits, or store contents.
/// </remarks>
[CollectionDefinition("Query plan cache", DisableParallelization = true)]
public sealed class QueryPlanCacheCollection;
