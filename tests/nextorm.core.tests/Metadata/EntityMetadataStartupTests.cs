using System.ComponentModel.DataAnnotations.Schema;
using System.Linq.Expressions;
using FluentAssertions;
using NextORM.Core;

namespace NextORM.Core.Tests.Metadata;

/// <summary>
/// The process-wide startup hook: registration without a context, deterministic startup cutoff,
/// exactly-once candidate configuration at every first publication, and a global filter effective
/// on the first applicable query. Every test uses its own entity type and resets the (internal)
/// startup registry, because the registry is process-wide by design; the collection runs without
/// parallelization so no other test can resolve metadata inside a registration window.
/// </summary>
[Collection("Query cache controls")] // reads/configures the process-wide metadata cache and startup registry
public sealed class EntityMetadataStartupTests : IDisposable
{
    public EntityMetadataStartupTests()
    {
        EntityMetadataStartup.ResetForTesting();
        DataContextCache.Clear();
    }

    public void Dispose()
    {
        EntityMetadataStartup.ResetForTesting();
        DataContextCache.Clear();
    }

    [Fact]
    public void StartupFilter_ShouldApplyOnFirstQuery_WithoutWarmUp()
    {
        var invocations = 0;
        EntityMetadataStartup.Register<StartupWidget>(builder =>
        {
            Interlocked.Increment(ref invocations);
            builder.HasQueryFilter(widget => !widget.IsDeleted);
        });

        using var ctx = new InMemoryDataContext();
        ctx.From<StartupWidget>().WithData(
        [
            new StartupWidget { Id = 1, IsDeleted = false },
            new StartupWidget { Id = 2, IsDeleted = true },
        ]);

        // The very first query both triggers the first publication and must already see the filter.
        ctx.From<StartupWidget>().Select(widget => widget.Id).ToList().Should().Equal(1);
        invocations.Should().Be(1);

        ctx.From<StartupWidget>().Select(widget => widget.Id).ToList().Should().Equal([1], "a cache hit must not rerun configuration");
        invocations.Should().Be(1);
    }

    [Fact]
    public void LateRegistration_ShouldThrowWithReason_AndLeaveMappingsUnchanged()
    {
        using var ctx = new InMemoryDataContext();
        ctx.From<StartupLateFirst>().Select(widget => widget.Id).ToList();

        var entityAct = () => EntityMetadataStartup.Register<StartupLateSecond>(builder => builder.HasQueryFilter(widget => widget.Id > 0));
        entityAct.Should().Throw<InvalidOperationException>()
            .WithMessage("*already been resolved*startup*");

        var globalAct = () => EntityMetadataStartup.Register(builder => { });
        globalAct.Should().Throw<InvalidOperationException>()
            .WithMessage("*already been resolved*");

        DataContextCache.Metadata.ContainsKey(typeof(StartupLateSecond)).Should().BeFalse(
            "a rejected late registration must not publish or alter any mapping");
    }

    [Fact]
    public void ReRegistrationSameScope_ShouldReplaceEarlierDelegate()
    {
        var firstInvocations = 0;
        var secondInvocations = 0;
        EntityMetadataStartup.Register<StartupReplacement>(builder =>
        {
            firstInvocations++;
            builder.HasQueryFilter("scoped", (widget, _) => !widget.IsDeleted);
        });
        EntityMetadataStartup.Register<StartupReplacement>(builder =>
        {
            secondInvocations++;
            builder.HasQueryFilter("scoped", (widget, _) => widget.Id == 7);
        });

        using var ctx = new InMemoryDataContext();
        ctx.From<StartupReplacement>().WithData(
        [
            new StartupReplacement { Id = 7, IsDeleted = true },
            new StartupReplacement { Id = 8, IsDeleted = false },
        ]);

        ctx.From<StartupReplacement>().Select(widget => widget.Id).ToList().Should().Equal([7],
            "only the replacement delegate's filter applies");
        firstInvocations.Should().Be(0);
        secondInvocations.Should().Be(1);
    }

