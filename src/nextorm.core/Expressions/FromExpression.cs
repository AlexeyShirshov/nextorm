using System.Linq.Expressions;

namespace NextORM.Core;

/// <summary>
/// Identifies a query source: a table name, an entity type, a subquery, a table-valued function, a
/// <c>PIVOT</c>/<c>UNPIVOT</c>, or one of the in-memory-only source kinds.
/// </summary>
public sealed class FromExpression
{
     /// <summary>
     /// Immutable binding attached to a raw source by
     /// <c>EntityBuilder&lt;TableAlias&gt;.BindEntity&lt;TEntity&gt;</c>: the entity whose global query
     /// filters may be injected into the source, together with the caller-declared output columns.
     /// The column list is owned, deduplicated and sorted case-insensitively.
     /// </summary>
     internal sealed class EntityBinding
     {
          /// <summary>Creates a binding for <paramref name="entityType"/> over <paramref name="availableColumns"/>.</summary>
          /// <param name="entityType">The entity whose configured or auto metadata governs the filters.</param>
          /// <param name="availableColumns">The normalized, caller-declared output columns of the raw source.</param>
          public EntityBinding(Type entityType, IReadOnlyList<string> availableColumns)
          {
               EntityType = entityType;
               AvailableColumns = availableColumns;
          }

          /// <summary>The bound entity type.</summary>
          public Type EntityType { get; }

          /// <summary>The declared output columns (sorted, deduplicated, case-insensitive).</summary>
          public IReadOnlyList<string> AvailableColumns { get; }
     }

     /// <summary>Creates a source for a mapped CLR entity type.</summary>
     /// <param name="srcType">The entity type.</param>
     public FromExpression(Type srcType) => SourceType = srcType;
     /// <summary>Creates a source for a named table.</summary>
     /// <param name="table">The table name.</param>
     /// <param name="isAutoMapped">Whether <paramref name="table"/> was derived from the entity type name.</param>
     /// <param name="sourceIsInterface">Whether the entity source type is an interface.</param>
      public FromExpression(string table, bool isAutoMapped = false, bool sourceIsInterface = false)
      {
          Table = table;
          IsAutoMapped = isAutoMapped;
          SourceIsInterface = sourceIsInterface;
      }
      /// <summary>Creates a mapped table source with a schema qualifier.</summary>
      internal FromExpression(string table, string? schema, bool isAutoMapped, bool sourceIsInterface)
      {
           Table = table;
           Schema = schema;
           IsAutoMapped = isAutoMapped;
           SourceIsInterface = sourceIsInterface;
           HasMappedTableProvenance = true;
      }
     /// <summary>Creates a source from a derived-table subquery.</summary>
     /// <param name="subQuery">The subquery that produces the rows.</param>
     public FromExpression(QueryCommand subQuery)
     {
          SubQuery = subQuery;
     }
     /// <summary>
     /// Creates a source for a named table whose readable columns are described by
     /// <paramref name="columnShape"/> rather than by entity metadata. Used to read the rows a
     /// data-modifying CTE returns: the name is the CTE (<c>from ins as "t1"</c>) and the shape carries
     /// the <c>RETURNING</c> projection so member access resolves to the returned columns.
     /// </summary>
     /// <param name="table">The table/CTE name.</param>
     /// <param name="columnShape">A prepared command whose projection describes the readable columns.</param>
     internal FromExpression(string table, QueryCommand columnShape)
     {
          Table = table;
          ColumnShape = columnShape;
          HasColumnShape = true;
     }
      /// <summary>Creates a source from a deferred temporary table or view.</summary>
      /// <param name="temporarySource">The temporary object to create and read.</param>
      internal FromExpression(ITemporarySource temporarySource)
      {
           TemporarySource = temporarySource;
           Table = temporarySource.Name;
     }
     /// <summary>Creates a source from a table-valued function.</summary>
     /// <param name="tableFunction">The table function call.</param>
     public FromExpression(TableFunctionExpression tableFunction)
     {
          TableFunction = tableFunction;
     }
     /// <summary>Creates a source from a <c>PIVOT</c>/<c>UNPIVOT</c>.</summary>
     /// <param name="pivot">The pivot definition.</param>
     public FromExpression(PivotExpression pivot)
     {
          Pivot = pivot;
     }
     internal FromExpression(LinqSourceExpression linqSource)
     {
          LinqSource = linqSource;
     }
     internal FromExpression(RawSqlSourceExpression rawSqlSource)
     {
          RawSqlSource = rawSqlSource;
     }
     internal FromExpression(DerivedFragmentExpression derivedFragment)
     {
          DerivedFragment = derivedFragment;
     }
     internal FromExpression(XmlNodesExpression xmlNodes)
     {
          XmlNodes = xmlNodes;
     }
     /// <summary>The explicit table name, or <c>null</c> when the source is not a plain named table.</summary>
      public readonly string? Table;
      /// <summary>The mapped schema qualifier, when present.</summary>
      internal readonly string? Schema;
      internal string? AttributeSchema { get; init; }

