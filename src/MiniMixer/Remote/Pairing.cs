using System.Security.Cryptography;
using System.Text;

namespace MiniMixer.Remote;

/// <summary>Celular emparejado: tiene su propia clave, así que se puede quitar uno sin afectar al resto.</summary>
public sealed class PairedDevice
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Key { get; set; } = "";
}

public sealed record PairRequest(string Name, string Address, string Code);

/// <summary>
/// Acuerdo de clave del emparejamiento (ECDH P-256). La clave nunca se envía: la calcula cada lado.
/// El servidor se compromete con su clave pública (hash) antes de ver la del celular, y ambos muestran un
/// número de 6 cifras derivado del secreto: si coinciden, no hay nadie en medio.
/// </summary>
public sealed class PairingExchange : IDisposable
{
    private readonly ECDiffieHellman _ecdh = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);

    public PairingExchange()
    {
        PublicKey = _ecdh.ExportSubjectPublicKeyInfo();
        Commitment = Hex(SHA256.HashData(PublicKey));
    }

    public byte[] PublicKey { get; }
    public string Commitment { get; }

    /// <exception cref="CryptographicException">La clave recibida no es válida.</exception>
    public (string Code, string Key) Complete(byte[] clientKey)
    {
        using var other = ECDiffieHellman.Create();
        other.ImportSubjectPublicKeyInfo(clientKey, out _);
        using var pub = other.PublicKey;
        byte[] secret = _ecdh.DeriveRawSecretAgreement(pub);
        byte[] transcript = PublicKey.Concat(clientKey).ToArray();
        byte[] Derive(string label) => HMACSHA256.HashData(secret, Encoding.ASCII.GetBytes(label).Concat(transcript).ToArray());

        byte[] c = Derive("minimixer code");
        uint number = (uint)(c[0] << 24 | c[1] << 16 | c[2] << 8 | c[3]) % 1_000_000;
        return (number.ToString("000000"), Hex(Derive("minimixer key")));
    }

    public static string Hex(byte[] b) => Convert.ToHexString(b).ToLowerInvariant();

    public void Dispose() => _ecdh.Dispose();
}
