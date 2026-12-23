using Xunit;
using NSubstitute;
using Stokendra.Data;
using Stokendra.ViewModels;
using Stokendra.Data.Interfaces;
using Stokendra.Services;
using Stokendra.Infrastructure;
using System;
using System.IO;
using System.Threading.Tasks;
using System.Data;

namespace Stokendra.Tests;

public class DialogShownException : Exception
{
    public string Title { get; }
    public DialogShownException(string title, string message) : base(message)
    {
        Title = title;
    }
}

public class SettingsViewModelTests : IDisposable
{
    private readonly string _tempDbPath;
    private readonly Database _database;
    private readonly AppServices _appServices;
    private readonly TestSandbox _sandbox;

    private readonly IUserRepository _usersMock;
    private readonly IConfigRepository _configMock;
    private readonly IDialogService _dialogServiceMock;
    private readonly IBackupService _backupServiceMock;
    private readonly IDbConnectionFactory _connectionFactoryMock;
    private readonly IUpdateService _updateServiceMock;

    public SettingsViewModelTests()
    {
        LocalizationManager.Initialize("tr");
        _sandbox = new TestSandbox();
        
        _tempDbPath = Path.Combine(Path.GetTempPath(), $"Stokendra_Test_Settings_{Guid.NewGuid():N}.db");
        _database = new Database(_tempDbPath);

        var appSettings = new AppSettings
        {
            DbPath = _tempDbPath,
            CompanyName = "Initial Company",
            Language = "tr",
            AutoBackupPath = Path.Combine(Path.GetTempPath(), "InitialBackup"),
            LowStockThreshold = 3,
            MasterSecurityCode = "1234"
        };
        _appServices = new AppServices(appSettings, _database);

        _usersMock = Substitute.For<IUserRepository>();
        _configMock = Substitute.For<IConfigRepository>();
        _dialogServiceMock = Substitute.For<IDialogService>();
        _backupServiceMock = Substitute.For<IBackupService>();
        _connectionFactoryMock = Substitute.For<IDbConnectionFactory>();
        _updateServiceMock = Substitute.For<IUpdateService>();
    }

    public void Dispose()
    {
        _appServices.Dispose();
        _database.Dispose();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        if (File.Exists(_tempDbPath))
        {
            try { File.Delete(_tempDbPath); } catch { }
        }
        _sandbox.Dispose();
    }

    private SettingsViewModel CreateViewModel(IDbConnectionFactory? connFactory = null)
    {
        return new SettingsViewModel(
            _usersMock,
            _configMock,
            _dialogServiceMock,
            _backupServiceMock,
            connFactory ?? new SqliteConnectionFactory(_tempDbPath),
            _updateServiceMock
        );
    }

    [Fact]
    public async Task Test_SaveSettings_SavesCorrectly_WhenNoLanguageOrDbPathChange()
    {
        // Arrange
        var vm = CreateViewModel();
        vm.CompanyName = "Updated Company Ltd";
        vm.AutoBackupPath = "C:\\NewBackup";
        vm.LowStockThreshold = 8;
        vm.MasterSecurityCode = "8888";
        vm.SelectedLanguage = "Türkçe"; // Match initial "tr" -> no change

        // Act
        await vm.SaveSettingsAsync();

        // Assert
        Assert.Equal(LocalizationManager.L("settings_saved"), vm.StatusMessage);
        Assert.True(vm.IsSuccess);
        Assert.Equal("", vm.MasterSecurityCode); // Cleared from input box after hashing
        
        // Verify values saved to AppServices Settings (hashed, never plaintext!)
        var settings = AppServices.Current.Settings;
        Assert.Equal("Updated Company Ltd", settings.CompanyName);
        Assert.Equal("C:\\NewBackup", settings.AutoBackupPath);
        Assert.Equal(8, settings.LowStockThreshold);
        Assert.Null(settings.MasterSecurityCode);
        Assert.StartsWith("v4:", settings.MasterSecurityCodeHash);
        Assert.True(settings.VerifyMasterSecurityCode("8888"));
        Assert.False(settings.VerifyMasterSecurityCode("1234"));

        // Verify raw JSON on disk does NOT contain plaintext security code
        string savedJson = File.ReadAllText(AppPaths.SettingsFilePath);
        Assert.DoesNotContain("\"8888\"", savedJson);
        Assert.DoesNotContain("\"MasterSecurityCode\"", savedJson);
        Assert.Contains("\"MasterSecurityCodeHash\"", savedJson);

        // Verify values pushed atomically to Database Config Repo
        await _configMock.Received(1).SetConfigsAsync(
            Arg.Is<System.Collections.Generic.IEnumerable<System.Collections.Generic.KeyValuePair<string, string>>>(entries =>
                System.Linq.Enumerable.Any(entries, kv => kv.Key == "CompanyName" && kv.Value == "Updated Company Ltd") &&
                System.Linq.Enumerable.Any(entries, kv => kv.Key == "LowStockThreshold" && kv.Value == "8") &&
                System.Linq.Enumerable.Any(entries, kv => kv.Key == "MasterSecurityCodeHash" && kv.Value.StartsWith("v4:"))),
            Arg.Any<System.Threading.CancellationToken>());
        _configMock.Received(1).WriteAuditLog("Update", "AppConfig", 0, Arg.Any<string>());
    }

