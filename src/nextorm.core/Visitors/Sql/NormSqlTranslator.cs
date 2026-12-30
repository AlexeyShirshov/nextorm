using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Text;
using Microsoft.Extensions.Logging;

namespace NextORM.Core;

/// <summary>
/// Translates the <see cref="SqlFunctions"/> helpers (<c>SqlFunctions.Parameter</c>,
/// <c>SqlFunctions.Column&lt;T&gt;</c>), the translation-only PIVOT/UNPIVOT markers
/// (<see cref="PivotValues.Value{T}"/>, <see cref="UnpivotValues.Value{T}"/>,
/// <see cref="UnpivotValues.Name{T}"/>) and the <see cref="CommonFunctions"/>
/// built-ins (aggregates, <c>EXISTS</c>/<c>ANY</c>/<c>ALL</c> and <c>IN</c> subqueries, value-list
/// <c>IN</c>) into SQL. Extracted from <see cref="BaseExpressionVisitor.VisitMethodCall"/>; the
/// branch order, the visitor walk and therefore the parameter numbering are unchanged.
/// </summary>
internal static class NormSqlTranslator
{
    private static readonly PropertyInfo ReferencedQueriesProperty = typeof(IQueryRegistry).GetProperty(nameof(IQueryRegistry.ReferencedQueries))!;
    private static readonly PropertyInfo ReferencedQueryItem = typeof(IReadOnlyList<QueryCommand>).GetProperty("Item")!;

    /// <summary>
    /// Returns <c>false</c> for a call whose declaring type is neither <see cref="SqlFunctions"/> nor
    /// <see cref="CommonFunctions"/>; otherwise translates it (or throws, like the original branches)
    /// and returns <c>true</c>.
    /// </summary>
    internal static bool TryTranslate(BaseExpressionVisitor visitor, MethodCallExpression node)
    {
        if (node.Method.DeclaringType == typeof(PostgresArrayElementExtensions))
        {
            ArraySqlTranslator.TranslateElement(visitor, node.Arguments, 1);
            return true;
        }

        if (node.Method.DeclaringType == typeof(SqlFunctions))
        {
            if (node.Method.Name is nameof(SqlFunctions.VectorDistance) or nameof(SqlFunctions.VectorSearchDistance)
                or nameof(SqlFunctions.VectorSearchEuclideanProjection))
                return ExtendedScalarFunctionTranslator.TryTranslate(visitor, node);

            TranslateNormParam(visitor, node);
            return true;
        }

        // PG_SQL derives from CommonFunctions, so IsAssignableFrom covers both surfaces.
        if (typeof(CommonFunctions).IsAssignableFrom(node.Method.DeclaringType))
        {
            TranslateNormSql(visitor, node);
            return true;
        }

        return false;
    }

    /// <summary>
    /// Handles <c>SqlFunctions.Column&lt;T&gt;(entity, "name")</c> and the translation-only
    /// PIVOT/UNPIVOT marker accessors before the generic function translators: each call is a marker,
    /// so running the scalar/window/in-values probes first only adds work on the SQL-build path.
    /// </summary>
    internal static bool TryTranslateColumnReference(BaseExpressionVisitor visitor, MethodCallExpression node)
    {
        if (TryTranslateMarker(visitor, node))
            return true;

        if (node.Method.DeclaringType != typeof(SqlFunctions)
            || node.Method.Name != nameof(SqlFunctions.Column))
            return false;

        TranslateColumn(visitor, node);
        return true;
    }

    /// <summary>
    /// Recognises the translation-only PIVOT/UNPIVOT marker accessors by their exact generic method
    /// definition and emits the referenced result column, bound to the single <see cref="TableAlias"/>
    /// PIVOT/UNPIVOT source in scope — the same source-qualified identifier plus
    /// <see cref="BaseExpressionVisitor.ColumnName"/> route
    /// (<see cref="BaseExpressionVisitor.AppendColumnReference"/>) that <c>SqlFunctions.Column&lt;T&gt;</c>
    /// uses. The marker carries no source argument, so an unbound (or otherwise ambiguous) marker
    /// source fails closed instead of emitting an unqualified or wrong identifier.
    /// </summary>
    private static bool TryTranslateMarker(BaseExpressionVisitor visitor, MethodCallExpression node)
    {
        var marker = MarkerOf(node.Method);
        if (marker is null)
            return false;

        if (node.Arguments is not [ConstantExpression { Value: string columnName }] || string.IsNullOrEmpty(columnName))
            throw new BuildSqlCommandException(
                $"The {marker} marker requires a compile-time constant column name.");

        if (visitor.IsParamMode)
            return true;

        var index = visitor.ColumnsProvider.FindAlias(typeof(TableAlias), null, false)
            ?? throw new BuildSqlCommandException(
                $"The {marker} marker requires a bound PIVOT/UNPIVOT result source; no TableAlias source is in scope, " +
                $"so the column '{columnName}' cannot be resolved.");

        // The marker carries no source argument, so it cannot choose between two distinguishable
        // TableAlias-bound sources in scope (for example a PIVOT result joined with a raw TableAlias
        // source): the lookup below would silently bind the first one and emit a wrong identifier.
        // Fail closed instead; the source-naming SqlFunctions.Column<T>(source, "name") route stays
        // available for a query that really has more than one such source.
        if (HasAmbiguousTableAliasSource(visitor))
            throw new BuildSqlCommandException(
                $"The {marker} marker matches more than one TableAlias source in scope, so the column '{columnName}' " +
                $"is ambiguous: the marker does not name its PIVOT/UNPIVOT result source. Reference the intended " +
                $"source explicitly with SqlFunctions.Column<T>(source, \"{columnName}\").");

        if (!visitor.DontNeedAlias && visitor.ColumnsProvider.HasAliases && visitor.AliasProvider is { } aliases)
            visitor.Builder!.Append(aliases.FindAlias(index)).Append('.');

        visitor.AppendAlwaysQuotedIdentifier(columnName);
        visitor.ColumnName = columnName;
        return true;
    }

