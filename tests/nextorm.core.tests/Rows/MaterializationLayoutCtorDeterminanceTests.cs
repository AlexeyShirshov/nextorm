using System.Linq.Expressions;
using System.Reflection;
using FluentAssertions;

namespace NextORM.Core.Tests;

/// <summary>
/// #540 (IR/C5, OQ-540-1): the constructor a projection actually used is a layout fact recorded at
/// preparation time. A DTO whose public constructors have the same arity but different parameter
/// order (or an optional-parameter overload, or a parameterless constructor next to a longer one)
/// must materialize through the constructor/member-init the projection expression used, not through
/// whichever constructor a longest-public-constructor re-resolution happens to pick. These facts run
/// through the in-memory provider, which shares the preparer and the row-materializer builder with
/// the server providers; the SQLite live equivalents live in
/// <c>SqliteStep3MaterializerProjectionTests</c>.
/// </summary>
public class MaterializationLayoutCtorDeterminanceTests
{
    private static InMemoryDataContext CreateContext()
    {
        var ctx = new InMemoryDataContext();
        ctx.From<CtorProbeRow>().WithData([
            new CtorProbeRow { Id = 8102, Name = "beta", Label = "lbl" },
        ]);
        return ctx;
    }

    [Fact]
    public void SingleConstructorControl_ShouldStillMaterialize()
    {
        using var ctx = CreateContext();

        var rows = ctx.From<CtorProbeRow>().Where(x => x.Id == 8102)
            .Select(x => new SingleCtorDto(x.Id, x.Name)).ToList();

        rows.Should().ContainSingle();
        rows[0].Id.Should().Be(8102);
        rows[0].Name.Should().Be("beta");
    }

    [Fact]
    public void ProjectionUsingSecondConstructor_DifferentParameterOrder_ShouldMaterializeThroughThatConstructor()
    {
        // DiffOrder declares (int, string) first and (string, int) second; only the second is
        // applicable to (Name, Id). A longest-constructor re-resolution picks the first declared
        // two-parameter constructor and cannot bind the projected columns to it.
        using var ctx = CreateContext();

        var rows = ctx.From<CtorProbeRow>().Where(x => x.Id == 8102)
            .Select(x => new DiffOrder(x.Name, x.Id)).ToList();

        rows.Should().ContainSingle();
        rows[0].Origin.Should().Be("B(string,int)");
        rows[0].Id.Should().Be(8102);
        rows[0].Name.Should().Be("beta");
    }

    [Fact]
    public void ProjectionUsingSecondConstructor_ReversedDeclarationOrder_ShouldMaterializeThroughThatConstructor()
    {
        // DiffOrder2 declares (string, int) first and (int, string) second; the projection uses the
        // second. Declaration order must not decide the materializer's constructor.
        using var ctx = CreateContext();

        var rows = ctx.From<CtorProbeRow>().Where(x => x.Id == 8102)
            .Select(x => new DiffOrder2(x.Id, x.Name)).ToList();

        rows.Should().ContainSingle();
        rows[0].Origin.Should().Be("A(int,string)");
        rows[0].Id.Should().Be(8102);
        rows[0].Name.Should().Be("beta");
    }

    [Fact]
    public void ProjectionUsingOneArgumentConstructor_BesideOptionalOverload_ShouldMaterializeThroughThatConstructor()
    {
        using var ctx = CreateContext();

        var rows = ctx.From<CtorProbeRow>().Where(x => x.Id == 8102)
            .Select(x => new OptCtor(x.Id)).ToList();

        rows.Should().ContainSingle();
        rows[0].Origin.Should().Be("1arg");
        rows[0].Id.Should().Be(8102);
    }

    [Fact]
    public void MemberInitProjection_BesideLongerConstructor_ShouldAssembleThroughTheParameterlessConstructor()
    {
        // Three member-init bindings against a type whose longest constructor takes two arguments:
        // the projection used the parameterless constructor, so the materializer must assemble
        // member by member instead of invoking the longest constructor with no arguments.
        using var ctx = CreateContext();

        var rows = ctx.From<CtorProbeRow>().Where(x => x.Id == 8102)
            .Select(x => new MemberInitMulti { Id = x.Id, Name = x.Name, Label = x.Label }).ToList();

        rows.Should().ContainSingle();
        rows[0].Origin.Should().Be("paramless");
        rows[0].Id.Should().Be(8102);
        rows[0].Name.Should().Be("beta");
        rows[0].Label.Should().Be("lbl");
    }