      internal string? ResolveSchema(ISqlDialect dialect) =>
           SchemaOverride ?? Schema ?? (AttributeSchema is not null
               && dialect is SqlDialectBase { UsesTableAttributeSchemaInFrom: true } ? AttributeSchema : null);
     /// <summary>
     /// Whether <see cref="Table"/> was derived from the entity type name (and is therefore subject
     /// to the active <see cref="INamingConvention"/>) rather than declared explicitly.
     /// </summary>
     public readonly bool IsAutoMapped;
     /// <summary>Whether the entity source type is an interface, so the convention can drop its <c>I</c> prefix.</summary>
     public readonly bool SourceIsInterface;
     /// <summary>The derived-table subquery, or <c>null</c> when the source is not a subquery.</summary>
     public readonly QueryCommand? SubQuery;
     /// <summary>
      /// Marks a deferred temporary table or view. <see cref="Table"/> holds its generated name.
      /// The context creates it in the same batch as the read.
      /// </summary>
      internal readonly ITemporarySource? TemporarySource;
     /// <summary>The entity type, used when the source is a mapped CLR type rather than a table name.</summary>
     public readonly Type? SourceType;
     /// <summary>
     /// Set when the source is a named table whose readable columns come from a projection rather than
     /// entity metadata (a data-modifying CTE read). The command supplies
     /// <see cref="QueryCommand.ResultType"/> and <see cref="QueryCommand.SelectList"/> to the column
     /// provider so member access resolves against the returned columns.
     /// </summary>
     internal readonly QueryCommand? ColumnShape;
     // The comparison-only copy keeps the source kind without retaining the defining command.
     internal bool HasColumnShape { get; }
     /// <summary>
     /// Set when the source is a table-valued function. Mutually exclusive with <see cref="Table"/>
     /// and <see cref="SubQuery"/>.
     /// </summary>
     public readonly TableFunctionExpression? TableFunction;
     /// <summary>
     /// Set when the source is a <c>PIVOT</c>/<c>UNPIVOT</c> over <see cref="PivotExpression.Inner"/>.
     /// Mutually exclusive with <see cref="Table"/>, <see cref="SubQuery"/>, <see cref="TableFunction"/>
     /// and <see cref="LinqSource"/>.
     /// </summary>
     public readonly PivotExpression? Pivot;
     /// <summary>
     /// Set when the source is produced by <c>SelectMany</c>/<c>GroupJoin</c>. In-memory only: the SQL
     /// providers reject it. Mutually exclusive with <see cref="Table"/>, <see cref="SubQuery"/> and
     /// <see cref="TableFunction"/>.
     /// </summary>
     internal readonly LinqSourceExpression? LinqSource;
     /// <summary>
     /// Set when the source is a raw SQL fragment rendered as a derived table. Mutually exclusive with
     /// <see cref="Table"/>, <see cref="SubQuery"/>, <see cref="TableFunction"/>, <see cref="Pivot"/> and
     /// <see cref="LinqSource"/>.
     /// </summary>
     internal readonly RawSqlSourceExpression? RawSqlSource;
     /// <summary>
     /// Set when the source is a SQL Server <c>xml.nodes()</c> rowset (a correlated
     /// <c>CROSS/OUTER APPLY</c> source). Mutually exclusive with <see cref="Table"/>,
     /// <see cref="SubQuery"/>, <see cref="TableFunction"/>, <see cref="Pivot"/>,
     /// <see cref="LinqSource"/> and <see cref="RawSqlSource"/>.
     /// </summary>
     internal readonly XmlNodesExpression? XmlNodes;
     /// <summary>
     /// Set when this source is an opaque derived fragment (see <see cref="DerivedFragmentExpression"/>).
     /// Mutually exclusive with <see cref="Table"/>, <see cref="SubQuery"/>, <see cref="RawSqlSource"/>
     /// and the other source kinds.
     /// </summary>
     internal readonly DerivedFragmentExpression? DerivedFragment;
     /// <summary>
     /// Whether <see cref="Table"/> names a same-batch table variable (a batch <c>OUTPUT ... INTO</c>
     /// capture source). A table variable is addressed by its bare <c>@name</c> and must never be
     /// identifier-quoted, unlike every other physical table source.
     /// </summary>
     internal bool IsTableVariableSource { get; init; }

