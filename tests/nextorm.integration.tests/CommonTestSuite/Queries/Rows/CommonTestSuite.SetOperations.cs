using System.Linq.Expressions;
using FluentAssertions;

namespace NextORM.Integration.Tests;

public abstract partial class CommonTestSuite
{
    [Fact]
    public void Union_Selector_ShouldDeduplicateToTen()
    {
        var cmd = _sut.SimpleEntity.Select(it => it.Id)
            .Union<IComplexEntity>(it => (int)it.Id);

        _sut.From(cmd).Count().Should().Be(10);
    }

    [Fact]
    public void UnionAll_Selector_ShouldKeepThirteen()
    {
        var cmd = _sut.SimpleEntity.Select(it => it.Id)
            .UnionAll<IComplexEntity>(it => (int)it.Id);

        _sut.From(cmd).Count().Should().Be(13);
    }

    [Fact]
    public void Intersect_ShouldReturnOnlyCommonRows()
    {
        // simple_entity ids are 1..10, complex_entity ids are 1..3, so only 1, 2 and 3 are common.
        var cmd = _sut.SimpleEntity.Select(it => it.Id)
            .Intersect(_sut.ComplexEntity.Select(it => (int)it.Id));

        _sut.From(cmd).Count().Should().Be(3);
    }

    [Fact]
    public void Except_ShouldReturnOnlyLeftRows()
    {
        // The left side is 1..10; removing the right side leaves 4..10.
        var cmd = _sut.SimpleEntity.Select(it => it.Id)
            .Except(_sut.ComplexEntity.Select(it => (int)it.Id));

        _sut.From(cmd).Count().Should().Be(7);
    }

    [Fact]
    public void CachedPreparation_SetOperations_AlternateFreshOperands()
    {
        for (var i = 0; i < 3; i++)
        {
            var intersect = _sut.SimpleEntity.Select(it => it.Id)
                .Intersect(_sut.ComplexEntity.Select(it => (int)it.Id));
            intersect.ToList().Should().BeEquivalentTo(new[] { 1, 2, 3 });

            var except = _sut.SimpleEntity.Select(it => it.Id)
                .Except(_sut.ComplexEntity.Select(it => (int)it.Id));
            except.ToList().Should().BeEquivalentTo(new[] { 4, 5, 6, 7, 8, 9, 10 });
            if (i == 1)
            {
                // Reusing the same outer command must also work after a fresh-command hit.
                intersect.ToList().Should().BeEquivalentTo(new[] { 1, 2, 3 });
                except.ToList().Should().BeEquivalentTo(new[] { 4, 5, 6, 7, 8, 9, 10 });
            }
        }

        var filtered = _sut.SimpleEntity.Select(it => it.Id)
            .Intersect(_sut.ComplexEntity.Where(it => it.Id <= 2).Select(it => (int)it.Id));
        filtered.ToList().Should().BeEquivalentTo(new[] { 1, 2 });
    }

    [Fact]
    public void SetOperations_WhenChained_ShouldApplyLeftToRight()
    {
        // (simple EXCEPT complex) INTERSECT simple = {4..10} INTERSECT {1..10} = {4..10}.
        var cmd = _sut.SimpleEntity.Select(it => it.Id)
            .Except(_sut.ComplexEntity.Select(it => (int)it.Id))
            .Intersect(_sut.SimpleEntity.Select(it => it.Id));

        _sut.From(cmd).Count().Should().Be(7);
    }

    [Fact]
    public void SetOperations_SelectorChain_ShouldMatchExplicitForm()
    {
        // Parity check (AC2-5/AC2-6): the selector-overload chain must produce the same result as the
        // identical chain written in the explicit form on the same provider. The expected row count is
        // NOT hardcoded, because unparenthesized SQL set operations are not uniformly left-associative
        // across providers (INTERSECT binds tighter than UNION/EXCEPT on PostgreSQL/SQL Server/MySQL),
        // so a fixed number would only be valid for a subset of providers. Parity with the explicit
        // form is the contract; the provider's own SQL precedence applies to both identically.
        var selectorCmd = _sut.SimpleEntity.Select(it => it.Id)
            .Except<IComplexEntity>(it => (int)it.Id)
            .Union<IComplexEntity>(it => (int)it.Id)
            .Intersect<IComplexEntity>(it => (int)it.Id);

        var explicitCmd = _sut.SimpleEntity.Select(it => it.Id)
            .Except(_sut.ComplexEntity.Select(it => (int)it.Id))
            .Union(_sut.ComplexEntity.Select(it => (int)it.Id))
            .Intersect(_sut.ComplexEntity.Select(it => (int)it.Id));

        _sut.From(selectorCmd).Count().Should().Be(_sut.From(explicitCmd).Count());
    }

