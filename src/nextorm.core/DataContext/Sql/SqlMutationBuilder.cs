using System.Text;

namespace NextORM.Core;

/// <summary>
/// Renders the SQL text of a mutation command. The DML analogue of <c>SqlBuilder</c>: it turns
/// the command's target table, columns and values into a parameterised statement, resolving the naming
/// convention and identifier quoting for the target provider. Split from the statement model
/// (<see cref="MutationCommand"/>) and from execution (<see cref="QueryExecutor"/>) so each stays
/// cohesive.
/// </summary>
internal static class SqlMutationBuilder
{
    /// <summary>
    /// Renders an <c>INSERT ... VALUES</c> statement for <paramref name="command"/>, returning the SQL
    /// text together with its bound parameters. Column references are emitted verbatim; captured values
    /// become parameters named by <see cref="DefaultParameterProvider"/>.
    /// </summary>
    /// <param name="dialect">The active SQL dialect.</param>
    /// <param name="quoteIdentifiers">Whether physical identifiers must be quoted.</param>
    /// <param name="namingConvention">Convention applied to auto-derived table/column names, or <see langword="null"/>.</param>
    /// <param name="command">The insert command to render.</param>
    /// <param name="keywordCase">The letter case in which SQL keywords are emitted.</param>
    /// <param name="sourceSql">The rendered <c>SELECT</c> of an <c>INSERT ... SELECT</c> command, or <see langword="null"/> for a <c>VALUES</c> insert.</param>
    /// <param name="sourceParameters">The parameters referenced by <paramref name="sourceSql"/>, or <see langword="null"/> for a <c>VALUES</c> insert.</param>
    /// <param name="parameterProvider">The provider that names the literal parameters, or <see langword="null"/> to start a fresh sequence. A data-modifying CTE passes the enclosing command's provider so its parameters keep the whole statement's numbering.</param>
    /// <param name="renderKind">How the statement is rendered. Only an ad-hoc or batch render lowers a text value into a literal (D4g); the default keeps the prepared path byte-identical.</param>
    /// <param name="captureInto">A batch-capture target: when set, the statement writes its returning columns into this table variable through <c>OUTPUT ... INTO</c> and emits no client output. <see langword="null"/> keeps every existing form unchanged.</param>
    /// <param name="metadataProvider">Resolves scope-specific metadata for the target and its columns.</param>
    /// <param name="capture">Records planner-owned placeholders for an eligible plain VALUES batch step.</param>
    /// <param name="conflictPredicateSql">The translated conflict action condition, without the WHERE keyword.</param>
    /// <param name="conflictParameters">The parameters bound by the conflict action condition.</param>
    /// <param name="returningAliases">Optional names for the projected columns of a PostgreSQL INSERT CTE.</param>
    /// <param name="expressionSql">Rendered fragments of the command's server-expression values, keyed by (column, row); <see langword="null"/> when the command carries none.</param>
    /// <param name="expressionParameters">The parameters allocated while rendering <paramref name="expressionSql"/>, seeded into the statement's parameter list so the lowering projects them with the rest.</param>
    /// <param name="sharedLowering">A lowering instance shared with the expression pre-render, or <see langword="null"/> to resolve one from <paramref name="renderKind"/>.</param>
    /// <returns>The rendered SQL and the parameters it references.</returns>
    internal static (string Sql, List<Parameter> Parameters) MakeInsert(
        ISqlDialect dialect,
        bool quoteIdentifiers,
        INamingConvention? namingConvention,
        InsertCommand command,
        KeywordCase keywordCase = KeywordCase.Lower,
        string? sourceSql = null,
        IReadOnlyList<Parameter>? sourceParameters = null,
        IParameterProvider? parameterProvider = null,
        MutationRenderKind renderKind = MutationRenderKind.Prepared,
        OutputIntoClause? captureInto = null,
        IEntityMetadataProvider? metadataProvider = null,
        SqlParameterTemplateCapture? capture = null,
        string? conflictPredicateSql = null,
        IReadOnlyList<Parameter>? conflictParameters = null,
        IReadOnlyList<string?>? returningAliases = null,
        IReadOnlyDictionary<(int Column, int Row), string>? expressionSql = null,
        IReadOnlyList<Parameter>? expressionParameters = null,
        MutationParameterLowering? sharedLowering = null)
    {
        var parameters = expressionParameters is { Count: > 0 } ? new List<Parameter>(expressionParameters) : new List<Parameter>();
        var lowering = sharedLowering ?? MutationParameterLowering.For(dialect, renderKind);
        var writer = StringBuilderPool.Shared.Get();

        try
        {
            var scopedMetadata = command.MappingVariant == MappingVariant.Default ? null : metadataProvider?.GetMetadata(command.EntityType, command.MappingVariant);
            var table = RenderTableReference(dialect, quoteIdentifiers, scopedMetadata?.TableName ?? command.TableName, scopedMetadata?.Schema ?? command.TableSchema, scopedMetadata is null && command.IsTableNameAuto, command.EntityType, namingConvention);

            var ignoreViaPrefix = command.IgnoreConflicts && dialect.SupportsInsertIgnore;
            if (command.IgnoreConflicts && !ignoreViaPrefix && !dialect.SupportsOnConflictDoNothing)
                throw new NotSupportedException(
                    $"{dialect.GetType().Name} cannot skip conflicting rows: it has neither an INSERT OR IGNORE/INSERT IGNORE form nor ON CONFLICT DO NOTHING.");

            var emitConflictDoNothing = command.IgnoreConflicts && !ignoreViaPrefix;
            var overrideIdentity = command.KeepIdentity ? dialect.MakeOverridingSystemValue(keywordCase) : string.Empty;

            writer.Append(ignoreViaPrefix ? dialect.MakeInsertIgnoreInto(keywordCase) : SqlKeywords.Of(keywordCase, "insert into "));
            writer.Append(table);
            if (command.ConflictSelect is not null)
                writer.Append(SqlKeywords.Of(keywordCase, " as ")).Append(DefaultAliasProvider.GetAliasName(1));

            var returningColumns = RenderReturningColumns(dialect, quoteIdentifiers, namingConvention, command, command.MappingVariant, metadataProvider);
            if (returningAliases is not null && returningColumns is not null)
            {
                var aliased = new string[returningColumns.Count];
                for (var i = 0; i < aliased.Length; i++)
                    aliased[i] = returningAliases[i] is { } alias
                        ? returningColumns[i] + SqlKeywords.Of(keywordCase, " as ") + dialect.QuoteIdentifier(alias)
                        : returningColumns[i];
                returningColumns = aliased;
            }

            SqlParameterTemplateRecorder? recorder = null;
            if (command.Source is not null)
                RenderSourceInsert(writer, dialect, quoteIdentifiers, namingConvention, command, returningColumns, sourceSql, sourceParameters, parameters, keywordCase, overrideIdentity, emitConflictDoNothing, captureInto, metadataProvider, conflictPredicateSql);
            else if (command.Columns.Count == 0 && command.DynamicColumns is null)
                RenderDefaultValuesInsert(writer, dialect, quoteIdentifiers, namingConvention, command, returningColumns, keywordCase, emitConflictDoNothing, captureInto, metadataProvider, conflictPredicateSql);
            else
            {
                // Captured offsets describe this writer, not a later batch or identity wrapper.
                if (!command.KeepIdentity && command.OutputInto is null && command.DynamicColumns is null)
                {
                    recorder = capture?.CreateFragment();
                }
                RenderValuesInsert(writer, dialect, quoteIdentifiers, namingConvention, command, returningColumns, parameters, keywordCase, command.MappingVariant == MappingVariant.Default || parameterProvider is PrefixedParameterProvider ? parameterProvider : new PrefixedParameterProvider(parameterProvider ?? new DefaultParameterProvider(), command.MappingVariant.ParameterPrefix), overrideIdentity, emitConflictDoNothing, lowering, captureInto, metadataProvider, recorder, conflictPredicateSql, expressionSql);
            }

            if (conflictParameters is not null)
                parameters.AddRange(conflictParameters);

            var sql = writer.ToString();

            if (command.KeepIdentity && dialect.RequiresIdentityInsertToggle)
                sql = dialect.MakeIdentityInsertOn(table, keywordCase) + "; " + sql + "; " + dialect.MakeIdentityInsertOff(table, keywordCase);

            sql = WrapTableVariableReadBack(sql, dialect, quoteIdentifiers, namingConvention, command.OutputInto, keywordCase, command.MappingVariant, metadataProvider);

            var bindings = lowering.Project(parameters);
            if (recorder is not null && bindings.Count == parameters.Count)
            {
                capture!.RegisterFragment(sql, recorder);
            }
            return (sql, bindings);
        }
        finally
        {
            StringBuilderPool.Shared.Return(writer);
        }
    }

    // INSERT ... SELECT: the target columns are followed by the source query, not by VALUES. The
    // provider-specific return clauses keep their usual placement (OUTPUT before the source,
    // RETURNING after it).
    private static void RenderSourceInsert(
        StringBuilder writer,
        ISqlDialect dialect,
        bool quoteIdentifiers,
        INamingConvention? namingConvention,
        InsertCommand command,
        IReadOnlyList<string>? returningColumns,
        string? sourceSql,
        IReadOnlyList<Parameter>? sourceParameters,
        List<Parameter> parameters,
        KeywordCase keywordCase,
        string overrideIdentity,
        bool emitConflictDoNothing,
        OutputIntoClause? captureInto,
        IEntityMetadataProvider? metadataProvider,
        string? conflictPredicateSql)
    {
        if (sourceSql is null || sourceParameters is null)
            throw new BuildSqlCommandException("An INSERT ... SELECT command is missing its rendered source SQL.");

        AppendColumnList(writer, dialect, quoteIdentifiers, namingConvention, command.SourceColumns!, variant: command.MappingVariant, metadataProvider: metadataProvider);

        if (overrideIdentity.Length > 0)
            writer.Append(overrideIdentity);

        AppendOutputClauses(writer, dialect, quoteIdentifiers, namingConvention, command.OutputInto, returningColumns, deleted: false, keywordCase, captureInto, command.MappingVariant, metadataProvider);

        writer.Append(' ').Append(sourceSql);

        if (emitConflictDoNothing)
            writer.Append(dialect.MakeOnConflictDoNothing(keywordCase));

        AppendInsertConflictSelect(writer, dialect, quoteIdentifiers, namingConvention, command, keywordCase, metadataProvider, conflictPredicateSql);

        if (returningColumns is not null && SupportsReturning(dialect, command))
            writer.Append(dialect.MakeReturning(returningColumns, keywordCase));

        if (sourceParameters.Count > 0)
            parameters.AddRange(sourceParameters);
    }

    // An insert that writes no column at all is an all-defaults row. T-SQL places OUTPUT before the
    // default-values form, the ANSI RETURNING clause after it (MySQL has neither).
    private static void RenderDefaultValuesInsert(
        StringBuilder writer,
        ISqlDialect dialect,
        bool quoteIdentifiers,
        INamingConvention? namingConvention,
        InsertCommand command,
        IReadOnlyList<string>? returningColumns,
        KeywordCase keywordCase,
        bool emitConflictDoNothing,
        OutputIntoClause? captureInto,
        IEntityMetadataProvider? metadataProvider,
        string? conflictPredicateSql)
    {
        if (!dialect.SupportsDefaultValues)
            throw new NotSupportedException($"{dialect.GetType().Name} cannot insert a row that writes only column defaults.");

        AppendOutputClauses(writer, dialect, quoteIdentifiers, namingConvention, command.OutputInto, returningColumns, deleted: false, keywordCase, captureInto, command.MappingVariant, metadataProvider);

        writer.Append(dialect.MakeDefaultValues(keywordCase));

        if (emitConflictDoNothing)
            writer.Append(dialect.MakeOnConflictDoNothing(keywordCase));

        AppendInsertConflictSelect(writer, dialect, quoteIdentifiers, namingConvention, command, keywordCase, metadataProvider, conflictPredicateSql);

        if (returningColumns is not null && SupportsReturning(dialect, command))
            writer.Append(dialect.MakeReturning(returningColumns, keywordCase));
    }