    [Fact]
    public async Task Test_SaveSettings_LanguageChange_TriggersRestartFlow()
    {
        // Arrange
        var vm = CreateViewModel();
        vm.SelectedLanguage = "English"; // Init was Türkçe -> changes to en

        // Intercept the restart dialog show to prevent calling Environment.Exit(0)
        _dialogServiceMock.When(x => x.ShowMessageAsync(Arg.Any<string>(), Arg.Any<string>()))
            .Do(x => throw new DialogShownException(x.ArgAt<string>(0), x.ArgAt<string>(1)));

        // Act & Assert
        var ex = await Assert.ThrowsAsync<DialogShownException>(() => vm.SaveSettingsAsync());
        
        Assert.Equal(LocalizationManager.L("info"), ex.Title);
        Assert.Equal(LocalizationManager.L("restart_required"), ex.Message);
        Assert.Equal("en", AppServices.Current.Settings.Language);
    }

    [Fact]
    public async Task Test_SaveSettings_DbPathChange_TriggersRestartFlow()
    {
        // Arrange
        var vm = CreateViewModel();
        string newDbPath = Path.Combine(Path.GetTempPath(), "AnotherDatabase.db");
        vm.DbPath = newDbPath; // Changes path

        // Intercept dialog show to prevent exit
        _dialogServiceMock.When(x => x.ShowMessageAsync(Arg.Any<string>(), Arg.Any<string>()))
            .Do(x => throw new DialogShownException(x.ArgAt<string>(0), x.ArgAt<string>(1)));

        // Act & Assert
        var ex = await Assert.ThrowsAsync<DialogShownException>(() => vm.SaveSettingsAsync());

        Assert.Equal(LocalizationManager.L("info"), ex.Title);
        Assert.Equal(LocalizationManager.L("db_path_changed_restart"), ex.Message);
        Assert.Equal(newDbPath, AppServices.Current.Settings.DbPath);
    }

    [Fact]
    public async Task Test_SaveSettings_DbWriteError_DoesNotCrash()
    {
        // Arrange
        var vm = CreateViewModel();
        vm.CompanyName = "Error Corp";

        // Throws DB exception during SetConfigsAsync
        _configMock.When(x => x.SetConfigsAsync(Arg.Any<System.Collections.Generic.IEnumerable<System.Collections.Generic.KeyValuePair<string, string>>>(), Arg.Any<System.Threading.CancellationToken>()))
            .Do(x => throw new Exception("Simulated SQLite write failure"));

        // Act
        await vm.SaveSettingsAsync();

        // Assert
        // Should catch the write error, log it, and complete without throwing
        Assert.Equal(LocalizationManager.L("settings_saved"), vm.StatusMessage);
        Assert.True(vm.IsSuccess);
    }

