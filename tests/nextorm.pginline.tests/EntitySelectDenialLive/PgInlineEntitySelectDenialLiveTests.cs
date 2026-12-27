using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Data.Common;
using FluentAssertions;
using NextORM.Core;
using NextORM.Postgres;
using Xunit;

namespace NextORM.PgInline.Tests;

public sealed class PgInlineEntitySelectDenialLiveTests
{
    [Fact]
    public void EntityPolicyDeniesLiveSelectWithoutExecutingCommand()
    {
        var recorder = new RecordingPolicyAndInterceptor();
        var directory = Directory.CreateTempSubdirectory("nextorm-pginline-entitydenial-");
        try
        {
            using var db = (PgInlineDataContext)new DataContextBuilder()
                .UsePgInline(directory.FullName)
                .AddInterceptor((IQueryInterceptor)recorder)
                .AddEntityAccessPolicy(recorder)
                .CreateDataContext();
            db.Engine.Scalar<int>("select pg_backend_pid()").Should().Be(Environment.ProcessId);

            // Seed through the engine directly; the recorder is cleared after
            // seeding so only the facade executions below are observed.
            db.Engine.Execute("""
                create table entity_denial_rows (id integer primary key, label text not null);
                insert into entity_denial_rows values (1, 'alpha'), (2, 'beta');
                """);
            recorder.Clear();

            // Normal path first, with the policy allowing: the same recorder
            // must be able to observe an executed facade command and the
            // policy callback for this entity, otherwise the empty command
            // list after the denial below would prove nothing.
            db.From<EntityDenialRow>().Where(x => x.Id == 1).Select(x => x.Label).ToList()
                .Should().Equal("alpha");
            recorder.Commands.Should().ContainSingle(command =>
                command.Contains("entity_denial_rows", StringComparison.Ordinal));
            recorder.Access.Should().ContainSingle(access =>
                access.Entity == nameof(EntityDenialRow)
                && access.Operation == EntityOperation.Select
                && ReferenceEquals(access.DataContext, db));

            // ENTITY-SELECT-DENIED / ENTITY-SELECT-NO-COMMAND only: the
            // configured policy now denies, and the same ordinary Select
            // through the live facade must be refused with the intended
            // UnauthorizedAccessException before any command of this
            // operation executes. Only the appeal to the policy for this
            // entity and operation (bound to this context) and the absence
            // of executed commands since the clear are asserted; a whole
            // DOB-005 contract, other operations/entities and any bypass
            // scenario are not part of this fact.
            recorder.Clear();
            recorder.Deny = true;
            List<string> ReadDenied() => db.From<EntityDenialRow>().Where(x => x.Id == 2)
                .Select(x => x.Label).ToList();
            FluentActions.Invoking(ReadDenied).Should().Throw<UnauthorizedAccessException>()
                .WithMessage("*Entity access denied: Select*");
            recorder.Access.Should().ContainSingle(access =>
                access.Entity == nameof(EntityDenialRow)
                && access.Operation == EntityOperation.Select
                && ReferenceEquals(access.DataContext, db));
            recorder.Commands.Should().BeEmpty();
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private sealed record ObservedAccess(string Entity, EntityOperation Operation, IDataContext DataContext);

    private sealed class RecordingPolicyAndInterceptor : IQueryInterceptor, IEntityAccessPolicy
    {
        public bool Deny { get; set; }

        public List<string> Commands { get; } = [];

        public List<ObservedAccess> Access { get; } = [];

        public void Clear()
        {
            Commands.Clear();
            Access.Clear();
        }

        public bool IsDenied(Type entityType, EntityOperation operation, IDataContext dataContext)
        {
            Access.Add(new ObservedAccess(entityType.Name, operation, dataContext));
            return Deny;
        }

        public void CommandExecuted(CommandEventData eventData, DbCommand command, TimeSpan elapsed)
            => Commands.Add(command.CommandText);
    }

    [SqlTable("entity_denial_rows")]
    private sealed class EntityDenialRow
    {
        [Key, Column("id")]
        public int Id { get; set; }

        [Column("label")]
        public string Label { get; set; } = "";
    }
}
