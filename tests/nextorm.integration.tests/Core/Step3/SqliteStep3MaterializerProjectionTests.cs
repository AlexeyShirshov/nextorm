using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;

namespace NextORM.Integration.Tests;

/// <summary>
/// Step 3, batch 2 — the projection/materializer surface of <c>nextorm.core</c> on a live SQLite
/// database (<c>src/nextorm.core/DataContext/Mapping/RowMaterializerBuilder.cs</c>: <c>BuildProjectionItems</c>,
/// <c>BuildEntityItem</c>, <c>BuildMemberInit</c>, <c>BuildRootEntityItem</c>; plus the projection
/// classification in <c>QueryCommand.QueryPreparer.cs</c>). Every fact executes a real query and asserts
/// the computed CLR object: anonymous, positional-constructor and member-init projections, value-tuple
/// factory results, a value-converter enum round-trip, nullable members, a join projection that mixes
/// entity items with scalars, its unmatched LEFT JOIN null arm, and both whole-entity read shapes.
/// </summary>
[Collection("Sqlite")]
public sealed class SqliteStep3MaterializerProjectionTests : ProviderTestSuite
{
    protected override ITestProvider Provider => SqliteTestProvider.Instance;

    private const string Ddl = """
        create table if not exists s3_mat_row (id integer primary key, name text null, qty int null, state text null);
        delete from s3_mat_row;
        create table if not exists s3_mat_alt (id integer primary key, label text null);
        delete from s3_mat_alt;
        insert into s3_mat_row (id, name, qty, state) values
            (8101, 'alpha', null, 'Active'),
            (8102, 'beta', 7, 'Closed'),
            (8103, null, 3, 'Active');
        insert into s3_mat_alt (id, label) values (8101, 'alt-a'), (8103, 'alt-c');
        """;

    public SqliteStep3MaterializerProjectionTests()
    {
        var dataContext = (DataContext)Context;
        dataContext.EnsureConnectionOpen();
        using var command = dataContext.GetConnection().CreateCommand();
        command.CommandText = Ddl;
        command.ExecuteNonQuery();
    }

    private IDataContext Context => _sut.DataProvider;

    /// <summary>An anonymous projection materializes every selected column, including a SQL NULL.</summary>
    [Fact]
    public void AnonymousProjection_ShouldMaterializeNullableMembers()
    {
        var rows = Context.From<S3MatRow>()
            .Where(x => x.Id >= 8101 && x.Id <= 8103)
            .OrderBy(x => x.Id)
            .Select(x => new { x.Id, x.Name, x.Qty })
            .ToList();

        rows.Should().HaveCount(3);
        rows[0].Should().Be(new { Id = 8101, Name = "alpha", Qty = (int?)null });
        rows[1].Qty.Should().Be(7);
        rows[2].Name.Should().BeNull();
        rows[2].Qty.Should().Be(3);
    }

    /// <summary>A positional record constructor binds one column per parameter.</summary>
    [Fact]
    public void RecordConstructorProjection_ShouldBindEachColumn()
    {
        var rows = Context.From<S3MatRow>()
            .Where(x => x.Id == 8102)
            .Select(x => new S3MatRecordDto(x.Id, x.Name))
            .ToList();

        rows.Should().ContainSingle();
        rows[0].Id.Should().Be(8102);
        rows[0].Name.Should().Be("beta");
    }

    /// <summary>A member-init DTO (parameterless constructor) binds the selected members by name.</summary>
    [Fact]
    public void MemberInitProjection_ShouldBindPropertiesByName()
    {
        var rows = Context.From<S3MatRow>()
            .Where(x => x.Id == 8101)
            .Select(x => new S3MatInitDto { Id = x.Id, Name = x.Name, Qty = x.Qty })
            .ToList();

        rows.Should().ContainSingle();
        rows[0].Id.Should().Be(8101);
        rows[0].Name.Should().Be("alpha");
        rows[0].Qty.Should().BeNull();
    }

