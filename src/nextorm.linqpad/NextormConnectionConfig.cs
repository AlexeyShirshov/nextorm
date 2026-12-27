using System.Xml.Linq;
using ClickHouse.Driver.ADO;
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
/// The provider and connection settings stored in a LINQPad connection for the Nextorm driver.
/// SQLite, PostgreSQL, SQL Server, MySQL, MariaDB and ClickHouse are supported; an unknown
/// provider fails with a clear error instead of being silently treated as SQLite.
/// </summary>
/// <remarks>
/// Connection options are preserved, never silently discarded: an explicit
/// <c>Mode=ReadOnly</c> (or any other keyword <see cref="SqliteConnectionStringBuilder"/>
/// accepts) stays in <see cref="ConnectionString"/> and is enforced by both context paths.
/// When no mode is configured for a file-backed database, the normalized string defaults to
/// <c>Mode=ReadWrite</c> — opening an existing database — rather than creating a new file.
/// Creation happens only when the caller explicitly configures <c>Mode=ReadWriteCreate</c>.
/// Stored file paths and connection strings stay distinct: a <c>DatabaseFile</c> value is
/// always treated as a path (even when it contains <c>=</c>) and serialized through
/// <see cref="SqliteConnectionStringBuilder"/>; only <c>ConnectionString</c> /
/// <c>CustomCxString</c> values are parsed as connection strings.
/// </remarks>
public sealed class NextormConnectionConfig
{
    internal const string SqliteProvider = "sqlite";
    internal const string PostgresProvider = "postgres";
    internal const string SqlServerProvider = "sqlserver";
    internal const string MySqlProvider = "mysql";
    internal const string MariaDbProvider = "mariadb";
    internal const string ClickHouseProvider = "clickhouse";
    internal const string DefaultPostgresSchema = "public";
    internal const string DefaultSqlServerSchema = "dbo";
    internal const string SupportedProvidersText =
        "'sqlite', 'postgres', 'sqlserver', 'mysql', 'mariadb' and 'clickhouse'";

    // Canonical (lowercased) keywords ClickHouse.Driver's builder consumes, including the
    // property-less Secure switch it honors. builder.Keys returns these lowercased forms.
    private static readonly HashSet<string> ClickHouseKeywords = new(StringComparer.Ordinal)
    {
        "host", "port", "database", "username", "password", "protocol", "path", "compression",
        "secure", "usesession", "sessionid", "usecustomdecimals", "useformdataparameters",
        "readstringsasbytearrays", "allowduplicatejsonkeys", "readbuffersize", "roles",
        "timeout", "jsonreadmode", "mapreadmode", "jsonwritemode", "acceptencoding",
    };

    private readonly string _provider;

    private NextormConnectionConfig(string provider, string databaseFile, string connectionString, bool showParameterValues, SqliteOpenMode openMode, string schema)
    {
        _provider = provider;
        DatabaseFile = databaseFile;
        ConnectionString = connectionString;
        ShowParameterValues = showParameterValues;
        OpenMode = openMode;
        Schema = schema;
    }

    /// <summary>The provider short name (<c>sqlite</c>, <c>postgres</c>, <c>sqlserver</c>, <c>mysql</c>, <c>mariadb</c> or <c>clickhouse</c>).</summary>
    public string Provider => _provider;

    internal bool IsPostgres => string.Equals(_provider, PostgresProvider, StringComparison.OrdinalIgnoreCase);

    internal bool IsSqlServer => string.Equals(_provider, SqlServerProvider, StringComparison.OrdinalIgnoreCase);

    internal bool IsMySql => string.Equals(_provider, MySqlProvider, StringComparison.OrdinalIgnoreCase);

    internal bool IsMariaDb => string.Equals(_provider, MariaDbProvider, StringComparison.OrdinalIgnoreCase);

    /// <summary>True for the two MySqlConnector-backed providers (MySQL and MariaDB).</summary>
    internal bool IsMySqlFamily => IsMySql || IsMariaDb;

    internal bool IsClickHouse => string.Equals(_provider, ClickHouseProvider, StringComparison.OrdinalIgnoreCase);

    /// <summary>Human-readable provider name for user-facing wording (<c>SQL Server</c>, <c>ClickHouse</c>, …).</summary>
    internal string ProviderDisplayName => ProviderDisplayNameFor(_provider);

    internal static string ProviderDisplayNameFor(string provider) => provider switch
    {
        SqliteProvider => "SQLite",
        PostgresProvider => "PostgreSQL",
        SqlServerProvider => "SQL Server",
        MySqlProvider => "MySQL",
        MariaDbProvider => "MariaDB",
        ClickHouseProvider => "ClickHouse",
        _ => provider,
    };

