using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Stokendra.Data.Interfaces;
using Stokendra.Infrastructure;
using Stokendra.Services;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Threading.Tasks;
using System.IO;
using System.Linq;

namespace Stokendra.ViewModels;

public partial class SettingsViewModel : ViewModelBase
{
    private readonly IUserRepository _users;
    private readonly IConfigRepository _config;
    private readonly IDialogService _dialogService;
    private readonly IBackupService _backupService;
    private readonly IDbConnectionFactory _connectionFactory;
    private readonly IUpdateService _updateService;

    [ObservableProperty] private string _companyName   = "";
    [ObservableProperty] private string _dbPath        = "";
    [ObservableProperty] private string _oldPassword   = "";
    [ObservableProperty] private string _newPassword   = "";
    [ObservableProperty] private string _confirmPassword = "";
    [ObservableProperty] private string _statusMessage = "";
    [ObservableProperty] private bool   _isSuccess;
    [ObservableProperty] private string _appVersion    = "";
    [ObservableProperty] private string _autoBackupPath = "";
    
    // New detailed & smart properties
    [ObservableProperty] private string _selectedLanguage = "Türkçe";
    [ObservableProperty] private int? _lowStockThreshold = 3;
    [ObservableProperty] private string _masterSecurityCode = "";
    [ObservableProperty] private string _databaseSize = "";

    public List<string> Languages { get; } = new() { "Türkçe", "English" };

    public SettingsViewModel(
        IUserRepository users,
        IConfigRepository config,
        IDialogService dialogService,
        IBackupService backupService,
        IDbConnectionFactory connectionFactory,
        IUpdateService updateService)
    {
        _users = users;
        _config = config;
        _dialogService = dialogService;
        _backupService = backupService;
        _connectionFactory = connectionFactory;
        _updateService = updateService;
        Load();
    }

    private void Load()
    {
        var settings = AppServices.Current.Settings;
        CompanyName       = settings.CompanyName;
        DbPath            = settings.DbPath;
        AutoBackupPath    = settings.AutoBackupPath;
        LowStockThreshold = settings.LowStockThreshold;
        MasterSecurityCode = ""; // Tek yönlü PBKDF2 karması saklandığı için düz metin geri yüklenmez
        SelectedLanguage  = settings.Language == "en" ? "English" : "Türkçe";
        
        AppVersion = AppInfo.VersionString;
        
        UpdateDatabaseInfo();
    }

    private void UpdateDatabaseInfo()
    {
        try
        {
            string effectiveDbPath = string.IsNullOrWhiteSpace(DbPath)
                ? AppPaths.DefaultDatabasePath
                : DbPath;

            if (File.Exists(effectiveDbPath))
            {
                var fileInfo = new FileInfo(effectiveDbPath);
                double sizeInKb = fileInfo.Length / 1024.0;
                DatabaseSize = sizeInKb > 1024 
                    ? $"{(sizeInKb / 1024.0):N2} MB" 
                    : $"{sizeInKb:N0} KB";
            }
            else
            {
                DatabaseSize = LocalizationManager.L("db_size_unknown");
            }
        }
        catch
        {
            DatabaseSize = LocalizationManager.L("db_size_unknown");
        }
    }



