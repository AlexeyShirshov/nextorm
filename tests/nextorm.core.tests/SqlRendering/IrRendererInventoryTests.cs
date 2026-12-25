using System.Linq.Expressions;
using System.Reflection;
using FluentAssertions;

namespace NextORM.Core.Tests;

/// <summary>
/// Phase 4b.0 inventory: the single IR must parse every expression form the SQL renderer accepts
/// today. The reflection guards fail when the renderer gains a visitor override or a method/member
/// translator without an inventory entry, so the inventory cannot silently fall behind the renderer.
/// </summary>
public sealed class IrRendererInventoryTests
{
    // The renderer's expression dispatch. A form listed as rejected is rejected by the renderer today;
    // the IR still parses it (the writer is a general expression AST), but it is not a render capability.
    private static readonly Dictionary<string, string> ExpressionForms = new()
    {
        ["VisitBinary"] = "binary arithmetic/comparison/logical/coalesce",
        ["VisitConditional"] = "CASE",
        ["VisitConstant"] = "literal or folded parameter",
        ["VisitIndex"] = "captured dictionary/list/array lookup",
        ["VisitInvocation"] = "rejected by the renderer: captured delegate invocation has no SQL form",
        ["VisitLambda"] = "body-only projection or condition",
        ["VisitMember"] = "column, navigation or captured member",
        ["VisitMethodCall"] = "method-call translator chain",
        ["VisitNew"] = "tuple, new string or folded value-type constructor",
        ["VisitParameter"] = "source or column parameter",
        ["VisitSwitch"] = "CASE",
        ["VisitTypeBinary"] = "rejected by the renderer: no SQL form",
        ["VisitUnary"] = "convert, not or negate",
    };

    // Entry points of the method-call translator chain. The chain order is the order in
    // BaseExpressionVisitor.VisitMethodCall; the inventory lists the types, not the order.
    private static readonly HashSet<Type> MethodCallTranslators = new()
    {
        typeof(TupleSqlTranslator),
        typeof(NormSqlTranslator),
        typeof(ScalarFunctionTranslator),
        typeof(WindowFunctionTranslator),
        typeof(InValuesTranslator),
        typeof(DynamicColumnsStoreTranslator),
        typeof(DictionaryLookupTranslator),
        typeof(DictionarySqlTranslator),
        typeof(JsonSqlTranslator),
        typeof(JsonExtractSqlTranslator),
        typeof(TextJsonSqlTranslator),
        typeof(XmlSqlTranslator),
        typeof(ArraySqlTranslator),
        typeof(RegexSqlTranslator),
        typeof(NullSafeComparisonTranslator),
        typeof(SessionInfoFunctionTranslator),
        typeof(UuidFunctionTranslator),
        typeof(ExtendedScalarFunctionTranslator),
        typeof(DateConversionSqlTranslator),
        typeof(DateTimeFunctionTranslator),
        typeof(StringFunctionTranslator),
        typeof(StringFormatTranslator),
        typeof(MathFunctionTranslator),
        typeof(BuiltinFunctionTranslator),
        typeof(CrossProviderScalarTranslator),
        typeof(PortableBinaryFunctionTranslator),
        typeof(SqliteFunctionTranslator),
        typeof(SqlServerScalarFunctionTranslator),
        typeof(MySqlFunctionTranslator),
        typeof(ClickHouseNativeFunctionTranslator),
        typeof(PostgresRangeSqlTranslator),
        typeof(RangeColumnsSqlTranslator),
        typeof(AdvancedAggregateTranslator),
    };

    // Entry points of the member/index translator chain.
    private static readonly HashSet<Type> MemberTranslators = new()
    {
        typeof(MemberTranslator),
        typeof(TupleSqlTranslator),
        typeof(DynamicColumnsStoreTranslator),
        typeof(QueryFilterContextAccessor),
    };

    [Fact]
    public void ExpressionVisitorOverrides_ShouldBeInventoried()
    {
        var overrides = typeof(BaseExpressionVisitor)
            .GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
            .Where(method => method.Name.StartsWith("Visit", StringComparison.Ordinal)
                && method.GetBaseDefinition().DeclaringType == typeof(ExpressionVisitor))
            .Select(method => method.Name)
            .Distinct()
            .ToArray();

        overrides.Should().NotBeEmpty();
        foreach (var name in overrides)
        {
            ExpressionForms.Should().ContainKey(name,
                "renderer override {0} must be listed in the IR expression inventory", name);
        }
    }

