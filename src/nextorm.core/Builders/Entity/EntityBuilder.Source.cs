using System.Linq.Expressions;

namespace NextORM.Core;

public partial class EntityBuilder<TEntity>
{
    internal object? SourceQueryOptions { get; private set; }

    internal EntityBuilder<TEntity> WithSourceQueryOptions(object options)
    {
        var builder = Clone();
        builder.SourceQueryOptions = options;
        return builder;
    }

    private EntityBuilder<TEntity> AddSourceExpansion<TChild>(SourceDataContext source, LambdaExpression navigation,
        bool collection, EagerLoadMode mode, Func<IDataContext, EntityBuilder<TChild>>? childQuery)
    {
        if (mode != EagerLoadMode.Default)
            throw SourceDataContext.Unsupported();

        return WithSourceQueryOptions(source.AddExpansion(SourceQueryOptions, navigation, collection, childQuery));
    }
}
