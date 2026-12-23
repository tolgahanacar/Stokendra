using Dapper;
using Microsoft.Data.Sqlite;
using Stokendra.Data.Interfaces;
using Stokendra.Models;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Stokendra.Data.Repositories;

public sealed class MovementRepository(IDbConnectionFactory connectionFactory)
    : RepositoryBase(connectionFactory), IMovementRepository
{
    private const double FloatingPointEpsilon = 1e-9;
    public List<StockMovement> GetAll(int? stockCardId, DateTime? startDate, DateTime? endDate, string? department, string? movementType, string? category, string? recipient)
    {
        using var conn = ConnectionFactory.CreateConnection();
        var @params = new DynamicParameters();
        string sql = BuildQuery("SELECT h.*, s.Name as StockCardName, s.Code as StockCardCode FROM StockMovements h JOIN StockCards s ON h.StockCardId = s.Id", stockCardId, startDate, endDate, department, movementType, category, null, recipient, @params);
        sql += " ORDER BY h.Date DESC, h.Id DESC";
        return conn.Query<StockMovement>(sql, @params).ToList();
    }

    public async Task<List<StockMovement>> GetAllAsync(int? stockCardId, DateTime? startDate, DateTime? endDate, string? department, string? movementType, string? category, string? recipient, CancellationToken cancellationToken = default)
    {
        using var conn = ConnectionFactory.CreateConnection();
        var @params = new DynamicParameters();
        string sql = BuildQuery("SELECT h.*, s.Name as StockCardName, s.Code as StockCardCode FROM StockMovements h JOIN StockCards s ON h.StockCardId = s.Id", stockCardId, startDate, endDate, department, movementType, category, null, recipient, @params);
        sql += " ORDER BY h.Date DESC, h.Id DESC";
        var result = await conn.QueryAsync<StockMovement>(new CommandDefinition(sql, @params, cancellationToken: cancellationToken)).ConfigureAwait(false);
        return result.ToList();
    }

    public void Add(StockMovement movement)
    {
        using var conn = ConnectionFactory.CreateConnection();
        using var trans = conn.BeginTransaction();
        try
        {
            ValidateMovement(movement, conn, trans);
            var sql = """
                INSERT INTO StockMovements (StockCardId, Type, Quantity, Recipient, Department, Date, Description)
                VALUES (@StockCardId, @Type, @Quantity, @Recipient, @Department, @DateString, @Description);
                SELECT last_insert_rowid();
                """;
            movement.Id = conn.ExecuteScalar<int>(sql, new {
                movement.StockCardId,
                movement.Type,
                movement.Quantity,
                Recipient = movement.Recipient ?? "",
                Department = movement.Department ?? "",
                DateString = movement.Date.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                Description = movement.Description ?? ""
            }, transaction: trans);
            LogAudit(conn, trans, "Insert", "StockMovements", movement.Id, $"{movement.Type}: {movement.Quantity}");
            trans.Commit();
        }
        catch
        {
            trans.Rollback();
            throw;
        }
    }

    public async Task AddAsync(StockMovement movement, CancellationToken cancellationToken = default)
    {
        using var conn = ConnectionFactory.CreateConnection();
        using var trans = await conn.BeginTransactionAsync(cancellationToken);
        try
        {
            ValidateMovement(movement, conn, (SqliteTransaction)trans);
            var sql = """
                INSERT INTO StockMovements (StockCardId, Type, Quantity, Recipient, Department, Date, Description)
                VALUES (@StockCardId, @Type, @Quantity, @Recipient, @Department, @DateString, @Description);
                SELECT last_insert_rowid();
                """;
            movement.Id = await conn.ExecuteScalarAsync<int>(new CommandDefinition(sql, new {
                movement.StockCardId,
                movement.Type,
                movement.Quantity,
                Recipient = movement.Recipient ?? "",
                Department = movement.Department ?? "",
                DateString = movement.Date.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                Description = movement.Description ?? ""
            }, transaction: trans, cancellationToken: cancellationToken));
            LogAudit(conn, (SqliteTransaction)trans, "Insert", "StockMovements", movement.Id, $"{movement.Type}: {movement.Quantity}");
            await trans.CommitAsync(cancellationToken);
        }
        catch
        {
            await trans.RollbackAsync(cancellationToken);
            throw;
        }
    }

    public void AddBulk(IEnumerable<StockMovement> movements)
    {
        var list = movements.ToList();
        if (list.Count == 0) return;

        using var conn = ConnectionFactory.CreateConnection();
        using var trans = conn.BeginTransaction();
        try
        {
            var cardIds = list.Select(m => m.StockCardId).Distinct().ToList();
            var balances = GetBalances(conn, trans, cardIds);

            foreach(var m in list)
            {
                ValidateMovementFields(m);
                if (!balances.TryGetValue(m.StockCardId, out var info))
                    throw new InvalidOperationException(LocalizationManager.L("record_not_found"));

                if (info.Type.ToCardType() == CardType.Parent)
                    throw new InvalidOperationException(LocalizationManager.L("movement_only_child_cards"));

                if (m.TypeEnum == MovementType.Exit && info.Balance < m.Quantity - FloatingPointEpsilon)
                    throw new InvalidOperationException(LocalizationManager.L("stock_would_go_negative"));

                conn.Execute("""
                    INSERT INTO StockMovements (StockCardId, Type, Quantity, Recipient, Department, Date, Description)
                    VALUES (@StockCardId, @Type, @Quantity, @Recipient, @Department, @DateString, @Description)
                    """,
                    new {
                        m.StockCardId,
                        m.Type,
                        m.Quantity,
                        Recipient = m.Recipient ?? "",
                        Department = m.Department ?? "",
                        DateString = m.Date.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                        Description = m.Description ?? ""
                    },
                    transaction: trans);

                info.Balance += m.Impact;
            }
            LogAudit(conn, trans, "Insert", "StockMovements", 0, $"Bulk Insert ({list.Count})");
            trans.Commit();
        }
        catch
        {
            trans.Rollback();
            throw;
        }
    }

    public async Task AddBulkAsync(IEnumerable<StockMovement> movements, CancellationToken cancellationToken = default)
    {
        var list = movements.ToList();
        if (list.Count == 0) return;

        using var conn = ConnectionFactory.CreateConnection();
        using var trans = await conn.BeginTransactionAsync(cancellationToken);
        try
        {
            var cardIds = list.Select(m => m.StockCardId).Distinct().ToList();
            var balances = GetBalances(conn, (SqliteTransaction)trans, cardIds);

            foreach(var m in list)
            {
                ValidateMovementFields(m);
                if (!balances.TryGetValue(m.StockCardId, out var info))
                    throw new InvalidOperationException(LocalizationManager.L("record_not_found"));

                if (info.Type.ToCardType() == CardType.Parent)
                    throw new InvalidOperationException(LocalizationManager.L("movement_only_child_cards"));

                if (m.TypeEnum == MovementType.Exit && info.Balance < m.Quantity - FloatingPointEpsilon)
                    throw new InvalidOperationException(LocalizationManager.L("stock_would_go_negative"));

                await conn.ExecuteAsync(new CommandDefinition("""
                    INSERT INTO StockMovements (StockCardId, Type, Quantity, Recipient, Department, Date, Description)
                    VALUES (@StockCardId, @Type, @Quantity, @Recipient, @Department, @DateString, @Description)
                    """,
                    new {
                        m.StockCardId,
                        m.Type,
                        m.Quantity,
                        Recipient = m.Recipient ?? "",
                        Department = m.Department ?? "",
                        DateString = m.Date.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                        Description = m.Description ?? ""
                    },
                    transaction: trans,
                    cancellationToken: cancellationToken));

                info.Balance += m.Impact;
            }
            LogAudit(conn, (SqliteTransaction)trans, "Insert", "StockMovements", 0, $"Bulk Insert ({list.Count})");
            await trans.CommitAsync(cancellationToken);
        }
        catch
        {
            await trans.RollbackAsync(cancellationToken);
            throw;
        }
    }

    private class CardBalanceInfo { public string Name = ""; public string Type = ""; public double Balance; }

    private Dictionary<int, CardBalanceInfo> GetBalances(SqliteConnection conn, SqliteTransaction trans, List<int> ids)
    {
        if (ids.Count == 0) return new Dictionary<int, CardBalanceInfo>();

        var sql = """
            SELECT s.Id, s.Name, s.CardType as Type,
            COALESCE((SELECT SUM(CASE
                WHEN Type IN ('Entry', 'Giris', 'Giriş') THEN Quantity
                WHEN Type IN ('Exit', 'Cikis', 'Çıkış') THEN -Quantity
                ELSE 0
            END) FROM StockMovements WHERE StockCardId=s.Id), 0) as Balance
            FROM StockCards s WHERE s.Id IN @Ids
            """;

        var result = conn.Query<(int Id, string Name, string Type, double Balance)>(sql, new { Ids = ids }, transaction: trans);
        return result.ToDictionary(r => r.Id, r => new CardBalanceInfo { Name = r.Name, Type = r.Type, Balance = r.Balance });
    }

    public void Update(StockMovement movement)
    {
        using var conn = ConnectionFactory.CreateConnection();
        using var trans = conn.BeginTransaction();
        try
        {
            ValidateUpdate(movement, conn, trans);
            var sql = """
                UPDATE StockMovements SET
                    StockCardId=@StockCardId, Type=@Type, Quantity=@Quantity, Recipient=@Recipient,
                    Department=@Department, Date=@DateString, Description=@Description
                WHERE Id=@Id
                """;
            conn.Execute(sql, new {
                movement.StockCardId,
                movement.Type,
                movement.Quantity,
                Recipient = movement.Recipient ?? "",
                Department = movement.Department ?? "",
                DateString = movement.Date.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                Description = movement.Description ?? "",
                movement.Id
            }, transaction: trans);
            LogAudit(conn, trans, "Update", "StockMovements", movement.Id, $"{movement.Type}: {movement.Quantity}");
            trans.Commit();
        }
        catch
        {
            trans.Rollback();
            throw;
        }
    }

    public async Task UpdateAsync(StockMovement movement, CancellationToken cancellationToken = default)
    {
        using var conn = ConnectionFactory.CreateConnection();
        using var trans = await conn.BeginTransactionAsync(cancellationToken);
        try
        {
            ValidateUpdate(movement, conn, (SqliteTransaction)trans);
            var sql = """
                UPDATE StockMovements SET
                    StockCardId=@StockCardId, Type=@Type, Quantity=@Quantity, Recipient=@Recipient,
                    Department=@Department, Date=@DateString, Description=@Description
                WHERE Id=@Id
                """;
            await conn.ExecuteAsync(new CommandDefinition(sql, new {
                movement.StockCardId,
                movement.Type,
                movement.Quantity,
                Recipient = movement.Recipient ?? "",
                Department = movement.Department ?? "",
                DateString = movement.Date.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                Description = movement.Description ?? "",
                movement.Id
            }, transaction: trans, cancellationToken: cancellationToken));
            LogAudit(conn, (SqliteTransaction)trans, "Update", "StockMovements", movement.Id, $"{movement.Type}: {movement.Quantity}");
            await trans.CommitAsync(cancellationToken);
        }
        catch
        {
            await trans.RollbackAsync(cancellationToken);
            throw;
        }
    }

    public void Delete(int id)
    {
        using var conn = ConnectionFactory.CreateConnection();
        using var trans = conn.BeginTransaction();
        try
        {
            ValidateDeletion([id], conn, trans);
            conn.Execute("DELETE FROM StockMovements WHERE Id=@Id", new { Id = id }, transaction: trans);
            LogAudit(conn, trans, "Delete", "StockMovements", id, "");
            trans.Commit();
        }
        catch
        {
            trans.Rollback();
            throw;
        }
    }

    public async Task DeleteAsync(int id, CancellationToken cancellationToken = default)
    {
        using var conn = ConnectionFactory.CreateConnection();
        using var trans = await conn.BeginTransactionAsync(cancellationToken);
        try
        {
            ValidateDeletion([id], conn, (SqliteTransaction)trans);
            await conn.ExecuteAsync(new CommandDefinition("DELETE FROM StockMovements WHERE Id=@Id", new { Id = id }, transaction: trans, cancellationToken: cancellationToken));
            LogAudit(conn, (SqliteTransaction)trans, "Delete", "StockMovements", id, "");
            await trans.CommitAsync(cancellationToken);
        }
        catch
        {
            await trans.RollbackAsync(cancellationToken);
            throw;
        }
    }

    public void DeleteBulk(IEnumerable<int> ids)
    {
        var list = ids.Distinct().ToList();
        if (list.Count == 0) throw new InvalidOperationException(LocalizationManager.L("bulk_operation_empty"));

        using var conn = ConnectionFactory.CreateConnection();
        using var trans = conn.BeginTransaction();
        try
        {
            var count = conn.ExecuteScalar<int>(
                "SELECT COUNT(*) FROM StockMovements WHERE Id IN @Ids",
                new { Ids = list },
                transaction: trans);
            if (count != list.Count) throw new InvalidOperationException(LocalizationManager.L("record_not_found"));

            ValidateDeletion(list, conn, trans);

            conn.Execute("DELETE FROM StockMovements WHERE Id IN @Ids", new { Ids = list }, transaction: trans);
            LogAudit(conn, trans, "Delete", "StockMovements", 0, $"Bulk Delete ({list.Count})");
            trans.Commit();
        }
        catch
        {
            trans.Rollback();
            throw;
        }
    }

    public async Task DeleteBulkAsync(IEnumerable<int> ids, CancellationToken cancellationToken = default)
    {
        var list = ids.Distinct().ToList();
        if (list.Count == 0) throw new InvalidOperationException(LocalizationManager.L("bulk_operation_empty"));

        using var conn = ConnectionFactory.CreateConnection();
        using var trans = await conn.BeginTransactionAsync(cancellationToken);
        try
        {
            var count = await conn.ExecuteScalarAsync<int>(new CommandDefinition(
                "SELECT COUNT(*) FROM StockMovements WHERE Id IN @Ids",
                new { Ids = list },
                transaction: trans,
                cancellationToken: cancellationToken));
            if (count != list.Count) throw new InvalidOperationException(LocalizationManager.L("record_not_found"));

            ValidateDeletion(list, conn, (SqliteTransaction)trans);

            await conn.ExecuteAsync(new CommandDefinition("DELETE FROM StockMovements WHERE Id IN @Ids", new { Ids = list }, transaction: trans, cancellationToken: cancellationToken));
            LogAudit(conn, (SqliteTransaction)trans, "Delete", "StockMovements", 0, $"Bulk Delete ({list.Count})");
            await trans.CommitAsync(cancellationToken);
        }
        catch
        {
            await trans.RollbackAsync(cancellationToken);
            throw;
        }
    }

    public void UpdateBulk(IEnumerable<StockMovement> movements)
    {
        var list = movements.ToList();
        using var conn = ConnectionFactory.CreateConnection();
        using var trans = conn.BeginTransaction();
        try
        {
            ValidateBulkUpdate(list, conn, trans);

            var sql = """
                UPDATE StockMovements SET
                    StockCardId=@StockCardId, Type=@Type, Quantity=@Quantity, Recipient=@Recipient,
                    Department=@Department, Date=@DateString, Description=@Description
                WHERE Id=@Id
                """;
            var data = list.Select(m => new {
                m.StockCardId,
                m.Type,
                m.Quantity,
                Recipient = m.Recipient ?? "",
                Department = m.Department ?? "",
                DateString = m.Date.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                Description = m.Description ?? "",
                m.Id
            });
            conn.Execute(sql, data, transaction: trans);
            LogAudit(conn, trans, "Update", "StockMovements", 0, "Bulk Update");
            trans.Commit();
        }
        catch
        {
            trans.Rollback();
            throw;
        }
    }

    public async Task UpdateBulkAsync(IEnumerable<StockMovement> movements, CancellationToken cancellationToken = default)
    {
        var list = movements.ToList();
        using var conn = ConnectionFactory.CreateConnection();
        using var trans = await conn.BeginTransactionAsync(cancellationToken);
        try
        {
            ValidateBulkUpdate(list, conn, (SqliteTransaction)trans);

            var sql = """
                UPDATE StockMovements SET
                    StockCardId=@StockCardId, Type=@Type, Quantity=@Quantity, Recipient=@Recipient,
                    Department=@Department, Date=@DateString, Description=@Description
                WHERE Id=@Id
                """;
            var data = list.Select(m => new {
                m.StockCardId,
                m.Type,
                m.Quantity,
                Recipient = m.Recipient ?? "",
                Department = m.Department ?? "",
                DateString = m.Date.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                Description = m.Description ?? "",
                m.Id
            });
            await conn.ExecuteAsync(new CommandDefinition(sql, data, transaction: trans, cancellationToken: cancellationToken));
            LogAudit(conn, (SqliteTransaction)trans, "Update", "StockMovements", 0, "Bulk Update (Async)");
            await trans.CommitAsync(cancellationToken);
        }
        catch
        {
            await trans.RollbackAsync(cancellationToken);
            throw;
        }
    }

    private void ValidateBulkUpdate(IEnumerable<StockMovement> movements, SqliteConnection conn, SqliteTransaction? trans = null)
    {
        var list = movements.ToList();
        if (list.Count == 0) return;

        foreach (var m in list)
        {
            ValidateMovementFields(m);
        }

        var distinctTargetCardIds = list.Select(m => m.StockCardId).Distinct().ToList();
        var cardInfos = conn.Query<(int Id, string CardType, string Name)>(
            "SELECT Id, CardType, Name FROM StockCards WHERE Id IN @Ids",
            new { Ids = distinctTargetCardIds },
            transaction: trans).ToDictionary(x => x.Id, x => (x.CardType, x.Name));

        foreach (var m in list)
        {
            if (!cardInfos.TryGetValue(m.StockCardId, out var info))
                throw new InvalidOperationException(LocalizationManager.L("record_not_found"));
            if (info.CardType.ToCardType() == CardType.Parent)
                throw new InvalidOperationException(LocalizationManager.L("movement_only_child_cards"));
        }

        var movementIds = list.Where(m => m.Id > 0).Select(m => m.Id).Distinct().ToList();
        var originalMovements = new Dictionary<int, int>();
        if (movementIds.Count > 0)
        {
            originalMovements = conn.Query<(int Id, int StockCardId)>(
                "SELECT Id, StockCardId FROM StockMovements WHERE Id IN @Ids",
                new { Ids = movementIds },
                transaction: trans).ToDictionary(x => x.Id, x => x.StockCardId);
            if (originalMovements.Count != movementIds.Count)
                throw new InvalidOperationException(LocalizationManager.L("movement_not_found"));
        }

        var affectedCardIds = new HashSet<int>();
        foreach (var m in list)
        {
            affectedCardIds.Add(m.StockCardId);
            if (originalMovements.TryGetValue(m.Id, out var origCardId))
            {
                affectedCardIds.Add(origCardId);
            }
        }

        var cardList = affectedCardIds.ToList();
        Dictionary<int, double> baseBalances;
        if (movementIds.Count > 0)
        {
            baseBalances = conn.Query<(int StockCardId, double Balance)>(
                "SELECT StockCardId, COALESCE(SUM(CASE WHEN Id IN @Ids THEN 0 ELSE (CASE WHEN Type IN ('Entry', 'Giris', 'Giriş') THEN Quantity WHEN Type IN ('Exit', 'Cikis', 'Çıkış') THEN -Quantity ELSE 0 END) END), 0) AS Balance FROM StockMovements WHERE StockCardId IN @CardIds GROUP BY StockCardId",
                new { Ids = movementIds, CardIds = cardList },
                transaction: trans).ToDictionary(x => x.StockCardId, x => x.Balance);
        }
        else
        {
            baseBalances = conn.Query<(int StockCardId, double Balance)>(
                "SELECT StockCardId, COALESCE(SUM(CASE WHEN Type IN ('Entry', 'Giris', 'Giriş') THEN Quantity WHEN Type IN ('Exit', 'Cikis', 'Çıkış') THEN -Quantity ELSE 0 END), 0) AS Balance FROM StockMovements WHERE StockCardId IN @CardIds GROUP BY StockCardId",
                new { CardIds = cardList },
                transaction: trans).ToDictionary(x => x.StockCardId, x => x.Balance);
        }

        var newImpactByCard = list
            .GroupBy(m => m.StockCardId)
            .ToDictionary(g => g.Key, g => g.Sum(m => m.TypeEnum == MovementType.Entry ? m.Quantity : (m.TypeEnum == MovementType.Exit ? -m.Quantity : 0)));

        foreach (var cardId in cardList)
        {
            double baseBalance = baseBalances.TryGetValue(cardId, out var bal) ? bal : 0;
            double newImpact = newImpactByCard.TryGetValue(cardId, out var imp) ? imp : 0;

            if (baseBalance + newImpact < -FloatingPointEpsilon)
            {
                string cardName = cardInfos.TryGetValue(cardId, out var info)
                    ? info.Name
                    : conn.ExecuteScalar<string>("SELECT Name FROM StockCards WHERE Id=@Id", new { Id = cardId }, transaction: trans) ?? $"ID {cardId}";
                throw new InvalidOperationException($"{LocalizationManager.L("stock_would_go_negative")} ({cardName})");
            }
        }
    }

    private void ValidateUpdate(StockMovement m, SqliteConnection conn, SqliteTransaction? trans = null)
    {
        ValidateBulkUpdate(new[] { m }, conn, trans);
    }

    public async Task<List<(DateTime Date, double Entry, double Exit)>> GetLast7DaysSummaryAsync(CancellationToken cancellationToken = default)
    {
        var list = new List<(DateTime, double, double)>();
        using var conn = ConnectionFactory.CreateConnection();
        var sql = """
            SELECT DATE(Date) as Day,
            SUM(CASE WHEN Type IN ('Entry', 'Giris', 'Giriş') THEN Quantity ELSE 0 END) as Entry,
            SUM(CASE WHEN Type IN ('Exit', 'Cikis', 'Çıkış') THEN Quantity ELSE 0 END) as Exit
            FROM StockMovements
            WHERE Date >= @StartDate
            GROUP BY DATE(Date)
            ORDER BY Day
            """;
        var startDateString = DateTime.Today.AddDays(-6).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        var queryResult = await conn.QueryAsync<(string? Day, double Entry, double Exit)>(new CommandDefinition(sql, new { StartDate = startDateString }, cancellationToken: cancellationToken));
        var data = new Dictionary<DateTime, (double Entry, double Exit)>();
        foreach (var r in queryResult)
        {
            if (!string.IsNullOrWhiteSpace(r.Day) && DateTime.TryParse(r.Day, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsedDay))
            {
                data[parsedDay.Date] = (r.Entry, r.Exit);
            }
        }

        for(int i=0; i<7; i++)
        {
            var day = DateTime.Today.AddDays(-6+i);
            if(data.TryGetValue(day, out var vals)) list.Add((day, vals.Entry, vals.Exit));
            else list.Add((day, 0, 0));
        }
        return list;
    }

    public List<string> GetDeliveredPersons()
    {
        using var conn = ConnectionFactory.CreateConnection();
        return conn.Query<string>("SELECT DISTINCT Recipient FROM StockMovements WHERE Recipient IS NOT NULL AND Recipient <> '' ORDER BY Recipient").ToList();
    }

    public async Task<List<string>> GetDeliveredPersonsAsync(CancellationToken cancellationToken = default)
    {
        using var conn = ConnectionFactory.CreateConnection();
        var res = await conn.QueryAsync<string>(new CommandDefinition(
            "SELECT DISTINCT Recipient FROM StockMovements WHERE Recipient IS NOT NULL AND Recipient <> '' ORDER BY Recipient",
            cancellationToken: cancellationToken)).ConfigureAwait(false);
        return res.ToList();
    }

    private string BuildQuery(string baseSelect, int? cardId, DateTime? start, DateTime? end, string? dept, string? type, string? cat, string? search, string? recipient, DynamicParameters @params)
    {
        var sql = baseSelect + " WHERE 1=1";
        if(cardId.HasValue)
        {
            sql += " AND h.StockCardId=@CardId";
            @params.Add("CardId", cardId.Value);
        }
        if(start.HasValue)
        {
            sql += " AND h.Date >= @Start";
            @params.Add("Start", start.Value.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
        }
        if(end.HasValue)
        {
            sql += " AND h.Date < @End";
            @params.Add("End", end.Value.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
        }
        if(!string.IsNullOrEmpty(dept))
        {
            sql += " AND h.Department=@Dept";
            @params.Add("Dept", dept);
        }
        if(!string.IsNullOrEmpty(type))
        {
            if (type is "Entry" or "Giris" or "Giriş")
                sql += " AND h.Type IN ('Entry', 'Giris', 'Giriş')";
            else if (type is "Exit" or "Cikis" or "Çıkış")
                sql += " AND h.Type IN ('Exit', 'Cikis', 'Çıkış')";
            else if (type is "Blank" or "Bos" or "Boş")
                sql += " AND h.Type IN ('Blank', 'Bos', 'Boş')";
            else
            {
                sql += " AND h.Type=@Type";
                @params.Add("Type", type);
            }
        }
        if(!string.IsNullOrEmpty(cat))
        {
            sql += " AND s.Category=@Cat";
            @params.Add("Cat", cat);
        }
        if(!string.IsNullOrEmpty(recipient))
        {
            sql += " AND h.Recipient=@Recipient";
            @params.Add("Recipient", recipient);
        }
        if(!string.IsNullOrEmpty(search))
        {
            sql += " AND (s.Name LIKE @Search OR s.Code LIKE @Search OR h.Recipient LIKE @Search OR h.Department LIKE @Search OR h.Description LIKE @Search)";
            @params.Add("Search", $"%{search}%");
        }
        return sql;
    }

    private static void ValidateMovementFields(StockMovement m)
    {
        if (double.IsNaN(m.Quantity) || double.IsInfinity(m.Quantity) || m.Quantity > 1_000_000_000)
            throw new InvalidOperationException(LocalizationManager.L("quantity_invalid"));

        if (string.IsNullOrWhiteSpace(m.Type))
            throw new InvalidOperationException(LocalizationManager.L("type_field_required"));

        var trimmedType = m.Type.Trim();
        if (!trimmedType.Equals("Entry", StringComparison.OrdinalIgnoreCase) &&
            !trimmedType.Equals("Exit", StringComparison.OrdinalIgnoreCase) &&
            !trimmedType.Equals("Blank", StringComparison.OrdinalIgnoreCase) &&
            !trimmedType.Equals("Giris", StringComparison.OrdinalIgnoreCase) &&
            !trimmedType.Equals("Cikis", StringComparison.OrdinalIgnoreCase) &&
            !trimmedType.Equals("Bos", StringComparison.OrdinalIgnoreCase) &&
            !trimmedType.Equals("Giriş", StringComparison.OrdinalIgnoreCase) &&
            !trimmedType.Equals("Çıkış", StringComparison.OrdinalIgnoreCase) &&
            !trimmedType.Equals("Boş", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(LocalizationManager.L("movement_type_invalid"));
        }

        // Kalıcı kayıtta her zaman standart İngilizce enum değeri ("Entry" / "Exit" / "Blank") saklanır
        m.Type = m.TypeEnum.ToDbString();

        if (m.Quantity < 0)
            throw new InvalidOperationException(LocalizationManager.L("quantity_cannot_be_negative"));

        if (m.TypeEnum == MovementType.Blank)
        {
            m.Quantity = 0;
        }
        else if (m.Quantity == 0)
        {
            throw new InvalidOperationException(LocalizationManager.L("quantity_cannot_be_zero"));
        }

        if (m.StockCardId <= 0)
            throw new InvalidOperationException(LocalizationManager.L("record_not_found"));
    }

    private void ValidateMovement(StockMovement m, SqliteConnection conn, SqliteTransaction? trans = null)
    {
        ValidateMovementFields(m);

        var row = conn.QueryFirstOrDefault(
            "SELECT CardType, (SELECT COALESCE(SUM(CASE WHEN Type IN ('Entry', 'Giris', 'Giriş') THEN Quantity WHEN Type IN ('Exit', 'Cikis', 'Çıkış') THEN -Quantity ELSE 0 END), 0) FROM StockMovements WHERE StockCardId=s.Id) as CurrentStock FROM StockCards s WHERE Id=@Id",
            new { Id = m.StockCardId },
            transaction: trans);

        if (row != null)
        {
            string cardType = Convert.ToString(row.CardType) ?? "Child";
            if (cardType.ToCardType() == CardType.Parent) throw new InvalidOperationException(LocalizationManager.L("movement_only_child_cards"));
            if (m.TypeEnum == MovementType.Exit)
            {
                double current = Convert.ToDouble(row.CurrentStock);
                if (current < m.Quantity - FloatingPointEpsilon) throw new InvalidOperationException(LocalizationManager.L("stock_would_go_negative"));
            }
        }
        else throw new InvalidOperationException(LocalizationManager.L("record_not_found"));
    }

    private void ValidateDeletion(IEnumerable<int> ids, SqliteConnection conn, SqliteTransaction? trans = null)
    {
        var idList = ids.ToList();
        if (idList.Count == 0) return;

        var cardIds = conn.Query<int>(
            "SELECT StockCardId FROM StockMovements WHERE Id IN @Ids GROUP BY StockCardId",
            new { Ids = idList },
            transaction: trans).ToList();

        if (cardIds.Count == 0) return;

        var remainingBalances = conn.Query<(int StockCardId, double Balance)>(
            "SELECT StockCardId, COALESCE(SUM(CASE WHEN Type IN ('Entry', 'Giris', 'Giriş') THEN Quantity WHEN Type IN ('Exit', 'Cikis', 'Çıkış') THEN -Quantity ELSE 0 END), 0) AS Balance FROM StockMovements WHERE StockCardId IN @CardIds AND Id NOT IN @Ids GROUP BY StockCardId",
            new { CardIds = cardIds, Ids = idList },
            transaction: trans).ToDictionary(x => x.StockCardId, x => x.Balance);

        foreach (var cardId in cardIds)
        {
            double balance = remainingBalances.TryGetValue(cardId, out var bal) ? bal : 0;
            if (balance < -FloatingPointEpsilon) throw new InvalidOperationException(LocalizationManager.L("stock_would_go_negative"));
        }
    }

    public List<StockMovement> GetPaged(int page, int pageSize, int? stockCardId = null, DateTime? startDate = null, DateTime? endDate = null, string? department = null, string? movementType = null, string? category = null, string? searchTerm = null, string? recipient = null)
    {
        using var conn = ConnectionFactory.CreateConnection();
        var @params = new DynamicParameters();
        string baseQuery = BuildQuery("SELECT h.*, s.Name as StockCardName, s.Code as StockCardCode FROM StockMovements h JOIN StockCards s ON h.StockCardId = s.Id", stockCardId, startDate, endDate, department, movementType, category, searchTerm, recipient, @params);
        string sql = $"{baseQuery} ORDER BY h.Date DESC, h.Id DESC LIMIT @Limit OFFSET @Offset";
        @params.Add("Limit", pageSize);
        @params.Add("Offset", Math.Max(0, (page - 1) * pageSize));

        return conn.Query<StockMovement>(sql, @params).ToList();
    }

    public async Task<List<StockMovement>> GetPagedAsync(int page, int pageSize, int? stockCardId = null, DateTime? startDate = null, DateTime? endDate = null, string? department = null, string? movementType = null, string? category = null, string? searchTerm = null, string? recipient = null, CancellationToken cancellationToken = default)
    {
        using var conn = ConnectionFactory.CreateConnection();
        var @params = new DynamicParameters();
        string baseQuery = BuildQuery("SELECT h.*, s.Name as StockCardName, s.Code as StockCardCode FROM StockMovements h JOIN StockCards s ON h.StockCardId = s.Id", stockCardId, startDate, endDate, department, movementType, category, searchTerm, recipient, @params);
        string sql = $"{baseQuery} ORDER BY h.Date DESC, h.Id DESC LIMIT @Limit OFFSET @Offset";
        @params.Add("Limit", pageSize);
        @params.Add("Offset", (page - 1) * pageSize);

        var result = await conn.QueryAsync<StockMovement>(new CommandDefinition(sql, @params, cancellationToken: cancellationToken));
        return result.ToList();
    }

    public async Task<int> GetCountAsync(int? stockCardId = null, DateTime? startDate = null, DateTime? endDate = null, string? department = null, string? movementType = null, string? category = null, string? searchTerm = null, string? recipient = null, CancellationToken cancellationToken = default)
    {
        using var conn = ConnectionFactory.CreateConnection();
        var @params = new DynamicParameters();
        string sql = BuildQuery("SELECT COUNT(*) FROM StockMovements h JOIN StockCards s ON h.StockCardId = s.Id", stockCardId, startDate, endDate, department, movementType, category, searchTerm, recipient, @params);
        return await conn.ExecuteScalarAsync<int>(new CommandDefinition(sql, @params, cancellationToken: cancellationToken));
    }

    public async Task<ConsumptionReportSummary> GetConsumptionSummaryAsync(
        int? stockCardId = null,
        DateTime? startDate = null,
        DateTime? endDate = null,
        string? department = null,
        string? movementType = null,
        string? category = null,
        string? searchTerm = null,
        string? recipient = null,
        string fallbackLabel = "All",
        int topN = 10,
        CancellationToken cancellationToken = default)
    {
        using var conn = ConnectionFactory.CreateConnection();
        var @params = new DynamicParameters();
        string fromAndWhere = BuildQuery("FROM StockMovements h JOIN StockCards s ON h.StockCardId = s.Id", stockCardId, startDate, endDate, department, movementType, category, searchTerm, recipient, @params);

        string summarySql = $"""
            SELECT
                CAST(COALESCE(SUM(h.Quantity), 0) AS REAL) AS TotalConsumption,
                COUNT(DISTINCT h.StockCardId) AS UniqueItemCount,
                COUNT(*) AS TotalRowCount
            {fromAndWhere}
            """;

        var totals = await conn.QuerySingleAsync<(double TotalConsumption, int UniqueItemCount, int TotalRowCount)>(
            new CommandDefinition(summarySql, @params, cancellationToken: cancellationToken)).ConfigureAwait(false);

        string groupExpr;
        if (stockCardId.HasValue)
        {
            groupExpr = !string.IsNullOrEmpty(department)
                ? "CASE WHEN h.Recipient IS NOT NULL AND TRIM(h.Recipient) <> '' THEN TRIM(h.Recipient) ELSE @FallbackLabel END"
                : "CASE WHEN h.Department IS NOT NULL AND TRIM(h.Department) <> '' THEN TRIM(h.Department) ELSE @FallbackLabel END";
        }
        else
        {
            groupExpr = "CASE WHEN s.Code IS NOT NULL AND TRIM(s.Code) <> '' THEN s.Code || ' - ' || s.Name ELSE s.Name END";
        }

        @params.Add("FallbackLabel", fallbackLabel ?? "All");
        @params.Add("TopN", topN);

        string chartSql = $"""
            SELECT {groupExpr} AS Name, CAST(COALESCE(SUM(h.Quantity), 0) AS REAL) AS Total
            {fromAndWhere}
            GROUP BY {groupExpr}
            ORDER BY Total DESC
            LIMIT @TopN
            """;

        var chartRows = (await conn.QueryAsync<(string Name, double Total)>(
            new CommandDefinition(chartSql, @params, cancellationToken: cancellationToken)).ConfigureAwait(false)).ToList();

        return new ConsumptionReportSummary(
            totals.TotalConsumption,
            totals.UniqueItemCount,
            totals.TotalRowCount,
            chartRows);
    }

    public async Task<(double TotalEntry, double TotalExit)> GetCardLast30DaysTotalsAsync(
        int stockCardId,
        CancellationToken cancellationToken = default)
    {
        using var conn = ConnectionFactory.CreateConnection();
        string startStr = DateTime.Now.AddDays(-30).ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
        const string sql = """
            SELECT
                CAST(COALESCE(SUM(CASE WHEN Type IN ('Entry', 'Giris', 'Giriş') THEN Quantity ELSE 0 END), 0) AS REAL) AS TotalEntry,
                CAST(COALESCE(SUM(CASE WHEN Type IN ('Exit', 'Cikis', 'Çıkış') THEN Quantity ELSE 0 END), 0) AS REAL) AS TotalExit
            FROM StockMovements
            WHERE StockCardId = @CardId AND Date >= @StartDate
            """;

        return await conn.QuerySingleAsync<(double TotalEntry, double TotalExit)>(
            new CommandDefinition(sql, new { CardId = stockCardId, StartDate = startStr }, cancellationToken: cancellationToken)).ConfigureAwait(false);
    }
}
