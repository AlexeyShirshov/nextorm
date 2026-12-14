using System.Linq.Expressions;

namespace NextORM.Core;

/// <summary>
/// Rarely used fluent options of an <see cref="EntityBuilder{TEntity}"/>, held behind one reference.
/// </summary>
/// <remarks>
/// A builder is created and copied by every fluent step, and the common query never sets any of these
/// options. Keeping them out of the builder object means the common builder stays small; the payload is
/// allocated only when an option is actually set (issue #319: the raw state covers the builder lifetime).
/// Writes of a default value clear the member in place and never allocate.
/// </remarks>
/// <typeparam name="TEntity">The mapped entity type of the builder.</typeparam>
internal sealed class EntityBuilderExtras<TEntity>
{
    /// <summary>The <c>LIMIT BY</c> clause.</summary>
    public LimitByClause? LimitBy;
    /// <summary>The <c>DISTINCT ON</c> clause.</summary>
    public DistinctOnClause? DistinctOn;
    /// <summary>The attached query-component state (one component or a list).</summary>
    public object? ComponentState;
    /// <summary>The table-sample clause.</summary>
    public TableSampleClause? Tablesample;
    /// <summary>The temporal-table clause.</summary>
    public TemporalClause? Temporal;
    /// <summary>The result-row lock clause.</summary>
    public LockClause? RowLock;
    /// <summary>The source lock clause.</summary>
    public LockClause? SourceLock;
    /// <summary>The ClickHouse <c>PREWHERE</c> predicate.</summary>
    public LambdaExpression? PreWhere;
    /// <summary>The ClickHouse <c>ARRAY JOIN</c> expressions.</summary>
    public List<LambdaExpression>? ArrayJoins;
    /// <summary>The <c>ARRAY JOIN</c> kind.</summary>
    public ArrayJoinKind ArrayJoinKind;
    /// <summary>The named window definitions.</summary>
    public List<WindowDefinition>? Windows;
    /// <summary>The ClickHouse <c>SETTINGS</c> entries.</summary>
    public List<KeyValuePair<string, string>>? Settings;
    /// <summary>The eager-load specifications.</summary>
    public List<IEagerLoadSpec<TEntity>>? LoadSpecs;
    /// <summary>The <c>JoinInto</c> specifications.</summary>
    public List<IJoinIntoSpec<TEntity>>? JoinIntos;
    /// <summary>The provider hint attached to a derived-table source.</summary>
    public string? SubQueryHint;
    /// <summary>The physical table-name override.</summary>
    public string? TableNameOverride;
    /// <summary>The schema override.</summary>
    public string? SchemaOverride;
    /// <summary>The database override.</summary>
    public string? DatabaseOverride;
    /// <summary>The server override.</summary>
    public string? ServerOverride;
    /// <summary>The raw table expression override.</summary>
    public string? TableExpression;
}

/// <summary>The rare SQL hints and per-command overrides of an <see cref="EntityBuilder{TEntity}"/>.</summary>
/// <remarks>Immutable and shared by clones; setters copy-on-write with <c>with</c>. <c>null</c> or <see cref="Empty"/> on a builder means all defaults.</remarks>
internal sealed record EntityBuilderHintsAndOverrides
{
    /// <summary>The all-defaults instance; setters start from it instead of allocating a throwaway.</summary>
    public static readonly EntityBuilderHintsAndOverrides Empty = new();
    /// <summary>Table-level hints applied to the primary physical table (for example SQL Server <c>nolock</c>).</summary>
    public IReadOnlyList<string>? TableHints { get; init; }
    /// <summary>Index-hint index names applied to the primary physical table, or <c>null</c> when there are none.</summary>
    public IReadOnlyList<string>? IndexHints { get; init; }
    /// <summary>The intent of <see cref="IndexHints"/> (<c>USE</c>, <c>FORCE</c> or <c>IGNORE</c>).</summary>
    public IndexHintKind IndexHintKind { get; init; }
    /// <summary>Hints applied to every physical table in the command's scope, or <c>null</c> when there are none.</summary>
    public IReadOnlyList<string>? TablesInScopeHints { get; init; }
    /// <summary>Per-query override of identifier quoting (<c>null</c> inherits the context default).</summary>
    public bool? QuoteIdentifiers { get; init; }
    /// <summary>Per-query override of the naming convention (<c>null</c> inherits the context default).</summary>
    public INamingConvention? NamingConvention { get; init; }
    /// <summary>Per-query override of the SQL keyword case (<c>null</c> inherits the context default).</summary>
    public KeywordCase? KeywordCase { get; init; }
    /// <summary>Query tag rendered as a block comment (<c>/* tag */</c>) right after <c>SELECT</c>; <c>null</c> means no tag.</summary>
    public string? Tag { get; init; }
    /// <summary>Per-query override of the command timeout in seconds (<c>null</c> inherits the context default).</summary>
    public int? CommandTimeout { get; init; }
    /// <summary>Whether any join-carried option (all but <see cref="Tag"/>/<see cref="CommandTimeout"/>) is set.</summary>
    public bool HasJoinOptions => TableHints is not null || IndexHints is not null || IndexHintKind != default
        || TablesInScopeHints is not null || QuoteIdentifiers is not null || NamingConvention is not null
        || KeywordCase is not null;
}
