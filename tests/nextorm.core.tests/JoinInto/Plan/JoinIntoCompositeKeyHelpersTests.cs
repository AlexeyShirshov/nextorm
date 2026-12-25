using FluentAssertions;

namespace NextORM.Core.Tests;

/// <summary>
/// Direct coverage of the composite-key expression builders shared by the <c>JoinInto</c> helpers:
/// the compiled selector/getter must produce structurally equal, component-ordered keys for equal
/// component values and distinct keys when any component differs.
/// </summary>
public sealed class JoinIntoCompositeKeyHelpersTests
{
    private sealed class TwoPartEntity
    {
        public int First { get; set; }
        public int Second { get; set; }
    }

    private sealed class ThreePartEntity
    {
        public int First { get; set; }
        public string? Second { get; set; }
        public int Third { get; set; }
    }

    private sealed class FourPartEntity
    {
        public int First { get; set; }
        public int Second { get; set; }
        public int Third { get; set; }
        public int Fourth { get; set; }
    }

    private sealed class FivePartEntity
    {
        public int First { get; set; }
        public int Second { get; set; }
        public int Third { get; set; }
        public int Fourth { get; set; }
        public int Fifth { get; set; }
    }

    private sealed class NinePartEntity
    {
        public int First { get; set; }
        public int Second { get; set; }
        public int Third { get; set; }
        public int Fourth { get; set; }
        public int Fifth { get; set; }
        public int Sixth { get; set; }
        public int Seventh { get; set; }
        public int Eighth { get; set; }
        public int Ninth { get; set; }
    }

    [Fact]
    public void BuildKeySelector_CompositeKeys_AreStructuralAndOrderSensitive()
    {
        var first = typeof(TwoPartEntity).GetProperty(nameof(TwoPartEntity.First))!;
        var second = typeof(TwoPartEntity).GetProperty(nameof(TwoPartEntity.Second))!;

        var forward = JoinIntoSpecHelpers.BuildKeySelector<TwoPartEntity>([first, second]).Compile();
        var reversed = JoinIntoSpecHelpers.BuildKeySelector<TwoPartEntity>([second, first]).Compile();

        var key = forward(new TwoPartEntity { First = 1, Second = 2 });
        key.Should().BeOfType<JoinIntoKey>("a composite key is represented structurally");
        key.Should().Be(forward(new TwoPartEntity { First = 1, Second = 2 }));
        key.Should().NotBe(forward(new TwoPartEntity { First = 1, Second = 3 }));
        key.Should().NotBe(forward(new TwoPartEntity { First = 9, Second = 2 }));
        key.Should().NotBe(reversed(new TwoPartEntity { First = 1, Second = 2 }),
            "component order is part of the key identity");

        var threeFirst = typeof(ThreePartEntity).GetProperty(nameof(ThreePartEntity.First))!;
        var threeSecond = typeof(ThreePartEntity).GetProperty(nameof(ThreePartEntity.Second))!;
        var threeThird = typeof(ThreePartEntity).GetProperty(nameof(ThreePartEntity.Third))!;
        var three = JoinIntoSpecHelpers.BuildKeySelector<ThreePartEntity>([threeFirst, threeSecond, threeThird]).Compile();

        var threeKey = three(new ThreePartEntity { First = 4, Second = "x", Third = 5 });
        threeKey.Should().Be(three(new ThreePartEntity { First = 4, Second = "x", Third = 5 }));
        threeKey.Should().NotBe(three(new ThreePartEntity { First = 4, Second = "x", Third = 6 }));
        threeKey.Should().NotBe(three(new ThreePartEntity { First = 4, Second = "y", Third = 5 }));

        var single = JoinIntoSpecHelpers.BuildKeySelector<TwoPartEntity>(first).Compile();
        single(new TwoPartEntity { First = 7, Second = 2 }).Should().Be(7,
            "a single-component selector keeps returning the boxed value");
    }

    [Fact]
    public void BuildKeyGetter_CompositeKeys_AreStructuralAndOrderSensitive()
    {
        var first = typeof(TwoPartEntity).GetProperty(nameof(TwoPartEntity.First))!;
        var second = typeof(TwoPartEntity).GetProperty(nameof(TwoPartEntity.Second))!;

        var forward = JoinIntoSpecHelpers.BuildKeyGetter([first, second]);
        var reversed = JoinIntoSpecHelpers.BuildKeyGetter([second, first]);

        var key = forward(new TwoPartEntity { First = 1, Second = 2 });
        key.Should().BeOfType<JoinIntoKey>("a composite key is represented structurally");
        key.Should().Be(forward(new TwoPartEntity { First = 1, Second = 2 }));
        key.Should().NotBe(forward(new TwoPartEntity { First = 1, Second = 3 }));
        key.Should().NotBe(forward(new TwoPartEntity { First = 9, Second = 2 }));
        key.Should().NotBe(reversed(new TwoPartEntity { First = 1, Second = 2 }),
            "component order is part of the key identity");

        var threeFirst = typeof(ThreePartEntity).GetProperty(nameof(ThreePartEntity.First))!;
        var threeSecond = typeof(ThreePartEntity).GetProperty(nameof(ThreePartEntity.Second))!;
        var threeThird = typeof(ThreePartEntity).GetProperty(nameof(ThreePartEntity.Third))!;
        var three = JoinIntoSpecHelpers.BuildKeyGetter([threeFirst, threeSecond, threeThird]);

        var threeKey = three(new ThreePartEntity { First = 4, Second = "x", Third = 5 });
        threeKey.Should().Be(three(new ThreePartEntity { First = 4, Second = "x", Third = 5 }));
        threeKey.Should().NotBe(three(new ThreePartEntity { First = 4, Second = "x", Third = 6 }));
        threeKey.Should().NotBe(three(new ThreePartEntity { First = 4, Second = "y", Third = 5 }));

        var single = JoinIntoSpecHelpers.BuildKeyGetter([first]);
        single(new TwoPartEntity { First = 7, Second = 2 }).Should().Be(7,
            "a single-component getter keeps returning the boxed value");
    }

