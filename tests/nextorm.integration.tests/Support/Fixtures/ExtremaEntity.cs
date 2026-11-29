using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using NextORM.Core;

namespace NextORM.Integration.Tests;

/// <summary>
/// Behavioural coverage for issue #115 <c>SelectWhereMax</c>/<c>SelectWhereMin</c> against every shared
/// provider. The seeded <c>extrema_entity</c> is deterministic:
/// <list type="bullet">
/// <item><c>a</c>: scores null, 5, 9, 9 (tie on the maximum);</item>
/// <item><c>b</c>: scores 3, 1, 1 (tie on the minimum);</item>
/// <item><c>null</c>: scores null, 7 (the null key is its own group);</item>
/// <item><c>c</c>: score 4 (singleton);</item>
/// <item><c>d</c>: score null (a group whose comparison value is always null, so it yields no row).</item>
/// </list>
/// Null comparison values are ignored and a group with only null comparison values contributes no rows.
/// </summary>
[SqlTable("extrema_entity")]
public sealed class ExtremaEntity
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    /// <summary>The nullable value whose extremum selects the row.</summary>
    [Column("score")]
    public int? Score { get; set; }

    /// <summary>The nullable grouping key; <c>null</c> is its own group.</summary>
    [Column("category")]
    public string? Category { get; set; }

    [Column("label")]
    public string Label { get; set; } = string.Empty;
}
