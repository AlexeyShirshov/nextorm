using System.Linq.Expressions;

namespace NextORM.Core;

/// <summary>
/// How a <c>FROM</c> source should be rendered: whether it needs an alias, its entity type, whether
/// joins follow it, the table hints to apply and the temporal clause (if any). Bundled so
/// <see cref="SqlSourceRenderer.MakeFrom(in SqlBuildContext, FromExpression, FromRenderOptions)"/> takes one value instead of a trailing list of flags.
/// </summary>
/// <param name="NeedAlias">Whether the source must be aliased.</param>
/// <param name="EntityType">Entity (or projection) type used to register the source columns.</param>
/// <param name="HasJoins">Whether joins follow the source, which changes how columns are registered.</param>
/// <param name="TableHints">Table-level hints rendered after the table name, or <c>null</c>.</param>
/// <param name="Temporal">The <c>FOR SYSTEM_TIME</c> clause rendered before the alias, or <c>null</c>.</param>
/// <param name="IndexHints">Index-hint index names rendered after the table name and before the alias, or <c>null</c>.</param>
/// <param name="IndexHintKind">The intent of <paramref name="IndexHints"/>.</param>
/// <param name="TablesInScopeHints">Hints applied to every physical table in the command's scope, or <c>null</c>.</param>
/// <param name="SourceParameter">
/// The lambda parameter that denotes this source when it is a navigation-injected join (#148-B R2.2),
/// or the prepared condition parameter of an ordinary <c>FROM</c> source, so alias resolution can bind
/// by occurrence identity instead of by CLR type. Without the identity binding an outer-reference
/// marker is resolved against the first source of its type, which is the root source: a parent-row
/// reference at correlation depth greater than one over the same entity type would then wrongly bind
/// to the outermost alias. <c>null</c> keeps the type-based resolution unchanged.
/// </param>
/// <param name="AdditionalSourceParameters">
/// Further lambda parameters that denote this source row, each bound by occurrence identity to the
/// same source entry as <paramref name="SourceParameter"/>: the sorting-key and projection
/// parameters of an ordinary <c>FROM</c> source. A nested subquery inside a sorting key or the
/// projection references that parameter as an outer row; without the identity binding it resolves by type against the first
/// same-typed source (the root), misbinding the parent row at correlation depth greater than one
/// over the same entity type. <c>null</c> keeps the type-based resolution for those parameters.
/// </param>
/// <param name="GlobalLock">
/// The whole-query <c>FOR UPDATE</c>/<c>FOR SHARE</c> lock of the statement, when a table-hint dialect
/// (SQL Server) must render it as a hint on every physical source. <c>null</c> when the statement has
/// no whole-query lock, or when a per-source lock (on <c>FromExpression.SourceLock</c>) takes precedence
/// for this source.
/// </param>
internal readonly record struct FromRenderOptions(
    bool NeedAlias,
    Type? EntityType,
    bool HasJoins,
    IReadOnlyList<string>? TableHints = null,
    TemporalClause? Temporal = null,
    IReadOnlyList<string>? IndexHints = null,
    IndexHintKind IndexHintKind = IndexHintKind.Use,
    IReadOnlyList<string>? TablesInScopeHints = null,
    ParameterExpression? SourceParameter = null,
    LockClause? GlobalLock = null,
    IReadOnlyList<ParameterExpression>? AdditionalSourceParameters = null);
