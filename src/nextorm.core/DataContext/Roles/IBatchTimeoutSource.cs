using System.Data.Common;

namespace NextORM.Core;

// A provider whose command snapshots a mutable connection default at creation can refresh it on L2 hits.
internal interface IBatchTimeoutSource
{
    int? GetDefaultTimeout(DbConnection connection);
}