    [Fact]
    public void GlobalAndEntityDelegates_ShouldRunInRegistrationOrder()
    {
        var order = new List<string>();
        Expression<Func<StartupOrdering, bool>> globalFilter = widget => !widget.IsDeleted;

        EntityMetadataStartup.Register<StartupOrdering>(builder => order.Add("entity"));
        EntityMetadataStartup.Register(builder =>
        {
            order.Add("global");
            builder.HasQueryFilter(globalFilter);
        });

        using var ctx = new InMemoryDataContext();
        ctx.From<StartupOrdering>().WithData(
        [
            new StartupOrdering { Id = 1, IsDeleted = false },
            new StartupOrdering { Id = 2, IsDeleted = true },
        ]);

        ctx.From<StartupOrdering>().Select(widget => widget.Id).ToList().Should().Equal(1);
        order.Should().Equal("entity", "global");
    }

    [Fact]
    public void RebuildAfterClear_ShouldConfigureFreshPublicationOnce_WithoutReopeningRegistration()
    {
        var invocations = 0;
        EntityMetadataStartup.Register<StartupRebuild>(builder =>
        {
            invocations++;
            builder.HasQueryFilter(widget => !widget.IsDeleted);
        });

        var provider = new DefaultEntityMetadataProvider();
        provider.GetMetadata(typeof(StartupRebuild), NextORM.Core.MappingVariant.Default);
        invocations.Should().Be(1);

        DataContextCache.Clear();
        var lateAct = () => EntityMetadataStartup.Register<StartupRebuild>(builder => { });
        lateAct.Should().Throw<InvalidOperationException>(
            "a rebuild must not reopen startup registration");

        provider.GetMetadata(typeof(StartupRebuild), NextORM.Core.MappingVariant.Default);
        invocations.Should().Be(2, "the fresh mapping after the clear is a new first publication, configured exactly once");

        provider.GetMetadata(typeof(StartupRebuild), NextORM.Core.MappingVariant.Default);
        invocations.Should().Be(2);
    }

    [Fact]
    public void ConcurrentFirstResolution_ShouldConfigureExactlyOnce()
    {
        var invocations = 0;
        EntityMetadataStartup.Register<StartupConcurrent>(builder =>
        {
            Interlocked.Increment(ref invocations);
            builder.HasQueryFilter(widget => !widget.IsDeleted);
        });

        var provider = new DefaultEntityMetadataProvider();
        var results = new IEntityMetadata[32];
        Parallel.For(0, results.Length, index => results[index] = provider.GetMetadata(typeof(StartupConcurrent), NextORM.Core.MappingVariant.Default));

        invocations.Should().Be(1);
        results.Should().OnlyContain(metadata => ReferenceEquals(metadata, results[0]));
    }

    [Fact]
    public void Candidate_ShouldSeeActualMapping_AndPreserveUntouchedDetails()
    {
        string? seenTable = null;
        var seenColumns = new List<string>();
        EntityMetadataCandidateBuilder<StartupDetailed>? captured = null;
        EntityMetadataStartup.Register<StartupDetailed>(builder =>
        {
            captured = builder;
            seenTable = builder.TableName;
            seenColumns.AddRange(builder.Properties.Select(property => property.ColumnName));
            builder.HasQueryFilter(widget => !widget.IsDeleted);
        });

        var published = new DefaultEntityMetadataProvider().GetMetadata(typeof(StartupDetailed), NextORM.Core.MappingVariant.Default);

        seenTable.Should().Be("startup_detailed");
        seenColumns.Should().Contain("full_name");
        published.TableName.Should().Be("startup_detailed");
        published.Properties.Select(property => property.ColumnName).Should().Contain("full_name");
        published.Filters.Should().ContainSingle();

        var frozenAct = () => captured!.HasQueryFilter(widget => widget.Id > 0);
        frozenAct.Should().Throw<InvalidOperationException>(
            "the candidate builder is only live during the delegate call, so the mapping cannot be replaced afterwards");
    }