    private static void RenderValuesInsert(
        StringBuilder writer,
        ISqlDialect dialect,
        bool quoteIdentifiers,
        INamingConvention? namingConvention,
        InsertCommand command,
        IReadOnlyList<string>? returningColumns,
        List<Parameter> parameters,
        KeywordCase keywordCase,
        IParameterProvider? parameterProvider,
        string overrideIdentity,
        bool emitConflictDoNothing,
        MutationParameterLowering lowering,
        OutputIntoClause? captureInto,
        IEntityMetadataProvider? metadataProvider,
        SqlParameterTemplateRecorder? recorder,
        string? conflictPredicateSql,
        IReadOnlyDictionary<(int Column, int Row), string>? expressionSql = null)
    {
        parameterProvider ??= new DefaultParameterProvider();
        if (command.MappingVariant != MappingVariant.Default && parameterProvider is not PrefixedParameterProvider)
            parameterProvider = new PrefixedParameterProvider(parameterProvider, command.MappingVariant.ParameterPrefix);

        AppendColumnList(writer, dialect, quoteIdentifiers, namingConvention, ColumnProperties(command.Columns), command.DynamicColumns, command.MappingVariant, metadataProvider);

        if (overrideIdentity.Length > 0)
            writer.Append(overrideIdentity);

        // T-SQL places OUTPUT between the column list and VALUES; the ANSI RETURNING clause is
        // appended after VALUES (below). The returned column set is either the explicit
        // ReturningColumns of a Returning()/Returning(projection) terminal, or the single
        // identity/key column of the ReturningIdentity/ReturningKey terminals. An OUTPUT INTO
        // target is emitted first, followed by the client OUTPUT when both are requested.
        AppendOutputClauses(writer, dialect, quoteIdentifiers, namingConvention, command.OutputInto, returningColumns, deleted: false, keywordCase, captureInto, command.MappingVariant, metadataProvider);

        writer.Append(SqlKeywords.Of(keywordCase, " values "));

        AppendValuesRows(writer, dialect, quoteIdentifiers, namingConvention, command.Columns, command.RowCount, parameters, keywordCase, parameterProvider, lowering, command.DynamicColumns, recorder, expressionSql);

        if (emitConflictDoNothing)
            writer.Append(dialect.MakeOnConflictDoNothing(keywordCase));

        AppendInsertConflictSelect(writer, dialect, quoteIdentifiers, namingConvention, command, keywordCase, metadataProvider, conflictPredicateSql);

        if (returningColumns is not null && SupportsReturning(dialect, command))
            writer.Append(dialect.MakeReturning(returningColumns, keywordCase));
    }

    private static void AppendInsertConflictSelect(
        StringBuilder writer,
        ISqlDialect dialect,
        bool quoteIdentifiers,
        INamingConvention? namingConvention,
        InsertCommand command,
        KeywordCase keywordCase,
        IEntityMetadataProvider? metadataProvider,
        string? conflictPredicateSql)
    {
        if (command.ConflictSelect is not { } conflict)
            return;

        if (dialect is not SqlDialectBase { SupportsOnConflictDoSelect: true })
            throw new NotSupportedException("ON CONFLICT DO SELECT requires a PostgreSQL dialect configured for server version 19 or later.");

        if (command.IgnoreConflicts || conflict.Keys.Count == 0 || command.ReturningColumns is not { Count: > 0 })
            throw new BuildSqlCommandException("ON CONFLICT DO SELECT requires conflict columns and RETURNING and cannot be combined with conflict ignoring.");

        var keys = RenderColumns(dialect, quoteIdentifiers, namingConvention, conflict.Keys, command.MappingVariant, metadataProvider);
        writer.Append(SqlKeywords.Of(keywordCase, " on conflict ("))
            .AppendJoin(", ", keys)
            .Append(SqlKeywords.Of(keywordCase, ") do select"));

        writer.Append(SqlKeywords.Of(keywordCase, conflict.Lock switch
        {
            ConflictSelectLock.None => "",
            ConflictSelectLock.Update => " for update",
            ConflictSelectLock.NoKeyUpdate => " for no key update",
            ConflictSelectLock.Share => " for share",
            ConflictSelectLock.KeyShare => " for key share",
            _ => throw new BuildSqlCommandException("Unsupported ON CONFLICT DO SELECT lock mode.")
        }));

        if (conflict.Predicate is not null)
        {
            if (string.IsNullOrWhiteSpace(conflictPredicateSql))
                throw new BuildSqlCommandException("ON CONFLICT DO SELECT action predicate was not translated.");

            writer.Append(SqlKeywords.Of(keywordCase, " where ")).Append(conflictPredicateSql);
        }
    }

    /// <summary>
    /// Renders a key upsert for <paramref name="command"/> as the dialect's native form:
    /// <c>INSERT ... ON CONFLICT ... DO UPDATE</c>, <c>INSERT ... ON DUPLICATE KEY UPDATE</c> or
    /// <c>MERGE</c>. The rows are the would-be inserted rows; the matched branch assigns the non-key
    /// columns from the incoming row.
    /// </summary>
    /// <param name="dialect">The active SQL dialect.</param>
    /// <param name="quoteIdentifiers">Whether physical identifiers must be quoted.</param>
    /// <param name="namingConvention">Convention applied to auto-derived table/column names, or <see langword="null"/>.</param>
    /// <param name="command">The key-upsert command to render.</param>
    /// <param name="keywordCase">The letter case in which SQL keywords are emitted.</param>
    /// <param name="parameterProvider">The provider that names the literal parameters, or <see langword="null"/> to start a fresh sequence.</param>
    /// <param name="sourceSql">The rendered <c>SELECT</c> of a query-sourced full <c>MERGE</c> (<c>USING (&lt;select&gt;) AS source</c>), or <see langword="null"/> for a <c>VALUES</c> source.</param>
    /// <param name="sourceParameters">The parameters referenced by <paramref name="sourceSql"/>, or <see langword="null"/>.</param>
    /// <param name="parameters">The shared parameter accumulator (branch conditions and <c>VALUES</c> rows), or <see langword="null"/> to start a new one.</param>
    /// <param name="matchConditionSql">The rendered <c>ON &lt;condition&gt;</c> of an explicit match, or <see langword="null"/> to match on the keys.</param>
    /// <param name="branchConditions">The rendered <c>AND &lt;condition&gt;</c> of each branch in order, or <see langword="null"/>.</param>
    /// <param name="targetFilterSql">The rendered <c>target</c>-qualified global-filter predicate to AND into the <c>ON</c> and every <c>WHEN NOT MATCHED BY SOURCE</c> arm, or <see langword="null"/> when no filter is active.</param>
    /// <param name="dataContext">The executing context, used to enforce the bridge fail-closed expectation before any upsert SQL is produced. <see langword="null"/> (no context known) keeps the existing behavior.</param>
    /// <param name="renderKind">How the statement is rendered. Only an ad-hoc or batch render lowers a text value into a literal (D4g); the default keeps the prepared path byte-identical.</param>
    /// <param name="branchAssignments">The rendered assignment fragment of each full-MERGE branch in order, or <see langword="null"/> when no branch carries explicit assignments.</param>
    /// <param name="keyUpdateFragment">The rendered <c>SET</c> list of a key-upsert expression update, or <see langword="null"/> for the no-argument form.</param>
    /// <param name="keyInsertFragment">The rendered insert column/value lists of a key-upsert expression insert, or <see langword="null"/> for the no-argument form.</param>
    /// <param name="captureInto">A batch-capture target: when set, the <c>MERGE</c> output (including <c>$action</c>) is written into this table variable through <c>OUTPUT ... INTO</c>.</param>
    /// <param name="metadataProvider">Resolves scope-specific metadata for the target and source columns.</param>
    /// <returns>The rendered SQL and the parameters it references.</returns>
    /// <exception cref="NotSupportedException">The dialect has no <c>ON CONFLICT</c>, <c>ON DUPLICATE KEY</c> or <c>MERGE</c> form.</exception>
    /// <exception cref="InvalidOperationException">The context expects imported filters that the resolved metadata no longer carries.</exception>
    internal static (string Sql, List<Parameter> Parameters) MakeMerge(
        ISqlDialect dialect,
        bool quoteIdentifiers,
        INamingConvention? namingConvention,
        MergeCommand command,
        KeywordCase keywordCase = KeywordCase.Lower,
        IParameterProvider? parameterProvider = null,
        string? sourceSql = null,
        IReadOnlyList<Parameter>? sourceParameters = null,
        List<Parameter>? parameters = null,
        string? matchConditionSql = null,
        IReadOnlyList<string?>? branchConditions = null,
        string? targetFilterSql = null,
        IDataContext? dataContext = null,
        MutationRenderKind renderKind = MutationRenderKind.Prepared,
        IReadOnlyList<MergeAssignmentFragment?>? branchAssignments = null,
        MergeAssignmentFragment? keyUpdateFragment = null,
        MergeAssignmentFragment? keyInsertFragment = null,
        OutputIntoClause? captureInto = null,
        IEntityMetadataProvider? metadataProvider = null)
    {
        // Merge/upsert is the one DML path that reads the target's global filters at render time
        // (RenderMerge's native-upsert fallback). A command built before DataContextCache.Clear and
        // rendered after it must not silently skip the filter, so run the same context-wide fail-closed
        // check as the SELECT funnel before any upsert SQL is produced. No expectations means no-op.
        QueryFilterExpectations.EnsureExpectedFiltersPresent(dataContext);

        parameterProvider ??= new DefaultParameterProvider();
        if (command.MappingVariant != MappingVariant.Default && parameterProvider is not PrefixedParameterProvider)
            parameterProvider = new PrefixedParameterProvider(parameterProvider, command.MappingVariant.ParameterPrefix);
        parameters ??= new List<Parameter>();
        var lowering = MutationParameterLowering.For(dialect, renderKind);
        var writer = StringBuilderPool.Shared.Get();

        try
        {
            if (command.Branches is not null)
                RenderFullMerge(writer, dialect, quoteIdentifiers, namingConvention, command, parameters, keywordCase, parameterProvider, sourceSql, sourceParameters, matchConditionSql, branchConditions, targetFilterSql, lowering, branchAssignments, captureInto, metadataProvider);
            else if (dialect.SupportsMerge)
                RenderMerge(writer, dialect, quoteIdentifiers, namingConvention, command, parameters, keywordCase, parameterProvider, targetFilterSql, lowering, keyUpdateFragment, keyInsertFragment, captureInto, metadataProvider);
            else if (dialect.SupportsOnConflict || dialect.SupportsOnDuplicateKey)
                RenderOnConflictUpsert(writer, dialect, quoteIdentifiers, namingConvention, command, parameters, keywordCase, parameterProvider, lowering, keyUpdateFragment, keyInsertFragment, metadataProvider);
            else
                throw new NotSupportedException(
                    $"{dialect.GetType().Name} does not support key upsert: it has no ON CONFLICT, ON DUPLICATE KEY or MERGE form.");

            return (writer.ToString(), lowering.Project(parameters));
        }
        finally
        {
            StringBuilderPool.Shared.Return(writer);
        }
    }

