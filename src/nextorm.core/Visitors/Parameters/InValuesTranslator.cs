using System.Linq.Expressions;

namespace NextORM.Core;

/// <summary>
/// Renders value-list membership tests (<c>column in (v1, ...)</c>): a captured
/// <c>Enumerable.Contains</c>/instance <c>Contains</c>, or the value-list
/// <see cref="CommonFunctions.@in{T}(T, IEnumerable{T})"/> overload. Dialects that bind arrays
/// can render scalar <c>Contains</c> as <c>= ANY</c> and <c>not_in</c> as <c>&lt;&gt; ALL</c>
/// with a single parameter.
/// </summary>
internal static class InValuesTranslator
{
    /// <summary>
    /// Translates a captured-collection membership test (<c>Enumerable.Contains</c> or an instance
    /// <c>Contains</c>). Only collections that do not depend on the query parameter
    /// (captured locals, fields, or constants) are translated.
    /// </summary>
    internal static bool TryTranslateCollectionContains(BaseExpressionVisitor visitor, MethodCallExpression node)
    {
        if (!InValues.TryGetArguments(node, out var columnExp, out var valuesExp, out var elementType, out var isGlobal)
            || isGlobal)
            return false;

        TranslateInValues(visitor, columnExp, valuesExp, elementType,
            negated: node.Method.Name == nameof(CommonFunctions.not_in),
            useArray: node.Method.Name == nameof(Enumerable.Contains));
        return true;
    }

    /// <summary>
    /// Renders a value-list membership test (<c>column in (v1, ...)</c>). Values become parameters so
    /// the query stays injection safe; an empty list becomes an always-false condition and a list that
    /// can contain null keeps the C# <c>Contains</c> semantics by adding an <c>is null</c> branch.
    /// <paramref name="global"/> renders the ClickHouse distributed <c>GLOBAL IN</c> form instead of
    /// the plain <c>IN</c>. <paramref name="negated"/> renders the inverse membership predicate.
    /// </summary>
    internal static void TranslateInValues(BaseExpressionVisitor visitor, Expression columnExp, Expression valuesExp, Type elementType, bool global = false, bool negated = false, bool useArray = false)
    {
        if (TypeFacts.IsTupleFamily(elementType))
        {
            TranslateTupleInValues(visitor, columnExp, valuesExp, elementType, global, negated);
            return;
        }

        // A captured collection is re-read on every execution and the number of parameters (and so
        // the SQL text) depends on its length. When the shape was folded into the plan key while
        // preparing the condition, the evaluated partition is reused here and the plan stays cacheable.
        // In every other context (join/having/select, or a query that is not plan-cached) the shape is
        // not part of any key, so caching must stay disabled.
        var command = visitor.QueryProvider as QueryCommand;
        InValuesPartition partition;
        if (command?.InValuesPartitions is { } partitions && partitions.TryGetValue(valuesExp, out var cachedPartition))
        {
            partition = cachedPartition;
        }
        else
        {
            // The sticky Cache flag is deliberately NOT set here: mutating a shared command (the
            // context-wide Any/Count command) would disable the plan cache for every later query. A
            // scalar list in a clause whose shape is not folded into the plan key is instead flagged by
            // the preparation scan (HasUnkeyedScalarInValues) and suppressed call-locally by the planner.
            partition = InValues.EvaluatePartition(valuesExp, visitor.QueryProvider);
        }

        var converter = MemberTranslator.ResolveConverter(visitor, columnExp)?.Converter;

        // An inline list (new[] { ... } of constants) is part of the expression shape, so its values
        // are fixed for a cached plan and do not have to be re-extracted on every execution. A captured
        // collection is not: the plan key only sees its shape, not its current contents.
        var stableValues = InValues.IsStableValueExpression(valuesExp);
        var source = ValueListBinding.TryCreateCapture(valuesExp);
        // A static/constant collection or a computed list still has a closure-free source: the hit
        // binder re-evaluates it and expands the current elements into the same positions.
        var computed = !stableValues && source is null ? ParameterSource.TryCreate(valuesExp) : null;
        RenderScalar(visitor, columnExp, null, elementType, partition, converter, stableValues, source, computed,
            global, negated, useArray);
    }

