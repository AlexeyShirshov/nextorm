using System.Data.Common;
using System.Reflection;
using LINQPad.Extensibility.DataContext;
using Microsoft.Data.Sqlite;
using NextORM.Core;

namespace NextORM.LINQPad;

/// <summary>
/// Shared driver behavior for both modes: connection reads/writes, context constructor
/// arguments, SQL-translation attachment, teardown, and Schema Explorer building.
/// </summary>
internal static class NextormDriverSupport
{
    internal const string LogFileName = "nextorm-linqpad.log";

    internal static NextormConnectionConfig? ReadConfig(IConnectionInfo cxInfo)
        => NextormConnectionConfig.TryParse(cxInfo.DriverData, cxInfo.DatabaseInfo.CustomCxString, cxInfo.DatabaseInfo.Database);

    internal static NextormConnectionConfig RequireConfig(IConnectionInfo cxInfo, string mode)
    {
        var config = ReadConfig(cxInfo)
            ?? throw new InvalidOperationException(
                $"Nextorm LINQPad driver ({mode}): no SQLite database is configured. Open the connection dialog and choose a database file.");
        return config;
    }

    internal static void WriteConfig(IConnectionInfo cxInfo, NextormConnectionConfig config)
    {
        cxInfo.DriverData ??= new System.Xml.Linq.XElement("DriverData");
        config.WriteTo(cxInfo.DriverData);
        cxInfo.DatabaseInfo.CustomCxString = config.ConnectionString;
        cxInfo.DatabaseInfo.Database = config.DatabaseFile;
    }

    internal static string GetConnectionDescription(IConnectionInfo cxInfo, string mode)
    {
        try
        {
            var config = ReadConfig(cxInfo);
            return config is null
                ? $"Nextorm ({mode}) — no SQLite database configured"
                : $"Nextorm ({mode}, SQLite) — {Path.GetFileName(config.DatabaseFile)}";
        }
        catch (Exception ex)
        {
            return $"Nextorm ({mode}) — configuration error: {SqlTranslationInterceptor.FormatFailureSummary(ex)}";
        }
    }

    internal static bool ShowConnectionDialog(IConnectionInfo cxInfo, string mode, ConnectionDialogOptions options)
    {
        if (DataContextDriver.IsAutomated)
        {
            var configured = ReadConfig(cxInfo) is not null;
            Log($"ShowConnectionDialog({mode}) automated: configured={configured}");
            return configured;
        }

        var current = ReadConfig(cxInfo);
        using var dialog = new NextormConnectionDialog(current?.DatabaseFile ?? string.Empty);
        if (dialog.ShowDialog() != System.Windows.Forms.DialogResult.OK)
            return false;

        var config = NextormConnectionConfig.ForPath(dialog.DatabaseFile);
        WriteConfig(cxInfo, config);
        Log($"ShowConnectionDialog({mode}) saved database={config.DatabaseFile}");
        return true;
    }

    internal static void InitializeContext(IConnectionInfo cxInfo, object context, QueryExecutionManager executionManager, string mode)
    {
        var dataContext = FindDataContext(context);
        if (dataContext is null)
        {
            Log($"InitializeContext({mode}) no IDataContext found on {context.GetType().FullName}");
            return;
        }

        if (dataContext is DataContext concrete)
        {
            concrete.AddInterceptor(new SqlTranslationInterceptor(
                executionManager.SqlTranslationWriter,
                sql => LogSql(sql),
                ReadShowParameterValues(cxInfo)));
            Log($"InitializeContext({mode}) SQL translation attached for {context.GetType().FullName}");
        }
        else
        {
            Log($"InitializeContext({mode}) SQL translation unavailable: {dataContext.GetType().FullName} is not a NextORM DataContext");
        }
    }

    internal static void TearDownContext(object context, string mode)
    {
        try
        {
            if (context is IDisposable disposable)
            {
                disposable.Dispose();
                Log($"TearDownContext({mode}) disposed {context.GetType().FullName}");
                return;
            }

            if (FindDataContext(context) is IDisposable dataContextDisposable)
            {
                dataContextDisposable.Dispose();
                Log($"TearDownContext({mode}) disposed IDataContext of {context.GetType().FullName}");
            }
        }
        catch (Exception ex)
        {
            Log($"TearDownContext({mode}) failed disposing {context.GetType().FullName}: {SqlTranslationInterceptor.FormatFailureSummary(ex)}");
        }
    }

    internal static IDataContext? FindDataContext(object context)
    {
        if (context is IDataContext direct)
            return direct;

        var type = context.GetType();
        foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (!typeof(IDataContext).IsAssignableFrom(property.PropertyType) || property.GetIndexParameters().Length > 0)
                continue;
            try
            {
                if (property.GetValue(context) is IDataContext found)
                    return found;
            }
            catch
            {
                // A throwing property must not break context discovery; try the next member.
            }
        }

