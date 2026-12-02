using System.Text;
using NextORM.Core;

namespace NextORM.LibSql;

// SQLite-family SQL, without advertising extensions installed by Microsoft.Data.Sqlite.
internal sealed class LibSqlDialect : SqlDialectBase
{
    internal static readonly LibSqlDialect Instance = new();

    public override string MakeParam(string name) => $"${name}";

    public override void MakePage(Paging paging, StringBuilder sqlBuilder, KeywordCase keywordCase = KeywordCase.Lower)
    {
        sqlBuilder.Append(Kw(keywordCase, "limit ")).Append(paging.Limit > 0 ? paging.Limit : -1);
        if (paging.Offset > 0)
            sqlBuilder.Append(Kw(keywordCase, " offset ")).Append(paging.Offset);
    }

    // The native driver releases the statement holding the row count when the reader closes.
    internal override bool ReadAffectedRowsAfterReaderRelease => false;

    public override string ConcatStringOperator => "||";
    public override bool SupportsStoredProcedures => false;
    public override bool SupportsReturning => true;
    public override bool SupportsDefaultValues => true;
    public override bool SupportsRawSqlSource => true;
    public override bool EnforcesScalarSubqueryCardinality => false;
    public override bool SupportsOnConflict => true;
    public override bool SupportsOnConflictDoNothing => true;
    public override bool SupportsInsertIgnore => true;
    public override bool SupportsNullsOrdering => true;
    public override string RenderOrderBy(string expressionSql, OrderDirection direction, NullsPosition nullsPosition)
        => NullsOrderingRenderer.RenderNative(expressionSql, direction, nullsPosition);
}
