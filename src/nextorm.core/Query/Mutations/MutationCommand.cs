namespace NextORM.Core;

/// <summary>
/// The kind of statement a <see cref="MutationCommand"/> represents.
/// </summary>
internal enum SqlStatementType
{
    /// <summary>A <c>SELECT</c> query (rendered by <c>SqlBuilder</c>, not a mutation).</summary>
    Select,
    /// <summary>An <c>INSERT</c> statement.</summary>
    Insert,
    /// <summary>An <c>UPDATE</c> statement.</summary>
    Update,
    /// <summary>A multi-table <c>UPDATE</c> that changes rows of the target based on a join.</summary>
    UpdateJoin,
    /// <summary>A <c>DELETE</c> statement.</summary>
    Delete,
    /// <summary>A multi-table <c>DELETE</c> that removes rows of the target based on a join.</summary>
    DeleteJoin,
    /// <summary>A <c>MERGE</c> statement.</summary>
    Merge,
    /// <summary>A <c>TRUNCATE TABLE</c> statement.</summary>
    Truncate,
    /// <summary>A <c>CREATE [TEMPORARY] TABLE ... AS SELECT</c> statement.</summary>
    CreateTableAsSelect,
    /// <summary>A <c>DROP TABLE IF EXISTS</c> statement.</summary>
    DropTable,
    /// <summary>A <c>CREATE TEMP VIEW ... AS SELECT</c> statement.</summary>
    CreateTempView,
}

/// <summary>
/// Base of the DML command axis. Mutations do not derive from <see cref="QueryCommand"/>: a query is
/// bound to result materialisation (compiled mapper, result-set enumerator), while a mutation only needs
/// the affected-row count and, optionally, a returned scalar. An insert may still <em>embed</em> a
/// <see cref="QueryCommand"/> as its source (<c>INSERT ... SELECT</c>). Keeping the axes separate leaves
/// the hot <c>SELECT</c> path untouched.
/// </summary>
internal abstract class MutationCommand
{
    /// <summary>Creates a mutation command of <paramref name="statementType"/> over <paramref name="entityType"/>.</summary>
    protected MutationCommand(SqlStatementType statementType, Type entityType)
    {
        StatementType = statementType;
        EntityType = entityType;
    }

    /// <summary>The kind of statement this command represents.</summary>
    public SqlStatementType StatementType { get; }

    /// <summary>The CLR entity type targeted by the mutation.</summary>
    public Type EntityType { get; }

    /// <summary>
    /// The mapping variant (bucket) the mutation was built for; it selects the shard connection that
    /// executes the statement. The default scope keeps the context connection.
    /// </summary>
    internal MappingVariant MappingVariant { get; set; } = MappingVariant.Default;

    /// <summary>
    /// The entity types the statement reads or writes, when they are not just <see cref="EntityType"/>.
    /// A materialisation writes a literal table name and reads its source query, so it is routed by the
    /// entities of that query instead of by its projected row type. <see langword="null"/> routes the
    /// statement by <see cref="EntityType"/> alone.
    /// </summary>
    internal IReadOnlyList<Type>? RouteSources { get; set; }

    internal MutationCommand ShallowCloneForVariant() => (MutationCommand)MemberwiseClone();


    /// <summary>
    /// The mapped columns the statement returns through <c>RETURNING</c>/<c>OUTPUT</c>, or
    /// <see langword="null"/> when the statement only reports the affected-row count. Overridden by the
    /// commands whose builders expose a <c>Returning</c> terminal.
    /// </summary>
    public virtual IReadOnlyList<IPropertyMetadata>? ReturningColumns => null;

    /// <summary>
    /// The target of an <c>OUTPUT ... INTO &lt;target&gt;</c> clause, or <see langword="null"/> when the
    /// statement writes no output rows into a table. Overridden by the insert, update and delete commands
    /// whose builders expose an output-into terminal.
    /// </summary>
    public virtual OutputIntoClause? OutputInto => null;

