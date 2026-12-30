using System.Collections.Concurrent;
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace NextORM.Core;

/// <summary>
/// Caches the per-position occurrence of a projection item's type, keyed by the projection type.
/// <para>
/// Resolving the alias of a projection member (<c>p.Item3</c>) needs to know which occurrence of that
/// entity type the member means when the same type is joined more than once (for example
/// <c>SimpleEntity, ComplexEntity, SimpleEntity, ComplexEntity</c>). That is a pure function of the
/// projection type's generic arguments and the member position, so it is computed once per projection
/// shape instead of once per projected column on every SQL build.
/// </para>
/// </summary>
internal static class ProjectionAliasCache
{
    // -1 encodes "the projection has no repeated type, so no occurrence hint is needed" (the caller
    // passes a null paramIdx, which makes the columns provider return the first match).
    private static readonly ConcurrentDictionary<Type, int[]> _occurrences = new();

    // Resolved slot per member. Reflection over the custom attribute is the expensive step, and the
    // same MemberInfo instance is revisited on every translation of a cached expression, so the answer
    // is memoized. ConditionalWeakTable keeps the map from rooting the member's declaring assembly.
    private static readonly ConditionalWeakTable<MemberInfo, StrongBox<int>> _memberPositions = new();

    // Resolved Item1 property per projection type. AliasRoot reflects it on every construction of a
    // root-alias builder, but the closed projection type is stable, so the PropertyInfo is memoized the
    // same way (ConditionalWeakTable does not root the type's assembly). A null value is a real, stable
    // result: the type exposes no Item1, which AliasRoot turns into a fail-closed diagnostic.
    private static readonly ConditionalWeakTable<Type, StrongBox<PropertyInfo?>> _item1Properties = new();

    /// <summary>
    /// Returns the public instance <c>Item1</c> property of <paramref name="projectionType"/>, or
    /// <see langword="null"/> when the type does not expose one. Memoized because
    /// <c>AliasRoot</c> needs it per construction while the projection type is a stable closed generic.
    /// </summary>
    public static PropertyInfo? GetItem1Property(Type projectionType)
        => _item1Properties.GetValue(projectionType, static type => new StrongBox<PropertyInfo?>(
            type.GetProperty("Item1", BindingFlags.Public | BindingFlags.Instance))).Value;

    /// <summary>
    /// Returns the zero-based projection slot a member addresses. Engine projections keep addressing
    /// their position through the trailing digits of <c>ItemN</c>, so that cheap parse runs first; only
    /// a member that is not an <c>ItemN</c> shape is probed for <see cref="JoinSlotAttribute"/> (the
    /// generated lexical aliases such as <c>Buyer</c> carry no digits). A member with neither yields
    /// <c>-1</c>, which <see cref="GetOccurrence"/> turns into no occurrence hint.
    /// </summary>
    public static int GetMemberPosition(MemberInfo member)
    {
        if (_memberPositions.TryGetValue(member, out var cached))
            return cached.Value;

        return _memberPositions.GetValue(member, static m => new StrongBox<int>(ResolveMemberPosition(m))).Value;
    }

    private static int ResolveMemberPosition(MemberInfo member)
    {
        if (TryParseItemPosition(member.Name, out var position))
            return position - 1;

        if (Attribute.GetCustomAttribute(member, typeof(JoinSlotAttribute)) is JoinSlotAttribute slot)
            return slot.Position - 1;

        // Neither: no occurrence hint. This is a real, stable result for the member, so it is cached.
        return -1;
    }

    /// <summary>
    /// Returns the one-based projection slot a member addresses (<c>Item1</c> = 1, or the generated
    /// <see cref="JoinSlotAttribute.Position"/>), or <see langword="null"/> when the member addresses no
    /// projection slot. It is the single slot-derivation policy shared by the outer-reference binding and
    /// the render-local projection resolution (#324), so both name the same slot for the same member.
    /// </summary>
    public static int? GetMemberSlot(MemberInfo member)
    {
        var position = GetMemberPosition(member);
        return position < 0 ? null : position + 1;
    }

    /// <summary>
    /// Returns the zero-based position of <paramref name="member"/> among the declared properties of
    /// its owning shaped row type (the compiler-generated transparent identifier of a query-comprehension
    /// join, whose members carry neither <c>ItemN</c> digits nor <see cref="JoinSlotAttribute"/>), or
    /// <c>-1</c> when the member is not a declared property of its declaring type. The preparer tags the
    /// expansion items of such a shape with this same member order as their slot, so a shaped access
    /// (<c>row.Right.Member</c>) resolves to the slot item instead of the first same-typed column.
    /// </summary>
    public static int GetShapedMemberPosition(MemberInfo member)
    {
        if (member.DeclaringType is not { } owner)
            return -1;

        var properties = owner.GetProperties(BindingFlags.Public | BindingFlags.Instance);
        for (var i = 0; i < properties.Length; i++)
        {
            if (properties[i].Name == member.Name)
                return i;
        }

        return -1;
    }

