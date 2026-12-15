using System.Data;
using LINQPad.Extensibility.DataContext;
using Microsoft.Data.Sqlite;

namespace NextORM.LINQPad;

/// <summary>
/// Static LINQPad driver for Nextorm. The user points LINQPad at their own typed context
/// assembly/type; that type is constructed with the configured provider's connection string
/// (<c>public MyContext(string connectionString)</c> — SQLite, PostgreSQL, SQL Server, MySQL,
/// MariaDB or ClickHouse per the connection dialog, opened through the matching
/// <c>Nextorm*ContextFactory</c>), exposes an <c>IDataContext</c> property or field, and is
/// disposed through <c>TearDownContext</c> when it implements <see cref="IDisposable"/>.
/// </summary>
public sealed class NextormStaticDriver : StaticDataContextDriver
{
    private const string Mode = "static";

    /// <inheritdoc />
    public override string Name => "Nextorm (static, SQLite)";

    /// <inheritdoc />
    public override string Author => "Alexey Shirshov";

    /// <inheritdoc />
    public override string GetConnectionDescription(IConnectionInfo cxInfo)
        => NextormDriverSupport.GetConnectionDescription(cxInfo, Mode);

    /// <inheritdoc />
    public override bool ShowConnectionDialog(IConnectionInfo cxInfo, ConnectionDialogOptions options)
        => NextormDriverSupport.ShowConnectionDialog(cxInfo, Mode, options);

    /// <inheritdoc />
    public override List<ExplorerItem> GetSchema(IConnectionInfo cxInfo, Type customType)
    {
        var items = NextormDriverSupport.BuildStaticSchemaExplorer(customType, cxInfo, Mode);
        NextormDriverSupport.Log(
            $"GetSchema(static) customType={(customType is null ? "<null>" : customType.FullName)} items={items.Count}");
        return items;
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
}