    /// <summary>
    /// Renders a <c>DELETE</c> statement for <paramref name="command"/>. The row filter is either the
    /// already-rendered <paramref name="whereSql"/> of the predicate form, the declared key equalities of
    /// the <c>Delete(entity)</c> form, or nothing (the explicit <c>All()</c> full-table delete).
    /// </summary>
    /// <param name="dialect">The active SQL dialect.</param>
    /// <param name="quoteIdentifiers">Whether physical identifiers must be quoted.</param>
    /// <param name="namingConvention">Convention applied to auto-derived table/column names, or <see langword="null"/>.</param>
    /// <param name="command">The delete command to render.</param>
    /// <param name="whereSql">The rendered condition of the predicate form, or <see langword="null"/>; its parameters are already in <paramref name="parameters"/>.</param>
    /// <param name="parameters">The parameters of <paramref name="whereSql"/>; key values are appended to it.</param>
    /// <param name="keywordCase">The letter case in which SQL keywords are emitted.</param>
    /// <param name="parameterProvider">The provider that names the key parameters, or <see langword="null"/> to start a fresh sequence. A batch passes the shared provider so its parameters do not collide with the other statements'.</param>
    /// <param name="renderKind">How the statement is rendered. Only an ad-hoc or batch render lowers a text value into a literal (D4g); the default keeps the prepared path byte-identical.</param>
    /// <param name="lowering">The lowering the statement's <c>WHERE</c> fragment was rendered with, or <see langword="null"/> to resolve one from <paramref name="renderKind"/>. A caller that renders the fragment itself passes its instance so the fragment's occurrences and the key values accumulate on one projection.</param>
    /// <param name="captureInto">A batch-capture target: when set, the removed rows are written into this table variable through <c>OUTPUT ... INTO</c> and no client output or automatic read-back is emitted.</param>
    /// <param name="metadataProvider">Resolves scope-specific metadata for the target and its columns.</param>
    /// <returns>The rendered SQL and the parameters it references.</returns>
    /// <param name="renderKeySelection">Renders the bounded key query with the supplied projection, when needed.</param>
    /// <param name="capture">Carries the recorded predicate of a plain predicate-only batch delete.</param>
    internal static (string Sql, List<Parameter> Parameters) MakeDelete(
        ISqlDialect dialect,
        bool quoteIdentifiers,
        INamingConvention? namingConvention,
        DeleteCommand command,
        string? whereSql,
        List<Parameter> parameters,
        KeywordCase keywordCase = KeywordCase.Lower,
        IParameterProvider? parameterProvider = null,
        MutationRenderKind renderKind = MutationRenderKind.Prepared,
        MutationParameterLowering? lowering = null,
        OutputIntoClause? captureInto = null,
        IEntityMetadataProvider? metadataProvider = null,
        Func<string, string>? renderKeySelection = null,
        SqlParameterTemplateCapture? capture = null)
    {
        lowering ??= MutationParameterLowering.For(dialect, renderKind);
        var writer = StringBuilderPool.Shared.Get();

        try
        {
            var table = ResolveTableName(command.TableName, command.IsTableNameAuto, command.EntityType, namingConvention);
            if (command.MappingVariant != MappingVariant.Default && metadataProvider is not null)
                table = ResolveTableName(metadataProvider.GetMetadata(command.EntityType, command.MappingVariant).TableName ?? table, false, command.EntityType, namingConvention);
            var targetName = table;
            var schema = command.MappingVariant == MappingVariant.Default ? command.Schema : metadataProvider?.GetMetadata(command.EntityType, command.MappingVariant).Schema ?? command.Schema;
            table = RenderTableReference(dialect, quoteIdentifiers, table, schema, false, command.EntityType, namingConvention);

            if (command.BoundedKeys is { Length: > 0 } boundedKeys)
            {
                if (renderKeySelection is null)
                    throw new NotSupportedException("Bounded DELETE is not supported by this mutation renderer.");

                // A derived alias must not hide the outer DELETE target, even when quoted.
                const string defaultAlias = "nextorm_keys";
                var selectionAlias = System.Globalization.CultureInfo.InvariantCulture.CompareInfo.Compare(
                    targetName.TrimEnd(), defaultAlias, System.Globalization.CompareOptions.IgnoreCase |
                    System.Globalization.CompareOptions.IgnoreNonSpace | System.Globalization.CompareOptions.IgnoreWidth) == 0
                    ? "bounded_delete_selection"
                    : defaultAlias;
                var projection = new string[boundedKeys.Length];
                var equality = new string[boundedKeys.Length];
                for (var i = 0; i < boundedKeys.Length; i++)
                {
                    var column = RenderColumnReference(dialect, quoteIdentifiers, boundedKeys[i], namingConvention, command.MappingVariant, metadataProvider);
                    var alias = "nextorm_key_" + i.ToString(System.Globalization.CultureInfo.InvariantCulture);
                    projection[i] = column + SqlKeywords.Of(keywordCase, " as ") + alias;
                    equality[i] = selectionAlias + "." + alias + " = " + table + "." + column;
                }

                var selection = renderKeySelection(string.Join(", ", projection));
                whereSql = SqlKeywords.Of(keywordCase, "exists (select 1 from (") + selection +
                    SqlKeywords.Of(keywordCase, ") as ") + selectionAlias + SqlKeywords.Of(keywordCase, " where ") +
                    string.Join(SqlKeywords.Of(keywordCase, " and "), equality) + ")";
            }

            writer.Append(dialect.MakeDeleteHead(table, keywordCase));

            var returningColumns = RenderColumnsOrNull(dialect, quoteIdentifiers, namingConvention, command.ReturningColumns, command.MappingVariant, metadataProvider);

            // T-SQL places OUTPUT between the target and the filter; the ANSI RETURNING clause is appended
            // after the filter (below). MySQL/MariaDB have neither. DELETE reads the removed row through
            // the deleted alias.
            AppendOutputClauses(writer, dialect, quoteIdentifiers, namingConvention, command.OutputInto, returningColumns, deleted: true, keywordCase, captureInto, command.MappingVariant, metadataProvider);

            var wroteWhere = false;
            if (command.Keys is { Count: > 0 } keys)
            {
                IParameterProvider provider = parameterProvider ?? new DefaultParameterProvider();
                if (command.MappingVariant != MappingVariant.Default)
                    provider = new PrefixedParameterProvider(provider, command.MappingVariant.ParameterPrefix);
                writer.Append(SqlKeywords.Of(keywordCase, " where "));

                for (var i = 0; i < keys.Count; i++)
                {
                    if (i > 0)
                        writer.Append(SqlKeywords.Of(keywordCase, " and "));

                    var column = RenderColumnReference(dialect, quoteIdentifiers, keys[i].Property, namingConvention, command.MappingVariant, metadataProvider);
                    writer.Append(column).Append(" = ");
                    AppendValue(
                        writer,
                        dialect,
                        parameters,
                        provider,
                        DurationStorage.ToParameterValue(keys[i].Value, keys[i].Property, dialect),
                        lowering);
                }

                wroteWhere = true;
            }

            // The key form still carries the target entity's global filter: it is appended after the key
            // equalities so the row is matched by key AND filter.
            SqlParameterTemplateRecorder? recorder = null;
            if (!string.IsNullOrEmpty(whereSql))
            {
                writer.Append(SqlKeywords.Of(keywordCase, wroteWhere ? " and " : " where "));
                if (capture is not null && command is { Keys: null, BoundedKeys: null, OutputInto: null }
                    && captureInto is null && capture.TryGetFragment(whereSql, out var predicateRecorder))
                {
                    recorder = capture.CreateFragment();
                    recorder.AppendOccurrences(predicateRecorder, writer.Length);
                }
                writer.Append(whereSql);
                wroteWhere = true;
            }

            if (!wroteWhere && dialect.DeleteRequiresWhere)
            {
                writer.Append(SqlKeywords.Of(keywordCase, " where 1"));
            }

            if (returningColumns is not null && dialect.SupportsReturning)
                writer.Append(dialect.MakeReturning(returningColumns, keywordCase));

            if (dialect.MakeDeleteSuffix(keywordCase) is { } suffix)
                writer.Append(suffix);

            var deleteSql = WrapTableVariableReadBack(writer.ToString(), dialect, quoteIdentifiers, namingConvention, command.OutputInto, keywordCase, command.MappingVariant, metadataProvider);
            var bindings = lowering.Project(parameters);
            if (recorder is not null && bindings.Count == parameters.Count)
            {
                capture!.RegisterFragment(deleteSql, recorder);
            }
            return (deleteSql, bindings);
        }
        finally
        {
            StringBuilderPool.Shared.Return(writer);
        }
    }

    /// <summary>
    /// Renders an <c>UPDATE</c> statement for <paramref name="command"/>. The <c>SET</c> list arrives
    /// already rendered (its parameters are in <paramref name="parameters"/>); the row filter is either
    /// the already-rendered <paramref name="whereSql"/> of the predicate form, the declared key
    /// equalities of the <c>Update(entity)</c> form, or nothing when no predicate was given (the whole
    /// table is updated).
    /// </summary>
    /// <param name="dialect">The active SQL dialect.</param>
    /// <param name="quoteIdentifiers">Whether physical identifiers must be quoted.</param>
    /// <param name="namingConvention">Convention applied to auto-derived table/column names, or <see langword="null"/>.</param>
    /// <param name="command">The update command to render.</param>
    /// <param name="setSql">The rendered <c>&lt;column&gt; = &lt;value&gt;</c> list, without the <c>SET</c> keyword.</param>
    /// <param name="parameters">The parameters of <paramref name="setSql"/> and of <paramref name="whereSql"/>; key values are appended to it.</param>
    /// <param name="whereSql">The rendered condition of the predicate form, or <see langword="null"/>.</param>
    /// <param name="parameterProvider">The provider that names the key parameters; shared with the <c>SET</c>/<c>WHERE</c> renderers so parameter names do not collide.</param>
    /// <param name="keywordCase">The letter case in which SQL keywords are emitted.</param>
    /// <param name="renderKind">How the statement is rendered. Only an ad-hoc or batch render lowers a text value into a literal (D4g); the default keeps the prepared path byte-identical.</param>
    /// <param name="lowering">The lowering the statement's <c>SET</c>/<c>WHERE</c> fragments were rendered with, or <see langword="null"/> to resolve one from <paramref name="renderKind"/>. A caller that renders the fragments itself passes its instance so their occurrences and the key values accumulate on one projection.</param>
    /// <param name="captureInto">A batch-capture target: when set, the updated rows are written into this table variable through <c>OUTPUT ... INTO</c> and no client output or automatic read-back is emitted.</param>
    /// <param name="metadataProvider">Resolves scope-specific metadata for the target and its columns.</param>
    /// <param name="capture">Carries the recorded assignments and predicate of a plain batch update.</param>
    /// <returns>The rendered SQL and the parameters it references.</returns>
    internal static (string Sql, List<Parameter> Parameters) MakeUpdate(
        ISqlDialect dialect,
        bool quoteIdentifiers,
        INamingConvention? namingConvention,
        UpdateCommand command,
        string setSql,
        List<Parameter> parameters,
        string? whereSql,
        IParameterProvider parameterProvider,
        KeywordCase keywordCase = KeywordCase.Lower,
        MutationRenderKind renderKind = MutationRenderKind.Prepared,
        MutationParameterLowering? lowering = null,
        OutputIntoClause? captureInto = null,
        IEntityMetadataProvider? metadataProvider = null,
        SqlParameterTemplateCapture? capture = null)
    {
        lowering ??= MutationParameterLowering.For(dialect, renderKind);
        var writer = StringBuilderPool.Shared.Get();

        try
        {
            var mappingVariant = command.Source.MappingVariant;
            var scopedMetadata = command.HasManagedTemporaryTarget || mappingVariant == MappingVariant.Default
                ? null : metadataProvider?.GetMetadata(command.EntityType, mappingVariant);
            var table = RenderTableReference(dialect, quoteIdentifiers, scopedMetadata?.TableName ?? command.TableName, scopedMetadata?.Schema ?? command.TableSchema, scopedMetadata is null && command.IsTableNameAuto, command.EntityType, namingConvention);

            writer.Append(dialect.MakeUpdateHead(table, keywordCase));
            SqlParameterTemplateRecorder? recorder = null;
            if (capture is not null && command is { Keys: null, OutputInto: null, ReturningColumns: null }
                && captureInto is null && capture.TryGetFragment(setSql, out var setRecorder))
            {
                recorder = capture.CreateFragment();
                recorder.AppendOccurrences(setRecorder, writer.Length);
            }
            writer.Append(setSql);

            var returningColumns = RenderColumnsOrNull(dialect, quoteIdentifiers, namingConvention, command.ReturningColumns, mappingVariant, metadataProvider);

            // T-SQL places OUTPUT between the SET list and the filter; the ANSI RETURNING clause is
            // appended at the very end (below). MySQL/MariaDB have neither.
            AppendOutputClauses(writer, dialect, quoteIdentifiers, namingConvention, command.OutputInto, returningColumns, deleted: false, keywordCase, captureInto, mappingVariant, metadataProvider);

            var wroteWhere = false;
            if (command.Keys is { Count: > 0 } keys)
            {
                IParameterProvider keyParameterProvider = mappingVariant == MappingVariant.Default
                    ? parameterProvider
                    : new PrefixedParameterProvider(parameterProvider, mappingVariant.ParameterPrefix);
                writer.Append(SqlKeywords.Of(keywordCase, " where "));

                for (var i = 0; i < keys.Count; i++)
                {
                    if (i > 0)
                        writer.Append(SqlKeywords.Of(keywordCase, " and "));

                    var column = RenderColumnReference(dialect, quoteIdentifiers, keys[i].Property, namingConvention, mappingVariant, metadataProvider);
                    writer.Append(column).Append(" = ");
                    AppendValue(
                        writer,
                        dialect,
                        parameters,
                        keyParameterProvider,
                        DurationStorage.ToParameterValue(keys[i].Value, keys[i].Property, dialect),
                        lowering);
                }

                wroteWhere = true;
            }

            // The key form still carries the target entity's global filter: it is appended after the key
            // equalities so the row is matched by key AND filter.
            if (!string.IsNullOrEmpty(whereSql))
            {
                writer.Append(SqlKeywords.Of(keywordCase, wroteWhere ? " and " : " where "));
                if (recorder is not null)
                {
                    if (capture!.TryGetFragment(whereSql, out var predicateRecorder))
                    {
                        recorder.AppendOccurrences(predicateRecorder, writer.Length);
                    }
                    else
                    {
                        recorder = null;
                    }
                }
                writer.Append(whereSql);
                wroteWhere = true;
            }

            if (!wroteWhere && dialect.UpdateRequiresWhere)
            {
                writer.Append(SqlKeywords.Of(keywordCase, " where 1"));
            }

            if (returningColumns is not null && dialect.SupportsUpdateReturning)
                writer.Append(dialect.MakeReturning(returningColumns, keywordCase));

            if (dialect.MakeUpdateSuffix(keywordCase) is { } suffix)
                writer.Append(suffix);

            var updateSql = WrapTableVariableReadBack(writer.ToString(), dialect, quoteIdentifiers, namingConvention, command.OutputInto, keywordCase, mappingVariant, metadataProvider);
            var bindings = lowering.Project(parameters);
            if (recorder is not null && bindings.Count == parameters.Count)
            {
                capture!.RegisterFragment(updateSql, recorder);
            }
            return (updateSql, bindings);
        }
        finally
        {
            StringBuilderPool.Shared.Return(writer);
        }
    }

