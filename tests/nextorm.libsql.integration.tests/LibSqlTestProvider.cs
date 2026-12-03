using NextORM.Core;
using NextORM.Integration.Tests;

namespace NextORM.LibSql.Tests;

internal sealed class LibSqlTestProvider : ITestProvider
{
    internal static readonly LibSqlTestProvider Instance = new();
    private readonly object _seedGate = new();
    private bool _seeded;
    private static string? Endpoint => Environment.GetEnvironmentVariable("NEXTORM_LIBSQL_DIRECT");

    public string Name => "libsql";
    public bool IsAvailable => !string.IsNullOrWhiteSpace(Endpoint);
    public string SkipReason => "Set NEXTORM_LIBSQL_DIRECT to a dedicated, empty network sqld fixture.";
    public bool SupportsFullJoin => true;
    public bool SupportsFractionalAverage => true;
    public bool SupportsIntersectExceptAll => false;
    public bool SupportsVarianceAggregates => false;
    public bool SupportsTableValuedFunctions => false;
    public string TableValuedFunctionSkipReason => "SQLite-specific TVF rendering is not exposed by the libSQL dialect.";
    public bool EnforcesScalarSubqueryCardinality => false;
    public bool SupportsApply => false;
    public bool SupportsInsertReturning => true;
    public bool SupportsIgnoreDuplicates => true;
    public bool SupportsTruncate => false;
    public bool SupportsDeleteJoin => false;
    public bool SupportsCreateTableAsSelect => false;
    public bool SupportsTemporaryCreateTableAsSelect => false;
    public bool SupportsBatch => false;
    public bool SupportsStoredProcedures => false;
    public bool SupportsTableValuedParameters => false;
    public bool SupportsTransactions => true;
    public bool SupportsSavepoints => false;
    public bool SupportsRegex => false;
    public bool SupportsLobStreaming => false;
    public bool SupportsTupleIn => false;

    public IDataContext CreateContext() => CreateContext(new DataContextBuilder());
    public IDataContext CreateContext(DataContextBuilder builder)
        => builder.UseLibSql(Endpoint!).CreateDataContext();

    public IDataContext CreateContext(Microsoft.Extensions.Logging.ILoggerFactory? loggerFactory)
        => CreateContext(loggerFactory is null ? new DataContextBuilder() : new DataContextBuilder().UseLoggerFactory(loggerFactory));

    internal static LibSqlDataContext OpenContext(string connectionString)
        => (LibSqlDataContext)new DataContextBuilder().UseLibSql(connectionString).CreateDataContext();

    private static void Run(LibSqlDataContext db, string sql)
    {
        using var result = db.ExecuteRaw(sql);
    }

    public void EnsureSeeded()
    {
        lock (_seedGate)
        {
            if (_seeded)
                return;

            using var db = (LibSqlDataContext)CreateContext();
            Run(db, "create table simple_entity (id integer primary key)");
            Run(db, "insert into simple_entity (id) values (1),(2),(3),(4),(5),(6),(7),(8),(9),(10)");
            Run(db, "create table insert_entity (id integer primary key autoincrement, name text, age integer)");
            Run(db, "create table delete_entity (id integer primary key, name text, age integer)");
            _seeded = true;
        }
    }
}