    /// <summary>
    /// Whether the marker's alias lookup is ambiguous: a second same-typed (<see cref="TableAlias"/>)
    /// source is visible in the very scope <see cref="TryTranslateMarker"/> searched. The probe asks
    /// the public lookup for the (zero-based) second matching source, so a non-null answer proves the
    /// marker cannot select its PIVOT/UNPIVOT result source by itself.
    /// </summary>
    private static bool HasAmbiguousTableAliasSource(BaseExpressionVisitor visitor)
        => visitor.ColumnsProvider.FindAlias(typeof(TableAlias), 1, false) is not null;

    /// <summary>The marker type name for an exactly recognised accessor, or <c>null</c>.</summary>
    private static string? MarkerOf(MethodInfo method)
    {
        if (!method.IsGenericMethod || method.DeclaringType is not { } declaringType)
            return null;

        var definition = method.GetGenericMethodDefinition();
        if (declaringType == typeof(PivotValues) && definition.Name == nameof(PivotValues.Value))
            return nameof(PivotValues);

        if (declaringType == typeof(UnpivotValues)
            && definition.Name is nameof(UnpivotValues.Value) or nameof(UnpivotValues.Name))
            return nameof(UnpivotValues);

        return null;
    }

    /// <summary>Emits <c>SqlFunctions.Parameter</c>/<c>SqlFunctions.Column&lt;T&gt;</c>; any other <see cref="SqlFunctions"/> method throws.</summary>
    private static void TranslateNormParam(BaseExpressionVisitor visitor, MethodCallExpression node)
    {
        if (node.Method.Name == nameof(SqlFunctions.Column))
        {
            TranslateColumn(visitor, node);
            return;
        }

        var paramIdx = node switch
        {
            {
                Method.Name: nameof(SqlFunctions.Parameter),
                Arguments: [ConstantExpression constExp]
            } => constExp.Value is int i ? i : -1,
            _ => -1
        };

        if (paramIdx >= 0)
        {
            if (visitor.ParameterProvider is PrefixedParameterProvider { RuntimeVariantCount: > 0 } scoped)
                paramIdx = checked(paramIdx * scoped.RuntimeVariantCount + scoped.RuntimeVariantIndex);

            // Reuse the cached norm_pN table instead of string.Format (same names, no boxing
            // and no composite-formatting pass on the SQL-build path).
            var paramName = NormParam.GetName(paramIdx);
            var parameter = new Parameter(paramName, null);
            visitor.Params.Add(parameter);
            if (!visitor.IsParamMode)
            {
                // The single emission funnel: identical placeholder text and position, plus the
                // recorded occurrence. The alias flag stays a render-mode concern.
                visitor.EmitParameter(parameter);
                // A projected parameter is addressed by its projected member name (an outer query
                // re-resolves it, and the native FOR JSON fast-path takes the JSON property name from
                // the SQL alias), so the select item must carry its exact alias like the scalar and
                // aggregate translators do. The flag is per-visitor (one fresh visitor per projected
                // column), so it cannot leak into a WHERE expression or a later column.
                visitor.NeedAliasForColumn = true;
            }

            return;
        }
        else
            throw new NotSupportedException(node.Method.Name);
    }

    /// <summary>
    /// Emits <c>SqlFunctions.Column&lt;T&gt;(entity, "name")</c> as the entity's column identifier
    /// (table-qualified when the query has aliased sources). The column name is a compile-time
    /// constant, so it participates in the plan key through the expression tree.
    /// </summary>
    private static void TranslateColumn(BaseExpressionVisitor visitor, MethodCallExpression node)
    {
        if (node.Arguments is not [Expression entity, ConstantExpression { Value: string columnName }])
            throw new NotSupportedException(nameof(SqlFunctions.Column));

        if (!visitor.IsParamMode)
        {
            visitor.AppendColumnReference(entity, columnName);
            visitor.ColumnName = columnName;
        }
    }

    /// <summary>Emits the <see cref="CommonFunctions"/> built-ins; an unrecognised method throws.</summary>
    private static QueryCommand ReadSubqueryOperand(BaseExpressionVisitor visitor, Expression operand)
    {
        // Normalization emits a typed lookup into the active registry. The index is the whole
        // accessor; it does not need a compiled delegate or an entry in the expression cache.
        var lookup = operand is UnaryExpression { NodeType: ExpressionType.Convert, Method: null } conversion
            ? conversion.Operand
            : operand;
        var registry = visitor.QueryProvider;
        if (lookup is IndexExpression
            {
                Indexer: { } item,
                Object: MemberExpression { Expression: ParameterExpression parameter } references,
                Arguments: [ConstantExpression { Value: int index }]
            }
            && item == ReferencedQueryItem && references.Member == ReferencedQueriesProperty
            && parameter.Type == typeof(IQueryRegistry))
        {
            var referenced = registry.ReferencedQueries[index];
            if (operand.Type.IsInstanceOfType(referenced))
                return referenced;
        }

        // A component can supply an operand at render time. Closed operands use typed value slots;
        // unusual registry expressions evaluate locally so their bindings cannot cross callers.
        if (!operand.Has<ParameterExpression>())
            return ConvertSubqueryOperand(
                ValueExpressionAccessor.Evaluate(operand, registry, visitor.Logger, subquery: true), operand.Type, visitor);

        var parameters = new ReplaceConstantsExpressionVisitor(registry);
        var body = parameters.Visit(operand);
        // Inline the captured values (the CorrelatedQueryExpressionVisitor precedent) so the
        // unusual registry expression is a closed tree evaluated locally for this caller. The
        // closed tree is interpreted where its node shapes are plain value reads; shapes the
        // interpreter does not cover fall back to a statically typed compiled accessor. Neither
        // route uses the inferring Lambda overload and neither crosses callers through a cache.
        var inlined = new ReplaceParametersByValueVisitor(parameters.Params).Visit(body);
        return ConvertSubqueryOperand(EvaluateOperand(inlined), operand.Type, visitor);
    }

