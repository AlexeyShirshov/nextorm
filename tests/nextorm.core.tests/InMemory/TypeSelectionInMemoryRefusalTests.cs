using FluentAssertions;
using NextORM.Core;

namespace NextORM.Core.Tests;

/// <summary>
/// #514: engine type selection is SQL-backed. The in-memory provider carries no SQL translation of
/// <c>OfType</c>/<c>Cast</c>, so both the builder/command entry points and native LINQ refuse with a
/// typed <see cref="NotSupportedException"/> instead of silently returning unselected rows.
/// </summary>
public class TypeSelectionInMemoryRefusalTests
{
    private static InMemoryDataContext CreateContext()
    {
        var ctx = new InMemoryDataContext();
        ctx.From<TypeSelectionMemoryPerson>().WithData(
        [
            new TypeSelectionMemoryPerson { Id = 1, Name = "Alice" },
            new TypeSelectionMemoryPerson { Id = 2, Name = null },
        ]);
        return ctx;
    }

    [Fact]
    public void BuilderOfType_RefusesOnInMemory()
    {
        using var ctx = CreateContext();

        FluentActions.Invoking(() => ctx.From<TypeSelectionMemoryPerson>().OfType<TypeSelectionMemoryPerson>())
            .Should().Throw<NotSupportedException>()
            .WithMessage("*SQL providers only*");
    }

    [Fact]
    public void CommandCast_RefusesOnInMemory()
    {
        using var ctx = CreateContext();

        FluentActions.Invoking(() => ctx.From<TypeSelectionMemoryPerson>().ToCommand().Cast<object>())
            .Should().Throw<NotSupportedException>()
            .WithMessage("*SQL providers only*");
    }

    [Fact]
    public void LinqOfType_RefusesOnInMemory()
    {
        using var ctx = CreateContext();

        FluentActions.Invoking(() => ctx.From<TypeSelectionMemoryPerson>().AsQueryable().OfType<TypeSelectionMemoryPerson>())
            .Should().Throw<NotSupportedException>()
            .WithMessage("*SQL providers only*");
    }

    public class TypeSelectionMemoryPerson
    {
        public int Id { get; set; }
        public string? Name { get; set; }
    }
}
