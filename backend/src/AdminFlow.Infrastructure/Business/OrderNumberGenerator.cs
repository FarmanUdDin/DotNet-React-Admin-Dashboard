using System.Security.Cryptography;

namespace AdminFlow.Infrastructure.Business;

/// <summary>
/// Generates order numbers of the form <c>ORD-20261129-7KQ2M9XA</c>: the UTC order date plus
/// 8 random Crockford Base32 characters (40 bits). This works under any concurrency without a
/// database round trip. The unique index on <c>Orders.OrderNumber</c> is the final guarantee, and
/// the very unlikely collision is retried by <see cref="OrderService"/>.
/// </summary>
internal static class OrderNumberGenerator
{
    // Crockford Base32: no I, L, O or U, so numbers are easy to read aloud and type.
    private const string Alphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";
    private const int RandomLength = 8;

    public static string Next(DateTime utcNow)
    {
        Span<byte> random = stackalloc byte[RandomLength];
        RandomNumberGenerator.Fill(random);

        Span<char> suffix = stackalloc char[RandomLength];
        for (var i = 0; i < RandomLength; i++)
        {
            suffix[i] = Alphabet[random[i] & 31];
        }

        return $"ORD-{utcNow:yyyyMMdd}-{suffix}";
    }
}
