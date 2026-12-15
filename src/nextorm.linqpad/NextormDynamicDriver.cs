using System.Data;
using System.Reflection;
using ClickHouse.Driver.ADO;
using LINQPad.Extensibility.DataContext;
using Microsoft.Data.SqlClient;
using Microsoft.Data.Sqlite;
using MySqlConnector;
using NextORM.ClickHouse;
using NextORM.Core;
using NextORM.MariaDb;
using NextORM.MySql;
using NextORM.Postgres;
using NextORM.Sqlite;
using NextORM.SqlServer;
using Npgsql;

namespace NextORM.LINQPad;

/// <summary>
/// Dynamic LINQPad driver for Nextorm. LINQPad calls
/// <see cref="GetSchemaAndBuildAssembly"/> in its driver process; the driver reads the configured
/// database schema (SQLite, PostgreSQL, SQL Server, MySQL, MariaDB or ClickHouse, per the
/// connection's provider choice), compiles a typed context (one entity interface and one
/// <c>EntityBuilder&lt;T&gt;</c> property per table) to the host-requested assembly path, and
/// returns the Schema Explorer items built from the same schema. The driver entry name keeps
/// its historical wording; the provider is chosen in the connection dialog.
/// </summary>
public sealed class NextormDynamicDriver : DynamicDataContextDriver
{
    private const string Mode = "dynamic";

    /// <inheritdoc />
    public override string Name => "Nextorm (dynamic, SQLite)";

    /// <inheritdoc />
    public override string Author => "Alexey Shirshov";

    /// <inheritdoc />
    public override string GetConnectionDescription(IConnectionInfo cxInfo)
        => NextormDriverSupport.GetConnectionDescription(cxInfo, Mode);

    /// <inheritdoc />
    public override bool ShowConnectionDialog(IConnectionInfo cxInfo, ConnectionDialogOptions options)
        => NextormDriverSupport.ShowConnectionDialog(cxInfo, Mode, options);

    /// <inheritdoc />
    public override List<ExplorerItem> GetSchemaAndBuildAssembly(
        IConnectionInfo cxInfo, AssemblyName assemblyToBuild, ref string nameSpace, ref string typeName)
    {
        var config = NextormDriverSupport.RequireConfig(cxInfo, Mode);
        IReadOnlyList<SqliteTableModel> tables;
        try
        {
            tables = NextormDriverSupport.ReadSchema(config);
        }
        catch (Exception ex) when (NextormDriverSupport.IsProviderConnectionException(ex))
        {
            // Schema building is the connection phase for the dynamic driver: an
            // unreachable database must be distinguishable from a query failure.
            NextormDriverSupport.Log(
                $"GetSchemaAndBuildAssembly(dynamic) connection failed: {SqlTranslationInterceptor.FormatFailureSummary(ex)} database={config.DatabaseFile}");
            throw NextormDriverSupport.ConnectionFailure(Mode, config, ex);
        }

        nameSpace = DynamicContextSourceGenerator.DefaultNamespace;
        typeName = DynamicContextSourceGenerator.ContextTypeName;

        var source = DynamicContextSourceGenerator.Generate(tables, nameSpace, config.Provider);
        var outputPath = GetAssemblyPath(assemblyToBuild);
        var references = new List<string>(GetCoreFxReferenceAssemblies(cxInfo))
        {
            typeof(IDataContext).Assembly.Location,
            typeof(NextormSqliteContextFactory).Assembly.Location,
        };
        switch (config.Provider)
        {
            case NextormConnectionConfig.PostgresProvider:
                references.Add(typeof(PostgresDataContext).Assembly.Location);
                references.Add(typeof(NpgsqlConnection).Assembly.Location);
                references.Add(typeof(NextormPostgresContextFactory).Assembly.Location);
                break;
            case NextormConnectionConfig.SqlServerProvider:
                references.Add(typeof(SqlServerDataContext).Assembly.Location);
                references.Add(typeof(SqlConnection).Assembly.Location);
                references.Add(typeof(NextormSqlServerContextFactory).Assembly.Location);
                break;
            case NextormConnectionConfig.MySqlProvider:
                references.Add(typeof(MySqlDataContext).Assembly.Location);
                references.Add(typeof(MySqlConnection).Assembly.Location);
                references.Add(typeof(NextormMySqlContextFactory).Assembly.Location);
                break;
            case NextormConnectionConfig.MariaDbProvider:
                references.Add(typeof(MariaDbDataContext).Assembly.Location);
                references.Add(typeof(MySqlConnection).Assembly.Location);
                references.Add(typeof(NextormMariaDbContextFactory).Assembly.Location);
                break;
            case NextormConnectionConfig.ClickHouseProvider:
                references.Add(typeof(ClickHouseDataContext).Assembly.Location);
                references.Add(typeof(ClickHouseConnection).Assembly.Location);
                references.Add(typeof(NextormClickHouseContextFactory).Assembly.Location);
                break;
            default:
                references.Add(typeof(SqliteDataContext).Assembly.Location);
                break;
        }

        var result = CompileSource(new CompilationInput
        {
            SourceCode = [source],
            FilePathsToReference = [.. references],
            OutputPath = outputPath,
        });
        if (!result.Successful)
        {
            var errors = string.Join(Environment.NewLine, result.Errors ?? []);
            NextormDriverSupport.Log($"GetSchemaAndBuildAssembly(dynamic) compilation failed: {errors}");
            throw new InvalidOperationException($"Nextorm dynamic context compilation failed:{Environment.NewLine}{errors}");
        }

        NextormDriverSupport.Log(
            $"GetSchemaAndBuildAssembly(dynamic) tables={tables.Count} output={outputPath} database={config.DatabaseFile}");
        return NextormDriverSupport.BuildSchemaExplorer(tables);
    }