     internal object? BatchTableVariableOwner { get; init; }
     /// <summary>
     /// Optional provider-specific hint attached to this derived-table source, or <c>null</c> when it has
     /// none. Set through <c>FromOptions.WithSubQueryHint</c>. Only dialects with an inline hint
     /// comment (PostgreSQL <c>pg_hint_plan</c>, MySQL/MariaDB optimizer hints) can express it; SQL Server
     /// rejects a query hint on a subselect, so the command is rejected there.
     /// </summary>
     internal string? SubQueryHint { get; init; }
     /// <summary>
     /// Set only on the derived sources the composite <c>All</c> lowering joins: the derived table's
     /// output aliases are also read by the enclosing command's own join predicate, so the occurrence
     /// must bind by parameter identity instead of the positional same-type lookup. Without it an
     /// earlier-registered projection source shifts the positional index and the reference resolves to
     /// the base table (or to nothing). Never part of a source's plan identity.
     /// </summary>
     internal bool BindOccurrenceByParameter { get; init; }
     /// <summary>
     /// Optional source-level row lock attached to this physical source, or <c>null</c> when the source
     /// carries none. Set through <see cref="FromOptions.ForUpdate()"/>/<see cref="FromOptions.ForShare()"/>
     /// (the primary source) or <see cref="JoinOptions.ForUpdate()"/>/<see cref="JoinOptions.ForShare()"/>
     /// (a join). Immutable and shared with any copied source; the target alias is resolved at render time
     /// from the existing alias provider, never stored here.
     /// </summary>
     internal LockClause? SourceLock { get; init; }
     /// <summary>
     /// Per-query override of the physical table name; <c>null</c> means the mapped or declared name is
     /// used. Set through <c>EntityBuilder&lt;TEntity&gt;.WithTableName</c>.
     /// </summary>
     internal readonly string? TableNameOverride;
     /// <summary>
     /// Per-query schema qualifier rendered before the table name; <c>null</c> means unqualified. Set
     /// through <c>EntityBuilder&lt;TEntity&gt;.WithSchema</c>.
     /// </summary>
     internal readonly string? SchemaOverride;
     /// <summary>
     /// Per-query database qualifier; <c>null</c> means the provider's default database. Set through
     /// <c>EntityBuilder&lt;TEntity&gt;.WithDatabase</c>.
     /// </summary>
     internal readonly string? DatabaseOverride;
     /// <summary>
     /// Per-query linked-server qualifier; <c>null</c> means the local server. Set through
     /// <c>EntityBuilder&lt;TEntity&gt;.WithServer</c>.
     /// </summary>
     internal readonly string? ServerOverride;
     /// <summary>
     /// Per-query raw SQL fragment rendered as the <c>FROM</c> source in place of the table. Set through
     /// <c>EntityBuilder&lt;TEntity&gt;.WithTableExpression</c>.
     /// </summary>
      internal readonly string? TableExpressionOverride;
       internal bool IsExplicitTableSource { get; init; }
       // Only metadata-backed physical sources use the internal table constructor.
       internal bool HasMappedTableProvenance { get; }
     /// <summary>
     /// Optional entity binding declared through <c>EntityBuilder&lt;TableAlias&gt;.BindEntity&lt;TEntity&gt;</c>
     /// for a direct raw source (<c>FromSql</c>/<c>From(string)</c>); <c>null</c> for an unbound source.
     /// Immutable and shared with any copied source.
     /// </summary>
     internal EntityBinding? SourceBinding { get; init; }