    [Fact]
    public void MethodCallTranslators_ShouldBeInventoried()
    {
        var discovered = typeof(BaseExpressionVisitor).Assembly.GetTypes()
            .SelectMany(type => type.GetMethods(
                BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            .Where(method => !method.IsPrivate
                && method.Name.StartsWith("TryTranslate", StringComparison.Ordinal)
                && method.ReturnType == typeof(bool)
                && method.GetParameters() is [var visitor, var node]
                && visitor.ParameterType == typeof(BaseExpressionVisitor)
                && node.ParameterType == typeof(MethodCallExpression))
            .Select(method => method.DeclaringType!)
            .Distinct()
            .ToArray();

        discovered.Should().NotBeEmpty();
        foreach (var type in discovered)
        {
            MethodCallTranslators.Should().Contain(type,
                "method-call translator {0} must be listed in the IR inventory", type.FullName);
        }
    }

    [Fact]
    public void MemberTranslators_ShouldBeInventoried()
    {
        var discovered = typeof(BaseExpressionVisitor).Assembly.GetTypes()
            .SelectMany(type => type.GetMethods(
                BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            .Where(method => !method.IsPrivate
                && method.Name.StartsWith("TryTranslate", StringComparison.Ordinal)
                && method.ReturnType == typeof(bool)
                && method.GetParameters() is [var visitor, var node]
                && visitor.ParameterType == typeof(BaseExpressionVisitor)
                && node.ParameterType == typeof(MemberExpression))
            .Select(method => method.DeclaringType!)
            .Distinct()
            .ToArray();

        discovered.Should().NotBeEmpty();
        foreach (var type in discovered)
        {
            MemberTranslators.Should().Contain(type,
                "member translator {0} must be listed in the IR inventory", type.FullName);
        }
    }

    [Fact]
    public void IrWriter_ShouldEncodeEverySupportedExpressionNodeKind()
    {
        var samples = new (string Name, Expression Node)[]
        {
            ("VisitConstant", Expression.Constant(42)),
            ("VisitParameter", Expression.Parameter(typeof(int), "p")),
            ("VisitBinary",
                Expression.Add(Expression.Constant(1), Expression.Constant(2))),
            ("VisitUnary", Expression.Negate(Expression.Constant(1))),
            ("VisitConditional",
                Expression.Condition(Expression.Constant(true), Expression.Constant(1), Expression.Constant(2))),
            ("VisitSwitch",
                Expression.Switch(
                    Expression.Constant(1),
                    Expression.Constant(0),
                    Expression.SwitchCase(Expression.Constant(10), Expression.Constant(1)))),
            ("VisitNew",
                Expression.New(
                    typeof(DateTime).GetConstructor(new[] { typeof(int), typeof(int), typeof(int) })!,
                    Expression.Constant(2024),
                    Expression.Constant(1),
                    Expression.Constant(1))),
            ("VisitIndex",
                Expression.ArrayAccess(Expression.Constant(new[] { 1 }), Expression.Constant(0))),
            ("VisitMember",
                Expression.Property(Expression.Constant(new Holder()), nameof(Holder.Value))),
            ("VisitMethodCall",
                Expression.Call(
                    Expression.Constant("x"),
                    typeof(string).GetMethod(nameof(string.ToUpper), Type.EmptyTypes)!)),
            ("VisitLambda", Lambda()),
        };

        foreach (var (name, node) in samples)
        {
            var writer = ShapeTokenWriter.CreatePackedBuild();
            writer.WriteExpressionRoot(node).Should().BeTrue("{0} must be representable in the IR", name);
            writer.ToPacked().Count.Should().BeGreaterThan(0, "{0} must emit IR tokens", name);
        }
    }

    [Fact]
    public void IrWriter_ShouldEncodeNonImmutableConstantsStructurally()
    {
        var equal = WritePacked(Expression.Constant(new[] { 1, 2, 3 }));
        var equalAgain = WritePacked(Expression.Constant(new[] { 1, 2, 3 }));
        var different = WritePacked(Expression.Constant(new[] { 1, 2, 4 }));

        equal.Matches(equalAgain).Should().BeTrue(
            "arrays keep the legacy structural constant equality");
        equal.Matches(different).Should().BeFalse();

        static PackedShapeTokens WritePacked(Expression node)
        {
            var writer = ShapeTokenWriter.CreatePackedBuild();
            writer.WriteExpressionRoot(node).Should().BeTrue();
            writer.ScanFlags.Should().NotHaveFlag(RawScanFlags.UnsupportedConstant,
                "the prepared IR no longer gates a non-immutable constant");
            return writer.ToPacked();
        }
    }

    private static Expression Lambda()
    {
        var parameter = Expression.Parameter(typeof(int), "x");
        return Expression.Lambda<Func<int, int>>(Expression.Add(parameter, Expression.Constant(1)), parameter);
    }

    private sealed class Holder
    {
        public int Value { get; set; }
    }
}