    internal static void RenderPreparedScalar(BaseExpressionVisitor visitor, string column, Type elementType,
        InValuesPartition partition, ShapeCapture? source, ParameterSource? computed, bool negated, bool useArray,
        bool global = false)
        => RenderScalar(visitor, null, column, elementType, partition, null, false, source, computed,
            global, negated, useArray);

    private static void RenderScalar(BaseExpressionVisitor visitor, Expression? columnExp, string? preparedColumn,
        Type elementType, InValuesPartition partition, IPropertyValueConverter? converter, bool stableValues,
        ShapeCapture? source, ParameterSource? computed, bool global, bool negated, bool useArray)
    {
        var nonNull = partition.NonNull;
        var hasNull = partition.HasNull;
        var nullableAware = !elementType.IsValueType || Nullable.GetUnderlyingType(elementType) is not null;
        var arrayElementType = converter?.ProviderType ?? Nullable.GetUnderlyingType(elementType) ?? elementType;
        useArray = (useArray || negated) && nonNull.Count > 0 && visitor.Dialect is SqlDialectBase dialect
            && dialect.SupportsMembershipArray(Nullable.GetUnderlyingType(arrayElementType) ?? arrayElementType);

        // A shape-stable inline list normally binds from fixed slots (its provider values are immutable
        // seeds). A converter can produce a reference value (a blob) that must not be shared between
        // executions; such a group rebuilds its provider values from the retained model elements.
        object?[]? providerValues = null;
        var requiresRebuild = false;
        if (stableValues && !useArray)
        {
            providerValues = new object?[nonNull.Count];
            for (var i = 0; i < nonNull.Count; i++)
            {
                providerValues[i] = BaseExpressionVisitor.ConvertToProviderValue(converter, nonNull[i]);
                if (!PreparedCommandFactory.IsShareableSeedValue(providerValues[i]))
                    requiresRebuild = true;
            }
        }

        // The hit binder expands one captured collection back into the parameter positions. The capture
        // slot is the member chain the prepared-key walk records for the same source expression; a source
        // it cannot describe (a method call, a static read) leaves the group unprovable.
        var binding = useArray
            ? stableValues
                ? ValueListBinding.ForStableArray(arrayElementType, [.. nonNull])
                : source is not null
                    ? ValueListBinding.ForArray(source, arrayElementType, nonNull.Count)
                    : computed is null ? null : ValueListBinding.ForArraySource(computed, arrayElementType, nonNull.Count)
            : stableValues
                ? requiresRebuild ? ValueListBinding.ForStableScalar([.. nonNull]) : null
                : nonNull.Count > 0
                    ? source is not null ? ValueListBinding.ForScalar(source)
                        : computed is null ? null : ValueListBinding.ForScalarSource(computed)
                    : null;
        var normalization = converter is null
            ? null
            : new ParameterNormalization(converter, elementType, null);

        object? ProviderValue(int index) => providerValues?[index] ?? BaseExpressionVisitor.ConvertToProviderValue(converter, nonNull[index]);

        if (visitor.IsParamMode)
        {
            visitor.Visit(columnExp);

            if (useArray)
                AddMembershipArray(visitor, nonNull, arrayElementType, converter, binding, normalization);
            else
            {
                for (var i = 0; i < nonNull.Count; i++)
                {
                    visitor.Params.Add(new Parameter(visitor.ParameterProvider.GetParamName(), ProviderValue(i))
                    {
                        Stable = stableValues,
                        ValueList = binding,
                        Normalization = normalization,
                    });
                }
            }

            return;
        }

        var column = preparedColumn ?? visitor.VisitToString(columnExp!);
        if (negated)
            visitor.NeedAliasForColumn = true;

        if (nonNull.Count == 0)
        {
            var emptyPredicate = nullableAware && hasNull
                ? column + visitor.Kw(negated ? " is not null" : " is null")
                : negated ? "1 = 1" : "1 = 0";
            visitor.Builder!.Append(visitor.Dialect.MakeBooleanPredicate(emptyPredicate, visitor.IsPredicateContext));
            return;
        }

        var inBuilder = visitor.BuilderPool.Get();
        try
        {
            if (nullableAware && hasNull)
                inBuilder.Append('(');

            inBuilder.Append(column);
            if (useArray)
            {
                inBuilder.Append(visitor.Kw(negated ? " <> all(" : " = any("));
                visitor.EmitParameter(inBuilder, null, AddMembershipArray(visitor, nonNull, arrayElementType, converter, binding, normalization));
            }
            else
            {
                inBuilder.Append(visitor.Kw(MembershipOperator(global, negated))).Append('(');
                for (var i = 0; i < nonNull.Count; i++)
                {
                    var paramName = visitor.ParameterProvider.GetParamName();
                    var parameter = new Parameter(paramName, ProviderValue(i))
                    {
                        Stable = stableValues,
                        ValueList = binding,
                        Normalization = normalization,
                    };
                    visitor.Params.Add(parameter);

                    if (i > 0)
                        inBuilder.Append(", ");

                    visitor.EmitParameter(inBuilder, null, parameter);
                }
            }
            inBuilder.Append(')');

            if (nullableAware && hasNull)
                inBuilder.Append(visitor.Kw(negated ? " and " : " or ")).Append(column)
                    .Append(visitor.Kw(negated ? " is not null)" : " is null)"));

            visitor.Builder!.Append(visitor.Dialect.MakeBooleanPredicate(inBuilder.ToString(), visitor.IsPredicateContext));
        }
        finally
        {
            visitor.BuilderPool.Return(inBuilder);
        }
    }

