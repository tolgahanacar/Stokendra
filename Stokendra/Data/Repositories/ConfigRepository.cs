using Dapper;
using Microsoft.Data.Sqlite;
using Stokendra.Data.Interfaces;
using Stokendra.Models;
using System.Collections.Generic;
using System.Linq;

namespace Stokendra.Data.Repositories;

public sealed class ConfigRepository(IDbConnectionFactory connectionFactory) 
    : RepositoryBase(connectionFactory), IConfigRepository
{
    public string GetConfig(string key, string defaultValue = "")
    {
        using var conn = ConnectionFactory.CreateConnection();
        var res = conn.ExecuteScalar<string>(
            "SELECT Value FROM AppConfig WHERE Key = @Key", 
            new { Key = key });
        return res ?? defaultValue;
    }

    public void SetConfig(string key, string value)
    {
        using var conn = ConnectionFactory.CreateConnection();
        conn.Execute(
            "INSERT INTO AppConfig (Key, Value) VALUES (@Key, @Value) ON CONFLICT(Key) DO UPDATE SET Value=@Value",
            new { Key = key, Value = value ?? "" });
    }

    public async System.Threading.Tasks.Task SetConfigsAsync(IEnumerable<KeyValuePair<string, string>> entries, System.Threading.CancellationToken cancellationToken = default)
    {
        var list = entries.ToList();
        if (list.Count == 0) return;

        using var conn = ConnectionFactory.CreateConnection();
        using var trans = await conn.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            const string sql = "INSERT INTO AppConfig (Key, Value) VALUES (@Key, @Value) ON CONFLICT(Key) DO UPDATE SET Value=@Value";
            var payload = list.Select(kv => new { kv.Key, Value = kv.Value ?? "" });
            await conn.ExecuteAsync(new CommandDefinition(sql, payload, transaction: trans, cancellationToken: cancellationToken)).ConfigureAwait(false);
            if (list.Any(kv => string.Equals(kv.Key, "MasterSecurityCodeHash", System.StringComparison.OrdinalIgnoreCase)))
            {
                await conn.ExecuteAsync(new CommandDefinition(
                    "DELETE FROM AppConfig WHERE Key = 'MasterSecurityCode'",
                    transaction: trans,
                    cancellationToken: cancellationToken)).ConfigureAwait(false);
            }
            await trans.CommitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            await trans.RollbackAsync(cancellationToken).ConfigureAwait(false);
            throw;
        }
    }

    public List<Unit> GetUnits()
    {
        using var conn = ConnectionFactory.CreateConnection();
        return conn.Query<Unit>("SELECT Id, Name FROM Units ORDER BY Name").ToList();
    }

    public void CreateBackup(string destinationPath)
    {
        if (File.Exists(destinationPath)) File.Delete(destinationPath);
        if (File.Exists(destinationPath + "-wal")) File.Delete(destinationPath + "-wal");
        if (File.Exists(destinationPath + "-shm")) File.Delete(destinationPath + "-shm");

        using var source = ConnectionFactory.CreateConnection();
        var csb = new SqliteConnectionStringBuilder
        {
            DataSource = destinationPath,
            Pooling = false
        };
        using var destination = new SqliteConnection(csb.ToString());
        destination.Open();
        source.BackupDatabase(destination);
    }

    public void WriteAuditLog(string action, string tableName, int recordId, string details)
    {
        LogAudit(action, tableName, recordId, details);
    }

    public void TruncateAuditLog()
    {
        using var conn = ConnectionFactory.CreateConnection();
        conn.Execute("DELETE FROM AuditLog");
        conn.Execute("DELETE FROM sqlite_sequence WHERE name='AuditLog'");
    }
}