    [Fact]
    public void Test_DefaultRecoveryCode_1951_IsHashedAndNeverStoredInPlaintext()
    {
        var fresh = new AppSettings();
        Assert.Null(fresh.MasterSecurityCode);
        Assert.StartsWith("v4:", fresh.MasterSecurityCodeHash);
        Assert.DoesNotContain("1951", fresh.MasterSecurityCodeHash);
        Assert.True(fresh.VerifyMasterSecurityCode("1951"));
        Assert.False(fresh.VerifyMasterSecurityCode("0000"));

        Assert.True(fresh.Save());
        string diskJson = File.ReadAllText(AppPaths.SettingsFilePath);
        Assert.DoesNotContain("1951", diskJson);
        Assert.DoesNotContain("\"MasterSecurityCode\"", diskJson);
        Assert.Contains("\"MasterSecurityCodeHash\"", diskJson);

        // Legacy plaintext migration on Load()
        File.WriteAllText(AppPaths.SettingsFilePath, "{ \"Language\": \"tr\", \"MasterSecurityCode\": \"1951\" }");
        var upgraded = AppSettings.Load();
        Assert.True(upgraded.VerifyMasterSecurityCode("1951"));
        string upgradedDiskJson = File.ReadAllText(AppPaths.SettingsFilePath);
        Assert.DoesNotContain("\"1951\"", upgradedDiskJson);
        Assert.DoesNotContain("\"MasterSecurityCode\"", upgradedDiskJson);
        Assert.Contains("\"MasterSecurityCodeHash\"", upgradedDiskJson);
    }

    [Fact]
    public async Task Test_ResetDbPath_ClearsCustomPathAndTriggersRestartFlow()
    {
        var vm = CreateViewModel();
        Assert.NotEmpty(vm.DbPath);

        vm.ResetDbPathCommand.Execute(null);
        Assert.Equal("", vm.DbPath);

        _dialogServiceMock.When(x => x.ShowMessageAsync(Arg.Any<string>(), Arg.Any<string>()))
            .Do(x => throw new DialogShownException(x.ArgAt<string>(0), x.ArgAt<string>(1)));

        var ex = await Assert.ThrowsAsync<DialogShownException>(() => vm.SaveSettingsAsync());
        Assert.Equal(LocalizationManager.L("db_path_changed_restart"), ex.Message);
        Assert.Equal("", AppServices.Current.Settings.DbPath);
    }

    [Fact]
    public async Task Test_SelectBackupFolder_UpdatesProperty()
    {
        // Arrange
        var vm = CreateViewModel();
        _dialogServiceMock.OpenFolderAsync(Arg.Any<string>())
            .Returns(Task.FromResult<string?>("D:\\AutoBackupDirectory"));

        // Act
        await vm.SelectBackupFolder();

        // Assert
        Assert.Equal("D:\\AutoBackupDirectory", vm.AutoBackupPath);
    }

    [Fact]
    public async Task Test_SelectDbFile_UpdatesProperty()
    {
        // Arrange
        var vm = CreateViewModel();
        _dialogServiceMock.OpenFileAsync(Arg.Any<string>(), Arg.Any<string>())
            .Returns(Task.FromResult<string?>("D:\\new_database.db"));

        // Act
        await vm.SelectDbFile();

        // Assert
        Assert.Equal("D:\\new_database.db", vm.DbPath);
    }

    [Fact]
    public async Task Test_ChangePassword_EmptyFields_Fails()
    {
        // Arrange
        var vm = CreateViewModel();
        vm.OldPassword = "";
        vm.NewPassword = "new";
        vm.ConfirmPassword = "";

        // Act
        await vm.ChangePasswordAsync();

        // Assert
        Assert.Equal(LocalizationManager.L("fill_all_password_fields"), vm.StatusMessage);
        Assert.False(vm.IsSuccess);
    }

    [Fact]
    public async Task Test_ChangePassword_Mismatch_Fails()
    {
        // Arrange
        var vm = CreateViewModel();
        vm.OldPassword = "old";
        vm.NewPassword = "new1";
        vm.ConfirmPassword = "new2";

        // Act
        await vm.ChangePasswordAsync();

        // Assert
        Assert.Equal(LocalizationManager.L("passwords_dont_match"), vm.StatusMessage);
        Assert.False(vm.IsSuccess);
    }