    /// <summary>A value-converter enum round-trips through the provider text and translates in predicates.</summary>
    [Fact]
    public void EnumConverter_ShouldRoundTripAndCompare()
    {
        var states = Context.From<S3MatRow>()
            .Where(x => x.Id >= 8101 && x.Id <= 8103)
            .OrderBy(x => x.Id)
            .Select(x => x.State)
            .ToList();

        states.Should().Equal(S3MatState.Active, S3MatState.Closed, S3MatState.Active);

        var activeIds = Context.From<S3MatRow>()
            .Where(x => x.State == S3MatState.Active)
            .OrderBy(x => x.Id)
            .Select(x => x.Id)
            .ToList();

        activeIds.Should().Equal(8101, 8103);
    }

    /// <summary>A nullable member translates both <c>HasValue</c> and <c>Value</c> in one predicate.</summary>
    [Fact]
    public void NullableFilterAndValue_ShouldTranslate()
    {
        var ids = Context.From<S3MatRow>()
            .Where(x => x.Qty.HasValue && x.Qty.Value > 2)
            .OrderBy(x => x.Id)
            .Select(x => x.Id)
            .ToList();

        ids.Should().Equal(8102, 8103);
    }

    /// <summary>A join projection mixing entity items with a scalar materializes both slots.</summary>
    [Fact]
    public void JoinProjection_MixedEntityItemAndScalar_ShouldMaterializeBoth()
    {
        var rows = Context.From<S3MatRow>()
            .Join(Context.From<S3MatAlt>(), (row, alt) => row.Id == alt.Id)
            .OrderBy(p => p.Item2.Id)
            .Select(p => new { p.Item1.Id, Alt = p.Item2 })
            .ToList();

        rows.Should().HaveCount(2);
        rows[0].Id.Should().Be(8101);
        rows[0].Alt.Should().NotBeNull();
        rows[0].Alt.Label.Should().Be("alt-a");
        rows[1].Alt!.Label.Should().Be("alt-c");
    }

    /// <summary>A LEFT JOIN's unmatched entity item materializes as <see langword="null"/>.</summary>
    [Fact]
    public void LeftJoinProjection_UnmatchedEntityItem_ShouldBeNull()
    {
        var rows = Context.From<S3MatRow>()
            .LeftJoin(Context.From<S3MatAlt>(), (row, alt) => row.Id == alt.Id)
            .OrderBy(p => p.Item1.Id)
            .Select(p => new { p.Item1.Id, Alt = p.Item2 })
            .ToList();

        rows.Should().HaveCount(3);
        rows[1].Id.Should().Be(8102);
        rows[1].Alt.Should().BeNull("row 8102 has no alt row");
        rows[0].Alt.Should().NotBeNull();
    }

    /// <summary>A bare projection of one joined entity item returns that entity itself.</summary>
    [Fact]
    public void RootEntityItemProjection_ShouldReturnTheEntity()
    {
        var rows = Context.From<S3MatRow>()
            .Join(Context.From<S3MatAlt>(), (row, alt) => row.Id == alt.Id)
            .OrderBy(p => p.Item1.Id)
            .Select(p => p.Item1)
            .ToList();

        rows.Should().HaveCount(2);
        rows[0].Id.Should().Be(8101);
        rows[0].Name.Should().Be("alpha");
        rows[1].Qty.Should().Be(3);
    }

    /// <summary>A whole-entity projection (<c>Select(x =&gt; x)</c>) returns the mapped entity.</summary>
    [Fact]
    public void WholeEntityProjection_ShouldReturnTheEntity()
    {
        var row = Context.From<S3MatRow>()
            .Where(x => x.Id == 8102)
            .Select(x => x)
            .Single();

        row.Id.Should().Be(8102);
        row.Name.Should().Be("beta");
        row.State.Should().Be(S3MatState.Closed);
    }

    /// <summary>#541 F12: parent and child captures with the same leaf name (both closure-kind)
    /// bind their own values; the folded slots must not collapse into one SQL parameter.</summary>
    [Fact]
    public void SameNameClosureCapturesInParentAndChild_ShouldBindDistinctValues()
    {
        var threshold = 2;
        var holder = new S3MatThresholdHolder { threshold = 8102 };

        var rows = Context.From<S3MatRow>()
            .Where(x => x.Qty > threshold)
            .OrderBy(x => x.Id)
            .Select(x => new
            {
                x.Id,
                Has = SqlFunctions.Sql.exists(
                    Context.From<S3MatAlt>().Where(a => a.Id >= holder.threshold && a.Id == x.Id)),
            })
            .ToList();

        rows.Should().HaveCount(2);
        rows[0].Id.Should().Be(8102);
        rows[0].Has.Should().BeFalse();
        rows[1].Id.Should().Be(8103);
        rows[1].Has.Should().BeTrue();
    }

