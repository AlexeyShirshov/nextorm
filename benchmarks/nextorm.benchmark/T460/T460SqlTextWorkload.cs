using System.Text;

namespace NextORM.Benchmark;

internal enum T460OpKind : byte
{
    Text,
    Char,
    Int32,
    Int64,
}

/// <summary>
/// One append operation of the representative SQL renderer trace: the mix of
/// <c>Append(string)</c>, <c>Append(char)</c> and numeric appends that the real renderers issue.
/// </summary>
internal readonly struct T460Op
{
    private T460Op(T460OpKind kind, string? text, char ch, long number)
    {
        Kind = kind;
        Text = text;
        Char = ch;
        Number = number;
    }

    public T460OpKind Kind { get; }

    public string? Text { get; }

    public char Char { get; }

    public long Number { get; }

    public static T460Op Str(string text) => new(T460OpKind.Text, text, default, default);

    public static T460Op Chr(char ch) => new(T460OpKind.Char, null, ch, default);

    public static T460Op Int(int value) => new(T460OpKind.Int32, null, default, value);

    public static T460Op Long(long value) => new(T460OpKind.Int64, null, default, value);
}

internal sealed class T460Workload
{
    public required string Name { get; init; }

    public required T460Op[] Select { get; init; }

    public required T460Op[] Body { get; init; }

    /// <summary>The already-rendered WITH clause that the statement inserts at offset 0.</summary>
    public string? With { get; init; }

    public int TotalOps => Select.Length + Body.Length;
}

/// <summary>
/// Builds representative SQL text workloads for issue #460. The traces mirror the append mix of
/// the current renderers (keywords and identifiers as strings, punctuation as chars, ordinals,
/// aliases and parameter indexes as numbers) at three sizes: a tiny statement, a CTE + UNION +
/// join statement that fits the 4 KB pool retention limit, and a long statement far above it.
/// </summary>
internal static class T460Workloads
{
    public static T460Workload Create(string size) => size switch
    {
        "Short" => Build("Short", columns: 3, joins: 0, whereTerms: 2, inList: 0, ctes: 0, unions: 0),
        "Complex" => Build("Complex", columns: 12, joins: 3, whereTerms: 10, inList: 24, ctes: 2, unions: 2),
        "Long" => Build("Long", columns: 40, joins: 8, whereTerms: 120, inList: 600, ctes: 6, unions: 4),
        _ => throw new ArgumentOutOfRangeException(nameof(size), size, "Unknown T460 workload size.")
    };

