namespace NextORM.Core.Tests;

public class InMemoryRepository
{
    private readonly IDataSession _dataSession;

    public InMemoryRepository(IDataSession dataSession)
    {
        SimpleEntity = dataSession.From<SimpleEntity>();
        AvgFixture = dataSession.From<AvgFixture>();
        _dataSession = dataSession;
    }
    public IDataSession DataSession => _dataSession;
    public EntityBuilder<SimpleEntity> SimpleEntity { get; set; }
    public EntityBuilder<AvgFixture> AvgFixture { get; set; }

}