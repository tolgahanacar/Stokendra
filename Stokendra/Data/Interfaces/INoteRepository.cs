using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Stokendra.Models;

namespace Stokendra.Data.Interfaces;

/// <summary>
/// Repository interface for Note CRUD operations.
/// </summary>
public interface INoteRepository
{
    /// <summary>Gets all notes asynchronously.</summary>
    Task<List<Note>> GetAllAsync(CancellationToken cancellationToken = default);

    /// <summary>Gets a single page of notes synchronously ordered by CreatedAt DESC, Id DESC.</summary>
    List<Note> GetPaged(int page, int pageSize);

    /// <summary>Gets a single page of notes ordered by CreatedAt DESC, Id DESC.</summary>
    Task<List<Note>> GetPagedAsync(int page, int pageSize, CancellationToken cancellationToken = default);

    /// <summary>Gets the total number of notes.</summary>
    Task<int> GetCountAsync(CancellationToken cancellationToken = default);

    /// <summary>Adds a new note asynchronously. The generated ID is assigned to note.Id.</summary>
    Task AddAsync(Note note, CancellationToken cancellationToken = default);

    /// <summary>Updates an existing note asynchronously.</summary>
    Task UpdateAsync(Note note, CancellationToken cancellationToken = default);

    /// <summary>Updates multiple notes in bulk asynchronously in a single transaction.</summary>
    Task UpdateBulkAsync(IEnumerable<Note> notes, CancellationToken cancellationToken = default);

    /// <summary>Deletes the note with the specified ID asynchronously.</summary>
    Task DeleteAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>Deletes multiple notes in bulk asynchronously.</summary>
    Task DeleteBulkAsync(IEnumerable<int> ids, CancellationToken cancellationToken = default);

    /// <summary>Adds multiple notes in bulk asynchronously in a single transaction.</summary>
    Task AddBulkAsync(IEnumerable<Note> notes, CancellationToken cancellationToken = default);
}
