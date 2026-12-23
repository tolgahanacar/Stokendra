using System.Text.Json;
using System.Text.Json.Serialization;
using Stokendra.Infrastructure;

namespace Stokendra;

/// <summary>
/// JSON tabanlı uygulama ayarları. <c>AppData/Local/Stokendra/ayarlar.json</c> dosyasında saklanır.
/// </summary>
public class AppSettings
{
    /// <summary>SQLite veritabanı dosya yolu.</summary>
    public string DbPath { get; set; } = "";

    /// <summary>Arayüz dili kodu (örn. "tr", "en").</summary>
    public string Language { get; set; } = "tr";

    /// <summary>Şirket adı (raporlarda kullanılır).</summary>
    public string CompanyName { get; set; } = "";

    /// <summary>Tema adı (şu an yalnızca "dark" desteklenmektedir).</summary>
    public string Theme { get; set; } = "dark";

    /// <summary>Otomatik yedekleme hedef klasörü. Boşsa otomatik yedekleme devre dışıdır.</summary>
    public string AutoBackupPath { get; set; } = "";

    /// <summary>Düşük stok uyarı eşiği.</summary>
    public int LowStockThreshold { get; set; } = 3;

    /// <summary>
    /// Yönetici kurtarma kodunun 600.000 iterasyonlu PBKDF2-SHA512 karması.
    /// Varsayılan kurtarma kodu ("1951") yalnızca şifreli (hash) olarak saklanır.
    /// </summary>
    public string MasterSecurityCodeHash { get; set; } = SecurityCodeHasher.GetDefaultHash();