    /// <summary>
    /// Restores the values captured by <see cref="ReplaceConstantsExpressionVisitor"/> as constants,
    /// so the resulting tree is closed and can be evaluated for the current caller only.
    /// </summary>
    private sealed class ReplaceParametersByValueVisitor(List<(ParameterExpression Parameter, object? Value)> parameters) : ExpressionVisitor
    {
        // Parameters declared by a lambda inside the operand keep their binding: replacing their
        // declaration (or a bound occurrence) with a constant would break the lambda's shape.
        private readonly HashSet<ParameterExpression> _declared = new(ReferenceEqualityComparer.Instance);

        protected override Expression VisitLambda<TDelegate>(Expression<TDelegate> node)
        {
            var added = new List<ParameterExpression>();
            foreach (var parameter in node.Parameters)
            {
                if (_declared.Add(parameter))
                    added.Add(parameter);
            }

            var result = base.VisitLambda(node);
            foreach (var parameter in added)
                _declared.Remove(parameter);
            return result;
        }

        protected override Expression VisitParameter(ParameterExpression node)
        {
            if (_declared.Contains(node))
                return base.VisitParameter(node);

            for (var (i, count) = (0, parameters.Count); i < count; i++)
            {
                var (parameter, value) = parameters[i];
                if (ReferenceEquals(parameter, node))
                    return Expression.Constant(value, node.Type);
            }

            return base.VisitParameter(node);
        }
    }

    /// <summary>Signals a node shape the closed-operand interpreter does not cover; the caller falls back to a compiled accessor.</summary>
    private sealed class UnsupportedOperandShapeException : Exception;

    private static object? EvaluateOperand(Expression expression)
    {
        try
        {
            return InterpretClosed(expression);
        }
        catch (UnsupportedOperandShapeException)
        {
            return Expression.Lambda<Func<object?>>(Expression.Convert(expression, typeof(object))).Compile()();
        }
    }

    /// <summary>
    /// Interprets a closed operand tree (constants and captured values already inlined) without
    /// compiling it, so the render-time registry shapes stay usable where dynamic code generation
    /// is unavailable. Only plain value-read shapes are covered; anything else raises
    /// <see cref="UnsupportedOperandShapeException"/> and the caller uses the compiled route,
    /// preserving the previous evaluation semantics for those shapes.
    /// </summary>
    private static object? InterpretClosed(Expression node)
    {
        switch (node)
        {
            case ConstantExpression constant:
                return constant.Value;

            case DefaultExpression defaultValue:
                // A value-type default has no plain value read here; the compiled route evaluates it.
                if (defaultValue.Type.IsValueType && Nullable.GetUnderlyingType(defaultValue.Type) is null)
                    throw new UnsupportedOperandShapeException();
                return null;

            case ParameterExpression:
                throw new UnsupportedOperandShapeException();

            case MemberExpression member:
            {
                var target = member.Expression is null ? null : InterpretClosed(member.Expression);
                return member.Member switch
                {
                    FieldInfo field => field.GetValue(target),
                    PropertyInfo property when property.GetIndexParameters().Length == 0 => property.GetValue(target),
                    _ => throw new UnsupportedOperandShapeException()
                };
            }

            case MethodCallExpression call:
            {
                var target = call.Object is null ? null : InterpretClosed(call.Object);
                var arguments = new object?[call.Arguments.Count];
                for (var i = 0; i < arguments.Length; i++)
                    arguments[i] = InterpretClosed(call.Arguments[i]);
                try
                {
                    return call.Method.Invoke(target, arguments);
                }
                catch (TargetInvocationException ex) when (ex.InnerException is not null)
                {
                    ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
                    throw;
                }
            }

            case UnaryExpression unary:
                switch (unary.NodeType)
                {
                    case ExpressionType.Convert:
                    case ExpressionType.ConvertChecked:
                        if (unary.Method is not null)
                            throw new UnsupportedOperandShapeException();
                        return ConvertOperandValue(InterpretClosed(unary.Operand), unary.Type);
                    case ExpressionType.TypeAs:
                    {
                        var value = InterpretClosed(unary.Operand);
                        return value is not null && unary.Type.IsInstanceOfType(value) ? value : null;
                    }
                    case ExpressionType.Not:
                    {
                        var operand = InterpretClosed(unary.Operand);
                        if (operand is null)
                            throw new UnsupportedOperandShapeException();
                        return operand is not true;
                    }
                    case ExpressionType.Negate:
                    case ExpressionType.NegateChecked:
                        return NegateOperandValue(InterpretClosed(unary.Operand), unary.Type);
                    case ExpressionType.ArrayLength:
                        return ConvertOperandValue(((Array)InterpretClosed(unary.Operand)!).Length, unary.Type);
                    default:
                        throw new UnsupportedOperandShapeException();
                }

            case BinaryExpression binary:
                switch (binary.NodeType)
                {
                    case ExpressionType.AndAlso:
                    {
                        var left = InterpretClosed(binary.Left);
                        if (left is null)
                            throw new UnsupportedOperandShapeException();
                        if (left is not true)
                            return false;
                        var right = InterpretClosed(binary.Right);
                        if (right is null)
                            throw new UnsupportedOperandShapeException();
                        return right is true;
                    }
                    case ExpressionType.OrElse:
                    {
                        var left = InterpretClosed(binary.Left);
                        if (left is null)
                            throw new UnsupportedOperandShapeException();
                        if (left is true)
                            return true;
                        var right = InterpretClosed(binary.Right);
                        if (right is null)
                            throw new UnsupportedOperandShapeException();
                        return right is true;
                    }
                    case ExpressionType.ArrayIndex:
                        return ((Array)InterpretClosed(binary.Left)!).GetValue(Convert.ToInt32(InterpretClosed(binary.Right)));
                    case ExpressionType.Equal:
                    case ExpressionType.NotEqual:
                    {
                        // A user-defined equality operator is not reproduced by object.Equals; keep those on the compiled route.
                        if (binary.Method is not null)
                            throw new UnsupportedOperandShapeException();
                        var equal = Equals(InterpretClosed(binary.Left), InterpretClosed(binary.Right));
                        return binary.NodeType == ExpressionType.Equal ? equal : !equal;
                    }
                    case ExpressionType.Add:
                    case ExpressionType.AddChecked:
                    case ExpressionType.Subtract:
                    case ExpressionType.SubtractChecked:
                    case ExpressionType.Multiply:
                    case ExpressionType.MultiplyChecked:
                    case ExpressionType.Divide:
                    case ExpressionType.Modulo:
                        return ArithmeticOperandValue(binary.NodeType, InterpretClosed(binary.Left), InterpretClosed(binary.Right), binary.Type);
                    default:
                        throw new UnsupportedOperandShapeException();
                }

            case ConditionalExpression conditional:
            {
                var test = InterpretClosed(conditional.Test);
                if (test is null)
                    throw new UnsupportedOperandShapeException();
                return test is true
                    ? InterpretClosed(conditional.IfTrue)
                    : InterpretClosed(conditional.IfFalse);
            }

            case IndexExpression index:
            {
                var target = index.Object is null ? null : InterpretClosed(index.Object);
                var arguments = new object?[index.Arguments.Count];
                for (var i = 0; i < arguments.Length; i++)
                    arguments[i] = InterpretClosed(index.Arguments[i]);
                if (index.Indexer is not null)
                    return index.Indexer.GetValue(target, arguments);
                if (target is Array array && arguments.Length == 1)
                    return array.GetValue(Convert.ToInt32(arguments[0]));
                if (target is System.Collections.IList list && arguments.Length == 1)
                    return list[Convert.ToInt32(arguments[0])];
                throw new UnsupportedOperandShapeException();
            }

            case NewExpression creation:
            {
                // A parameterless struct construction has no plain value read here; the compiled route evaluates it.
                if (creation.Constructor is null)
                    throw new UnsupportedOperandShapeException();
                var arguments = new object?[creation.Arguments.Count];
                for (var i = 0; i < arguments.Length; i++)
                    arguments[i] = InterpretClosed(creation.Arguments[i]);
                return creation.Constructor.Invoke(arguments);
            }

            case NewArrayExpression newArray:
            {
                var elementType = newArray.Type.GetElementType()!;
                if (newArray.NodeType == ExpressionType.NewArrayInit)
                {
                    var array = Array.CreateInstance(elementType, newArray.Expressions.Count);
                    for (var i = 0; i < newArray.Expressions.Count; i++)
                        array.SetValue(InterpretClosed(newArray.Expressions[i]), i);
                    return array;
                }

                // Sized array creation without initializers has no plain value read here; the compiled route evaluates it.
                throw new UnsupportedOperandShapeException();
            }

            case TypeBinaryExpression typeTest:
            {
                var value = InterpretClosed(typeTest.Expression);
                return typeTest.TypeOperand.IsInstanceOfType(value);
            }

            default:
                throw new UnsupportedOperandShapeException();
        }
    }