    /// <summary>
    /// The schema/database scope mapped by this connection: the PostgreSQL schema
    /// (<c>public</c> unless configured otherwise), the SQL Server schema (<c>dbo</c> by
    /// default), or the database name itself for MySQL/MariaDB/ClickHouse (those catalogs
    /// are filtered by database, which is their schema scope). Meaningless for SQLite.
    /// </summary>
    internal string Schema { get; }

    /// <summary>
    /// The PostgreSQL schema mapped by this connection. Kept as the historical name for
    /// <see cref="Schema"/>; meaningful only for the PostgreSQL provider.
    /// </summary>
    internal string PostgresSchema => Schema;

    /// <summary>
    /// The database identity from the connection settings: the SQLite data source (file
    /// path), or the database name for every server provider.
    /// </summary>
    public string DatabaseFile { get; }

    /// <summary>
    /// The normalized connection string for the configured provider. For SQLite: the data
    /// source plus every configured option, with an explicit <c>Mode=ReadWrite</c> default
    /// for file-backed databases that carry no mode (open existing; never silently create).
    /// For PostgreSQL: the <see cref="NpgsqlConnectionStringBuilder"/> normalization. For
    /// SQL Server, MySQL and MariaDB: the corresponding ADO.NET connection-string builder
    /// normalization. For ClickHouse: the ClickHouse connection-string builder normalization.
    /// </summary>
    public string ConnectionString { get; }

    /// <summary>
    /// Opt-in from the <c>ShowParameterValues</c> driver-data element: when true, the SQL
    /// translation tab shows raw bound parameter values for the session. The persisted driver
    /// log stays sanitized regardless.
    /// </summary>
    internal bool ShowParameterValues { get; }

    /// <summary>
    /// The effective SQLite access mode after defaulting (an unconfigured file-backed
    /// database reports <see cref="SqliteOpenMode.ReadWrite"/>). The connection dialog
    /// seeds its access-mode selection from this value so editing a saved connection
    /// never silently widens or narrows its restriction.
    /// </summary>
    internal SqliteOpenMode OpenMode { get; }