    /// <summary>The prepared mutation IR for this command, or <see langword="null"/> before preparation.</summary>
    internal MutationAnalysis? PreparedAnalysis { get; private set; }

    /// <summary>
    /// Completes the mutation IR before rendering, result issuance or execution. Embedded query roots
    /// are prepared first so their IR readiness precedes the enclosing DML statement's IR readiness.
    /// A canceled token stops preparation before any analysis or execution is started.
    /// </summary>
    internal MutationAnalysis EnsureAnalysis(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (PreparedAnalysis is { } existing)
            return existing;

        PrepareEmbeddedQueries(cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        var analysis = new MutationAnalysis(this);
        analysis.PackRoots(this);
        PreparedAnalysis = analysis;
        QueryIrDiagnostics.OnIrReady(this, analysis);
        return analysis;
    }

    /// <summary>Prepares every query command embedded in this mutation before its own IR becomes ready.</summary>
    protected virtual void PrepareEmbeddedQueries(CancellationToken cancellationToken)
    {
    }

    /// <summary>Prepares one embedded query root with the mutation's cancellation boundary.</summary>
    protected static void PrepareEmbeddedQuery(QueryCommand command, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!command.IsPrepared)
            command.PrepareCommand(false, cancellationToken);
        command.EnsureAnalysis();
    }
}

/// <summary>
/// The target of an <c>OUTPUT ... INTO &lt;target&gt;(columns)</c> clause (SQL Server): either an
/// existing table, or a table variable declared in the same batch
/// (<c>DECLARE @t TABLE (...)</c>) whose written rows are read back by a final
/// <c>SELECT &lt;columns&gt; FROM @t</c>. Both forms carry the mapped columns written into the target by
/// position; a table variable additionally carries the caller-supplied declaration text, which is
/// trusted SQL and is never parameterised.
/// </summary>
internal sealed class OutputIntoClause
{
    /// <summary>Creates an output-into target over an existing table.</summary>
    /// <param name="tableName">The raw (unquoted) target table name.</param>
    /// <param name="columns">The mapped columns written into the target, in output order.</param>
    public OutputIntoClause(string tableName, IReadOnlyList<IPropertyMetadata> columns)
    {
        TableName = tableName;
        Columns = columns;
    }

    /// <summary>Creates an output-into target over a table variable declared in the same batch.</summary>
    /// <param name="variableName">The table-variable name (including the leading <c>@</c>); never bracketed or quoted.</param>
    /// <param name="columnDefinitions">The caller-supplied, trusted column definitions of the <c>DECLARE @t TABLE (...)</c> text (not a parameter).</param>
    /// <param name="columns">The mapped columns written into the target and read back by the final <c>SELECT</c>, in output order.</param>
    /// <exception cref="ArgumentException"><paramref name="variableName"/> is not a bare table-variable name, or <paramref name="columnDefinitions"/> is empty.</exception>
    public OutputIntoClause(string variableName, string columnDefinitions, IReadOnlyList<IPropertyMetadata> columns)
    {
        ArgumentException.ThrowIfNullOrEmpty(variableName);
        if (!IsValidVariableName(variableName))
            throw new ArgumentException(
                $"'{variableName}' is not a valid table-variable name. It must start with '@' followed by a letter or underscore and contain only letters, digits and underscores; a bracketed or quoted identifier is not a table variable.",
                nameof(variableName));

        ArgumentException.ThrowIfNullOrEmpty(columnDefinitions);

        IsTableVariable = true;
        VariableName = variableName;
        ColumnDefinitions = columnDefinitions;
        Columns = columns;
    }

    /// <summary>The raw (unquoted) existing target table name, or <see langword="null"/> for a table variable.</summary>
    public string? TableName { get; }

    /// <summary>The table-variable name (including the leading <c>@</c>), or <see langword="null"/> for an existing table.</summary>
    public string? VariableName { get; }