     /// <summary>
     /// Set when this source reads a recursive CTE through a typed self-reference
     /// (<see cref="CteReference"/>). The value is the reference's non-public owner token: the source is
     /// only a valid self-edge while that owner's scope is active (inside the defining step). A source
     /// carrying an owner that is not active is a foreign/unbound reference and is rejected during
     /// preparation, before any SQL is emitted. <c>null</c> for every ordinary source.
     /// </summary>
     internal object? RecursiveOwner { get; init; }

     /// <summary>Copies every source slot and applies the given overrides, falling back to the source's own.</summary>
     private FromExpression(FromExpression source, string? tableName, string? schema, string? database, string? server, string? tableExpression, EntityBinding? sourceBinding = null, ITemporarySource? temporarySource = null, string? table = null, QueryCommand? subQuery = null, PivotExpression? pivot = null)
     {
           Table = table ?? source.Table;
           Schema = source.Schema;
           AttributeSchema = source.AttributeSchema;
          IsAutoMapped = source.IsAutoMapped;
          SourceIsInterface = source.SourceIsInterface;
          SubQuery = subQuery ?? source.SubQuery;
          TemporarySource = temporarySource ?? source.TemporarySource;
          SourceType = source.SourceType;
          ColumnShape = source.ColumnShape;
          HasColumnShape = source.HasColumnShape;
          TableFunction = source.TableFunction;
          Pivot = pivot ?? source.Pivot;
          LinqSource = source.LinqSource;
          RawSqlSource = source.RawSqlSource;
          XmlNodes = source.XmlNodes;
          DerivedFragment = source.DerivedFragment;
          TableNameOverride = tableName ?? source.TableNameOverride;
          SchemaOverride = schema ?? source.SchemaOverride;
          DatabaseOverride = database ?? source.DatabaseOverride;
          ServerOverride = server ?? source.ServerOverride;
           TableExpressionOverride = tableExpression ?? source.TableExpressionOverride;
            IsExplicitTableSource = source.IsExplicitTableSource;
           HasMappedTableProvenance = source.HasMappedTableProvenance;
          SubQueryHint = source.SubQueryHint;
          SourceLock = source.SourceLock;
          SourceBinding = sourceBinding ?? source.SourceBinding;
          RecursiveOwner = source.RecursiveOwner;
          IsTableVariableSource = source.IsTableVariableSource;
          BatchTableVariableOwner = source.BatchTableVariableOwner;
          BindOccurrenceByParameter = source.BindOccurrenceByParameter;
     }

     private FromExpression(FromExpression source, RawSqlSourceExpression? raw, TableFunctionExpression? function,
          PivotExpression? pivot, XmlNodesExpression? xmlNodes)
          : this(source, null, null, null, null, null)
     {
          RawSqlSource = raw;
          TableFunction = function;
          Pivot = pivot;
          XmlNodes = xmlNodes;
          ColumnShape = null;
     }

     /// <summary>
     /// Creates a named source whose readable columns come from the recursive anchor's shape
     /// (<paramref name="reference"/>'s <see cref="CteReference.AnchorShape"/>) and which is bound to
     /// <paramref name="reference"/>'s owner token. Used by <c>From(CteReference&lt;TResult&gt;)</c>.
     /// </summary>
     internal static FromExpression ForRecursiveReference(CteReference reference)
          => new(reference.Name, reference.AnchorShape) { RecursiveOwner = reference.Owner };

     /// <summary>Whether any table-name/schema/database/server qualifier override is present.</summary>
     internal bool HasQualificationOverride => TableNameOverride is not null || SchemaOverride is not null || DatabaseOverride is not null || ServerOverride is not null;

     /// <summary>
     /// Returns a new source with the given per-query overrides applied; the original is not mutated so a
     /// metadata-cached source stays shared. A <c>null</c> argument keeps the current value.
     /// </summary>
     internal FromExpression WithOverrides(string? tableName, string? schema, string? database, string? server, string? tableExpression)
     {
          if (BatchTableVariableOwner is not null && (tableName is not null || schema is not null
               || database is not null || server is not null || tableExpression is not null))
               throw new NotSupportedException("A batch table variable source cannot be renamed, qualified, or replaced.");

          return new(this, tableName, schema, database, server, tableExpression);
     }

