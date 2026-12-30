using NextORM.Core;

namespace NextORM.Integration.Tests;

public class TestDataRepository(IDataSession dataSession)
{
    private readonly IDataSession _dataSession = dataSession;

    public EntityBuilder<ISimpleEntity> SimpleEntity { get; } = dataSession.From<ISimpleEntity>();
    public EntityBuilder<IComplexEntity> ComplexEntity { get; } = dataSession.From<IComplexEntity>();
    public EntityBuilder<IAvgFixture> AvgFixture { get; } = dataSession.From<IAvgFixture>();
    public EntityBuilder<BinaryEntity> BinaryEntity { get; } = dataSession.From<BinaryEntity>();
    public EntityBuilder<LobEntity> LobEntity { get; } = dataSession.From<LobEntity>();
    public EntityBuilder<IArrayEntity> ArrayEntity { get; } = dataSession.From<IArrayEntity>();
    public EntityBuilder<SimpleEntity> SimpleEntityAsClass { get; } = dataSession.From<SimpleEntity>();
    public EntityBuilder<AliasOrder> AliasOrder { get; } = dataSession.From<AliasOrder>();
    public EntityBuilder<AliasPerson> AliasPerson { get; } = dataSession.From<AliasPerson>();

    public IDataSession DataSession => _dataSession;

    public EntityBuilder From(string table) => ((DataSession)_dataSession).From(table);
    public EntityBuilder<TResult> From<TResult>(QueryCommand<TResult> query) => _dataSession.From(query);
    public EntityBuilder<TResult> From<TResult>(EntityBuilder<TResult> builder) => _dataSession.From(builder);
}