    [Fact]
    public void IntersectAll_WhenSupported_ShouldReturnCommonRows()
    {
        Assert.SkipUnless(Provider.SupportsIntersectExceptAll,
            "This provider does not support INTERSECT ALL.");

        var cmd = _sut.SimpleEntity.Select(it => it.Id)
            .IntersectAll(_sut.ComplexEntity.Select(it => (int)it.Id));

        _sut.From(cmd).Count().Should().Be(3);
    }

    [Fact]
    public void ExceptAll_WhenSupported_ShouldReturnOnlyLeftRows()
    {
        Assert.SkipUnless(Provider.SupportsIntersectExceptAll,
            "This provider does not support EXCEPT ALL.");

        var cmd = _sut.SimpleEntity.Select(it => it.Id)
            .ExceptAll(_sut.ComplexEntity.Select(it => (int)it.Id));

        _sut.From(cmd).Count().Should().Be(7);
    }

    [Fact]
    public void IntersectAll_WhenUnsupported_ShouldThrow()
    {
        Assert.SkipUnless(!Provider.SupportsIntersectExceptAll,
            "This provider supports INTERSECT ALL.");

        var cmd = _sut.SimpleEntity.Select(it => it.Id)
            .IntersectAll(_sut.ComplexEntity.Select(it => (int)it.Id));

        var act = () => _sut.From(cmd).Count();

        act.Should().Throw<NotSupportedException>();
    }

    [Fact]
    public void ExceptAll_WhenUnsupported_ShouldThrow()
    {
        Assert.SkipUnless(!Provider.SupportsIntersectExceptAll,
            "This provider supports EXCEPT ALL.");

        var cmd = _sut.SimpleEntity.Select(it => it.Id)
            .ExceptAll(_sut.ComplexEntity.Select(it => (int)it.Id));

        var act = () => _sut.From(cmd).Count();

        act.Should().Throw<NotSupportedException>();
    }

    [Fact]
    public void SetOperations_Selector_ShapeMismatch_FailsAtExecution()
    {
        // O-AC6 Branch A: the left operand projects one column (partial MemberInit) and the right
        // operand projects two columns (fuller MemberInit) for the same TResult. The selector overload
        // must behave exactly like the explicit form: preparation succeeds (no column-count validation
        // in QueryPreparer) and the database rejects the mismatched UNION at execution, so the stage
        // and the exception are identical on both forms on every provider. That parity is the
        // criterion; SQLite additionally pins the shared outcome to its execution exception.
        var left = _sut.ComplexEntity.Select(x => new SetOpShapeDto { Id = (int)x.Id });
        Expression<Func<IComplexEntity, SetOpShapeDto>> selector =
            it => new SetOpShapeDto { Id = (int)it.Id, Name = it.String };

        var selectorCmd = left.Union(selector);
        var explicitCmd = left.Union(_sut.ComplexEntity.Select(selector));

        // Preparation succeeds on both forms: the shape mismatch survives preparation.
        selectorCmd.PrepareCommand(false, CancellationToken.None);
        explicitCmd.PrepareCommand(false, CancellationToken.None);

        var selectorOutcome = CaptureSetOpOutcome(() => _sut.From(selectorCmd).Count());
        var explicitOutcome = CaptureSetOpOutcome(() => _sut.From(explicitCmd).Count());

        // Parity invariant: the same rows on success, otherwise the same exception type and message.
        explicitOutcome.Rows.Should().Be(selectorOutcome.Rows);
        explicitOutcome.ExceptionType.Should().Be(selectorOutcome.ExceptionType);
        explicitOutcome.ExceptionMessage.Should().Be(selectorOutcome.ExceptionMessage);

        // On SQLite the shared outcome is pinned to the database rejecting the UNION at execution.
        if (Provider.Name == "sqlite")
        {
            selectorOutcome.ExceptionType.Should()
                .Be(typeof(Microsoft.Data.Sqlite.SqliteException).FullName,
                    "the mismatched UNION must fail at execution, where the driver surfaces it");
        }

        static SetOpOutcome CaptureSetOpOutcome(Func<int> act)
        {
            try
            {
                return new SetOpOutcome(act(), null, null);
            }
            catch (Exception ex)
            {
                return new SetOpOutcome(null, ex.GetType().FullName, ex.Message);
            }
        }
    }

