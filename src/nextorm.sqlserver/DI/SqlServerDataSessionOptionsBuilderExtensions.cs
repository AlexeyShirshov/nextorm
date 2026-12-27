using System.Data.Common;
using NextORM.Core;

namespace NextORM.SqlServer;

/// <summary>
/// Extension methods that configure a <c>DataSessionBuilder</c> to use Microsoft SQL Server.
/// </summary>
public static class SqlServerDataSessionOptionsBuilderExtensions
{
    /// <summary>
    /// Configures a routed SQL Server session. Register a topology and select its default before creating
    /// the session; the host supplies the connection, so this overload takes no connection string.
    /// </summary>
    /// <param name="builder">The builder to configure.</param>
    /// <returns>The same builder, to allow chaining.</returns>
    public static DataSessionBuilder UseSqlServerSession(this DataSessionBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.SessionFactory = (b) => new SqlServerDataSession(b);

        return builder;
    }

    /// <summary>
    /// Configures the builder to create SQL Server sessions that own a connection built from
    /// <paramref name="connectionString"/>.
    /// </summary>
    /// <param name="builder">The builder to configure.</param>
    /// <param name="connectionString">The SQL Server connection string.</param>
    /// <returns>The same builder, to allow chaining.</returns>
    public static DataSessionBuilder UseSqlServerSession(this DataSessionBuilder builder, string connectionString)
    {
        ArgumentException.ThrowIfNullOrEmpty(connectionString);

        builder.SessionFactory = (b) => new SqlServerDataSession(connectionString, b);

        return builder;
    }

    /// <summary>
    /// Configures the builder to create SQL Server sessions with an explicitly declared server version
    /// and approximate vector-search grammar.
    /// </summary>
    /// <param name="builder">The builder to configure.</param>
    /// <param name="connectionString">The SQL Server connection string.</param>
    /// <param name="serverVersion">The SQL Server version declared by the caller; it is not probed.</param>
    /// <param name="vectorSearchSyntax">The exact <c>VECTOR_SEARCH</c> grammar to emit.</param>
    /// <returns>The same builder, to allow chaining.</returns>
    /// <remarks>The grammar is explicitly selected and is not inferred from the server major version. Vector search still requires a declared major version of 17 or later.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> or <paramref name="serverVersion"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="connectionString"/> is empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="vectorSearchSyntax"/> is undefined.</exception>
    public static DataSessionBuilder UseSqlServerSession(
        this DataSessionBuilder builder,
        string connectionString,
        Version serverVersion,
        SqlServerVectorSearchSyntax vectorSearchSyntax)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentException.ThrowIfNullOrEmpty(connectionString);
        ArgumentNullException.ThrowIfNull(serverVersion);
        ValidateVectorSearchSyntax(vectorSearchSyntax);

        builder.SessionFactory = vectorSearchSyntax switch
        {
            SqlServerVectorSearchSyntax.TopN => b => new TopNSession(serverVersion, connectionString, b),
            SqlServerVectorSearchSyntax.WithApproximate => b => new ApproximateSession(serverVersion, connectionString, b),
            _ => throw new ArgumentOutOfRangeException(nameof(vectorSearchSyntax), vectorSearchSyntax, "Undefined SqlServerVectorSearchSyntax value.")
        };

