using System.Linq.Expressions;
using FluentAssertions;

namespace NextORM.Core.Tests;

public sealed class ImplicitStructLayoutTests
{
    [Fact]
    public void Builder_ImplicitStructLayoutWithoutPermission_MaterializesBoundMembers()
    {
        var row = Expression.Parameter(typeof(int[]), "row");
        SelectExpression[] columns =
        [
            new(typeof(int))
            {
                Index = 0,
                PropertyName = nameof(Projection.Second),
                MaterializerMember = typeof(Projection).GetProperty(nameof(Projection.Second)),
            },
            new(typeof(int))
            {
                Index = 1,
                PropertyName = nameof(Projection.First),
                MaterializerMember = typeof(Projection).GetProperty(nameof(Projection.First)),
            },
        ];

        var body = RowMaterializerBuilder.Build(typeof(Projection), row, columns, ignoreColumns: false,
            column => Expression.ArrayIndex(row, Expression.Constant(column.Index)));
        var materialize = Expression.Lambda<Func<int[], Projection>>(body, row).Compile();

        var result = materialize([23, 47]);

        result.First.Should().Be(47);
        result.Second.Should().Be(23);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Builder_ReadOnlyStructMember_RejectsUnsupportedLayout(bool legacySqlLayout)
    {
        var row = Expression.Parameter(typeof(int), "row");
        SelectExpression[] columns =
        [
            new(typeof(int))
            {
                PropertyName = nameof(Projection.ReadOnly),
                MaterializerMember = typeof(Projection).GetProperty(nameof(Projection.ReadOnly)),
            },
        ];

        var build = () => RowMaterializerBuilder.Build(typeof(Projection), row, columns, ignoreColumns: false,
            _ => row, allowImplicitStructMemberInit: legacySqlLayout);

        build.Should().Throw<QueryPreparationException>().WithMessage("*Cannot get ctor*Projection*");
    }

    public struct Projection
    {
        public int First { get; set; }

        public int Second { get; set; }

        public readonly int ReadOnly => First;
    }
}
