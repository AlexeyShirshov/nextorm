namespace NextORM.Core;

/// <summary>
/// Declares the SQL <c>DEFAULT</c> expression of a mapped property's column, exactly as written in
/// the database schema (for example <c>"7"</c>, <c>"NULL"</c> or <c>"CURRENT_TIMESTAMP"</c>). The
/// expression text is carried as mapping data: it is read by <see cref="IPropertyMetadata"/>
/// (<see cref="IPropertyMetadata.DefaultExpression"/>) and is never evaluated, replaced or reduced
/// to a bare <c>DEFAULT</c> marker.
/// </summary>
/// <remarks>
/// nextorm does not generate DDL, so the attribute declares an existing column's default rather than
/// creating it. It carries no insert-time behavior: omitting a column from an insert, or writing it
/// with the <see cref="SqlDefault.Value"/> marker, keeps its current meaning and uses the database
/// default without consulting this declaration. The equivalent fluent mapping is
/// <see cref="EntityPropertyBuilder{T}.ColumnDefault(string)"/>.
/// With no declaration, <see cref="IPropertyMetadata.DefaultExpression"/> is <see langword="null"/>
/// and no default is invented; an explicit <c>DEFAULT NULL</c> is the text <c>"NULL"</c>, which stays
/// distinguishable from absence.
/// </remarks>
[AttributeUsage(AttributeTargets.Property, AllowMultiple = false, Inherited = true)]
public sealed class ColumnDefaultAttribute : Attribute
{
    /// <summary>
    /// Creates an attribute declaring <paramref name="expression"/> as the column's SQL
    /// <c>DEFAULT</c> expression.
    /// </summary>
    /// <param name="expression">The declared SQL default expression text, kept verbatim.</param>
    /// <exception cref="ArgumentException"><paramref name="expression"/> is null, empty or whitespace.</exception>
    public ColumnDefaultAttribute(string expression)
    {
        Expression = string.IsNullOrWhiteSpace(expression)
            ? throw new ArgumentException("The column default expression is required.", nameof(expression))
            : expression;
    }

    /// <summary>
    /// The declared SQL <c>DEFAULT</c> expression text, for example <c>"7"</c>, <c>"NULL"</c> or
    /// <c>"CURRENT_TIMESTAMP"</c>, kept exactly as supplied.
    /// </summary>
    public string Expression { get; }
}