    [Fact]
    public void BuildKeySelector_FourAndFiveComponentKeys_AreStructuralAndOrderSensitive()
    {
        var props4 = new[]
        {
            typeof(FourPartEntity).GetProperty(nameof(FourPartEntity.First))!,
            typeof(FourPartEntity).GetProperty(nameof(FourPartEntity.Second))!,
            typeof(FourPartEntity).GetProperty(nameof(FourPartEntity.Third))!,
            typeof(FourPartEntity).GetProperty(nameof(FourPartEntity.Fourth))!,
        };
        var forward4 = JoinIntoSpecHelpers.BuildKeySelector<FourPartEntity>(props4).Compile();
        var reversed4 = JoinIntoSpecHelpers.BuildKeySelector<FourPartEntity>([props4[3], props4[2], props4[1], props4[0]]).Compile();
        var four = new FourPartEntity { First = 1, Second = 2, Third = 3, Fourth = 4 };
        var key4 = forward4(four);
        key4.Should().Be(forward4(new FourPartEntity { First = 1, Second = 2, Third = 3, Fourth = 4 }));
        key4.Should().NotBe(forward4(new FourPartEntity { First = 1, Second = 2, Third = 3, Fourth = 5 }));
        key4.Should().NotBe(reversed4(four), "component order is part of the four-component key identity");

        var props5 = new[]
        {
            typeof(FivePartEntity).GetProperty(nameof(FivePartEntity.First))!,
            typeof(FivePartEntity).GetProperty(nameof(FivePartEntity.Second))!,
            typeof(FivePartEntity).GetProperty(nameof(FivePartEntity.Third))!,
            typeof(FivePartEntity).GetProperty(nameof(FivePartEntity.Fourth))!,
            typeof(FivePartEntity).GetProperty(nameof(FivePartEntity.Fifth))!,
        };
        var get5 = JoinIntoSpecHelpers.BuildKeyGetter(props5);
        var five = new FivePartEntity { First = 1, Second = 2, Third = 3, Fourth = 4, Fifth = 5 };
        var key5 = get5(five);
        key5.Should().Be(get5(new FivePartEntity { First = 1, Second = 2, Third = 3, Fourth = 4, Fifth = 5 }));
        key5.Should().NotBe(get5(new FivePartEntity { First = 1, Second = 2, Third = 3, Fourth = 4, Fifth = 6 }),
            "a five-component key uses the inline shape and still compares every component");

        var props9 = new[]
        {
            typeof(NinePartEntity).GetProperty(nameof(NinePartEntity.First))!,
            typeof(NinePartEntity).GetProperty(nameof(NinePartEntity.Second))!,
            typeof(NinePartEntity).GetProperty(nameof(NinePartEntity.Third))!,
            typeof(NinePartEntity).GetProperty(nameof(NinePartEntity.Fourth))!,
            typeof(NinePartEntity).GetProperty(nameof(NinePartEntity.Fifth))!,
            typeof(NinePartEntity).GetProperty(nameof(NinePartEntity.Sixth))!,
            typeof(NinePartEntity).GetProperty(nameof(NinePartEntity.Seventh))!,
            typeof(NinePartEntity).GetProperty(nameof(NinePartEntity.Eighth))!,
            typeof(NinePartEntity).GetProperty(nameof(NinePartEntity.Ninth))!,
        };
        var get9 = JoinIntoSpecHelpers.BuildKeyGetter(props9);
        var nine = new NinePartEntity { First = 1, Second = 2, Third = 3, Fourth = 4, Fifth = 5, Sixth = 6, Seventh = 7, Eighth = 8, Ninth = 9 };
        var key9 = get9(nine);
        key9.Should().Be(get9(new NinePartEntity { First = 1, Second = 2, Third = 3, Fourth = 4, Fifth = 5, Sixth = 6, Seventh = 7, Eighth = 8, Ninth = 9 }));
        key9.Should().NotBe(get9(new NinePartEntity { First = 1, Second = 2, Third = 3, Fourth = 4, Fifth = 5, Sixth = 6, Seventh = 7, Eighth = 8, Ninth = 10 }),
            "a nine-component key uses the wide fallback shape and still compares every component");
    }
}
