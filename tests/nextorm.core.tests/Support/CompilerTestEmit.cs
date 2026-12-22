using System.Linq.Expressions;

namespace NextORM.Core.Tests;

/// <summary>
/// Test-side locator for the removed expression-keyed compiler entry (issue #549):
/// resolves the prepared root cursor by authored-expression identity, then emits through
/// the rootless cursor entry. Production compiling sites never call this helper.
/// </summary>
internal static class CompilerTestEmit
{
    public static bool TryEmit(BaseExpressionVisitor visitor, Expression root, bool predicate)
    {
        if (visitor.IsParamMode || visitor.QueryProvider is not QueryCommand command
            || command.Prep?.Analysis is not { Body: { } program } analysis
            || !analysis.TryGetExpression(root, out var cursor))
            return false;

        return IrSqlCompiler.TryEmitFromCursor(visitor, analysis, program, cursor, predicate);
    }
}
