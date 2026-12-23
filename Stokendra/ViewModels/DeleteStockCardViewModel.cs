using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Stokendra.Data.Interfaces;
using Stokendra.Infrastructure;
using Stokendra.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Stokendra.ViewModels;

public partial class DeleteStockCardViewModel : ViewModelBase
{
    private readonly IReadOnlyList<StockCard> _sourceCards;
    private readonly IStockCardRepository _stockCards;
    private readonly IMovementRepository _movements;
    private readonly HashSet<int> _sourceIds;
    private List<StockCard> _allTargetCandidates = new();
    private readonly SearchIndex<StockCard> _searchIndex = new(
        c => new[] { c.Code, c.Name, c.Category, c.Description },
        (c, term) => c.MatchesSearch(term));

    [ObservableProperty] private string _title = "";
    [ObservableProperty] private string _cardSummaryText = "";
    [ObservableProperty] private string _movementInfoText = "";
    [ObservableProperty] private int _movementCount;
    [ObservableProperty] private bool _isLoading = true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPermanentDeleteMode))]
    [NotifyPropertyChangedFor(nameof(ConfirmButtonText))]
    [NotifyPropertyChangedFor(nameof(IsDangerConfirm))]
    [NotifyCanExecuteChangedFor(nameof(ConfirmCommand))]
    private bool _isTransferMode;

    public bool IsPermanentDeleteMode
    {
        get => !IsTransferMode;
        set
        {
            if (value)
                IsTransferMode = false;
        }
    }

    [ObservableProperty] private bool _hasTargetCandidates;
    [ObservableProperty] private string _searchText = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ConfirmCommand))]
    private StockCard? _selectedTargetCard;

    [ObservableProperty] private string _errorMessage = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ConfirmCommand))]
    private bool _isProcessing;

    public BulkObservableCollection<StockCard> FilteredTargetCards { get; } = new();

    public string ConfirmButtonText => IsTransferMode
        ? LocalizationManager.L("transfer_and_delete_btn")
        : LocalizationManager.L("permanent_delete_btn");

    public bool IsDangerConfirm => !IsTransferMode;

    public bool CanConfirm => !IsProcessing && (!IsTransferMode || SelectedTargetCard != null);

    public bool Completed { get; private set; }
    public bool WasTransferred { get; private set; }
    public int TransferredMovementCount { get; private set; }
    public StockCard? TransferredTargetCard { get; private set; }

    public Action<bool>? CloseAction { get; set; }

    public DeleteStockCardViewModel(
        IReadOnlyList<StockCard> sourceCards,
        IStockCardRepository stockCards,
        IMovementRepository movements)
    {
        _sourceCards = sourceCards ?? throw new ArgumentNullException(nameof(sourceCards));
        _stockCards = stockCards ?? throw new ArgumentNullException(nameof(stockCards));
        _movements = movements ?? throw new ArgumentNullException(nameof(movements));
        _sourceIds = _sourceCards.Select(c => c.Id).ToHashSet();

        Title = _sourceCards.Count == 1
            ? LocalizationManager.L("delete_child_card_title")
            : LocalizationManager.L("confirm_bulk_delete_title");

        CardSummaryText = _sourceCards.Count == 1
            ? _sourceCards[0].DisplayName
            : LocalizationManager.L("delete_selected_child_cards_summary", _sourceCards.Count);

        MovementInfoText = LocalizationManager.L("loading");

        AsyncHelper.RunSafe(
            () => InitializeAsync(),
            ex => AppLogger.LogError("DeleteStockCardViewModel init failed", ex));
    }

    public async Task InitializeAsync()
    {
        IsLoading = true;
        try
        {
            int totalMoves = 0;
            foreach (var card in _sourceCards)
            {
                totalMoves += await _movements.GetCountAsync(stockCardId: card.Id);
            }
            MovementCount = totalMoves;
            MovementInfoText = totalMoves > 0
                ? LocalizationManager.L("delete_card_movement_count_info", totalMoves)
                : LocalizationManager.L("delete_card_no_movements_info");

            var allChildren = await _stockCards.GetChildCardsAsync() ?? new List<StockCard>();
            _allTargetCandidates = allChildren
                .Where(c => !_sourceIds.Contains(c.Id))
                .OrderBy(c => c.Code)
                .ToList();

            _searchIndex.Build(_allTargetCandidates);
            HasTargetCandidates = _allTargetCandidates.Count > 0;
            ApplyFilter();
        }
        catch (Exception ex)
        {
            AppLogger.LogError("DeleteStockCardViewModel load error", ex);
            ErrorMessage = ex.Message;
        }
        finally
        {
            IsLoading = false;
        }
    }

    partial void OnSearchTextChanged(string value) => ApplyFilter();

    private void ApplyFilter()
    {
        var previousId = SelectedTargetCard?.Id;
        var filtered = string.IsNullOrWhiteSpace(SearchText)
            ? _allTargetCandidates
            : _searchIndex.Search(SearchText);

        FilteredTargetCards.ReplaceAll(filtered);

        if (previousId.HasValue)
        {
            SelectedTargetCard = FilteredTargetCards.FirstOrDefault(c => c.Id == previousId.Value)
                                 ?? FilteredTargetCards.FirstOrDefault();
        }
        else if (SelectedTargetCard == null && FilteredTargetCards.Count > 0)
        {
            SelectedTargetCard = FilteredTargetCards[0];
        }
    }

    [RelayCommand(CanExecute = nameof(CanConfirm))]
    public async Task ConfirmAsync()
    {
        if (IsProcessing || !EnsureCanEditForSession()) return;
        ErrorMessage = "";

        if (IsTransferMode && SelectedTargetCard == null)
        {
            ErrorMessage = LocalizationManager.L("select_transfer_target_card");
            return;
        }

        IsProcessing = true;
        try
        {
            var ids = _sourceCards.Select(c => c.Id).ToList();
            if (IsTransferMode && SelectedTargetCard != null)
            {
                int moved = await _stockCards.TransferMovementsAndDeleteAsync(ids, SelectedTargetCard.Id);
                WasTransferred = true;
                TransferredMovementCount = moved;
                TransferredTargetCard = SelectedTargetCard;
            }
            else
            {
                if (ids.Count == 1)
                    await _stockCards.DeleteAsync(ids[0]);
                else
                    await _stockCards.DeleteBulkAsync(ids);

                WasTransferred = false;
            }

            Completed = true;
            CloseAction?.Invoke(true);
        }
        catch (Exception ex)
        {
            AppLogger.LogError("DeleteStockCardViewModel confirm error", ex);
            ErrorMessage = ex.Message;
        }
        finally
        {
            IsProcessing = false;
        }
    }

    [RelayCommand]
    public void Cancel() => CloseAction?.Invoke(false);
}