    /// <summary>
    /// Renders a <c>TRUNCATE TABLE</c> statement for <paramref name="command"/>.
    /// </summary>
    /// <param name="dialect">The active SQL dialect.</param>
    /// <param name="quoteIdentifiers">Whether physical identifiers must be quoted.</param>
    /// <param name="namingConvention">Convention applied to auto-derived table/column names, or <see langword="null"/>.</param>
    /// <param name="command">The truncate command to render.</param>
    /// <param name="keywordCase">The letter case in which SQL keywords are emitted.</param>
    /// <param name="metadataProvider">The scoped metadata provider, when configured.</param>
    /// <returns>The rendered SQL text.</returns>
    internal static string MakeTruncate(
        ISqlDialect dialect,
        bool quoteIdentifiers,
        INamingConvention? namingConvention,
        TruncateCommand command,
        KeywordCase keywordCase = KeywordCase.Lower,
        IEntityMetadataProvider? metadataProvider = null)
    {
        var metadata = command.MappingVariant == MappingVariant.Default ? null : metadataProvider?.GetMetadata(command.EntityType, command.MappingVariant);
        var tableName = metadata?.TableName ?? command.TableName;
        var auto = metadata is null ? command.IsTableNameAuto : metadata.IsTableNameAuto;
        var table = ResolveTableName(tableName, auto, command.EntityType, namingConvention);
        table = RenderTableReference(dialect, quoteIdentifiers, table, metadata?.Schema, false, command.EntityType, namingConvention);

        return dialect.MakeTruncate(table, keywordCase);
    }

    /// <summary>
    /// Renders a <c>DROP TABLE IF EXISTS</c> statement over the raw, optionally quoted target table.
    /// Emitted only as the first half of a materialisation whose <c>DropExisting</c> option is set.
    /// </summary>
    /// <param name="dialect">The active SQL dialect.</param>
    /// <param name="quoteIdentifiers">Whether the target identifier must be quoted.</param>
    /// <param name="name">The raw (unquoted) target table name.</param>
    /// <param name="keywordCase">The letter case in which SQL keywords are emitted.</param>
    /// <returns>The rendered SQL text.</returns>
    internal static string MakeDropTableIfExists(
        ISqlDialect dialect,
        bool quoteIdentifiers,
        string name,
        KeywordCase keywordCase = KeywordCase.Lower)
    {
        var table = quoteIdentifiers ? dialect.QuoteIdentifier(name) : name;
        return SqlKeywords.Of(keywordCase, "drop table if exists ") + table;
    }

    /// <summary>
    /// Renders a SQLite FTS5 maintenance/control command through the FTS5 control interface
    /// (<c>INSERT INTO &lt;table&gt;(...) VALUES(...)</c>). The raw table name is preserved verbatim and always
    /// quoted with <see cref="ISqlDialect.QuoteIdentifier"/> (exactly like <see cref="MakeDropTableIfExists"/>
    /// when quoting is enabled); the special <c>rank</c> column is an identifier and is quoted the same way.
    /// Quoting is unconditional: the caller-supplied name is never emitted verbatim, so unusual names and
    /// SQL-injection attempts cannot escape the identifier. SQLite is the only provider with the FTS5
    /// surface, so a dialect without it is rejected before any SQL is produced. The operation and its
    /// integer argument are inline literals, so the returned parameter list is always empty.
    /// </summary>
    /// <param name="dialect">The active SQL dialect.</param>
    /// <param name="command">The FTS5 maintenance command to render.</param>
    /// <param name="keywordCase">The letter case in which SQL keywords are emitted.</param>
    /// <returns>The rendered SQL and an empty parameter list.</returns>
    /// <exception cref="NotSupportedException">The dialect does not support SQLite FTS5.</exception>
    internal static (string Sql, List<Parameter> Parameters) MakeSqliteFts5(
        ISqlDialect dialect,
        SqliteFts5Command command,
        KeywordCase keywordCase = KeywordCase.Lower)
    {
        // FTS5 is the SQLite full-text module: gate on the same capability pair the table-valued FTS5
        // search uses, never on SupportsFullText (a different, cross-provider surface).
        if (dialect.SqliteFunctions is null || !dialect.SupportsTableFunction("fts5"))
            throw new NotSupportedException($"{dialect.GetType().Name} does not support SQLite FTS5 maintenance commands.");

        // Identifiers are always quoted (FC195-1): the FTS5 control interface takes no binds for the table
        // or the hidden `rank` column, so an unquoted verbatim name would allow identifier/SQL injection.
        var table = dialect.QuoteIdentifier(command.TableName);
        var rank = dialect.QuoteIdentifier("rank");

        var writer = StringBuilderPool.Shared.Get();
        try
        {
            writer.Append(SqlKeywords.Of(keywordCase, "insert into ")).Append(table);

            switch (command.Operation)
            {
                case SqliteFts5Operation.AutoMerge:
                case SqliteFts5Operation.CrisisMerge:
                case SqliteFts5Operation.Merge:
                    AppendFts5RankValues(writer, keywordCase, table, rank, Fts5OperationName(command.Operation), RequireFts5Value(command));
                    break;
                case SqliteFts5Operation.Optimize:
                    AppendFts5Control(writer, keywordCase, table, "optimize");
                    break;
                case SqliteFts5Operation.Rebuild:
                    AppendFts5Control(writer, keywordCase, table, "rebuild");
                    break;
                case SqliteFts5Operation.IntegrityCheck:
                    if (command.Value is { } rankValue)
                        AppendFts5RankValues(writer, keywordCase, table, rank, "integrity-check", rankValue);
                    else
                        AppendFts5Control(writer, keywordCase, table, "integrity-check");
                    break;
                default:
                    throw new NotSupportedException($"Unsupported SQLite FTS5 operation {command.Operation}.");
            }

            return (writer.ToString(), []);
        }
        finally
        {
            StringBuilderPool.Shared.Return(writer);
        }
    }

    // The single-column FTS5 control form: INSERT INTO <table> (<table>) VALUES ('<argument>').
    private static void AppendFts5Control(StringBuilder writer, KeywordCase keywordCase, string table, string argument)
        => writer.Append(" (").Append(table).Append(") ")
            .Append(SqlKeywords.Of(keywordCase, "values")).Append(" ('").Append(argument).Append("')");

    // The two-column FTS5 control form: INSERT INTO <table> (<table>, <rank>) VALUES ('<argument>', <value>).
    private static void AppendFts5RankValues(StringBuilder writer, KeywordCase keywordCase, string table, string rank, string argument, int value)
        => writer.Append(" (").Append(table).Append(", ").Append(rank).Append(") ")
            .Append(SqlKeywords.Of(keywordCase, "values")).Append(" ('").Append(argument).Append("', ")
            .Append(value.ToString(System.Globalization.CultureInfo.InvariantCulture)).Append(')');

    private static string Fts5OperationName(SqliteFts5Operation operation) => operation switch
    {
        SqliteFts5Operation.AutoMerge => "automerge",
        SqliteFts5Operation.CrisisMerge => "crisismerge",
        SqliteFts5Operation.Merge => "merge",
        _ => throw new NotSupportedException($"Unsupported SQLite FTS5 operation {operation}."),
    };

    private static int RequireFts5Value(SqliteFts5Command command)
        => command.Value ?? throw new NotSupportedException($"{command.Operation} requires an integer argument.");

    /// <summary>
    /// Validates a materialisation command against the dialect's capability flags, resolves the quoted
    /// target and column list, and — for a dialect that renders <c>SELECT ... INTO</c> — returns the
    /// <c>INTO</c> clause to inject into the top-level select list (otherwise <see langword="null"/>).
    /// The optional parts are rejected up front so the user gets an actionable error instead of invalid SQL.
    /// </summary>
    /// <param name="dialect">The active SQL dialect.</param>
    /// <param name="quoteIdentifiers">Whether physical identifiers must be quoted.</param>
    /// <param name="command">The materialisation command to render.</param>
    /// <param name="keywordCase">The letter case in which SQL keywords are emitted.</param>
    /// <returns>The <c>INTO</c> clause for a <c>SELECT ... INTO</c> dialect, or <see langword="null"/>.</returns>
    /// <exception cref="NotSupportedException">The dialect cannot express the materialisation or one of the requested options.</exception>
    internal static string? ResolveCreateTableAsInto(
        ISqlDialect dialect,
        bool quoteIdentifiers,
        CreateTableAsCommand command,
        KeywordCase keywordCase = KeywordCase.Lower)
    {
        ValidateCreateTableAs(dialect, command);
        if (!dialect.CreateTableAsSelectUsesSelectInto)
            return null;

        return dialect.MakeCreateTableAsSelectInto(BuildCreateTableAsClause(dialect, quoteIdentifiers, command), keywordCase);
    }

    /// <summary>
    /// Renders a materialisation statement for <paramref name="command"/>: the body query — its own
    /// <c>WITH</c> clause placed before it — is wrapped in the dialect's native form over the raw,
    /// optionally quoted target table. A dialect that renders <c>SELECT ... INTO</c> has already had the
    /// clause injected into the body by <see cref="ResolveCreateTableAsInto"/>, so its body is returned
    /// as is.
    /// </summary>
    /// <param name="dialect">The active SQL dialect.</param>
    /// <param name="quoteIdentifiers">Whether physical identifiers must be quoted.</param>
    /// <param name="withSql">The body's <c>WITH</c> clause, or <see langword="null"/> when it declares no CTEs.</param>
    /// <param name="sourceSql">The rendered body query.</param>
    /// <param name="sourceParameters">The parameters referenced by the body query.</param>
    /// <param name="command">The materialisation command to render.</param>
    /// <param name="keywordCase">The letter case in which SQL keywords are emitted.</param>
    /// <returns>The rendered SQL and the parameters it references.</returns>
    /// <exception cref="NotSupportedException">The dialect cannot express the materialisation or one of the requested options.</exception>
    internal static (string Sql, List<Parameter> Parameters) MakeCreateTableAsSelect(
        ISqlDialect dialect,
        bool quoteIdentifiers,
        string? withSql,
        string sourceSql,
        IReadOnlyList<Parameter> sourceParameters,
        CreateTableAsCommand command,
        KeywordCase keywordCase = KeywordCase.Lower)
    {
        ValidateCreateTableAs(dialect, command);

        if (dialect.CreateTableAsSelectUsesSelectInto)
            return ((withSql ?? string.Empty) + sourceSql, new List<Parameter>(sourceParameters));

        var body = withSql is null ? sourceSql : withSql + sourceSql;
        var sql = dialect.MakeCreateTableAsSelect(BuildCreateTableAsClause(dialect, quoteIdentifiers, command), body, keywordCase);
        return (sql, new List<Parameter>(sourceParameters));
    }

