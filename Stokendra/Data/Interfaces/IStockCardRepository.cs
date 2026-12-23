using Stokendra.Models;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Stokendra.Data.Interfaces;

/// <summary>
/// Repository interface for StockCard CRUD operations.
/// </summary>
public interface IStockCardRepository
{
    /// <summary>Gets all stock cards.</summary>
    List<StockCard> GetAll();

    /// <summary>Gets all stock cards asynchronously.</summary>
    Task<List<StockCard>> GetAllAsync(CancellationToken cancellationToken = default);

    /// <summary>Gets only parent cards (CardType = Parent).</summary>
    List<StockCard> GetParentCards();

    /// <summary>Gets only parent cards asynchronously.</summary>
    Task<List<StockCard>> GetParentCardsAsync(CancellationToken cancellationToken = default);

    /// <summary>Gets child cards. If parentId is provided, returns only child cards linked to that parent.</summary>
    List<StockCard> GetChildCards(int? parentId = null);

    /// <summary>Gets child cards asynchronously.</summary>
    Task<List<StockCard>> GetChildCardsAsync(int? parentId = null, CancellationToken cancellationToken = default);

    /// <summary>Gets low stock child cards directly from the database.</summary>
    Task<List<StockCard>> GetLowStockCardsAsync(int limit, int fallbackThreshold = 3, CancellationToken cancellationToken = default);

    /// <summary>Gets the stock card with the specified ID. Returns null if not found.</summary>
    StockCard? GetById(int id);

    /// <summary>Gets the stock card with the specified ID asynchronously. Returns null if not found.</summary>
    Task<StockCard?> GetByIdAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>Adds a new stock card. The generated ID is assigned to stockCard.Id.</summary>
    void Add(StockCard stockCard);

    /// <summary>Adds a new stock card asynchronously.</summary>
    Task AddAsync(StockCard stockCard, CancellationToken cancellationToken = default);

    /// <summary>Updates an existing stock card.</summary>
    void Update(StockCard stockCard);

    /// <summary>Updates an existing stock card asynchronously.</summary>
    Task UpdateAsync(StockCard stockCard, CancellationToken cancellationToken = default);

    /// <summary>Deletes the stock card with the specified ID. Cascade deletes linked movements.</summary>
    void Delete(int id);

    /// <summary>Deletes the stock card with the specified ID asynchronously. Cascade deletes linked movements.</summary>
    Task DeleteAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>Deletes multiple stock cards in bulk asynchronously.</summary>
    Task DeleteBulkAsync(IEnumerable<int> ids, CancellationToken cancellationToken = default);

    /// <summary>Gets the number of child cards linked to the specified parent card.</summary>
    Task<int> GetChildCountAsync(int parentId, CancellationToken cancellationToken = default);

    /// <summary>Transfers all stock movements from the source child card(s) to the target child card and deletes the source card(s) atomically.</summary>
    Task<int> TransferMovementsAndDeleteAsync(IEnumerable<int> sourceCardIds, int targetCardId, CancellationToken cancellationToken = default);

    /// <summary>Generates the next sequential stock code (e.g. "042").</summary>
    string GetNextCode();

    /// <summary>Generates the next sequential stock code asynchronously.</summary>
    Task<string> GetNextCodeAsync(CancellationToken cancellationToken = default);

    /// <summary>Gets lightweight card metadata without joining movements (for dropdowns and validations).</summary>
    Task<List<StockCard>> GetCardLookupsAsync(string? cardType = null, CancellationToken cancellationToken = default);

    /// <summary>Adds multiple stock cards in a single transaction.</summary>
    void AddBulk(IEnumerable<StockCard> stockCards);

    /// <summary>Adds multiple stock cards asynchronously in a single transaction.</summary>
    Task AddBulkAsync(IEnumerable<StockCard> stockCards, CancellationToken cancellationToken = default);

    /// <summary>Gets a paged list of stock cards synchronously directly from the database.</summary>
    List<StockCard> GetPaged(int page, int pageSize, string? searchTerm, string? cardType = null);

    /// <summary>Gets a paged list of stock cards with search and type filters directly from the database.</summary>
    Task<List<StockCard>> GetPagedAsync(int page, int pageSize, string? searchTerm, string? cardType = null, CancellationToken cancellationToken = default);

    /// <summary>Gets the total count of stock cards matching search and type filters.</summary>
    Task<int> GetCountAsync(string? searchTerm, string? cardType = null, CancellationToken cancellationToken = default);

    /// <summary>Gets total, low-stock, and depleted counts for child stock cards matching an optional search term.</summary>
    Task<(int TotalCount, int LowStockCount, int DepletedCount)> GetChildStockSummaryAsync(string? searchTerm, int fallbackThreshold = 3, CancellationToken cancellationToken = default);
}