    /// <summary>The caller-supplied column definitions of the table variable, or <see langword="null"/> for an existing table.</summary>
    public string? ColumnDefinitions { get; }

    /// <summary>Whether the target is a table variable declared in the same batch.</summary>
    public bool IsTableVariable { get; }

    /// <summary>The mapped columns written into the target, in output order; a table variable also reads them back by name.</summary>
    public IReadOnlyList<IPropertyMetadata> Columns { get; }

    // A table variable is addressed by a bare name: the leading '@' is required and an identifier that
    // needs quoting ([@t], "@t") is an existing table, not a variable, so it is rejected here.
    private static bool IsValidVariableName(string name)
    {
        if (name.Length < 2 || name[0] != '@')
            return false;

        var first = name[1];
        if (first != '_' && (first < 'A' || first > 'Z') && (first < 'a' || first > 'z'))
            return false;

        for (var i = 2; i < name.Length; i++)
        {
            var c = name[i];
            if (c != '_' && !char.IsLetterOrDigit(c))
                return false;
        }

        return true;
    }
}

/// <summary>One column written by an <see cref="InsertCommand"/>: its mapping plus the value of each row.</summary>
internal sealed class InsertColumn
{
    /// <summary>Creates a column binding.</summary>
    /// <param name="property">The mapped property written by this column.</param>
    /// <param name="values">The per-row values, one entry for each inserted row.</param>
    public InsertColumn(IPropertyMetadata property, IReadOnlyList<InsertValue> values)
    {
        Property = property;
        Values = values;
    }

    /// <summary>The mapped property written by this column.</summary>
    public IPropertyMetadata Property { get; }

    /// <summary>The per-row values, in row order.</summary>
    public IReadOnlyList<InsertValue> Values { get; }
}

/// <summary>
/// A single value written by an insert: a captured CLR constant (bound as a parameter), a reference to
/// another mapped column of the same entity, the column's database <c>DEFAULT</c>, or a server-side
/// expression rendered inline by the shared expression pipeline (the insert analogue of
/// <see cref="UpdateAssignment.FromExpression"/>).
/// </summary>
internal sealed class InsertValue
{
    private InsertValue(object? constant, IPropertyMetadata? column, bool isDefault, System.Linq.Expressions.Expression? expression)
    {
        Constant = constant;
        Column = column;
        IsDefault = isDefault;
        Expression = expression;
    }

    /// <summary>Creates a value bound as a query parameter.</summary>
    /// <param name="value">The captured CLR value, or <see langword="null"/> for SQL <c>NULL</c>.</param>
    public static InsertValue FromConstant(object? value) => new(value, null, false, null);

    /// <summary>Creates a value that references another mapped column of the entity.</summary>
    /// <param name="column">The referenced column.</param>
    public static InsertValue FromColumn(IPropertyMetadata column) => new(null, column, false, null);

    /// <summary>Creates a value that writes the column's database <c>DEFAULT</c>.</summary>
    public static InsertValue FromDefault() => new(null, null, true, null);

    /// <summary>Creates a value written from a server-side expression, rendered inline at build time.</summary>
    /// <param name="expression">The value expression, rendered by the shared expression pipeline.</param>
    public static InsertValue FromExpression(System.Linq.Expressions.Expression expression) => new(null, null, false, expression);

    /// <summary>The captured CLR value when this is a parameter value; otherwise <see langword="null"/>.</summary>
    public object? Constant { get; }

    /// <summary>The referenced column when this is a column reference; otherwise <see langword="null"/>.</summary>
    public IPropertyMetadata? Column { get; }

    /// <summary>Whether this value references another column rather than carrying a parameter value.</summary>
    public bool IsColumn => Column is not null;

    /// <summary>Whether this value writes the column's database <c>DEFAULT</c>.</summary>
    public bool IsDefault { get; }

    /// <summary>The value expression when this is a server-expression value; otherwise <see langword="null"/>.</summary>
    public System.Linq.Expressions.Expression? Expression { get; }

