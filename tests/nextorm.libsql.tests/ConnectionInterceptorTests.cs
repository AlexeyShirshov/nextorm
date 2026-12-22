using FluentAssertions;
using NextORM.Core;
using Xunit;

namespace NextORM.LibSql.Tests;

/// <summary>
/// DOB-003-LIBSQL (unit lane): a connection interceptor registered on the libSQL builder observes
/// the full opening lifecycle of the placeholder endpoint. The direct connection opens lazily, so
/// no server round trip happens here; executing a command against the endpoint stays live-only.
/// </summary>
public sealed class ConnectionInterceptorTests
{
    [Fact]
    public void ConnectionInterceptor_RaisesOpeningForTheLibSqlContext()
    {
        var interceptor = new RecordingConnectionInterceptor();
        using var context = (LibSqlDataContext)new DataContextBuilder()
            .UseLibSql("Data Source=http://localhost:1")
            .AddInterceptor(interceptor)
            .CreateDataContext();

        context.EnsureConnectionOpen();

        interceptor.Events.Should().Equal("opening", "opened");
        interceptor.LastEventData.DataContext.Should().BeSameAs(context);
        interceptor.LastEventData.Connection.Should().BeSameAs(context.GetConnection());
    }

    private sealed class RecordingConnectionInterceptor : IConnectionInterceptor
    {
        public List<string> Events { get; } = [];
        public ConnectionEventData LastEventData { get; private set; }

        public void ConnectionOpening(ConnectionEventData eventData)
        {
            Events.Add("opening");
            LastEventData = eventData;
        }

        public void ConnectionOpened(ConnectionEventData eventData) => Events.Add("opened");
    }
}
