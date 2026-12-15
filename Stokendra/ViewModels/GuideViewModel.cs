using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Stokendra.Data;
using Stokendra.Infrastructure;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace Stokendra.ViewModels;

public sealed class GuideCardItem
{
    public string Icon { get; init; } = "📌";
    public string Tag { get; init; } = "";
    public string TagColor { get; init; } = "#38BDF8";
    public string TagBg { get; init; } = "#102A45";
    public string Title { get; init; } = "";
    public string Content { get; init; } = "";
    public bool IsDev { get; init; }
}

public partial class GuideViewModel : ViewModelBase
{
    private readonly AppSettings _settings;
    private readonly Database _database;

    [ObservableProperty] private int _selectedTab = 0; // 0: User Guide, 1: Developer Roadmap
    [ObservableProperty] private string _appVersion = "";
    [ObservableProperty] private string _databasePath = "";
    [ObservableProperty] private string _settingsPath = "";
    [ObservableProperty] private string _searchText = "";

    private readonly List<GuideCardItem> _userCards = new();
    private readonly List<GuideCardItem> _devCards = new();
    private readonly SearchIndex<GuideCardItem> _userIndex = new(
        c => new[] { c.Title, c.Tag, c.Content },
        MatchesNormalized);
    private readonly SearchIndex<GuideCardItem> _devIndex = new(
        c => new[] { c.Title, c.Tag, c.Content },
        MatchesNormalized);

    public ObservableCollection<GuideCardItem> FilteredUserCards { get; } = new();
    public ObservableCollection<GuideCardItem> FilteredDevCards { get; } = new();

    [ObservableProperty] private bool _hasUserResults = true;
    [ObservableProperty] private bool _hasDevResults = true;

    public GuideViewModel(AppSettings settings, Database database)
    {
        _settings = settings;
        _database = database;

        AppVersion = AppInfo.VersionString;
        DatabasePath = _database.DatabasePath;
        SettingsPath = AppPaths.SettingsFilePath;

        LoadGuideCards();
        ApplyFilter();
    }

    partial void OnSearchTextChanged(string value)
    {
        ApplyFilter();
    }

    [RelayCommand]
    public void ClearSearch()
    {
        SearchText = "";
    }