    private static Parameter AddMembershipArray(
        BaseExpressionVisitor visitor,
        List<object?> values,
        Type elementType,
        IPropertyValueConverter? converter,
        ValueListBinding? binding,
        ParameterNormalization? normalization)
    {
        var array = Array.CreateInstance(elementType, values.Count);
        for (var i = 0; i < values.Count; i++)
            array.SetValue(BaseExpressionVisitor.ConvertToProviderValue(converter, values[i]), i);

        var parameter = new Parameter(visitor.ParameterProvider.GetParamName(), array)
        {
            ValueList = binding,
            Normalization = normalization,
        };
        visitor.Params.Add(parameter);
        return parameter;
    }

    /// <summary>
    /// Renders a tuple-valued value-list membership test. The translated predicate is two-valued (no SQL
    /// <c>UNKNOWN</c>), so the C# <c>Contains</c> semantics — including null components and negation —
    /// hold: a null RHS cell becomes <c>LHS IS NULL</c>, a non-null cell becomes
    /// <c>LHS IS NOT NULL AND LHS = @p</c>, and the rows are OR-ed. An all-non-null row group uses the
    /// provider's native row <c>IN</c> list, guarded by <c>IS NOT NULL</c> on every nullable LHS component;
    /// rows that contain a null use explicit OR-of-AND component arms. An empty list is <c>1 = 0</c>. SQL
    /// Server has no row-value form and rejects the predicate before any empty-list folding.
    /// </summary>
    private static void TranslateTupleInValues(BaseExpressionVisitor visitor, Expression columnExp, Expression valuesExp, Type elementType, bool global, bool negated)
    {
        // SQL Server exposes no ITupleRenderer, so the whole tuple surface is unsupported there. The
        // rejection is deliberately first: it must fire before the empty-list fold below.
        if (visitor.Dialect.Tuple is not { } tupleRenderer)
            throw new NotSupportedException(InValues.SqlServerTupleInNotSupportedMessage);

        // A nullable value tuple is routed here (it is a tuple family), but it has no null-safe row shape.
        // Reject it with the shared pinned message before the arity/LHS checks, matching PartitionTuple.
        if (Nullable.GetUnderlyingType(elementType) is not null)
            throw new NotSupportedException(InValues.NullableTupleElementNotSupportedMessage);

        if (!TypeFacts.IsTupleLike(elementType))
            throw new NotSupportedException(
                $"Tuple IN/Contains supports flat System.Tuple/System.ValueTuple collections of arity 1..7; '{elementType.Name}' is not supported.");

        if (!TupleSqlTranslator.TryGetConstructorArguments(columnExp, out var components)
            || components.Count != TypeFacts.TupleArity(elementType))
            throw new NotSupportedException(
                "Tuple IN/Contains requires an inline System.Tuple/System.ValueTuple constructor on the left-hand side with the same arity as the collection element.");

        var command = visitor.QueryProvider as QueryCommand;
        InValuesPartition partition;
        if (command?.InValuesPartitions is { } partitions && partitions.TryGetValue(valuesExp, out var cachedPartition))
            partition = cachedPartition;
        else
            partition = InValues.EvaluatePartition(valuesExp, visitor.QueryProvider, elementType);

        if (partition.Tuple is not { } tuplePartition)
            throw new NotSupportedException("The tuple IN/Contains collection could not be evaluated.");

        var arity = tuplePartition.Arity;
        var converters = new IPropertyValueConverter?[arity];
        for (var i = 0; i < arity; i++)
            converters[i] = MemberTranslator.ResolveConverter(visitor, components[i])?.Converter;

        var stableValues = InValues.IsStableValueExpression(valuesExp);
        var componentTypes = elementType.GetGenericArguments();
        var source = ValueListBinding.TryCreateCapture(valuesExp);
        var binding = stableValues
            ? null
            : source is not null
                ? ValueListBinding.ForTuple(source, arity, elementType)
                : ParameterSource.TryCreate(valuesExp) is { } computed
                    ? ValueListBinding.ForTupleSource(computed, arity, elementType)
                    : null;
        var normalizations = new ParameterNormalization?[arity];
        for (var i = 0; i < arity; i++)
        {
            normalizations[i] = converters[i] is { } componentConverter
                ? new ParameterNormalization(componentConverter, componentTypes[i], null)
                : null;
        }

        if (visitor.IsParamMode)
        {
            // Walk the LHS so captured values in its components are collected in the same order as the
            // SQL pass, then register the RHS cells in the canonical arm order.
            for (var i = 0; i < arity; i++)
                visitor.Visit(components[i]);

            AddTupleParameters(visitor, tuplePartition, converters, stableValues, binding, normalizations);
            return;
        }

        var lhs = new string[arity];
        var lhsTypes = new Type[arity];
        for (var i = 0; i < arity; i++)
        {
            lhs[i] = visitor.VisitToString(components[i]);
            lhsTypes[i] = components[i].Type;
        }

        RenderTupleRows(visitor, tupleRenderer, tuplePartition, lhs, lhsTypes, converters, stableValues,
            binding, normalizations, global, negated);
    }