    [Fact]
    public void MemberInitProjection_ReversedBindings_ShouldBindByMemberNotByConstructorPosition()
    {
        // Two bindings whose order differs from the longer constructor's parameter order: member-init
        // semantics bind by member, so the values must land on the named members.
        using var ctx = CreateContext();

        var rows = ctx.From<CtorProbeRow>().Where(x => x.Id == 8102)
            .Select(x => new MemberInitMulti { Name = x.Name, Id = x.Id }).ToList();

        rows.Should().ContainSingle();
        rows[0].Origin.Should().Be("paramless");
        rows[0].Id.Should().Be(8102);
        rows[0].Name.Should().Be("beta");
    }

    [Fact]
    public void BuilderSlice_WithoutExpressionButWithRecordedConstructor_ShouldMaterializeThroughIt()
    {
        // The Expression=null slice: every column carries no projection expression, only layout
        // descriptors (types, members and the recorded constructor). The builder must not need the
        // original projection to pick the constructor the projection used.
        var ctorB = typeof(DiffOrder).GetConstructor([typeof(string), typeof(int)])!;
        var param = Expression.Parameter(typeof(object), "row");
        var columns = new[]
        {
            new SelectExpression(typeof(string)) { Index = 0, PropertyName = "name", MaterializerConstructor = ctorB },
            new SelectExpression(typeof(int)) { Index = 1, PropertyName = "id", MaterializerConstructor = ctorB },
        };
        columns[0].Expression.Should().BeNull();
        columns[1].Expression.Should().BeNull();

        Func<SelectExpression, Expression> map = column => column.Index == 0
            ? (Expression)Expression.Constant("beta", typeof(string))
            : Expression.Constant(8102, typeof(int));
        var body = RowMaterializerBuilder.Build(typeof(DiffOrder), param, columns, ignoreColumns: false, map);
        var materialize = Expression.Lambda<Func<object, DiffOrder>>(body, param).Compile();

        var result = materialize(new object());

        result.Origin.Should().Be("B(string,int)");
        result.Id.Should().Be(8102);
        result.Name.Should().Be("beta");
    }

    [Fact]
    public void BuilderSlice_WithoutRecordedConstructor_ShouldKeepTheLongestConstructorFallback()
    {
        // Layouts that carry no determinance (whole-entity, Raw, manually built) keep the previous
        // resolution: the longest public constructor, first declared on a tie.
        var param = Expression.Parameter(typeof(object), "row");
        var columns = new[]
        {
            new SelectExpression(typeof(int)) { Index = 0, PropertyName = "id" },
            new SelectExpression(typeof(string)) { Index = 1, PropertyName = "name" },
        };

        Func<SelectExpression, Expression> map = column => column.Index == 0
            ? (Expression)Expression.Constant(8102, typeof(int))
            : Expression.Constant("beta", typeof(string));
        var body = RowMaterializerBuilder.Build(typeof(DiffOrder), param, columns, ignoreColumns: false, map);
        var materialize = Expression.Lambda<Func<object, DiffOrder>>(body, param).Compile();

        var result = materialize(new object());

        result.Origin.Should().Be("A(int,string)");
        result.Id.Should().Be(8102);
        result.Name.Should().Be("beta");
    }

    [Fact]
    public void BuilderSlice_EntityItemWrapper_ShouldConsumeWrapperConstructorOnlyForTheWrapper()
    {
        // Mixed entity-item projection: the preparer records the wrapper constructor on every
        // expanded column, entity-item columns included. The wrapper must bind through it, while the
        // entity item itself is still rebuilt through its own construction.
        var ctorB = typeof(MixedWrapper).GetConstructor([typeof(string), typeof(Part)])!;
        var param = Expression.Parameter(typeof(object), "row");
        var item = new ProjectionEntityItem(1, typeof(Part), member: null);
        var columns = new SelectExpression[]
        {
            new SelectExpression(typeof(string))
            {
                Index = 0, PropertyName = "name", MaterializerConstructor = ctorB,
                MaterializerMember = typeof(MixedWrapper).GetProperty(nameof(MixedWrapper.Name)),
            },
            new SelectExpression(typeof(int))
            {
                Index = 1, PropertyName = nameof(Part.Id), MaterializerConstructor = ctorB,
                PropertyInfo = typeof(Part).GetProperty(nameof(Part.Id)), ProjectionItem = item,
            },
        };

        Func<SelectExpression, Expression> map = column => column.PropertyType == typeof(string)
            ? (Expression)Expression.Constant("beta", typeof(string))
            : Expression.Constant(7, typeof(int));
        var body = RowMaterializerBuilder.Build(typeof(MixedWrapper), param, columns, ignoreColumns: false, map);
        var materialize = Expression.Lambda<Func<object, MixedWrapper>>(body, param).Compile();

        var result = materialize(new object());

        result.Origin.Should().Be("B(string,Part)");
        result.Name.Should().Be("beta");
        result.First.Should().NotBeNull();
        result.First!.Id.Should().Be(7);
    }