    private static void ValidateCreateTableAs(ISqlDialect dialect, CreateTableAsCommand command)
    {
        if (!dialect.SupportsCreateTableAsSelect)
            throw new NotSupportedException(
                $"{dialect.GetType().Name} cannot materialise a query into a table.");

        var options = command.Options;
        options.Validate(command.Temporary);
        if (command.Temporary && !dialect.SupportsTemporaryCreateTableAsSelect)
            throw new NotSupportedException(
                $"{dialect.GetType().Name} cannot materialise a query into a temporary table; only a persistent ToTable is supported.");
        if (options.Columns is { Count: > 0 } && !dialect.SupportsCreateTableAsSelectColumnList)
            throw new NotSupportedException(
                $"{dialect.GetType().Name} cannot declare a column list on a materialised table.");
        if (options.IfNotExists && !dialect.SupportsCreateTableAsSelectIfNotExists)
            throw new NotSupportedException(
                $"{dialect.GetType().Name} cannot render IF NOT EXISTS on a materialised table.");
        if (options.OnCommit is not TempTableOnCommit.PreserveRows && !command.Temporary)
            throw new NotSupportedException(
                "ON COMMIT applies only to a temporary table; use ToTempTable instead of ToTable.");
        if (options.OnCommit is not TempTableOnCommit.PreserveRows && !dialect.SupportsCreateTableAsSelectOnCommit)
            throw new NotSupportedException(
                $"{dialect.GetType().Name} cannot use ON COMMIT on a materialised table.");
        if (!options.WithData && !dialect.SupportsCreateTableAsSelectWithNoData)
            throw new NotSupportedException(
                $"{dialect.GetType().Name} cannot render WITH NO DATA on a materialised table.");
    }

    private static CreateTableAsClause BuildCreateTableAsClause(ISqlDialect dialect, bool quoteIdentifiers, CreateTableAsCommand command)
    {
        var options = command.Options;
        var table = quoteIdentifiers ? dialect.QuoteIdentifier(command.TargetName) : command.TargetName;

        IReadOnlyList<string>? columns = null;
        if (options.Columns is { Count: > 0 } rawColumns)
        {
            var rendered = new string[rawColumns.Count];
            for (var i = 0; i < rawColumns.Count; i++)
                rendered[i] = quoteIdentifiers ? dialect.QuoteIdentifier(rawColumns[i]) : rawColumns[i];

            columns = rendered;
        }

        return new CreateTableAsClause(table, command.Temporary, options.IfNotExists, columns, options.OnCommit, options.WithData);
    }

    // INSERT ... VALUES ... <ON CONFLICT ... DO UPDATE SET> | <ON DUPLICATE KEY UPDATE>, sharing the
    // insert head and the value rows; only the conflict clause and the incoming-value reference differ.
    private static void RenderOnConflictUpsert(
        StringBuilder writer,
        ISqlDialect dialect,
        bool quoteIdentifiers,
        INamingConvention? namingConvention,
        MergeCommand command,
        List<Parameter> parameters,
        KeywordCase keywordCase,
        IParameterProvider parameterProvider,
        MutationParameterLowering lowering,
        MergeAssignmentFragment? keyUpdateFragment,
        MergeAssignmentFragment? keyInsertFragment,
        IEntityMetadataProvider? metadataProvider)
    {
        writer.Append(SqlKeywords.Of(keywordCase, "insert into "));
        var metadata = ScopedMetadata(command, metadataProvider);
        writer.Append(RenderTableReference(dialect, quoteIdentifiers, metadata?.TableName ?? command.TableName, metadata?.Schema, metadata is null && command.IsTableNameAuto, command.EntityType, namingConvention));

        // An explicit insert assignment supplies the whole row: exactly the assigned destinations, in
        // assignment order, with no implicit key injection and no dynamic store key. Otherwise the
        // no-argument form inserts every written column from the incoming row.
        if (keyInsertFragment is not null)
        {
            writer.Append('(').Append(string.Join(", ", keyInsertFragment.InsertColumns!)).Append(')');
            writer.Append(SqlKeywords.Of(keywordCase, " values (")).Append(string.Join(", ", keyInsertFragment.InsertValues!)).Append(')');
        }
        else
        {
            AppendColumnList(writer, dialect, quoteIdentifiers, namingConvention, ColumnProperties(command.Columns), command.DynamicColumns, command.MappingVariant, metadataProvider);
            writer.Append(SqlKeywords.Of(keywordCase, " values "));
            AppendValuesRows(writer, dialect, quoteIdentifiers, namingConvention, command.Columns, command.RowCount, parameters, keywordCase, parameterProvider, lowering, command.DynamicColumns);
        }

        if (dialect.SupportsOnConflict)
            writer.Append(dialect.MakeOnConflict(RenderColumns(dialect, quoteIdentifiers, namingConvention, command.Keys, command.MappingVariant, metadataProvider), keywordCase));
        else
            writer.Append(dialect.MakeOnDuplicateKey(keywordCase));

        var wroteUpdate = false;
        if (keyUpdateFragment is not null)
        {
            // Explicit assignments write exactly the assigned destinations; the store's dynamic keys are
            // not appended, so an assignment never silently becomes a dynamic-key write.
            writer.Append(keyUpdateFragment.SetList);
            wroteUpdate = true;
        }
        else
        {
            var updates = RenderColumns(dialect, quoteIdentifiers, namingConvention, command.UpdateColumns, command.MappingVariant, metadataProvider);
            for (var i = 0; i < updates.Length; i++)
            {
                if (wroteUpdate)
                    writer.Append(", ");

                writer.Append(updates[i]).Append(" = ").Append(dialect.MakeUpsertValueReference(updates[i], keywordCase));
                wroteUpdate = true;
            }
        }

        if (keyUpdateFragment is null && command.DynamicColumns is not null)
        {
            var dynamicKeys = command.DynamicColumns.RenderKeys(dialect);
            for (var d = 0; d < dynamicKeys.Length; d++)
            {
                if (wroteUpdate)
                    writer.Append(", ");

                writer.Append(dynamicKeys[d]).Append(" = ").Append(dialect.MakeUpsertValueReference(dynamicKeys[d], keywordCase));
                wroteUpdate = true;
            }
        }

        // A key upsert returns the written rows through the provider's RETURNING form (PostgreSQL, SQLite
        // 3.35+) where it has one. MySQL/MariaDB's ON DUPLICATE KEY UPDATE has no row-returning form, so a
        // requested return is rejected instead of silently returning nothing.
        var returningColumns = RenderColumnsOrNull(dialect, quoteIdentifiers, namingConvention, command.ReturningColumns, command.MappingVariant, metadataProvider);
        if (returningColumns is not null)
        {
            if (!dialect.SupportsReturning)
                throw new NotSupportedException(
                    $"{dialect.GetType().Name} cannot return rows from a key upsert: its ON CONFLICT/ON DUPLICATE KEY form has no RETURNING clause. Use the full-MERGE branch form where the provider supports it.");

            writer.Append(dialect.MakeReturning(returningColumns, keywordCase));
        }
    }

    // MERGE INTO <target> USING (VALUES ...) AS source (<cols>) ON ... WHEN MATCHED THEN UPDATE SET ...
    // WHEN NOT MATCHED THEN INSERT ...; the skeleton is provider-specific and lives on the dialect.
    private static void RenderMerge(
        StringBuilder writer,
        ISqlDialect dialect,
        bool quoteIdentifiers,
        INamingConvention? namingConvention,
        MergeCommand command,
        List<Parameter> parameters,
        KeywordCase keywordCase,
        IParameterProvider parameterProvider,
        string? targetFilterSql,
        MutationParameterLowering lowering,
        MergeAssignmentFragment? keyUpdateFragment,
        MergeAssignmentFragment? keyInsertFragment,
        OutputIntoClause? captureInto,
        IEntityMetadataProvider? metadataProvider)
    {
        var metadata = ScopedMetadata(command, metadataProvider);
        var table = RenderTableReference(dialect, quoteIdentifiers, metadata?.TableName ?? command.TableName, metadata?.Schema, metadata is null && command.IsTableNameAuto, command.EntityType, namingConvention);

        var columns = RenderColumns(dialect, quoteIdentifiers, namingConvention, ColumnProperties(command.Columns), command.MappingVariant, metadataProvider);
        var keys = RenderColumns(dialect, quoteIdentifiers, namingConvention, command.Keys, command.MappingVariant, metadataProvider);
        var updates = RenderColumns(dialect, quoteIdentifiers, namingConvention, command.UpdateColumns, command.MappingVariant, metadataProvider);

        // The store's dynamic keys join the derived-source column list, the INSERT branch and the matched
        // SET, but never the ON match (which stays on the declared keys). The appended values keep the
        // column order of AppendValuesRows, which binds them after the mapped columns.
        if (command.DynamicColumns is not null)
        {
            var dynamicKeys = command.DynamicColumns.RenderKeys(dialect);
            columns = [.. columns, .. dynamicKeys];
            updates = [.. updates, .. dynamicKeys];
        }

        var returningColumns = RenderColumnsOrNull(dialect, quoteIdentifiers, namingConvention, command.ReturningColumns, command.MappingVariant, metadataProvider);
        if (returningColumns is not null && !dialect.SupportsOutput)
            throw new NotSupportedException(
                $"{dialect.GetType().Name} cannot return rows from a key upsert: its MERGE form has no OUTPUT clause.");

        var rows = StringBuilderPool.Shared.Get();
        try
        {
            if (targetFilterSql is null && keyUpdateFragment is null && keyInsertFragment is null
                && captureInto is null && command.StandaloneOutputInto is null)
            {
                // Fail-closed last line of defence: an active, non-ignored target filter must never fall
                // back to the native key-upsert skeleton, which cannot carry the predicate. The builder's
                // capability guard and the target-filter renderer refuse earlier; this guarantees the
                // predicate can never be silently dropped even on a direct render.
                if (QueryFilterResolver.GetFilters(command.EntityType, command.FilterScope).Count > 0)
                    throw new NotSupportedException(
                        $"An active global query filter on entity type '{command.EntityType.Name}' cannot be represented in the {dialect.GetType().Name} key-upsert form, so the filter would be silently bypassed. Call IgnoreFilters() to disable the filter, or use the full-MERGE branch form on a provider that supports it.");

                AppendValuesRows(rows, dialect, quoteIdentifiers, namingConvention, command.Columns, command.RowCount, parameters, keywordCase, parameterProvider, lowering, command.DynamicColumns);
                writer.Append(dialect.MakeMerge(table, columns, keys, updates, rows.ToString(), keywordCase, returningColumns));
                return;
            }

            // Filtered key upsert, every expression-based key upsert, and a batch output capture: the
            // dialect's native key-upsert skeleton cannot carry a target predicate, an explicit assignment
            // set or an OUTPUT ... INTO clause, so the statement is built from the same ON/branch/returning
            // helpers the general MERGE uses. The only delta from MakeMerge is the extra predicate in the ON.
            var qualifyTarget = dialect.SupportsMergeTargetQualification;
            writer.Append(SqlKeywords.Of(keywordCase, "merge into ")).Append(table);
            AppendMergeUsingSource(writer, rows, dialect, quoteIdentifiers, namingConvention, command, columns, parameters, keywordCase, parameterProvider, null, null, lowering, command.DynamicColumns);
            AppendMergeOnKeys(writer, keys, null, keywordCase, targetFilterSql);
            AppendMergeBranch(writer, dialect, quoteIdentifiers, namingConvention, new MergeBranch(MergeMatchKind.Matched, MergeActionKind.Update, command.UpdateColumns), null, keywordCase, qualifyTarget, command.DynamicColumns, null, keyUpdateFragment, command.MappingVariant, metadataProvider);
            AppendMergeBranch(writer, dialect, quoteIdentifiers, namingConvention, new MergeBranch(MergeMatchKind.NotMatchedByTarget, MergeActionKind.Insert, ColumnProperties(command.Columns)), null, keywordCase, qualifyTarget, command.DynamicColumns, null, keyInsertFragment, command.MappingVariant, metadataProvider);
            AppendMergeReturning(writer, dialect, quoteIdentifiers, namingConvention, command, keywordCase, captureInto, metadataProvider);
            writer.Append(dialect.MakeMergeStatementTerminator(keywordCase));
        }
        finally
        {
            StringBuilderPool.Shared.Return(rows);
        }
    }

