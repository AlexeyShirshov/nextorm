using System.Data.Common;
using System.Reflection;
using LINQPad.Extensibility.DataContext;
using Microsoft.Data.Sqlite;
using NextORM.Core;
using NextORM.Postgres;
using Npgsql;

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
                $"Nextorm LINQPad driver ({mode}): no database is configured. Open the connection dialog and choose a database.");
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
                ? $"Nextorm ({mode}) — no database configured"
                : config.IsPostgres
                    ? $"Nextorm ({mode}, PostgreSQL) — {config.DatabaseFile}"
                    : $"Nextorm ({mode}, SQLite) — {Path.GetFileName(config.DatabaseFile)}";
        }
        catch (Exception ex)
        {
            return $"Nextorm ({mode}) — configuration error: {FormatConfigurationError(ex)}";
        }
    }

    /// <summary>
    /// User-facing configuration-error summary for the connection description and
    /// connection-phase failures. The driver's own configuration errors are mapped
    /// to fixed allowlisted wording (only a sanitized provider/keyword token the
    /// user typed is echoed, never a value); every other exception collapses to the
    /// structured <see cref="SqlTranslationInterceptor.FormatFailureSummary"/> used
    /// by the persisted logs, so this path can never leak free-form message text.
    /// </summary>
    internal static string FormatConfigurationError(Exception ex)
    {
        var message = ex.Message;
        if (ex is InvalidOperationException && message.Contains("is not supported by this increment", StringComparison.Ordinal))
        {
            var provider = ExtractQuotedToken(message);
            return provider is null
                ? "unsupported provider (only 'sqlite' and 'postgres' are supported)"
                : $"unsupported provider '{provider}' (only 'sqlite' and 'postgres' are supported)";
        }

        if (message.Contains("ShowParameterValues", StringComparison.Ordinal))
            return "ShowParameterValues is not a valid boolean (use 'true' or 'false')";

        if (message.Contains("no database is configured", StringComparison.Ordinal))
            return "no database is configured";

        if (message.Contains("no 'Data Source' entry", StringComparison.Ordinal))
            return "the connection string has no 'Data Source' entry";

        if (message.Contains("no 'Database' entry", StringComparison.Ordinal))
            return "the connection string has no 'Database' entry";

        if (message.Contains("requires a connection string", StringComparison.Ordinal))
            return "PostgreSQL requires a full connection string (a bare database name is not enough)";

        if (message.Contains("unsupported", StringComparison.OrdinalIgnoreCase))
        {
            var keyword = ExtractQuotedToken(message);
            return keyword is null
                ? "the connection string carries an unsupported option"
                : $"the connection string carries the unsupported option '{keyword}'";
        }

        return SqlTranslationInterceptor.FormatFailureSummary(ex);
    }

    private static string? ExtractQuotedToken(string message)
    {
        var start = message.IndexOf('\'');
        if (start < 0)
            return null;
        var end = message.IndexOf('\'', start + 1);
        if (end <= start + 1)
            return null;
        var token = message[(start + 1)..end];
        // Only a short single token (a provider or keyword name) is ever echoed.
        return token.Length <= 64 && token.All(ch => char.IsLetterOrDigit(ch) || ch is '_' or '-' or '.')
            ? token
            : null;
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
        using var dialog = new NextormConnectionDialog(current);
        if (dialog.ShowDialog() != System.Windows.Forms.DialogResult.OK)
            return false;

        var config = dialog.Config;
        WriteConfig(cxInfo, config);
        Log($"ShowConnectionDialog({mode}) saved database={config.DatabaseFile}");
        return true;
    }

    /// <summary>
    /// Opens the configured SQLite database briefly and reads its schema catalog,
    /// returning whether the connection itself works. The summary is the structured
    /// allowlisted failure form (type + SQLite code/phrase) — never free-form
    /// exception text — so it is safe for the dialog, the host UI, and the log alike.
    /// This is the connection half of the connection-vs-query distinction: a failure
    /// here happens before any user query runs.
    /// </summary>
    internal static (bool Succeeded, string Summary) TestConnection(NextormConnectionConfig config)
    {
        try
        {
            if (config.IsPostgres)
            {
                using var pgConnection = new NpgsqlConnection(config.ConnectionString);
                pgConnection.Open();
                using var pgCommand = pgConnection.CreateCommand();
                pgCommand.CommandText = "SELECT 1";
                pgCommand.ExecuteScalar();
                return (true, "connection succeeded");
            }

            using var connection = new SqliteConnection(config.ConnectionString);
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT count(*) FROM sqlite_master";
            command.ExecuteScalar();
            return (true, "connection succeeded");
        }
        catch (Exception ex)
        {
            return (false, SqlTranslationInterceptor.FormatFailureSummary(ex));
        }
    }

    internal static string DatabaseKind(NextormConnectionConfig config)
        => config.IsPostgres ? "PostgreSQL database" : "SQLite database";

    internal static string ConnectionAdvice(NextormConnectionConfig config)
        => config.IsPostgres
            ? "Check the PostgreSQL connection string in the connection dialog."
            : "Check the file path and access mode in the connection dialog.";

    /// <summary>
    /// Builds the host-facing connection error. The original exception is NEVER
    /// attached, in either setting: the general host boundary receives only the
    /// already-structured message (the allowlisted cause stays actionable without
    /// raw exception text crossing into host error views or persistence). Raw
    /// exception text may reach the user only through the explicit SQL-tab sink
    /// under <see cref="NextormConnectionConfig.ShowParameterValues"/> (the
    /// translation interceptor's tab writer); persistent logs never receive
    /// exception text from either form.
    /// </summary>
    internal static InvalidOperationException HostFacingConnectionError(string message)
        => new(message);

    /// <summary>
    /// Builds the user-facing connection-phase failure: it names the phase
    /// ("connection failed"), the database the user configured, and the structured
    /// cause — distinguishing a database that cannot be opened from a query that
    /// ran and failed. See <see cref="HostFacingConnectionError"/> for when the
    /// original exception is (and is not) attached.
    /// </summary>
    internal static InvalidOperationException ConnectionFailure(string mode, NextormConnectionConfig config, Exception ex)
        => HostFacingConnectionError(
            $"Nextorm ({mode}): connection failed — could not open the configured {DatabaseKind(config)} '{config.DatabaseFile}'. " +
            $"{SqlTranslationInterceptor.FormatFailureSummary(ex)}. {ConnectionAdvice(config)}");

    internal static void InitializeContext(IConnectionInfo cxInfo, object context, QueryExecutionManager executionManager, string mode)
    {
        // Connection phase first: prove the configured database opens before the
        // user's query runs, so an unreachable database is reported as a connection
        // failure (this method's message, the driver log) rather than surfacing as
        // an indistinguishable query error.
        NextormConnectionConfig config;
        try
        {
            config = RequireConfig(cxInfo, mode);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            Log($"InitializeContext({mode}) configuration error: {SqlTranslationInterceptor.FormatFailureSummary(ex)}");
            // The original exception never crosses this host-facing boundary.
            throw HostFacingConnectionError(
                $"Nextorm ({mode}): connection configuration error — {FormatConfigurationError(ex)}. Fix the settings in the connection dialog.");
        }

        var probe = TestConnection(config);
        if (!probe.Succeeded)
        {
            Log($"InitializeContext({mode}) connection failed: {probe.Summary} database={config.DatabaseFile}");
            throw new InvalidOperationException(
                $"Nextorm ({mode}): connection failed — could not open the configured {DatabaseKind(config)} '{config.DatabaseFile}'. " +
                $"{probe.Summary}. {ConnectionAdvice(config)}");
        }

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

    /// <summary>
    /// Releases every resource the context owns: the context object itself when it
    /// is disposable, and the discovered <see cref="IDataContext"/> when it is a
    /// distinct owned object. Both layers are disposed independently — a wrapper
    /// whose <c>Dispose</c> forgets its inner context (or throws) must not leave
    /// the Nextorm context's connection open. Nextorm disposal is idempotent, so
    /// disposing both a disposing wrapper and its inner context is safe. SQLite
    /// connection pools are cleared afterwards so no pooled handle keeps the
    /// database file alive after the context ends. Failures are logged in the
    /// structured allowlisted form and never escape teardown.
    /// </summary>
    internal static void TearDownContext(object context, string mode)
    {
        IDataContext? inner = null;
        try
        {
            // Capture the inner context before disposing anything: a disposed
            // wrapper's property getters may no longer return it.
            inner = FindDataContext(context);
        }
        catch (Exception ex)
        {
            Log($"TearDownContext({mode}) context discovery failed for {context.GetType().FullName}: {SqlTranslationInterceptor.FormatFailureSummary(ex)}");
        }

        var disposed = 0;
        if (IsDisposable(context))
        {
            disposed += DisposeResource(context, mode, "context");
        }

        if (inner is not null && !ReferenceEquals(inner, context) && IsDisposable(inner))
        {
            disposed += DisposeResource(inner, mode, "IDataContext");
        }

        var poolsCleared = ClearConnectionPools(mode);
        Log($"TearDownContext({mode}) released resources for {context.GetType().FullName}: disposed={disposed} poolsCleared={poolsCleared}");
    }

    /// <summary>
    /// Clears the SQLite connection pools (the host calls this when the user picks
    /// "Clear all connections" for the connection). Returns whether clearing ran.
    /// </summary>
    internal static bool ClearConnectionPools(string mode)
    {
        try
        {
            SqliteConnection.ClearAllPools();
            NpgsqlConnection.ClearAllPools();
            Log($"ClearConnectionPools({mode}) cleared SQLite and PostgreSQL connection pools");
            return true;
        }
        catch (Exception ex)
        {
            Log($"ClearConnectionPools({mode}) failed: {SqlTranslationInterceptor.FormatFailureSummary(ex)}");
            return false;
        }
    }

    private static bool IsDisposable(object resource)
        => resource is IDisposable or IAsyncDisposable;

    private static int DisposeResource(object resource, string mode, string role)
    {
        try
        {
            switch (resource)
            {
                case IDisposable disposable:
                    disposable.Dispose();
                    break;
                case IAsyncDisposable asyncDisposable:
                    // Teardown is synchronous by contract; Nextorm's async disposal
                    // delegates to the synchronous path. A fault here is logged
                    // structured below and never escapes teardown.
                    asyncDisposable.DisposeAsync().AsTask().GetAwaiter().GetResult();
                    break;
            }

            return 1;
        }
        catch (Exception ex)
        {
            Log($"TearDownContext({mode}) failed disposing {role} {resource.GetType().FullName}: {SqlTranslationInterceptor.FormatFailureSummary(ex)}");
            return 0;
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
        yield return "nextorm.postgres.dll";
        yield return "Npgsql.dll";
    }

    internal static IEnumerable<string> NamespacesToAdd()
    {
        yield return "NextORM.Core";
        yield return "NextORM.Sqlite";
        yield return "NextORM.Postgres";
        yield return "NextORM.LINQPad";
    }

    internal static DbConnection CreateDbConnection(IConnectionInfo cxInfo, string mode)
    {
        var config = RequireConfig(cxInfo, mode);
        return config.IsPostgres
            ? new NpgsqlConnection(config.ConnectionString)
            : new SqliteConnection(config.ConnectionString);
    }

    internal static DbProviderFactory ProviderFactoryFor(IConnectionInfo cxInfo)
    {
        try
        {
            return ReadConfig(cxInfo)?.IsPostgres == true
                ? NpgsqlFactory.Instance
                : SqliteFactory.Instance;
        }
        catch
        {
            // The host asks for a factory even for a not-yet-valid connection; the
            // SQLite factory is the historical default and configuration errors
            // surface through the connection-phase paths instead.
            return SqliteFactory.Instance;
        }
    }

    internal static List<ExplorerItem> BuildSchemaExplorer(IReadOnlyList<SqliteTableModel> tables)
    {
        var items = new List<ExplorerItem>(tables.Count);
        var relationshipLinks = new List<(ExplorerItem Child, SqliteForeignKeyModel ForeignKey)>();
        foreach (var table in tables)
        {
            var children = new List<ExplorerItem>(table.Columns.Count + table.ForeignKeys.Count);
            foreach (var column in table.Columns)
            {
                children.Add(new ExplorerItem(column.Name, ExplorerItemKind.Property, ExplorerIcon.Column)
                {
                    ToolTipText = string.IsNullOrEmpty(column.DeclaredType) ? column.Name : $"{column.Name} ({column.DeclaredType})",
                    SqlName = column.Name,
                    SqlTypeDeclaration = string.IsNullOrEmpty(column.DeclaredType) ? null : column.DeclaredType,
                });
            }

            foreach (var fk in table.ForeignKeys)
            {
                var target = fk.ToColumn.Length == 0 ? fk.ToTable : $"{fk.ToTable}.{fk.ToColumn}";
                var link = new ExplorerItem($"{fk.FromColumn} → {target}", ExplorerItemKind.ReferenceLink, ExplorerIcon.ManyToOne)
                {
                    ToolTipText = $"Foreign key: {table.Name}.{fk.FromColumn} references {target}",
                    SqlName = fk.FromColumn,
                    DragText = DynamicContextSourceGenerator.ContextPropertyName(fk.ToTable),
                };
                children.Add(link);
                relationshipLinks.Add((link, fk));
            }

            items.Add(new ExplorerItem(table.Name, ExplorerItemKind.QueryableObject, ExplorerIcon.Table)
            {
                // IsEnumerable enables the host's query-snippet context menu
                // (e.g. "Authors.Take(100)") for this node; without it the
                // Schema Explorer node is inert for querying.
                IsEnumerable = true,
                DragText = DynamicContextSourceGenerator.ContextPropertyName(table.Name),
                ToolTipText = DynamicContextSourceGenerator.EntityInterfaceName(table.Name),
                SqlName = table.Name,
                Children = children,
            });
        }

        // Wire each relationship item to its principal table node when present, so
        // the host can navigate from the dependent table to the referenced schema.
        var itemsByTable = new Dictionary<string, ExplorerItem>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in items)
        {
            if (!string.IsNullOrEmpty(item.SqlName))
                itemsByTable[item.SqlName] = item;
        }

        foreach (var (child, fk) in relationshipLinks)
        {
            if (itemsByTable.TryGetValue(fk.ToTable, out var target))
                child.HyperlinkTarget = target;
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
                        SqlName = entityProperty
                            .GetCustomAttributes(typeof(System.ComponentModel.DataAnnotations.Schema.ColumnAttribute), inherit: true)
                            .OfType<System.ComponentModel.DataAnnotations.Schema.ColumnAttribute>()
                            .Select(attr => attr.Name)
                            .FirstOrDefault(name => !string.IsNullOrEmpty(name)) ?? entityProperty.Name,
                        SqlTypeDeclaration = entityProperty.PropertyType.Name,
                    });
                }

                items.Add(new ExplorerItem(property.Name, ExplorerItemKind.QueryableObject, ExplorerIcon.Table)
                {
                    // See BuildSchemaExplorer: IsEnumerable enables the host's
                    // query-snippet context menu for this node.
                    IsEnumerable = true,
                    DragText = property.Name,
                    ToolTipText = entityType.Name,
                    SqlName = entityType
                        .GetCustomAttributes(typeof(SqlTableAttribute), inherit: true)
                        .OfType<SqlTableAttribute>()
                        .Select(attr => attr.Name)
                        .FirstOrDefault(name => !string.IsNullOrEmpty(name)),
                    Children = children,
                });
            }

            if (items.Count > 0)
                return items;
        }

        NextormConnectionConfig? config = null;
        try
        {
            config = RequireConfig(cxInfo, mode);
            try
            {
                var tables = config.IsPostgres
                    ? PostgresSchemaReader.Read(config.ConnectionString, config.PostgresSchema)
                    : SqliteSchemaReader.Read(config.ConnectionString);
                return BuildSchemaExplorer(tables);
            }
            catch (Exception ex) when (ex is SqliteException or NpgsqlException)
            {
                // An unreachable database is a connection failure, not an empty
                // schema: surface it as such instead of showing no tables.
                Log($"GetSchema({mode}) fallback connection failed: {SqlTranslationInterceptor.FormatFailureSummary(ex)} database={config.DatabaseFile}");
                throw ConnectionFailure(mode, config, ex);
            }
        }
        catch (InvalidOperationException)
        {
            // ConnectionFailure / RequireConfig errors already carry the
            // user-facing phase distinction; let them reach the host.
            throw;
        }
        catch (ArgumentException ex)
        {
            Log($"GetSchema({mode}) fallback configuration failed: {SqlTranslationInterceptor.FormatFailureSummary(ex)}");
            throw HostFacingConnectionError(
                $"Nextorm ({mode}): connection configuration error — {FormatConfigurationError(ex)}. Fix the settings in the connection dialog.");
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
            WriteSqlLogCore(sql);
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
            WriteLogCore(message);
        }
        catch
        {
            // Logging must never break a driver call.
        }
    }

    // The host-touching calls live in their own methods: JIT-compiling Log/LogSql
    // themselves must not require the LINQPad runtime assembly, or a missing host
    // assembly would throw before the try above could catch it. As separate
    // callees, an unavailable host assembly faults at the call site — inside the
    // try — and is swallowed like any other logging failure.
    private static void WriteLogCore(string message)
        => DataContextDriver.WriteToLog(message, LogFileName);

    private static void WriteSqlLogCore(string sql)
        => DataContextDriver.WriteToLog(sql, "nextorm-linqpad-sql.log");
}
