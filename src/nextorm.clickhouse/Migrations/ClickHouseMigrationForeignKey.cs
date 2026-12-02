namespace NextORM.ClickHouse;

/// <summary>An explicit request for a physical single-column foreign key, using physical identifiers.</summary>
/// <param name="Name">The requested constraint name.</param>
/// <param name="DependentTable">The table containing the referencing column.</param>
/// <param name="DependentColumn">The referencing column.</param>
/// <param name="PrincipalTable">The referenced table.</param>
/// <param name="PrincipalColumn">The referenced column.</param>
public sealed record ClickHouseMigrationForeignKey(string Name, string DependentTable, string DependentColumn,
    string PrincipalTable, string PrincipalColumn);
