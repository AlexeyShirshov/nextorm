using System.Xml.Linq;
using Microsoft.Data.Sqlite;
using NextORM.Core;
using NextORM.Sqlite;

namespace NextORM.LINQPad;

/// <summary>
/// The provider and connection settings stored in a LINQPad connection for the Nextorm driver.
/// Only SQLite is supported by this increment; an unknown provider fails with a clear error
/// instead of being silently treated as SQLite.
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

    private NextormConnectionConfig(string databaseFile, string connectionString, bool showParameterValues, SqliteOpenMode openMode)
    {
        DatabaseFile = databaseFile;
        ConnectionString = connectionString;
        ShowParameterValues = showParameterValues;
        OpenMode = openMode;
    }

    /// <summary>The provider short name (<c>sqlite</c>).</summary>
    public string Provider => SqliteProvider;

    /// <summary>The SQLite data source (database file path) from the connection settings.</summary>
    public string DatabaseFile { get; }

    /// <summary>
    /// The normalized SQLite connection string: the data source plus every configured option,
    /// with an explicit <c>Mode=ReadWrite</c> default for file-backed databases that carry no
    /// mode (open existing; never silently create).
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
        return new NextormConnectionConfig(builder.DataSource, builder.ToString(), showParameterValues: false, builder.Mode);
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
        return new NextormConnectionConfig(builder.DataSource, builder.ToString(), showParameterValues, builder.Mode);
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
        return new NextormConnectionConfig(builder.DataSource, builder.ToString(), showParameterValues: false, builder.Mode);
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
    /// <exception cref="InvalidOperationException">A provider other than SQLite is configured, or the opt-in element is not a boolean.</exception>
    /// <exception cref="ArgumentException">A configured connection string is invalid or carries an unsupported option.</exception>
    internal static NextormConnectionConfig? TryParse(XElement? driverData, string? customConnectionString, string? databaseName)
    {
        var provider = driverData?.Element("Provider")?.Value?.Trim();
        if (!string.IsNullOrEmpty(provider) && !string.Equals(provider, SqliteProvider, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"Nextorm LINQPad driver: provider '{provider}' is not supported by this increment; only 'sqlite' is configured.");
        }

        var showParameterValues = ParseShowParameterValues(driverData);

        var connectionString = driverData?.Element("ConnectionString")?.Value?.Trim();
        if (string.IsNullOrEmpty(connectionString) && !string.IsNullOrWhiteSpace(customConnectionString))
            connectionString = customConnectionString.Trim();
        if (!string.IsNullOrEmpty(connectionString))
            return FromConnectionString(connectionString).WithShowParameterValues(showParameterValues);

        var path = driverData?.Element("DatabaseFile")?.Value?.Trim();
        if (string.IsNullOrEmpty(path) && !string.IsNullOrWhiteSpace(databaseName))
            path = databaseName.Trim();
        if (string.IsNullOrEmpty(path))
            return null;

        return ForPath(path).WithShowParameterValues(showParameterValues);
    }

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
            : new NextormConnectionConfig(DatabaseFile, ConnectionString, showParameterValues, OpenMode);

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
    /// Creates a SQLite <see cref="IDataContext"/> for a connection string or database file
    /// path. The caller owns the returned context and must dispose it.
    /// </summary>
    /// <param name="connectionStringOrPath">A SQLite connection string or a bare file path.</param>
    /// <returns>The created context.</returns>
    public static IDataContext Create(string connectionStringOrPath)
    {
        var config = NextormConnectionConfig.ForSqlite(connectionStringOrPath);
        var builder = new DataContextBuilder();
        builder.Factory = b => new SqliteDataContext(config.ConnectionString, b);
        return builder.CreateDataContext();
    }
}
