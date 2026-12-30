using NextORM.Core;

namespace NextORM.Benchmark;

public class InMemoryDataRepository
{
    private readonly IDataSession _dataSession;

    public InMemoryDataRepository(IDataSession dataSession)
    {
        SimpleEntity = dataSession.From<SimpleEntity>();
        _dataSession = dataSession;
    }
    public EntityBuilder<SimpleEntity> SimpleEntity { get; set; }

    public IDataSession DataSession => _dataSession;
}