    [Fact]
    public void ColumnCopy_ShouldCarryTheRecordedConstructor()
    {
        var ctorB = typeof(DiffOrder).GetConstructor([typeof(string), typeof(int)])!;
        var column = new SelectExpression(typeof(string)) { Index = 0, MaterializerConstructor = ctorB };

        var copy = column.Copy();

        copy.MaterializerConstructor.Should().BeSameAs(ctorB);
    }

    [Fact]
    public void MapperColumnShape_ShouldDiscriminateTheRecordedConstructor()
    {
        // Two layouts identical except for the recorded constructor must not share a cached mapper:
        // same SQL text and column types can be assembled through different constructors.
        var ctorA = typeof(DiffOrder).GetConstructor([typeof(int), typeof(string)])!;
        var ctorB = typeof(DiffOrder).GetConstructor([typeof(string), typeof(int)])!;
        SelectExpression Column(ConstructorInfo ctor) => new(typeof(string))
        {
            Index = 0, PropertyName = "name", MaterializerConstructor = ctor,
        };

        var shapeA = MapperColumnShape.Create([Column(ctorA)]);
        var shapeB = MapperColumnShape.Create([Column(ctorB)]);
        var shapeB2 = MapperColumnShape.Create([Column(typeof(DiffOrder).GetConstructor([typeof(string), typeof(int)])!)]);

        shapeB.Should().NotBe(shapeA, "a different recorded constructor is a different materialization layout");
        shapeB2.Should().Be(shapeB, "the same constructor reached by reflection is the same layout");

        var shapeNone = MapperColumnShape.Create([new SelectExpression(typeof(string)) { Index = 0, PropertyName = "name" }]);
        shapeNone.Should().NotBe(shapeB, "no determinance (fallback) must not alias a recorded constructor");
    }

    /// <summary>Source row for the ctor-determinance probes.</summary>
    public sealed class CtorProbeRow
    {
        public int Id { get; set; }
        public string? Name { get; set; }
        public string? Label { get; set; }
    }

    /// <summary>Control DTO with a single two-parameter constructor.</summary>
    public sealed class SingleCtorDto(int id, string? name)
    {
        public int Id { get; } = id;
        public string? Name { get; } = name;
    }

    /// <summary>(int, string) declared first, (string, int) second; <see cref="Origin"/> records the constructor that ran.</summary>
    public sealed class DiffOrder
    {
        public DiffOrder(int id, string? name)
        {
            Id = id;
            Name = name;
            Origin = "A(int,string)";
        }

        public DiffOrder(string? name, int id)
        {
            Name = name;
            Id = id;
            Origin = "B(string,int)";
        }

        public string Origin { get; }
        public int Id { get; }
        public string? Name { get; }
    }

    /// <summary>(string, int) declared first, (int, string) second; <see cref="Origin"/> records the constructor that ran.</summary>
    public sealed class DiffOrder2
    {
        public DiffOrder2(string? name, int id)
        {
            Name = name;
            Id = id;
            Origin = "B(string,int)";
        }

        public DiffOrder2(int id, string? name)
        {
            Id = id;
            Name = name;
            Origin = "A(int,string)";
        }

        public string Origin { get; }
        public int Id { get; }
        public string? Name { get; }
    }

    /// <summary>A one-argument constructor beside an optional-parameter overload.</summary>
    public sealed class OptCtor
    {
        public OptCtor(int id)
        {
            Id = id;
            Origin = "1arg";
        }

        public OptCtor(int id, string? name = null)
        {
            Id = id;
            Name = name;
            Origin = "2arg-opt";
        }

        public string Origin { get; }
        public int Id { get; }
        public string? Name { get; }
    }

    /// <summary>Entity item used by the mixed-projection slice.</summary>
    public sealed class Part
    {
        public int Id { get; set; }
    }

    /// <summary>(Part, string) declared first, (string, Part) second; <see cref="Origin"/> records the constructor that ran.</summary>
    public sealed class MixedWrapper
    {
        public MixedWrapper(Part first, string? name)
        {
            First = first;
            Name = name;
            Origin = "A(Part,string)";
        }

        public MixedWrapper(string? name, Part first)
        {
            Name = name;
            First = first;
            Origin = "B(string,Part)";
        }

        public string Origin { get; }
        public string? Name { get; }
        public Part? First { get; }
    }

    /// <summary>A parameterless constructor beside a two-argument constructor; member-init projections use the former.</summary>
    public sealed class MemberInitMulti
    {
        public MemberInitMulti() => Origin = "paramless";

        public MemberInitMulti(int id, string? name)
        {
            Id = id;
            Name = name;
            Origin = "2arg";
        }

        public string Origin { get; }
        public int Id { get; set; }
        public string? Name { get; set; }
        public string? Label { get; set; }
    }
}