    [Fact]
    public async Task Test_ChangePassword_PolicyViolation_Fails()
    {
        // Arrange
        var vm = CreateViewModel();
        vm.OldPassword = "old";
        vm.NewPassword = "abc"; // too short (length < 4)
        vm.ConfirmPassword = "abc";

        _usersMock.ValidatePasswordPolicy("abc", Arg.Any<string>())
            .Returns(LocalizationManager.L("password_min_length"));

        // Act
        await vm.ChangePasswordAsync();

        // Assert
        Assert.Equal(LocalizationManager.L("password_min_length"), vm.StatusMessage);
        Assert.False(vm.IsSuccess);
    }

    [Fact]
    public async Task Test_ChangePassword_IncorrectOldPassword_Fails()
    {
        // Arrange
        var vm = CreateViewModel();
        vm.OldPassword = "wrong_old_password";
        vm.NewPassword = "new_strong_password";
        vm.ConfirmPassword = "new_strong_password";

        _usersMock.ValidatePasswordPolicy(Arg.Any<string>(), Arg.Any<string>())
            .Returns((string?)null); // Policy OK

        _usersMock.ChangePasswordAsync(Arg.Any<string>(), "wrong_old_password", "new_strong_password")
            .Returns(Task.FromResult(false)); // Repo fails change because old pass incorrect

        // Act
        await vm.ChangePasswordAsync();

        // Assert
        Assert.Equal(LocalizationManager.L("current_password_incorrect"), vm.StatusMessage);
        Assert.False(vm.IsSuccess);
    }

    [Fact]
    public async Task Test_ChangePassword_Succeeds()
    {
        // Arrange
        var vm = CreateViewModel();
        vm.OldPassword = "correct_old";
        vm.NewPassword = "correct_new";
        vm.ConfirmPassword = "correct_new";

        _usersMock.ValidatePasswordPolicy(Arg.Any<string>(), Arg.Any<string>())
            .Returns((string?)null); // Policy OK

        _usersMock.ChangePasswordAsync(Arg.Any<string>(), "correct_old", "correct_new")
            .Returns(Task.FromResult(true)); // Repo changes successfully

        // Act
        await vm.ChangePasswordAsync();

        // Assert
        Assert.Equal(LocalizationManager.L("password_changed_success"), vm.StatusMessage);
        Assert.True(vm.IsSuccess);
        Assert.Empty(vm.OldPassword);
        Assert.Empty(vm.NewPassword);
        Assert.Empty(vm.ConfirmPassword);
    }

    [Fact]
    public async Task Test_DatabaseBackup_Cancels()
    {
        // Arrange
        var vm = CreateViewModel();
        _dialogServiceMock.SaveFileAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>())
            .Returns(Task.FromResult<string?>(null)); // User cancelled

        // Act
        await vm.DatabaseBackupAsync();