    /// <summary>Whether this value is a server-side expression rather than a parameter, column or default.</summary>
    public bool IsExpression => Expression is not null;
}

/// <summary>
/// An <c>INSERT ... VALUES</c> command: the target table, the written columns and their per-row values,
/// and optionally the identity column whose generated value should be returned.
/// </summary>
internal sealed class InsertCommand : MutationCommand
{
    internal InsertConflictSelect? ConflictSelect { get; init; }

    /// <summary>Creates an insert command.</summary>
    /// <param name="entityType">The CLR entity type being inserted.</param>
    /// <param name="tableName">The mapped (still unconventioned, unquoted) table name.</param>
    /// <param name="isTableNameAuto">Whether <paramref name="tableName"/> was derived from the CLR type name.</param>
    /// <param name="columns">The written columns.</param>
    /// <param name="rowCount">The number of inserted rows.</param>
    /// <param name="identityColumn">The identity column to return, or <see langword="null"/> for a plain insert.</param>
    /// <param name="returningColumns">The columns to return through <c>RETURNING</c>/<c>OUTPUT</c>, or <see langword="null"/> for a plain insert.</param>
    /// <param name="source">The server-side <c>SELECT</c> the rows are read from, or <see langword="null"/> for a <c>VALUES</c> insert.</param>
    /// <param name="sourceColumns">The target columns written from <paramref name="source"/>, or <see langword="null"/> for a <c>VALUES</c> insert.</param>
    /// <param name="ignoreConflicts">Whether rows that violate a unique constraint should be skipped through the dialect's ignore form.</param>
    /// <param name="keepIdentity">Whether explicit values are written to identity columns.</param>
    /// <param name="tableSchema">The schema (or database) that qualifies <paramref name="tableName"/>, or <see langword="null"/>.</param>
    /// <param name="outputInto">The <c>OUTPUT ... INTO</c> target, or <see langword="null"/>.</param>
    /// <param name="dynamicColumns">The entity store's dynamic columns written after the mapped ones, or <see langword="null"/>.</param>
    /// <param name="isBulkReturning">Whether the command was built by the portable bulk path for a <c>Returning*</c> terminal, so its <c>RETURNING</c> support is the bulk-only capability rather than the dialect-wide one.</param>
    public InsertCommand(Type entityType, string tableName, bool isTableNameAuto, IReadOnlyList<InsertColumn> columns, int rowCount, IPropertyMetadata? identityColumn, IReadOnlyList<IPropertyMetadata>? returningColumns = null, QueryCommand? source = null, IReadOnlyList<IPropertyMetadata>? sourceColumns = null, bool ignoreConflicts = false, bool keepIdentity = false, string? tableSchema = null, OutputIntoClause? outputInto = null, DynamicColumnSet? dynamicColumns = null, bool isBulkReturning = false)
        : base(SqlStatementType.Insert, entityType)
    {
        TableName = tableName;
        IsTableNameAuto = isTableNameAuto;
        Columns = columns;
        RowCount = rowCount;
        IdentityColumn = identityColumn;
        ReturningColumns = returningColumns;
        Source = source;
        SourceColumns = sourceColumns;
        IgnoreConflicts = ignoreConflicts;
        KeepIdentity = keepIdentity;
        TableSchema = tableSchema;
        OutputInto = outputInto;
        DynamicColumns = dynamicColumns;
        IsBulkReturning = isBulkReturning;
        MappingVariant = MappingVariant.Default;
    }

    /// <summary>The mapped table name, before the naming convention and identifier quoting are applied.</summary>
    public string TableName { get; }
    /// <summary>Whether <see cref="TableName"/> was auto-derived and the naming convention applies to it.</summary>
    public bool IsTableNameAuto { get; }
    /// <summary>The schema (or database) that qualifies <see cref="TableName"/>, or <see langword="null"/>.</summary>
    public string? TableSchema { get; }
    /// <summary>The written columns.</summary>
    public IReadOnlyList<InsertColumn> Columns { get; }