    /// <summary>
    /// Creates a config for a SQLite database file path, or for a connection string carrying a
    /// <c>Data Source</c> entry. Prefer <see cref="ForPath(string)"/> / the stored-element paths in
    /// <c>TryParse</c> when the input kind is known: a path containing <c>=</c> is ambiguous
    /// through this compatibility entry point and is parsed as a connection string.
    /// </summary>
    /// <param name="databaseFileOrConnectionString">A file path or a SQLite connection string.</param>
    /// <returns>The parsed config, with connection options preserved.</returns>
    /// <exception cref="ArgumentException">The value is empty, carries no data source, or carries an unsupported option.</exception>
    public static NextormConnectionConfig ForSqlite(string databaseFileOrConnectionString)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseFileOrConnectionString);
        var value = databaseFileOrConnectionString.Trim();
        return value.Contains('=') ? FromConnectionString(value) : ForPath(value);
    }

    /// <summary>
    /// Creates a config for a bare database file path. The path is data, never a connection
    /// string: it is serialized through <see cref="SqliteConnectionStringBuilder"/> and opens
    /// with <c>Mode=ReadWrite</c> (existing database) unless the data source is a memory or
    /// URI database.
    /// </summary>
    /// <param name="path">The SQLite database file path.</param>
    /// <returns>The parsed config.</returns>
    /// <exception cref="ArgumentException">The path is empty.</exception>
    internal static NextormConnectionConfig ForPath(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var builder = new SqliteConnectionStringBuilder { DataSource = CanonPath(path) };
        ApplyDefaultMode(builder, modeExplicitlyConfigured: false);
        return new NextormConnectionConfig(SqliteProvider, builder.DataSource, builder.ToString(), showParameterValues: false, builder.Mode, DefaultPostgresSchema);
    }

    /// <summary>
    /// Creates a config for a bare database file path with an explicitly chosen access
    /// mode and SQL-tab opt-in — the connection dialog's factory. The chosen mode is
    /// preserved exactly (the dialog validates that a non-creating mode only saves for
    /// an existing file); nothing is defaulted or widened behind the user's choice.
    /// </summary>
    /// <param name="path">The SQLite database file path.</param>
    /// <param name="mode">The access mode selected in the dialog.</param>
    /// <param name="showParameterValues">The SQL-tab opt-in selected in the dialog.</param>
    /// <returns>The parsed config.</returns>
    /// <exception cref="ArgumentException">The path is empty.</exception>
    internal static NextormConnectionConfig ForPath(string path, SqliteOpenMode mode, bool showParameterValues)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var builder = new SqliteConnectionStringBuilder { DataSource = CanonPath(path), Mode = mode };
        return new NextormConnectionConfig(SqliteProvider, builder.DataSource, builder.ToString(), showParameterValues, builder.Mode, DefaultPostgresSchema);
    }

    /// <summary>
    /// Creates a config from a SQLite connection string, preserving every supported option
    /// (including an explicit access mode) and rejecting unsupported keywords clearly.
    /// </summary>
    /// <param name="connectionString">The SQLite connection string.</param>
    /// <returns>The parsed config.</returns>
    /// <exception cref="ArgumentException">The string is invalid, carries no data source, or carries an unsupported option.</exception>
    internal static NextormConnectionConfig FromConnectionString(string connectionString)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        SqliteConnectionStringBuilder builder;
        try
        {
            builder = new SqliteConnectionStringBuilder(connectionString.Trim());
        }
        catch (ArgumentException ex)
        {
            // No InnerException: this argument error may reach host-facing surfaces,
            // which describe it through the sanitized FormatConfigurationError wording.
            throw new ArgumentException($"Invalid or unsupported SQLite connection string option: {ex.Message}", nameof(connectionString));
        }

        if (string.IsNullOrWhiteSpace(builder.DataSource))
            throw new ArgumentException("The SQLite connection string has no 'Data Source' entry.", nameof(connectionString));

        ApplyDefaultMode(builder, HasModeKeyword(connectionString));
        return new NextormConnectionConfig(SqliteProvider, builder.DataSource, builder.ToString(), showParameterValues: false, builder.Mode, DefaultPostgresSchema);
    }

    /// <summary>
    /// Creates a config for a PostgreSQL connection string. The connection string follows
    /// Npgsql syntax (<c>Host=...;Database=...;Username=...;Password=...</c>); every option
    /// the builder accepts is preserved in <see cref="ConnectionString"/>.
    /// </summary>
    /// <param name="connectionString">The PostgreSQL connection string.</param>
    /// <returns>The parsed config, mapped to the <c>public</c> schema by default.</returns>
    /// <exception cref="ArgumentException">The string is invalid, carries no database, or carries an unsupported option.</exception>
    public static NextormConnectionConfig ForPostgres(string connectionString)
        => FromPostgresConnectionString(connectionString);

    internal static NextormConnectionConfig ForPostgres(string connectionString, string? schema, bool showParameterValues)
    {
        var config = FromPostgresConnectionString(connectionString);
        var normalizedSchema = string.IsNullOrWhiteSpace(schema) ? DefaultPostgresSchema : schema.Trim();
        return new NextormConnectionConfig(
            PostgresProvider, config.DatabaseFile, config.ConnectionString,
            showParameterValues, config.OpenMode, normalizedSchema);
    }

    /// <summary>
    /// Creates a config from a PostgreSQL (Npgsql) connection string, preserving every
    /// option the builder accepts and rejecting unsupported keywords clearly.
    /// </summary>
    /// <param name="connectionString">The PostgreSQL connection string.</param>
    /// <returns>The parsed config.</returns>
    /// <exception cref="ArgumentException">The string is invalid, carries no database, or carries an unsupported option.</exception>
    internal static NextormConnectionConfig FromPostgresConnectionString(string connectionString)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        NpgsqlConnectionStringBuilder builder;
        try
        {
            builder = new NpgsqlConnectionStringBuilder(connectionString.Trim());
        }
        catch (ArgumentException ex)
        {
            // No InnerException: this argument error may reach host-facing surfaces,
            // which describe it through the sanitized FormatConfigurationError wording.
            throw new ArgumentException($"Invalid or unsupported PostgreSQL connection string option: {ex.Message}", nameof(connectionString));
        }

        if (string.IsNullOrWhiteSpace(builder.Database))
            throw new ArgumentException("The PostgreSQL connection string has no 'Database' entry.", nameof(connectionString));

        return new NextormConnectionConfig(PostgresProvider, builder.Database, builder.ToString(), showParameterValues: false, SqliteOpenMode.ReadWrite, DefaultPostgresSchema);
    }

    /// <summary>
    /// Creates a config for a SQL Server connection string. The connection string follows
    /// SqlClient syntax (<c>Server=...;Database=...;User Id=...;Password=...</c>); every
    /// option the builder accepts is preserved in <see cref="ConnectionString"/>.
    /// </summary>
    /// <param name="connectionString">The SQL Server connection string.</param>
    /// <returns>The parsed config, mapped to the <c>dbo</c> schema by default.</returns>
    /// <exception cref="ArgumentException">The string is invalid, carries no database, or carries an unsupported option.</exception>
    public static NextormConnectionConfig ForSqlServer(string connectionString)
        => FromSqlServerConnectionString(connectionString);

    internal static NextormConnectionConfig ForSqlServer(string connectionString, string? schema, bool showParameterValues)
    {
        var config = FromSqlServerConnectionString(connectionString);
        var normalizedSchema = string.IsNullOrWhiteSpace(schema) ? DefaultSqlServerSchema : schema.Trim();
        return new NextormConnectionConfig(
            SqlServerProvider, config.DatabaseFile, config.ConnectionString,
            showParameterValues, config.OpenMode, normalizedSchema);
    }

    /// <summary>
    /// Creates a config from a SQL Server (SqlClient) connection string, preserving every
    /// option the builder accepts and rejecting unsupported keywords clearly.
    /// </summary>
    /// <param name="connectionString">The SQL Server connection string.</param>
    /// <returns>The parsed config.</returns>
    /// <exception cref="ArgumentException">The string is invalid, carries no database, or carries an unsupported option.</exception>
    internal static NextormConnectionConfig FromSqlServerConnectionString(string connectionString)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        SqlConnectionStringBuilder builder;
        try
        {
            builder = new SqlConnectionStringBuilder(connectionString.Trim());
        }
        catch (ArgumentException ex)
        {
            // No InnerException: this argument error may reach host-facing surfaces,
            // which describe it through the sanitized FormatConfigurationError wording.
            throw new ArgumentException($"Invalid or unsupported SQL Server connection string option: {ex.Message}", nameof(connectionString));
        }

        if (string.IsNullOrWhiteSpace(builder.InitialCatalog))
            throw new ArgumentException("The SQL Server connection string has no 'Database' entry.", nameof(connectionString));

        return new NextormConnectionConfig(SqlServerProvider, builder.InitialCatalog, builder.ToString(), showParameterValues: false, SqliteOpenMode.ReadWrite, DefaultSqlServerSchema);
    }

    /// <summary>
    /// Creates a config for a MySQL connection string. The connection string follows
    /// MySqlConnector syntax (<c>Server=...;Database=...;User ID=...;Password=...</c>);
    /// every option the builder accepts is preserved in <see cref="ConnectionString"/>.
    /// </summary>
    /// <param name="connectionString">The MySQL connection string.</param>
    /// <returns>The parsed config.</returns>
    /// <exception cref="ArgumentException">The string is invalid, carries no database, or carries an unsupported option.</exception>
    public static NextormConnectionConfig ForMySql(string connectionString)
        => FromMySqlConnectionString(connectionString, mariadb: false);

    internal static NextormConnectionConfig ForMySql(string connectionString, bool showParameterValues)
        => FromMySqlConnectionString(connectionString, mariadb: false).WithShowParameterValues(showParameterValues);

    /// <summary>
    /// Creates a config for a MariaDB connection string (MySqlConnector syntax, exactly as
    /// for <see cref="ForMySql(string)"/>). MariaDB is its own provider value: it shares the
    /// MySqlConnector connection type but renders through the MariaDB dialect and context.
    /// </summary>
    /// <param name="connectionString">The MariaDB connection string.</param>
    /// <returns>The parsed config.</returns>
    /// <exception cref="ArgumentException">The string is invalid, carries no database, or carries an unsupported option.</exception>
    public static NextormConnectionConfig ForMariaDb(string connectionString)
        => FromMySqlConnectionString(connectionString, mariadb: true);

    internal static NextormConnectionConfig ForMariaDb(string connectionString, bool showParameterValues)
        => FromMySqlConnectionString(connectionString, mariadb: true).WithShowParameterValues(showParameterValues);

    /// <summary>
    /// Creates a config from a MySQL-family (MySqlConnector) connection string for the given
    /// provider, preserving every option the builder accepts and rejecting unsupported
    /// keywords clearly. The catalog scope is the database named in the string.
    /// </summary>
    /// <param name="connectionString">The MySQL or MariaDB connection string.</param>
    /// <param name="mariadb">Whether the config is for MariaDB (<see langword="true"/>) or MySQL (<see langword="false"/>).</param>
    /// <returns>The parsed config.</returns>
    /// <exception cref="ArgumentException">The string is invalid, carries no database, or carries an unsupported option.</exception>
    internal static NextormConnectionConfig FromMySqlConnectionString(string connectionString, bool mariadb)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        var provider = mariadb ? MariaDbProvider : MySqlProvider;
        var displayName = ProviderDisplayNameFor(provider);
        MySqlConnectionStringBuilder builder;
        try
        {
            builder = new MySqlConnectionStringBuilder(connectionString.Trim());
        }
        catch (ArgumentException ex)
        {
            // No InnerException: this argument error may reach host-facing surfaces,
            // which describe it through the sanitized FormatConfigurationError wording.
            throw new ArgumentException($"Invalid or unsupported {displayName} connection string option: {ex.Message}", nameof(connectionString));
        }

        if (string.IsNullOrWhiteSpace(builder.Database))
            throw new ArgumentException($"The {displayName} connection string has no 'Database' entry.", nameof(connectionString));

        return new NextormConnectionConfig(provider, builder.Database, builder.ToString(), showParameterValues: false, SqliteOpenMode.ReadWrite, builder.Database);
    }

    /// <summary>
    /// Creates a config for a ClickHouse connection string. The connection string follows
    /// ClickHouse.Driver syntax (<c>Host=...;Port=8123;Database=...;Username=...;Password=...</c>);
    /// every option the builder accepts is preserved in <see cref="ConnectionString"/>.
    /// </summary>
    /// <param name="connectionString">The ClickHouse connection string.</param>
    /// <returns>The parsed config (database scope <c>default</c> when none is named).</returns>
    /// <exception cref="ArgumentException">The string is invalid or carries an unsupported option.</exception>
    public static NextormConnectionConfig ForClickHouse(string connectionString)
        => FromClickHouseConnectionString(connectionString);

    internal static NextormConnectionConfig ForClickHouse(string connectionString, bool showParameterValues)
        => FromClickHouseConnectionString(connectionString).WithShowParameterValues(showParameterValues);

    /// <summary>
    /// Creates a config from a ClickHouse (ClickHouse.Driver) connection string, preserving
    /// every option the builder accepts and rejecting unsupported keywords clearly.
    /// </summary>
    /// <param name="connectionString">The ClickHouse connection string.</param>
    /// <returns>The parsed config.</returns>
    /// <exception cref="ArgumentException">The string is invalid or carries an unsupported option.</exception>
    internal static NextormConnectionConfig FromClickHouseConnectionString(string connectionString)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        ClickHouseConnectionStringBuilder builder;
        try
        {
            builder = new ClickHouseConnectionStringBuilder(connectionString.Trim());
        }
        catch (ArgumentException ex)
        {
            // No InnerException: this argument error may reach host-facing surfaces,
            // which describe it through the sanitized FormatConfigurationError wording.
            throw new ArgumentException($"Invalid or unsupported ClickHouse connection string option: {ex.Message}", nameof(connectionString));
        }

        // ClickHouse.Driver's builder retains unknown keywords instead of rejecting them
        // (unlike the other providers' builders), so a mistyped option would be silently
        // carried into the normalized string and ignored at connect time. Reject anything
        // outside the canonical keyword set the builder actually consumes — the same
        // fail-clearly contract every other provider gets from its builder.
        foreach (var key in builder.Keys)
        {
            if (!ClickHouseKeywords.Contains(key))
                throw new ArgumentException($"Invalid or unsupported ClickHouse connection string option: '{key}'", nameof(connectionString));
        }

        var database = string.IsNullOrWhiteSpace(builder.Database) ? "default" : builder.Database;
        return new NextormConnectionConfig(ClickHouseProvider, database, builder.ToString(), showParameterValues: false, SqliteOpenMode.ReadWrite, database);
    }

    /// <summary>
    /// Reads the config from LINQPad connection data. Precedence: a stored
    /// <c>ConnectionString</c> element wins over <c>CustomCxString</c> (both are connection
    /// strings, parsed with options preserved); then <c>DatabaseFile</c>, then the database
    /// name (both are paths, treated as paths even when they contain <c>=</c>).
    /// </summary>
    /// <param name="driverData">The connection's driver data element, if any.</param>
    /// <param name="customConnectionString">The connection's custom connection string, if any.</param>
    /// <param name="databaseName">The connection's database name, if any.</param>
    /// <returns>The parsed config, or <see langword="null"/> when nothing is configured.</returns>
    /// <exception cref="InvalidOperationException">An unsupported provider is configured, or the opt-in element is not a boolean.</exception>
    /// <exception cref="ArgumentException">A configured connection string is invalid or carries an unsupported option.</exception>
    internal static NextormConnectionConfig? TryParse(XElement? driverData, string? customConnectionString, string? databaseName)
    {
        var provider = ResolveProvider(driverData?.Element("Provider")?.Value?.Trim());

        var showParameterValues = ParseShowParameterValues(driverData);

        var connectionString = driverData?.Element("ConnectionString")?.Value?.Trim();
        if (string.IsNullOrEmpty(connectionString) && !string.IsNullOrWhiteSpace(customConnectionString))
            connectionString = customConnectionString.Trim();
        if (!string.IsNullOrEmpty(connectionString))
        {
            var parsed = provider switch
            {
                PostgresProvider => FromPostgresConnectionString(connectionString).WithSchema(StoredSchema(driverData, DefaultPostgresSchema)),
                SqlServerProvider => FromSqlServerConnectionString(connectionString).WithSchema(StoredSchema(driverData, DefaultSqlServerSchema)),
                MySqlProvider => FromMySqlConnectionString(connectionString, mariadb: false),
                MariaDbProvider => FromMySqlConnectionString(connectionString, mariadb: true),
                ClickHouseProvider => FromClickHouseConnectionString(connectionString),
                _ => FromConnectionString(connectionString),
            };
            return parsed.WithShowParameterValues(showParameterValues);
        }

        var path = driverData?.Element("DatabaseFile")?.Value?.Trim();
        if (string.IsNullOrEmpty(path) && !string.IsNullOrWhiteSpace(databaseName))
            path = databaseName.Trim();
        if (string.IsNullOrEmpty(path))
            return null;

        if (provider != SqliteProvider)
        {
            // A server connection cannot be reconstructed from a bare database name:
            // host, credentials and options live in the connection string the dialog stores.
            var displayName = ProviderDisplayNameFor(provider);
            throw new ArgumentException(
                $"The {displayName} provider requires a connection string; a bare database name is not enough. Configure the full {displayName} connection string in the connection dialog.",
                nameof(databaseName));
        }

        return ForPath(path).WithShowParameterValues(showParameterValues);
    }

    private static string ResolveProvider(string? provider)
    {
        if (string.IsNullOrEmpty(provider) || string.Equals(provider, SqliteProvider, StringComparison.OrdinalIgnoreCase))
            return SqliteProvider;
        if (string.Equals(provider, PostgresProvider, StringComparison.OrdinalIgnoreCase)
            || string.Equals(provider, "postgresql", StringComparison.OrdinalIgnoreCase)
            || string.Equals(provider, "pg", StringComparison.OrdinalIgnoreCase))
            return PostgresProvider;
        if (string.Equals(provider, SqlServerProvider, StringComparison.OrdinalIgnoreCase)
            || string.Equals(provider, "mssql", StringComparison.OrdinalIgnoreCase))
            return SqlServerProvider;
        if (string.Equals(provider, MySqlProvider, StringComparison.OrdinalIgnoreCase))
            return MySqlProvider;
        if (string.Equals(provider, MariaDbProvider, StringComparison.OrdinalIgnoreCase))
            return MariaDbProvider;
        if (string.Equals(provider, ClickHouseProvider, StringComparison.OrdinalIgnoreCase))
            return ClickHouseProvider;

        throw new InvalidOperationException(
            $"Nextorm LINQPad driver: provider '{provider}' is not supported by this increment; only {SupportedProvidersText} are supported.");
    }

    private static string StoredSchema(XElement? driverData, string defaultValue)
    {
        var schema = driverData?.Element("Schema")?.Value?.Trim();
        return string.IsNullOrWhiteSpace(schema) ? defaultValue : schema;
    }

    private NextormConnectionConfig WithSchema(string schema)
        => string.Equals(Schema, schema, StringComparison.Ordinal)
            ? this
            : new NextormConnectionConfig(_provider, DatabaseFile, ConnectionString, ShowParameterValues, OpenMode, schema);

    /// <summary>
    /// Extracts the SQLite data source (file path) from a connection string, or returns the
    /// trimmed value unchanged when it is not a connection string. Used by the schema reader,
    /// which always opens the database read-only; connection configuration itself goes through
    /// <see cref="ForPath(string)"/> / <see cref="FromConnectionString(string)"/> so options
    /// are preserved.
    /// </summary>
    /// <param name="connectionStringOrPath">A SQLite connection string or a bare file path.</param>
    /// <returns>The database file path.</returns>
    /// <exception cref="ArgumentException">The value carries a connection-string shape but no data source.</exception>
    internal static string ExtractDataSource(string connectionStringOrPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionStringOrPath);
        var value = connectionStringOrPath.Trim();
        if (value.Contains('='))
        {
            var builder = new SqliteConnectionStringBuilder(value);
            if (string.IsNullOrWhiteSpace(builder.DataSource))
                throw new ArgumentException("The SQLite connection string has no 'Data Source' entry.", nameof(connectionStringOrPath));
            return builder.DataSource;
        }

        return CanonPath(value);
    }

    internal void WriteTo(XElement driverData)
    {
        // The host-facing write lives in NextormDriverSupport because IConnectionInfo is a
        // LINQPad type; this helper only maintains the DriverData element itself.
        SetElement(driverData, "Provider", Provider);
        SetElement(driverData, "DatabaseFile", DatabaseFile);
        SetElement(driverData, "ConnectionString", ConnectionString);
        if (IsPostgres || IsSqlServer)
            SetElement(driverData, "Schema", Schema);
        else
            driverData.Element("Schema")?.Remove();
        if (ShowParameterValues)
            SetElement(driverData, "ShowParameterValues", "true");
        else
            driverData.Element("ShowParameterValues")?.Remove();
    }

    private static void SetElement(XElement parent, string name, string value)
    {
        var element = parent.Element(name);
        if (element is null)
            parent.Add(new XElement(name, value));
        else
            element.Value = value;
    }

    private NextormConnectionConfig WithShowParameterValues(bool showParameterValues)
        => showParameterValues == ShowParameterValues
            ? this
            : new NextormConnectionConfig(_provider, DatabaseFile, ConnectionString, showParameterValues, OpenMode, Schema);

    private static bool ParseShowParameterValues(XElement? driverData)
    {
        var raw = driverData?.Element("ShowParameterValues")?.Value?.Trim();
        if (string.IsNullOrEmpty(raw))
            return false;
        if (bool.TryParse(raw, out var parsed))
            return parsed;
        throw new InvalidOperationException(
            $"Nextorm LINQPad driver: ShowParameterValues '{raw}' is not a valid boolean; use 'true' to opt in to raw parameter values in the SQL translation tab.");
    }

    private static void ApplyDefaultMode(SqliteConnectionStringBuilder builder, bool modeExplicitlyConfigured)
    {
        // An explicitly configured mode (including ReadOnly) is preserved untouched. An
        // unconfigured file-backed database opens existing (ReadWrite) instead of the
        // Microsoft.Data.Sqlite creation default (ReadWriteCreate). The builder registers a
        // default Mode keyword, so explicitness is detected on the raw string, not ContainsKey.
        if (!modeExplicitlyConfigured && IsFileBacked(builder.DataSource))
            builder.Mode = SqliteOpenMode.ReadWrite;
    }

    private static bool HasModeKeyword(string connectionString)
    {
        // Keyword at the start of the string or after a ';', case-insensitive, spaces tolerated.
        var i = 0;
        while (i < connectionString.Length)
        {
            var start = i;
            while (i < connectionString.Length && connectionString[i] != '=' && connectionString[i] != ';')
                i++;
            if (i < connectionString.Length && connectionString[i] == '=')
            {
                var keyword = connectionString[start..i].Trim();
                if (string.Equals(keyword, "Mode", StringComparison.OrdinalIgnoreCase))
                    return true;
                while (i < connectionString.Length && connectionString[i] != ';')
                {
                    if (connectionString[i] == '"' || connectionString[i] == '\'')
                    {
                        var quote = connectionString[i++];
                        while (i < connectionString.Length && connectionString[i] != quote)
                            i++;
                        if (i < connectionString.Length)
                            i++;
                    }
                    else
                    {
                        i++;
                    }
                }
            }

            if (i < connectionString.Length && connectionString[i] == ';')
                i++;
        }

        return false;
    }

    private static bool IsFileBacked(string? dataSource)
        => !string.IsNullOrWhiteSpace(dataSource)
            && !string.Equals(dataSource, ":memory:", StringComparison.OrdinalIgnoreCase)
            && !dataSource.StartsWith("file:", StringComparison.OrdinalIgnoreCase);

    private static string CanonPath(string value) => value.Trim().Trim('\'', '"');
}

