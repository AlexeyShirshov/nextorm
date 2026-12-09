using FluentAssertions;
using Microsoft.Extensions.Logging;
using NextORM.Core;
using Xunit;

namespace NextORM.LibSql.Tests;

public sealed class ConnectionLoggingTests
{
    [Theory]
    [InlineData("")]
    [InlineData(";Replica Path=replica.db")]
    public void DebugConnectionCreationDoesNotLogAuthToken(string replicaOption)
    {
        var marker = Guid.NewGuid().ToString("N");
        var logger = new ConnectionLogger(marker);
        using var factory = LoggerFactory.Create(logging => logging.SetMinimumLevel(LogLevel.Debug).AddProvider(logger));
        using var context = (LibSqlDataContext)new DataContextBuilder()
            .UseLoggerFactory(factory)
            .LogSensitiveData(true)
            .UseLibSql($"Data Source=http://localhost:1;Auth Token={marker}{replicaOption}")
            .CreateDataContext();

        _ = context.GetConnection();

        logger.CreationEvents.Should().Be(1);
        logger.MarkerPresent.Should().BeFalse("the Debug connection creation event must not expose the token");
    }

    private sealed class ConnectionLogger(string marker) : ILoggerProvider, ILogger
    {
        public int CreationEvents { get; private set; }
        public bool MarkerPresent { get; private set; }

        public ILogger CreateLogger(string categoryName) => this;
        public void Dispose() { }
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => logLevel == LogLevel.Debug;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (logLevel != LogLevel.Debug)
                return;

            var message = formatter(state, exception);
            if (message.StartsWith("Creating connection", StringComparison.Ordinal))
                CreationEvents++;

            MarkerPresent |= message.Contains(marker, StringComparison.Ordinal)
                || (state is IEnumerable<KeyValuePair<string, object?>> fields
                    && fields.Any(field => field.Value is string value && value.Contains(marker, StringComparison.Ordinal)));
        }
    }
}
