using System.Runtime.CompilerServices;

// The PostgreSQL dialect and the pgvector value types live in the driver-free
// nextorm.postgres.sql assembly (issue #461, S-461-DIALECT-REUSE). Forwarding them here
// preserves the shipped nextorm.postgres binary contract: an existing consumer compiled
// against nextorm.postgres keeps resolving NextORM.Postgres.PostgresDialect and the vector
// types to the same public surface, now implemented by the SQL assembly that this package
// depends on. The connected provider surface declared in this assembly is unchanged.
[assembly: TypeForwardedTo(typeof(NextORM.Postgres.PostgresDialect))]
[assembly: TypeForwardedTo(typeof(NextORM.Postgres.PgBit))]
[assembly: TypeForwardedTo(typeof(NextORM.Postgres.PgHalfVector))]
[assembly: TypeForwardedTo(typeof(NextORM.Postgres.PgSparseVector))]
[assembly: TypeForwardedTo(typeof(NextORM.Postgres.PgVector))]