        // Assert
        _configMock.DidNotReceiveWithAnyArgs().CreateBackup(null!);
    }

    [Fact]
    public async Task Test_DatabaseBackup_Succeeds()
    {
        // Arrange
        var vm = CreateViewModel();
        string destPath = "C:\\Backups\\backup.db";
        _dialogServiceMock.SaveFileAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>())
            .Returns(Task.FromResult<string?>(destPath));

        // Act
        await vm.DatabaseBackupAsync();

        // Assert
        _configMock.Received(1).CreateBackup(destPath);
        Assert.Equal(LocalizationManager.L("db_backup_success"), vm.StatusMessage);
        Assert.True(vm.IsSuccess);
    }

    [Fact]
    public async Task Test_DatabaseBackup_ThrowsException_DoesNotCrash()
    {
        // Arrange
        var vm = CreateViewModel();
        string destPath = "C:\\Backups\\backup.db";
        _dialogServiceMock.SaveFileAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>())
            .Returns(Task.FromResult<string?>(destPath));

        // Throw file IO exception during backup
        _configMock.When(x => x.CreateBackup(destPath))
            .Do(x => throw new IOException("Disk Full"));

        // Act
        await vm.DatabaseBackupAsync();

        // Assert
        Assert.False(vm.IsSuccess);
        Assert.Contains("Disk Full", vm.StatusMessage);
    }

    [Fact]
    public async Task Test_FullBackup_Success()
    {
        // Arrange
        var vm = CreateViewModel();
        string destZip = Path.Combine(Path.GetTempPath(), $"full_{Guid.NewGuid():N}.zip");
        _dialogServiceMock.SaveFileAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>())
            .Returns(Task.FromResult<string?>(destZip));

        string tempZip = Path.Combine(Path.GetTempPath(), $"excel_{Guid.NewGuid():N}.zip");
        File.WriteAllText(tempZip, "dummy zip content");

        _backupServiceMock.ExportAllExcelAsync(Arg.Any<string>())
            .Returns(Task.FromResult(tempZip));

        // Act
        await vm.FullBackupAsync();

        // Assert
        Assert.Equal(LocalizationManager.L("full_backup_success"), vm.StatusMessage);
        Assert.True(vm.IsSuccess);
        
        // Clean up dummy zip if test runner created it
        if (File.Exists(destZip)) File.Delete(destZip);
    }

    [Fact]
    public async Task Test_FullBackup_ThrowsException_DoesNotCrash()
    {
        // Arrange
        var vm = CreateViewModel();
        string destZip = "C:\\backups\\full.zip";
        _dialogServiceMock.SaveFileAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>())
            .Returns(Task.FromResult<string?>(destZip));

        _backupServiceMock.When(x => x.ExportAllExcelAsync(Arg.Any<string>()))
            .Do(x => throw new UnauthorizedAccessException("Access denied to Temp folder"));

        // Act
        await vm.FullBackupAsync();

        // Assert
        Assert.False(vm.IsSuccess);
        Assert.Contains("Access denied to Temp folder", vm.StatusMessage);
    }

    [Fact]
    public async Task Test_TruncateAuditLog_Cancel()
    {
        // Arrange
        var vm = CreateViewModel();
        _dialogServiceMock.ShowConfirmAsync(Arg.Any<string>(), Arg.Any<string>())
            .Returns(Task.FromResult(false)); // Cancel

        // Act
        await vm.TruncateAuditLog();

        // Assert
        _configMock.DidNotReceive().TruncateAuditLog();
    }

    [Fact]
    public async Task Test_TruncateAuditLog_Success()
    {
        // Arrange
        var vm = CreateViewModel();
        _dialogServiceMock.ShowConfirmAsync(Arg.Any<string>(), Arg.Any<string>())
            .Returns(Task.FromResult(true)); // Confirmed

        // Act
        await vm.TruncateAuditLog();

        // Assert
        _configMock.Received(1).TruncateAuditLog();
        Assert.Equal(LocalizationManager.L("audit_log_cleared_success"), vm.StatusMessage);
        Assert.True(vm.IsSuccess);
    }

    [Fact]
    public async Task Test_TruncateAuditLog_ThrowsException_DoesNotCrash()
    {
        // Arrange
        var vm = CreateViewModel();
        _dialogServiceMock.ShowConfirmAsync(Arg.Any<string>(), Arg.Any<string>())
            .Returns(Task.FromResult(true));

        _configMock.When(x => x.TruncateAuditLog())
            .Do(x => throw new Exception("Database locked"));

        // Act
        await vm.TruncateAuditLog();

        // Assert
        Assert.False(vm.IsSuccess);
        Assert.Contains("Database locked", vm.StatusMessage);
    }

    [Fact]
    public async Task Test_CheckDatabaseIntegrity_Success()
    {
        // Arrange
        var vm = CreateViewModel();

        // Act
        await vm.CheckDatabaseIntegrityAsync();

        // Assert
        Assert.Equal(LocalizationManager.L("db_integrity_success_status"), vm.StatusMessage);
        Assert.True(vm.IsSuccess);
    }

    [Fact]
    public async Task Test_CheckDatabaseIntegrity_ThrowsException_DoesNotCrash()
    {
        // Arrange
        _connectionFactoryMock.When(x => x.CreateConnection())
            .Do(x => throw new InvalidOperationException("Failed to open connection"));
        var vm = CreateViewModel(_connectionFactoryMock);

        // Act
        await vm.CheckDatabaseIntegrityAsync();

        // Assert
        Assert.False(vm.IsSuccess);
        Assert.Contains("Failed to open connection", vm.StatusMessage);
    }

    [Fact]
    public async Task Test_OptimizeDatabase_Success()
    {
        // Arrange
        var vm = CreateViewModel();

        // Act
        await vm.OptimizeDatabaseAsync();

        // Assert
        Assert.Equal(LocalizationManager.L("db_optimize_success_status"), vm.StatusMessage);
        Assert.True(vm.IsSuccess);
    }

    [Fact]
    public async Task Test_OptimizeDatabase_ThrowsException_DoesNotCrash()
    {
        // Arrange
        _connectionFactoryMock.When(x => x.CreateConnection())
            .Do(x => throw new Exception("Disk write failure"));
        var vm = CreateViewModel(_connectionFactoryMock);

        // Act
        await vm.OptimizeDatabaseAsync();

        // Assert
        Assert.False(vm.IsSuccess);
        Assert.Contains("Disk write failure", vm.StatusMessage);
    }


    [Fact]
    public async Task Test_CheckForUpdates_NewVersionAvailable_PromptsUser()
    {
        // Arrange
        var vm = CreateViewModel();
        _updateServiceMock.CheckForUpdateAsync(Arg.Any<System.Threading.CancellationToken>())
            .Returns(Task.FromResult<UpdateInfo?>(new UpdateInfo
            {
                TagName = "v9.9.9",
                Version = new Version(9, 9, 9),
                HtmlUrl = "https://github.com/tolgahanacar/Stokendra/releases/tag/v9.9.9"
            }));
        _dialogServiceMock.ShowConfirmAsync(Arg.Any<string>(), Arg.Any<string>())
            .Returns(Task.FromResult(true));

        // Act
        await vm.CheckForUpdatesAsync();

        // Assert
        Assert.True(vm.IsSuccess);
        Assert.Contains("v9.9.9", vm.StatusMessage);
        await _dialogServiceMock.Received(1).ShowConfirmAsync(
            LocalizationManager.L("update_title"), 
            Arg.Any<string>()
        );
    }

    [Fact]
    public async Task Test_CheckForUpdates_AppUpToDate()
    {
        // Arrange
        var vm = CreateViewModel();
        string currentVer = vm.AppVersion.TrimStart('v', 'V');
        Version.TryParse(currentVer, out var parsedVersion);
        _updateServiceMock.CheckForUpdateAsync(Arg.Any<System.Threading.CancellationToken>())
            .Returns(Task.FromResult<UpdateInfo?>(new UpdateInfo
            {
                TagName = $"v{currentVer}",
                Version = parsedVersion ?? new Version(0, 0, 0),
                HtmlUrl = "https://github.com/releases/"
            }));

        // Act
        await vm.CheckForUpdatesAsync();

        // Assert
        Assert.True(vm.IsSuccess);
        Assert.Contains(currentVer, vm.StatusMessage);
        await _dialogServiceMock.Received(1).ShowMessageAsync(
            LocalizationManager.L("info"), 
            string.Format(LocalizationManager.L("up_to_date"), vm.AppVersion)
        );
    }

    [Fact]
    public async Task Test_CheckForUpdates_Exception_DoesNotCrash()
    {
        // Arrange
        _updateServiceMock.When(x => x.CheckForUpdateAsync(Arg.Any<System.Threading.CancellationToken>()))
            .Do(x => throw new System.Net.Http.HttpRequestException("No internet connection"));
        var vm = CreateViewModel();

        // Act
        await vm.CheckForUpdatesAsync();

        // Assert
        Assert.False(vm.IsSuccess);
        Assert.Contains("No internet connection", vm.StatusMessage);
        await _dialogServiceMock.Received(1).ShowMessageAsync(
            LocalizationManager.L("error"), 
            Arg.Any<string>()
        );
    }

    [Fact]
    public async Task Test_CheckForUpdates_NullRelease_ShowsLocalizedError()
    {
        // Arrange
        _updateServiceMock.CheckForUpdateAsync(Arg.Any<System.Threading.CancellationToken>())
            .Returns(Task.FromResult<UpdateInfo?>(null));
        var vm = CreateViewModel();

        // Act
        await vm.CheckForUpdatesAsync();

        // Assert
        Assert.False(vm.IsSuccess);
        Assert.Contains(LocalizationManager.L("update_check_failed"), vm.StatusMessage);
        await _dialogServiceMock.Received(1).ShowMessageAsync(
            LocalizationManager.L("error"), 
            Arg.Is<string>(msg => msg.Contains(LocalizationManager.L("update_check_failed")))
        );
    }
}