    /// <summary>
    /// Parses the 1-based position out of an engine projection member name (<c>Item1</c>..<c>Item8</c>):
    /// <c>Item</c> followed by one or more digits. Returns <see langword="false"/> for any other name, so
    /// a generated lexical alias that happens to end in a digit (for example <c>Buyer2</c>) is not
    /// misread as a positional slot before its <see cref="JoinSlotAttribute"/> is consulted.
    /// </summary>
    internal static bool TryParseItemPosition(string name, out int position)
    {
        position = 0;
        if (name.Length <= 4 || !name.StartsWith("Item", StringComparison.Ordinal))
            return false;

        var value = 0;
        for (var i = 4; i < name.Length; i++)
        {
            var c = name[i];
            if (!char.IsAsciiDigit(c))
                return false;
            value = value * 10 + (c - '0');
        }

        position = value;
        return true;
    }

    /// <summary>
    /// Returns the occurrence index (among earlier items sharing the position's type) to use as the
    /// <c>paramIdx</c> when resolving the alias, or <c>null</c> when the projection has no repeated
    /// types. <paramref name="position"/> is the zero-based projection member index (Item1 = 0).
    /// </summary>
    public static int? GetOccurrence(Type projectionType, int position)
    {
        var map = _occurrences.GetOrAdd(projectionType, BuildMap);
        if ((uint)position >= (uint)map.Length) return null;

        var value = map[position];
        return value < 0 ? null : value;
    }

    private static int[] BuildMap(Type projectionType)
    {
        var args = projectionType.GetGenericArguments();
        var result = new int[args.Length];

        var hasDuplicates = false;
        for (var i = 0; i < args.Length && !hasDuplicates; i++)
        {
            for (var j = i + 1; j < args.Length; j++)
            {
                if (args[i] == args[j])
                {
                    hasDuplicates = true;
                    break;
                }
            }
        }

        if (!hasDuplicates)
        {
            Array.Fill(result, -1);
            return result;
        }

        for (var i = 0; i < args.Length; i++)
        {
            var occurrence = 0;
            for (var j = 0; j < i; j++)
            {
                if (args[j] == args[i]) occurrence++;
            }

            result[i] = occurrence;
        }

        return result;
    }

    /// <summary>
    /// Builds the deterministic base SQL alias an identity multi-table RETURNING exposes for one mapped
    /// column (<c>__s1_id</c> for slot 1, <c>__s2_id</c> for slot 2). The alias is stable for a prepared
    /// shape and unique across slots even when the same CLR type/column name repeats, so the outer CTE
    /// read can address <c>ItemN.Property</c> through its stored alias without a name-only lookup.
    /// </summary>
    internal static string SlotAlias(int slot, string column) => $"__s{slot + 1}_{column}";

    /// <summary>
    /// Allocates a collision-free alias for the WHOLE flattened identity RETURNING output. The input is
    /// the ordered list of <c>(slot, physical column)</c> pairs (slot-ascending, declaration order
    /// within a slot), exactly the order the RETURNING list and the prepared CTE shape emit. Each pair
    /// starts from <see cref="SlotAlias"/>; when that base is already taken (by an earlier generated
    /// alias, a repeated column, or a column literally named like an alias) a deterministic
    /// <c>_2</c>, <c>_3</c>, ... disambiguator is appended. The result is a pure function of the
    /// ordered pair list, so the same projection shape always yields the same aliases and the prepared
    /// shape stays cacheable.
    /// </summary>
    /// <param name="pairs">The flattened <c>(slot, physical column)</c> pairs in emission order.</param>
    /// <returns>One unique alias per pair, in the same order.</returns>
    internal static string[] AllocateIdentityAliases(IReadOnlyList<(int Slot, string Column)> pairs)
    {
        var aliases = new string[pairs.Count];
        var used = new HashSet<string>(StringComparer.Ordinal);

        for (var i = 0; i < pairs.Count; i++)
        {
            var baseAlias = SlotAlias(pairs[i].Slot, pairs[i].Column);
            var alias = baseAlias;
            var disambiguator = 2;
            while (!used.Add(alias))
            {
                alias = string.Concat(baseAlias, "_", disambiguator.ToString(CultureInfo.InvariantCulture));
                disambiguator++;
            }

            aliases[i] = alias;
        }

        return aliases;
    }

    public static void Clear()
    {
        _occurrences.Clear();
        _item1Properties.Clear();
    }
}
