using System;
using System.Security.Cryptography;
using System.Text;

namespace Stokendra.Infrastructure;

/// <summary>
/// Acil şifre sıfırlama (kurtarma) kodu için 600.000 iterasyonlu PBKDF2-HMAC-SHA512 karma ve doğrulama yardımcısı.
/// Düz metin kurtarma kodunun diskte (ayarlar.json) veya veritabanında (AppConfig) saklanmasını önler.
/// </summary>
public static class SecurityCodeHasher
{
    public const string DefaultRecoveryCode = "1951";
    private const int Iterations = 600_000;
    private const int SaltSize = 16;
    private const int HashSize = 32;
    private const string Prefix = "v4:";
    private static readonly byte[] DummySalt = Encoding.UTF8.GetBytes("StokendraDummy16");

    private static readonly Lazy<string> DefaultCodeHash = new(() => Hash(DefaultRecoveryCode));

    /// <summary>Varsayılan kurtarma kodunun ("1951") süreç başına önceden hesaplanmış tuzlu PBKDF2 karmasını döner.</summary>
    public static string GetDefaultHash() => DefaultCodeHash.Value;

    /// <summary>Verilen metin zaten geçerli bir v4 PBKDF2 karması mı kontrol eder.</summary>
    public static bool IsHashed(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || !value.StartsWith(Prefix, StringComparison.Ordinal))
            return false;

        var parts = value.Split(':');
        return parts.Length == 3 && !string.IsNullOrWhiteSpace(parts[1]) && !string.IsNullOrWhiteSpace(parts[2]);
    }

    /// <summary>Kurtarma kodunu rastgele 128-bit tuz ve 600.000 iterasyonlu PBKDF2-SHA512 ile şifreler.</summary>
    public static string Hash(string code)
    {
        if (string.IsNullOrWhiteSpace(code))
            throw new ArgumentException("Security code cannot be empty.", nameof(code));

        byte[] salt = RandomNumberGenerator.GetBytes(SaltSize);
        byte[] derived = Rfc2898DeriveBytes.Pbkdf2(
            code.Trim(),
            salt,
            Iterations,
            HashAlgorithmName.SHA512,
            HashSize);

        return $"{Prefix}{Convert.ToBase64String(salt)}:{Convert.ToBase64String(derived)}";
    }

    /// <summary>Girilen aday kodu kayıtlı PBKDF2 karmasına karşı sabit zamanda doğrular.</summary>
    public static bool Verify(string? candidate, string? storedHash)
    {
        string cleanCandidate = candidate?.Trim() ?? "";
        if (string.IsNullOrEmpty(cleanCandidate) || string.IsNullOrWhiteSpace(storedHash))
        {
            // Zamanlama saldırılarına karşı sahte PBKDF2 hesaplaması
            _ = Rfc2898DeriveBytes.Pbkdf2(cleanCandidate, DummySalt, Iterations, HashAlgorithmName.SHA512, HashSize);
            return false;
        }

        string cleanStored = storedHash.Trim();
        if (IsHashed(cleanStored))
        {
            var parts = cleanStored.Split(':');
            try
            {
                byte[] salt = Convert.FromBase64String(parts[1]);
                byte[] expectedHash = Convert.FromBase64String(parts[2]);
                byte[] actualHash = Rfc2898DeriveBytes.Pbkdf2(
                    cleanCandidate,
                    salt,
                    Iterations,
                    HashAlgorithmName.SHA512,
                    expectedHash.Length);

                return CryptographicOperations.FixedTimeEquals(actualHash, expectedHash);
            }
            catch
            {
                _ = Rfc2898DeriveBytes.Pbkdf2(cleanCandidate, DummySalt, Iterations, HashAlgorithmName.SHA512, HashSize);
                return false;
            }
        }

        // Geriye dönük uyumluluk: henüz yükseltilmemiş düz metin değer kalmışsa sabit zamanda doğrula
        _ = Rfc2898DeriveBytes.Pbkdf2(cleanCandidate, DummySalt, Iterations, HashAlgorithmName.SHA512, HashSize);
        byte[] a = Encoding.UTF8.GetBytes(cleanCandidate);
        byte[] b = Encoding.UTF8.GetBytes(cleanStored);
        return b.Length > 0 && a.Length == b.Length && CryptographicOperations.FixedTimeEquals(a, b);
    }
}
