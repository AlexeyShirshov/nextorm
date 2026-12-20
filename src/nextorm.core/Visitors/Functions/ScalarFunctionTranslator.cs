using System.Collections.Concurrent;
using System.Linq.Expressions;
using System.Reflection;

namespace NextORM.Core;

/// <summary>
/// Dispatches scalar function translation into SQL: the built-in <c>string</c>, <see cref="Math"/>
/// and <c>DateTime</c> methods (delegated to <see cref="StringFunctionTranslator"/>,
/// <see cref="MathFunctionTranslator"/> and <see cref="DateTimeFunctionTranslator"/>), the
/// <c>SqlFunctions.Sql.like</c> function, methods annotated with <see cref="SqlFunctionAttribute"/>
/// and <c>string.Concat</c>. Extracted from <see cref="BaseExpressionVisitor"/>; the dispatch order
/// and the emitted SQL are unchanged.
/// </summary>
internal static class ScalarFunctionTranslator
{
    // The SqlFunctionAttribute lookup runs for every method call the built-in dispatch misses (a
    // folded value, a captured helper), so its reflection result is cached per method: the attribute
    // set is fixed for the lifetime of the MethodInfo.
    private static readonly ConcurrentDictionary<MethodInfo, SqlFunctionAttribute?> _sqlFunctionAttributes = new();
    private static readonly ConcurrentDictionary<MethodInfo, SqlServerSpatialMethodAttribute?> _spatialMethods = new();

    /// <summary>Resolves the effective <see cref="SqlFunctionAttribute"/> for <paramref name="method"/>.</summary>
    internal static SqlFunctionAttribute? ResolveSqlFunctionAttribute(MethodInfo method)
        => _sqlFunctionAttributes.GetOrAdd(
            method,
            static m => m.GetCustomAttribute<SqlFunctionAttribute>(inherit: false)
                ?? m.DeclaringType?.GetCustomAttribute<SqlFunctionAttribute>(inherit: false));

    /// <summary>
    /// Translates the supported scalar functions (string, <see cref="Math"/> and <c>SqlFunctions.Sql.like</c>).
    /// Everything provider-specific is delegated to <see cref="ISqlDialect"/>; this dispatch only maps
    /// the CLR method family to its translator.
    /// </summary>
    internal static bool TryTranslateBuiltIn(BaseExpressionVisitor visitor, MethodCallExpression node)
    {
        var declaringType = node.Method.DeclaringType;

        // string.Format and a numeric/date ToString(format) are handled before the string and
        // Math/DateTime dispatch: the first belongs to string but with a format argument, the second
        // is declared on the value type (int/decimal/DateTime) and would otherwise fall through to a
        // silent render (for a value type) or an opaque error (for string/DateTime).
        if (declaringType == typeof(string) && node.Object is null && node.Method.Name == nameof(string.Format))
            return StringFormatTranslator.TryTranslateFormat(visitor, node);

        if (node.Object is not null
            && node.Method.Name == nameof(ToString)
            && node.Arguments.Count == 1
            && node.Arguments[0].Type == typeof(string))
            return StringFormatTranslator.TryTranslateToString(visitor, node);

        if (declaringType == typeof(string))
            return StringFunctionTranslator.TryTranslate(visitor, node);

        if (declaringType == typeof(Math))
            return MathFunctionTranslator.TryTranslate(visitor, node);

        if (declaringType == typeof(DateTime) || declaringType == typeof(DateTimeOffset))
            return DateTimeFunctionTranslator.TryTranslate(visitor, node);

        if (declaringType == typeof(System.Text.RegularExpressions.Regex))
            return RegexSqlTranslator.TryTranslate(visitor, node);

        if (declaringType == typeof(CommonFunctions) && node.Method.Name == nameof(CommonFunctions.like))
            return TryTranslateLikeFunction(visitor, node);

        if (declaringType == typeof(CommonFunctions) && node.Method.Name == nameof(CommonFunctions.collate))
            return TryTranslateCollateFunction(visitor, node);

        if (!node.Method.IsStatic || node.Arguments.Count != 2)
            return false;

        var spatial = ResolveSpatialMethod(node.Method);
        if (spatial is null)
            return false;

        if (visitor.Dialect is not SqlDialectBase { SupportsSqlServerSpatial: true })
            throw new NotSupportedException("SQL Server spatial methods require the SQL Server provider.");

        if (visitor.IsParamMode)
        {
            visitor.Visit(node.Arguments[0]);
            visitor.Visit(node.Arguments[1]);
            return true;
        }

        visitor.NeedAliasForColumn = true;
        var receiver = visitor.VisitToString(node.Arguments[0]);
        var operand = visitor.VisitToString(node.Arguments[1]);
        visitor.Builder!.Append(RenderSpatialMethod(spatial, receiver, operand));
        return true;
    }

    internal static SqlServerSpatialMethodAttribute? ResolveSpatialMethod(MethodInfo method)
        => _spatialMethods.GetOrAdd(method, static m => m.GetCustomAttribute<SqlServerSpatialMethodAttribute>());

    internal static string RenderSpatialMethod(SqlServerSpatialMethodAttribute method, string receiver, string operand)
        => $"{receiver}.{method.Name}({operand})";

