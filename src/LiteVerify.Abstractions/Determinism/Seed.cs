using System.Globalization;

namespace LiteVerify.Abstractions.Determinism;

/// <summary>
///     A 64-bit deterministic seed identifying one exact random or simulated universe.
/// </summary>
/// <remarks>
///     Pass a failing seed back to the test runner with <c>--seed 0x...</c> to replay the exact same PRNG stream,
///     fault profile, and scheduler interleaving bit-for-bit.
/// </remarks>
/// <param name="Value">The underlying 64-bit seed value.</param>
public readonly record struct Seed(ulong Value)
{
    /// <summary>
    ///     Parses a seed from hexadecimal (with or without <c>0x</c>) or base-10 text.
    /// </summary>
    /// <param name="text">The seed text to parse.</param>
    /// <param name="seed">The parsed seed when successful.</param>
    /// <returns><see langword="true" /> when parsing succeeded; otherwise <see langword="false" />.</returns>
    public static bool TryParse(string? text, out Seed seed)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            seed = default;
            return false;
        }

        var trimmed = text.Trim();
        if (trimmed.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            if (ulong.TryParse(trimmed.AsSpan(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var hexValue))
            {
                seed = new Seed(hexValue);
                return true;
            }

            seed = default;
            return false;
        }

        if (ulong.TryParse(trimmed, NumberStyles.Integer, CultureInfo.InvariantCulture, out var decimalValue))
        {
            seed = new Seed(decimalValue);
            return true;
        }

        if (ulong.TryParse(trimmed, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var bareHexValue))
        {
            seed = new Seed(bareHexValue);
            return true;
        }

        seed = default;
        return false;
    }

    /// <summary>
    ///     Derives a deterministic child seed from this seed and an index.
    /// </summary>
    /// <param name="index">The child stream index.</param>
    /// <returns>A deterministically mixed child seed.</returns>
    public Seed Derive(ulong index)
    {
        var mixed = Value + 0x9E3779B97F4A7C15UL + (index * 0xBF58476D1CE4E5B9UL);
        mixed = (mixed ^ (mixed >> 30)) * 0xBF58476D1CE4E5B9UL;
        mixed = (mixed ^ (mixed >> 27)) * 0x94D049BB133111EBUL;
        return new Seed(mixed ^ (mixed >> 31));
    }

    /// <summary>
    ///     Formats this seed as a canonical 16-digit hexadecimal string with <c>0x</c> prefix.
    /// </summary>
    /// <returns>The canonical hexadecimal seed text.</returns>
    public override string ToString()
    {
        return string.Create(CultureInfo.InvariantCulture, $"0x{Value:X16}");
    }
}
