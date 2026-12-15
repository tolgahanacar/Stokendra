using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Stokendra.Data.Interfaces;
using Stokendra.Models;
using Stokendra.Infrastructure;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;

namespace Stokendra.ViewModels;

public partial class BulkEditNotesViewModel : ViewModelBase
{
    private readonly INoteRepository _notes;
    private readonly IDialogService _dialogService;
    [ObservableProperty] private string _title = "";
    [ObservableProperty] private string _errorMessage = "";
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    private bool _isSaving;

    public bool CanSave => !IsSaving;

    // Bulk apply options
    [ObservableProperty] private bool _isApplyDate;
    [ObservableProperty] private DateTime? _date = DateTime.Today;

    [ObservableProperty] private bool _isApplyTitlePrefix;
    [ObservableProperty] private string _titlePrefix = "";

    [ObservableProperty] private bool _isApplyContent;
    [ObservableProperty] private string _contentAppend = "";

    public BulkObservableCollection<Note> EditingNotes { get; } = new();

    public Action<bool>? CloseAction { get; set; }

    public BulkEditNotesViewModel(
        List<Note> selectedNotes,
        INoteRepository notes,
        IDialogService dialogService)
    {
        _notes = notes;
        _dialogService = dialogService;
        Title = LocalizationManager.L("bulk_edit_title", selectedNotes.Count);

        foreach (var n in selectedNotes)
        {
            EditingNotes.Add(new Note
            {
                Id = n.Id,
                Title = n.Title,
                Content = n.Content,
                CreatedAt = n.CreatedAt,
                UpdatedAt = n.UpdatedAt,
                Date = n.Date
            });
        }

        Date = selectedNotes.FirstOrDefault()?.CreatedAt ?? DateTime.Today;
    }

    [RelayCommand]
    private void ApplyBulk()
    {
        ErrorMessage = "";

        foreach (var n in EditingNotes)
        {
            if (IsApplyDate && Date.HasValue)
            {
                n.CreatedAt = Date.Value;
            }
            if (IsApplyTitlePrefix && !string.IsNullOrWhiteSpace(TitlePrefix))
            {
                if (!n.Title.StartsWith(TitlePrefix.Trim()))
                {
                    n.Title = $"{TitlePrefix.Trim()} {n.Title}";
                }
            }
            if (IsApplyContent && !string.IsNullOrWhiteSpace(ContentAppend))
            {
                string trimmedAppend = ContentAppend.Trim();
                if (!string.Equals(n.Content, trimmedAppend, StringComparison.Ordinal) &&
                    !(n.Content?.EndsWith("\n" + trimmedAppend, StringComparison.Ordinal) ?? false))
                {
                    n.Content = string.IsNullOrWhiteSpace(n.Content)
                        ? trimmedAppend
                        : $"{n.Content}\n{trimmedAppend}";
                }
            }
        }
    }

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveAsync()
    {
        if (IsSaving || !EnsureCanEditForSession()) return;
        IsSaving = true;
        ErrorMessage = "";
        ApplyBulk();
        try
        {
            foreach (var n in EditingNotes)
            {
                if (string.IsNullOrWhiteSpace(n.Title))
                {
                    ErrorMessage = $"⚠️ {LocalizationManager.L("title_empty")}";
                    return;
                }
            }

            await _notes.UpdateBulkAsync(EditingNotes);

            CloseAction?.Invoke(true);
        }
        catch (Exception ex)
        {
            AppLogger.LogError("Bulk notes edit error", ex);
            ErrorMessage = $"⚠️ {ex.Message}";
        }
        finally
        {
            IsSaving = false;
        }
    }

    [RelayCommand]
    private void Cancel() => CloseAction?.Invoke(false);
}