    // A general MERGE with an arbitrary set of branches:
    // MERGE INTO <target> AS target USING (VALUES ...) AS source (<cols>) ON ... <branches> [OUTPUT|RETURNING] [;].
    private static void RenderFullMerge(
        StringBuilder writer,
        ISqlDialect dialect,
        bool quoteIdentifiers,
        INamingConvention? namingConvention,
        MergeCommand command,
        List<Parameter> parameters,
        KeywordCase keywordCase,
        IParameterProvider parameterProvider,
        string? sourceSql,
        IReadOnlyList<Parameter>? sourceParameters,
        string? matchConditionSql,
        IReadOnlyList<string?>? branchConditions,
        string? targetFilterSql,
        MutationParameterLowering lowering,
        IReadOnlyList<MergeAssignmentFragment?>? branchAssignments,
        OutputIntoClause? captureInto,
        IEntityMetadataProvider? metadataProvider)
    {
        ValidateMergeBranches(dialect, command);

        var metadata = ScopedMetadata(command, metadataProvider);
        var table = RenderTableReference(dialect, quoteIdentifiers, metadata?.TableName ?? command.TableName, metadata?.Schema, metadata is null && command.IsTableNameAuto, command.EntityType, namingConvention);

        var columns = RenderColumns(dialect, quoteIdentifiers, namingConvention, ColumnProperties(command.Columns), command.MappingVariant, metadataProvider);
        var keys = RenderColumns(dialect, quoteIdentifiers, namingConvention, command.Keys, command.MappingVariant, metadataProvider);
        var qualifyTarget = dialect.SupportsMergeTargetQualification;

        // The store's dynamic keys extend the derived-source column list; the branches below add them to
        // their INSERT/SET, while the ON match keeps using only the declared keys.
        if (command.DynamicColumns is not null)
            columns = [.. columns, .. command.DynamicColumns.RenderKeys(dialect)];

        var rows = StringBuilderPool.Shared.Get();
        try
        {
            writer.Append(SqlKeywords.Of(keywordCase, "merge into ")).Append(table);
            AppendMergeUsingSource(writer, rows, dialect, quoteIdentifiers, namingConvention, command, columns, parameters, keywordCase, parameterProvider, sourceSql, sourceParameters, lowering, command.DynamicColumns);
            AppendMergeOnKeys(writer, keys, matchConditionSql, keywordCase, targetFilterSql);

            for (var i = 0; i < command.Branches!.Count; i++)
            {
                var condition = branchConditions is not null && i < branchConditions.Count ? branchConditions[i] : null;
                var fragment = branchAssignments is not null && i < branchAssignments.Count ? branchAssignments[i] : null;
                AppendMergeBranch(writer, dialect, quoteIdentifiers, namingConvention, command.Branches[i], condition, keywordCase, qualifyTarget, command.DynamicColumns, targetFilterSql, fragment, command.MappingVariant, metadataProvider);
            }

            AppendMergeReturning(writer, dialect, quoteIdentifiers, namingConvention, command, keywordCase, captureInto, metadataProvider);
            writer.Append(dialect.MakeMergeStatementTerminator(keywordCase));
        }
        finally
        {
            StringBuilderPool.Shared.Return(rows);
        }
    }

    private static void ValidateMergeBranches(ISqlDialect dialect, MergeCommand command)
    {
        if (!dialect.SupportsMergeStatement)
            throw new NotSupportedException(
                $"{dialect.GetType().Name} does not support the full MERGE statement; use its native upsert form (WhenMatchedUpdate/WhenNotMatchedInsert).");

        var branches = command.Branches!;
        var hasDelete = false;
        var hasNothing = false;
        var hasBySource = false;
        var hasCondition = command.MatchCondition is not null;
        foreach (var branch in branches)
        {
            if (branch.Action == MergeActionKind.Delete)
                hasDelete = true;
            if (branch.Action == MergeActionKind.Nothing)
                hasNothing = true;
            if (branch.Match == MergeMatchKind.NotMatchedBySource)
                hasBySource = true;
            if (branch.Condition is not null)
                hasCondition = true;
        }

        if (hasDelete && !dialect.SupportsMergeDelete)
            throw new NotSupportedException($"{dialect.GetType().Name} does not support a DELETE branch in MERGE.");
        if (hasNothing && !dialect.SupportsMergeDoNothing)
            throw new NotSupportedException($"{dialect.GetType().Name} does not support a DO NOTHING branch in MERGE.");
        if (hasBySource && !dialect.SupportsMergeBySourceDelete)
            throw new NotSupportedException($"{dialect.GetType().Name} does not support WHEN NOT MATCHED BY SOURCE.");
        if (hasCondition && !dialect.SupportsMergeConditionalBranches)
            throw new NotSupportedException($"{dialect.GetType().Name} does not support a merge search condition (On(...)/WhenMatched(condition)/WhenNotMatched(condition)).");
    }

    private static void AppendMergeUsingSource(
        StringBuilder writer,
        StringBuilder rows,
        ISqlDialect dialect,
        bool quoteIdentifiers,
        INamingConvention? namingConvention,
        MergeCommand command,
        string[] columns,
        List<Parameter> parameters,
        KeywordCase keywordCase,
        IParameterProvider parameterProvider,
        string? sourceSql,
        IReadOnlyList<Parameter>? sourceParameters,
        MutationParameterLowering lowering,
        DynamicColumnSet? dynamicColumns)
    {
        if (command.Source is not null)
        {
            if (sourceSql is null)
                throw new BuildSqlCommandException("A MERGE query source is missing its rendered source SQL.");

            writer.Append(SqlKeywords.Of(keywordCase, " as target using (")).Append(sourceSql)
                .Append(SqlKeywords.Of(keywordCase, ") as source"));

            if (sourceParameters is { Count: > 0 })
                parameters.AddRange(sourceParameters);
        }
        else
        {
            AppendValuesRows(rows, dialect, quoteIdentifiers, namingConvention, command.Columns, command.RowCount, parameters, keywordCase, parameterProvider, lowering, dynamicColumns);

            writer.Append(SqlKeywords.Of(keywordCase, " as target using (values ")).Append(rows)
                .Append(SqlKeywords.Of(keywordCase, ") as source (")).Append(string.Join(", ", columns)).Append(')');
        }
    }

    private static void AppendMergeOnKeys(StringBuilder writer, string[] keys, string? matchConditionSql, KeywordCase keywordCase, string? targetFilterSql)
    {
        writer.Append(SqlKeywords.Of(keywordCase, " on "));

        var wroteMatch = false;
        if (matchConditionSql is not null)
        {
            // A filter must AND with the user's condition without losing its grouping; wrap the user
            // condition only when a filter is appended, so the no-filter SQL stays byte-identical.
            if (targetFilterSql is not null)
                writer.Append('(').Append(matchConditionSql).Append(')');
            else
                writer.Append(matchConditionSql);

            wroteMatch = true;
        }
        else
        {
            for (var i = 0; i < keys.Length; i++)
            {
                if (i > 0)
                    writer.Append(SqlKeywords.Of(keywordCase, " and "));

                writer.Append("target.").Append(keys[i]).Append(" = source.").Append(keys[i]);
                wroteMatch = true;
            }
        }

        if (targetFilterSql is not null)
        {
            if (wroteMatch)
                writer.Append(SqlKeywords.Of(keywordCase, " and "));

            writer.Append('(').Append(targetFilterSql).Append(')');
        }
    }

    // Renders the WHEN <match> [AND <condition>] head of a branch; the action is appended by the caller.
    // For a WHEN NOT MATCHED BY SOURCE arm the active target filter is ANDed in (grouped), so a bare
    // delete arm cannot delete a row the filter hides.
    private static void AppendMergeWhen(StringBuilder writer, MergeMatchKind match, string? condition, KeywordCase keywordCase, string? targetFilterSql)
    {
        writer.Append(match switch
        {
            MergeMatchKind.NotMatchedBySource => SqlKeywords.Of(keywordCase, " when not matched by source"),
            MergeMatchKind.NotMatchedByTarget => SqlKeywords.Of(keywordCase, " when not matched"),
            _ => SqlKeywords.Of(keywordCase, " when matched"),
        });

        var filter = match == MergeMatchKind.NotMatchedBySource ? targetFilterSql : null;
        if (condition is not null && filter is not null)
            writer.Append(SqlKeywords.Of(keywordCase, " and (")).Append(condition).Append(") and (").Append(filter).Append(')');
        else if (condition is not null)
            writer.Append(SqlKeywords.Of(keywordCase, " and ")).Append(condition);
        else if (filter is not null)
            writer.Append(SqlKeywords.Of(keywordCase, " and (")).Append(filter).Append(')');
    }

    private static void AppendMergeBranch(
        StringBuilder writer,
        ISqlDialect dialect,
        bool quoteIdentifiers,
        INamingConvention? namingConvention,
        MergeBranch branch,
        string? condition,
        KeywordCase keywordCase,
        bool qualifyTarget,
        DynamicColumnSet? dynamicColumns,
        string? targetFilterSql,
        MergeAssignmentFragment? fragment = null,
        MappingVariant variant = default,
        IEntityMetadataProvider? metadataProvider = null)
    {
        switch (branch.Action)
        {
            case MergeActionKind.Update:
                AppendMergeWhen(writer, MergeMatchKind.Matched, condition, keywordCase, targetFilterSql);
                writer.Append(SqlKeywords.Of(keywordCase, " then update set "));
                if (fragment?.SetList is { } setList)
                {
                    // Explicit assignments write exactly the assigned destinations; the store's dynamic keys
                    // are not appended, so an assignment never silently becomes a dynamic-key write.
                    writer.Append(setList);
                    break;
                }

                AppendMergeAssignments(writer, dialect, quoteIdentifiers, namingConvention, branch.Columns, qualifyTarget, dynamicColumns, variant, metadataProvider);
                break;
            case MergeActionKind.Insert:
                AppendMergeWhen(writer, MergeMatchKind.NotMatchedByTarget, condition, keywordCase, targetFilterSql);
                if (fragment is not null)
                {
                    writer.Append(SqlKeywords.Of(keywordCase, " then insert ("))
                        .Append(string.Join(", ", fragment.InsertColumns!))
                        .Append(SqlKeywords.Of(keywordCase, ") values ("))
                        .Append(string.Join(", ", fragment.InsertValues!))
                        .Append(')');
                    break;
                }

                var insertColumns = RenderColumns(dialect, quoteIdentifiers, namingConvention, branch.Columns, variant, metadataProvider);
                if (dynamicColumns is not null)
                    insertColumns = [.. insertColumns, .. dynamicColumns.RenderKeys(dialect)];

                writer.Append(SqlKeywords.Of(keywordCase, " then insert (")).Append(string.Join(", ", insertColumns))
                    .Append(SqlKeywords.Of(keywordCase, ") values ("));
                for (var i = 0; i < insertColumns.Length; i++)
                {
                    if (i > 0)
                        writer.Append(", ");

                    writer.Append("source.").Append(insertColumns[i]);
                }

                writer.Append(')');
                break;
            case MergeActionKind.Nothing:
                AppendMergeWhen(writer, branch.Match, condition, keywordCase, targetFilterSql);
                writer.Append(SqlKeywords.Of(keywordCase, " then do nothing"));
                break;
            default:
                AppendMergeWhen(writer, branch.Match, condition, keywordCase, targetFilterSql);
                writer.Append(SqlKeywords.Of(keywordCase, " then delete"));
                break;
        }
    }