    /// <summary>
    /// Translates a call to a method annotated with <see cref="SqlFunctionAttribute"/> into
    /// <c>[schema.]name(arg1, arg2, ...)</c>. An instance method's target is emitted as the first
    /// argument. This is attempted only after the built-in <c>string</c>/<see cref="Math"/>/<c>SqlFunctions.Sql</c>
    /// translations, so an attribute cannot change their behaviour.
    /// </summary>
    internal static bool TryTranslateSqlFunction(BaseExpressionVisitor visitor, MethodCallExpression node)
    {
        var attribute = ResolveSqlFunctionAttribute(node.Method);

        if (attribute is null)
            return false;

        if (visitor.IsParamMode)
        {
            // Nothing is emitted, but every embedded expression still has to be walked so captured
            // constants become parameters in the same order as the SQL pass.
            if (node.Object is not null)
                visitor.Visit(node.Object);

            for (var (i, cnt) = (0, node.Arguments.Count); i < cnt; i++)
                visitor.Visit(node.Arguments[i]);

            return true;
        }

        visitor.NeedAliasForColumn = true;
        BeginAttributedCall(visitor, node.Method, attribute);

        var first = true;

        if (node.Object is not null)
        {
            visitor.Builder!.Append(visitor.VisitToString(node.Object));
            first = false;
        }

        for (var (i, cnt) = (0, node.Arguments.Count); i < cnt; i++)
        {
            if (!first) visitor.Builder!.Append(", ");
            visitor.Builder!.Append(visitor.VisitToString(node.Arguments[i]));
            first = false;
        }

        visitor.Builder!.Append(')');
        return true;
    }

    internal static void BeginAttributedCall(BaseExpressionVisitor visitor, MethodInfo method, SqlFunctionAttribute attribute)
    {
        var name = string.IsNullOrEmpty(attribute.Name) ? method.Name : attribute.Name;
        visitor.Builder!.Append(visitor.Dialect.MakeFunction(name, attribute.Schema)).Append('(');
    }

    internal static bool CanDispatchDecodedAttribute(MethodInfo method)
        => method.IsStatic && method.DeclaringType != typeof(CommonFunctions)
            && ResolveSpatialMethod(method) is null;

    /// <summary>
    /// Translates <c>SqlFunctions.Sql.collate(value, collation)</c> into <c>value COLLATE collation</c>.
    /// The collation name must be a compile-time constant; a provider without a per-expression
    /// <c>COLLATE</c> clause (ClickHouse) rejects the call.
    /// </summary>
    private static bool TryTranslateCollateFunction(BaseExpressionVisitor visitor, MethodCallExpression node)
    {
        var args = node.Arguments;
        if (args.Count != 2)
            return false;

        if (!SqlLiteral.TryGetConstantString(args[1], out var collation))
            throw new NotSupportedException("The SqlFunctions.Sql.collate collation name must be a constant string.");

        if (!visitor.Dialect.SupportsCollation)
            throw new NotSupportedException("Per-expression collation (SqlFunctions.Sql.collate) is not supported by this provider.");

        if (visitor.IsParamMode)
        {
            visitor.Visit(args[0]);
            return true;
        }

        visitor.NeedAliasForColumn = true;
        visitor.Builder!.Append(visitor.Dialect.MakeCollate(visitor.VisitToStringSuppressingColumnCollation(args[0]), collation, visitor.KeywordCase));
        return true;
    }

    private static bool TryTranslateLikeFunction(BaseExpressionVisitor visitor, MethodCallExpression node)
    {
        var args = node.Arguments;
        if (args.Count is < 2 or > 3)
            return false;

        if (visitor.IsParamMode)
        {
            for (var i = 0; i < args.Count; i++) visitor.Visit(args[i]);
            return true;
        }

        visitor.NeedAliasForColumn = true;
        var value = visitor.VisitToString(args[0]);
        var pattern = visitor.VisitToString(args[1]);

        var escapeClause = string.Empty;
        if (args.Count == 3)
        {
            if (!SqlLiteral.TryGetConstantString(args[2], out var escapeChar))
                throw new NotSupportedException("The SqlFunctions.Sql.like escape character must be a constant string or char.");

            escapeClause = visitor.Dialect.MakeLikeEscape(escapeChar, visitor.KeywordCase);
        }

        visitor.Builder!.Append(visitor.Dialect.MakeBooleanPredicate($"{value} {visitor.Kw("like")} {pattern}{escapeClause}", visitor.IsPredicateContext));
        return true;
    }

    /// <summary>
    /// Emits <c>string.Concat</c> through the dialect concatenation hook. A concatenation is a
    /// computed column, so when it is selected it must be aliased, allowing an outer query to
    /// reference it instead of re-expanding (and losing) the inputs.
    /// </summary>
    internal static void EmitStringConcat(BaseExpressionVisitor visitor, MethodCallExpression node)
    {
        visitor.NeedAliasForColumn = true;

        var args = node.Arguments;

        if (visitor.IsParamMode)
        {
            for (var (i, cnt) = (0, args.Count); i < cnt; i++)
                visitor.Visit(args[i]);

            return;
        }

        var parts = new string[args.Count];
        for (var (i, cnt) = (0, args.Count); i < cnt; i++)
            parts[i] = visitor.VisitToString(args[i]);

        visitor.Builder!.Append(RenderConcat(visitor, parts));
    }

    internal static string RenderConcat(BaseExpressionVisitor visitor, string[] parts)
        => "(" + visitor.Dialect.MakeConcat(parts) + ")";
}

[AttributeUsage(AttributeTargets.Method)]
internal sealed class SqlServerSpatialMethodAttribute(string name) : Attribute
{
    internal string Name { get; } = name;
}
