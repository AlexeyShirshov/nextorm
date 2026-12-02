using System.Diagnostics;

namespace NextORM.Core;

internal static class QueryActivities
{
    internal const string BatchPrepare = "nextorm.batch.prepare";
    internal const string BatchExecute = "nextorm.batch.execute";
    internal const string SqlRender = "nextorm.sql.render";
    internal const string QueryPrepare = "nextorm.query.prepare";
    internal const string CacheKey = "nextorm.cache.key.build";
    internal const string CacheProbe = "nextorm.cache.lookup";
    internal static readonly ActivitySource Source = new("NextORM");
}