    private static void AppendMergeReturning(
        StringBuilder writer,
        ISqlDialect dialect,
        bool quoteIdentifiers,
        INamingConvention? namingConvention,
        MergeCommand command,
        KeywordCase keywordCase,
        OutputIntoClause? captureInto = null,
        IEntityMetadataProvider? metadataProvider = null)
    {
        if (captureInto is not null)
        {
            if (!dialect.SupportsOutputInto)
                throw new NotSupportedException(
                    $"{dialect.GetType().Name} cannot capture MERGE output into a table variable through OUTPUT ... INTO: the provider has no OUTPUT INTO form (SQL Server only).");

            if (captureInto.Columns.Count == 0)
                throw new NotSupportedException("A batch OUTPUT ... INTO capture needs at least one output column.");

            var capturedColumns = RenderColumns(dialect, quoteIdentifiers, namingConvention, captureInto.Columns, command.MappingVariant, metadataProvider);
            var captureTarget = captureInto.VariableName!;
            // A MERGE OUTPUT has to carry $action for a captured row to be attributable to its branch,
            // so the batch-only shape always leads with it and writes it into the first declared column.
            // The INTO names are the caller's: the first declaration name receives $action and the rest
            // follow in order, so a caller-supplied `action nvarchar(10), id bigint, ...` yields
            // `into @t (action, id, ...)` while any other first name is honoured verbatim.
            var intoColumns = ParseCaptureColumnNames(captureInto.ColumnDefinitions!);

            writer.Append(SqlKeywords.Of(keywordCase, " output ")).Append("$action");
            for (var i = 0; i < capturedColumns.Length; i++)
                writer.Append(", inserted.").Append(capturedColumns[i]);

            writer.Append(SqlKeywords.Of(keywordCase, " into ")).Append(captureTarget).Append(" (").Append(string.Join(", ", intoColumns)).Append(')');
            return;
        }

        if (command.StandaloneOutputInto is { } standalone)
        {
            var columns = RenderColumns(dialect, quoteIdentifiers, namingConvention, standalone.Columns, command.MappingVariant, metadataProvider);
            foreach (var column in columns)
            {
                if (string.Equals(column.Trim('[', ']'), "action", StringComparison.OrdinalIgnoreCase))
                    throw new NotSupportedException("Standalone MERGE OUTPUT INTO reserves the target column 'action' for $action.");
            }

            var target = dialect.QuoteIdentifier(standalone.TableName!);
            writer.Append(SqlKeywords.Of(keywordCase, " output ")).Append("$action");
            foreach (var column in columns)
                writer.Append(", inserted.").Append(column);
            writer.Append(SqlKeywords.Of(keywordCase, " into ")).Append(target).Append(" ([action]");
            foreach (var column in columns)
                writer.Append(", ").Append(column);
            writer.Append(')');

            if (command.ReturnsStandaloneOutput)
                writer.Append(dialect.MakeOutput(columns, keywordCase));
            return;
        }

        var returningColumns = RenderColumnsOrNull(dialect, quoteIdentifiers, namingConvention, command.ReturningColumns, command.MappingVariant, metadataProvider);
        if (returningColumns is null)
            return;

        if (dialect.SupportsOutput)
            writer.Append(dialect.MakeOutput(returningColumns, keywordCase));
        else if (dialect.SupportsReturning)
            writer.Append(dialect.MakeMergeReturning(returningColumns, keywordCase));
    }

    // Renders the "target.col = source.col, ..." list of a MERGE update branch. PostgreSQL forbids
    // qualifying the target column, SQL Server requires the target alias; the source is always qualified.
    // The store's dynamic keys are appended last, each quoted unconditionally through the dialect.
    private static void AppendMergeAssignments(
        StringBuilder writer,
        ISqlDialect dialect,
        bool quoteIdentifiers,
        INamingConvention? namingConvention,
        IReadOnlyList<IPropertyMetadata> columns,
        bool qualifyTarget,
        DynamicColumnSet? dynamicColumns,
        MappingVariant variant = default,
        IEntityMetadataProvider? metadataProvider = null)
    {
        var rendered = RenderColumns(dialect, quoteIdentifiers, namingConvention, columns, variant, metadataProvider);
        var wrote = false;
        for (var i = 0; i < rendered.Length; i++)
        {
            if (wrote)
                writer.Append(", ");

            if (qualifyTarget)
                writer.Append("target.");

            writer.Append(rendered[i]).Append(" = source.").Append(rendered[i]);
            wrote = true;
        }

        if (dynamicColumns is not null)
        {
            var dynamicKeys = dynamicColumns.RenderKeys(dialect);
            for (var d = 0; d < dynamicKeys.Length; d++)
            {
                if (wrote)
                    writer.Append(", ");

                if (qualifyTarget)
                    writer.Append("target.");

                writer.Append(dynamicKeys[d]).Append(" = source.").Append(dynamicKeys[d]);
                wrote = true;
            }
        }
    }

    private static IPropertyMetadata[] ColumnProperties(IReadOnlyList<InsertColumn> columns)
    {
        var properties = new IPropertyMetadata[columns.Count];
        for (var c = 0; c < properties.Length; c++)
            properties[c] = columns[c].Property;

        return properties;
    }

    internal static string[] RenderColumns(ISqlDialect dialect, bool quoteIdentifiers, INamingConvention? namingConvention, IReadOnlyList<IPropertyMetadata> columns, MappingVariant variant = default, IEntityMetadataProvider? metadataProvider = null)
    {
        var rendered = new string[columns.Count];
        for (var i = 0; i < rendered.Length; i++)
            rendered[i] = RenderColumnReference(dialect, quoteIdentifiers, columns[i], namingConvention, variant, metadataProvider);

        return rendered;
    }

    private static string[]? RenderColumnsOrNull(ISqlDialect dialect, bool quoteIdentifiers, INamingConvention? namingConvention, IReadOnlyList<IPropertyMetadata>? columns, MappingVariant variant = default, IEntityMetadataProvider? metadataProvider = null)
        => columns is { Count: > 0 } ? RenderColumns(dialect, quoteIdentifiers, namingConvention, columns, variant, metadataProvider) : null;

    // The write-side output clauses of an INSERT/UPDATE/DELETE. SQL Server places them before the
    // source/values/filter; an OUTPUT INTO target is emitted first, then the optional client OUTPUT over
    // the same rows. A dialect without SupportsOutput silently renders nothing for a plain RETURNING-style
    // output (the builder-level guard has already accepted the provider), but a requested OUTPUT INTO on a
    // provider without the form is rejected here.
    internal static void AppendOutputClauses(
        StringBuilder writer,
        ISqlDialect dialect,
        bool quoteIdentifiers,
        INamingConvention? namingConvention,
        OutputIntoClause? outputInto,
        IReadOnlyList<string>? returningColumns,
        bool deleted,
        KeywordCase keywordCase,
        OutputIntoClause? captureInto = null,
        MappingVariant variant = default,
        IEntityMetadataProvider? metadataProvider = null)
    {
        if (captureInto is not null)
        {
            if (!dialect.SupportsOutputInto)
                throw new NotSupportedException(
                    $"{dialect.GetType().Name} cannot capture modified rows into a table variable through OUTPUT ... INTO: the provider has no OUTPUT INTO form (SQL Server only).");

            if (captureInto.Columns.Count == 0)
                throw new NotSupportedException("A batch OUTPUT ... INTO capture needs at least one output column.");

            var capturedColumns = RenderColumns(dialect, quoteIdentifiers, namingConvention, captureInto.Columns, variant, metadataProvider);
            // The capture target is always a same-batch table variable, addressed by its bare @name;
            // it is never identifier-quoted. The automatic read-back is not emitted: the composed
            // follow-up query of the batch replaces it. The INTO names are the caller's declaration
            // names in the caller's order, which the trusted definitions make authoritative.
            var captureTarget = captureInto.VariableName!;
            var intoColumns = ParseCaptureColumnNames(captureInto.ColumnDefinitions!);
            writer.Append(deleted
                ? dialect.MakeDeletedOutputInto(capturedColumns, captureTarget, intoColumns, keywordCase)
                : dialect.MakeOutputInto(capturedColumns, captureTarget, intoColumns, keywordCase));
            return;
        }

        if (outputInto is not null)
        {
            if (!dialect.SupportsOutputInto)
                throw new NotSupportedException(
                    $"{dialect.GetType().Name} cannot write modified rows into a table through OUTPUT ... INTO: the provider has no OUTPUT INTO form (SQL Server only).");

            if (outputInto.Columns.Count == 0)
                throw new NotSupportedException("OUTPUT ... INTO needs at least one output column.");

            var intoColumns = RenderColumns(dialect, quoteIdentifiers, namingConvention, outputInto.Columns, variant, metadataProvider);
            // A table variable is addressed by its bare @name and must never be identifier-quoted; only an
            // existing target table goes through the dialect's quoting.
            var target = outputInto.IsTableVariable
                ? outputInto.VariableName!
                : quoteIdentifiers ? dialect.QuoteIdentifier(outputInto.TableName!) : outputInto.TableName!;
            writer.Append(deleted
                ? dialect.MakeDeletedOutputInto(intoColumns, target, intoColumns, keywordCase)
                : dialect.MakeOutputInto(intoColumns, target, intoColumns, keywordCase));
        }

        if (returningColumns is not null && dialect.SupportsOutput)
        {
            writer.Append(deleted
                ? dialect.MakeDeletedOutput(returningColumns, keywordCase)
                : dialect.MakeOutput(returningColumns, keywordCase));
        }
    }

    // The caller's table-variable column definitions are trusted SQL, not a column list: only the
    // leading identifiers are needed, because the OUTPUT ... INTO list must name the caller's columns in
    // the caller's order (the returned columns define the width, the declaration defines the names).
    // Definitions are split on top-level commas, so a type argument list such as decimal(18, 2) stays
    // inside one definition, and a bracketed or double-quoted identifier is unquoted before it is
    // re-emitted. Physical column order of the mutation's RETURNING list is never reordered here.
    private static IReadOnlyList<string> ParseCaptureColumnNames(string columnDefinitions)
    {
        var names = new List<string>();
        var index = 0;
        while (index < columnDefinitions.Length)
        {
            while (index < columnDefinitions.Length && (char.IsWhiteSpace(columnDefinitions[index]) || columnDefinitions[index] == ','))
                index++;

            if (index >= columnDefinitions.Length)
                break;

            var start = index;
            var depth = 0;
            while (index < columnDefinitions.Length)
            {
                var c = columnDefinitions[index];
                if (c == '(')
                {
                    depth++;
                }
                else if (c == ')')
                {
                    depth--;
                }
                else if (depth == 0 && c == ',')
                {
                    break;
                }
                else if (c == '[' || c == '"')
                {
                    // A quoted identifier may contain commas and parentheses; consume it whole.
                    var closing = c == '[' ? ']' : '"';
                    index++;
                    while (index < columnDefinitions.Length && columnDefinitions[index] != closing)
                        index++;
                }

                index++;
            }

            names.Add(LeadingCaptureColumnName(columnDefinitions.AsSpan(start, index - start).Trim()));
        }

        return names;
    }

    // The identifier a single column definition starts with, unquoted: "id bigint" -> "id",
    // "[my column] int" -> "my column", "\"id\" bigint" -> "id".
    private static string LeadingCaptureColumnName(ReadOnlySpan<char> definition)
    {
        if (definition.IsEmpty)
            return string.Empty;

        if (definition[0] == '[' || definition[0] == '"')
        {
            var closing = definition[0] == '[' ? ']' : '"';
            var end = definition[1..].IndexOf(closing);
            return (end < 0 ? definition[1..] : definition[1..(end + 1)]).ToString();
        }

        var length = 0;
        while (length < definition.Length && !char.IsWhiteSpace(definition[length]))
            length++;

        return definition[..length].ToString();
    }

