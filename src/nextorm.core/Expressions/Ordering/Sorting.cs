using System.Linq.Expressions;
namespace NextORM.Core;

/// <summary>
/// A single <c>ORDER BY</c> key: an expression or a resolved column index together with its direction.
/// </summary>
public struct Sorting
{
    private readonly Expression? _expression;
    private OrderDirection _direction;
    private Expression? _preparedExpression;
    private readonly int? _columnIdx;
    private NullsPosition _nullsPosition;
    private SortComparison _comparison;

    /// <summary>Initializes a sort key from an expression that is translated during preparation.</summary>
    /// <param name="expression">The <c>ORDER BY</c> key expression.</param>
    public Sorting(Expression expression)
    {
        _expression = expression;
    }

    /// <summary>
    /// Initializes a sort key from an expression that is translated during preparation, with an explicit
    /// NULL placement.
    /// </summary>
    /// <param name="expression">The <c>ORDER BY</c> key expression.</param>
    /// <param name="nullsPosition">Where SQL <c>NULL</c> values are placed for this key.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="nullsPosition"/> is not a defined <see cref="NullsPosition"/> member.</exception>
    public Sorting(Expression expression, NullsPosition nullsPosition)
    {
        _expression = expression;
        _nullsPosition = NullsOrderingRenderer.Validate(nullsPosition);
    }

    /// <summary>Initializes a sort key from an already-resolved result-set column index.</summary>
    /// <param name="columnIdx">The zero-based column index.</param>
    public Sorting(int columnIdx)
    {
        _columnIdx = columnIdx;
    }

    /// <summary>
    /// Initializes a sort key from an already-resolved result-set column index, with an explicit NULL
    /// placement.
    /// </summary>
    /// <param name="columnIdx">The zero-based column index.</param>
    /// <param name="nullsPosition">Where SQL <c>NULL</c> values are placed for this key.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="nullsPosition"/> is not a defined <see cref="NullsPosition"/> member.</exception>
    public Sorting(int columnIdx, NullsPosition nullsPosition)
    {
        _columnIdx = columnIdx;
        _nullsPosition = NullsOrderingRenderer.Validate(nullsPosition);
    }

    /// <summary>
    /// Initializes a sort key from an expression that is translated during preparation, with an
    /// explicit NULL placement and an explicit string comparison.
    /// </summary>
    /// <param name="expression">The <c>ORDER BY</c> key expression.</param>
    /// <param name="nullsPosition">Where SQL <c>NULL</c> values are placed for this key.</param>
    /// <param name="comparison">The string comparison this key sorts by.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="comparison"/> is not a defined <see cref="SortComparison"/> member, or <paramref name="nullsPosition"/> is not a defined <see cref="NullsPosition"/> member.</exception>
    public Sorting(Expression expression, NullsPosition nullsPosition, SortComparison comparison)
    {
        _expression = expression;
        _nullsPosition = NullsOrderingRenderer.Validate(nullsPosition);
        _comparison = ValidateComparison(comparison);
    }

    /// <summary>
    /// Initializes a sort key from an already-resolved result-set column index, with an explicit
    /// NULL placement and an explicit string comparison.
    /// </summary>
    /// <param name="columnIdx">The zero-based column index.</param>
    /// <param name="nullsPosition">Where SQL <c>NULL</c> values are placed for this key.</param>
    /// <param name="comparison">The string comparison this key sorts by.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="comparison"/> is not a defined <see cref="SortComparison"/> member, or <paramref name="nullsPosition"/> is not a defined <see cref="NullsPosition"/> member.</exception>
    public Sorting(int columnIdx, NullsPosition nullsPosition, SortComparison comparison)
    {
        _columnIdx = columnIdx;
        _nullsPosition = NullsOrderingRenderer.Validate(nullsPosition);
        _comparison = ValidateComparison(comparison);
    }

    internal Sorting(in Sorting original, Expression? sortExpression, Expression? preparedExpression)
    {
        _expression = sortExpression;
        _preparedExpression = preparedExpression;
        _columnIdx = original._columnIdx;
        _direction = original._direction;
        _nullsPosition = original._nullsPosition;
        _comparison = original._comparison;
    }

    /// <summary>Ascending or descending.</summary>
    public OrderDirection Direction
    {
        readonly get => _direction;
        set => _direction = value;
    }

    /// <summary>
    /// Where SQL <c>NULL</c> values are placed for this key. <see cref="NullsPosition.Default"/> emits no
    /// clause and keeps the provider default; it is the value produced by the constructor overloads that
    /// do not take a placement.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The assigned value is not a defined <see cref="NullsPosition"/> member.</exception>
    public NullsPosition NullsPosition
    {
        readonly get => _nullsPosition;
        set => _nullsPosition = NullsOrderingRenderer.Validate(value);
    }

    /// <summary>
    /// The string comparison this key sorts by. <see cref="SortComparison.Default"/> keeps the
    /// provider/column default and emits no clause; it is the value produced by the constructor
    /// overloads that do not take a comparison. <see cref="SortComparison.Ordinal"/> and
    /// <see cref="SortComparison.OrdinalIgnoreCase"/> render the key through the dialect's ordinal
    /// machinery, and a provider without ordinal support rejects them instead of ignoring them.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The assigned value is not a defined <see cref="SortComparison"/> member.</exception>
    public SortComparison Comparison
    {
        readonly get => _comparison;
        set => _comparison = ValidateComparison(value);
    }

    /// <summary>Validates a comparison value, rejecting undefined members by name.</summary>
    /// <param name="comparison">The comparison to validate.</param>
    /// <returns>The validated value.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="comparison"/> is not a defined <see cref="SortComparison"/> member.</exception>
    internal static SortComparison ValidateComparison(SortComparison comparison) => comparison switch
    {
        SortComparison.Default or SortComparison.Ordinal or SortComparison.OrdinalIgnoreCase => comparison,
        _ => throw new ArgumentOutOfRangeException(
            nameof(comparison),
            comparison,
            $"Unsupported sort comparison value {(int)comparison}; use {nameof(SortComparison)}.{nameof(SortComparison.Default)}, " +
            $"{nameof(SortComparison)}.{nameof(SortComparison.Ordinal)} or {nameof(SortComparison)}.{nameof(SortComparison.OrdinalIgnoreCase)}.")
    };

    /// <summary>
    /// The <c>ORDER BY</c> key after translation (column index, parameter, ...). Populated by the
    /// query preparer; <c>null</c> until then.
    /// </summary>
    public Expression? PreparedExpression
    {
        readonly get => _preparedExpression;
        set => _preparedExpression = value;
    }

    /// <summary>The original <c>ORDER BY</c> expression, or <c>null</c> when the key is a column index.</summary>
    public readonly Expression? SortExpression => _expression;
    /// <summary>The resolved result-set column index, or <c>null</c> when the key is an expression.</summary>
    public readonly int? ColumnIndex => _columnIdx;
}