    private static object? ConvertOperandValue(object? value, Type targetType)
    {
        if (value is null)
        {
            // Unboxing null to a non-nullable value type throws in compiled code; keep that shape on the compiled route.
            if (targetType.IsValueType && Nullable.GetUnderlyingType(targetType) is null)
                throw new UnsupportedOperandShapeException();
            return null;
        }

        if (targetType.IsInstanceOfType(value))
            return value;

        var underlying = Nullable.GetUnderlyingType(targetType) ?? targetType;
        if (underlying.IsEnum)
            return Enum.ToObject(underlying, value);

        try
        {
            return Convert.ChangeType(value, underlying);
        }
        catch (Exception ex) when (ex is InvalidCastException or FormatException or OverflowException)
        {
            throw new UnsupportedOperandShapeException();
        }
    }

    private static object? NegateOperandValue(object? value, Type resultType)
    {
        if (value is null)
            throw new UnsupportedOperandShapeException();

        object result = value switch
        {
            double d => -d,
            float f => -(double)f,
            decimal m => -m,
            _ => -Convert.ToInt64(value)
        };
        return ConvertOperandValue(result, resultType);
    }

    private static object? ArithmeticOperandValue(ExpressionType kind, object? left, object? right, Type resultType)
    {
        if (left is null || right is null)
            throw new UnsupportedOperandShapeException();

        if (kind is ExpressionType.Add or ExpressionType.AddChecked && left is string leftText && right is string rightText)
            return ConvertOperandValue(leftText + rightText, resultType);

        object result;
        if (left is double or float || right is double or float)
        {
            var l = Convert.ToDouble(left);
            var r = Convert.ToDouble(right);
            result = kind switch
            {
                ExpressionType.Add or ExpressionType.AddChecked => l + r,
                ExpressionType.Subtract or ExpressionType.SubtractChecked => l - r,
                ExpressionType.Multiply or ExpressionType.MultiplyChecked => l * r,
                ExpressionType.Divide => l / r,
                ExpressionType.Modulo => l % r,
                _ => throw new UnsupportedOperandShapeException()
            };
        }
        else if (left is decimal || right is decimal)
        {
            var l = Convert.ToDecimal(left);
            var r = Convert.ToDecimal(right);
            result = kind switch
            {
                ExpressionType.Add or ExpressionType.AddChecked => l + r,
                ExpressionType.Subtract or ExpressionType.SubtractChecked => l - r,
                ExpressionType.Multiply or ExpressionType.MultiplyChecked => l * r,
                ExpressionType.Divide => l / r,
                ExpressionType.Modulo => l % r,
                _ => throw new UnsupportedOperandShapeException()
            };
        }
        else
        {
            var l = Convert.ToInt64(left);
            var r = Convert.ToInt64(right);
            result = kind switch
            {
                ExpressionType.Add or ExpressionType.AddChecked => l + r,
                ExpressionType.Subtract or ExpressionType.SubtractChecked => l - r,
                ExpressionType.Multiply or ExpressionType.MultiplyChecked => l * r,
                ExpressionType.Divide => l / r,
                ExpressionType.Modulo => l % r,
                _ => throw new UnsupportedOperandShapeException()
            };
        }

        return ConvertOperandValue(result, resultType);
    }

