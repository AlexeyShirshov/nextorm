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
            // Additive fixtures for the #620 QueryCommand pairs, identical rows to the SQLite seed
            // (SqliteTestProvider): complex_entity drives joins/CTE/set-operations/JSON/CSV and
            // avg_fixture drives the fractional-average case.
            Run(db, "create table complex_entity (id integer primary key, nullableint int null, somestring varchar(100), tinyval tinyint not null, small smallint null, r real, d double, m numeric, dt datetime, onlydate date not null, b boolean, requiredstring text not null)");
            Run(db, "insert into complex_entity (id, nullableint, somestring, tinyval, small, r, d, m, dt, onlydate, b, requiredstring) values (1, null, 'dadfasd', 2, 3, 4, 5, 6, '2023-01-01 10:00:00', '2023-01-01', 1, 'sdf'), (2, 1, 'xxx', 2, 3, 4, 5, 6, '2023-01-01 00:00:00', '2023-01-01', 0, 'asdfgoi'), (3, 1, null, 2, 3, null, 5, 6, '2023-01-01 00:00:00', '2023-01-01', 0, '34mfs')");
            Run(db, "create table avg_fixture (id integer primary key, b integer not null, s integer not null, i integer not null, l integer not null, nb integer null, ns integer null, ni integer null, nl integer null)");
            Run(db, "insert into avg_fixture (id, b, s, i, l, nb, ns, ni, nl) values (1, 1, 1, 1, 1, null, null, null, null), (2, 2, 2, 2, 2, 1, 1, 1, 1), (3, 1, 1, 1, 1, 2, 2, 2, 2), (4, 3, 3, 3, 3, 3, 3, 3, 3)");
            Run(db, "create table insert_entity (id integer primary key autoincrement, name text, age integer)");
            Run(db, "create table delete_entity (id integer primary key, name text, age integer)");
            Run(db, "create table merge_entity (id integer primary key, name text, age integer)");
            Run(db, "create table extrema_entity (id integer primary key, score integer null, category text null, label text not null)");
            Run(db, "insert into extrema_entity (id, score, category, label) values " +
                       "(1, null, 'a', 'one'), (2, 5, 'a', 'two'), (3, 9, 'a', 'three'), (4, 9, 'a', 'four'), " +
                       "(5, 3, 'b', 'five'), (6, 1, 'b', 'six'), (7, null, null, 'seven'), (8, 7, null, 'eight'), " +
                       "(9, 4, 'c', 'nine'), (10, 1, 'b', 'ten'), (11, null, 'd', 'eleven')");
            Run(db, "create table renamed_entity (id integer primary key, physical_name text)");
            Run(db, "insert into renamed_entity (id, physical_name) values (1, 'alpha'), (2, 'beta')");
            Run(db, "create table access_entity (id integer primary key, value integer)");
            Run(db, "insert into access_entity (id, value) values (1, 10)");
            Run(db, "create table alpha_rows (id integer primary key, name text)");
            Run(db, "insert into alpha_rows (id, name) values (1, 'alpha-row')");
            Run(db, "create table beta_rows (id integer primary key, name text)");
            Run(db, "insert into beta_rows (id, name) values (2, 'beta-row')");
            _seeded = true;
        }
    }
}