/// <summary>
/// Creates Nextorm SQLite contexts from the connection string the driver passes to a typed
/// context constructor. Dynamic contexts generated by this driver and static user contexts
/// share this factory so both modes open the configured database the same way, with every
/// configured connection option (including an explicit access mode) preserved.
/// </summary>
public static class NextormSqliteContextFactory
{
    /// <summary>
    /// Creates a SQLite <see cref="IDataSession"/> for a connection string or database file
    /// path. The caller owns the returned context and must dispose it.
    /// </summary>
    /// <param name="connectionStringOrPath">A SQLite connection string or a bare file path.</param>
    /// <returns>The created context.</returns>
    public static IDataSession Create(string connectionStringOrPath)
    {
        var config = NextormConnectionConfig.ForSqlite(connectionStringOrPath);
        var builder = new DataSessionBuilder();
        builder.SessionFactory = b => new SqliteDataSession(config.ConnectionString, b);
        return builder.CreateDataSession();
    }
}

/// <summary>
/// Creates Nextorm PostgreSQL contexts from the connection string the driver passes to a
/// typed context constructor. Dynamic contexts generated by this driver and static user
/// contexts share this factory so both modes open the configured PostgreSQL database the
/// same way, with every configured connection option preserved.
/// </summary>
public static class NextormPostgresContextFactory
{
    /// <summary>
    /// Creates a PostgreSQL <see cref="IDataSession"/> for a connection string. The caller
    /// owns the returned context and must dispose it.
    /// </summary>
    /// <param name="connectionString">A PostgreSQL (Npgsql) connection string.</param>
    /// <returns>The created context.</returns>
    public static IDataSession Create(string connectionString)
    {
        var config = NextormConnectionConfig.ForPostgres(connectionString);
        var builder = new DataSessionBuilder();
        builder.SessionFactory = b => new PostgresDataSession(config.ConnectionString, b);
        return builder.CreateDataSession();
    }
}

