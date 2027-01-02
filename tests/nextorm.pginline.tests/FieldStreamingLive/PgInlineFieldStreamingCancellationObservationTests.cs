using System.Diagnostics.Tracing;
using FluentAssertions;
using NextORM.Core;
using NextORM.Postgres;
using Xunit;

namespace NextORM.PgInline.Tests;

/// <summary>
/// S3 comparable-observation companion for
/// <c>PgInlineFieldStreamingTests.AsyncFieldReadCancelsWhileAwaitingLiveTransport</c>
/// (#673 pg673-fieldstream-compat). The existing test asserts that a pending provider read
/// surfaces <see cref="OperationCanceledException"/>; in CI it passed in the dedicated
/// pginline job but failed once in solution-wide mode for <c>nativeExecutor: False</c>
/// ("no exception was thrown"). This companion deliberately does NOT strengthen or weaken
/// that assertion and does not modify the existing test: it replays the same scenario
/// (same fixture size, same pending-read cancellation trigger, same public APIs — all
/// present on the pre-S2 anchor, no S2-only surface) and records the observed outcome
/// (canceled vs drained-to-completion, pending-read observation, characters read) to test
/// output, so baseline and candidate runs in CI can be compared condition-for-condition.
/// The only hard postcondition is the existing scenario's own one: after the pending read
/// ends either way, the reader is disposed and the next command on the same engine works.
/// Any exception other than <see cref="OperationCanceledException"/> still fails loudly.
/// </summary>
public sealed class PgInlineFieldStreamingCancellationObservationTests(ITestOutputHelper output)
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AsyncFieldReadCancellationOutcomeIsRecorded(bool nativeExecutor)
    {
        var token = TestContext.Current.CancellationToken;
        var dir = Directory.CreateTempSubdirectory("nextorm-pgi-field-");
        try
        {
            using var context = (PgInlineDataSession)new DataSessionBuilder()
                .UsePgInline(dir.FullName).CreateDataSession();
            var executor = context.Executor;
            executor.Execute("create view cancel_fixture as select repeat('a', 24000000) as note");
            using var trace = new FieldTrace();
            using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(token);
            string outcome;
            long charsAfterPrefix = 0;
            if (nativeExecutor)
            {
                var query = context.From("cancel_fixture").Select(row => row.GetTextReader("note"));
                await using var reader = await executor.StreamAsync(context, query, token);
                (await reader.ReadAsync(token)).Should().BeTrue();
                using var field = reader.Current;
                outcome = await ObservePendingRead(field, trace, cancellation, buffer => charsAfterPrefix += buffer);
            }
            else
            {
                var query = context.From("cancel_fixture").Select(row => row.GetString("note"));
                using var field = await query.ToTextReaderAsync(token);
                outcome = await ObservePendingRead(field, trace, cancellation, buffer => charsAfterPrefix += buffer);
            }

            var pendingObserved = trace.Events.Any(e => e.Kind == 4);
            output.WriteLine(
                $"pg673-fieldstream-observation: nativeExecutor={nativeExecutor} outcome={outcome} " +
                $"pendingObserved={pendingObserved} charsAfterPrefix={charsAfterPrefix} " +
                $"traceEvents={trace.Events.Count}");
            outcome.Should().BeOneOf("OperationCanceledException", "completed",
                "the recorded observation above is the comparison datum for baseline vs candidate");
            output.WriteLine("reader disposed; issuing next command");
            executor.Scalar<int>("select 42").Should().Be(42);
        }
        finally
        {
            dir.Delete(recursive: true);
        }
    }

    private async Task<string> ObservePendingRead(
        TextReader field, FieldTrace trace, CancellationTokenSource cancellation, Action<int> onRead)
    {
        var buffer = new char[64 * 1024];
        (await field.ReadAsync(buffer, cancellation.Token)).Should().BeGreaterThan(0);
        cancellation.IsCancellationRequested.Should().BeFalse();
        trace.OnPending = () => _ = cancellation.CancelAsync();
        try
        {
            int read;
            while ((read = await field.ReadAsync(buffer, cancellation.Token)) != 0)
                onRead(read);
            return "completed";
        }
        catch (OperationCanceledException)
        {
            return "OperationCanceledException";
        }
    }

    private sealed class FieldTrace : EventListener
    {
        internal readonly record struct Entry(int Kind, int Id, int Value);
        internal System.Collections.Concurrent.ConcurrentQueue<Entry> Events { get; } = new();
        internal Action? OnPending { get; set; }

        protected override void OnEventSourceCreated(EventSource eventSource)
        {
            if (eventSource.Name == "NextORM-PgInline-FieldStreaming")
                EnableEvents(eventSource, EventLevel.LogAlways);
        }

        protected override void OnEventWritten(EventWrittenEventArgs eventData)
        {
            if (eventData.EventId > 0)
                Events.Enqueue(new(eventData.EventId, (int)eventData.Payload![0]!,
                    eventData.Payload.Count > 2 ? (int)eventData.Payload[2]! : 0));
            if (eventData.EventId == 4)
                OnPending?.Invoke();
        }
    }
}
