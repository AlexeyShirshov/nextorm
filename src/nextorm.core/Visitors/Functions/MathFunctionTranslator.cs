using System.Linq.Expressions;

namespace NextORM.Core;

/// <summary>
/// Translates <see cref="Math"/> method calls to the dialect's math-function rendering. Split out of
/// <see cref="ScalarFunctionTranslator"/> for cohesion; the supported set and emitted SQL are unchanged.
/// </summary>
internal static class MathFunctionTranslator
{
    internal static bool TryTranslate(BaseExpressionVisitor visitor, MethodCallExpression node)
    {
        var args = node.Arguments;
        if (ResolveName(node.Method.Name, args.Count) is not { } name)
            return false;

        if (visitor.IsParamMode)
        {
            for (var i = 0; i < args.Count; i++) visitor.Visit(args[i]);
            return true;
        }

        visitor.NeedAliasForColumn = true;
        var sqlArgs = new string[args.Count];
        var argTypes = new Type[args.Count];
        for (var i = 0; i < args.Count; i++)
        {
            sqlArgs[i] = visitor.VisitToString(args[i]);
            argTypes[i] = args[i].Type;
        }

        visitor.Builder!.Append(visitor.Dialect.MakeMathFunction(name, sqlArgs, argTypes));
        return true;
    }

    internal static string? ResolveName(string method, int count) => method switch
        {
            nameof(Math.Abs) => "abs",
            nameof(Math.Ceiling) => "ceiling",
            nameof(Math.Floor) => "floor",
            nameof(Math.Round) when count <= 2 => "round",
            nameof(Math.Sqrt) => "sqrt",
            nameof(Math.Pow) => "pow",
            nameof(Math.Exp) => "exp",
            nameof(Math.Log) when count == 1 => "log",
            nameof(Math.Log10) => "log10",
            nameof(Math.Acos) => "acos",
            nameof(Math.Asin) => "asin",
            nameof(Math.Atan) => "atan",
            nameof(Math.Atan2) => "atan2",
            nameof(Math.Sin) => "sin",
            nameof(Math.Cos) => "cos",
            nameof(Math.Tan) => "tan",
            nameof(Math.Sign) => "sign",
            nameof(Math.Truncate) => "trunc",
            _ => null
        };
}
