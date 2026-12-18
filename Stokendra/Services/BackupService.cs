using System.IO.Compression;
using Stokendra.Infrastructure;
using Stokendra.Models;
using Stokendra.Data.Interfaces;
using System.Collections.Generic;
using System.Threading.Tasks;
using System;
using System.IO;
using System.Linq;

namespace Stokendra.Services;

public class BackupService : IBackupService
{
    private readonly AppSettings _settings;
    private readonly IConfigRepository _configRepository;
    private readonly IReportRepository _reportRepository;
    private readonly IStockCardRepository _stockCardRepository;
    private readonly IMovementRepository _movementRepository;
    private readonly IServiceRecordRepository _serviceRecordRepository;
    private readonly INoteRepository _noteRepository;
    private readonly IDepartmentRepository _departmentRepository;
    private readonly IDbConnectionFactory _connectionFactory;

    public BackupService(
        AppSettings settings,
        IConfigRepository configRepository,
        IReportRepository reportRepository,
        IStockCardRepository stockCardRepository,
        IMovementRepository movementRepository,
        IServiceRecordRepository serviceRecordRepository,
        INoteRepository noteRepository,
        IDepartmentRepository departmentRepository,
        IDbConnectionFactory connectionFactory)
    {
        _settings = settings;
        _configRepository = configRepository;
        _reportRepository = reportRepository;
        _stockCardRepository = stockCardRepository;
        _movementRepository = movementRepository;
        _serviceRecordRepository = serviceRecordRepository;
        _noteRepository = noteRepository;
        _departmentRepository = departmentRepository;
        _connectionFactory = connectionFactory;
    }

    public async Task CheckAutoBackupAsync()
    {
        try
        {
            var path = _settings.AutoBackupPath;
            if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path)) return;

            var lastBackup = _settings.LastBackupDate;
            if (lastBackup.HasValue)
            {
                var elapsedDays = (DateTime.Now.Date - lastBackup.Value.Date).TotalDays;
                // If last backup was within the last 3 days and clock has not jumped backward into the past
                if (elapsedDays >= 0 && elapsedDays < 3) return;
            }

            // Arka planda tam yedeklemeyi başlat (UI'ı kilitlememek için Task.Run kullanıyoruz)
            await Task.Run(async () => 
            {
                try
                {
                    await PerformBackupAsync(path);
                    CleanOldBackups(path, 7);
                }
                catch (Exception ex)
                {
                    AppLogger.LogError("Auto backup execution failed.", ex);
                    throw; // Re-throw to prevent updating LastBackupDate
                }
            });