        return builder;
    }

    /// <summary>
    /// Configures the builder to create SQL Server sessions over the caller-supplied connection with an
    /// explicitly declared server version and approximate vector-search grammar.
    /// </summary>
    /// <param name="builder">The builder to configure.</param>
    /// <param name="connection">An already-created connection owned by the caller.</param>
    /// <param name="serverVersion">The SQL Server version declared by the caller; it is not probed.</param>
    /// <param name="vectorSearchSyntax">The exact <c>VECTOR_SEARCH</c> grammar to emit.</param>
    /// <returns>The same builder, to allow chaining.</returns>
    /// <remarks>The grammar is explicitly selected and is not inferred from the server major version. Vector search still requires a declared major version of 17 or later.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/>, <paramref name="connection"/> or <paramref name="serverVersion"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="vectorSearchSyntax"/> is undefined.</exception>
    public static DataSessionBuilder UseSqlServerSession(
        this DataSessionBuilder builder,
        DbConnection connection,
        Version serverVersion,
        SqlServerVectorSearchSyntax vectorSearchSyntax)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(serverVersion);
        ValidateVectorSearchSyntax(vectorSearchSyntax);

        builder.SessionFactory = vectorSearchSyntax switch
        {
            SqlServerVectorSearchSyntax.TopN => b => new TopNSession(serverVersion, connection, b),
            SqlServerVectorSearchSyntax.WithApproximate => b => new ApproximateSession(serverVersion, connection, b),
            _ => throw new ArgumentOutOfRangeException(nameof(vectorSearchSyntax), vectorSearchSyntax, "Undefined SqlServerVectorSearchSyntax value.")
        };

        return builder;
    }

    /// <summary>
    /// Configures the builder to create SQL Server sessions over the caller-supplied
    /// <paramref name="connection"/>.
    /// </summary>
    /// <param name="builder">The builder to configure.</param>
    /// <param name="connection">An already-created connection owned by the caller.</param>
    /// <returns>The same builder, to allow chaining.</returns>
    public static DataSessionBuilder UseSqlServerSession(this DataSessionBuilder builder, DbConnection connection)
    {
        builder.SessionFactory = (b) => new SqlServerDataSession(connection, b);

        return builder;
    }

    /// <summary>Configures a SQL Server session with an explicit version, engine edition and vector-search grammar.</summary>
    /// <param name="builder">The builder to configure.</param>
    /// <param name="connectionString">The connection string for the owned connection.</param>
    /// <param name="serverVersion">The declared server version.</param>
    /// <param name="engineEdition">The declared engine edition.</param>
    /// <param name="vectorSearchSyntax">The declared vector-search grammar.</param>
    /// <returns>The same builder.</returns>
    public static DataSessionBuilder UseSqlServerSession(
        this DataSessionBuilder builder, string connectionString, Version serverVersion,
        SqlServerEngineEdition engineEdition, SqlServerVectorSearchSyntax vectorSearchSyntax)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentException.ThrowIfNullOrEmpty(connectionString);
        ArgumentNullException.ThrowIfNull(serverVersion);
        if (!Enum.IsDefined(engineEdition))
            throw new ArgumentOutOfRangeException(nameof(engineEdition), engineEdition, "Undefined SqlServerEngineEdition value.");
        ValidateVectorSearchSyntax(vectorSearchSyntax);
        builder.SessionFactory = vectorSearchSyntax == SqlServerVectorSearchSyntax.TopN
            ? b => new EditionTopNSession(connectionString, null, b, serverVersion, engineEdition)
            : b => new EditionApproximateSession(connectionString, null, b, serverVersion, engineEdition);
        return builder;
    }

    /// <summary>Configures a SQL Server session with an explicit version, engine edition and vector-search grammar.</summary>
    /// <param name="builder">The builder to configure.</param>
    /// <param name="connection">The connection, which remains owned by the caller.</param>
    /// <param name="serverVersion">The declared server version.</param>
    /// <param name="engineEdition">The declared engine edition.</param>
    /// <param name="vectorSearchSyntax">The declared vector-search grammar.</param>
    /// <returns>The same builder.</returns>
    public static DataSessionBuilder UseSqlServerSession(
        this DataSessionBuilder builder, DbConnection connection, Version serverVersion,
        SqlServerEngineEdition engineEdition, SqlServerVectorSearchSyntax vectorSearchSyntax)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(serverVersion);
        if (!Enum.IsDefined(engineEdition))
            throw new ArgumentOutOfRangeException(nameof(engineEdition), engineEdition, "Undefined SqlServerEngineEdition value.");
        ValidateVectorSearchSyntax(vectorSearchSyntax);
        builder.SessionFactory = vectorSearchSyntax == SqlServerVectorSearchSyntax.TopN
            ? b => new EditionTopNSession(null, connection, b, serverVersion, engineEdition)
            : b => new EditionApproximateSession(null, connection, b, serverVersion, engineEdition);
        return builder;
    }

    private sealed class TopNSession : SqlServerDataSession
    {
        public TopNSession(Version version, string connectionString, DataSessionBuilder builder)
            : base(connectionString, null, builder, version, null, SqlServerVectorSearchSyntax.TopN) { }

        public TopNSession(Version version, DbConnection connection, DataSessionBuilder builder)
            : base(null, connection, builder, version, null, SqlServerVectorSearchSyntax.TopN) { }
    }

    private sealed class EditionTopNSession(
        string? connectionString, DbConnection? connection, DataSessionBuilder builder,
        Version version, SqlServerEngineEdition edition)
        : SqlServerDataSession(connectionString, connection, builder, version, edition, SqlServerVectorSearchSyntax.TopN);

    private sealed class ApproximateSession : SqlServerDataSession
    {
        public ApproximateSession(Version version, string connectionString, DataSessionBuilder builder)
            : base(connectionString, null, builder, version, null, SqlServerVectorSearchSyntax.WithApproximate) { }

        public ApproximateSession(Version version, DbConnection connection, DataSessionBuilder builder)
            : base(null, connection, builder, version, null, SqlServerVectorSearchSyntax.WithApproximate) { }
    }

    private sealed class EditionApproximateSession(
        string? connectionString, DbConnection? connection, DataSessionBuilder builder,
        Version version, SqlServerEngineEdition edition)
        : SqlServerDataSession(connectionString, connection, builder, version, edition, SqlServerVectorSearchSyntax.WithApproximate);

    /// <summary>
    /// Configures a routed SQL Server context. Register a topology and select its default before creating
    /// the context; the host supplies the connection, so this overload takes no connection string.
    /// </summary>
    /// <param name="builder">The builder to configure.</param>
    /// <returns>The same builder, to allow chaining.</returns>
    public static DataSessionBuilder UseSqlServer(this DataSessionBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.SessionFactory = (b) => new SqlServerDataSession(b);

        return builder;
    }

    /// <summary>
    /// Configures the builder to create SQL Server contexts that own a connection built from
    /// <paramref name="connectionString"/>.
    /// </summary>
    /// <param name="builder">The builder to configure.</param>
    /// <param name="connectionString">The SQL Server connection string.</param>
    /// <returns>The same builder, to allow chaining.</returns>
    public static DataSessionBuilder UseSqlServer(this DataSessionBuilder builder, string connectionString)
    {
        ArgumentException.ThrowIfNullOrEmpty(connectionString);

        builder.SessionFactory = (b) => new SqlServerDataSession(connectionString, b);

        return builder;
    }

    /// <summary>
    /// Configures the builder to create SQL Server contexts with an explicitly declared server version
    /// and approximate vector-search grammar.
    /// </summary>
    /// <param name="builder">The builder to configure.</param>
    /// <param name="connectionString">The SQL Server connection string.</param>
    /// <param name="serverVersion">The SQL Server version declared by the caller; it is not probed.</param>
    /// <param name="vectorSearchSyntax">The exact <c>VECTOR_SEARCH</c> grammar to emit.</param>
    /// <returns>The same builder, to allow chaining.</returns>
    /// <remarks>The grammar is explicitly selected and is not inferred from the server major version. Vector search still requires a declared major version of 17 or later.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> or <paramref name="serverVersion"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="connectionString"/> is empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="vectorSearchSyntax"/> is undefined.</exception>
    public static DataSessionBuilder UseSqlServer(
        this DataSessionBuilder builder,
        string connectionString,
        Version serverVersion,
        SqlServerVectorSearchSyntax vectorSearchSyntax)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentException.ThrowIfNullOrEmpty(connectionString);
        ArgumentNullException.ThrowIfNull(serverVersion);
        ValidateVectorSearchSyntax(vectorSearchSyntax);

        builder.SessionFactory = vectorSearchSyntax switch
        {
            SqlServerVectorSearchSyntax.TopN => b => new SqlServerTopNDataSession(serverVersion, connectionString, b),
            SqlServerVectorSearchSyntax.WithApproximate => b => new SqlServerWithApproximateDataSession(serverVersion, connectionString, b),
            _ => throw new ArgumentOutOfRangeException(nameof(vectorSearchSyntax), vectorSearchSyntax, "Undefined SqlServerVectorSearchSyntax value.")
        };

        return builder;
    }

    /// <summary>
    /// Configures the builder to create SQL Server contexts over the caller-supplied connection with an
    /// explicitly declared server version and approximate vector-search grammar.
    /// </summary>
    /// <param name="builder">The builder to configure.</param>
    /// <param name="connection">An already-created connection owned by the caller.</param>
    /// <param name="serverVersion">The SQL Server version declared by the caller; it is not probed.</param>
    /// <param name="vectorSearchSyntax">The exact <c>VECTOR_SEARCH</c> grammar to emit.</param>
    /// <returns>The same builder, to allow chaining.</returns>
    /// <remarks>The grammar is explicitly selected and is not inferred from the server major version. Vector search still requires a declared major version of 17 or later.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/>, <paramref name="connection"/> or <paramref name="serverVersion"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="vectorSearchSyntax"/> is undefined.</exception>
    public static DataSessionBuilder UseSqlServer(
        this DataSessionBuilder builder,
        DbConnection connection,
        Version serverVersion,
        SqlServerVectorSearchSyntax vectorSearchSyntax)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(serverVersion);
        ValidateVectorSearchSyntax(vectorSearchSyntax);

        builder.SessionFactory = vectorSearchSyntax switch
        {
            SqlServerVectorSearchSyntax.TopN => b => new SqlServerTopNDataSession(serverVersion, connection, b),
            SqlServerVectorSearchSyntax.WithApproximate => b => new SqlServerWithApproximateDataSession(serverVersion, connection, b),
            _ => throw new ArgumentOutOfRangeException(nameof(vectorSearchSyntax), vectorSearchSyntax, "Undefined SqlServerVectorSearchSyntax value.")
        };

        return builder;
    }

    /// <summary>
    /// Configures the builder to create SQL Server contexts over the caller-supplied
    /// <paramref name="connection"/>.
    /// </summary>
    /// <param name="builder">The builder to configure.</param>
    /// <param name="connection">An already-created connection owned by the caller.</param>
    /// <returns>The same builder, to allow chaining.</returns>
    public static DataSessionBuilder UseSqlServer(this DataSessionBuilder builder, DbConnection connection)
    {
        builder.SessionFactory = (b) => new SqlServerDataSession(connection, b);

        return builder;
    }

    private static void ValidateVectorSearchSyntax(SqlServerVectorSearchSyntax vectorSearchSyntax)
    {
        if (!Enum.IsDefined(vectorSearchSyntax))
        {
            throw new ArgumentOutOfRangeException(
                nameof(vectorSearchSyntax), vectorSearchSyntax, "Undefined SqlServerVectorSearchSyntax value.");
        }
    }

    private sealed class SqlServerTopNDataSession : SqlServerDataSession
    {
        public SqlServerTopNDataSession(Version serverVersion, string connectionString, DataSessionBuilder optionsBuilder)
            : base(serverVersion, connectionString, optionsBuilder, SqlServerVectorSearchSyntax.TopN)
        {
        }

        public SqlServerTopNDataSession(Version serverVersion, DbConnection connection, DataSessionBuilder optionsBuilder)
            : base(serverVersion, connection, optionsBuilder, SqlServerVectorSearchSyntax.TopN)
        {
        }
    }

    private sealed class SqlServerWithApproximateDataSession : SqlServerDataSession
    {
        public SqlServerWithApproximateDataSession(Version serverVersion, string connectionString, DataSessionBuilder optionsBuilder)
            : base(serverVersion, connectionString, optionsBuilder, SqlServerVectorSearchSyntax.WithApproximate)
        {
        }

        public SqlServerWithApproximateDataSession(Version serverVersion, DbConnection connection, DataSessionBuilder optionsBuilder)
            : base(serverVersion, connection, optionsBuilder, SqlServerVectorSearchSyntax.WithApproximate)
        {
        }
    }
}