    /// <summary>
    /// Eski <c>ayarlar.json</c> dosyalarındaki düz metin <c>MasterSecurityCode</c> değerini okuma anında otomatik PBKDF2 karmasına yükseltir.
    /// Getter her zaman <c>null</c> döndüğü ve <see cref="JsonIgnoreCondition.WhenWritingNull"/> uygulandığı için
    /// diske yazılırken düz metin alan JSON çıktısına kesinlikle dahil edilmez.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? MasterSecurityCode
    {
        get => null;
        set
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                MasterSecurityCodeHash = "";
            }
            else if (SecurityCodeHasher.IsHashed(value))
            {
                MasterSecurityCodeHash = value.Trim();
            }
            else
            {
                MasterSecurityCodeHash = SecurityCodeHasher.Hash(value.Trim());
            }
        }
    }

    /// <summary>Yeni bir kurtarma kodunu PBKDF2-SHA512 ile şifreleyerek kaydeder.</summary>
    public void SetMasterSecurityCode(string newCode)
    {
        MasterSecurityCodeHash = SecurityCodeHasher.Hash(newCode);
    }

    /// <summary>Girilen kurtarma kodunu kayıtlı PBKDF2 karmasına karşı doğrular.</summary>
    public bool VerifyMasterSecurityCode(string? candidate)
    {
        return SecurityCodeHasher.Verify(candidate, MasterSecurityCodeHash);
    }

    /// <summary>Son başarılı yedekleme tarihi.</summary>
    public DateTime? LastBackupDate { get; set; }

    /// <summary>Geri bildirim ve hata raporlarının iletileceği e-posta adresi.</summary>
    public string FeedbackEmail { get; set; } = "2005.tolgahan@gmail.com";

    /// <summary>Özel bildirim webhook adresi (opsiyonel).</summary>
    public string FeedbackWebhookUrl { get; set; } = "";

    /// <summary>Web3Forms form erişim anahtarı (opsiyonel).</summary>
    public string Web3FormsAccessKey { get; set; } = "";

    static AppSettings()
    {
        _ = AppPaths.ApplicationDataDirectory;
    }

    /// <summary>
    /// Ayarları disk'ten yükler. Dosya yoksa veya bozuksa varsayılan ayarları döner.
    /// Eski düz metin kurtarma kodu tespit edilirse otomatik olarak PBKDF2 karmasına dönüştürüp diski temizler.
    /// </summary>
    public static AppSettings Load()
    {
        if (File.Exists(AppPaths.SettingsFilePath))
        {
            try
            {
                var json = File.ReadAllText(AppPaths.SettingsFilePath);
                bool hadLegacyPlaintextField = json.Contains("\"MasterSecurityCode\"", StringComparison.Ordinal)
                    && !json.Contains("\"MasterSecurityCodeHash\"", StringComparison.Ordinal);

                var settings = JsonSerializer.Deserialize<AppSettings>(json) ?? new AppSettings();
                try
                {
                    settings.DbPath = string.IsNullOrWhiteSpace(settings.DbPath)
                        ? ""
                        : AppPaths.NormalizeDatabasePath(settings.DbPath);
                }
                catch (Exception pathEx)
                {
                    AppLogger.LogError("AppSettings.Load DbPath normalize warning: " + pathEx);
                    settings.DbPath = "";
                }

                if (string.IsNullOrWhiteSpace(settings.MasterSecurityCodeHash))
                {
                    settings.MasterSecurityCodeHash = SecurityCodeHasher.GetDefaultHash();
                }
                else if (!SecurityCodeHasher.IsHashed(settings.MasterSecurityCodeHash))
                {
                    settings.MasterSecurityCodeHash = SecurityCodeHasher.Hash(settings.MasterSecurityCodeHash);
                    hadLegacyPlaintextField = true;
                }

                settings.CompanyName ??= "";
                settings.AutoBackupPath ??= "";
                settings.Language = Array.Exists(LocalizationManager.SupportedLanguages, x => x == settings.Language)
                    ? settings.Language
                    : "tr";

                if (hadLegacyPlaintextField)
                {
                    settings.Save();
                }

                return settings;
            }
            catch (Exception ex)
            {
                AppLogger.LogError("AppSettings.Load error: " + ex);
            }
        }
        return new AppSettings();
    }

    /// <summary>
    /// Ayarları disk'e kaydeder. Atomik yazma için geçici dosya kullanır.
    /// </summary>
    /// <returns>Kayıt başarılıysa true, hata oluşursa false döner.</returns>
    public bool Save()
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(DbPath))
                DbPath = AppPaths.NormalizeDatabasePath(DbPath);

            EnsureValidSecurityHashBeforeSave();

            var json = JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true });
            string tempFile = $"{AppPaths.SettingsFilePath}.{Guid.NewGuid():N}.tmp";
            File.WriteAllText(tempFile, json);

            ReplaceFileAtomically(tempFile, AppPaths.SettingsFilePath);
            return true;
        }
        catch (Exception ex)
        {
            AppLogger.LogError("AppSettings.Save error: " + ex);
            return false;
        }
    }

    /// <summary>
    /// Ayarları asenkron olarak disk'e kaydeder.
    /// </summary>
    /// <returns>Kayıt başarılıysa true, hata oluşursa false döner.</returns>
    public async Task<bool> SaveAsync()
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(DbPath))
                DbPath = AppPaths.NormalizeDatabasePath(DbPath);

            EnsureValidSecurityHashBeforeSave();

            var json = JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true });
            string tempFile = $"{AppPaths.SettingsFilePath}.{Guid.NewGuid():N}.tmp";
            await File.WriteAllTextAsync(tempFile, json);

            ReplaceFileAtomically(tempFile, AppPaths.SettingsFilePath);
            return true;
        }
        catch (Exception ex)
        {
            AppLogger.LogError("AppSettings.SaveAsync error: " + ex);
            return false;
        }
    }

    private void EnsureValidSecurityHashBeforeSave()
    {
        if (string.IsNullOrWhiteSpace(MasterSecurityCodeHash))
        {
            MasterSecurityCodeHash = SecurityCodeHasher.GetDefaultHash();
        }
        else if (!SecurityCodeHasher.IsHashed(MasterSecurityCodeHash))
        {
            MasterSecurityCodeHash = SecurityCodeHasher.Hash(MasterSecurityCodeHash);
        }
    }

    private static void ReplaceFileAtomically(string tempFile, string targetFile)
    {
        if (File.Exists(targetFile))
        {
            try
            {
                File.Replace(tempFile, targetFile, null);
            }
            catch
            {
                // Fallback for non-NTFS drives (FAT32, exFAT, network shares)
                File.Copy(tempFile, targetFile, true);
                try { File.Delete(tempFile); } catch { }
            }
        }
        else
        {
            File.Move(tempFile, targetFile);
        }
    }
}