/// <summary>
/// Creates Nextorm SQL Server contexts from the connection string the driver passes to a
/// typed context constructor. Dynamic contexts generated by this driver and static user
/// contexts share this factory so both modes open the configured SQL Server database the
/// same way, with every configured connection option preserved.
/// </summary>
public static class NextormSqlServerContextFactory
{
    /// <summary>
    /// Creates a SQL Server <see cref="IDataSession"/> for a connection string. The caller
    /// owns the returned context and must dispose it.
    /// </summary>
    /// <param name="connectionString">A SQL Server (SqlClient) connection string.</param>
    /// <returns>The created context.</returns>
    public static IDataSession Create(string connectionString)
    {
        var config = NextormConnectionConfig.ForSqlServer(connectionString);
        var builder = new DataSessionBuilder();
        builder.SessionFactory = b => new SqlServerDataSession(config.ConnectionString, b);
        return builder.CreateDataSession();
    }
}

/// <summary>
/// Creates Nextorm MySQL contexts from the connection string the driver passes to a typed
/// context constructor. Dynamic contexts generated by this driver and static user contexts
/// share this factory so both modes open the configured MySQL database the same way, with
/// every configured connection option preserved.
/// </summary>
public static class NextormMySqlContextFactory
{
    /// <summary>
    /// Creates a MySQL <see cref="IDataSession"/> for a connection string. The caller owns
    /// the returned context and must dispose it.
    /// </summary>
    /// <param name="connectionString">A MySQL (MySqlConnector) connection string.</param>
    /// <returns>The created context.</returns>
    public static IDataSession Create(string connectionString)
    {
        var config = NextormConnectionConfig.ForMySql(connectionString);
        var builder = new DataSessionBuilder();
        builder.SessionFactory = b => new MySqlDataSession(config.ConnectionString, b);
        return builder.CreateDataSession();
    }
}