    /// <inheritdoc />
    public override ParameterDescriptor[] GetContextConstructorParameters(IConnectionInfo cxInfo)
        => NextormDriverSupport.ConstructorParameters;

    /// <inheritdoc />
    public override object[] GetContextConstructorArguments(IConnectionInfo cxInfo)
        => NextormDriverSupport.ConstructorArguments(cxInfo, Mode);

    /// <inheritdoc />
    public override void InitializeContext(IConnectionInfo cxInfo, object context, QueryExecutionManager executionManager)
        => NextormDriverSupport.InitializeContext(cxInfo, context, executionManager, Mode);

    /// <inheritdoc />
    public override void TearDownContext(IConnectionInfo cxInfo, object context, QueryExecutionManager executionManager, object[] constructorArguments)
        => NextormDriverSupport.TearDownContext(context, Mode);

    /// <inheritdoc />
    public override void ClearConnectionPools(IConnectionInfo cxInfo)
        => NextormDriverSupport.ClearConnectionPools(Mode);

    /// <inheritdoc />
    public override IEnumerable<string> GetAssembliesToAdd(IConnectionInfo cxInfo)
        => NextormDriverSupport.AssembliesToAdd();

    /// <inheritdoc />
    public override IEnumerable<string> GetNamespacesToAdd(IConnectionInfo cxInfo)
        => NextormDriverSupport.NamespacesToAdd();

    /// <inheritdoc />
    public override IDbConnection GetIDbConnection(IConnectionInfo cxInfo)
        => NextormDriverSupport.CreateDbConnection(cxInfo, Mode);

    /// <inheritdoc />
    public override System.Data.Common.DbProviderFactory GetProviderFactory(IConnectionInfo cxInfo)
        => NextormDriverSupport.ProviderFactoryFor(cxInfo);

    private static string GetAssemblyPath(AssemblyName assemblyToBuild)
    {
#pragma warning disable SYSLIB0044 // AssemblyName.CodeBase is the host-supplied target path in practice.
        var codeBase = assemblyToBuild.CodeBase;
#pragma warning restore SYSLIB0044
        if (!string.IsNullOrEmpty(codeBase) && Uri.TryCreate(codeBase, UriKind.Absolute, out var uri) && uri.IsFile)
            return uri.LocalPath;
        return Path.Combine(Path.GetTempPath(), (assemblyToBuild.Name ?? "NextormDynamicContext") + ".dll");
    }
}
