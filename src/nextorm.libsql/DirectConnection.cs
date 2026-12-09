using System.Data;
using System.Data.Common;
using Turso;

namespace NextORM.LibSql;

internal sealed class DirectConnection(string connectionString) : TursoConnection(connectionString)
{
    protected override DbTransaction BeginDbTransaction(IsolationLevel isolationLevel)
        => LibSqlTransaction.Begin(this, isolationLevel);
}