    /// <summary>Whether any written value is a server-side expression that must be rendered inline.</summary>
    internal bool HasExpressionValues
    {
        get
        {
            foreach (var column in Columns)
                foreach (var value in column.Values)
                    if (value.IsExpression)
                        return true;
            return false;
        }
    }
    /// <summary>The number of inserted rows.</summary>
    public int RowCount { get; }
    /// <summary>The identity column to return, or <see langword="null"/> for a plain insert.</summary>
    public IPropertyMetadata? IdentityColumn { get; }

    /// <summary>
    /// The mapped columns the statement returns through <c>RETURNING</c>/<c>OUTPUT</c>, or
    /// <see langword="null"/> for a plain insert. Mutually exclusive with <see cref="IdentityColumn"/>
    /// in practice: they are produced by different terminals.
    /// </summary>
    public override IReadOnlyList<IPropertyMetadata>? ReturningColumns { get; }

    /// <summary>
    /// The <c>OUTPUT ... INTO</c> target whose rows receive the written values, or <see langword="null"/>
    /// for a plain insert. Mutually independent of <see cref="ReturningColumns"/>: an insert may write
    /// into the target only, or into the target and return the same rows to the client.
    /// </summary>
    public override OutputIntoClause? OutputInto { get; }

    /// <summary>
    /// The server-side <c>SELECT</c> whose rows are inserted (<c>INSERT ... SELECT</c>), or
    /// <see langword="null"/> for a <c>VALUES</c> insert. When set, <see cref="Columns"/> is empty and
    /// <see cref="SourceColumns"/> lists the written columns.
    /// </summary>
    public QueryCommand? Source { get; }

    /// <inheritdoc/>
    protected override void PrepareEmbeddedQueries(CancellationToken cancellationToken)
    {
        if (Source is { } source)
            PrepareEmbeddedQuery(source, cancellationToken);
    }

    /// <summary>The written columns of an <see cref="Source"/> insert, in select-list order; otherwise <see langword="null"/>.</summary>
    public IReadOnlyList<IPropertyMetadata>? SourceColumns { get; }

    /// <summary>
    /// Whether rows that violate a unique constraint should be skipped through the dialect's ignore
    /// form (<c>INSERT OR IGNORE</c>, <c>INSERT IGNORE</c>, <c>ON CONFLICT DO NOTHING</c>). Used by the
    /// bulk-insert portable path; a plain insert leaves it <see langword="false"/>.
    /// </summary>
    public bool IgnoreConflicts { get; }

    /// <summary>
    /// Whether explicit values are written to identity columns (<c>SET IDENTITY_INSERT</c>,
    /// <c>OVERRIDING SYSTEM VALUE</c>). Used by the bulk-insert portable path; a plain insert leaves it
    /// <see langword="false"/> because identity columns are excluded from the written set.
    /// </summary>
    public bool KeepIdentity { get; }

    /// <summary>
    /// The entity store's dynamic columns, written after the mapped columns, or <see langword="null"/>
    /// when the entity has no <see cref="DynamicColumnsAttribute"/> store. Every key is a physical column
    /// name quoted through <see cref="ISqlDialect.QuoteIdentifier"/>; the store-less path is unchanged.
    /// </summary>
    public DynamicColumnSet? DynamicColumns { get; }

    /// <summary>
    /// Whether this insert was built by the portable bulk path for a <c>Returning*</c> terminal. Such a
    /// command is gated by the bulk-only <see cref="SqlDialectBase.SupportsBulkInsertReturning"/>
    /// capability instead of the dialect-wide <see cref="ISqlDialect.SupportsReturning"/>, so a provider can
    /// enable the bulk arm without enabling single-row insert <c>RETURNING</c>. A plain insert, including a
    /// single-row <c>InsertBuilder.Returning()</c>, leaves it <see langword="false"/>.
    /// </summary>
    public bool IsBulkReturning { get; }

}