            _settings.LastBackupDate = DateTime.Now;
            _settings.Save();
        }
        catch (Exception ex)
        {
            AppLogger.LogError("Auto backup background check failed.", ex);
        }
    }

    private void CleanOldBackups(string destFolder, int keepDays)
    {
        try
        {
            var files = Directory.GetFiles(destFolder, "Stokendra_FullBackup_*.zip");
            foreach (var file in files)
            {
                var fileInfo = new FileInfo(file);
                if ((DateTime.Now - fileInfo.CreationTime).TotalDays > keepDays)
                {
                    fileInfo.Delete();
                }
            }
        }
        catch (Exception ex) { AppLogger.LogError("CleanOldBackups failed", ex); }
    }

    public async Task<string> PerformBackupAsync(string destFolder)
    {
        string timestamp = DateTime.Now.ToString("yyyyMMdd_HHmm");
        string tempDir = Path.Combine(Path.GetTempPath(), $"Stokendra_Backup_{timestamp}_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            CopyDatabase(tempDir);
            await ExportStokKartlariAsync(tempDir);
            await ExportStokHareketleriAsync(tempDir);
            await ExportServisKayitlariAsync(tempDir);
            await ExportNotlarAsync(tempDir);
            await ExportDepartmanlarAsync(tempDir);
            await ExportBirimlerAsync(tempDir);
            await ExportAuditLogAsync(tempDir);

            string zipFile = Path.Combine(destFolder, $"Stokendra_FullBackup_{timestamp}.zip");
            if (File.Exists(zipFile)) File.Delete(zipFile);
            
            await Task.Run(() => ZipFile.CreateFromDirectory(tempDir, zipFile, CompressionLevel.Fastest, false));
            return zipFile;
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
        }
    }

    public async Task<string> ExportAllExcelAsync(string destFolder)
    {
        string timestamp = DateTime.Now.ToString("yyyyMMdd_HHmm");
        string tempDir = Path.Combine(Path.GetTempPath(), $"Stokendra_Excel_{timestamp}_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            await ExportStokKartlariAsync(tempDir);
            await ExportStokHareketleriAsync(tempDir);
            await ExportServisKayitlariAsync(tempDir);
            await ExportNotlarAsync(tempDir);
            await ExportDepartmanlarAsync(tempDir);
            await ExportBirimlerAsync(tempDir);
            await ExportAuditLogAsync(tempDir);

            string zipFile = Path.Combine(destFolder, $"Stokendra_ExcelExport_{timestamp}_{Guid.NewGuid():N}.zip");
            if (File.Exists(zipFile)) File.Delete(zipFile);
            
            await Task.Run(() => ZipFile.CreateFromDirectory(tempDir, zipFile, CompressionLevel.Fastest, false));
            return zipFile;
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
        }
    }

    private void CopyDatabase(string tempDir)
    {
        string? liveDbPath = null;
        if (AppServices.TryGetCurrent(out var app) && app != null)
            liveDbPath = app.Database.DatabasePath;

        string dbPath = !string.IsNullOrWhiteSpace(liveDbPath)
            ? liveDbPath
            : (!string.IsNullOrWhiteSpace(_settings.DbPath) ? _settings.DbPath : AppPaths.DefaultDatabasePath);

        if (!File.Exists(dbPath)) return;

        string destFile = Path.Combine(tempDir, "stok.db");
        _configRepository.CreateBackup(destFile);

        string origName = Path.GetFileName(dbPath);
        if (!origName.Equals("stok.db", StringComparison.OrdinalIgnoreCase))
        {
            File.Copy(destFile, Path.Combine(tempDir, origName), true);
        }
    }

    private static IEnumerable<T> StreamPaged<T>(Func<int, int, List<T>> fetchPage, int pageSize = 5000)
    {
        int page = 1;
        while (true)
        {
            var batch = fetchPage(page, pageSize);
            if (batch == null || batch.Count == 0) yield break;
            foreach (var item in batch)
                yield return item;
            if (batch.Count < pageSize) yield break;
            page++;
        }
    }

    private async Task ExportStokKartlariAsync(string tempDir)
    {
        string[] headers = { "KodNo", "Stok Adı", "Kategori", "Birim", "MinStok", "Açıklama", "Oluşturulma Tarihi", "Güncellenme Tarihi" };
        string filePath = Path.Combine(tempDir, "StokKartlari.xlsx");
        await Task.Run(() => ExcelService.ExportStreaming(
            filePath,
            "StokKartlari",
            headers,
            StreamPaged((page, size) => _stockCardRepository.GetPagedAsync(page, size, null, null).GetAwaiter().GetResult()),
            k => new object?[] { k.Code, k.Name, k.Category, k.Unit, k.MinStock, k.Description, k.CreatedAt, k.UpdatedAt }
        ));
    }

    private async Task ExportStokHareketleriAsync(string tempDir)
    {
        string[] headers = { "Stok Kodu", "Stok Adı", "Teslim Edilen", "Tür ([G] Giriş / [Ç] Çıkış)", "Miktar", "Departman", "Tarih (dd.MM.yyyy)", "Açıklama" };
        string filePath = Path.Combine(tempDir, "StokHareketleri.xlsx");
        await Task.Run(() => ExcelService.ExportStreaming(
            filePath,
            "StokHareketleri",
            headers,
            StreamPaged((page, size) => _movementRepository.GetPagedAsync(page, size).GetAwaiter().GetResult()),
            h => new object?[] {
                h.StockCardCode,
                h.StockCardName,
                h.Recipient,
                h.TypeEnum switch
                {
                    MovementType.Entry => "[G] Giriş",
                    MovementType.Exit => "[Ç] Çıkış",
                    _ => "[B] Boş"
                },
                h.Quantity,
                h.Department,
                h.Date.ToString("dd.MM.yyyy HH:mm"),
                h.Description
            }
        ));
    }

    private async Task ExportServisKayitlariAsync(string tempDir)
    {
        string[] headers = { "Bakım Tarihi", "Cihaz Adı", "Seri Numarası", "Firma", "Sorun", "Sonuç" };
        string filePath = Path.Combine(tempDir, "ServisKayitlari.xlsx");
        await Task.Run(() => ExcelService.ExportStreaming(
            filePath,
            "ServisKayitlari",
            headers,
            StreamPaged((page, size) => _serviceRecordRepository.GetPagedAsync(page, size, null, null, null).GetAwaiter().GetResult()),
            s => new object?[] {
                s.ServiceDate.ToString("dd.MM.yyyy"),
                s.DeviceName,
                s.SerialNumber,
                s.Company,
                s.Issue,
                s.Result
            }
        ));
    }

    private async Task ExportNotlarAsync(string tempDir)
    {
        if (await _noteRepository.GetCountAsync() == 0) return;
        string[] headers = { "ID", "Tarih", "Başlık", "İçerik" };
        string filePath = Path.Combine(tempDir, "Notlar.xlsx");
        await Task.Run(() => ExcelService.ExportStreaming(
            filePath,
            "Notlar",
            headers,
            StreamPaged((page, size) => _noteRepository.GetPagedAsync(page, size).GetAwaiter().GetResult()),
            n => new object?[] {
                n.Id,
                n.CreatedAt.ToString("dd.MM.yyyy HH:mm"),
                n.Title,
                n.Content
            }
        ));
    }

    private async Task ExportDepartmanlarAsync(string tempDir)
    {
        var deptlar = await _departmentRepository.GetAllAsync();
        if (deptlar.Count == 0) return;
        string[] headers = { "Departman Adı" };
        string filePath = Path.Combine(tempDir, "Departmanlar.xlsx");
        await Task.Run(() => ExcelService.ExportToExcel(
            filePath,
            "Departmanlar",
            headers,
            deptlar,
            d => new object?[] { d }
        ));
    }

    private async Task ExportBirimlerAsync(string tempDir)
    {
        var birimler = _configRepository.GetUnits();
        if (birimler.Count == 0) return;
        string[] headers = { "ID", "Birim Adı" };
        string filePath = Path.Combine(tempDir, "Birimler.xlsx");
        await Task.Run(() => ExcelService.ExportToExcel(
            filePath,
            "Birimler",
            headers,
            birimler,
            b => new object?[] { b.Id, b.Name }
        ));
    }

    private async Task ExportAuditLogAsync(string tempDir)
    {
        using var conn = _connectionFactory.CreateConnection();
        using var countCmd = conn.CreateCommand();
        countCmd.CommandText = "SELECT EXISTS(SELECT 1 FROM AuditLog)";
        if (Convert.ToInt32(await countCmd.ExecuteScalarAsync()) == 0) return;

        string[] headers = { "ID", "Tarih", "İşlem Tipi", "Tablo", "Kayıt ID", "Detay" };
        string filePath = Path.Combine(tempDir, "AuditLog.xlsx");
        await Task.Run(() =>
        {
            static IEnumerable<(int Id, string Date, string Action, string TableName, int RecordId, string Details)> StreamAudit(IDbConnectionFactory factory)
            {
                using var c = factory.CreateConnection();
                using var cmd = c.CreateCommand();
                cmd.CommandText = "SELECT Id, Date, Action, TableName, RecordId, Details FROM AuditLog ORDER BY Id DESC LIMIT 10000";
                using var reader = cmd.ExecuteReader();
                while (reader.Read())
                {
                    yield return (
                        reader.GetInt32(0),
                        reader.IsDBNull(1) ? "" : reader.GetString(1),
                        reader.IsDBNull(2) ? "" : reader.GetString(2),
                        reader.IsDBNull(3) ? "" : reader.GetString(3),
                        reader.IsDBNull(4) ? 0 : reader.GetInt32(4),
                        reader.IsDBNull(5) ? "" : reader.GetString(5)
                    );
                }
            }

            ExcelService.ExportStreaming(
                filePath,
                "AuditLog",
                headers,
                StreamAudit(_connectionFactory),
                r => new object?[] { r.Id, r.Date, r.Action, r.TableName, r.RecordId, r.Details }
            );
        });
    }
}