        foreach (var field in type.GetFields(BindingFlags.Public | BindingFlags.Instance))
        {
            if (typeof(IDataContext).IsAssignableFrom(field.FieldType) && field.GetValue(context) is IDataContext found)
                return found;
        }

        return null;
    }

    internal static ParameterDescriptor[] ConstructorParameters => [new ParameterDescriptor("connectionString", "System.String")];

    internal static object[] ConstructorArguments(IConnectionInfo cxInfo, string mode)
        => [RequireConfig(cxInfo, mode).ConnectionString];

    internal static IEnumerable<string> AssembliesToAdd()
    {
        yield return "Nextorm.LINQPad.dll";
        yield return "nextorm.core.dll";
        yield return "nextorm.sqlite.dll";
        yield return "Microsoft.Data.Sqlite.dll";
        yield return "SQLitePCLRaw.core.dll";
        yield return "SQLitePCLRaw.provider.e_sqlite3.dll";
    }

    internal static IEnumerable<string> NamespacesToAdd()
    {
        yield return "NextORM.Core";
        yield return "NextORM.Sqlite";
        yield return "NextORM.LINQPad";
    }

    internal static DbConnection CreateDbConnection(IConnectionInfo cxInfo, string mode)
        => new SqliteConnection(RequireConfig(cxInfo, mode).ConnectionString);

    internal static List<ExplorerItem> BuildSchemaExplorer(IReadOnlyList<SqliteTableModel> tables)
    {
        var items = new List<ExplorerItem>(tables.Count);
        foreach (var table in tables)
        {
            var children = new List<ExplorerItem>(table.Columns.Count);
            foreach (var column in table.Columns)
            {
                children.Add(new ExplorerItem(column.Name, ExplorerItemKind.Property, ExplorerIcon.Column)
                {
                    ToolTipText = string.IsNullOrEmpty(column.DeclaredType) ? column.Name : $"{column.Name} ({column.DeclaredType})",
                    SqlName = column.Name,
                });
            }

            items.Add(new ExplorerItem(table.Name, ExplorerItemKind.QueryableObject, ExplorerIcon.Table)
            {
                DragText = DynamicContextSourceGenerator.ContextPropertyName(table.Name),
                ToolTipText = DynamicContextSourceGenerator.EntityInterfaceName(table.Name),
                SqlName = table.Name,
                Children = children,
            });
        }

        return items;
    }

    internal static List<ExplorerItem> BuildStaticSchemaExplorer(Type? customType, IConnectionInfo cxInfo, string mode)
    {
        if (customType is not null)
        {
            var items = new List<ExplorerItem>();
            foreach (var property in customType.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                var entityType = UnwrapEntityType(property.PropertyType);
                if (entityType is null)
                    continue;

                var children = new List<ExplorerItem>();
                foreach (var entityProperty in entityType.GetProperties(BindingFlags.Public | BindingFlags.Instance))
                {
                    children.Add(new ExplorerItem(entityProperty.Name, ExplorerItemKind.Property, ExplorerIcon.Column)
                    {
                        ToolTipText = entityProperty.PropertyType.Name,
                    });
                }

                items.Add(new ExplorerItem(property.Name, ExplorerItemKind.QueryableObject, ExplorerIcon.Table)
                {
                    DragText = property.Name,
                    ToolTipText = entityType.Name,
                    Children = children,
                });
            }

            if (items.Count > 0)
                return items;
        }

        try
        {
            var config = RequireConfig(cxInfo, mode);
            return BuildSchemaExplorer(SqliteSchemaReader.Read(config.ConnectionString));
        }
        catch (Exception ex)
        {
            Log($"GetSchema({mode}) fallback schema failed: {SqlTranslationInterceptor.FormatFailureSummary(ex)}");
            return [];
        }
    }

    private static Type? UnwrapEntityType(Type type)
    {
        if (type.IsGenericType)
        {
            var definition = type.GetGenericTypeDefinition();
            if (definition == typeof(EntityBuilder<>) || definition == typeof(IEnumerable<>))
                return type.GetGenericArguments()[0];
        }

        return null;
    }

    private static bool ReadShowParameterValues(IConnectionInfo cxInfo)
    {
        // Redaction is the default: any config-read problem leaves raw values hidden.
        try
        {
            return ReadConfig(cxInfo)?.ShowParameterValues ?? false;
        }
        catch
        {
            return false;
        }
    }

    internal static void LogSql(string sql)
    {
        try
        {
            DataContextDriver.WriteToLog(sql, "nextorm-linqpad-sql.log");
        }
        catch
        {
            // Logging must never break a query.
        }
    }

    internal static void Log(string message)
    {
        try
        {
            DataContextDriver.WriteToLog(message, LogFileName);
        }
        catch
        {
            // Logging must never break a driver call.
        }
    }
}
