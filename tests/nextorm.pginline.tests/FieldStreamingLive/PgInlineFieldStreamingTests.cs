using System.Data;
using System.Diagnostics.Tracing;
using System.Reflection;
using System.Text;
using FluentAssertions;
using NextORM.Core;
using NextORM.Postgres;
using Xunit;

namespace NextORM.PgInline.Tests;

public sealed class PgInlineFieldStreamingTests(ITestOutputHelper output)
{
    private const int Repeats = 70000;
    private const string Piece = "Ж😀";
    private static readonly byte[] ExpectedBinary = Enumerable.Repeat(new byte[] { 0, 255, 225 }, Repeats)
        .SelectMany(static x => x).ToArray();
    private static readonly string ExpectedText = string.Concat(Enumerable.Repeat(Piece, Repeats));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UsePgInline_SequentialBinaryReaderReturnsForwardOnlyField(bool asynchronous)
    {
        using var trace = new FieldTrace();
        var token = TestContext.Current.CancellationToken;
        var dir = Directory.CreateTempSubdirectory("nextorm-pgi-field-");
        try
        {
            using var context = (PgInlineDataSession)new DataSessionBuilder()
                .UsePgInline(dir.FullName).CreateDataSession();
            SeedBinary(context.Executor, "decode");
            using var connection = new PgInlineDbConnection(context.Executor);
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "select decode from stream_fixture";
            using var reader = asynchronous
                ? await command.ExecuteReaderAsync(CommandBehavior.SequentialAccess, token)
                : command.ExecuteReader(CommandBehavior.SequentialAccess);
            (asynchronous ? await reader.ReadAsync(token) : reader.Read()).Should().BeTrue();
            using var field = reader.GetStream(0);
            field.CanSeek.Should().BeFalse("a sequential PgInline field must not expose a materialized seekable buffer");
            var prefix = new byte[3];
            (asynchronous ? await field.ReadAsync(prefix, token) : field.Read(prefix)).Should().Be(3);
            prefix.Should().Equal(0, 255, 225);
            var before = trace.Events.Count;
            await CheckBinary(field, prefix, asynchronous, token);
            ReportTransport(trace, before, binary: true);
            reader.Close();
            context.Engine.Scalar<long>("select last_value from stream_exec").Should().Be(1);
        }
        finally
        {
            dir.Delete(recursive: true);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Executor_ProjectedBinaryStreamReturnsForwardOnlyField(bool asynchronous)
    {
        using var trace = new FieldTrace();
        var token = TestContext.Current.CancellationToken;
        var dir = Directory.CreateTempSubdirectory("nextorm-pgi-field-");
        try
        {
            using var executor = new PgInlinePostgresExecutor(dir.FullName);
            using var context = new PgInlineDataSession(executor, new DataSessionBuilder());
            SeedBinary(executor, "payloadx");
            var query = context.From("stream_fixture").Select(row => row.GetStream("payloadx"));
            using var reader = asynchronous
                ? await executor.StreamAsync(context, query, token)
                : executor.Stream(context, query);
            (asynchronous ? await reader.ReadAsync(token) : reader.Read()).Should().BeTrue();
            using var field = reader.Current;
            field.CanSeek.Should().BeFalse("a PgInline LOB projection must not expose a materialized seekable buffer");
            var prefix = new byte[3];
            (asynchronous ? await field.ReadAsync(prefix, token) : field.Read(prefix)).Should().Be(3);
            prefix.Should().Equal(0, 255, 225);
            var before = trace.Events.Count;
            await CheckBinary(field, prefix, asynchronous, token);
            ReportTransport(trace, before, binary: true);
            reader.Dispose();
            executor.Scalar<long>("select last_value from stream_exec").Should().Be(1);
        }
        finally
        {
            dir.Delete(recursive: true);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UsePgInline_FluentBinaryTerminalLeavesBufferedToListUnchanged(bool asynchronous)
    {
        var token = TestContext.Current.CancellationToken;
        var dir = Directory.CreateTempSubdirectory("nextorm-pgi-field-");
        try
        {
            using var context = (PgInlineDataSession)new DataSessionBuilder()
                .UsePgInline(dir.FullName).CreateDataSession();
            SeedBinary(context.Executor, "payloadx");
            var query = context.From("stream_fixture").Select(row => row.GetBytes("payloadx"));
            using (var field = asynchronous ? await query.ToStreamAsync(token) : query.ToStream())
            {
                field.CanSeek.Should().BeFalse();
                var prefix = new byte[3];
                (asynchronous ? await field.ReadAsync(prefix, token) : field.Read(prefix)).Should().Be(3);
                prefix.Should().Equal(0, 255, 225);
            }
            context.Engine.Scalar<long>("select last_value from stream_exec").Should().Be(1);
            query.ToList().Should().ContainSingle().Which.Should().Equal(ExpectedBinary);
        }
        finally
        {
            dir.Delete(recursive: true);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UsePgInline_FluentTextTerminalStreamsAndLeavesContextUsable(bool asynchronous)
    {
        using var trace = new FieldTrace();
        var token = TestContext.Current.CancellationToken;
        var dir = Directory.CreateTempSubdirectory("nextorm-pgi-field-");
        try
        {
            using var context = (PgInlineDataSession)new DataSessionBuilder()
                .UsePgInline(dir.FullName).CreateDataSession();
            SeedText(context.Executor);
            var query = context.From("stream_fixture").Select(row => row.GetString("note"));
            using (var field = asynchronous ? await query.ToTextReaderAsync(token) : query.ToTextReader())
            {
                output.WriteLine("UsePgInline text client reading");
                await CheckText(field, asynchronous, token, trace);
            }
            context.Engine.Scalar<long>("select last_value from stream_exec").Should().Be(1);
            query.ToList().Should().Equal(ExpectedText);
        }
        finally
        {
            dir.Delete(recursive: true);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UsePgInline_FluentBinaryStream_ReleasesAtEofInsideCallerTransaction(bool asynchronous)
    {
        var token = TestContext.Current.CancellationToken;
        var dir = Directory.CreateTempSubdirectory("nextorm-pgi-field-");
        try
        {
            using var context = (PgInlineDataSession)new DataSessionBuilder()
                .UsePgInline(dir.FullName).CreateDataSession();
            context.Executor.Execute("create table stream_tx_fixture (id integer, payload bytea)");
            var transactions = (ITransactionManager)context;
            await using var transaction = asynchronous
                ? await transactions.BeginTransactionAsync(token)
                : transactions.BeginTransaction();
            context.Executor.Execute("insert into stream_tx_fixture values (1, decode('00ff', 'hex'))");
            var query = context.From("stream_tx_fixture").Select(row => row.GetBytes("payload"));
            var field = asynchronous ? await query.ToStreamAsync(token) : query.ToStream();

            using var received = new MemoryStream();
            if (asynchronous)
                await field.CopyToAsync(received, token);
            else
                field.CopyTo(received);

            received.ToArray().Should().Equal(0, 0xFF);
            field.CanRead.Should().BeFalse("reaching end-of-stream releases the stream resources without waiting for Dispose");
            field.ReadByte().Should().Be(-1, "reads after exhaustion keep reporting end-of-stream");
            // No Dispose yet: the borrowed session and the caller's transaction must still serve commands.
            context.From("stream_tx_fixture").Where(row => row.GetInt32("id") == 1).Select(row => row.GetInt32("id"))
                .ToList().Should().Equal(1);
            field.Dispose();
            field.Dispose();

            if (asynchronous)
                await transaction.CommitAsync(token);
            else
                transaction.Commit();
        }
        finally
        {
            dir.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task UsePgInline_FluentTextReader_ReleasesAtEofInsideCallerTransaction()
    {
        var token = TestContext.Current.CancellationToken;
        var dir = Directory.CreateTempSubdirectory("nextorm-pgi-field-");
        try
        {
            using var context = (PgInlineDataSession)new DataSessionBuilder()
                .UsePgInline(dir.FullName).CreateDataSession();
            context.Executor.Execute("create table stream_tx_text (id integer, note text)");
            var transactions = (ITransactionManager)context;
            await using var transaction = await transactions.BeginTransactionAsync(token);
            context.Executor.Execute("insert into stream_tx_text values (1, 'tx-text')");
            var query = context.From("stream_tx_text").Select(row => row.GetString("note"));
            var field = await query.ToTextReaderAsync(token);

            (await field.ReadToEndAsync(token)).Should().Be("tx-text");
            field.Read().Should().Be(-1, "reads after exhaustion keep reporting end-of-stream");
            // No Dispose yet: the borrowed session and the caller's transaction must still serve commands.
            context.From("stream_tx_text").Where(row => row.GetInt32("id") == 1).Select(row => row.GetInt32("id"))
                .ToList().Should().Equal(1);
            field.Dispose();

            await transaction.RollbackAsync(token);
            query.ToList().Should().BeEmpty("the caller-owned transaction was still open to roll back");
        }
        finally
        {
            dir.Delete(recursive: true);
        }
    }

    [Fact]
    public void UsePgInline_FluentBinaryStream_EarlyDisposeInsideCallerTransactionReleasesAndKeepsTransaction()
    {
        var dir = Directory.CreateTempSubdirectory("nextorm-pgi-field-");
        try
        {
            using var context = (PgInlineDataSession)new DataSessionBuilder()
                .UsePgInline(dir.FullName).CreateDataSession();
            context.Executor.Execute("create table stream_tx_early (id integer, payload bytea)");
            var transactions = (ITransactionManager)context;
            using var transaction = transactions.BeginTransaction();
            context.Executor.Execute("insert into stream_tx_early values (1, decode('abcd', 'hex'))");
            var field = context.From("stream_tx_early").Select(row => row.GetBytes("payload")).ToStream();

            field.ReadByte().Should().Be(0xAB);
            field.Dispose();
            // Early release frees the reading resources but not the caller's transaction.
            context.From("stream_tx_early").Where(row => row.GetInt32("id") == 1).Select(row => row.GetInt32("id"))
                .ToList().Should().Equal(1);
            transaction.Commit();
        }
        finally
        {
            dir.Delete(recursive: true);
        }
    }

    [Fact]
    public void UsePgInline_FluentStream_ZeroRowsAtOpenReleasesInsideCallerTransaction()
    {
        var dir = Directory.CreateTempSubdirectory("nextorm-pgi-field-");
        try
        {
            using var context = (PgInlineDataSession)new DataSessionBuilder()
                .UsePgInline(dir.FullName).CreateDataSession();
            context.Executor.Execute("create table stream_tx_zero (id integer, payload bytea, note text)");
            var transactions = (ITransactionManager)context;
            using var transaction = transactions.BeginTransaction();
            context.Executor.Execute("insert into stream_tx_zero values (1, decode('01', 'hex'), 'one')");

            context.From("stream_tx_zero").Where(row => row.GetInt32("id") == 999)
                .Select(row => row.GetBytes("payload")).ToStream().Should().BeSameAs(Stream.Null);
            context.From("stream_tx_zero").Where(row => row.GetInt32("id") == 999)
                .Select(row => row.GetString("note")).ToTextReader().Should().BeSameAs(TextReader.Null);
            // Zero rows at open release immediately and leave the caller's transaction usable.
            context.From("stream_tx_zero").Where(row => row.GetInt32("id") == 1).Select(row => row.GetInt32("id"))
                .ToList().Should().Equal(1);
            transaction.Rollback();
        }
        finally
        {
            dir.Delete(recursive: true);
        }
    }

    [Fact]
    public void PgInlineResolvedVersion_ReportsResolvedPackageVersionInTestOutput()
    {
        var packageAssembly = typeof(global::PgInline.PgResult).Assembly;
        var packageInformationalVersion = packageAssembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        var packageVersion = packageInformationalVersion ?? packageAssembly.GetName().Version?.ToString();
        var productAssembly = typeof(PgInlineDataSession).Assembly;
        var productInformationalVersion = productAssembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        output.WriteLine(
            $"PG672_VERSION_STAND packageAssembly={packageAssembly.FullName}; " +
            $"informationalVersion={packageInformationalVersion}; version={packageAssembly.GetName().Version}; " +
            $"location={packageAssembly.Location}");
        output.WriteLine(
            $"PG672_VERSION_STAND productAssembly={productAssembly.FullName}; " +
            $"informationalVersion={productInformationalVersion}; version={productAssembly.GetName().Version}; " +
            $"location={productAssembly.Location}");
        packageAssembly.GetName().Name.Should().Be("PgInline");
        packageVersion.Should().StartWith("0.1.13",
            "the assembly resolved beside the embedded live tests in this run must be the pinned PgInline 0.1.13");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UsePgInline_FluentBinaryStream_PrefixBeforeRemainderReleasesAtEofInsideCallerTransaction(bool asynchronous)
    {
        var token = TestContext.Current.CancellationToken;
        var dir = Directory.CreateTempSubdirectory("nextorm-pgi-field-");
        try
        {
            using var context = (PgInlineDataSession)new DataSessionBuilder()
                .UsePgInline(dir.FullName).CreateDataSession();
            context.Executor.Execute("create table stream_tx_ownership (id integer, payload bytea)");
            var transactions = (ITransactionManager)context;
            await using var transaction = asynchronous
                ? await transactions.BeginTransactionAsync(token)
                : transactions.BeginTransaction();
            // The row is the caller's uncommitted work until the owner commits below.
            context.Executor.Execute("insert into stream_tx_ownership values (1, decode(repeat('00ffe1', 70000), 'hex'))");
            using var trace = new FieldTrace();
            var query = context.From("stream_tx_ownership").Select(row => row.GetBytes("payload"));
            var field = asynchronous ? await query.ToStreamAsync(token) : query.ToStream();
            field.CanSeek.Should().BeFalse("a sequential PgInline field must not expose a materialized seekable buffer");
            var prefix = new byte[3];
            (asynchronous ? await field.ReadAsync(prefix, token) : field.Read(prefix)).Should().Be(3);
            prefix.Should().Equal(0, 255, 225);
            var before = trace.Events.Count;
            await CheckBinary(field, prefix, asynchronous, token);
            ReportTransport(trace, before, binary: true);
            field.CanRead.Should().BeFalse("reaching end-of-stream releases the stream resources without waiting for Dispose");
            field.ReadByte().Should().Be(-1, "reads after exhaustion keep reporting end-of-stream");
            // No Dispose yet: the borrowed session and the caller's transaction must still serve commands.
            context.From("stream_tx_ownership").Where(row => row.GetInt32("id") == 1).Select(row => row.GetInt32("id"))
                .ToList().Should().Equal(1);
            field.Dispose();
            field.Dispose();
            if (asynchronous)
                await transaction.CommitAsync(token);
            else
                transaction.Commit();
            // The owner's commit makes the in-transaction row visible afterwards.
            context.From("stream_tx_ownership").Where(row => row.GetInt32("id") == 1).Select(row => row.GetInt32("id"))
                .ToList().Should().Equal(1);
        }
        finally
        {
            dir.Delete(recursive: true);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UsePgInline_FluentBinaryStream_EofInsideCallerTransactionKeepsTransactionUntilOwnerRollback(bool asynchronous)
    {
        var token = TestContext.Current.CancellationToken;
        var dir = Directory.CreateTempSubdirectory("nextorm-pgi-field-");
        try
        {
            using var context = (PgInlineDataSession)new DataSessionBuilder()
                .UsePgInline(dir.FullName).CreateDataSession();
            context.Executor.Execute("create table stream_tx_eof_oracle (id integer, payload bytea)");
            var transactions = (ITransactionManager)context;
            await using var transaction = asynchronous
                ? await transactions.BeginTransactionAsync(token)
                : transactions.BeginTransaction();
            // The row is the caller's uncommitted work until the owner rolls back below.
            context.Executor.Execute("insert into stream_tx_eof_oracle values (1, decode(repeat('00ffe1', 70000), 'hex'))");
            using var trace = new FieldTrace();
            var query = context.From("stream_tx_eof_oracle").Select(row => row.GetBytes("payload"));
            var field = asynchronous ? await query.ToStreamAsync(token) : query.ToStream();
            field.CanSeek.Should().BeFalse("a sequential PgInline field must not expose a materialized seekable buffer");
            var prefix = new byte[3];
            (asynchronous ? await field.ReadAsync(prefix, token) : field.Read(prefix)).Should().Be(3);
            prefix.Should().Equal(0, 255, 225);
            var before = trace.Events.Count;
            await CheckBinary(field, prefix, asynchronous, token);
            ReportTransport(trace, before, binary: true);
            field.CanRead.Should().BeFalse("reaching end-of-stream releases the stream resources without waiting for Dispose");
            field.ReadByte().Should().Be(-1, "reads after exhaustion keep reporting end-of-stream");
            // Oracle insert, still before Dispose and before any owner ending: only a
            // transaction that EOF left active and caller-owned can accept this row and
            // later lose both rows to the owner's rollback. A premature commit or
            // replacement at EOF would leave row 1 already committed, so the rollback
            // below could not make both rows absent.
            context.Executor.Execute("insert into stream_tx_eof_oracle values (2, decode('01', 'hex'))");
            context.From("stream_tx_eof_oracle").Select(row => row.GetInt32("id")).ToList()
                .Should().BeEquivalentTo(new[] { 1, 2 });
            field.Dispose();
            field.Dispose();
            if (asynchronous)
                await transaction.RollbackAsync(token);
            else
                transaction.Rollback();
            context.From("stream_tx_eof_oracle").Select(row => row.GetInt32("id")).ToList()
                .Should().BeEmpty("both rows were only the caller's uncommitted transaction work");
        }
        finally
        {
            dir.Delete(recursive: true);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UsePgInline_FluentBinaryStream_EarlyDisposeInsideCallerTransactionKeepsSameTransactionUntilOwnerRollback(bool asynchronous)
    {
        var token = TestContext.Current.CancellationToken;
        var dir = Directory.CreateTempSubdirectory("nextorm-pgi-field-");
        try
        {
            using var context = (PgInlineDataSession)new DataSessionBuilder()
                .UsePgInline(dir.FullName).CreateDataSession();
            context.Executor.Execute("create table stream_tx_early_ownership (id integer, payload bytea)");
            var transactions = (ITransactionManager)context;
            await using var transaction = asynchronous
                ? await transactions.BeginTransactionAsync(token)
                : transactions.BeginTransaction();
            context.Executor.Execute("insert into stream_tx_early_ownership values (1, decode(repeat('00ffe1', 70000), 'hex'))");
            var query = context.From("stream_tx_early_ownership").Select(row => row.GetBytes("payload"));
            var field = asynchronous ? await query.ToStreamAsync(token) : query.ToStream();
            var prefix = new byte[3];
            (asynchronous ? await field.ReadAsync(prefix, token) : field.Read(prefix)).Should().Be(3);
            prefix.Should().Equal(0, 255, 225);
            field.Dispose();
            // Early release frees the reading resources only: the same session and the caller's
            // still-open transaction must serve the uncommitted row and accept new work. A
            // close/reopen at Dispose would have ended the transaction and lost row 1.
            context.From("stream_tx_early_ownership").Where(row => row.GetInt32("id") == 1).Select(row => row.GetInt32("id"))
                .ToList().Should().Equal(1);
            context.Executor.Execute("insert into stream_tx_early_ownership values (2, decode('01', 'hex'))");
            context.From("stream_tx_early_ownership").Select(row => row.GetInt32("id")).ToList()
                .Should().BeEquivalentTo(new[] { 1, 2 });
            if (asynchronous)
                await transaction.RollbackAsync(token);
            else
                transaction.Rollback();
            context.From("stream_tx_early_ownership").Select(row => row.GetInt32("id")).ToList()
                .Should().BeEmpty("both rows were only the caller's uncommitted transaction work");
        }
        finally
        {
            dir.Delete(recursive: true);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Executor_TextTerminalStreamsAndLeavesContextUsable(bool asynchronous)
    {
        using var trace = new FieldTrace();
        var token = TestContext.Current.CancellationToken;
        var dir = Directory.CreateTempSubdirectory("nextorm-pgi-field-");
        try
        {
            using var executor = new PgInlinePostgresExecutor(dir.FullName);
            using var context = new PgInlineDataSession(executor, new DataSessionBuilder());
            SeedText(executor);
            var query = context.From("stream_fixture").Select(row => row.GetTextReader("note"));
            using (var reader = asynchronous ? await executor.StreamAsync(context, query, token) : executor.Stream(context, query))
            {
                (asynchronous ? await reader.ReadAsync(token) : reader.Read()).Should().BeTrue();
                using var field = reader.Current;
                output.WriteLine("PgInlinePostgresExecutor text client reading");
                await CheckText(field, asynchronous, token, trace);
                (asynchronous ? await reader.ReadAsync(token) : reader.Read()).Should().BeFalse();
            }
            executor.Scalar<long>("select last_value from stream_exec").Should().Be(1);
            executor.ToList(context, context.From("stream_fixture").Select(row => row.GetString("note")))
                .Should().Equal(ExpectedText);
        }
        finally
        {
            dir.Delete(recursive: true);
        }
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task UsePgInline_SequentialReaderDistinguishesNullAndEmptyAndDoesNotCloseTransaction(
        bool asynchronous, bool text)
    {
        var token = TestContext.Current.CancellationToken;
        var dir = Directory.CreateTempSubdirectory("nextorm-pgi-field-");
        try
        {
            using var context = (PgInlineDataSession)new DataSessionBuilder()
                .UsePgInline(dir.FullName).CreateDataSession();
            using var connection = new PgInlineDbConnection(context.Executor);
            connection.Open();
            await using var transaction = asynchronous ? await connection.BeginTransactionAsync(token) : connection.BeginTransaction();
            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = text
                ? "select x from (values (1, null::text), (2, ''::text), (3, repeat('ab', 200000))) as t(i,x) order by i"
                : "select x from (values (1, null::bytea), (2, ''::bytea), " +
                  "(3, decode(repeat('6162', 200000), 'hex'))) as t(i,x) order by i";
            await using (var reader = asynchronous
                ? await command.ExecuteReaderAsync(CommandBehavior.SequentialAccess, token)
                : command.ExecuteReader(CommandBehavior.SequentialAccess))
            {
                (asynchronous ? await reader.ReadAsync(token) : reader.Read()).Should().BeTrue();
                reader.IsDBNull(0).Should().BeTrue();
                (asynchronous ? await reader.ReadAsync(token) : reader.Read()).Should().BeTrue();
                reader.IsDBNull(0).Should().BeFalse();
                CheckFirstFieldUnit(reader, text, -1);
                (asynchronous ? await reader.ReadAsync(token) : reader.Read()).Should().BeTrue();
                CheckFirstFieldUnit(reader, text, 'a');
            }
            connection.State.Should().Be(ConnectionState.Open);
            command.CommandText = "select 42";
            (asynchronous ? await command.ExecuteScalarAsync(token) : command.ExecuteScalar()).Should().Be(42);
            if (asynchronous)
                await transaction.RollbackAsync(token);
            else
                transaction.Rollback();
        }
        finally
        {
            dir.Delete(recursive: true);
        }
    }

    private static void CheckFirstFieldUnit(System.Data.Common.DbDataReader reader, bool text, int expected)
    {
        if (text)
        {
            using var field = reader.GetTextReader(0);
            field.Read().Should().Be(expected);
        }
        else
        {
            using var field = reader.GetStream(0);
            field.ReadByte().Should().Be(expected);
        }
    }

    [Fact]
    public void UsePgInline_SequentialReaderRejectsIncompatibleResultShape()
    {
        var dir = Directory.CreateTempSubdirectory("nextorm-pgi-field-");
        try
        {
            using var context = (PgInlineDataSession)new DataSessionBuilder()
                .UsePgInline(dir.FullName).CreateDataSession();
            using var connection = new PgInlineDbConnection(context.Executor);
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "select 'one'::text, 'two'::text";
            FluentActions.Invoking(() => command.ExecuteReader(CommandBehavior.SequentialAccess))
                .Should().Throw<NotSupportedException>().WithMessage("*one bytea or text-family*");
            using var ordinary = command.ExecuteReader();
            ordinary.Read().Should().BeTrue();
            ordinary.GetString(0).Should().Be("one");
            ordinary.GetString(1).Should().Be("two");
        }
        finally
        {
            dir.Delete(recursive: true);
        }
    }

    [Fact]
    public void UsePgInline_OrdinaryMultiColumnCsvDoesNotEnableFieldReader()
    {
        var dir = Directory.CreateTempSubdirectory("nextorm-pgi-field-");
        try
        {
            using var context = (PgInlineDataSession)new DataSessionBuilder()
                .UsePgInline(dir.FullName).CreateDataSession();
            context.Executor.Execute("create table csv_fixture (id integer, note text)");
            context.Executor.Execute("insert into csv_fixture values (42, 'hello')");
            using var csv = new MemoryStream();
            context.From("csv_fixture").Select(row => new { Id = row.GetInt32("id"), Note = row.GetString("note") })
                .WriteCsv(csv, null, TestContext.Current.CancellationToken);
            Encoding.UTF8.GetString(csv.ToArray()).Should().Contain("42,hello");
        }
        finally
        {
            dir.Delete(recursive: true);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AsyncFieldReadCancelsWhileAwaitingLiveTransport(bool nativeExecutor)
    {
        var token = TestContext.Current.CancellationToken;
        output.WriteLine("opening embedded context");
        var dir = Directory.CreateTempSubdirectory("nextorm-pgi-field-");
        try
        {
            using var context = (PgInlineDataSession)new DataSessionBuilder()
                .UsePgInline(dir.FullName).CreateDataSession();
            var executor = context.Executor;
            executor.Execute("create view cancel_fixture as select repeat('a', 24000000) as note");
            using var trace = new FieldTrace();
            using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(token);
            output.WriteLine("opening streaming terminal");
            if (nativeExecutor)
            {
                var query = context.From("cancel_fixture").Select(row => row.GetTextReader("note"));
                await using var reader = await executor.StreamAsync(context, query, token);
                (await reader.ReadAsync(token)).Should().BeTrue();
                using var field = reader.Current;
                await CancelPendingRead(field, trace, cancellation);
            }
            else
            {
                var query = context.From("cancel_fixture").Select(row => row.GetString("note"));
                using var field = await query.ToTextReaderAsync(token);
                await CancelPendingRead(field, trace, cancellation);
            }
            output.WriteLine("reader disposed; issuing next command");
            executor.Scalar<int>("select 42").Should().Be(42);
        }
        finally
        {
            dir.Delete(recursive: true);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Executor_StreamsLobAfterScalarAndRetainsCallerOwnedTransaction(bool asynchronous)
    {
        var token = TestContext.Current.CancellationToken;
        var dir = Directory.CreateTempSubdirectory("nextorm-pgi-field-");
        try
        {
            using var executor = new PgInlinePostgresExecutor(dir.FullName);
            using var context = new PgInlineDataSession(executor, new DataSessionBuilder());
            executor.Execute("create table stream_fixture (id integer, note text, payload bytea)");
            executor.Execute("insert into stream_fixture values " +
                "(1, 'before', null), (2, 'before', ''::bytea), (3, 'before', decode(repeat('6162', 200000), 'hex'))");
            executor.Execute("create view ordered_fixture as select * from stream_fixture order by id");
            var query = context.From("ordered_fixture")
                .Select(row => new { Id = row.GetInt32("id"), Note = row.GetString("note"), Value = row.GetStream("payload") });
            await using var transaction = asynchronous ? await executor.BeginNativeTransactionAsync() : executor.BeginNativeTransaction();
            await using (var rows = asynchronous
                ? await executor.StreamAsync(context, query, transaction, token)
                : executor.Stream(context, query, transaction))
            {
                (asynchronous ? await rows.ReadAsync(token) : rows.Read()).Should().BeTrue();
                rows.Current.Id.Should().Be(1);
                rows.Current.Value.Should().BeNull();
                (asynchronous ? await rows.ReadAsync(token) : rows.Read()).Should().BeTrue();
                rows.Current.Id.Should().Be(2);
                using (var empty = rows.Current.Value)
                    empty.ReadByte().Should().Be(-1);
                (asynchronous ? await rows.ReadAsync(token) : rows.Read()).Should().BeTrue();
                rows.Current.Note.Should().Be("before");
                using var field = rows.Current.Value;
                field.CanSeek.Should().BeFalse();
                field.ReadByte().Should().Be((int)'a');
            }
            var scalar = context.From("stream_fixture").Where(row => row.GetInt32("id") == 1).Select(row => row.GetInt32("id"));
            (asynchronous ? await executor.ToListAsync(context, scalar, transaction, token) : executor.ToList(context, scalar, transaction))
                .Should().Equal(1);
            if (asynchronous)
                await transaction.RollbackAsync(token);
            else
                transaction.Rollback();
        }
        finally
        {
            dir.Delete(recursive: true);
        }
    }

    [Fact]
    public void Executor_RejectsLobBeforeScalarWithoutExecutingOrInvalidatingSession()
    {
        var dir = Directory.CreateTempSubdirectory("nextorm-pgi-field-");
        try
        {
            using var executor = new PgInlinePostgresExecutor(dir.FullName);
            using var context = new PgInlineDataSession(executor, new DataSessionBuilder());
            executor.Execute("create table unsupported_fixture (payload bytea, id integer)");
            var query = context.From("unsupported_fixture").Select(row => new { Value = row.GetStream("payload"), Id = row.GetInt32("id") });
            FluentActions.Invoking(() => executor.Stream(context, query))
                .Should().Throw<NotSupportedException>().WithMessage("*last*");
            executor.Scalar<int>("select 42").Should().Be(42);
        }
        finally
        {
            dir.Delete(recursive: true);
        }
    }

    private async Task CancelPendingRead(TextReader field, FieldTrace trace, CancellationTokenSource cancellation)
    {
        var buffer = new char[64 * 1024];
        (await field.ReadAsync(buffer, cancellation.Token)).Should().BeGreaterThan(0);
        cancellation.IsCancellationRequested.Should().BeFalse();
        output.WriteLine("client received prefix; cancellation armed for next pending provider read");
        trace.OnPending = () =>
        {
            output.WriteLine("provider read pending; canceling");
            _ = cancellation.CancelAsync();
        };
        var outcome = async () =>
        {
            while (await field.ReadAsync(buffer, cancellation.Token) != 0) { }
        };
        await outcome.Should().ThrowAsync<OperationCanceledException>();
        trace.Events.Should().Contain(e => e.Kind == 4);
        output.WriteLine("canceled after the provider's continuation task was observed incomplete");
    }

    private static void SeedText(PgInlinePostgresExecutor executor)
    {
        executor.Execute("create sequence stream_exec");
        executor.Execute($"create view stream_fixture as select repeat('{Piece}', {Repeats}) || " +
            "substring(nextval('stream_exec')::text, 1, 0) as note");
    }

    private static void SeedBinary(PgInlinePostgresExecutor executor, string field)
    {
        executor.Execute("create sequence stream_exec");
        executor.Execute("create view stream_fixture as select decode(repeat('00ffe1', 70000) || " +
            $"substring(nextval('stream_exec')::text, 1, 0), 'hex') as {field}");
    }

    private async Task CheckBinary(Stream field, byte[] prefix, bool asynchronous, CancellationToken token)
    {
        output.WriteLine("client received first three bytes");
        using var remaining = new MemoryStream();
        if (asynchronous)
            await field.CopyToAsync(remaining, token);
        else
            field.CopyTo(remaining);
        output.WriteLine($"client remainder={remaining.Length}; total={prefix.Length + remaining.Length}");
        remaining.ToArray().Should().Equal(ExpectedBinary.AsSpan(prefix.Length).ToArray());
    }

    private async Task CheckText(TextReader field, bool asynchronous, CancellationToken token, FieldTrace trace)
    {
        var prefix = new char[3];
        (asynchronous ? await field.ReadAsync(prefix, token) : field.Read(prefix)).Should().Be(3);
        new string(prefix).Should().Be(Piece);
        var before = trace.Events.Count;
        output.WriteLine("client received first UTF-16 code units");
        var remaining = asynchronous ? await field.ReadToEndAsync(token) : field.ReadToEnd();
        output.WriteLine($"client remainder={remaining.Length}; total={prefix.Length + remaining.Length}");
        remaining.Should().Be(ExpectedText[prefix.Length..]);
        ReportTransport(trace, before, binary: false);
    }

    private void ReportTransport(FieldTrace trace, int before, bool binary)
    {
        var events = trace.Events.ToArray();
        var start = events.Where(e => e.Kind == 1).Should().ContainSingle().Which;
        events.Should().OnlyContain(e => e.Id == start.Id);
        events[0].Kind.Should().Be(1);
        var chunks = events.Where(e => e.Kind == 2 && e.Value > 0).Select(e => e.Value).ToArray();
        var firstChunks = events.Take(before).Where(e => e.Kind == 2 && e.Value > 0).ToArray();
        firstChunks.Should().NotBeEmpty();
        events.Take(before).Should().Contain(e => e.Kind == 3 && e.Value > 0);
        events.Skip(before).Should().Contain(e => e.Kind == 2 && e.Value > 0);
        chunks.Should().OnlyContain(n => n <= 64 * 1024);
        var total = binary ? 2 + ExpectedBinary.Length * 2 : Encoding.UTF8.GetByteCount(ExpectedText);
        chunks.Sum().Should().Be(total);
        firstChunks.Sum(e => e.Value).Should().BeLessThan(total);
        var oddHexBoundary = false;
        var cursor = -2;
        foreach (var length in chunks.SkipLast(1))
        {
            cursor += length;
            oddHexBoundary |= cursor > 0 && (cursor & 1) == 1;
        }
        var splitUtf8 = events.Count(e => e.Kind == 5 && e.Value == 1);
        if (binary)
            oddHexBoundary.Should().BeTrue("a live transport boundary must split a hex byte");
        else
            splitUtf8.Should().BeGreaterThan(0, "a live transport boundary must split a UTF-8 code point");
        output.WriteLine($"op={start.Id}; first transport bytes={firstChunks.Sum(e => e.Value)}; " +
            $"total wire bytes={total}; chunks=[{string.Join(',', chunks)}]; oddHexBoundary={oddHexBoundary}; " +
            $"splitUtf8={splitUtf8}; order=start,transport,delivery,client-first,transport-remainder");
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
