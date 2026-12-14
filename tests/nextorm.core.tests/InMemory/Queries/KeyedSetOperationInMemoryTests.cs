using FluentAssertions;

namespace NextORM.Core.Tests;

/// <summary>
/// Keyed set operations (#510) on the in-memory provider: duplicate-key collapse to the first
/// occurrence, NULL keys as one matching key, direct builder/command use, LINQ provider mapping
/// (including comparer-overload and non-query second-operand refusals) and composition.
/// </summary>
public class KeyedSetOperationInMemoryTests
{
    private readonly InMemoryRepository _sut;

    public KeyedSetOperationInMemoryTests(InMemoryRepository sut)
    {
        _sut = sut;
        Seed();
    }

    private void Seed()
        => _sut.SimpleEntity.WithData(new[]
        {
            new SimpleEntity { Id = 1 }, new SimpleEntity { Id = 2 }, new SimpleEntity { Id = 3 },
            new SimpleEntity { Id = 4 }, new SimpleEntity { Id = 5 }, new SimpleEntity { Id = 6 },
        });

    [Fact]
    public void UnionBy_DuplicateKeys_ShouldKeepFirstOccurrencePerKey()
    {
        var rows = _sut.SimpleEntity.UnionBy(_sut.SimpleEntity.Where(it => it.Id > 4), it => it.Id % 2).ToList();

        rows.Select(it => it.Id).Should().Equal(1, 2);
    }

    [Fact]
    public void UnionBy_SharedKey_ShouldRetainLeftPayload()
    {
        // Id 3 (key 1) is on the right, but key 1 was already produced by left Id 1.
        var rows = _sut.SimpleEntity.Where(it => it.Id <= 3)
            .UnionBy(_sut.SimpleEntity.Where(it => it.Id >= 2), it => it.Id % 2).ToList();

        rows.Select(it => it.Id).Should().Equal(1, 2);
    }

    [Fact]
    public void IntersectBy_ShouldKeepFirstOccurrenceWhoseKeyIsPresent()
    {
        var rows = _sut.SimpleEntity.IntersectBy(_sut.SimpleEntity.Where(it => it.Id == 2), it => it.Id % 2).ToList();

        rows.Select(it => it.Id).Should().Equal(2);
    }

    [Fact]
    public void ExceptBy_ShouldDropMatchingKeysAndCollapseDuplicates()
    {
        var rows = _sut.SimpleEntity.ExceptBy(_sut.SimpleEntity.Where(it => it.Id % 2 == 0), it => it.Id % 2).ToList();

        rows.Select(it => it.Id).Should().Equal(1);
    }

    [Fact]
    public void UnionBy_NullKeys_ShouldFormOneKey()
    {
        var rows = _sut.SimpleEntity
            .UnionBy(_sut.SimpleEntity.Where(it => it.Id > 3), it => it.Id % 2 == 0 ? (string?)null : "odd")
            .ToList();

        rows.Select(it => it.Id).Should().Equal(1, 2);
    }

    [Fact]
    public void IntersectBy_NullKey_ShouldMatchNullKey()
    {
        var rows = _sut.SimpleEntity
            .IntersectBy(_sut.SimpleEntity.Where(it => it.Id == 2), it => it.Id % 2 == 0 ? (string?)null : "odd")
            .ToList();

        rows.Select(it => it.Id).Should().Equal(2);
    }

    [Fact]
    public void ExceptBy_NullKey_ShouldExcludeNullKeyedRows()
    {
        var rows = _sut.SimpleEntity
            .ExceptBy(_sut.SimpleEntity.Where(it => it.Id == 2), it => it.Id % 2 == 0 ? (string?)null : "odd")
            .ToList();

        rows.Select(it => it.Id).Should().Equal(1);
    }

    [Fact]
    public void UnionBy_AfterWholeElementExcept_ShouldCompose()
    {
        var cmd = _sut.SimpleEntity.Select(it => it.Id)
            .Except(_sut.SimpleEntity.Where(it => it.Id <= 2).Select(it => it.Id))
            .UnionBy(_sut.SimpleEntity.Select(it => it.Id), it => it % 2);

        _sut.DataProvider.From(cmd).ToList().Should().Equal(3, 4);
    }

    [Fact]
    public void LinqUnionBy_ShouldMapToEngineOperation()
    {
        var rows = _sut.SimpleEntity.AsQueryable()
            .UnionBy(_sut.SimpleEntity.Where(it => it.Id > 4).AsQueryable(), it => it.Id % 2)
            .ToList();

        rows.Select(it => it.Id).Should().Equal(1, 2);
    }

    [Fact]
    public void LinqIntersectBy_WithKeyQuery_ShouldMapToEngineOperation()
    {
        var keys = _sut.SimpleEntity.Where(it => it.Id <= 2).Select(it => it.Id % 2).AsQueryable();

        var rows = _sut.SimpleEntity.AsQueryable().IntersectBy(keys, it => it.Id % 2).ToList();

        rows.Select(it => it.Id).Should().Equal(1, 2);
    }

    [Fact]
    public void LinqExceptBy_WithKeyQuery_ShouldMapToEngineOperation()
    {
        var keys = _sut.SimpleEntity.Where(it => it.Id > 100).Select(it => it.Id % 2).AsQueryable();

        var rows = _sut.SimpleEntity.AsQueryable().ExceptBy(keys, it => it.Id % 2).ToList();

        rows.Select(it => it.Id).Should().Equal(1, 2);
    }