    /// <summary>
    /// Resolves an evaluated subquery operand to its command: a <see cref="QueryCommand"/> operand is
    /// used as-is, while a native <see cref="IQueryable{T}"/> operand (the server-side source overload)
    /// is exported through its native command, rejecting non-native or different-context queryables
    /// before any rows are read.
    /// </summary>
    private static QueryCommand ConvertSubqueryOperand(object? value, Type operandType, BaseExpressionVisitor visitor)
    {
        if (value is QueryCommand command)
            return command;

        var elementType = GetQueryableElementType(operandType);
        var expectedContext = (visitor.QueryProvider as QueryCommand)?.DataSession;
        return NativeQueryableSource.RequireCommand(value!, elementType, expectedContext, "source");
    }

    private static Type GetQueryableElementType(Type type)
    {
        if (type.IsGenericType
            && (type.GetGenericTypeDefinition() == typeof(IQueryable<>)
                || type.GetGenericTypeDefinition() == typeof(IOrderedQueryable<>)))
            return type.GetGenericArguments()[0];

        foreach (var iface in type.GetInterfaces())
        {
            if (iface.IsGenericType && iface.GetGenericTypeDefinition() == typeof(IQueryable<>))
                return iface.GetGenericArguments()[0];
        }

        throw new ArgumentException("The queryable source must be a native NextORM query of the requested row type.", "source");
    }