    internal static void RenderPreparedTuple(BaseExpressionVisitor visitor, ITupleRenderer renderer,
        InValuesTuplePartition partition, string[] lhs, Type[] lhsTypes, Type elementType,
        ShapeCapture? capture, ParameterSource? computed, bool negated, bool global = false)
        => RenderTupleRows(visitor, renderer, partition, lhs, lhsTypes,
            new IPropertyValueConverter?[lhs.Length], false,
            capture is not null ? ValueListBinding.ForTuple(capture, lhs.Length, elementType)
                : computed is not null ? ValueListBinding.ForTupleSource(computed, lhs.Length, elementType) : null,
            new ParameterNormalization?[lhs.Length], global, negated);

    private static void RenderTupleRows(BaseExpressionVisitor visitor, ITupleRenderer tupleRenderer,
        InValuesTuplePartition tuplePartition, string[] lhs, Type[] lhsTypes, IPropertyValueConverter?[] converters,
        bool stableValues, ValueListBinding? binding, ParameterNormalization?[] normalizations, bool global, bool negated)
    {
        var arity = tuplePartition.Arity;
        if (negated)
            visitor.NeedAliasForColumn = true;

        var arms = new List<string>();

        // Non-null rows: one native row-IN list, guarded on every nullable LHS component so a null LHS
        // cell cannot make the predicate UNKNOWN (which would break negation).
        var rhsRows = new List<string>();
        foreach (var row in tuplePartition.Rows)
        {
            if (RowHasNull(row))
                continue;

            var cells = new string[arity];
            for (var i = 0; i < arity; i++)
                cells[i] = AddTupleParameter(visitor, row[i], converters[i], stableValues, binding, normalizations[i]);

            rhsRows.Add(tupleRenderer.RenderConstructor(cells));
        }

        if (rhsRows.Count > 0)
        {
            var inClause = visitor.Kw(MembershipOperator(global, negated));
            var arm = tupleRenderer.RenderConstructor(lhs) + inClause + tupleRenderer.RenderInValues(rhsRows);

            List<string>? guards = null;
            for (var i = 0; i < arity; i++)
            {
                if (IsNullableComponent(lhsTypes[i]))
                    (guards ??= []).Add(lhs[i] + visitor.Kw(negated ? " is null" : " is not null"));
            }

            arms.Add(guards is { Count: > 0 }
                ? "(" + string.Join(visitor.Kw(negated ? " or " : " and "), guards)
                    + visitor.Kw(negated ? " or " : " and ") + arm + ")"
                : "(" + arm + ")");
        }

        // Rows with a null component: explicit OR-of-AND arms with the two-valued cell predicate.
        foreach (var row in tuplePartition.Rows)
        {
            if (!RowHasNull(row))
                continue;

            var parts = new string[arity];
            for (var i = 0; i < arity; i++)
            {
                if (row[i] is null)
                {
                    parts[i] = lhs[i] + visitor.Kw(" is null");
                }
                else
                {
                    var param = AddTupleParameter(visitor, row[i], converters[i], stableValues, binding, normalizations[i]);
                    parts[i] = lhs[i] + visitor.Kw(" is not null") + visitor.Kw(" and ") + lhs[i] + " = " + param;
                }
            }

            arms.Add((negated ? visitor.Kw("not (") : "(") + string.Join(visitor.Kw(" and "), parts) + ")");
        }

        var predicate = arms.Count switch
        {
            0 => negated ? "1 = 1" : "1 = 0",
            1 => arms[0],
            _ => "(" + string.Join(visitor.Kw(negated ? " and " : " or "), arms) + ")",
        };

        visitor.Builder!.Append(visitor.Dialect.MakeBooleanPredicate(predicate, visitor.IsPredicateContext));
    }