    /// <summary>#541 F12: a parent closure capture and a child static capture with the same leaf
    /// name bind their own values.</summary>
    [Fact]
    public void SameNameClosureAndStaticCaptures_ShouldBindDistinctValues()
    {
        var threshold = 2;

        var rows = Context.From<S3MatRow>()
            .Where(x => x.Qty > threshold)
            .OrderBy(x => x.Id)
            .Select(x => new
            {
                x.Id,
                Has = SqlFunctions.Sql.exists(
                    Context.From<S3MatAlt>().Where(a => a.Id >= S3MatStaticThreshold.threshold && a.Id == x.Id)),
            })
            .ToList();

        rows.Should().HaveCount(2);
        rows[0].Id.Should().Be(8102);
        rows[0].Has.Should().BeFalse();
        rows[1].Id.Should().Be(8103);
        rows[1].Has.Should().BeTrue();
    }

    /// <summary>#541 F9: a single CTE declaration that references itself without Recursive is refused
    /// at preparation by the hoister with the same declaration-cycle refusal as a mutual cycle.</summary>
    [Fact]
    public void SelfReferencingCteWithoutRecursive_ShouldRefuseAtPreparation()
    {
        var body = Context.From("selfref").Select(t => new { Id = t["id"].AsInt });
        var q = Context.With("selfref", body).From("selfref").Select(t => new { Id = t["id"].AsInt });

        FluentActions.Invoking(() => q.ToList())
            .Should().Throw<InvalidOperationException>()
            .WithMessage("*part of a declaration cycle*");
    }

    /// <summary>#542 C2: a detached plan-cache clone is a carrier, not an executable command —
    /// direct execution refuses cleanly instead of failing with a NullReferenceException.</summary>
    [Fact]
    public void CacheCloneExecution_ShouldRefuseCleanlyInsteadOfNullReference()
    {
        var command = (QueryCommand<int>)Context.From<S3MatRow>()
            .Where(x => x.Qty > 2)
            .OrderBy(x => x.Id)
            .Select(x => x.Id);
        command.PrepareCommand(false, CancellationToken.None);
        var clone = (QueryCommand<int>)command.CloneForCache();

        FluentActions.Invoking(() => clone.ToList())
            .Should().Throw<InvalidOperationException>()
            .WithMessage("*detached plan-cache clone*");
    }