    [Fact]
    public void NamedFilter_ShouldReplaceAndRemoveCandidateSlots()
    {
        Expression<Func<StartupNamedFilters, IDataContext, bool>> kept = (widget, _) => widget.Id > 0;
        Expression<Func<StartupNamedFilters, IDataContext, bool>> replacement = (widget, _) => widget.Id < 100;

        EntityMetadataStartup.Register(builder => builder.HasQueryFilter("slot", kept));
        EntityMetadataStartup.Register<StartupNamedFilters>(builder => builder.HasQueryFilter("slot", replacement));

        var published = new DefaultEntityMetadataProvider().GetMetadata(typeof(StartupNamedFilters), NextORM.Core.MappingVariant.Default);

        published.Filters.Should().ContainSingle();
        published.Filters[0].Key.Should().Be("slot");
        published.Filters[0].Lambda.Should().BeSameAs(replacement);
    }

    [Fact]
    public void FluentConfiguredPublication_ShouldAlsoReceiveStartupConfiguration()
    {
        var invocations = 0;
        EntityMetadataStartup.Register<StartupFluent>(builder =>
        {
            invocations++;
            builder.HasQueryFilter(widget => !widget.IsDeleted);
        });

        using var ctx = new InMemoryDataContext();
        ctx.From<StartupFluent>(mapping => mapping.HasQueryFilter(widget => widget.Id > 10)).WithData(
        [
            new StartupFluent { Id = 5, IsDeleted = false },
            new StartupFluent { Id = 15, IsDeleted = true },
            new StartupFluent { Id = 25, IsDeleted = false },
        ]);

        ctx.From<StartupFluent>().Select(widget => widget.Id).ToList().Should().Equal([25],
            "both the fluent filter and the startup filter apply from the first query");
        invocations.Should().Be(1);
    }

    [Fact]
    public void GeneratedFactoryRoute_ShouldConfigureCandidateBeforePublication()
    {
        var invocations = 0;
        EntityMetadataStartup.Register<StartupGeneratedManual>(builder =>
        {
            invocations++;
            builder.HasQueryFilter(widget => !widget.IsDeleted);
        });

        var registered = GeneratedEntityMetadata.Register(typeof(StartupGeneratedManual), () => new EntityMetadataDescriptor
        {
            TableName = "startup_generated_manual",
            TypeName = nameof(StartupGeneratedManual),
            Properties =
            [
                new EntityPropertyDescriptor { Property = typeof(StartupGeneratedManual).GetProperty(nameof(StartupGeneratedManual.Id))!, ColumnName = "id" },
                new EntityPropertyDescriptor { Property = typeof(StartupGeneratedManual).GetProperty(nameof(StartupGeneratedManual.IsDeleted))!, ColumnName = "is_deleted" },
            ],
        }.Build());
        registered.Should().BeTrue();

        var published = new DefaultEntityMetadataProvider().GetMetadata(typeof(StartupGeneratedManual), NextORM.Core.MappingVariant.Default);

        invocations.Should().Be(1);
        published.TableName.Should().Be("startup_generated_manual");
        published.Filters.Should().ContainSingle();
    }