    private static void TranslateNormSql(BaseExpressionVisitor visitor, MethodCallExpression node)
    {
        // A window function is only valid once it has been given a specification; emitting the bare
        // call would produce invalid SQL, so fail with an actionable message instead. The declaring-type
        // guard keeps the PostgreSQL ordered-set aggregate percentile_cont (declared on
        // PostgresFunctions) distinct from the CommonFunctions window percentile (same method name).
        if ((node.Method.DeclaringType == typeof(CommonFunctions)
                || node.Method.DeclaringType == typeof(ClickHouseFunctions))
            && WindowSql.MapWindowFunctionName(node.Method.Name) is { } windowFunction
            && !AdvancedAggregateTranslator.IsAggregateOverWindowName(node))
            throw new NotSupportedException($"The window function {windowFunction} must be completed with Over(...).");

        // The residual percentile members live on a provider surface; only the median is native (the
        // percentile member is refused by the aggregate translator, which keeps the provider-named
        // refusal in one place). The median has no window spelling of its own, so the message names the
        // native composition it becomes. The generic percentile is refused outright with the actual
        // provider's name, before the missing-Over shape check.
        if (node.Method.DeclaringType == typeof(MySqlFunctions)
            && node.Method.Name == nameof(MySqlFunctions.percentile))
            throw new NotSupportedException(
                $"The percentile function is not supported by {AdvancedAggregateTranslator.ProviderLabel(visitor.Dialect)}.");

        // ClickHouse spellings that the dialect does not expose as a native name are refused with the
        // provider's name rather than falling through to a name-table lookup.
        if (node.Method.DeclaringType == typeof(ClickHouseFunctions)
            && node.Method.Name == nameof(ClickHouseFunctions.percentile))
            throw new NotSupportedException("The percentile function is not supported by ClickHouse.");

        if ((node.Method.DeclaringType == typeof(SqlServerFunctions)
                || node.Method.DeclaringType == typeof(MySqlFunctions))
            && node.Method.Name == nameof(SqlServerFunctions.median))
        {
            if (!visitor.Dialect.SupportsPercentileWindow)
                throw new NotSupportedException(
                    $"The median function is not supported by {AdvancedAggregateTranslator.ProviderLabel(visitor.Dialect)}.");

            throw new NotSupportedException(
                "The window function percentile_cont must be completed with Over(...).");
        }

        // The ClickHouse-native functions are probed first: their names can collide with a
        // cross-provider built-in (for example extract, md5) that is matched by name only.
        if (ClickHouseNativeFunctionTranslator.TryTranslate(visitor, node))
            return;

        // The array overloads of any/all (column = any(@array)); the subquery overload is handled below.
        if (ArraySqlTranslator.TryTranslateAnyAll(visitor, node))
            return;

        if ((node.Method.Name == nameof(CommonFunctions.exists)
            || node.Method.Name == nameof(CommonFunctions.all)
            || node.Method.Name == nameof(CommonFunctions.any)
            )
            && node.Arguments is [Expression exp] && exp.Type.IsAssignableTo(typeof(QueryCommand)))
        {
            var predicateKeyword = node.Method.Name switch
            {
                nameof(CommonFunctions.exists) => visitor.Kw("exists"),
                nameof(CommonFunctions.all) => visitor.Kw("all"),
                nameof(CommonFunctions.any) => visitor.Kw("any"),
                _ => throw new NotImplementedException()
            };

            var sqlBuilder = new SqlBuilder(visitor.Options);
            var sql = sqlBuilder.MakeSelect(ReadSubqueryOperand(visitor, exp));

            if (!visitor.IsParamMode)
            {
                // The dialect wraps the subquery unchanged, so its occurrences keep their offsets inside
                // the wrapper; they are tracked as a transformed fragment of this visitor.
                visitor.AppendTransformed(
                    visitor.Dialect.MakeSubqueryPredicate(predicateKeyword, sql!, visitor.IsPredicateContext),
                    sql!);
            }

            return;
        }
        else if ((node.Method.Name == nameof(CommonFunctions.@in)
            || node.Method.Name == nameof(CommonFunctions.not_in)
            || node.Method.Name == nameof(CommonFunctions.inUntyped)
            || node.Method.Name == nameof(ClickHouseFunctions.global_in))
            && node.Arguments is [Expression parExp, Expression cmdExp]
            && (cmdExp.Type.IsAssignableTo(typeof(QueryCommand)) || InValues.IsQueryableSource(node)))
        {
            var globalIn = node.Method.Name == nameof(ClickHouseFunctions.global_in);
            var negated = node.Method.Name == nameof(CommonFunctions.not_in);
            if (globalIn && !visitor.Dialect.SupportsGlobalPredicates)
                throw new NotSupportedException("The GLOBAL IN predicate is not supported by this provider.");

            if (visitor.IsParamMode)
            {
                if (negated)
                    visitor.Visit(parExp);

                var parameterSqlBuilder = new SqlBuilder(visitor.Options);
                parameterSqlBuilder.MakeSelect(ReadSubqueryOperand(visitor, cmdExp));
                return;
            }

            if (negated)
                visitor.NeedAliasForColumn = true;

            // Render a scalar subquery-membership predicate in a detached visitor so a dialect without
            // scalar booleans (T-SQL) can wrap the complete IN expression while retaining both the left
            // operand's and subquery's parameter occurrences as one transformed fragment.
            using var inVisitor = new BaseExpressionVisitor(visitor.Options with { Dim = 0 });
            inVisitor.Visit(parExp);
            var sqlBuilder = new SqlBuilder(visitor.Options);
            var sql = sqlBuilder.MakeSelect(ReadSubqueryOperand(visitor, cmdExp));
            inVisitor.Builder!.Append(
                negated ? visitor.Kw(" not in (") : globalIn ? " global in (" : visitor.Kw(" in ("));
            inVisitor.AppendSql(sql!);
            inVisitor.Builder.Append(')');

            var predicate = inVisitor.ToString();
            var rendered = visitor.Dialect.MakeBooleanPredicate(predicate, visitor.IsPredicateContext);
            visitor.AppendTransformed(rendered, predicate, inVisitor.Recorder);
            return;
        }
        else if ((node.Method.Name == nameof(CommonFunctions.@in)
            || node.Method.Name == nameof(CommonFunctions.not_in)
            || node.Method.Name == nameof(ClickHouseFunctions.global_in))
            && node.Arguments is [Expression inColumnExp, Expression inValuesExp]
            && !inValuesExp.Type.IsAssignableTo(typeof(QueryCommand))
            && !InValues.IsQueryableSource(node))
        {
            var globalIn = node.Method.Name == nameof(ClickHouseFunctions.global_in);
            if (globalIn && !visitor.Dialect.SupportsGlobalPredicates)
                throw new NotSupportedException("The GLOBAL IN predicate is not supported by this provider.");

            InValuesTranslator.TranslateInValues(visitor, inColumnExp, inValuesExp, node.Method.GetGenericArguments()[0],
                global: globalIn, negated: node.Method.Name == nameof(CommonFunctions.not_in));
            return;
        }
        else if (node.Method.Name == nameof(CommonFunctions.count)
            || node.Method.Name == nameof(CommonFunctions.count_distinct)
            || node.Method.Name == nameof(CommonFunctions.count_big)
            || node.Method.Name == nameof(CommonFunctions.count_big_distinct))
        {
            // count(filter) is the filtered count(*); the plain count takes a params array instead.
            var countFilter = node.Arguments is [Expression filterCandidate] && AggregateFilter.IsFilterExpression(filterCandidate)
                ? filterCandidate
                : null;
            AggregateFilter.RequireSupport(visitor, countFilter);

            // A count projected into a select list is referenced from outer queries by its property
            // name, so it must carry an alias (the scalar aggregate translators set this too).
            if (!visitor.IsParamMode) visitor.NeedAliasForColumn = true;

            var countBig = node.Method.Name.Contains("big", StringComparison.Ordinal);

            // ClickHouse renders the filtered count as countIf(predicate); the generic count filter
            // always counts rows, so there is no value argument.
            if (countFilter is not null
                && visitor.Dialect.AggregateFilterStyle == AggregateFilterStyle.IfCombinator)
            {
                var combinatorBuilder = visitor.IsParamMode ? null : visitor.Builder!;
                var combinatorStart = combinatorBuilder?.Length ?? 0;
                var combinatorMark = visitor.IsParamMode
                    ? (SqlParameterMark?)null
                    : visitor.Recorder?.MarkAt(combinatorStart);
                AggregateFilter.AppendCombinator(visitor, AggregateFilter.CombinatorName(visitor.Dialect, "count"), value: null, countFilter);

                if (combinatorBuilder is not null && visitor.Dialect.WrapsCountResult)
                    AppendCountWrap(visitor, combinatorBuilder, combinatorStart, combinatorMark, countBig);

                return;
            }

            var countBuilder = visitor.IsParamMode ? null : visitor.Builder!;
            var countStart = countBuilder?.Length ?? 0;
            var countMark = visitor.IsParamMode
                ? (SqlParameterMark?)null
                : visitor.Recorder?.MarkAt(countStart);

            if (!visitor.IsParamMode) visitor.Builder!.Append(visitor.Dialect.MakeCount(node.Method.Name.EndsWith("distinct", StringComparison.Ordinal), countBig));

            if (countFilter is not null)
            {
                if (!visitor.IsParamMode) visitor.Builder!.Append('*');
            }
            else if (node.Arguments is [ConstantExpression { Value: object?[] { Length: 0 } }])
            {
                // The correlated aggregate-terminal rewriter emits the empty params array as a
                // constant; it is the same count(*) shape as the empty NewArrayInit below.
                if (!visitor.IsParamMode) visitor.Builder!.Append('*');
            }
            else if (node.Arguments is [NewArrayExpression newArray])//ReadOnlyCollection<Expression> args
            {
                var items = newArray.Expressions;
                // count() is only valid in SQLite; every other provider (and the SQL standard)
                // requires count(*).
                if (items.Count == 0)
                {
                    if (!visitor.IsParamMode) visitor.Builder!.Append('*');
                }
                else
                {
                    for (var (i, cnt) = (0, items.Count); i < cnt; i++)
                    {
                        var argExp = items[i];
                        using var subVisitor = new BaseExpressionVisitor(visitor.Options with { Dim = 0 });
                        subVisitor.Visit(argExp);
                        if (!visitor.IsParamMode) visitor.Builder!.Append(subVisitor.ToString()).Append(", ");
                    }

                    if (countBuilder is not null) TrimTrailingSeparator(visitor, countBuilder);
                }
            }

            if (!visitor.IsParamMode) visitor.Builder!.Append(')');

            if (countFilter is not null) AggregateFilter.Append(visitor, countFilter);

            if (countBuilder is not null && visitor.Dialect.WrapsCountResult)
                AppendCountWrap(visitor, countBuilder, countStart, countMark, countBig);

            return;
        }
        else if (node.Method.Name == nameof(CommonFunctions.min)
            || node.Method.Name == nameof(CommonFunctions.max))
        {
            var args = node.Arguments;
            var minMaxFilter = GetTrailingFilter(args, 2);
            AggregateFilter.RequireSupport(visitor, minMaxFilter);

            if (!visitor.IsParamMode) visitor.NeedAliasForColumn = true;

            // ClickHouse renders the filtered min/max as minIf(value, predicate)/maxIf(value, predicate).
            if (minMaxFilter is not null
                && visitor.Dialect.AggregateFilterStyle == AggregateFilterStyle.IfCombinator)
            {
                AggregateFilter.AppendCombinator(visitor, AggregateFilter.CombinatorName(visitor.Dialect, node.Method.Name), args[0], minMaxFilter);
                return;
            }

            if (!visitor.IsParamMode) visitor.Builder!.Append(node.Method.Name).Append('(');

            var last = minMaxFilter is null ? args.Count : args.Count - 1;
            for (var (i, cnt) = (0, last); i < cnt; i++)
            {
                var argExp = args[i];
                using var subVisitor = new BaseExpressionVisitor(visitor.Options with { Dim = 0 });
                subVisitor.Visit(argExp);
                if (!visitor.IsParamMode)
                {
                    var rendered = subVisitor.ToString();
                    if (i == 0 && visitor.AggregateLift is { } aggregateLift)
                    {
                        // Flatten child parameter fragments before transferring their recorder to the
                        // statement-level APPLY insertion.
                        aggregateLift.Capture(rendered, subVisitor.Recorder);
                        rendered = aggregateLift.ColumnReference;
                    }

                    visitor.Builder!.Append(rendered).Append(", ");
                }
            }

            if (!visitor.IsParamMode)
            {
                if (last > 0) TrimTrailingSeparator(visitor, visitor.Builder!);
                visitor.Builder!.Append(')');
            }

            if (minMaxFilter is not null) AggregateFilter.Append(visitor, minMaxFilter);

            return;
        }
        else if (node.Method.Name == nameof(CommonFunctions.avg)
            || node.Method.Name == nameof(CommonFunctions.sum)
            || node.Method.Name == nameof(CommonFunctions.stdev)
            || node.Method.Name == nameof(CommonFunctions.stdevp)
            || node.Method.Name == nameof(CommonFunctions.var)
            || node.Method.Name == nameof(CommonFunctions.varp)
            || node.Method.Name == nameof(CommonFunctions.avg_distinct)
            || node.Method.Name == nameof(CommonFunctions.sum_distinct)
            || node.Method.Name == nameof(CommonFunctions.stdev_distinct)
            || node.Method.Name == nameof(CommonFunctions.stdevp_distinct)
            || node.Method.Name == nameof(CommonFunctions.var_distinct)
            || node.Method.Name == nameof(CommonFunctions.varp_distinct)
            )
        {
            var args = node.Arguments;
            var aggregateFilter = GetTrailingFilter(args, 2);
            AggregateFilter.RequireSupport(visitor, aggregateFilter);

            // ClickHouse renders the filtered avg/sum as avgIf(value, predicate)/sumIf(value, predicate).
            if (aggregateFilter is not null
                && visitor.Dialect.AggregateFilterStyle == AggregateFilterStyle.IfCombinator)
            {
                if (!visitor.IsParamMode) visitor.NeedAliasForColumn = true;
                var combinatorName = node.Method.Name.Replace("_distinct", string.Empty);
                var average = IsAverage(node.Method.Name);

                var combinatorBuilder = visitor.IsParamMode ? null : visitor.Builder!;
                var combinatorStart = combinatorBuilder?.Length ?? 0;
                var combinatorMark = visitor.IsParamMode ? null : visitor.Recorder?.MarkAt(combinatorStart);
                string? averageArgument = null;
                string? averagePredicate = null;

                AggregateFilter.AppendCombinator(visitor, AggregateFilter.CombinatorName(visitor.Dialect, combinatorName), args[0], aggregateFilter,
                    average ? rendered => visitor.Dialect.MakeAverageArgument(rendered, args[0].Type) : null,
                    average ? (argument, predicate) =>
                    {
                        averageArgument = argument;
                        averagePredicate = predicate;
                    } : null);

                if (combinatorBuilder is not null && averageArgument is not null && visitor.Dialect.WrapsAverageResult)
                    AppendAverageWrap(visitor, combinatorBuilder, combinatorStart, combinatorMark, averageArgument, averagePredicate);

                return;
            }

            var averageBuilder = visitor.IsParamMode ? null : visitor.Builder!;
            var averageStart = averageBuilder?.Length ?? 0;
            var averageMark = visitor.IsParamMode ? null : visitor.Recorder?.MarkAt(averageStart);
            string? renderedAverageArgument = null;

            if (!visitor.IsParamMode)
            {
                visitor.NeedAliasForColumn = true;
                visitor.Builder!.Append(visitor.Dialect.MakeAggregate(node.Method.Name.Replace("_distinct", string.Empty))).Append('(');
                if (node.Method.Name.EndsWith("distinct", StringComparison.Ordinal))
                    visitor.Builder!.Append(visitor.Kw("distinct "));
            }

            var last = aggregateFilter is null ? args.Count : args.Count - 1;
            for (var (i, cnt) = (0, last); i < cnt; i++)
            {
                    var argExp = args[i];
                    using var subVisitor = new BaseExpressionVisitor(visitor.Options with { Dim = 0 });
                    subVisitor.Visit(argExp);
                    if (!visitor.IsParamMode)
                    {
                        // The AVG argument policy runs on the rendered argument, so a dialect that has to
                        // widen an integral argument does it inside the parentheses (after `distinct`)
                        // rather than around the aggregate result.
                        var rendered = subVisitor.ToString();
                        if (i == 0 && visitor.AggregateLift is { } aggregateLift)
                        {
                            // The APPLY computes the complete correlated selector once per source row;
                            // AVG's provider-specific widening remains around the lifted value here.
                            aggregateLift.Capture(rendered, subVisitor.Recorder);
                            rendered = aggregateLift.ColumnReference;
                        }

                        if (IsAverage(node.Method.Name))
                            renderedAverageArgument = rendered = visitor.Dialect.MakeAverageArgument(rendered, argExp.Type);
                    visitor.Builder!.Append(rendered).Append(", ");
                }
            }

            if (!visitor.IsParamMode)
            {
                if (last > 0) TrimTrailingSeparator(visitor, visitor.Builder!);
                visitor.Builder!.Append(')');
            }

            if (aggregateFilter is not null) AggregateFilter.Append(visitor, aggregateFilter);

            if (averageBuilder is not null && renderedAverageArgument is not null && visitor.Dialect.WrapsAverageResult)
                AppendAverageWrap(visitor, averageBuilder, averageStart, averageMark, renderedAverageArgument);

            return;
        }

        if (BuiltinFunctionTranslator.TryTranslate(visitor, node))
            return;

        if (PortableBinaryFunctionTranslator.TryTranslate(visitor, node))
            return;

        if (SqlServerScalarFunctionTranslator.TryTranslate(visitor, node))
            return;

        if (SessionInfoFunctionTranslator.TryTranslate(visitor, node))
            return;

        if (MySqlFunctionTranslator.TryTranslate(visitor, node))
            return;

        if (UuidFunctionTranslator.TryTranslate(visitor, node))
            return;

        if (AdvancedAggregateTranslator.TryTranslate(visitor, node))
            return;

        if (DateConversionSqlTranslator.TryTranslate(visitor, node))
            return;

        if (SqliteFunctionTranslator.TryTranslate(visitor, node))
            return;

        if (ExtendedScalarFunctionTranslator.TryTranslate(visitor, node))
            return;

        if (ArraySqlTranslator.TryTranslateFunction(visitor, node))
            return;

        if (RangeColumnsSqlTranslator.TryTranslate(visitor, node))
            return;

        if (PostgresRangeSqlTranslator.TryTranslate(visitor, node))
            return;

        if (JsonSqlTranslator.TryTranslate(visitor, node))
            return;

        if (TextJsonSqlTranslator.TryTranslate(visitor, node))
            return;

        if (XmlSqlTranslator.TryTranslate(visitor, node))
            return;

        if (JsonExtractSqlTranslator.TryTranslate(visitor, node))
            return;

        if (DictionarySqlTranslator.TryTranslate(visitor, node))
            return;

        if (NullSafeComparisonTranslator.TryTranslate(visitor, node))
            return;

        throw new NotImplementedException();
    }