    /// <summary>#542 C1-SlotSources: with the analysis slot sources stripped after preparation, SQL
    /// compilation and execution still work from the preparation result alone.</summary>
    [Fact]
    public void StripSlotSourcesAfterPreparation_ShouldStillCompileAndExecute()
    {
        var threshold = 2;
        var command = (QueryCommand<int>)Context.From<S3MatRow>()
            .Where(x => x.Qty > threshold)
            .OrderBy(x => x.Id)
            .Select(x => x.Id);
        command.PrepareCommand(false, CancellationToken.None);
        var analysis = command.Prep!.Analysis!;
        var field = typeof(QueryAnalysis).GetField(
            "<SlotSources>k__BackingField", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        field!.SetValue(analysis, Array.Empty<System.Linq.Expressions.MemberExpression>());

        var rows = command.ToList();

        rows.Should().Equal(8102, 8103);

        // A fresh command with a new holder value rebinds through the published plan's slots.
        threshold = 6;

        var rows2 = Context.From<S3MatRow>()
            .Where(x => x.Qty > threshold)
            .OrderBy(x => x.Id)
            .Select(x => x.Id)
            .ToList();

        rows2.Should().Equal(8102);
    }

    /// <summary>#542 RES: the preparation result carried on the prepared command holds the packed
    /// IR, its fingerprint and the slot descriptors, with one cursor per select-list column.</summary>
    [Fact]
    public void PreparationResult_ShouldCarryIrHashAndSlots()
    {
        var threshold = 2;
        var command = (QueryCommand<int>)Context.From<S3MatRow>()
            .Where(x => x.Qty > threshold)
            .OrderBy(x => x.Id)
            .Select(x => x.Id);
        command.PrepareCommand(false, CancellationToken.None);

        var result = command.Prep!.Result;

        result.Should().NotBeNull();
        result!.Fingerprint.Should().Be(command.Prep!.Analysis!.Shape!.Fingerprint);
        result.Captures.Should().HaveCount(1);
        result.Slots.Should().HaveCount(1);
        result.Slots[0].CaptureName.Should().Be(nameof(threshold));
        result.ColumnCursors.Should().HaveCount(command.SelectList!.Length);
    }

    /// <summary>#542 H2: the production two-argument plan comparer equates two preparations that
    /// share one holder instance (and their hashes), and distinguishes a different holder.</summary>
    [Fact]
    public void PreparedPlanComparer_SameHolder_ShouldEquateAndHashEqual()
    {
        var threshold = 2;
        var first = (QueryCommand<int>)Context.From<S3MatRow>()
            .Where(x => x.Qty > threshold).Select(x => x.Id);
        var second = (QueryCommand<int>)Context.From<S3MatRow>()
            .Where(x => x.Qty > threshold).Select(x => x.Id);
        var otherHolder = new S3MatThresholdHolder { threshold = 2 };
        var differentHolder = (QueryCommand<int>)Context.From<S3MatRow>()
            .Where(x => x.Qty > otherHolder.threshold).Select(x => x.Id);
        first.PrepareCommand(false, CancellationToken.None);
        second.PrepareCommand(false, CancellationToken.None);
        differentHolder.PrepareCommand(false, CancellationToken.None);

        var comparer = first.GetPreparedPlanComparer();

        comparer.Equals(first, second).Should().BeTrue();
        comparer.GetHashCode(first).Should().Be(comparer.GetHashCode(second));
        comparer.Equals(first, differentHolder).Should().BeFalse(
            "a different holder instance is a different slot identity, as the #539 binder contract pins");
    }

    /// <summary>#542 M1-render: with every column expression stripped after preparation, the select
    /// list still renders from layout descriptors and materializes the DTO rows.</summary>
    [Fact]
    public void StripColumnExpressionsAfterPreparation_ShouldStillRenderAndMaterialize()
    {
        var command = (QueryCommand<S3MatInitDto>)Context.From<S3MatRow>()
            .Where(x => x.Id == 8102)
            .Select(x => new S3MatInitDto { Id = x.Id, Name = x.Name, Qty = x.Qty });
        command.PrepareCommand(false, CancellationToken.None);
        foreach (var column in command.SelectList!)
            column.Expression = null;

        var rows = command.ToList();

        rows.Should().ContainSingle();
        rows[0].Id.Should().Be(8102);
        rows[0].Name.Should().Be("beta");
        rows[0].Qty.Should().Be(7);
    }

    /// <summary>#541 U5: a correlated EXISTS in a Where added before a derived JOIN still binds and
    /// executes (mixed-graph folding must not shift or lose the referenced subquery).</summary>
    [Fact]
    public void WhereBeforeJoin_CorrelatedExists_ShouldExecuteWithDerivedJoin()
    {
        var rows = Context.From<S3MatRow>()
            .Where(x => x.Qty > 2 && SqlFunctions.Sql.exists(
                Context.From<S3MatAlt>().Where(a => a.Id >= 8102 && a.Id == x.Id)))
            .Join(Context.From(Context.From<S3MatAlt>().Select(a => new { a.Id, a.Label })),
                (row, alt) => row.Id == alt.Id)
            .Select(p => new { p.Item1.Id, p.Item2.Label })
            .ToList();

        rows.Should().ContainSingle();
        rows[0].Id.Should().Be(8103);
        rows[0].Label.Should().Be("alt-c");
    }

    /// <summary>#540 FA-01 boxed subcase: a boxed scalar projection (<c>Select(x =&gt; (object)x.Id)</c>)
    /// materializes each row value as a boxed <see cref="int"/> through the prepared one-column path.</summary>
    [Fact]
    public void BoxedScalarProjection_ShouldMaterializeBoxedIds()
    {
        var rows = Context.From<S3MatRow>()
            .Where(x => x.Id >= 8101 && x.Id <= 8103)
            .OrderBy(x => x.Id)
            .Select(x => (object)x.Id)
            .ToList();

        rows.Should().HaveCount(3);
        rows.Should().OnlyContain(value => value is int, "every projected value is a boxed int, not null and not a string");
        rows[0].GetType().Should().Be(typeof(int));
        ((int)rows[0]).Should().Be(8101);
        ((int)rows[1]).Should().Be(8102);
        ((int)rows[2]).Should().Be(8103);
    }

    /// <summary>#540 OQ-540-1: a projection that uses the (string, int) constructor materializes
    /// through that constructor, not through the first-declared (int, string) one.</summary>
    [Fact]
    public void MultiCtorProjection_UsingSecondConstructor_ShouldMaterializeThroughThatConstructor()
    {
        var rows = Context.From<S3MatRow>()
            .Where(x => x.Id == 8102)
            .Select(x => new S3MatDiffOrder(x.Name, x.Id))
            .ToList();

        rows.Should().ContainSingle();
        rows[0].Origin.Should().Be("B(string,int)");
        rows[0].Id.Should().Be(8102);
        rows[0].Name.Should().Be("beta");
    }

    /// <summary>#540 OQ-540-1: a member-init projection beside a longer constructor assembles through
    /// the parameterless constructor the projection used, binding by member.</summary>
    [Fact]
    public void MemberInitMultiCtorProjection_ShouldBindByMemberThroughTheParameterlessConstructor()
    {
        var rows = Context.From<S3MatRow>()
            .Where(x => x.Id == 8102)
            .Select(x => new S3MatMemberInitMulti { Name = x.Name, Id = x.Id })
            .ToList();

        rows.Should().ContainSingle();
        rows[0].Origin.Should().Be("paramless");
        rows[0].Id.Should().Be(8102);
        rows[0].Name.Should().Be("beta");
    }

    /// <summary>Marker table of the projection facts.</summary>
    [SqlTable("s3_mat_row")]
    public sealed class S3MatRow
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("name")]
        public string? Name { get; set; }

