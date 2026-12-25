using System.Buffers.Binary;
using System.Globalization;

namespace NextORM.Core;

/// <summary>
/// The MariaDB <c>VECTOR</c> wire form shared by the core translator and the MariaDB provider:
/// one little-endian IEEE-754 single-precision float per dimension, with no header. MariaDB 12.2.2
/// rejects text forms (<c>'[1,2,3]'</c>) for <c>VECTOR</c> columns and for the
/// <c>VEC_DISTANCE_*</c> operands (errors 1292/4079, probed 2026-12-24), while packed binary values
/// round-trip exactly; the inline literal spelling is therefore the hex literal <c>X'...'</c> and
/// the bound-parameter spelling is the packed <see langword="byte"/> array.
/// </summary>
internal static class MariaDbVectorBytes
{
    /// <summary>Packs a dense vector value into MariaDB's little-endian float32 form.</summary>
    /// <param name="value">The vector value to pack.</param>
    /// <returns>The packed bytes, four per dimension.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is null.</exception>
    /// <exception cref="NotSupportedException">The value has no dense float coordinate form.</exception>
    public static byte[] ToLittleEndianBytes(IVectorValue value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var coordinates = DenseCoordinates(value);
        var bytes = new byte[coordinates.Length * sizeof(float)];
        for (var i = 0; i < coordinates.Length; i++)
            BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(i * sizeof(float)), coordinates[i]);
        return bytes;
    }

    /// <summary>Reads MariaDB's little-endian float32 form back into the shared <see cref="Vector"/> value.</summary>
    /// <param name="bytes">The packed bytes read from a <c>VECTOR</c> column.</param>
    /// <returns>The vector value with the stored dimensions and ordered coordinates.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="bytes"/> is null.</exception>
    /// <exception cref="FormatException">The byte length is not a multiple of four.</exception>
    public static Vector FromLittleEndianBytes(byte[] bytes)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        if (bytes.Length % sizeof(float) != 0)
            throw new FormatException(
                $"A MariaDB VECTOR value of {bytes.Length.ToString(CultureInfo.InvariantCulture)} byte(s) is not a whole number of float32 dimensions.");

        var coordinates = new float[bytes.Length / sizeof(float)];
        for (var i = 0; i < coordinates.Length; i++)
            coordinates[i] = BinaryPrimitives.ReadSingleLittleEndian(bytes.AsSpan(i * sizeof(float)));
        return new Vector(coordinates);
    }

    /// <summary>Renders a dense vector value as the MariaDB hex literal <c>X'...'</c> of its packed bytes.</summary>
    /// <param name="value">The vector value to render.</param>
    /// <returns>The hex literal text, for example <c>X'0000803F'</c>.</returns>
    public static string ToHexLiteral(IVectorValue value) =>
        "X'" + Convert.ToHexString(ToLittleEndianBytes(value)) + "'";

    private static float[] DenseCoordinates(IVectorValue value)
    {
        if (value is Vector vector)
            return vector.ToArray();

        try
        {
            return Vector.Parse(value.ToString() ?? string.Empty).ToArray();
        }
        catch (FormatException exception)
        {
            throw new NotSupportedException(
                $"The vector value of type '{value.GetType().Name}' has no dense float coordinate form for MariaDB VECTOR: " +
                "MariaDB stores one float32 per dimension, so the value must be a dense vector (the shared Vector type).",
                exception);
        }
    }
}