     /// <summary>
     /// Returns a copy of this source carrying <paramref name="binding"/>; the original is not mutated so
     /// a metadata-cached source stays shared.
     /// </summary>
     internal FromExpression WithEntityBinding(EntityBinding binding)
          => new(this, null, null, null, null, null, binding);

     /// <summary>
     /// Returns a copy of this source carrying the source-level row lock <paramref name="lock"/>; the
     /// original is not mutated so a metadata-cached source stays shared. The lock is immutable and
     /// travels with the source through every clone/override.
     /// </summary>
     internal FromExpression WithSourceLock(LockClause @lock)
          => new(this, null, null, null, null, null) { SourceLock = @lock };

     internal FromExpression WithTemporarySource(ITemporarySource temporarySource)
          => new(this, null, null, null, null, null, temporarySource: temporarySource, table: temporarySource.Name);

     internal FromExpression WithPhysicalTable(string table)
          => new(this, null, null, null, null, null, table: table);

     internal FromExpression WithRawSqlSource(RawSqlSourceExpression raw)
          => new(this, raw, TableFunction, Pivot, XmlNodes);

     internal FromExpression CloneForVariantExecution(Func<QueryCommand, QueryCommand> cloneQuery)
     {
          var result = this;
          if (Pivot is not null)
          {
               var inner = Pivot.Inner?.CloneForVariantExecution(cloneQuery);
               if (!ReferenceEquals(inner, Pivot.Inner))
                    result = new(result, null, null, null, null, null, pivot: Pivot.WithInner(inner!));
          }
          if (SubQuery is not null)
               result = new(result, null, null, null, null, null, subQuery: cloneQuery(SubQuery));
          return result;
     }

     // public override int GetHashCode()
     // {
     //      unchecked
     //      {
     //           var hash = new XxHash32();

     //           hash.Add(TableAlias);

     //           hash.Add(Table.GetHashCode());

     //           return hash.ToHashCode();
     //      }
     // }
     // public override bool Equals(object? obj)
     // {
     //      return Equals(obj as FromExpression);
     // }
     // public bool Equals(FromExpression? obj)
     // {
     //      if (obj is null) return false;

     //      return TableAlias == obj.TableAlias && Table.Equals(obj.Table);
     // }
     internal FromExpression? CloneForCache()
     {
          // This clone still supports raw preparation. SQL comparison removes runtime source state
          // separately, after cloning the graph that owns the derived commands.
          if (Pivot is not null)
          {
               var pivot = Pivot.CloneForCache();
               return ReferenceEquals(pivot, Pivot) ? this : new FromExpression(pivot) { SubQueryHint = SubQueryHint, SourceBinding = SourceBinding, SourceLock = SourceLock, BindOccurrenceByParameter = BindOccurrenceByParameter };
          }

          if (!string.IsNullOrEmpty(Table) || SourceType is not null || TableFunction is not null || LinqSource is not null || RawSqlSource is not null || XmlNodes is not null || DerivedFragment is not null) return this;

          return new FromExpression(SubQuery!.CloneForCache()) { SubQueryHint = SubQueryHint, SourceBinding = SourceBinding, SourceLock = SourceLock, BindOccurrenceByParameter = BindOccurrenceByParameter };// { TableAlias = TableAlias };
     }

     internal FromExpression ForSqlPlanKey(ExpressionVisitor rewriter)
     {
          var raw = RawSqlSource?.ForSqlPlanKey();
          var function = TableFunction?.ForSqlPlanKey(rewriter);
          var pivot = Pivot?.ForSqlPlanKey(rewriter);
          var xmlNodes = XmlNodes;
          if (xmlNodes is not null)
          {
               var operand = rewriter.Visit(xmlNodes.Operand);
               if (!ReferenceEquals(operand, xmlNodes.Operand))
                    xmlNodes = new XmlNodesExpression(operand, xmlNodes.XPath);
          }

          return ColumnShape is null && ReferenceEquals(raw, RawSqlSource) && ReferenceEquals(function, TableFunction)
               && ReferenceEquals(pivot, Pivot) && ReferenceEquals(xmlNodes, XmlNodes)
               ? this
               : new FromExpression(this, raw, function, pivot, xmlNodes);
     }
}
