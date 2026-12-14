using System.Collections.Concurrent;
using System.Data.Common;
using NextORM.Core;

namespace NextORM.Postgres;

/// <summary>
/// Planning-only PostgreSQL context from the driver-free SQL part of the PostgreSQL provider:
/// it renders parameterized PostgreSQL statements through <see cref="PostgresDialect"/> (for
/// example with <see cref="DataContext.PrepareSqlQuery"/>) without any ADO.NET driver, and it
/// owns no connection factory, so it can never execute against a server. Execution stays with
/// <c>PostgresDataContext</c> from the <c>nextorm.postgres</c> package (Npgsql) or with a
/// standalone engine consumer such as the PgInline executor: both accept this context because
/// planning only needs its dialect. Any attempt to connect or to create an ADO.NET parameter
/// is refused loudly before any I/O instead of silently substituting another execution path.
/// </summary>
/// <remarks>
/// A context type owns one immutable server version, exactly like the connected PostgreSQL
/// context: two instances of the same type can never render different SQL and silently reuse
/// each other's cached plans. Unset is a sentinel distinct from every <see cref="Version"/>.
/// </remarks>
public class PostgresSqlDataContext : DataContext
{
    // One immutable server version per concrete context type (see the class remarks).
    private static readonly object UnsetServerVersion = new();
    private static readonly ConcurrentDictionary<Type, object> ServerVersionsByContextType = new();

    private readonly ISqlDialect _dialect;

    /// <summary>
    /// Creates an unversioned planning-only PostgreSQL context: every supported form is emitted.
    /// </summary>
    /// <param name="optionsBuilder">The options collected from <c>DataContextBuilder</c>.</param>
    public PostgresSqlDataContext(DataContextBuilder optionsBuilder)
        : this(optionsBuilder, null)
    {
    }

    /// <summary>
    /// Creates a version-aware planning-only PostgreSQL context.
    /// </summary>
    /// <param name="optionsBuilder">The options collected from <c>DataContextBuilder</c>.</param>
    /// <param name="serverVersion">The PostgreSQL server version, or <see langword="null"/> for unset. Immutable per context type.</param>
    /// <exception cref="InvalidOperationException">A different version was already registered for this context type.</exception>
    public PostgresSqlDataContext(DataContextBuilder optionsBuilder, Version? serverVersion)
        : base(null, null, optionsBuilder, serverVersion)
    {
        RegisterServerVersion(GetType(), ServerVersion);
        _dialect = ServerVersion is null ? PostgresDialect.Instance : new PostgresDialect(ServerVersion);
    }

    /// <inheritdoc/>
    public override ISqlDialect Dialect => _dialect;

    /// <summary>
    /// This planning-only context has no connection factory: connecting would need a driver this
    /// package deliberately does not reference. Execution against a server is
    /// <c>PostgresDataContext</c> from the <c>nextorm.postgres</c> package.
    /// </summary>
    /// <param name="connectionString">Ignored; no connection is created.</param>
    /// <returns>Never returns.</returns>
    /// <exception cref="NotSupportedException">Always: planning only, no server connection.</exception>
    protected override DbConnection CreateDbConnection(string? connectionString)
        => throw new NotSupportedException(
            "The PostgreSQL SQL context only plans statements and owns no connection factory; " +
            "use PostgresDataContext from the nextorm.postgres package to execute against a server.");

    /// <summary>
    /// This planning-only context creates no ADO.NET parameters: neutral planning renders SQL
    /// text plus parameter descriptors (see <see cref="DataContext.PrepareSqlQuery"/>) and needs
    /// none. Binding a <see cref="DbParameter"/> would need a driver this package deliberately
    /// does not reference.
    /// </summary>
    /// <param name="name">Ignored; no parameter is created.</param>
    /// <param name="value">Ignored; no parameter is created.</param>
    /// <returns>Never returns.</returns>
    /// <exception cref="NotSupportedException">Always: planning only, no ADO.NET parameters.</exception>
    public override DbParameter CreateParam(string name, object? value)
        => throw new NotSupportedException(
            "The PostgreSQL SQL context only plans statements and creates no ADO.NET parameters; " +
            "neutral planning through PrepareSqlQuery returns parameter descriptors instead. " +
            "Use PostgresDataContext from the nextorm.postgres package to execute against a server.");

    // A context type owns one immutable server version. A second, conflicting version is a
    // configuration error that names the remedy: derive a distinct context subclass.
    private static void RegisterServerVersion(Type contextType, Version? serverVersion)
    {
        var candidate = (object?)serverVersion ?? UnsetServerVersion;
        var registered = ServerVersionsByContextType.GetOrAdd(contextType, candidate);

        if (ReferenceEquals(registered, candidate))
            return;
        if (registered is Version registeredVersion && candidate is Version candidateVersion && registeredVersion.Equals(candidateVersion))
            return;

        throw new InvalidOperationException(
            $"The PostgreSQL context type '{contextType.Name}' is already bound to server version {Describe(registered)}, " +
            $"so it cannot also be used with {Describe(candidate)}. A context type has one immutable server version because the " +
            "plan cache is keyed by the context type; derive a distinct DataContext subclass for each version.");
    }

    private static string Describe(object discriminator)
        => discriminator is Version version ? version.ToString() : "unset (null)";
}