    /// <summary>
    /// Wraps the count expression that was just rendered after <paramref name="start"/> with the dialect's
    /// result cast. The wrapper embeds the rendered text unchanged, so the parameter recorder is rewound
    /// to the checkpoint and the detached occurrences are relocated behind the wrapper prefix
    /// (<c>toInt32(</c>/<c>toInt64(</c>), never left at their truncated positions.
    /// </summary>
    private static void AppendCountWrap(
        BaseExpressionVisitor visitor,
        StringBuilder builder,
        int start,
        SqlParameterMark? mark,
        bool countBig)
    {
        var rendered = builder.ToString(start, builder.Length - start);
        builder.Length = start;
        var fragment = mark is { } checkpoint ? visitor.Recorder!.RewindTo(checkpoint) : null;
        var fragments = fragment is { OccurrenceCount: > 0 }
            ? new[] { new SqlParameterTrackedFragment(rendered, null, fragment) }
            : Array.Empty<SqlParameterTrackedFragment>();
        SqlParameterFragmentRelocation.AppendComposed(
            builder,
            visitor.Recorder,
            visitor.Dialect.WrapCount(rendered, countBig),
            fragments);
    }

    /// <summary>
    /// Wraps the AVG expression rendered after <paramref name="start"/> with the dialect's eligibility
    /// guard (ClickHouse turns an empty/all-NULL input into SQL NULL with an <c>if(count(...)=0, ...)</c>
    /// wrapper). The wrapper embeds the rendered text unchanged, so the parameter recorder is rewound to
    /// the checkpoint and the detached occurrences are relocated behind the wrapper prefix.
    /// </summary>
    private static void AppendAverageWrap(
        BaseExpressionVisitor visitor,
        StringBuilder builder,
        int start,
        SqlParameterMark? mark,
        string argument,
        string? filterPredicate = null)
    {
        var rendered = builder.ToString(start, builder.Length - start);
        builder.Length = start;
        var fragment = mark is { } checkpoint ? visitor.Recorder!.RewindTo(checkpoint) : null;
        var fragments = fragment is { OccurrenceCount: > 0 }
            ? new[] { new SqlParameterTrackedFragment(rendered, null, fragment) }
            : Array.Empty<SqlParameterTrackedFragment>();
        SqlParameterFragmentRelocation.AppendComposed(
            builder,
            visitor.Recorder,
            visitor.Dialect.MakeAverageResult(rendered, argument, filterPredicate),
            fragments);
    }

