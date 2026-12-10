using System.Linq.Expressions;
using FluentAssertions;

namespace NextORM.Core.Tests;

/// <summary>
/// Phase-2b expression-token differential: <see cref="ShapeTokenWriter"/> must make exactly the same
/// equality decision as <see cref="ExpressionPlanEqualityComparer"/> for every node kind the raw
/// descriptor can carry. The comparer is the oracle until the token stream replaces it.
/// </summary>
public class RawShapeTokenTests
{
    private sealed class TokenEntity
    {
        public int Id { get; set; }
        public long Value { get; set; }
        public string? Name { get; set; }
        public List<int> Items { get; } = [];
    }

    private sealed class TokenProbe
    {
        public int Id { get; set; }
        public string? Name { get; set; }
    }

    [Fact]
    public void SameLambdaBuiltTwice_ShouldMatch()
    {
        Expression<Func<TokenEntity, bool>> left = x => x.Id > 10;
        Expression<Func<TokenEntity, bool>> right = x => x.Id > 10;

        AssertAgrees(left, right);
    }

    [Fact]
    public void DifferentLiteral_ShouldNotMatch()
    {
        Expression<Func<TokenEntity, bool>> left = x => x.Id > 10;
        Expression<Func<TokenEntity, bool>> right = x => x.Id > 11;

        AssertAgrees(left, right);
    }

    [Fact]
    public void DifferentMember_ShouldNotMatch()
    {
        Expression<Func<TokenEntity, bool>> left = x => x.Id > 10;
        Expression<Func<TokenEntity, bool>> right = x => x.Value > 10;

        AssertAgrees(left, right);
    }

    [Fact]
    public void DifferentMethod_ShouldNotMatch()
    {
        Expression<Func<TokenEntity, int>> left = x => Math.Abs(x.Id);
        Expression<Func<TokenEntity, int>> right = x => Math.Sign(x.Id);

        AssertAgrees(left, right);
    }

    [Fact]
    public void SameDisplayClassType_WithDifferentValues_ShouldMatch()
    {
        // The comparer ignores the captured value; the raw descriptor verifies the closure instance
        // separately, so the token stream must also see one owner type.
        AssertAgrees(Captured(1), Captured(2));
    }

    [Fact]
    public void DifferentConstantOwners_ShouldFollowTheComparer()
    {
        var first = new TokenProbe { Id = 1 };
        var second = new TokenProbe { Id = 1 };
        var left = (Expression<Func<int>>)(() => first.Id);
        var right = (Expression<Func<int>>)(() => second.Id);

        AssertAgrees(left, right);
    }

    [Fact]
    public void StructurallyEqualConstantArrays_ShouldMatch()
    {
        var leftValues = new[] { 1, 3, 10 };
        var rightValues = new[] { 1, 3, 10 };

        Expression<Func<TokenEntity, bool>> left = x => leftValues.Contains(x.Id);
        Expression<Func<TokenEntity, bool>> right = x => rightValues.Contains(x.Id);

        AssertAgrees(left, right);
    }

    [Fact]
    public void DifferentConstantArrays_ShouldNotMatch()
    {
        var leftValues = new[] { 1, 3, 10 };
        var rightValues = new[] { 1, 4, 10 };

        Expression<Func<TokenEntity, bool>> left = x => leftValues.Contains(x.Id);
        Expression<Func<TokenEntity, bool>> right = x => rightValues.Contains(x.Id);

        AssertAgrees(left, right);
    }

    [Fact]
    public void Conditional_ShouldMatchAndDistinguishBranches()
    {
        Expression<Func<TokenEntity, int>> left = x => x.Id > 0 ? x.Id : 0;
        Expression<Func<TokenEntity, int>> same = x => x.Id > 0 ? x.Id : 0;
        Expression<Func<TokenEntity, int>> other = x => x.Id > 0 ? x.Id : 1;

        AssertAgrees(left, same);
        AssertAgrees(left, other);
    }

    [Fact]
    public void ConversionsAndTypeTests_ShouldMatch()
    {
        Expression<Func<TokenEntity, long>> left = x => (long)x.Id;
        Expression<Func<TokenEntity, long>> same = x => (long)x.Id;
        AssertAgrees(left, same);

        Expression<Func<object, bool>> typeTest = x => x is TokenEntity;
        Expression<Func<object, bool>> sameTypeTest = x => x is TokenEntity;
        AssertAgrees(typeTest, sameTypeTest);
    }

    [Fact]
    public void MemberInitAndAnonymousProjection_ShouldDistinguishMembers()
    {
        Expression<Func<TokenEntity, TokenProbe>> left = x => new TokenProbe { Id = x.Id };
        Expression<Func<TokenEntity, TokenProbe>> same = x => new TokenProbe { Id = x.Id };
        Expression<Func<TokenEntity, TokenProbe>> other = x => new TokenProbe { Name = x.Name };

        AssertAgrees(left, same);
        AssertAgrees(left, other);
    }