    private static T460Workload Build(string name, int columns, int joins, int whereTerms, int inList, int ctes, int unions)
    {
        var select = new List<T460Op>(columns * 6);
        select.Add(T460Op.Str("select "));
        for (var i = 0; i < columns; i++)
        {
            if (i > 0) select.Add(T460Op.Str(", "));
            select.Add(T460Op.Str("t0.c"));
            select.Add(T460Op.Int(i));
            select.Add(T460Op.Str(" as \""));
            select.Add(T460Op.Chr('c'));
            select.Add(T460Op.Int(i));
            select.Add(T460Op.Str("\""));
        }

        var body = new List<T460Op>(whereTerms * 8 + inList * 2 + columns * 4 + 64);
        body.Add(T460Op.Str(" from simple_entity t0"));
        for (var i = 1; i <= joins; i++)
        {
            body.Add(T460Op.Str(" left join complex_entity t"));
            body.Add(T460Op.Int(i));
            body.Add(T460Op.Str(" on t"));
            body.Add(T460Op.Int(i));
            body.Add(T460Op.Str(".id = t"));
            body.Add(T460Op.Int(i - 1));
            body.Add(T460Op.Str(".id"));
        }

        var tables = Math.Max(joins, 1);
        if (whereTerms > 0)
        {
            body.Add(T460Op.Str(" where "));
            for (var i = 0; i < whereTerms; i++)
            {
                if (i > 0) body.Add(T460Op.Str(" and "));
                body.Add(T460Op.Str("t"));
                body.Add(T460Op.Int(i % tables));
                body.Add(T460Op.Str(".id > @p"));
                body.Add(T460Op.Int(i));
                if (i % 5 == 0)
                {
                    body.Add(T460Op.Str(" and t"));
                    body.Add(T460Op.Int(i % tables));
                    body.Add(T460Op.Str(".someString = '"));
                    body.Add(T460Op.Str("value-"));
                    body.Add(T460Op.Int(i));
                    body.Add(T460Op.Chr('\''));
                }
            }
        }

        if (inList > 0)
        {
            body.Add(T460Op.Str(" and t0.id in ("));
            for (var i = 0; i < inList; i++)
            {
                if (i > 0) body.Add(T460Op.Str(", "));
                body.Add(T460Op.Int(i));
            }

            body.Add(T460Op.Chr(')'));
        }

        for (var u = 0; u < unions; u++)
        {
            body.Add(T460Op.Str(" union all select "));
            for (var i = 0; i < columns; i++)
            {
                if (i > 0) body.Add(T460Op.Str(", "));
                body.Add(T460Op.Str("t0.c"));
                body.Add(T460Op.Int(i));
            }

            body.Add(T460Op.Str(" from simple_entity t0 where t0.id > "));
            body.Add(T460Op.Int(u + 1));
        }

        body.Add(T460Op.Str(" group by t0.id order by t0.id desc limit "));
        body.Add(T460Op.Int(50));
        body.Add(T460Op.Str(" offset "));
        body.Add(T460Op.Int(100));

        return new T460Workload
        {
            Name = name,
            Select = select.ToArray(),
            Body = body.ToArray(),
            With = ctes > 0 ? BuildWith(ctes) : null,
        };
    }

    private static string BuildWith(int ctes)
    {
        var sb = new StringBuilder();
        sb.Append("with ");
        for (var c = 0; c < ctes; c++)
        {
            if (c > 0) sb.Append(", ");
            sb.Append("cte").Append(c)
              .Append(" as (select t0.id, t0.requiredString from complex_entity t0 where t0.id > ").Append(c)
              .Append(" union all select t1.id, t1.requiredString from complex_entity t1 where t1.id > ").Append(1000 + c)
              .Append(')');
        }

        return sb.ToString();
    }
}

/// <summary>
/// Executes the same <see cref="T460Op"/> trace against each experimental builder, so the variants
/// differ only in the builder implementation.
/// </summary>
internal static class T460OpAppender
{
    public static void Append(StringBuilder sb, T460Op[] ops)
    {
        foreach (var op in ops)
        {
            switch (op.Kind)
            {
                case T460OpKind.Text: sb.Append(op.Text); break;
                case T460OpKind.Char: sb.Append(op.Char); break;
                case T460OpKind.Int32: sb.Append((int)op.Number); break;
                case T460OpKind.Int64: sb.Append(op.Number); break;
            }
        }
    }

    public static void Append(ref ValueStringBuilder sb, T460Op[] ops)
    {
        foreach (var op in ops)
        {
            switch (op.Kind)
            {
                case T460OpKind.Text: sb.Append(op.Text); break;
                case T460OpKind.Char: sb.Append(op.Char); break;
                case T460OpKind.Int32: sb.Append((int)op.Number); break;
                case T460OpKind.Int64: sb.Append(op.Number); break;
            }
        }
    }

    public static void Append(SpanBuffer sb, T460Op[] ops)
    {
        foreach (var op in ops)
        {
            switch (op.Kind)
            {
                case T460OpKind.Text: sb.Append(op.Text); break;
                case T460OpKind.Char: sb.Append(op.Char); break;
                case T460OpKind.Int32: sb.Append((int)op.Number); break;
                case T460OpKind.Int64: sb.Append(op.Number); break;
            }
        }
    }
}