    [RelayCommand]
    public async Task SaveSettingsAsync()
    {
        if (!EnsureCanEditForSession()) return;

        string trimmedSecurityInput = (MasterSecurityCode ?? "").Trim();
        if (!string.IsNullOrEmpty(trimmedSecurityInput) && trimmedSecurityInput.Length < 4)
        {
            await _dialogService.ShowMessageAsync(LocalizationManager.L("error"), LocalizationManager.L("security_code_required"));
            return;
        }

        int normalizedThreshold = Math.Max(0, LowStockThreshold ?? 0);
        LowStockThreshold = normalizedThreshold;

        var settings = AppServices.Current.Settings;
        int previousThreshold = settings.LowStockThreshold;
        settings.CompanyName = (CompanyName ?? "").Trim();
        settings.AutoBackupPath = (AutoBackupPath ?? "").Trim();
        settings.LowStockThreshold = normalizedThreshold;

        if (!string.IsNullOrEmpty(trimmedSecurityInput))
        {
            string hashed = await Task.Run(() => SecurityCodeHasher.Hash(trimmedSecurityInput));
            settings.MasterSecurityCodeHash = hashed;
            MasterSecurityCode = "";
        }
        else if (string.IsNullOrWhiteSpace(settings.MasterSecurityCodeHash))
        {
            settings.MasterSecurityCodeHash = await Task.Run(SecurityCodeHasher.GetDefaultHash);
        }
        
        string newLang = SelectedLanguage == "English" ? "en" : "tr";
        bool langChanged = newLang != settings.Language;
        settings.Language = newLang;

        string normalizedIncomingDbPath = string.IsNullOrWhiteSpace(DbPath) ? "" : DbPath.Trim();
        string normalizedCurrentDbPath = string.IsNullOrWhiteSpace(settings.DbPath) ? "" : settings.DbPath.Trim();
        bool dbPathChanged = !string.Equals(normalizedIncomingDbPath, normalizedCurrentDbPath, StringComparison.OrdinalIgnoreCase);
        if (dbPathChanged)
        {
            settings.DbPath = normalizedIncomingDbPath;
        }

        bool saved = await settings.SaveAsync();
        if (saved)
        {
            try
            {
                await _config.SetConfigsAsync(new Dictionary<string, string>
                {
                    { "CompanyName", settings.CompanyName },
                    { "AutoBackupPath", settings.AutoBackupPath },
                    { "DbPath", settings.DbPath },
                    { "LowStockThreshold", settings.LowStockThreshold.ToString() },
                    { "MasterSecurityCodeHash", settings.MasterSecurityCodeHash },
                    { "LastSettingsUpdated", DateTime.Now.ToString("dd.MM.yyyy HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture) }
                });
                _config.WriteAuditLog("Update", "AppConfig", 0, $"Settings updated. Company: {settings.CompanyName}, BackupPath: {settings.AutoBackupPath}");
            }
            catch (Exception ex)
            {
                AppLogger.LogError("Failed to update database AppConfig or AuditLog", ex);
            }



            if (previousThreshold != settings.LowStockThreshold)
            {
                DataEvents.NotifyChanged(DataDomain.StockCards);
            }

            if (langChanged || dbPathChanged)
            {
                StatusMessage = LocalizationManager.L("saved_restart");
                IsSuccess     = true;

                string infoTitle = LocalizationManager.L("info");
                string infoMsg = langChanged 
                    ? LocalizationManager.L("restart_required") 
                    : LocalizationManager.L("db_path_changed_restart");

                await _dialogService.ShowMessageAsync(infoTitle, infoMsg);

                try
                {
                    string? processPath = Environment.ProcessPath;
                    if (!string.IsNullOrEmpty(processPath))
                    {
                        System.Diagnostics.Process.Start(processPath);
                    }
                    if (AppServices.TryGetCurrent(out var app))
                    {
                        app?.Dispose();
                    }
                    Environment.Exit(0);
                }
                catch (Exception ex)
                {
                    AppLogger.LogError("Failed to restart application automatically", ex);
                }
            }
            else
            {
                StatusMessage = LocalizationManager.L("settings_saved");
                IsSuccess     = true;
            }
        }
        else
        {
            StatusMessage = LocalizationManager.L("save_settings_failed");
            IsSuccess     = false;
        }
    }

    [RelayCommand]
    public async Task SelectBackupFolder()
    {
        if (!EnsureCanEditForSession()) return;
        var path = await _dialogService.OpenFolderAsync(LocalizationManager.L("select_backup_folder_title"));
        if (!string.IsNullOrEmpty(path))
        {
            AutoBackupPath = path;
        }
    }

    [RelayCommand]
    public async Task SelectDbFile()
    {
        if (!EnsureCanEditForSession()) return;
        var path = await _dialogService.OpenFileAsync(LocalizationManager.L("select_db_file_title"), LocalizationManager.L("db_file_filter"));
        if (!string.IsNullOrEmpty(path))
        {
            DbPath = path;
            UpdateDatabaseInfo();
        }
    }

    [RelayCommand]
    public void ResetDbPath()
    {
        if (!EnsureCanEditForSession()) return;
        DbPath = "";
        UpdateDatabaseInfo();
    }

    [RelayCommand]
    public async Task ChangePasswordAsync()
    {
        StatusMessage = "";
        IsSuccess     = false;
 
        if (string.IsNullOrWhiteSpace(OldPassword) ||
            string.IsNullOrWhiteSpace(NewPassword) ||
            string.IsNullOrWhiteSpace(ConfirmPassword))
        {
            StatusMessage = LocalizationManager.L("fill_all_password_fields");
            return;
        }

        if (NewPassword != ConfirmPassword)
        {
            StatusMessage = LocalizationManager.L("passwords_dont_match");
            return;
        }

        var policyError = _users.ValidatePasswordPolicy(NewPassword,
            AppServices.Current.Session?.Username);
        if (!string.IsNullOrEmpty(policyError))
        {
            StatusMessage = policyError;
            return;
        }

        var username = AppServices.Current.Session?.Username ?? "admin";

        bool ok = await _users.ChangePasswordAsync(username, OldPassword, NewPassword);
        if (ok)
        {
            StatusMessage   = LocalizationManager.L("password_changed_success");
            IsSuccess       = true;
            OldPassword     = "";
            NewPassword     = "";
            ConfirmPassword = "";
        }
        else
        {
            StatusMessage = LocalizationManager.L("current_password_incorrect");
        }
    }

    [RelayCommand]
    public async Task DatabaseBackupAsync()
    {
        if (!EnsureCanEditForSession()) return;
        string fileName = $"Stokendra_DB_{DateTime.Now:yyyyMMdd_HHmm}.db";
        string? destPath = await _dialogService.SaveFileAsync(LocalizationManager.L("save_db_backup_title"), fileName, LocalizationManager.L("db_file_filter"));
        
        if (string.IsNullOrEmpty(destPath)) return;

        try
        {
            StatusMessage = LocalizationManager.L("db_backing_up");
            await Task.Run(() => {
                _config.CreateBackup(destPath);
            });
            StatusMessage = LocalizationManager.L("db_backup_success");
            IsSuccess = true;
            await _dialogService.ShowMessageAsync(LocalizationManager.L("success"), LocalizationManager.L("db_backup_dialog_msg"));
        }
        catch (Exception ex)
        {
            AppLogger.LogError("Database backup error", ex);
            StatusMessage = $"{LocalizationManager.L("error")}: {ex.Message}";
            IsSuccess = false;
        }
    }

    [RelayCommand]
    public async Task FullBackupAsync()
    {
        if (!EnsureCanEditForSession()) return;
        string? zipPath = await _dialogService.SaveFileAsync(LocalizationManager.L("save_full_excel_backup_title"), 
            $"Stokendra_FullExcel_Backup_{DateTime.Now:ddMMyyyy}.zip", LocalizationManager.L("zip_file_filter"));
        if (string.IsNullOrEmpty(zipPath)) return;

        try
        {
            StatusMessage = LocalizationManager.L("full_backup_preparing");
            
            string tempZip = await _backupService.ExportAllExcelAsync(Path.GetTempPath());
            
            if (File.Exists(zipPath)) File.Delete(zipPath);
            File.Copy(tempZip, zipPath, true);
            try { File.Delete(tempZip); } catch { }

            StatusMessage = LocalizationManager.L("full_backup_success");
            IsSuccess = true;
            await _dialogService.ShowMessageAsync(LocalizationManager.L("success"), LocalizationManager.L("full_backup_dialog_msg"));
        }
        catch (Exception ex)
        {
            AppLogger.LogError("Full zip backup error", ex);
            StatusMessage = $"{LocalizationManager.L("error")}: {ex.Message}";
            IsSuccess = false;
        }
    }

    [RelayCommand]
    public async Task TruncateAuditLog()
    {
        if (!EnsureCanEditForSession()) return;
        bool confirm = await _dialogService.ShowConfirmAsync(LocalizationManager.L("audit_log_clear_confirm_title"), LocalizationManager.L("audit_log_clear_confirm_msg"));
        if (!confirm) return;

        try
        {
            await Task.Run(() => _config.TruncateAuditLog());
            StatusMessage = LocalizationManager.L("audit_log_cleared_success");
            IsSuccess = true;
            await _dialogService.ShowMessageAsync(LocalizationManager.L("success"), LocalizationManager.L("audit_log_cleared_dialog_msg"));
        }
        catch (Exception ex)
        {
            AppLogger.LogError("Audit log truncate error", ex);
            StatusMessage = $"{LocalizationManager.L("error")}: {ex.Message}";
            IsSuccess = false;
        }
    }

    [RelayCommand]
    public async Task CheckDatabaseIntegrityAsync()
    {
        if (!EnsureCanEditForSession()) return;
        StatusMessage = LocalizationManager.L("db_integrity_checking");
        IsSuccess = false;

        try
        {
            string result = await Task.Run(() =>
            {
                using var conn = _connectionFactory.CreateConnection();
                using var cmd = conn.CreateCommand();
                cmd.CommandText = "PRAGMA integrity_check;";
                var val = cmd.ExecuteScalar()?.ToString();
                return val ?? LocalizationManager.L("db_integrity_unknown_error");
            });

            if (result.Equals("ok", StringComparison.OrdinalIgnoreCase))
            {
                StatusMessage = LocalizationManager.L("db_integrity_success_status");
                IsSuccess = true;
                await _dialogService.ShowMessageAsync(LocalizationManager.L("success"), LocalizationManager.L("db_integrity_success_dialog_msg"));
            }
            else
            {
                StatusMessage = string.Format(LocalizationManager.L("db_integrity_failed_status"), result);
                IsSuccess = false;
                await _dialogService.ShowMessageAsync(LocalizationManager.L("error"), string.Format(LocalizationManager.L("db_integrity_failed_dialog_msg"), result));
            }
        }
        catch (Exception ex)
        {
            AppLogger.LogError("Database integrity check error", ex);
            StatusMessage = $"{LocalizationManager.L("error")}: {ex.Message}";
            IsSuccess = false;
        }
    }

    [RelayCommand]
    public async Task OptimizeDatabaseAsync()
    {
        if (!EnsureCanEditForSession()) return;
        StatusMessage = LocalizationManager.L("db_optimizing");
        IsSuccess = false;

        try
        {
            await Task.Run(() =>
            {
                using var conn = _connectionFactory.CreateConnection();
                using var cmd = conn.CreateCommand();
                cmd.CommandText = "VACUUM;";
                cmd.ExecuteNonQuery();
            });

            UpdateDatabaseInfo();
            StatusMessage = LocalizationManager.L("db_optimize_success_status");
            IsSuccess = true;
            await _dialogService.ShowMessageAsync(LocalizationManager.L("success"), LocalizationManager.L("db_optimize_success_dialog_msg"));
        }
        catch (Exception ex)
        {
            AppLogger.LogError("Database vacuum error", ex);
            StatusMessage = $"{LocalizationManager.L("error")}: {ex.Message}";
            IsSuccess = false;
        }
    }



    [RelayCommand]
    public async Task CheckForUpdatesAsync()
    {
        StatusMessage = LocalizationManager.L("checking_updates");
        IsSuccess = false;

        try
        {
            var updateInfo = await _updateService.CheckForUpdateAsync();
            if (updateInfo == null)
            {
                throw new Exception(LocalizationManager.L("update_check_failed"));
            }

            string currentVersionStr = (AppVersion ?? "").TrimStart('v', 'V').Split('-')[0];
            if (!Version.TryParse(currentVersionStr, out var currentVersion))
            {
                throw new FormatException(LocalizationManager.L("invalid_version_format"));
            }

            if (updateInfo.Version > currentVersion)
            {
                StatusMessage = string.Format(LocalizationManager.L("update_available"), updateInfo.TagName, AppVersion);
                IsSuccess = true;

                bool goToDownload = await _dialogService.ShowConfirmAsync(
                    LocalizationManager.L("update_title"), 
                    string.Format(LocalizationManager.L("update_available"), updateInfo.TagName, AppVersion)
                );

                if (goToDownload)
                {
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                    {
                        FileName = updateInfo.HtmlUrl,
                        UseShellExecute = true
                    });
                }
            }
            else
            {
                StatusMessage = string.Format(LocalizationManager.L("up_to_date"), AppVersion);
                IsSuccess = true;
                await _dialogService.ShowMessageAsync(
                    LocalizationManager.L("info"), 
                    string.Format(LocalizationManager.L("up_to_date"), AppVersion)
                );
            }
        }
        catch (Exception ex)
        {
            AppLogger.LogError("Check updates error", ex);
            StatusMessage = string.Format(LocalizationManager.L("update_error"), ex.Message);
            IsSuccess = false;
            await _dialogService.ShowMessageAsync(
                LocalizationManager.L("error"), 
                string.Format(LocalizationManager.L("update_error"), ex.Message)
            );
        }
    }

    public override void RefreshSession()
    {
        base.RefreshSession();
        OldPassword = "";
        NewPassword = "";
        ConfirmPassword = "";
        StatusMessage = "";
        IsSuccess = false;
        Load();
    }

}
