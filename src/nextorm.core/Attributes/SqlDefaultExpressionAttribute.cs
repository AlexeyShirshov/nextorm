namespace NextORM.Core;

/// <summary>
/// Declares the SQL <c>DEFAULT</c> expression of a mapped column: the expression text the database
/// applies when an insert omits the column value (for example <c>"7"</c> or <c>"NULL"</c>).
/// </summary>
/// <remarks>
/// nextorm does not generate DDL, so the attribute declares an existing column's default rather than
/// creating it. The attribute is read by <see cref="IPropertyMetadata"/> (<see cref="IPropertyMetadata.SqlDefaultExpression"/>);
/// the equivalent fluent mapping is <see cref="EntityPropertyBuilder{T}.SqlDefaultExpression(string)"/>.
/// A property without the attribute declares no default (<see langword="null"/> in the metadata), which
/// is distinct from an explicit <c>DEFAULT NULL</c> declaration carried as the expression text <c>"NULL"</c>.
/// The value is metadata only: it does not change generated SQL or insert behaviour.
/// </remarks>
[AttributeUsage(AttributeTargets.Property, AllowMultiple = false, Inherited = true)]
public sealed class SqlDefaultExpressionAttribute : Attribute
{
    /// <summary>
    /// Creates an attribute declaring <paramref name="expression"/> as the column's SQL default expression.
    /// </summary>
    /// <param name="expression">The declared SQL default expression text, for example <c>"7"</c> or <c>"NULL"</c>.</param>
    public SqlDefaultExpressionAttribute(string expression)
    {
        Expression = expression;
    }

    /// <summary>
    /// The declared SQL default expression text, for example <c>"7"</c> or <c>"NULL"</c>.
    /// </summary>
    public string Expression { get; set; }
}