    [Fact]
    public void LinqUnionBy_ComparerOverload_ShouldRefuseWithReason()
    {
        var act = () => _sut.SimpleEntity.AsQueryable()
            .UnionBy(_sut.SimpleEntity.AsQueryable(), it => it.Id, EqualityComparer<int>.Default)
            .ToList();

        act.Should().Throw<NotSupportedException>().WithMessage("*comparer*");
    }

    [Fact]
    public void LinqIntersectBy_CollectionOperand_ShouldRefuseWithReason()
    {
        var act = () => _sut.SimpleEntity.AsQueryable().IntersectBy(new[] { 1, 2 }, it => it.Id).ToList();

        act.Should().Throw<NotSupportedException>().WithMessage("*second operand must be a NextORM query*");
    }

    [Fact]
    public void LinqUnionBy_ThenSelectAndOrderBy_ShouldCompose()
    {
        var rows = _sut.SimpleEntity.AsQueryable()
            .UnionBy(_sut.SimpleEntity.Where(it => it.Id > 4).AsQueryable(), it => it.Id % 2)
            .Select(it => it.Id)
            .OrderByDescending(it => it)
            .ToList();

        rows.Should().Equal(2, 1);
    }

    // Corrective attempt 2 (F-probe-2): a further whole-element set operation chained directly
    // onto a keyed result (no From(...) wrap) must refuse in memory with the last-set-operation
    // reason, exactly like the SQL path, instead of silently regrouping as
    // `left UnionBy (right Union next)`.
    [Fact]
    public void UnionBy_ThenDirectUnion_ShouldRefuseWithReason()
    {
        var direct = _sut.SimpleEntity.Select(it => it.Id)
            .UnionBy(_sut.SimpleEntity.Where(it => it.Id > 4).Select(it => it.Id), it => it % 2)
            .Union(_sut.SimpleEntity.Where(it => it.Id == 6).Select(it => it.Id));

        var act = () => _sut.DataProvider.From(direct).ToList();

        act.Should().Throw<NotSupportedException>().WithMessage("*must be the last set operation*");
    }

    // The supported route (wrap the keyed result with From(...) first) still returns the
    // left-associative rows.
    [Fact]
    public void UnionBy_WrappedWithFrom_ThenUnion_ShouldRetainKeySemantics()
    {
        var keyed = _sut.SimpleEntity.Select(it => it.Id)
            .UnionBy(_sut.SimpleEntity.Where(it => it.Id > 4).Select(it => it.Id), it => it % 2);

        var rows = _sut.DataProvider.From(keyed)
            .Union(_sut.SimpleEntity.Where(it => it.Id == 6).Select(it => it.Id))
            .ToList();

        rows.Should().Equal(1, 2, 6);
    }

    [Fact]
    public void UnionBy_WrappedWithFrom_ThenIntersect_ShouldRetainKeySemantics()
    {
        var keyed = _sut.SimpleEntity.Select(it => it.Id)
            .UnionBy(_sut.SimpleEntity.Where(it => it.Id > 4).Select(it => it.Id), it => it % 2);

        var rows = _sut.DataProvider.From(keyed)
            .Intersect(_sut.SimpleEntity.Where(it => it.Id == 2).Select(it => it.Id))
            .ToList();

        rows.Should().Equal(2);
    }

    [Fact]
    public void UnionBy_WrappedWithFrom_ThenUnionAll_ShouldRetainKeySemantics()
    {
        var keyed = _sut.SimpleEntity.Select(it => it.Id)
            .UnionBy(_sut.SimpleEntity.Where(it => it.Id > 4).Select(it => it.Id), it => it % 2);

        var rows = _sut.DataProvider.From(keyed)
            .UnionAll(_sut.SimpleEntity.Where(it => it.Id == 2).Select(it => it.Id))
            .ToList();

        rows.Should().Equal(1, 2, 2);
    }

    // Corrective attempt 2 (A13/C-2): an unkeyed whole-element set operation over a derived
    // source keeps the anchor behaviour (only the left operand is executed), exactly as at the
    // base commit; the both-operands fix is retained only where a keyed operation is involved.
    [Fact]
    public void UnkeyedUnion_OverDerivedSource_ShouldMatchAnchorBehavior()
    {
        var derived = _sut.DataProvider.From(
            _sut.SimpleEntity.Where(it => it.Id <= 3).Select(it => it.Id));

        var rows = derived
            .Union(_sut.SimpleEntity.Where(it => it.Id >= 5).Select(it => it.Id))
            .ToList();

        rows.Should().Equal(1, 2, 3);
    }

    [Fact]
    public void UnkeyedIntersect_OverDerivedSource_ShouldMatchAnchorBehavior()
    {
        var derived = _sut.DataProvider.From(
            _sut.SimpleEntity.Where(it => it.Id <= 3).Select(it => it.Id));

        var rows = derived
            .Intersect(_sut.SimpleEntity.Where(it => it.Id >= 2 && it.Id <= 4).Select(it => it.Id))
            .ToList();

        rows.Should().Equal(1, 2, 3);
    }
}