    [Fact]
    public void AnonymousProjection_ShouldMatch()
    {
        Expression<Func<TokenEntity, object>> left = x => new { x.Id };
        Expression<Func<TokenEntity, object>> same = x => new { x.Id };

        AssertAgrees(left, same);
    }

    [Fact]
    public void MethodCallAndNewArray_ShouldMatch()
    {
        Expression<Func<TokenEntity, int[]>> left = x => new[] { x.Id, x.Id + 1 };
        Expression<Func<TokenEntity, int[]>> same = x => new[] { x.Id, x.Id + 1 };
        Expression<Func<TokenEntity, int[]>> other = x => new[] { x.Id };

        AssertAgrees(left, same);
        AssertAgrees(left, other);
    }

    [Fact]
    public void IndexAndInvocation_ShouldMatch()
    {
        var items = new[] { 1, 2, 3 };
        Expression<Func<TokenEntity, int>> index = x => items[x.Id];
        Expression<Func<TokenEntity, int>> sameIndex = x => items[x.Id];
        AssertAgrees(index, sameIndex);

        var parameter = Expression.Parameter(typeof(int), "value");
        var increment = Expression.Lambda<Func<int, int>>(Expression.Add(parameter, Expression.Constant(1)), parameter);
        var invocation = Expression.Invoke(increment, Expression.Constant(1));
        var sameInvocation = Expression.Invoke(increment, Expression.Constant(1));
        AssertAgrees(invocation, sameInvocation);
    }

    [Fact]
    public void BlockSwitchAndTry_ShouldMatch()
    {
        var parameter = Expression.Parameter(typeof(int), "value");
        var block = Expression.Block([parameter], parameter);
        AssertAgrees(block, Expression.Block([Expression.Parameter(typeof(int), "other")], Expression.Parameter(typeof(int), "other")));

        var @switch = Expression.Switch(
            Expression.Constant(1),
            Expression.Constant(0),
            Expression.SwitchCase(Expression.Constant(10), Expression.Constant(1)));
        var sameSwitch = Expression.Switch(
            Expression.Constant(1),
            Expression.Constant(0),
            Expression.SwitchCase(Expression.Constant(10), Expression.Constant(1)));
        AssertAgrees(@switch, sameSwitch);

        var @try = Expression.TryCatch(
            Expression.Constant(1),
            Expression.Catch(typeof(InvalidOperationException), Expression.Constant(2)));
        var sameTry = Expression.TryCatch(
            Expression.Constant(1),
            Expression.Catch(typeof(InvalidOperationException), Expression.Constant(2)));
        AssertAgrees(@try, sameTry);
    }

    [Fact]
    public void ListInit_ShouldMatch()
    {
        var add = typeof(List<int>).GetMethod(nameof(List<int>.Add))!;
        var left = Expression.ListInit(
            Expression.New(typeof(List<int>)),
            Expression.ElementInit(add, Expression.Constant(1)));
        var right = Expression.ListInit(
            Expression.New(typeof(List<int>)),
            Expression.ElementInit(add, Expression.Constant(1)));

        AssertAgrees(left, right);
    }

    [Fact]
    public void NestedLambdaReusingAnOuterParameter_ShouldFailClosed()
    {
        // ExpressionPlanEqualityComparer rejects a nested lambda that reuses an outer ParameterExpression
        // instance; no other tree can equal it, so the raw stream captures nothing.
        var parameter = Expression.Parameter(typeof(int), "shared");
        var inner = Expression.Lambda<Func<int, int>>(parameter, parameter);
        var outer = Expression.Lambda<Func<int, Func<int, int>>>(inner, parameter);

        var writer = ShapeTokenWriter.CreateBuild();
        writer.WriteExpression(outer).Should().BeFalse(
            "a duplicate bound parameter has no reusable canonical form");
    }

    private static Expression<Func<TokenEntity, bool>> Captured(int floor)
        => x => x.Id > floor;

    private static void AssertAgrees(Expression left, Expression right)
    {
        var expected = ExpressionPlanEqualityComparer.AreEqual(left, right);
        var leftTokens = Write(left);
        var rightTokens = Write(right);

        leftTokens.AsSpan().SequenceEqual(rightTokens).Should().Be(expected,
            "the canonical token stream must make the same decision as ExpressionPlanEqualityComparer");
    }

    private static RawShapeToken[] Write(Expression expression)
    {
        var writer = ShapeTokenWriter.CreateBuild();
        writer.WriteExpression(expression).Should().BeTrue("the expression must be representable");
        return writer.ToArray();
    }
}