    [Fact]
    public void UnionBy_DuplicateAndNullKeys_ShouldDeduplicateByKey()
    {
        // complex_entity keys (nullableint) are null, 1, 1 for ids 1, 2, 3: UnionBy collapses the
        // duplicate key 1 and keeps the null key as its own key.
        var cmd = _sut.ComplexEntity.UnionBy(_sut.ComplexEntity.Where(it => it.Id >= 2), it => it.Int);

        var rows = _sut.From(cmd).ToList();

        rows.Should().HaveCount(2);
        rows.Select(it => it.Int).Should().BeEquivalentTo(new int?[] { null, 1 });
        // First occurrence wins on every provider: id 2 (not id 3) represents key 1, with its
        // own payload ('xxx'), not id 3's null String.
        rows.Select(it => it.Id).Should().BeEquivalentTo(new long[] { 1, 2 });
        rows.Single(it => it.Int == 1).String.Should().Be("xxx", "the left/first occurrence of key 1 retains its payload");
        rows.Single(it => it.Int is null).String.Should().Be("dadfasd");
    }

    [Fact]
    public void IntersectBy_NullKey_ShouldMatchNullKey()
    {
        // The right keys are { null } (id 1); only the null-keyed left row survives.
        var cmd = _sut.ComplexEntity.IntersectBy(_sut.ComplexEntity.Where(it => it.Id == 1), it => it.Int);

        var rows = _sut.From(cmd).ToList();

        rows.Should().ContainSingle().Which.Id.Should().Be(1);
    }

    [Fact]
    public void IntersectBy_DuplicateKey_ShouldKeepOneRowPerKey()
    {
        // The right keys are { 1 } (id 2); two left rows carry key 1, exactly one survives.
        var cmd = _sut.ComplexEntity.IntersectBy(_sut.ComplexEntity.Where(it => it.Id == 2), it => it.Int);

        var rows = _sut.From(cmd).ToList();

        rows.Should().ContainSingle();
        rows[0].Int.Should().Be(1);
        rows[0].Id.Should().Be(2, "the first occurrence of key 1 is id 2");
        rows[0].String.Should().Be("xxx", "the retained row is id 2 with its own payload");
    }

    [Fact]
    public void ExceptBy_ShouldExcludeMatchingKeysIncludingNull()
    {
        // The right keys are { 1, 1 }; the null-keyed row (id 1) is the only survivor.
        var cmd = _sut.ComplexEntity.ExceptBy(_sut.ComplexEntity.Where(it => it.Id >= 2), it => it.Int);

        var rows = _sut.From(cmd).ToList();

        rows.Should().ContainSingle().Which.Id.Should().Be(1);
        rows[0].Int.Should().BeNull();
    }

    [Fact]
    public void UnionBy_AfterWholeElementExcept_ShouldComposeAndOrder()
    {
        // (simple EXCEPT complex) = {4..10}; UnionBy over all simple ids by identity key = {1..10}.
        var cmd = _sut.SimpleEntity.Select(it => it.Id)
            .Except(_sut.ComplexEntity.Select(it => (int)it.Id))
            .UnionBy(_sut.SimpleEntity.Select(it => it.Id), it => it);

        _sut.From(cmd).OrderBy(it => it).ToList()
            .Should().Equal(1, 2, 3, 4, 5, 6, 7, 8, 9, 10);
    }

    [Fact]
    public void UnionBy_ThenSelectProjection_ShouldCompose()
    {
        var cmd = _sut.ComplexEntity.UnionBy(_sut.ComplexEntity.Where(it => it.Id >= 2), it => it.Int);

        var ids = _sut.From(_sut.From(cmd).Select(it => (int)it.Id)).ToList();

        ids.Should().HaveCount(2);
        ids.Should().BeEquivalentTo(new[] { 1, 2 });
    }

    // Corrective attempt 3 (recheck4 oracle strengthening): equal keys with different payloads
    // on the two sides — the left payload must win (id 2 'xxx', not id 3 null String).
    [Fact]
    public void UnionBy_LeftPayloadWinsOnEqualKeyWithDifferentPayload()
    {
        var cmd = _sut.ComplexEntity.Where(it => it.Id == 2)
            .UnionBy(_sut.ComplexEntity.Where(it => it.Id == 3), it => it.Int);

        var rows = _sut.From(cmd).ToList();

        rows.Should().ContainSingle();
        rows[0].Id.Should().Be(2);
        rows[0].String.Should().Be("xxx", "the left occurrence owns key 1, so its payload is retained");
    }

    // (ids INTERSECT {5..10}) UnionBy {1,2} = {1,2,5..10}; dropping the INTERSECT would
    // wrongly yield {1..10} (ids 3,4 present), dropping the UnionBy would lose {1,2}.
    [Fact]
    public void UnionBy_AfterWholeIntersect_ShouldComposeDiscriminating()
    {
        var cmd = _sut.SimpleEntity.Select(it => it.Id)
            .Intersect(_sut.SimpleEntity.Where(it => it.Id >= 5).Select(it => it.Id))
            .UnionBy(_sut.SimpleEntity.Where(it => it.Id <= 2).Select(it => it.Id), it => it);

        _sut.From(cmd).OrderBy(it => it).ToList()
            .Should().Equal(1, 2, 5, 6, 7, 8, 9, 10);
    }

