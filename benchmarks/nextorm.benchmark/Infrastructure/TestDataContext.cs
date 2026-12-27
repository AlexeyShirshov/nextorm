using NextORM.Core;

namespace NextORM.Benchmark;

public class TestDataRepository
{
    private readonly IDataSession _dataSession;

    public TestDataRepository(IDataSession dataSession)
    {
        SimpleEntity = dataSession.From<SimpleEntity>();
        LargeEntity = dataSession.From<LargeEntity>();
        ComplexEntity = dataSession.From<ComplexEntity>();
        _dataSession = dataSession;
    }
    public EntityBuilder<SimpleEntity> SimpleEntity { get; set; }
    public EntityBuilder<LargeEntity> LargeEntity { get; set; }
    public EntityBuilder<ComplexEntity> ComplexEntity { get; set; }

    public IDataSession DataSession => _dataSession;
}