    private void LoadGuideCards()
    {
        _userCards.Clear();
        _devCards.Clear();

        // 👥 Kullanıcı Rehberi Kartları
        _userCards.Add(new GuideCardItem
        {
            Icon = "🚀",
            Tag = LocalizationManager.L("guide_tag_quickstart"),
            TagColor = "#FFD700",
            TagBg = "#332A00",
            Title = LocalizationManager.L("guide_user_quickstart_title"),
            Content = LocalizationManager.L("guide_user_quickstart_desc")
        });

        _userCards.Add(new GuideCardItem
        {
            Icon = "📇",
            Tag = LocalizationManager.L("guide_tag_inventory"),
            TagColor = "#38AEFF",
            TagBg = "#0A2540",
            Title = LocalizationManager.L("guide_user_stockcards_title"),
            Content = LocalizationManager.L("guide_user_stockcards_desc")
        });

        _userCards.Add(new GuideCardItem
        {
            Icon = "🔄",
            Tag = LocalizationManager.L("guide_tag_movements"),
            TagColor = "#00DC82",
            TagBg = "#063720",
            Title = LocalizationManager.L("guide_user_movements_title"),
            Content = LocalizationManager.L("guide_user_movements_desc")
        });

        _userCards.Add(new GuideCardItem
        {
            Icon = "🛠️",
            Tag = LocalizationManager.L("guide_tag_services"),
            TagColor = "#F39C12",
            TagBg = "#3D2403",
            Title = LocalizationManager.L("guide_user_services_title"),
            Content = LocalizationManager.L("guide_user_services_desc")
        });

        _userCards.Add(new GuideCardItem
        {
            Icon = "📝",
            Tag = LocalizationManager.L("guide_tag_notes"),
            TagColor = "#A78BFA",
            TagBg = "#2E1065",
            Title = LocalizationManager.L("guide_user_notes_title"),
            Content = LocalizationManager.L("guide_user_notes_desc")
        });

        _userCards.Add(new GuideCardItem
        {
            Icon = "👥",
            Tag = LocalizationManager.L("guide_tag_users"),
            TagColor = "#38BDF8",
            TagBg = "#082F49",
            Title = LocalizationManager.L("guide_user_users_title"),
            Content = LocalizationManager.L("guide_user_users_desc")
        });

        _userCards.Add(new GuideCardItem
        {
            Icon = "💾",
            Tag = LocalizationManager.L("guide_tag_backup"),
            TagColor = "#C084FC",
            TagBg = "#3B0764",
            Title = LocalizationManager.L("guide_user_backup_title"),
            Content = LocalizationManager.L("guide_user_backup_desc")
        });

        _userCards.Add(new GuideCardItem
        {
            Icon = "📊",
            Tag = LocalizationManager.L("guide_tag_reports"),
            TagColor = "#FB923C",
            TagBg = "#431407",
            Title = LocalizationManager.L("guide_user_reports_title"),
            Content = LocalizationManager.L("guide_user_reports_desc")
        });

        _userCards.Add(new GuideCardItem
        {
            Icon = "⚡",
            Tag = LocalizationManager.L("guide_tag_updates"),
            TagColor = "#34D399",
            TagBg = "#064E3B",
            Title = LocalizationManager.L("guide_user_updates_title"),
            Content = LocalizationManager.L("guide_user_updates_desc")
        });

        // 💻 Geliştirici & Mimari Kartları
        _devCards.Add(new GuideCardItem
        {
            Icon = "🚀",
            Tag = LocalizationManager.L("guide_tag_dev_roadmap"),
            TagColor = "#F43F5E",
            TagBg = "#4C0519",
            Title = LocalizationManager.L("guide_dev_roadmap_title"),
            Content = LocalizationManager.L("guide_dev_roadmap_desc"),
            IsDev = true
        });

        _devCards.Add(new GuideCardItem
        {
            Icon = "⚡",
            Tag = LocalizationManager.L("guide_tag_dev_perf"),
            TagColor = "#FFD700",
            TagBg = "#332A00",
            Title = LocalizationManager.L("guide_dev_perf_title"),
            Content = LocalizationManager.L("guide_dev_perf_desc"),
            IsDev = true
        });

        _devCards.Add(new GuideCardItem
        {
            Icon = "🏗️",
            Tag = LocalizationManager.L("guide_tag_dev_mvvm"),
            TagColor = "#38AEFF",
            TagBg = "#0A2540",
            Title = LocalizationManager.L("guide_dev_mvvm_title"),
            Content = LocalizationManager.L("guide_dev_mvvm_desc"),
            IsDev = true
        });

        _devCards.Add(new GuideCardItem
        {
            Icon = "📂",
            Tag = LocalizationManager.L("guide_tag_dev_folders"),
            TagColor = "#00DC82",
            TagBg = "#063720",
            Title = LocalizationManager.L("guide_dev_folders_title"),
            Content = LocalizationManager.L("guide_dev_folders_desc"),
            IsDev = true
        });

        _devCards.Add(new GuideCardItem
        {
            Icon = "🌐",
            Tag = LocalizationManager.L("guide_tag_dev_lang"),
            TagColor = "#F39C12",
            TagBg = "#3D2403",
            Title = LocalizationManager.L("guide_dev_lang_title"),
            Content = LocalizationManager.L("guide_dev_lang_desc"),
            IsDev = true
        });

        _devCards.Add(new GuideCardItem
        {
            Icon = "🗄️",
            Tag = LocalizationManager.L("guide_tag_dev_db"),
            TagColor = "#9B59B6",
            TagBg = "#2E1065",
            Title = LocalizationManager.L("guide_dev_db_title"),
            Content = LocalizationManager.L("guide_dev_db_desc"),
            IsDev = true
        });

        _devCards.Add(new GuideCardItem
        {
            Icon = "📊",
            Tag = LocalizationManager.L("guide_tag_dev_excel"),
            TagColor = "#38BDF8",
            TagBg = "#082F49",
            Title = LocalizationManager.L("guide_dev_excel_title"),
            Content = LocalizationManager.L("guide_dev_excel_desc"),
            IsDev = true
        });
        _userIndex.Build(_userCards);
        _devIndex.Build(_devCards);
    }

    private void ApplyFilter()
    {
        string query = SearchText?.Trim() ?? "";

        FilteredUserCards.Clear();
        var matchedUser = string.IsNullOrEmpty(query) ? _userCards : _userIndex.Search(query);
        foreach (var card in matchedUser)
        {
            FilteredUserCards.Add(card);
        }
        HasUserResults = FilteredUserCards.Count > 0;

        FilteredDevCards.Clear();
        var matchedDev = string.IsNullOrEmpty(query) ? _devCards : _devIndex.Search(query);
        foreach (var card in matchedDev)
        {
            FilteredDevCards.Add(card);
        }
        HasDevResults = FilteredDevCards.Count > 0;
    }

    private static bool MatchesNormalized(GuideCardItem card, string termLower)
    {
        return card.Title.ToTurkishLower().Contains(termLower, StringComparison.Ordinal)
            || card.Content.ToTurkishLower().Contains(termLower, StringComparison.Ordinal)
            || card.Tag.ToTurkishLower().Contains(termLower, StringComparison.Ordinal);
    }
}