    /// <summary>
    /// Trims the trailing <c>", "</c> separator of an argument list. The recorder is first advanced over
    /// the text it has not accounted for yet, then rewound over the separator, which carries no
    /// occurrence; a trim that would cut through a placeholder throws instead of misplacing it.
    /// </summary>
    private static void TrimTrailingSeparator(BaseExpressionVisitor visitor, StringBuilder builder)
    {
        var recorder = visitor.Recorder;
        recorder?.AdvanceTo(builder.Length);
        builder.Length -= 2;
        recorder?.TrimTo(builder.Length);
    }

    /// <summary>
    /// Returns the trailing filter argument of an aggregate call (<c>agg(x, filter)</c>) when the
    /// argument count matches and the last argument is a filter lambda; otherwise <c>null</c>.
    /// </summary>
    private static Expression? GetTrailingFilter(IReadOnlyList<Expression> args, int withFilterCount)
        => args.Count == withFilterCount && AggregateFilter.IsFilterExpression(args[args.Count - 1])
            ? args[args.Count - 1]
            : null;

    /// <summary>True for the two AVG spellings that share the argument-rendering policy.</summary>
    private static bool IsAverage(string methodName)
        => methodName is nameof(CommonFunctions.avg) or nameof(CommonFunctions.avg_distinct);
}