        [Column("qty")]
        public int? Qty { get; set; }

        [Column("state")]
        [ValueConverter(typeof(EnumToStringConverter<S3MatState>))]
        public S3MatState State { get; set; }
    }

    /// <summary>Second table of the join projections.</summary>
    [SqlTable("s3_mat_alt")]
    public sealed class S3MatAlt
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("label")]
        public string? Label { get; set; }
    }

    /// <summary>Projection state stored as its name by the value converter.</summary>
    public enum S3MatState
    {
        Active,
        Closed,
    }

    /// <summary>Positional-constructor projection type.</summary>
    public sealed record S3MatRecordDto(int Id, string? Name);

    /// <summary>#541 F12: instance holder whose field shares the leaf name "threshold" with the parent capture.</summary>
    public sealed class S3MatThresholdHolder
    {
        public int threshold;
    }

    /// <summary>#541 F12: static holder whose field shares the leaf name "threshold" with the parent capture.</summary>
    public static class S3MatStaticThreshold
    {
        internal static int threshold = 8102;
    }

    /// <summary>#540: (int, string) declared first, (string, int) second; Origin records the ctor that ran.</summary>
    public sealed class S3MatDiffOrder
    {
        public S3MatDiffOrder(int id, string? name)
        {
            Id = id;
            Name = name;
            Origin = "A(int,string)";
        }

        public S3MatDiffOrder(string? name, int id)
        {
            Name = name;
            Id = id;
            Origin = "B(string,int)";
        }

        public string Origin { get; }
        public int Id { get; }
        public string? Name { get; }
    }

    /// <summary>#540: parameterless constructor beside a two-argument one; member-init uses the former.</summary>
    public sealed class S3MatMemberInitMulti
    {
        public S3MatMemberInitMulti() => Origin = "paramless";

        public S3MatMemberInitMulti(int id, string? name)
        {
            Id = id;
            Name = name;
            Origin = "2arg";
        }

        public string Origin { get; }
        public int Id { get; set; }
        public string? Name { get; set; }
    }

    /// <summary>Member-init projection type (parameterless constructor).</summary>
    public sealed class S3MatInitDto
    {
        public int Id { get; set; }

        public string? Name { get; set; }

        public int? Qty { get; set; }
    }
}