    [Fact]
    public void AutoBuiltFallbackRoute_ShouldConfigureCandidateBeforePublication()
    {
        var invocations = 0;
        EntityMetadataStartup.Register<StartupSourceGenerated>(builder =>
        {
            invocations++;
            builder.HasQueryFilter(widget => !widget.IsDeleted);
        });

        // The in-repo source generator is an empty stub, so this entity resolves through the
        // reflective auto-built fallback; the startup delegate must apply before that publication.
        GeneratedEntityMetadata.TryGet(typeof(StartupSourceGenerated), out _).Should().BeFalse(
            "the source generator is a stub; this entity resolves through the auto-built fallback");

        using var ctx = new InMemoryDataContext();
        ctx.From<StartupSourceGenerated>().WithData(
        [
            new StartupSourceGenerated { Id = 1, IsDeleted = false },
            new StartupSourceGenerated { Id = 2, IsDeleted = true },
        ]);
        ctx.From<StartupSourceGenerated>().Select(widget => widget.Id).ToList().Should().Equal([1]);

        invocations.Should().Be(1);
        DataContextCache.Metadata[typeof(StartupSourceGenerated)].Filters.Should().ContainSingle();
    }

    [Fact]
    public void ScopedVariantAndTvpRoutes_ShouldConfigureEachPublicationOnce()
    {
        var invocations = 0;
        EntityMetadataStartup.Register<StartupScoped>(builder =>
        {
            invocations++;
            builder.HasQueryFilter(widget => !widget.IsDeleted);
        });

        var provider = new DefaultEntityMetadataProvider();
        provider.GetMetadata(typeof(StartupScoped), new NextORM.Core.MappingVariant("variant-a"));
        provider.GetMetadata(typeof(StartupScoped), new NextORM.Core.MappingVariant("variant-a"));
        invocations.Should().Be(1, "the scoped variant is one first publication");

        DataContextExtensions.ResolveMetadata(null, typeof(StartupScoped));
        DataContextExtensions.ResolveMetadata(null, typeof(StartupScoped));
        invocations.Should().Be(2, "the TVP auto cache is a separate first publication, configured exactly once");
    }

    [Fact]
    public void WithoutRegistration_Resolution_ShouldKeepExistingBehavior()
    {
        var provider = new DefaultEntityMetadataProvider();
        var first = provider.GetMetadata(typeof(StartupPlain), NextORM.Core.MappingVariant.Default);
        var second = provider.GetMetadata(typeof(StartupPlain), NextORM.Core.MappingVariant.Default);

        second.Should().BeSameAs(first);
        first.Filters.Should().BeEmpty();
        first.TableName.Should().Be(nameof(StartupPlain));
    }

    [Table("startup_widgets")]
    private sealed class StartupWidget
    {
        public int Id { get; set; }
        public bool IsDeleted { get; set; }
    }

    private sealed class StartupLateFirst
    {
        public int Id { get; set; }
    }

    private sealed class StartupLateSecond
    {
        public int Id { get; set; }
    }

    private sealed class StartupReplacement
    {
        public int Id { get; set; }
        public bool IsDeleted { get; set; }
    }

    private sealed class StartupOrdering
    {
        public int Id { get; set; }
        public bool IsDeleted { get; set; }
    }

    private sealed class StartupRebuild
    {
        public int Id { get; set; }
        public bool IsDeleted { get; set; }
    }

    private sealed class StartupConcurrent
    {
        public int Id { get; set; }
        public bool IsDeleted { get; set; }
    }

    [Table("startup_detailed")]
    private sealed class StartupDetailed
    {
        public int Id { get; set; }

        [Column("full_name")]
        public string? Name { get; set; }

        public bool IsDeleted { get; set; }
    }

    private sealed class StartupNamedFilters
    {
        public int Id { get; set; }
    }

    [Table("startup_fluent")]
    private sealed class StartupFluent
    {
        public int Id { get; set; }
        public bool IsDeleted { get; set; }
    }

    private sealed class StartupGeneratedManual
    {
        public int Id { get; set; }
        public bool IsDeleted { get; set; }
    }

    [Table("startup_source_generated")]
    private sealed class StartupSourceGenerated
    {
        public int Id { get; set; }
        public bool IsDeleted { get; set; }
    }

    private sealed class StartupScoped
    {
        public int Id { get; set; }
        public bool IsDeleted { get; set; }
    }

    private sealed class StartupPlain
    {
        public int Id { get; set; }
    }
}
