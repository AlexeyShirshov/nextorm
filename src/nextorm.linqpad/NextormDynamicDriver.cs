using System.Data;
using System.Reflection;
using LINQPad.Extensibility.DataContext;
using Microsoft.Data.Sqlite;
using NextORM.Core;
using NextORM.Sqlite;

namespace NextORM.LINQPad;

/// <summary>
/// Dynamic LINQPad driver for Nextorm. LINQPad calls
/// <see cref="GetSchemaAndBuildAssembly"/> in its driver process; the driver reads the configured
/// SQLite schema, compiles a typed context (one entity interface and one
/// <c>EntityBuilder&lt;T&gt;</c> property per table) to the host-requested assembly path, and
/// returns the Schema Explorer items built from the same schema.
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
            tables = SqliteSchemaReader.Read(config.ConnectionString);
        }
        catch (Microsoft.Data.Sqlite.SqliteException ex)
        {
            // Schema building is the connection phase for the dynamic driver: an
            // unreachable database must be distinguishable from a query failure.
            NextormDriverSupport.Log(
                $"GetSchemaAndBuildAssembly(dynamic) connection failed: {SqlTranslationInterceptor.FormatFailureSummary(ex)} database={config.DatabaseFile}");
            throw NextormDriverSupport.ConnectionFailure(Mode, config, ex);
        }

        nameSpace = DynamicContextSourceGenerator.DefaultNamespace;
        typeName = DynamicContextSourceGenerator.ContextTypeName;

        var source = DynamicContextSourceGenerator.Generate(tables, nameSpace);
        var outputPath = GetAssemblyPath(assemblyToBuild);
        var references = new List<string>(GetCoreFxReferenceAssemblies(cxInfo))
        {
            typeof(IDataContext).Assembly.Location,
            typeof(SqliteDataContext).Assembly.Location,
            typeof(NextormSqliteContextFactory).Assembly.Location,
        };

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
        => SqliteFactory.Instance;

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