/// <summary>
/// Creates Nextorm MariaDB contexts from the connection string the driver passes to a typed
/// context constructor. Dynamic contexts generated by this driver and static user contexts
/// share this factory so both modes open the configured MariaDB database the same way, with
/// every configured connection option preserved. MariaDB is distinct from MySQL: it shares
/// the MySqlConnector connection type but uses the MariaDB dialect and context type.
/// </summary>
public static class NextormMariaDbContextFactory
{
    /// <summary>
    /// Creates a MariaDB <see cref="IDataSession"/> for a connection string. The caller owns
    /// the returned context and must dispose it.
    /// </summary>
    /// <param name="connectionString">A MariaDB (MySqlConnector) connection string.</param>
    /// <returns>The created context.</returns>
    public static IDataSession Create(string connectionString)
    {
        var config = NextormConnectionConfig.ForMariaDb(connectionString);
        var builder = new DataSessionBuilder();
        builder.SessionFactory = b => new MariaDbDataSession(config.ConnectionString, b);
        return builder.CreateDataSession();
    }
}

/// <summary>
/// Creates Nextorm ClickHouse contexts from the connection string the driver passes to a
/// typed context constructor. Dynamic contexts generated by this driver and static user
/// contexts share this factory so both modes open the configured ClickHouse database the
/// same way, with every configured connection option preserved.
/// </summary>
public static class NextormClickHouseContextFactory
{
    /// <summary>
    /// Creates a ClickHouse <see cref="IDataSession"/> for a connection string. The caller
    /// owns the returned context and must dispose it.
    /// </summary>
    /// <param name="connectionString">A ClickHouse (ClickHouse.Driver) connection string.</param>
    /// <returns>The created context.</returns>
    public static IDataSession Create(string connectionString)
    {
        var config = NextormConnectionConfig.ForClickHouse(connectionString);
        var builder = new DataSessionBuilder();
        builder.SessionFactory = b => new ClickHouseDataSession(config.ConnectionString, b);
        return builder.CreateDataSession();
    }
}
