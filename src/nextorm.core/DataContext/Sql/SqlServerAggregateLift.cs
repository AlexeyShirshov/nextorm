namespace NextORM.Core;

/// <summary>
/// Carries one SQL Server aggregate argument containing a scalar subquery from the projection visitor
/// to the statement renderer, which lifts the complete argument into a per-row APPLY source.
/// </summary>
internal sealed class SqlServerAggregateLift
{
    internal const string ApplyAlias = "__nextorm_aggregate_lift";
    internal const string ValueAlias = "__nextorm_aggregate_value";

    private readonly string _columnReference;

    internal SqlServerAggregateLift(ISqlDialect dialect)
    {
        _columnReference = dialect.Escape(ApplyAlias) + "." + dialect.MakeColumnReference(ValueAlias);
    }

    internal string ColumnReference => _columnReference;
    internal string? ArgumentSql { get; private set; }
    internal SqlParameterTemplateRecorder? ArgumentRecorder { get; private set; }
    internal bool HasArgument => ArgumentSql is not null;

    internal void Capture(string argumentSql, SqlParameterTemplateRecorder? recorder)
    {
        ArgumentNullException.ThrowIfNull(argumentSql);
        if (HasArgument)
            throw new InvalidOperationException("A SQL Server aggregate lift can capture only one argument.");

        ArgumentSql = argumentSql;
        ArgumentRecorder = recorder;
    }

    internal string BuildApply(ISqlDialect dialect, KeywordCase keywordCase, out int argumentOffset)
    {
        var argumentSql = ArgumentSql
            ?? throw new InvalidOperationException("The SQL Server aggregate lift has no captured argument.");
        var source = "(select " + argumentSql + dialect.MakeColumnAlias(ValueAlias, keywordCase) + ")";
        var sourceWithAlias = source + dialect.MakeTableAlias(ApplyAlias, keywordCase);
        var apply = dialect.MakeApply(JoinType.OuterApply, sourceWithAlias, keywordCase);
        argumentOffset = apply.IndexOf(argumentSql, StringComparison.Ordinal);
        if (argumentOffset < 0)
            throw new InvalidOperationException("The APPLY source did not preserve its captured aggregate argument.");
        return apply;
    }
}