    // ({1,2} UNION ALL {9,10}) UnionBy {3} = {1,2,3,9,10}; dropping the UNION ALL would lose {9,10}.
    [Fact]
    public void UnionBy_AfterWholeUnionAll_ShouldComposeDiscriminating()
    {
        var cmd = _sut.SimpleEntity.Where(it => it.Id <= 2).Select(it => it.Id)
            .UnionAll(_sut.SimpleEntity.Where(it => it.Id >= 9).Select(it => it.Id))
            .UnionBy(_sut.SimpleEntity.Where(it => it.Id == 3).Select(it => it.Id), it => it);

        _sut.From(cmd).OrderBy(it => it).ToList()
            .Should().Equal(1, 2, 3, 9, 10);
    }

    // ({1,2} UNION {9}) UnionBy {3} = {1,2,3,9}; dropping the UNION would lose {9}.
    [Fact]
    public void UnionBy_AfterWholeUnion_ShouldComposeDiscriminating()
    {
        var cmd = _sut.SimpleEntity.Where(it => it.Id <= 2).Select(it => it.Id)
            .Union(_sut.SimpleEntity.Where(it => it.Id == 9).Select(it => it.Id))
            .UnionBy(_sut.SimpleEntity.Where(it => it.Id == 3).Select(it => it.Id), it => it);

        _sut.From(cmd).OrderBy(it => it).ToList()
            .Should().Equal(1, 2, 3, 9);
    }

    // (ids EXCEPT {1..8}) UnionBy {1} = {1,9,10}; dropping the EXCEPT would yield {1..10}.
    [Fact]
    public void UnionBy_AfterWholeExcept_ShouldComposeDiscriminating()
    {
        var cmd = _sut.SimpleEntity.Select(it => it.Id)
            .Except(_sut.SimpleEntity.Where(it => it.Id <= 8).Select(it => it.Id))
            .UnionBy(_sut.SimpleEntity.Where(it => it.Id == 1).Select(it => it.Id), it => it);

        _sut.From(cmd).OrderBy(it => it).ToList()
            .Should().Equal(1, 9, 10);
    }

    // (ids INTERSECT {5..10}) ExceptBy {6} = {5,7,8,9,10}; dropping the INTERSECT would
    // wrongly retain {1,2,3,4}.
    [Fact]
    public void ExceptBy_AfterWholeIntersect_ShouldComposeDiscriminating()
    {
        var cmd = _sut.SimpleEntity.Select(it => it.Id)
            .Intersect(_sut.SimpleEntity.Where(it => it.Id >= 5).Select(it => it.Id))
            .ExceptBy(_sut.SimpleEntity.Where(it => it.Id == 6).Select(it => it.Id), it => it);

        _sut.From(cmd).OrderBy(it => it).ToList()
            .Should().Equal(5, 7, 8, 9, 10);
    }

    // The supported From(...)-wrapped route: Where after the keyed operation must filter
    // (dropping it would return both keyed rows), and the exact ordered result is asserted.
    [Fact]
    public void UnionBy_ThenWrappedWhere_ShouldComposeDiscriminating()
    {
        var cmd = _sut.ComplexEntity.UnionBy(_sut.ComplexEntity.Where(it => it.Id >= 2), it => it.Int);

        var rows = _sut.From(cmd).Where(it => it.Int == 1).ToList();

        rows.Should().ContainSingle();
        rows[0].Id.Should().Be(2);
        rows[0].String.Should().Be("xxx");
    }

    [Fact]
    public void UnionBy_ThenWrappedOrderAndSelect_ShouldComposeExactOrder()
    {
        var cmd = _sut.ComplexEntity.UnionBy(_sut.ComplexEntity.Where(it => it.Id >= 2), it => it.Int);

        var ids = _sut.From(cmd).OrderByDescending(it => it.Id).Select(it => (int)it.Id).ToList();

        ids.Should().Equal(2, 1);
    }

    private readonly record struct SetOpOutcome(int? Rows, string? ExceptionType, string? ExceptionMessage);
}

/// <summary>
/// Two-property DTO used by <c>SetOperations_Selector_ShapeMismatch_FailsAtExecution</c>:
/// a partial initializer projects one column while a fuller one projects two for the same TResult.
/// </summary>
public sealed class SetOpShapeDto
{
    public int Id { get; set; }

    public string? Name { get; set; }
}
