using NextORM.Core;

namespace NextORM.Valkey;

/// <summary>Expression markers for Valkey Search. Use these methods inside Nextorm query expressions.</summary>
public static class ValkeySearch
{
    /// <summary>Matches one term in an indexed TEXT field using the index's tokenization rules.</summary>
    public static bool Term(string field, string term) => throw OutsideQuery();

    /// <summary>Matches a phrase in an indexed TEXT field.</summary>
    public static bool Phrase(string field, string phrase) => throw OutsideQuery();

    /// <summary>Matches a token prefix in an indexed TEXT field.</summary>
    public static bool Prefix(string field, string prefix) => throw OutsideQuery();

    /// <summary>Matches one indexed TAG using the field's configured case and multi-value semantics.</summary>
    public static bool Tag(string field, string tag) => throw OutsideQuery();

    /// <summary>Restricts the query to the nearest <paramref name="k"/> matches within its filter.</summary>
    public static bool Nearest(float[] field, ReadOnlyMemory<float> vector, int k) => throw OutsideQuery();

    /// <summary>Projects the module's native text relevance for a matched document.</summary>
    public static double Score() => throw OutsideQuery();

    /// <summary>Projects the native distance for the active nearest-neighbor search.</summary>
    public static double Distance() => throw OutsideQuery();

    internal static bool NearestVector(Vector field, ReadOnlyMemory<float> vector, int k) => throw OutsideQuery();

    internal static double? VectorDistance(VectorDistanceMetric metric) => throw OutsideQuery();

    private static InvalidOperationException OutsideQuery() =>
        new("Valkey Search markers are supported only inside a Valkey query expression.");
}
