using System.Numerics;
using System.Security.Cryptography;

namespace Hearthpulse.Tests;

/// <summary>
/// An Ed25519 signer for tests only (RFC 8032, pure Ed25519): the app carries a verifier and no signer, and the tests
/// need signatures of their own manifests and sums by a "current" and a "backup" key. Slow affine arithmetic is fine
/// here; checked against RFC 8032 test vector 1 in <see cref="UpdateManifestTests"/>.
/// </summary>
internal static class TestEd25519
{
    private static readonly BigInteger P = BigInteger.Pow(2, 255) - 19;
    private static readonly BigInteger L = BigInteger.Pow(2, 252) + BigInteger.Parse("27742317777372353535851937790883648493", System.Globalization.CultureInfo.InvariantCulture);
    private static readonly BigInteger D = Mod(-121665 * Inv(121666));
    private static readonly (BigInteger X, BigInteger Y) G = BasePoint();

    /// <summary>The "current" key of the tests (deterministic seed).</summary>
    public static readonly byte[] CurrentSeed = SHA256.HashData("hearthpulse-tests current update key"u8);

    /// <summary>The "backup" key of the tests: the one 0.15.0 clients trust.</summary>
    public static readonly byte[] BackupSeed = SHA256.HashData("hearthpulse-tests backup update key"u8);

    /// <summary>A key no build trusts.</summary>
    public static readonly byte[] StrangerSeed = SHA256.HashData("hearthpulse-tests unknown key"u8);

    public static byte[] PublicKey(byte[] seed) => Encode(Multiply(Scalar(seed).A, G));

    public static byte[] Sign(byte[] seed, ReadOnlySpan<byte> message)
    {
        var (a, prefix) = Scalar(seed);
        var publicKey = Encode(Multiply(a, G));
        var r = FromLittleEndian(SHA512.HashData([.. prefix, .. message])) % L;
        var rEncoded = Encode(Multiply(r, G));
        var k = FromLittleEndian(SHA512.HashData([.. rEncoded, .. publicKey, .. message])) % L;
        var s = (r + (k * a)) % L;
        return [.. rEncoded, .. ToLittleEndian(s)];
    }

    /// <summary>The signature as a .sig file holds it: base64 on one line.</summary>
    public static string SignatureText(byte[] seed, ReadOnlySpan<byte> message) => Convert.ToBase64String(Sign(seed, message)) + "\n";

    private static (BigInteger A, byte[] Prefix) Scalar(byte[] seed)
    {
        var h = SHA512.HashData(seed);
        var a = h[..32];
        a[0] &= 248;
        a[31] &= 127;
        a[31] |= 64;
        return (FromLittleEndian(a), h[32..]);
    }

    private static BigInteger Mod(BigInteger value) => ((value % P) + P) % P;

    private static BigInteger Inv(BigInteger value) => BigInteger.ModPow(Mod(value), P - 2, P);

    private static (BigInteger X, BigInteger Y) BasePoint()
    {
        var y = Mod(4 * Inv(5));
        var xx = Mod(((y * y) - 1) * Inv((D * y * y) + 1));
        var x = BigInteger.ModPow(xx, (P + 3) / 8, P);
        if (Mod(x * x) != xx)
        {
            x = Mod(x * BigInteger.ModPow(2, (P - 1) / 4, P));
        }

        return (x.IsEven ? x : P - x, y);
    }

    private static (BigInteger X, BigInteger Y) Add((BigInteger X, BigInteger Y) p, (BigInteger X, BigInteger Y) q)
    {
        var t = Mod(D * p.X * q.X * p.Y * q.Y);
        var x = Mod(((p.X * q.Y) + (q.X * p.Y)) * Inv(1 + t));
        var y = Mod(((p.Y * q.Y) + (p.X * q.X)) * Inv(1 - t));
        return (x, y);
    }

    private static (BigInteger X, BigInteger Y) Multiply(BigInteger scalar, (BigInteger X, BigInteger Y) point)
    {
        (BigInteger X, BigInteger Y) result = (0, 1);
        var addend = point;
        while (scalar > 0)
        {
            if (!scalar.IsEven)
            {
                result = Add(result, addend);
            }

            addend = Add(addend, addend);
            scalar >>= 1;
        }

        return result;
    }

    private static byte[] Encode((BigInteger X, BigInteger Y) point)
    {
        var bytes = ToLittleEndian(point.Y);
        if (!point.X.IsEven)
        {
            bytes[31] |= 0x80;
        }

        return bytes;
    }

    private static byte[] ToLittleEndian(BigInteger value)
    {
        var bytes = new byte[32];
        value.ToByteArray(isUnsigned: true, isBigEndian: false).CopyTo(bytes, 0);
        return bytes;
    }

    private static BigInteger FromLittleEndian(byte[] bytes) => new(bytes, isUnsigned: true, isBigEndian: false);
}