    // A table-variable OUTPUT INTO target lives only inside its declaring batch, so the statement is
    // wrapped as DECLARE @t TABLE (<defs>); <DML> OUTPUT ... INTO @t (...); SELECT <cols> FROM @t.
    // The declaration text is caller-supplied trusted SQL (never parameterised); the read-back selects
    // the same mapped columns that were written, never SELECT *.
    private static string WrapTableVariableReadBack(
        string sql,
        ISqlDialect dialect,
        bool quoteIdentifiers,
        INamingConvention? namingConvention,
        OutputIntoClause? outputInto,
        KeywordCase keywordCase,
        MappingVariant variant = default,
        IEntityMetadataProvider? metadataProvider = null)
    {
        if (outputInto is not { IsTableVariable: true } target)
            return sql;

        var variable = target.VariableName!;
        var columns = string.Join(", ", RenderColumns(dialect, quoteIdentifiers, namingConvention, target.Columns, variant, metadataProvider));
        var declare = SqlKeywords.Of(keywordCase, "declare ") + variable
            + SqlKeywords.Of(keywordCase, " table (") + target.ColumnDefinitions + "); ";
        var readBack = SqlKeywords.Of(keywordCase, "; select ") + columns
            + SqlText.NewLine + SqlKeywords.Of(keywordCase, " from ") + variable;

        return declare + sql + readBack;
    }

    // One "(<values>)" tuple per row, separated by ", " (without the leading VALUES keyword).
    private static void AppendValuesRows(
        StringBuilder writer,
        ISqlDialect dialect,
        bool quoteIdentifiers,
        INamingConvention? namingConvention,
        IReadOnlyList<InsertColumn> columns,
        int rowCount,
        List<Parameter> parameters,
        KeywordCase keywordCase,
        IParameterProvider parameterProvider,
        MutationParameterLowering lowering,
        DynamicColumnSet? dynamicColumns = null,
        SqlParameterTemplateRecorder? recorder = null,
        IReadOnlyDictionary<(int Column, int Row), string>? expressionSql = null)
    {
        for (var r = 0; r < rowCount; r++)
        {
            if (r > 0)
                writer.Append(", ");

            writer.Append('(');
            for (var c = 0; c < columns.Count; c++)
            {
                if (c > 0)
                    writer.Append(", ");

                var value = columns[c].Values[r];
                if (value.IsDefault)
                {
                    if (!dialect.SupportsColumnDefault)
                        throw new NotSupportedException($"{dialect.GetType().Name} cannot write DEFAULT as a value; omit the column instead.");

                    writer.Append(dialect.MakeColumnDefault(keywordCase));
                }
                else if (value.IsColumn)
                {
                    AppendIdentifier(writer, dialect, quoteIdentifiers, ResolveColumnName(value.Column!, namingConvention));
                }
                else if (value.IsExpression)
                {
                    // A server-expression value (#653) is emitted as the fragment rendered by the
                    // planner before this builder runs; without one there is no safe fallback, so
                    // fail closed instead of silently binding the (null) constant.
                    if (expressionSql is not null && expressionSql.TryGetValue((c, r), out var fragment))
                        writer.Append(fragment);
                    else
                        throw new NotSupportedException("An INSERT server-expression value was not rendered by the query planner; render the insert through a data context.");
                }
                else
                {
                    // The value is resolved exactly once, after the column converter; the lowering then
                    // decides from that final provider-bound value whether it may become a literal.
                    AppendValue(
                        writer,
                        dialect,
                        parameters,
                        parameterProvider,
                        DurationStorage.ToParameterValue(value.Constant, columns[c].Property, dialect),
                        lowering,
                        recorder);
                }
            }

            if (dynamicColumns is not null)
            {
                // The dynamic store's values are already converted by AddValueParameters, so the already
                // bound value is inspected here rather than converted a second time.
                var dynamicStart = parameters.Count;
                var dynamicNames = dynamicColumns.AddValueParameters(r, parameters, parameterProvider, dialect);
                for (var d = 0; d < dynamicNames.Length; d++)
                {
                    if (columns.Count > 0 || d > 0)
                        writer.Append(", ");

                    var dynamicValue = parameters[dynamicStart + d].Value;
                    if (lowering.TryRender(dynamicNames[d], dynamicValue, out var dynamicLiteral))
                    {
                        writer.Append(dynamicLiteral);
                    }
                    else
                    {
                        writer.Append(dialect.MakeParam(dynamicNames[d]));
                    }
                }
            }

            writer.Append(')');
        }
    }

    // One planner-owned value of a mutation statement: the placeholder with its bound value, or — on an
    // ad-hoc/batch render whose dialect resolves to the MySQL-family policy — the lowered literal, whose
    // binding is left out of the driver projection. The name is allocated either way, so the statement's
    // parameter numbering does not shift and the remaining bindings keep their names.
    private static void AppendValue(
        StringBuilder writer,
        ISqlDialect dialect,
        List<Parameter> parameters,
        IParameterProvider parameterProvider,
        object? finalValue,
        MutationParameterLowering lowering,
        SqlParameterTemplateRecorder? recorder = null)
    {
        var name = parameterProvider.GetParamName();
        if (lowering.TryRender(name, finalValue, out var literal))
        {
            writer.Append(literal);
            return;
        }

        var token = dialect.MakeParam(name);
        var placeholder = dialect is SqlDialectBase provider ? provider.FormatValueParameter(token, finalValue) : token;
        if (recorder is not null)
        {
            recorder.AdvanceTo(writer.Length);
            recorder.RecordPlaceholder(parameters.Count, SqlStringLiteralRole.Value, placeholder);
        }
        parameters.Add(new Parameter(name, finalValue));
        writer.Append(placeholder);
    }

    internal static string ResolveTableName(string tableName, bool isTableNameAuto, Type entityType, INamingConvention? namingConvention)
        => isTableNameAuto && namingConvention is not null
            ? namingConvention.TableName(tableName, entityType.IsInterface)
            : tableName;

    /// <summary>
    /// Renders the target reference of a bulk-insert command, applying the destination qualification
    /// (schema/database) carried by its options to the convention-resolved table name. With no destination
    /// option set this is byte-identical to <see cref="RenderTableReference(ISqlDialect, bool, string, string?, bool, Type, INamingConvention?)"/>.
    /// </summary>
    /// <param name="dialect">The active SQL dialect.</param>
    /// <param name="quoteIdentifiers">Whether physical identifiers must be quoted.</param>
    /// <param name="command">The bulk-insert command.</param>
    /// <param name="namingConvention">Convention applied to auto-derived table names, or <see langword="null"/>.</param>
    /// <returns>The rendered target reference.</returns>
    internal static string RenderBulkTarget(
        ISqlDialect dialect,
        bool quoteIdentifiers,
        BulkInsertCommand command,
        INamingConvention? namingConvention)
    {
        var name = ResolveTableName(command.TableName, command.IsTableNameAuto, command.EntityType, namingConvention);
        return BulkInsertDestination.From(command.Options).Render(dialect, quoteIdentifiers, name);
    }

    /// <summary>
    /// Renders a (possibly schema-qualified) target table reference, applying the naming convention to an
    /// auto-derived name and quoting the name and the schema as separate identifiers. Used by the insert and
    /// the native bulk-insert paths so an explicit target (<see cref="BulkInsertOptions.TableName"/> /
    /// <see cref="BulkInsertOptions.TableSchema"/>) is addressed identically everywhere.
    /// </summary>
    /// <param name="dialect">The active SQL dialect.</param>
    /// <param name="quoteIdentifiers">Whether physical identifiers must be quoted.</param>
    /// <param name="tableName">The table name, before the naming convention and identifier quoting are applied.</param>
    /// <param name="schema">The schema (or database) that qualifies the table, or <see langword="null"/>.</param>
    /// <param name="isTableNameAuto">Whether <paramref name="tableName"/> was auto-derived and the naming convention applies.</param>
    /// <param name="entityType">The entity type whose interface-ness selects the naming convention form.</param>
    /// <param name="namingConvention">Convention applied to an auto-derived table name, or <see langword="null"/>.</param>
    /// <returns>The rendered table reference.</returns>
    internal static string RenderTableReference(
        ISqlDialect dialect,
        bool quoteIdentifiers,
        string tableName,
        string? schema,
        bool isTableNameAuto,
        Type entityType,
        INamingConvention? namingConvention)
    {
        var name = ResolveTableName(tableName, isTableNameAuto, entityType, namingConvention);
        var renderedName = quoteIdentifiers ? dialect.QuoteIdentifier(name) : name;

        if (string.IsNullOrEmpty(schema))
            return renderedName;

        // A destination qualification may carry more than one part (database.schema). Each part is quoted
        // on its own, so a qualified target never collapses into one identifier containing dots.
        var renderedSchema = quoteIdentifiers ? BulkInsertDestination.QuoteParts(dialect, schema) : schema;
        return renderedSchema + "." + renderedName;
    }

    private static IEntityMetadata? ScopedMetadata(MergeCommand command, IEntityMetadataProvider? metadataProvider)
        => command.MappingVariant == MappingVariant.Default || metadataProvider is null
            ? null
            : metadataProvider.GetMetadata(command.EntityType, command.MappingVariant);

    // The RETURNING clause is emitted for a dialect-wide RETURNING form, or for the portable bulk path's own
    // capability when the command came from a Returning* bulk terminal (MariaDB 13.0+).
    private static bool SupportsReturning(ISqlDialect dialect, InsertCommand command) =>
        dialect.SupportsReturning || (command.IsBulkReturning && SqlDialectBase.BulkInsertReturningSupported(dialect));

    private static IReadOnlyList<string>? RenderReturningColumns(ISqlDialect dialect, bool quoteIdentifiers, INamingConvention? namingConvention, InsertCommand command, MappingVariant variant = default, IEntityMetadataProvider? metadataProvider = null)
    {
        if (command.ReturningColumns is { Count: > 0 } columns)
        {
            var rendered = new string[columns.Count];
            for (var i = 0; i < columns.Count; i++)
                rendered[i] = RenderColumnReference(dialect, quoteIdentifiers, columns[i], namingConvention, variant, metadataProvider);

            return rendered;
        }

        return command.IdentityColumn is not null
            ? [RenderColumnReference(dialect, quoteIdentifiers, command.IdentityColumn, namingConvention, variant, metadataProvider)]
            : null;
    }

    internal static string ResolveColumnName(IPropertyMetadata property, INamingConvention? namingConvention)
        => property.IsColumnNameAuto && namingConvention is not null
            ? namingConvention.ColumnName(property.ColumnName)
            : property.ColumnName;

    internal static string RenderColumnReference(ISqlDialect dialect, bool quoteIdentifiers, IPropertyMetadata property, INamingConvention? namingConvention, MappingVariant variant = default, IEntityMetadataProvider? metadataProvider = null)
    {
        var name = variant != MappingVariant.Default && metadataProvider is not null
            ? property.PropertyInfo.GetPropertyColumnName(namingConvention, property.PropertyInfo.DeclaringType, variant, metadataProvider)
            : ResolveColumnName(property, namingConvention);
        return quoteIdentifiers ? dialect.QuoteIdentifier(name) : name;
    }

    private static void AppendIdentifier(StringBuilder writer, ISqlDialect dialect, bool quoteIdentifiers, string name)
    {
        if (quoteIdentifiers)
            writer.Append(dialect.QuoteIdentifier(name));
        else
            writer.Append(name);
    }

    private static void AppendColumnList(
        StringBuilder writer,
        ISqlDialect dialect,
        bool quoteIdentifiers,
        INamingConvention? namingConvention,
        IReadOnlyList<IPropertyMetadata> columns,
        DynamicColumnSet? dynamicColumns = null,
        MappingVariant variant = default,
        IEntityMetadataProvider? metadataProvider = null)
    {
        writer.Append(" (");
        var wrote = false;
        for (var c = 0; c < columns.Count; c++)
        {
            if (wrote)
                writer.Append(", ");

            writer.Append(RenderColumnReference(dialect, quoteIdentifiers, columns[c], namingConvention, variant, metadataProvider));
            wrote = true;
        }

        if (dynamicColumns is not null)
        {
            for (var d = 0; d < dynamicColumns.Keys.Length; d++)
            {
                if (wrote)
                    writer.Append(", ");

                writer.Append(dialect.QuoteIdentifier(dynamicColumns.Keys[d]));
                wrote = true;
            }
        }

        writer.Append(')');
    }
}