    private static string MembershipOperator(bool global, bool negated)
        => global ? " global in " : negated ? " not in " : " in ";

    // Non-null rows first, then rows containing a null, in source order; within a row, component order,
    // skipping null cells (which have no parameter). This mirrors the render arm order exactly so the
    // parameter-only pass and the SQL pass bind the same positions.
    private static void AddTupleParameters(
        BaseExpressionVisitor visitor,
        InValuesTuplePartition partition,
        IPropertyValueConverter?[] converters,
        bool stable,
        ValueListBinding? binding,
        ParameterNormalization?[] normalizations)
    {
        for (var pass = 0; pass < 2; pass++)
        {
            for (var r = 0; r < partition.Rows.Count; r++)
            {
                var row = partition.Rows[r];
                if ((pass == 0) == RowHasNull(row))
                    continue;

                for (var i = 0; i < row.Length; i++)
                {
                    if (row[i] is not null)
                        AddTupleParameter(visitor, row[i], converters[i], stable, binding, normalizations[i]);
                }
            }
        }
    }

    private static string AddTupleParameter(
        BaseExpressionVisitor visitor,
        object? value,
        IPropertyValueConverter? converter,
        bool stable,
        ValueListBinding? binding,
        ParameterNormalization? normalization)
    {
        var paramName = visitor.ParameterProvider.GetParamName();
        visitor.Params.Add(new Parameter(paramName, BaseExpressionVisitor.ConvertToProviderValue(converter, value))
        {
            Stable = stable,
            ValueList = binding,
            Normalization = normalization,
        });
        return visitor.Dialect.MakeParam(paramName);
    }

    private static bool RowHasNull(object?[] row)
    {
        for (var i = 0; i < row.Length; i++)
        {
            if (row[i] is null)
                return true;
        }

        return false;
    }

    private static bool IsNullableComponent(Type type)
        => !type.IsValueType || Nullable.GetUnderlyingType(type) is not null;

}
