using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using InstagramCloudControl.WPF.Models;
using Microsoft.Data.Sqlite;
using MySqlConnector;
using System.Windows;

namespace InstagramCloudControl.WPF.Services;

/// <summary>
/// 邮箱管理数据库直连服务
/// </summary>
public class EmailManagementDbService
{
    private const int AcquireMailboxCandidateBatchSize = 20;
    private readonly DatabaseService _databaseService;
    private readonly MailboxSecretProtector _mailboxSecretProtector;
    private readonly GraphTokenRefreshService _graphTokenRefreshService;
    private readonly object _backupSyncLock = new object();
    private bool _backupSyncRunning;

    /// <summary>
    /// 构造函数
    /// </summary>
    public EmailManagementDbService(DatabaseService databaseService)
    {
        _databaseService = databaseService;
        _mailboxSecretProtector = new MailboxSecretProtector();
        _graphTokenRefreshService = new GraphTokenRefreshService();
    }

    /// <summary>
    /// 获取账号列表 (支持分页)
    /// </summary>
    /// <param name="page">页码</param>
    /// <param name="pageSize">每页大小</param>
    /// <returns>分页结果</returns>
    public async Task<PagedResult<OutlookAccount>> GetAccountsAsync(int page = 1, int pageSize = 20)
    {
        var result = new PagedResult<OutlookAccount>
        {
            Page = page,
            PageSize = pageSize,
            Items = new List<OutlookAccount>()
        };

        var ownerUserId = GetCurrentSessionUserId();
        if (string.IsNullOrWhiteSpace(ownerUserId))
        {
            result.TotalCount = 0;
            return result;
        }

        await using var connection = _databaseService.CreateConnection();
        await connection.OpenAsync();
        var offset = (page - 1) * pageSize;

        const string countSql = @"
            SELECT COUNT(1)
            FROM local_mailbox_account
            WHERE owner_user_id = $ownerUserId
              AND NOT (status = 'Deleted' AND is_enabled = 0)";
        await using (var countCommand = connection.CreateCommand())
        {
            countCommand.CommandText = countSql;
            countCommand.Parameters.AddWithValue("$ownerUserId", ownerUserId);
            var countValue = await countCommand.ExecuteScalarAsync();
            result.TotalCount = countValue == null || countValue == DBNull.Value ? 0 : Convert.ToInt32(countValue);
        }

        const string listSql = @"
            SELECT
                m.id, m.email, m.is_enabled, m.status, m.sort_order, m.owner_user_id,
                m.created_at, m.updated_at, m.last_verification_code, m.last_verification_code_at,
                CASE WHEN m.last_verification_code IS NULL OR TRIM(m.last_verification_code) = '' THEN 0 ELSE 1 END AS is_code_issued
            FROM local_mailbox_account m
            WHERE m.owner_user_id = $ownerUserId
              AND NOT (m.status = 'Deleted' AND m.is_enabled = 0)
            ORDER BY
                is_code_issued DESC,
                m.last_verification_code_at DESC,
                CASE WHEN is_code_issued = 0 THEN m.sort_order END ASC,
                CASE WHEN is_code_issued = 0 THEN m.created_at END DESC
            LIMIT $limit OFFSET $offset";
        await using var listCommand = connection.CreateCommand();
        listCommand.CommandText = listSql;
        listCommand.Parameters.AddWithValue("$ownerUserId", ownerUserId);
        listCommand.Parameters.AddWithValue("$limit", pageSize);
        listCommand.Parameters.AddWithValue("$offset", offset);
        await using var reader = await listCommand.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            result.Items.Add(new OutlookAccount
            {
                Id = reader["id"]?.ToString() ?? string.Empty,
                Email = reader["email"]?.ToString() ?? string.Empty,
                IsEnabled = reader["is_enabled"] != DBNull.Value && Convert.ToInt32(reader["is_enabled"]) == 1,
                Status = reader["status"]?.ToString() ?? "Ok",
                SortOrder = reader["sort_order"] != DBNull.Value ? Convert.ToInt32(reader["sort_order"]) : 0,
                OwnerUserId = reader["owner_user_id"] == DBNull.Value ? null : reader["owner_user_id"]?.ToString(),
                CreatedAt = ParseUtcOrLocal(reader["created_at"]?.ToString()),
                UpdatedAt = ParseUtcOrLocal(reader["updated_at"]?.ToString()),
                LastCode = reader["last_verification_code"] == DBNull.Value ? null : reader["last_verification_code"]?.ToString(),
                LastCodeAt = ParseUtcOrLocal(reader["last_verification_code_at"]?.ToString()),
                IsCodeIssued = reader["is_code_issued"] != DBNull.Value && Convert.ToInt32(reader["is_code_issued"]) == 1
            });
        }
        return result;
    }

    /// <summary>
    /// 导入账号
    /// </summary>
    /// <param name="rawContent">包含邮箱密码的文本内容</param>
    /// <returns>是否导入成功</returns>
    public async Task<bool> ImportAccountsAsync(string rawContent)
    {
        if (string.IsNullOrWhiteSpace(rawContent))
        {
            return false;
        }

        var ownerUserId = GetCurrentSessionUserId();
        if (string.IsNullOrWhiteSpace(ownerUserId))
        {
            return false;
        }

        try
        {
            await using var connection = _databaseService.CreateConnection();
            await connection.OpenAsync();
            await using var transaction = await connection.BeginTransactionAsync();

            const string maxSortOrderSql = @"
                SELECT COALESCE(MAX(sort_order), 0)
                FROM local_mailbox_account
                WHERE owner_user_id = $ownerUserId";
            await using var maxSortOrderCommand = connection.CreateCommand();
            maxSortOrderCommand.Transaction = (SqliteTransaction)transaction;
            maxSortOrderCommand.CommandText = maxSortOrderSql;
            maxSortOrderCommand.Parameters.AddWithValue("$ownerUserId", ownerUserId);
            var maxSortOrderValue = await maxSortOrderCommand.ExecuteScalarAsync();
            var nextSortOrder = maxSortOrderValue != null && maxSortOrderValue != DBNull.Value
                ? Convert.ToInt32(maxSortOrderValue)
                : 0;

            var lines = rawContent.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            var importedRecords = new List<(string Id, string OwnerUserId, string Email, string? ClientId, string? RefreshToken)>();
            var now = DateTime.UtcNow;

            foreach (var rawLine in lines)
            {
                ParseImportLine(rawLine, out var email, out var clientId, out var refreshToken);
                if (string.IsNullOrWhiteSpace(email))
                {
                    continue;
                }

                nextSortOrder++;
                var normalizedEmail = email.Trim().ToLowerInvariant();
                var existingId = await GetLocalMailboxIdByEmailAsync(connection, (SqliteTransaction)transaction, ownerUserId, normalizedEmail);
                var mailboxId = string.IsNullOrWhiteSpace(existingId) ? Guid.NewGuid().ToString() : existingId;

                const string upsertSql = @"
                    INSERT INTO local_mailbox_account
                    (id, owner_user_id, email, client_id, refresh_token, is_enabled, status, sort_order, created_at, updated_at)
                    VALUES
                    ($id, $ownerUserId, $email, $clientId, $refreshToken, 1, 'Ok', $sortOrder, $createdAt, $updatedAt)
                    ON CONFLICT(id) DO UPDATE SET
                        owner_user_id = excluded.owner_user_id,
                        email = excluded.email,
                        client_id = CASE WHEN excluded.client_id IS NULL OR TRIM(excluded.client_id) = '' THEN local_mailbox_account.client_id ELSE excluded.client_id END,
                        refresh_token = CASE WHEN excluded.refresh_token IS NULL OR TRIM(excluded.refresh_token) = '' THEN local_mailbox_account.refresh_token ELSE excluded.refresh_token END,
                        is_enabled = 1,
                        status = 'Ok',
                        sort_order = excluded.sort_order,
                        updated_at = excluded.updated_at";

                await using (var upsertCommand = connection.CreateCommand())
                {
                    upsertCommand.Transaction = (SqliteTransaction)transaction;
                    upsertCommand.CommandText = upsertSql;
                    upsertCommand.Parameters.AddWithValue("$id", mailboxId);
                    upsertCommand.Parameters.AddWithValue("$ownerUserId", ownerUserId);
                    upsertCommand.Parameters.AddWithValue("$email", normalizedEmail);
                    upsertCommand.Parameters.AddWithValue("$clientId", string.IsNullOrWhiteSpace(clientId) ? DBNull.Value : clientId.Trim());
                    upsertCommand.Parameters.AddWithValue("$refreshToken", string.IsNullOrWhiteSpace(refreshToken) ? DBNull.Value : refreshToken.Trim());
                    upsertCommand.Parameters.AddWithValue("$sortOrder", nextSortOrder);
                    upsertCommand.Parameters.AddWithValue("$createdAt", now.ToString("O"));
                    upsertCommand.Parameters.AddWithValue("$updatedAt", now.ToString("O"));
                    await upsertCommand.ExecuteNonQueryAsync();
                }

                importedRecords.Add((mailboxId, ownerUserId, normalizedEmail, string.IsNullOrWhiteSpace(clientId) ? null : clientId.Trim(), string.IsNullOrWhiteSpace(refreshToken) ? null : refreshToken.Trim()));
            }

            await transaction.CommitAsync();

            foreach (var item in importedRecords)
            {
                await EnqueueBackupAsync("UPSERT_MAILBOX", new
                {
                    mailboxAccountId = item.Id,
                    ownerUserId = item.OwnerUserId,
                    email = item.Email,
                    clientId = item.ClientId,
                    refreshToken = item.RefreshToken,
                    isEnabled = true,
                    status = "Ok",
                    createdAt = now,
                    updatedAt = now
                });
            }

            TriggerBackupSyncInBackground();
            return true;
        }
        catch (Exception ex)
        {
            AppendMainLog($"[SQLite主库] 导入失败：{ex.Message}");
            return false;
        }
    }

    /// <summary>
    /// 切换账号状态
    /// </summary>
    /// <param name="id">账号ID</param>
    /// <returns>是否切换成功</returns>
    public async Task<bool> ToggleStatusAsync(string id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return false;
        }

        var now = DateTime.UtcNow;
        var nowStr = now.ToString("O");
        int localRows = 0;

        // 1. 更新本地 SQLite
        try
        {
            await using var sqliteConn = _databaseService.CreateConnection();
            await sqliteConn.OpenAsync();
            const string localSql = @"
                UPDATE local_mailbox_account 
                SET is_enabled = CASE WHEN is_enabled = 1 THEN 0 ELSE 1 END, 
                    updated_at = $updatedAt 
                WHERE id = $id";
            await using var cmd = sqliteConn.CreateCommand();
            cmd.CommandText = localSql;
            cmd.Parameters.AddWithValue("$id", id);
            cmd.Parameters.AddWithValue("$updatedAt", nowStr);
            localRows = await cmd.ExecuteNonQueryAsync();

            if (localRows == 0)
            {
                return false;
            }
        }
        catch
        {
            return false;
        }

        // 2. 尝试更新远程 MySQL
        try
        {
            using var connection = new MySqlConnection(_databaseService.ConnectionString);
            await connection.OpenAsync();

            string sql = "UPDATE mailbox_account SET is_enabled = NOT is_enabled, updated_at = @updatedAt WHERE id = @id";
            using var command = new MySqlCommand(sql, connection);
            command.Parameters.AddWithValue("@id", id);
            command.Parameters.AddWithValue("@updatedAt", now);

            await command.ExecuteNonQueryAsync();
        }
        catch
        {
            // 忽略远程更新失败
        }

        return true;
    }

    public async Task<bool> SoftDeleteAccountAsync(string id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return false;
        }

        var ownerUserId = GetCurrentSessionUserId();
        if (string.IsNullOrWhiteSpace(ownerUserId))
        {
            return false;
        }

        var now = DateTime.UtcNow;
        var nowStr = now.ToString("O");

        // 1. 先更新本地 SQLite
        await using var sqliteConn = _databaseService.CreateConnection();
        await sqliteConn.OpenAsync();
        await using var sqliteTrans = await sqliteConn.BeginTransactionAsync();
        try
        {
            const string localUpdateAccountSql = @"
                UPDATE local_mailbox_account
                SET status = 'Deleted',
                    is_enabled = 0,
                    last_verification_code = NULL,
                    last_verification_code_at = NULL,
                    updated_at = $updatedAt
                WHERE id = $id
                  AND owner_user_id = $ownerUserId
                  AND NOT (status = 'Deleted' AND is_enabled = 0)";
            
            const string localDeletePickSql = "DELETE FROM local_mailbox_pick WHERE mailbox_account_id = $id";
            const string localDeleteCodeEventSql = "DELETE FROM local_verification_code_event WHERE mailbox_account_id = $id";

            await using (var cmd = sqliteConn.CreateCommand())
            {
                cmd.Transaction = (SqliteTransaction)sqliteTrans;
                cmd.CommandText = localDeletePickSql;
                cmd.Parameters.AddWithValue("$id", id);
                await cmd.ExecuteNonQueryAsync();
            }

            await using (var cmd = sqliteConn.CreateCommand())
            {
                cmd.Transaction = (SqliteTransaction)sqliteTrans;
                cmd.CommandText = localDeleteCodeEventSql;
                cmd.Parameters.AddWithValue("$id", id);
                await cmd.ExecuteNonQueryAsync();
            }

            int localRows;
            await using (var cmd = sqliteConn.CreateCommand())
            {
                cmd.Transaction = (SqliteTransaction)sqliteTrans;
                cmd.CommandText = localUpdateAccountSql;
                cmd.Parameters.AddWithValue("$id", id);
                cmd.Parameters.AddWithValue("$ownerUserId", ownerUserId);
                cmd.Parameters.AddWithValue("$updatedAt", nowStr);
                localRows = await cmd.ExecuteNonQueryAsync();
            }

            await sqliteTrans.CommitAsync();

            if (localRows == 0)
            {
                return false;
            }
        }
        catch
        {
            await sqliteTrans.RollbackAsync();
            return false;
        }

        // 2. 尝试更新远程 MySQL (不阻断)
        try
        {
            using var connection = new MySqlConnection(_databaseService.ConnectionString);
            await connection.OpenAsync();
            using var transaction = await connection.BeginTransactionAsync();

            const string updateAccountSql = @"
                UPDATE mailbox_account
                SET status = 'Deleted',
                    is_enabled = 0,
                    last_verification_code = NULL,
                    last_verification_code_at = NULL,
                    updated_at = @updatedAt
                WHERE id = @id
                  AND owner_user_id = @ownerUserId
                  AND NOT (status = 'Deleted' AND is_enabled = 0)";
            const string deletePickSql = "DELETE FROM mailbox_pick WHERE mailbox_account_id = @mailboxAccountId";
            const string deleteCodeEventSql = "DELETE FROM verification_code_event WHERE mailbox_account_id = @mailboxAccountId";
            const string deleteSecretSql = "DELETE FROM credential_secret WHERE mailbox_account_id = @mailboxAccountId";

            using (var deletePickCommand = new MySqlCommand(deletePickSql, connection, (MySqlTransaction)transaction))
            {
                deletePickCommand.Parameters.AddWithValue("@mailboxAccountId", id);
                await deletePickCommand.ExecuteNonQueryAsync();
            }

            using (var deleteCodeEventCommand = new MySqlCommand(deleteCodeEventSql, connection, (MySqlTransaction)transaction))
            {
                deleteCodeEventCommand.Parameters.AddWithValue("@mailboxAccountId", id);
                await deleteCodeEventCommand.ExecuteNonQueryAsync();
            }

            using (var deleteSecretCommand = new MySqlCommand(deleteSecretSql, connection, (MySqlTransaction)transaction))
            {
                deleteSecretCommand.Parameters.AddWithValue("@mailboxAccountId", id);
                await deleteSecretCommand.ExecuteNonQueryAsync();
            }

            using var updateAccountCommand = new MySqlCommand(updateAccountSql, connection, (MySqlTransaction)transaction);
            updateAccountCommand.Parameters.AddWithValue("@id", id);
            updateAccountCommand.Parameters.AddWithValue("@ownerUserId", ownerUserId);
            updateAccountCommand.Parameters.AddWithValue("@updatedAt", now);

            await updateAccountCommand.ExecuteNonQueryAsync();
            await transaction.CommitAsync();
        }
        catch
        {
            // MySQL 失败不影响本地软删除结果
        }

        return true;
    }

    public async Task<int> SoftDeleteAllAccountsAsync()
    {
        var ownerUserId = GetCurrentSessionUserId();
        if (string.IsNullOrWhiteSpace(ownerUserId))
        {
            return 0;
        }

        var now = DateTime.UtcNow;
        var nowStr = now.ToString("O");
        int localRows = 0;

        // 1. 先更新本地 SQLite
        await using var sqliteConn = _databaseService.CreateConnection();
        await sqliteConn.OpenAsync();
        await using var sqliteTrans = await sqliteConn.BeginTransactionAsync();
        try
        {
            const string localDeletePickSql = @"
                DELETE FROM local_mailbox_pick
                WHERE mailbox_account_id IN (
                    SELECT id FROM local_mailbox_account WHERE owner_user_id = $ownerUserId
                )";
            const string localDeleteCodeEventSql = @"
                DELETE FROM local_verification_code_event
                WHERE mailbox_account_id IN (
                    SELECT id FROM local_mailbox_account WHERE owner_user_id = $ownerUserId
                )";
            const string localUpdateAccountSql = @"
                UPDATE local_mailbox_account
                SET status = 'Deleted',
                    is_enabled = 0,
                    last_verification_code = NULL,
                    last_verification_code_at = NULL,
                    updated_at = $updatedAt
                WHERE owner_user_id = $ownerUserId
                  AND NOT (status = 'Deleted' AND is_enabled = 0)";

            await using (var cmd = sqliteConn.CreateCommand())
            {
                cmd.Transaction = (SqliteTransaction)sqliteTrans;
                cmd.CommandText = localDeletePickSql;
                cmd.Parameters.AddWithValue("$ownerUserId", ownerUserId);
                await cmd.ExecuteNonQueryAsync();
            }

            await using (var cmd = sqliteConn.CreateCommand())
            {
                cmd.Transaction = (SqliteTransaction)sqliteTrans;
                cmd.CommandText = localDeleteCodeEventSql;
                cmd.Parameters.AddWithValue("$ownerUserId", ownerUserId);
                await cmd.ExecuteNonQueryAsync();
            }

            await using (var cmd = sqliteConn.CreateCommand())
            {
                cmd.Transaction = (SqliteTransaction)sqliteTrans;
                cmd.CommandText = localUpdateAccountSql;
                cmd.Parameters.AddWithValue("$ownerUserId", ownerUserId);
                cmd.Parameters.AddWithValue("$updatedAt", nowStr);
                localRows = await cmd.ExecuteNonQueryAsync();
            }

            await sqliteTrans.CommitAsync();

            if (localRows == 0)
            {
                return 0;
            }
        }
        catch
        {
            await sqliteTrans.RollbackAsync();
            return 0;
        }

        // 2. 尝试更新远程 MySQL (不阻断)
        try
        {
            using var connection = new MySqlConnection(_databaseService.ConnectionString);
            await connection.OpenAsync();
            using var transaction = await connection.BeginTransactionAsync();

            const string deletePickSql = @"
                DELETE p
                FROM mailbox_pick p
                INNER JOIN mailbox_account m ON m.id = p.mailbox_account_id
                WHERE m.owner_user_id = @ownerUserId";
            const string deleteCodeEventSql = @"
                DELETE v
                FROM verification_code_event v
                INNER JOIN mailbox_account m ON m.id = v.mailbox_account_id
                WHERE m.owner_user_id = @ownerUserId";
            const string deleteSecretSql = @"
                DELETE c
                FROM credential_secret c
                INNER JOIN mailbox_account m ON m.id = c.mailbox_account_id
                WHERE m.owner_user_id = @ownerUserId";
            const string updateAccountSql = @"
                UPDATE mailbox_account
                SET status = 'Deleted',
                    is_enabled = 0,
                    last_verification_code = NULL,
                    last_verification_code_at = NULL,
                    updated_at = @updatedAt
                WHERE owner_user_id = @ownerUserId
                  AND NOT (status = 'Deleted' AND is_enabled = 0)";

            using (var deletePickCommand = new MySqlCommand(deletePickSql, connection, (MySqlTransaction)transaction))
            {
                deletePickCommand.Parameters.AddWithValue("@ownerUserId", ownerUserId);
                await deletePickCommand.ExecuteNonQueryAsync();
            }

            using (var deleteCodeEventCommand = new MySqlCommand(deleteCodeEventSql, connection, (MySqlTransaction)transaction))
            {
                deleteCodeEventCommand.Parameters.AddWithValue("@ownerUserId", ownerUserId);
                await deleteCodeEventCommand.ExecuteNonQueryAsync();
            }

            using (var deleteSecretCommand = new MySqlCommand(deleteSecretSql, connection, (MySqlTransaction)transaction))
            {
                deleteSecretCommand.Parameters.AddWithValue("@ownerUserId", ownerUserId);
                await deleteSecretCommand.ExecuteNonQueryAsync();
            }

            using var updateAccountCommand = new MySqlCommand(updateAccountSql, connection, (MySqlTransaction)transaction);
            updateAccountCommand.Parameters.AddWithValue("@ownerUserId", ownerUserId);
            updateAccountCommand.Parameters.AddWithValue("@updatedAt", now);
            await updateAccountCommand.ExecuteNonQueryAsync();

            await transaction.CommitAsync();
        }
        catch
        {
            // MySQL 失败不影响本地结果
        }

        return localRows;
    }

    /// <summary>
    /// 更新排序
    /// </summary>
    /// <param name="id">账号ID</param>
    /// <param name="sortOrder">新的排序值</param>
    /// <returns>是否更新成功</returns>
    public async Task<bool> UpdateSortOrderAsync(string id, int sortOrder)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return false;
        }

        var now = DateTime.UtcNow;
        var nowStr = now.ToString("O");
        int localRows = 0;

        // 1. 更新本地 SQLite
        try
        {
            await using var sqliteConn = _databaseService.CreateConnection();
            await sqliteConn.OpenAsync();
            const string localSql = @"
                UPDATE local_mailbox_account 
                SET sort_order = $sortOrder, 
                    updated_at = $updatedAt 
                WHERE id = $id";
            await using var cmd = sqliteConn.CreateCommand();
            cmd.CommandText = localSql;
            cmd.Parameters.AddWithValue("$id", id);
            cmd.Parameters.AddWithValue("$sortOrder", sortOrder);
            cmd.Parameters.AddWithValue("$updatedAt", nowStr);
            localRows = await cmd.ExecuteNonQueryAsync();

            if (localRows == 0)
            {
                return false;
            }
        }
        catch
        {
            return false;
        }

        // 2. 尝试更新远程 MySQL
        try
        {
            using var connection = new MySqlConnection(_databaseService.ConnectionString);
            await connection.OpenAsync();

            string sql = "UPDATE mailbox_account SET sort_order = @sortOrder, updated_at = @updatedAt WHERE id = @id";
            using var command = new MySqlCommand(sql, connection);
            command.Parameters.AddWithValue("@id", id);
            command.Parameters.AddWithValue("@sortOrder", sortOrder);
            command.Parameters.AddWithValue("@updatedAt", now);

            await command.ExecuteNonQueryAsync();
        }
        catch
        {
            // 忽略远程更新失败
        }

        return true;
    }

    /// <summary>
    /// 获取一个可用的邮箱账号
    /// </summary>
    /// <returns>包含邮箱和密码的元组，如果没有可用账号则返回 null</returns>
    public async Task<(string Email, string Password)?> GetAvailableEmailAsync()
    {
        using var connection = new MySqlConnection(_databaseService.ConnectionString);
        await connection.OpenAsync();

        string sql = @"
            SELECT email
            FROM mailbox_account 
            WHERE is_enabled = 1 AND status = 'Ok' 
            ORDER BY updated_at ASC 
            LIMIT 1";

        using var command = new MySqlCommand(sql, connection);
        using var reader = await command.ExecuteReaderAsync();

        if (await reader.ReadAsync())
        {
            var email = reader["email"]?.ToString() ?? string.Empty;
            var password = string.Empty;
            
            if (!string.IsNullOrEmpty(email))
            {
                return (email, password);
            }
        }

        return null;
    }

    public async Task<AcquireMailboxResult> AcquireSingleMailboxForUserAsync(string ownerUserId)
    {
        var result = new AcquireMailboxResult();
        if (string.IsNullOrWhiteSpace(ownerUserId))
        {
            return result;
        }

        var candidates = await GetAcquireMailboxCandidatesAsync(ownerUserId, AcquireMailboxCandidateBatchSize);
        foreach (var candidate in candidates)
        {
            var tokenValidation = await ValidateMailboxTokenForAcquireAsync(candidate.Id);
            if (!tokenValidation.IsValid)
            {
                var invalidReason = string.IsNullOrWhiteSpace(tokenValidation.ErrorReason)
                    ? "TOKEN_PRECHECK_FAILED"
                    : tokenValidation.ErrorReason;
                var skippedInfo = await MarkMailboxAcquireExceptionAsync(ownerUserId, candidate.Id, invalidReason);
                if (string.IsNullOrWhiteSpace(skippedInfo.Email))
                {
                    skippedInfo.Email = candidate.Email;
                }

                result.SkippedCandidates.Add(skippedInfo);
                continue;
            }

            var acquiredAccount = await TryAcquireCandidateMailboxAsync(ownerUserId, candidate);
            if (acquiredAccount != null)
            {
                result.Account = acquiredAccount;
                return result;
            }
        }

        return result;
    }

    public async Task<AcquireBenchmarkResult> AcquireUnusedBenchmarkAsync()
    {
        for (var attempt = 0; attempt < 5; attempt++)
        {
            await using var connection = _databaseService.CreateConnection();
            await connection.OpenAsync();
            await using var transaction = await connection.BeginTransactionAsync();

            string? benchmarkId = null;
            string? benchmarkValue = null;
            await using (var selectCommand = connection.CreateCommand())
            {
                selectCommand.Transaction = (SqliteTransaction)transaction;
                selectCommand.CommandText = @"
                    SELECT id, benchmark_value
                    FROM local_benchmark_pool
                    WHERE used = 0
                    ORDER BY created_at ASC
                    LIMIT 1";
                await using var reader = await selectCommand.ExecuteReaderAsync();
                if (await reader.ReadAsync())
                {
                    benchmarkId = reader["id"]?.ToString();
                    benchmarkValue = reader["benchmark_value"]?.ToString();
                }
            }

            if (string.IsNullOrWhiteSpace(benchmarkId) || string.IsNullOrWhiteSpace(benchmarkValue))
            {
                await transaction.RollbackAsync();
                return new AcquireBenchmarkResult();
            }

            var usedAt = DateTime.UtcNow;
            var affectedRows = 0;
            await using (var updateCommand = connection.CreateCommand())
            {
                updateCommand.Transaction = (SqliteTransaction)transaction;
                updateCommand.CommandText = @"
                    UPDATE local_benchmark_pool
                    SET used = 1,
                        used_at = $usedAt,
                        updated_at = $updatedAt
                    WHERE id = $id
                      AND used = 0";
                updateCommand.Parameters.AddWithValue("$id", benchmarkId);
                updateCommand.Parameters.AddWithValue("$usedAt", usedAt.ToString("O"));
                updateCommand.Parameters.AddWithValue("$updatedAt", usedAt.ToString("O"));
                affectedRows = await updateCommand.ExecuteNonQueryAsync();
            }

            if (affectedRows == 1)
            {
                await transaction.CommitAsync();
                return new AcquireBenchmarkResult
                {
                    Item = new BenchmarkPoolItem
                    {
                        Id = benchmarkId,
                        Value = benchmarkValue,
                        UsedAt = usedAt
                    }
                };
            }

            await transaction.RollbackAsync();
        }

        return new AcquireBenchmarkResult();
    }

    /// <summary>
    /// 获取对标列表（仅返回内容与状态）
    /// </summary>
    /// <returns>对标列表</returns>
    public async Task<List<BenchmarkListItem>> GetBenchmarkListAsync()
    {
        var result = new List<BenchmarkListItem>();
        await using var connection = _databaseService.CreateConnection();
        await connection.OpenAsync();

        const string sql = @"
            SELECT benchmark_value, used
            FROM local_benchmark_pool
            ORDER BY created_at ASC";
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            var used = reader["used"] != DBNull.Value && Convert.ToInt32(reader["used"]) == 1;
            result.Add(new BenchmarkListItem
            {
                BenchmarkValue = reader["benchmark_value"]?.ToString() ?? string.Empty,
                Status = used ? "Used" : "Available"
            });
        }

        return result;
    }

    /// <summary>
    /// 将指定对标状态更新为可用
    /// </summary>
    /// <param name="benchmarkValue">对标内容</param>
    /// <returns>是否更新成功</returns>
    public async Task<bool> MarkBenchmarkAsAvailableAsync(string benchmarkValue)
    {
        if (string.IsNullOrWhiteSpace(benchmarkValue))
        {
            return false;
        }

        var normalizedValue = benchmarkValue.Trim();
        var now = DateTime.UtcNow;
        await using var connection = _databaseService.CreateConnection();
        await connection.OpenAsync();

        const string sql = @"
            UPDATE local_benchmark_pool
            SET used = 0,
                used_at = NULL,
                updated_at = $updatedAt
            WHERE benchmark_value = $benchmarkValue";
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.Parameters.AddWithValue("$benchmarkValue", normalizedValue);
        command.Parameters.AddWithValue("$updatedAt", now.ToString("O"));
        var rows = await command.ExecuteNonQueryAsync();
        return rows > 0;
    }

    public async Task<int> SaveBenchmarksAsync(string content)
    {
        if (string.IsNullOrWhiteSpace(content))
        {
            return 0;
        }

        var lines = content.Replace("\r", string.Empty)
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (lines.Length == 0)
        {
            return 0;
        }

        var now = DateTime.UtcNow.ToString("O");
        var inserted = 0;
        await using var connection = _databaseService.CreateConnection();
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        foreach (var line in lines.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            await using var command = connection.CreateCommand();
            command.Transaction = (SqliteTransaction)transaction;
            command.CommandText = @"
                INSERT OR IGNORE INTO local_benchmark_pool (
                    id, benchmark_value, used, used_at, created_at, updated_at
                ) VALUES (
                    $id, $benchmarkValue, 0, NULL, $createdAt, $updatedAt
                )";
            command.Parameters.AddWithValue("$id", Guid.NewGuid().ToString());
            command.Parameters.AddWithValue("$benchmarkValue", line.Trim());
            command.Parameters.AddWithValue("$createdAt", now);
            command.Parameters.AddWithValue("$updatedAt", now);
            inserted += await command.ExecuteNonQueryAsync();
        }

        await transaction.CommitAsync();
        return inserted;
    }

    private async Task<List<OutlookAccount>> GetAcquireMailboxCandidatesAsync(string ownerUserId, int limit)
    {
        var accounts = new List<OutlookAccount>();
        await using var connection = _databaseService.CreateConnection();
        await connection.OpenAsync();
        const string selectSql = @"
            SELECT 
                m.id, m.email, m.is_enabled, m.status, m.sort_order, m.owner_user_id,
                m.created_at, m.updated_at, m.last_verification_code, m.last_verification_code_at
            FROM local_mailbox_account m
            WHERE m.owner_user_id = $ownerUserId
              AND m.is_enabled = 1
              AND m.status = 'Ok'
              AND (m.last_verification_code IS NULL OR TRIM(m.last_verification_code) = '')
              AND NOT EXISTS (
                  SELECT 1
                  FROM local_mailbox_pick p
                  WHERE p.owner_user_id = $ownerUserId
                    AND p.mailbox_account_id = m.id
                    AND p.used = 0
              )
              AND NOT EXISTS (
                  SELECT 1
                  FROM local_verification_code_event v
                  WHERE v.mailbox_account_id = m.id
              )
            ORDER BY m.sort_order ASC, m.created_at ASC
            LIMIT $limit";
        await using var selectCommand = connection.CreateCommand();
        selectCommand.CommandText = selectSql;
        selectCommand.Parameters.AddWithValue("$ownerUserId", ownerUserId);
        selectCommand.Parameters.AddWithValue("$limit", limit);
        await using var reader = await selectCommand.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            accounts.Add(new OutlookAccount
            {
                Id = reader["id"]?.ToString() ?? string.Empty,
                Email = reader["email"]?.ToString() ?? string.Empty,
                IsEnabled = reader["is_enabled"] != DBNull.Value && Convert.ToInt32(reader["is_enabled"]) == 1,
                Status = reader["status"]?.ToString() ?? "Ok",
                SortOrder = reader["sort_order"] != DBNull.Value ? Convert.ToInt32(reader["sort_order"]) : 0,
                OwnerUserId = reader["owner_user_id"]?.ToString(),
                CreatedAt = ParseUtcOrLocal(reader["created_at"]?.ToString()),
                UpdatedAt = ParseUtcOrLocal(reader["updated_at"]?.ToString()),
                LastCode = reader["last_verification_code"] == DBNull.Value ? null : reader["last_verification_code"]?.ToString(),
                LastCodeAt = ParseUtcOrLocal(reader["last_verification_code_at"]?.ToString())
            });
        }

        return accounts;
    }

    private async Task<(bool IsValid, string? ErrorReason)> ValidateMailboxTokenForAcquireAsync(string mailboxAccountId)
    {
        var refreshContext = await GetMailboxRefreshTokenContextAsync(mailboxAccountId);
        if (refreshContext.RefreshTokenCiphertext == null || refreshContext.RefreshTokenCiphertext.Length == 0)
        {
            return (false, refreshContext.ErrorReason ?? "REFRESH_TOKEN_MISSING");
        }

        if (!_mailboxSecretProtector.TryDecryptFromBytes(refreshContext.RefreshTokenCiphertext, out var refreshToken) ||
            string.IsNullOrWhiteSpace(refreshToken))
        {
            return (false, "TOKEN_DECRYPT_FAILED");
        }

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var refreshResult = await _graphTokenRefreshService.RefreshAsync(refreshContext.ClientId ?? string.Empty, refreshToken, cts.Token);
        if (string.IsNullOrWhiteSpace(refreshResult.AccessToken))
        {
            return (false, refreshResult.ErrorReason ?? "TOKEN_REFRESH_EMPTY_ACCESS_TOKEN");
        }

        return (true, null);
    }

    private async Task<AcquireSkippedMailboxInfo> MarkMailboxAcquireExceptionAsync(string ownerUserId, string mailboxAccountId, string invalidReason)
    {
        var now = DateTime.UtcNow;
        var statusReason = $"TOKEN_PRECHECK::{invalidReason}";
        var result = new AcquireSkippedMailboxInfo
        {
            MailboxAccountId = mailboxAccountId,
            OwnerUserId = ownerUserId,
            InvalidReason = invalidReason
        };
        await using var connection = _databaseService.CreateConnection();
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        try
        {
            const string updateMailboxSql = @"
                UPDATE local_mailbox_account
                SET status = 'Exception',
                    is_enabled = 0,
                    updated_at = $updatedAt
                WHERE id = $mailboxAccountId
                  AND owner_user_id = $ownerUserId";
            await using (var mailboxCommand = connection.CreateCommand())
            {
                mailboxCommand.Transaction = (SqliteTransaction)transaction;
                mailboxCommand.CommandText = updateMailboxSql;
                mailboxCommand.Parameters.AddWithValue("$mailboxAccountId", mailboxAccountId);
                mailboxCommand.Parameters.AddWithValue("$ownerUserId", ownerUserId);
                mailboxCommand.Parameters.AddWithValue("$updatedAt", now.ToString("O"));
                await mailboxCommand.ExecuteNonQueryAsync();
            }

            const string selectMailboxSql = @"
                SELECT email
                FROM local_mailbox_account
                WHERE id = $mailboxAccountId
                LIMIT 1";
            await using (var selectCommand = connection.CreateCommand())
            {
                selectCommand.Transaction = (SqliteTransaction)transaction;
                selectCommand.CommandText = selectMailboxSql;
                selectCommand.Parameters.AddWithValue("$mailboxAccountId", mailboxAccountId);
                var emailValue = await selectCommand.ExecuteScalarAsync();
                if (emailValue != null && emailValue != DBNull.Value)
                {
                    result.Email = emailValue.ToString() ?? string.Empty;
                }
            }

            const string upsertTaskSql = @"
                INSERT INTO local_mailbox_task_status
                (mailbox_account_id, owner_user_id, status, picked_at, completed_at, timeout_at, timeout_reason, updated_at)
                VALUES
                ($mailboxAccountId, $ownerUserId, 'Exception', NULL, NULL, $timeoutAt, $timeoutReason, $updatedAt)
                ON CONFLICT(mailbox_account_id) DO UPDATE SET
                    owner_user_id = excluded.owner_user_id,
                    status = excluded.status,
                    timeout_at = excluded.timeout_at,
                    timeout_reason = excluded.timeout_reason,
                    updated_at = excluded.updated_at";
            await using (var taskCommand = connection.CreateCommand())
            {
                taskCommand.Transaction = (SqliteTransaction)transaction;
                taskCommand.CommandText = upsertTaskSql;
                taskCommand.Parameters.AddWithValue("$mailboxAccountId", mailboxAccountId);
                taskCommand.Parameters.AddWithValue("$ownerUserId", ownerUserId);
                taskCommand.Parameters.AddWithValue("$timeoutAt", now.ToString("O"));
                taskCommand.Parameters.AddWithValue("$timeoutReason", statusReason);
                taskCommand.Parameters.AddWithValue("$updatedAt", now.ToString("O"));
                await taskCommand.ExecuteNonQueryAsync();
            }

            await transaction.CommitAsync();
        }
        catch (SqliteException ex) when (ex.SqliteErrorCode == 19)
        {
            await transaction.RollbackAsync();
            result.DatabaseError = ex.Message;
            return result;
        }
        catch (Exception ex)
        {
            await transaction.RollbackAsync();
            result.DatabaseError = ex.Message;
            return result;
        }

        return result;
    }

    private async Task<OutlookAccount?> TryAcquireCandidateMailboxAsync(string ownerUserId, OutlookAccount candidate)
    {
        if (string.IsNullOrWhiteSpace(candidate.Id))
        {
            return null;
        }

        await using var connection = _databaseService.CreateConnection();
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        var pickedAt = DateTime.UtcNow;
        try
        {
            const string insertPickSql = @"
                INSERT OR IGNORE INTO local_mailbox_pick (id, owner_user_id, mailbox_account_id, picked_at, used)
                VALUES ($id, $ownerUserId, $mailboxAccountId, $pickedAt, 0)";
            int insertedRows;
            await using (var insertCommand = connection.CreateCommand())
            {
                insertCommand.Transaction = (SqliteTransaction)transaction;
                insertCommand.CommandText = insertPickSql;
                insertCommand.Parameters.AddWithValue("$id", Guid.NewGuid().ToString());
                insertCommand.Parameters.AddWithValue("$ownerUserId", ownerUserId);
                insertCommand.Parameters.AddWithValue("$mailboxAccountId", candidate.Id);
                insertCommand.Parameters.AddWithValue("$pickedAt", pickedAt.ToString("O"));
                insertedRows = await insertCommand.ExecuteNonQueryAsync();
            }

            if (insertedRows == 0)
            {
                await transaction.RollbackAsync();
                return null;
            }

            const string upsertTaskSql = @"
                INSERT INTO local_mailbox_task_status
                (mailbox_account_id, owner_user_id, status, picked_at, completed_at, timeout_at, timeout_reason, updated_at)
                VALUES
                ($mailboxAccountId, $ownerUserId, 'Picked', $pickedAt, NULL, NULL, NULL, $updatedAt)
                ON CONFLICT(mailbox_account_id) DO UPDATE SET
                    owner_user_id = excluded.owner_user_id,
                    status = excluded.status,
                    picked_at = excluded.picked_at,
                    completed_at = NULL,
                    timeout_at = NULL,
                    timeout_reason = NULL,
                    updated_at = excluded.updated_at";
            await using (var taskCommand = connection.CreateCommand())
            {
                taskCommand.Transaction = (SqliteTransaction)transaction;
                taskCommand.CommandText = upsertTaskSql;
                taskCommand.Parameters.AddWithValue("$mailboxAccountId", candidate.Id);
                taskCommand.Parameters.AddWithValue("$ownerUserId", ownerUserId);
                taskCommand.Parameters.AddWithValue("$pickedAt", pickedAt.ToString("O"));
                taskCommand.Parameters.AddWithValue("$updatedAt", pickedAt.ToString("O"));
                await taskCommand.ExecuteNonQueryAsync();
            }

            await transaction.CommitAsync();
            await EnqueueBackupAsync("INSERT_PICK", new
            {
                ownerUserId,
                mailboxAccountId = candidate.Id,
                pickedAt
            });
            TriggerBackupSyncInBackground();
            return candidate;
        }
        catch (SqliteException ex) when (ex.SqliteErrorCode == 19)
        {
            await transaction.RollbackAsync();
            return null;
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }

    /// <summary>
    /// 获取邮箱的最新验证码
    /// </summary>
    /// <param name="email">邮箱地址</param>
    /// <returns>最新的验证码（若无则返回null）</returns>
    public async Task<string?> GetLatestCodeAsync(string email)
    {
        if (string.IsNullOrWhiteSpace(email))
        {
            return null;
        }

        await using var connection = _databaseService.CreateConnection();
        await connection.OpenAsync();
        var normalizedEmail = email.Trim().ToLowerInvariant();

        const string sql = @"
            SELECT v.code
            FROM local_verification_code_event v
            INNER JOIN local_mailbox_account m ON m.id = v.mailbox_account_id
            WHERE LOWER(m.email) = $email
            ORDER BY v.extracted_at DESC
            LIMIT 1";
        await using (var command = connection.CreateCommand())
        {
            command.CommandText = sql;
            command.Parameters.AddWithValue("$email", normalizedEmail);
            var result = await command.ExecuteScalarAsync();
            if (result != null && result != DBNull.Value)
            {
                return result.ToString();
            }
        }

        const string fallbackSql = @"
            SELECT last_verification_code
            FROM local_mailbox_account
            WHERE LOWER(email) = $email
            LIMIT 1";
        await using var fallbackCommand = connection.CreateCommand();
        fallbackCommand.CommandText = fallbackSql;
        fallbackCommand.Parameters.AddWithValue("$email", normalizedEmail);
        var fallbackResult = await fallbackCommand.ExecuteScalarAsync();
        if (fallbackResult != null && fallbackResult != DBNull.Value)
        {
            return fallbackResult.ToString();
        }

        return null;
    }

    public async Task SaveVerificationCodeAsync(string mailboxAccountId, string code, DateTime? emailReceivedAt = null)
    {
        if (string.IsNullOrWhiteSpace(mailboxAccountId) || string.IsNullOrWhiteSpace(code))
        {
            return;
        }
        await using var connection = _databaseService.CreateConnection();
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();

        var extractedAt = DateTime.UtcNow;
        var receivedAt = emailReceivedAt ?? extractedAt;

        const string insertEventSql = @"
            INSERT INTO local_verification_code_event
            (id, mailbox_account_id, code, email_received_at, extracted_at, created_at)
            VALUES
            ($id, $mailboxAccountId, $code, $emailReceivedAt, $extractedAt, $createdAt)";
        await using (var insertCommand = connection.CreateCommand())
        {
            insertCommand.Transaction = (SqliteTransaction)transaction;
            insertCommand.CommandText = insertEventSql;
            insertCommand.Parameters.AddWithValue("$id", Guid.NewGuid().ToString());
            insertCommand.Parameters.AddWithValue("$mailboxAccountId", mailboxAccountId);
            insertCommand.Parameters.AddWithValue("$code", code);
            insertCommand.Parameters.AddWithValue("$emailReceivedAt", receivedAt.ToString("O"));
            insertCommand.Parameters.AddWithValue("$extractedAt", extractedAt.ToString("O"));
            insertCommand.Parameters.AddWithValue("$createdAt", extractedAt.ToString("O"));
            await insertCommand.ExecuteNonQueryAsync();
        }

        const string updateMailboxSql = @"
            UPDATE local_mailbox_account
            SET last_verification_code = $code,
                last_verification_code_at = $at,
                updated_at = $at
            WHERE id = $mailboxAccountId";
        await using (var updateCommand = connection.CreateCommand())
        {
            updateCommand.Transaction = (SqliteTransaction)transaction;
            updateCommand.CommandText = updateMailboxSql;
            updateCommand.Parameters.AddWithValue("$mailboxAccountId", mailboxAccountId);
            updateCommand.Parameters.AddWithValue("$code", code);
            updateCommand.Parameters.AddWithValue("$at", extractedAt.ToString("O"));
            await updateCommand.ExecuteNonQueryAsync();
        }

        const string completeTaskSql = @"
            UPDATE local_mailbox_task_status
            SET status = 'Completed',
                completed_at = $completedAt,
                timeout_at = NULL,
                timeout_reason = NULL,
                updated_at = $updatedAt
            WHERE mailbox_account_id = $mailboxAccountId";
        await using (var completeTaskCommand = connection.CreateCommand())
        {
            completeTaskCommand.Transaction = (SqliteTransaction)transaction;
            completeTaskCommand.CommandText = completeTaskSql;
            completeTaskCommand.Parameters.AddWithValue("$mailboxAccountId", mailboxAccountId);
            completeTaskCommand.Parameters.AddWithValue("$completedAt", extractedAt.ToString("O"));
            completeTaskCommand.Parameters.AddWithValue("$updatedAt", extractedAt.ToString("O"));
            await completeTaskCommand.ExecuteNonQueryAsync();
        }

        await transaction.CommitAsync();
        await EnqueueBackupAsync("SAVE_CODE", new
        {
            mailboxAccountId,
            code,
            emailReceivedAt = receivedAt,
            extractedAt
        });
        TriggerBackupSyncInBackground();
    }

    public async Task<DateTime?> GetLatestPickedAtAsync(string ownerUserId, string mailboxAccountId)
    {
        if (string.IsNullOrWhiteSpace(ownerUserId) || string.IsNullOrWhiteSpace(mailboxAccountId))
        {
            return null;
        }

        await using var connection = _databaseService.CreateConnection();
        await connection.OpenAsync();

        const string sql = @"
            SELECT picked_at
            FROM local_mailbox_pick
            WHERE owner_user_id = $ownerUserId
              AND mailbox_account_id = $mailboxAccountId
            ORDER BY picked_at DESC
            LIMIT 1";

        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.Parameters.AddWithValue("$ownerUserId", ownerUserId);
        command.Parameters.AddWithValue("$mailboxAccountId", mailboxAccountId);

        var result = await command.ExecuteScalarAsync();
        if (result == null || result == DBNull.Value)
        {
            return null;
        }
        var pickedAtRaw = result.ToString();
        var pickedAt = ParseUtcOrLocal(pickedAtRaw);
        if (!pickedAt.HasValue)
        {
            return null;
        }
        return pickedAt.Value.Kind == DateTimeKind.Utc ? pickedAt : DateTime.SpecifyKind(pickedAt.Value, DateTimeKind.Utc);
    }

    public async Task MarkMailboxPickUsedAsync(string ownerUserId, string mailboxAccountId)
    {
        if (string.IsNullOrWhiteSpace(ownerUserId) || string.IsNullOrWhiteSpace(mailboxAccountId))
        {
            return;
        }

        var usedAt = DateTime.UtcNow;
        await using var connection = _databaseService.CreateConnection();
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();

        const string markUsedSql = @"
            UPDATE local_mailbox_pick
            SET used = 1, used_at = $usedAt
            WHERE owner_user_id = $ownerUserId
              AND mailbox_account_id = $mailboxAccountId
              AND used = 0";
        await using (var command = connection.CreateCommand())
        {
            command.Transaction = (SqliteTransaction)transaction;
            command.CommandText = markUsedSql;
            command.Parameters.AddWithValue("$ownerUserId", ownerUserId);
            command.Parameters.AddWithValue("$mailboxAccountId", mailboxAccountId);
            command.Parameters.AddWithValue("$usedAt", usedAt.ToString("O"));
            await command.ExecuteNonQueryAsync();
        }

        const string completeTaskSql = @"
            UPDATE local_mailbox_task_status
            SET status = CASE WHEN status = 'TimedOut' THEN status ELSE 'Completed' END,
                completed_at = CASE WHEN status = 'TimedOut' THEN completed_at ELSE $completedAt END,
                updated_at = $updatedAt
            WHERE mailbox_account_id = $mailboxAccountId";
        await using (var taskCommand = connection.CreateCommand())
        {
            taskCommand.Transaction = (SqliteTransaction)transaction;
            taskCommand.CommandText = completeTaskSql;
            taskCommand.Parameters.AddWithValue("$mailboxAccountId", mailboxAccountId);
            taskCommand.Parameters.AddWithValue("$completedAt", usedAt.ToString("O"));
            taskCommand.Parameters.AddWithValue("$updatedAt", usedAt.ToString("O"));
            await taskCommand.ExecuteNonQueryAsync();
        }

        await transaction.CommitAsync();
        await EnqueueBackupAsync("MARK_PICK_USED", new
        {
            ownerUserId,
            mailboxAccountId,
            usedAt
        });
        TriggerBackupSyncInBackground();
    }

    public async Task<StartupRollbackSummary> RollbackUncodedMailboxPicksOnStartupAsync()
    {
        var summary = new StartupRollbackSummary();
        await using var connection = _databaseService.CreateConnection();
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();

        try
        {
            const string selectSql = @"
                SELECT p.id, p.owner_user_id, p.mailbox_account_id, m.email
                FROM local_mailbox_pick p
                INNER JOIN local_mailbox_account m ON m.id = p.mailbox_account_id
                WHERE p.used = 0
                  AND m.is_enabled = 1
                  AND m.status = 'Ok'
                  AND (m.last_verification_code IS NULL OR TRIM(m.last_verification_code) = '')
                  AND NOT EXISTS (
                      SELECT 1
                      FROM local_verification_code_event v
                      WHERE v.mailbox_account_id = m.id
                  )";

            var candidates = new List<StartupRollbackCandidate>();
            await using (var selectCommand = connection.CreateCommand())
            {
                selectCommand.Transaction = (SqliteTransaction)transaction;
                selectCommand.CommandText = selectSql;
                await using var reader = await selectCommand.ExecuteReaderAsync();
                while (await reader.ReadAsync())
                {
                    candidates.Add(new StartupRollbackCandidate
                    {
                        PickId = reader["id"]?.ToString() ?? string.Empty,
                        OwnerUserId = reader["owner_user_id"]?.ToString() ?? string.Empty,
                        MailboxAccountId = reader["mailbox_account_id"]?.ToString() ?? string.Empty,
                        Email = reader["email"]?.ToString() ?? string.Empty
                    });
                }
            }

            summary.CandidateCount = candidates.Count;
            if (candidates.Count == 0)
            {
                await transaction.CommitAsync();
                return summary;
            }

            var now = DateTime.UtcNow.ToString("O");
            foreach (var candidate in candidates)
            {
                await using (var markPickCommand = connection.CreateCommand())
                {
                    markPickCommand.Transaction = (SqliteTransaction)transaction;
                    markPickCommand.CommandText = @"
                        UPDATE local_mailbox_pick
                        SET used = 1, used_at = $usedAt
                        WHERE id = $pickId
                          AND used = 0";
                    markPickCommand.Parameters.AddWithValue("$usedAt", now);
                    markPickCommand.Parameters.AddWithValue("$pickId", candidate.PickId);
                    await markPickCommand.ExecuteNonQueryAsync();
                }

                await using (var taskCommand = connection.CreateCommand())
                {
                    taskCommand.Transaction = (SqliteTransaction)transaction;
                    taskCommand.CommandText = @"
                        UPDATE local_mailbox_task_status
                        SET status = 'TimedOut',
                            timeout_at = $timeoutAt,
                            timeout_reason = 'STARTUP_ROLLBACK',
                            updated_at = $updatedAt
                        WHERE mailbox_account_id = $mailboxAccountId";
                    taskCommand.Parameters.AddWithValue("$timeoutAt", now);
                    taskCommand.Parameters.AddWithValue("$updatedAt", now);
                    taskCommand.Parameters.AddWithValue("$mailboxAccountId", candidate.MailboxAccountId);
                    await taskCommand.ExecuteNonQueryAsync();
                }

                summary.RolledBackCount++;
            }

            await transaction.CommitAsync();
            return summary;
        }
        catch (Exception ex)
        {
            await transaction.RollbackAsync();
            summary.ErrorMessage = ex.Message;
            return summary;
        }
    }

    public async Task<(string? Token, string? ErrorReason)> GetMailboxTokenByMailboxAccountIdAsync(string mailboxAccountId)
    {
        if (string.IsNullOrWhiteSpace(mailboxAccountId))
        {
            return (null, "INVALID_MAILBOX_ACCOUNT_ID");
        }

        using var connection = new MySqlConnection(_databaseService.ConnectionString);
        await connection.OpenAsync();

        var credentialSecretToken = await TryGetTokenFromCredentialSecretAsync(connection, mailboxAccountId);
        if (!string.IsNullOrWhiteSpace(credentialSecretToken.Token))
        {
            return credentialSecretToken;
        }

        if (credentialSecretToken.ErrorReason is "TOKEN_DECRYPT_REQUIRED" or "TOKEN_DECRYPT_FAILED" or "TOKEN_FORMAT_INVALID")
        {
            return credentialSecretToken;
        }

        var connectionBuilder = new MySqlConnectionStringBuilder(_databaseService.ConnectionString);
        if (string.IsNullOrWhiteSpace(connectionBuilder.Database))
        {
            return (null, "DATABASE_NAME_MISSING");
        }

        var tokenSource = await ResolveMailboxTokenSourceAsync(connection, connectionBuilder.Database);
        if (tokenSource.TableName == null || tokenSource.TokenColumn == null)
        {
            return (null, "TOKEN_TABLE_NOT_FOUND");
        }

        var orderClause = string.IsNullOrWhiteSpace(tokenSource.OrderColumn)
            ? string.Empty
            : $" ORDER BY {EscapeIdentifier(tokenSource.OrderColumn)} DESC";

        var selectSql = $@"
            SELECT {EscapeIdentifier(tokenSource.TokenColumn)}
            FROM {EscapeIdentifier(tokenSource.TableName)}
            WHERE mailbox_account_id = @mailboxAccountId{orderClause}
            LIMIT 1";

        try
        {
            using var selectCommand = new MySqlCommand(selectSql, connection);
            selectCommand.Parameters.AddWithValue("@mailboxAccountId", mailboxAccountId);
            var tokenValue = await selectCommand.ExecuteScalarAsync();
            if (tokenValue == null || tokenValue == DBNull.Value)
            {
                return (null, "TOKEN_MISSING");
            }

            return NormalizeMailboxToken(ConvertSecretValueToString(tokenValue));
        }
        catch
        {
            return (null, "TOKEN_QUERY_FAILED");
        }
    }

    public async Task<(byte[]? RefreshTokenCiphertext, string? ClientId, string? ErrorReason)> GetMailboxRefreshTokenContextAsync(string mailboxAccountId)
    {
        if (string.IsNullOrWhiteSpace(mailboxAccountId))
        {
            return (null, null, "INVALID_MAILBOX_ACCOUNT_ID");
        }

        await using (var sqliteConnection = _databaseService.CreateConnection())
        {
            await sqliteConnection.OpenAsync();
            const string sqliteSql = @"
                SELECT client_id, refresh_token
                FROM local_mailbox_account
                WHERE id = $mailboxAccountId
                LIMIT 1";
            await using var sqliteCommand = sqliteConnection.CreateCommand();
            sqliteCommand.CommandText = sqliteSql;
            sqliteCommand.Parameters.AddWithValue("$mailboxAccountId", mailboxAccountId);
            await using var sqliteReader = await sqliteCommand.ExecuteReaderAsync();
            if (await sqliteReader.ReadAsync())
            {
                var localClientId = sqliteReader["client_id"] == DBNull.Value ? null : sqliteReader["client_id"]?.ToString();
                var localRefreshToken = sqliteReader["refresh_token"] == DBNull.Value ? null : sqliteReader["refresh_token"]?.ToString();
                if (!string.IsNullOrWhiteSpace(localClientId) && !string.IsNullOrWhiteSpace(localRefreshToken))
                {
                    return (Encoding.UTF8.GetBytes(localRefreshToken.Trim()), localClientId.Trim(), null);
                }
            }
        }

        using var connection = new MySqlConnection(_databaseService.ConnectionString);
        await connection.OpenAsync();

        string? clientId = null;
        const string clientSql = @"
            SELECT client_id
            FROM mailbox_account
            WHERE id = @mailboxAccountId
            LIMIT 1";
        using (var clientCommand = new MySqlCommand(clientSql, connection))
        {
            clientCommand.Parameters.AddWithValue("@mailboxAccountId", mailboxAccountId);
            var clientResult = await clientCommand.ExecuteScalarAsync();
            if (clientResult != null && clientResult != DBNull.Value)
            {
                clientId = clientResult.ToString();
            }
        }

        if (string.IsNullOrWhiteSpace(clientId))
        {
            return (null, null, "CLIENT_ID_MISSING");
        }

        const string tokenSql = @"
            SELECT secret_ciphertext
            FROM credential_secret
            WHERE mailbox_account_id = @mailboxAccountId
              AND secret_type = 'refresh_token'
            ORDER BY updated_at DESC
            LIMIT 1";

        try
        {
            using var tokenCommand = new MySqlCommand(tokenSql, connection);
            tokenCommand.Parameters.AddWithValue("@mailboxAccountId", mailboxAccountId);
            var tokenValue = await tokenCommand.ExecuteScalarAsync();
            if (tokenValue == null || tokenValue == DBNull.Value)
            {
                return (null, clientId, "REFRESH_TOKEN_MISSING");
            }

            if (tokenValue is byte[] bytes && bytes.Length > 0)
            {
                return (bytes, clientId, null);
            }

            var text = ConvertSecretValueToString(tokenValue);
            if (string.IsNullOrWhiteSpace(text))
            {
                return (null, clientId, "REFRESH_TOKEN_MISSING");
            }

            return (Encoding.UTF8.GetBytes(text), clientId, null);
        }
        catch (MySqlException ex) when (ex.Number == 1146)
        {
            return (null, clientId, "TOKEN_TABLE_NOT_FOUND");
        }
        catch
        {
            return (null, clientId, "TOKEN_QUERY_FAILED");
        }
    }

    public async Task MarkMailboxTaskTimedOutAsync(string ownerUserId, string mailboxAccountId, string reason)
    {
        if (string.IsNullOrWhiteSpace(ownerUserId) || string.IsNullOrWhiteSpace(mailboxAccountId))
        {
            return;
        }

        var now = DateTime.UtcNow;
        await using var connection = _databaseService.CreateConnection();
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();

        const string updateTaskSql = @"
            UPDATE local_mailbox_task_status
            SET status = 'TimedOut',
                timeout_at = $timeoutAt,
                timeout_reason = $reason,
                updated_at = $updatedAt
            WHERE mailbox_account_id = $mailboxAccountId";
        await using (var taskCommand = connection.CreateCommand())
        {
            taskCommand.Transaction = (SqliteTransaction)transaction;
            taskCommand.CommandText = updateTaskSql;
            taskCommand.Parameters.AddWithValue("$mailboxAccountId", mailboxAccountId);
            taskCommand.Parameters.AddWithValue("$timeoutAt", now.ToString("O"));
            taskCommand.Parameters.AddWithValue("$reason", reason);
            taskCommand.Parameters.AddWithValue("$updatedAt", now.ToString("O"));
            await taskCommand.ExecuteNonQueryAsync();
        }

        const string markUsedSql = @"
            UPDATE local_mailbox_pick
            SET used = 1, used_at = $usedAt
            WHERE owner_user_id = $ownerUserId
              AND mailbox_account_id = $mailboxAccountId
              AND used = 0";
        await using (var pickCommand = connection.CreateCommand())
        {
            pickCommand.Transaction = (SqliteTransaction)transaction;
            pickCommand.CommandText = markUsedSql;
            pickCommand.Parameters.AddWithValue("$ownerUserId", ownerUserId);
            pickCommand.Parameters.AddWithValue("$mailboxAccountId", mailboxAccountId);
            pickCommand.Parameters.AddWithValue("$usedAt", now.ToString("O"));
            await pickCommand.ExecuteNonQueryAsync();
        }

        await transaction.CommitAsync();
        await EnqueueBackupAsync("MARK_PICK_USED", new
        {
            ownerUserId,
            mailboxAccountId,
            usedAt = now
        });
        TriggerBackupSyncInBackground();
    }

    private static void ParseImportLine(string line, out string email, out string clientId, out string refreshToken)
    {
        email = line.Trim();
        clientId = string.Empty;
        refreshToken = string.Empty;

        if (line.Contains("----"))
        {
            var parts = line.Split("----", StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 2)
            {
                email = parts[0].Trim();
                if (parts.Length >= 4)
                {
                    clientId = parts[2].Trim();
                    refreshToken = parts[3].Trim();
                }
                else
                {
                    refreshToken = parts[^1].Trim();
                }
            }
            return;
        }

        if (line.Contains(","))
        {
            var parts = line.Split(",", StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 2)
            {
                email = parts[0].Trim();
                refreshToken = parts[^1].Trim();
            }
            return;
        }

        if (line.Contains(" "))
        {
            var parts = line.Split(" ", StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 2)
            {
                email = parts[0].Trim();
                refreshToken = parts[^1].Trim();
            }
            return;
        }

        if (line.Contains("-") && line.Contains("@"))
        {
            var atIndex = line.IndexOf('@');
            var firstDelimiterIndex = atIndex >= 0 ? line.IndexOf('-', atIndex + 1) : -1;
            if (firstDelimiterIndex > atIndex)
            {
                email = line[..firstDelimiterIndex].Trim();
                var payload = line[(firstDelimiterIndex + 1)..];
                var payloadParts = payload.Split(new[] { '-' }, 3, StringSplitOptions.None);
                if (payloadParts.Length == 3)
                {
                    clientId = payloadParts[1].Trim();
                    refreshToken = payloadParts[2].Trim();
                }
            }
        }
    }

    private static DateTime? ParseUtcOrLocal(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        if (DateTimeOffset.TryParse(raw, out var dto))
        {
            return dto.UtcDateTime;
        }

        if (DateTime.TryParse(raw, out var dt))
        {
            return dt;
        }

        return null;
    }

    private static async Task<string?> GetLocalMailboxIdByEmailAsync(
        SqliteConnection connection,
        SqliteTransaction transaction,
        string ownerUserId,
        string email)
    {
        const string sql = @"
            SELECT id
            FROM local_mailbox_account
            WHERE owner_user_id = $ownerUserId
              AND LOWER(email) = $email
            LIMIT 1";
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        command.Parameters.AddWithValue("$ownerUserId", ownerUserId);
        command.Parameters.AddWithValue("$email", email);
        var value = await command.ExecuteScalarAsync();
        if (value == null || value == DBNull.Value)
        {
            return null;
        }

        return value.ToString();
    }

    private async Task EnqueueBackupAsync(string operationType, object payload)
    {
        var now = DateTime.UtcNow;
        var payloadJson = JsonSerializer.Serialize(payload);
        await using var connection = _databaseService.CreateConnection();
        await connection.OpenAsync();
        const string sql = @"
            INSERT INTO mysql_backup_queue
            (operation_type, payload_json, retry_count, status, last_error, next_retry_at, created_at, updated_at)
            VALUES
            ($operationType, $payloadJson, 0, 'Pending', NULL, NULL, $createdAt, $updatedAt)";
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.Parameters.AddWithValue("$operationType", operationType);
        command.Parameters.AddWithValue("$payloadJson", payloadJson);
        command.Parameters.AddWithValue("$createdAt", now.ToString("O"));
        command.Parameters.AddWithValue("$updatedAt", now.ToString("O"));
        await command.ExecuteNonQueryAsync();
    }

    public async Task TrySyncBackupQueueAsync()
    {
        await TriggerBackupSyncAsync();
    }

    private void TriggerBackupSyncInBackground()
    {
        _ = Task.Run(async () =>
        {
            try
            {
                await TriggerBackupSyncAsync();
            }
            catch (Exception ex)
            {
                AppendMainLog($"[MySQL备份] 后台触发异常：{ex.Message}");
            }
        });
    }

    private async Task TriggerBackupSyncAsync()
    {
        lock (_backupSyncLock)
        {
            if (_backupSyncRunning)
            {
                return;
            }

            _backupSyncRunning = true;
        }

        try
        {
            await ProcessBackupQueueAsync();
        }
        finally
        {
            lock (_backupSyncLock)
            {
                _backupSyncRunning = false;
            }
        }
    }

    private async Task ProcessBackupQueueAsync()
    {
        var items = new List<(long Id, string OperationType, string PayloadJson, int RetryCount)>();
        await using (var sqliteConnection = _databaseService.CreateConnection())
        {
            await sqliteConnection.OpenAsync();
            const string selectSql = @"
                SELECT id, operation_type, payload_json, retry_count
                FROM mysql_backup_queue
                WHERE status = 'Pending'
                  AND (next_retry_at IS NULL OR next_retry_at <= $now)
                ORDER BY created_at ASC
                LIMIT 30";
            await using var selectCommand = sqliteConnection.CreateCommand();
            selectCommand.CommandText = selectSql;
            selectCommand.Parameters.AddWithValue("$now", DateTime.UtcNow.ToString("O"));
            await using var reader = await selectCommand.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                items.Add((reader.GetInt64(0), reader.GetString(1), reader.GetString(2), reader.GetInt32(3)));
            }
        }

        if (items.Count == 0)
        {
            return;
        }

        try
        {
            using var mysqlConnection = new MySqlConnection(_databaseService.ConnectionString);
            await mysqlConnection.OpenAsync();

            foreach (var item in items)
            {
                try
                {
                    await ProcessBackupItemAsync(mysqlConnection, item.OperationType, item.PayloadJson);
                    await RemoveBackupQueueItemAsync(item.Id);
                }
                catch (Exception ex)
                {
                    await MarkBackupQueueFailedAsync(item.Id, item.RetryCount, ex.Message);
                    AppendMainLog($"[MySQL备份] 操作 {item.OperationType} 失败：{ex.Message}");
                }
            }
        }
        catch (Exception ex)
        {
            AppendMainLog($"[MySQL备份] 连接失败：{ex.Message}");
        }
    }

    private async Task ProcessBackupItemAsync(MySqlConnection mysqlConnection, string operationType, string payloadJson)
    {
        using var payloadDoc = JsonDocument.Parse(payloadJson);
        var root = payloadDoc.RootElement;
        if (operationType == "UPSERT_MAILBOX")
        {
            const string upsertMailboxSql = @"
                INSERT INTO mailbox_account (id, owner_user_id, email, client_id, is_enabled, status, sort_order, created_at, updated_at)
                VALUES (@id, @ownerUserId, @email, @clientId, @isEnabled, @status, 0, @createdAt, @updatedAt)
                ON DUPLICATE KEY UPDATE
                    owner_user_id = VALUES(owner_user_id),
                    email = VALUES(email),
                    client_id = COALESCE(NULLIF(VALUES(client_id), ''), client_id),
                    is_enabled = VALUES(is_enabled),
                    status = VALUES(status),
                    updated_at = VALUES(updated_at)";
            using (var mailboxCommand = new MySqlCommand(upsertMailboxSql, mysqlConnection))
            {
                mailboxCommand.Parameters.AddWithValue("@id", root.GetProperty("mailboxAccountId").GetString());
                mailboxCommand.Parameters.AddWithValue("@ownerUserId", root.GetProperty("ownerUserId").GetString());
                mailboxCommand.Parameters.AddWithValue("@email", root.GetProperty("email").GetString());
                mailboxCommand.Parameters.AddWithValue("@clientId", root.TryGetProperty("clientId", out var clientIdElement) && clientIdElement.ValueKind != JsonValueKind.Null ? clientIdElement.GetString() : DBNull.Value);
                mailboxCommand.Parameters.AddWithValue("@isEnabled", root.TryGetProperty("isEnabled", out var isEnabledElement) && isEnabledElement.GetBoolean());
                mailboxCommand.Parameters.AddWithValue("@status", root.GetProperty("status").GetString());
                mailboxCommand.Parameters.AddWithValue("@createdAt", root.TryGetProperty("createdAt", out var createdAtElement) && DateTime.TryParse(createdAtElement.ToString(), out var createdAt) ? createdAt : DateTime.UtcNow);
                mailboxCommand.Parameters.AddWithValue("@updatedAt", root.TryGetProperty("updatedAt", out var updatedAtElement) && DateTime.TryParse(updatedAtElement.ToString(), out var updatedAt) ? updatedAt : DateTime.UtcNow);
                await mailboxCommand.ExecuteNonQueryAsync();
            }

            if (root.TryGetProperty("refreshToken", out var refreshTokenElement) &&
                refreshTokenElement.ValueKind == JsonValueKind.String &&
                !string.IsNullOrWhiteSpace(refreshTokenElement.GetString()))
            {
                const string upsertSecretSql = @"
                    INSERT INTO credential_secret (id, mailbox_account_id, secret_type, secret_ciphertext, created_at, updated_at)
                    VALUES (@id, @mailboxAccountId, 'refresh_token', @secretCiphertext, @createdAt, @updatedAt)
                    ON DUPLICATE KEY UPDATE
                        secret_ciphertext = VALUES(secret_ciphertext),
                        updated_at = VALUES(updated_at)";
                using var secretCommand = new MySqlCommand(upsertSecretSql, mysqlConnection);
                secretCommand.Parameters.AddWithValue("@id", Guid.NewGuid().ToString());
                secretCommand.Parameters.AddWithValue("@mailboxAccountId", root.GetProperty("mailboxAccountId").GetString());
                secretCommand.Parameters.AddWithValue("@secretCiphertext", Encoding.UTF8.GetBytes(refreshTokenElement.GetString() ?? string.Empty));
                secretCommand.Parameters.AddWithValue("@createdAt", DateTime.UtcNow);
                secretCommand.Parameters.AddWithValue("@updatedAt", DateTime.UtcNow);
                await secretCommand.ExecuteNonQueryAsync();
            }

            return;
        }

        if (operationType == "INSERT_PICK")
        {
            const string insertPickSql = @"
                INSERT INTO mailbox_pick (id, owner_user_id, mailbox_account_id, picked_at, used)
                VALUES (@id, @ownerUserId, @mailboxAccountId, @pickedAt, 0)";
            using var pickCommand = new MySqlCommand(insertPickSql, mysqlConnection);
            pickCommand.Parameters.AddWithValue("@id", Guid.NewGuid().ToString());
            pickCommand.Parameters.AddWithValue("@ownerUserId", root.GetProperty("ownerUserId").GetString());
            pickCommand.Parameters.AddWithValue("@mailboxAccountId", root.GetProperty("mailboxAccountId").GetString());
            pickCommand.Parameters.AddWithValue("@pickedAt", DateTime.TryParse(root.GetProperty("pickedAt").ToString(), out var pickedAt) ? pickedAt : DateTime.UtcNow);
            await pickCommand.ExecuteNonQueryAsync();
            return;
        }

        if (operationType == "MARK_PICK_USED")
        {
            const string updatePickSql = @"
                UPDATE mailbox_pick
                SET used = 1, used_at = @usedAt
                WHERE owner_user_id = @ownerUserId
                  AND mailbox_account_id = @mailboxAccountId
                  AND used = 0";
            using var usedCommand = new MySqlCommand(updatePickSql, mysqlConnection);
            usedCommand.Parameters.AddWithValue("@ownerUserId", root.GetProperty("ownerUserId").GetString());
            usedCommand.Parameters.AddWithValue("@mailboxAccountId", root.GetProperty("mailboxAccountId").GetString());
            usedCommand.Parameters.AddWithValue("@usedAt", DateTime.TryParse(root.GetProperty("usedAt").ToString(), out var usedAt) ? usedAt : DateTime.UtcNow);
            await usedCommand.ExecuteNonQueryAsync();
            return;
        }

        if (operationType == "SAVE_CODE")
        {
            var mailboxAccountId = root.GetProperty("mailboxAccountId").GetString();
            var code = root.GetProperty("code").GetString();
            var emailReceivedAt = DateTime.TryParse(root.GetProperty("emailReceivedAt").ToString(), out var parsedReceivedAt)
                ? parsedReceivedAt
                : DateTime.UtcNow;
            var extractedAt = DateTime.TryParse(root.GetProperty("extractedAt").ToString(), out var parsedExtractedAt)
                ? parsedExtractedAt
                : DateTime.UtcNow;

            const string insertEventSql = @"
                INSERT INTO verification_code_event
                (id, mailbox_account_id, code, email_received_at, extracted_at, created_at)
                VALUES
                (@id, @mailboxAccountId, @code, @emailReceivedAt, @extractedAt, @createdAt)";
            using (var eventCommand = new MySqlCommand(insertEventSql, mysqlConnection))
            {
                eventCommand.Parameters.AddWithValue("@id", Guid.NewGuid().ToString());
                eventCommand.Parameters.AddWithValue("@mailboxAccountId", mailboxAccountId);
                eventCommand.Parameters.AddWithValue("@code", code);
                eventCommand.Parameters.AddWithValue("@emailReceivedAt", emailReceivedAt);
                eventCommand.Parameters.AddWithValue("@extractedAt", extractedAt);
                eventCommand.Parameters.AddWithValue("@createdAt", extractedAt);
                await eventCommand.ExecuteNonQueryAsync();
            }

            const string updateMailboxSql = @"
                UPDATE mailbox_account
                SET last_verification_code = @code,
                    last_verification_code_at = @at,
                    updated_at = @at
                WHERE id = @mailboxAccountId";
            using var mailboxCommand = new MySqlCommand(updateMailboxSql, mysqlConnection);
            mailboxCommand.Parameters.AddWithValue("@mailboxAccountId", mailboxAccountId);
            mailboxCommand.Parameters.AddWithValue("@code", code);
            mailboxCommand.Parameters.AddWithValue("@at", extractedAt);
            await mailboxCommand.ExecuteNonQueryAsync();
        }
    }

    private async Task RemoveBackupQueueItemAsync(long id)
    {
        await using var connection = _databaseService.CreateConnection();
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM mysql_backup_queue WHERE id = $id";
        command.Parameters.AddWithValue("$id", id);
        await command.ExecuteNonQueryAsync();
    }

    private async Task MarkBackupQueueFailedAsync(long id, int retryCount, string error)
    {
        var nextRetryCount = retryCount + 1;
        var delaySeconds = Math.Min(30 * nextRetryCount, 300);
        var nextRetryAt = DateTime.UtcNow.AddSeconds(delaySeconds);
        await using var connection = _databaseService.CreateConnection();
        await connection.OpenAsync();
        const string sql = @"
            UPDATE mysql_backup_queue
            SET retry_count = $retryCount,
                last_error = $lastError,
                next_retry_at = $nextRetryAt,
                updated_at = $updatedAt,
                status = 'Pending'
            WHERE id = $id";
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.Parameters.AddWithValue("$id", id);
        command.Parameters.AddWithValue("$retryCount", nextRetryCount);
        command.Parameters.AddWithValue("$lastError", error);
        command.Parameters.AddWithValue("$nextRetryAt", nextRetryAt.ToString("O"));
        command.Parameters.AddWithValue("$updatedAt", DateTime.UtcNow.ToString("O"));
        await command.ExecuteNonQueryAsync();
    }

    private static void AppendMainLog(string message)
    {
        var vm = AppSession.Instance.MainViewModel;
        if (vm == null)
        {
            return;
        }

        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher == null || dispatcher.CheckAccess())
        {
            vm.Log(message);
            return;
        }

        dispatcher.Invoke(() => vm.Log(message));
    }

    private static async Task<(string? Token, string? ErrorReason)> TryGetTokenFromCredentialSecretAsync(
        MySqlConnection connection,
        string mailboxAccountId)
    {
        const string sql = @"
            SELECT secret_ciphertext
            FROM credential_secret
            WHERE mailbox_account_id = @mailboxAccountId
              AND secret_type IN ('access_token', 'token', 'oauth_token', 'refresh_token')
            ORDER BY
              CASE secret_type
                WHEN 'access_token' THEN 0
                WHEN 'token' THEN 1
                WHEN 'oauth_token' THEN 2
                WHEN 'refresh_token' THEN 3
                ELSE 9
              END,
              updated_at DESC
            LIMIT 1";

        try
        {
            using var command = new MySqlCommand(sql, connection);
            command.Parameters.AddWithValue("@mailboxAccountId", mailboxAccountId);
            var tokenValue = await command.ExecuteScalarAsync();
            if (tokenValue == null || tokenValue == DBNull.Value)
            {
                return (null, "TOKEN_MISSING");
            }

            return NormalizeMailboxToken(tokenValue.ToString());
        }
        catch (MySqlException ex) when (ex.Number == 1146)
        {
            return (null, "TOKEN_TABLE_NOT_FOUND");
        }
        catch
        {
            return (null, "TOKEN_QUERY_FAILED");
        }
    }

    private static async Task<string?> ResolveOwnerUserIdAsync(MySqlConnection connection, MySqlTransaction transaction)
    {
        const string sqlActive = @"
            SELECT id
            FROM app_user
            WHERE status IN ('Active', 'active', '1')
            ORDER BY created_at ASC
            LIMIT 1";

        using (var activeCommand = new MySqlCommand(sqlActive, connection, transaction))
        {
            var activeId = await activeCommand.ExecuteScalarAsync();
            if (activeId != null && activeId != DBNull.Value)
            {
                return activeId.ToString();
            }
        }

        const string sqlAny = @"
            SELECT id
            FROM app_user
            ORDER BY created_at ASC
            LIMIT 1";

        using var anyCommand = new MySqlCommand(sqlAny, connection, transaction);
        var anyId = await anyCommand.ExecuteScalarAsync();
        if (anyId != null && anyId != DBNull.Value)
        {
            return anyId.ToString();
        }

        return null;
    }

    private static string? GetCurrentSessionUserId()
    {
        var auth = AppSession.Instance.Shared.LoadAuthInfo();
        var userId = auth?.User?.Id;
        return string.IsNullOrWhiteSpace(userId) ? null : userId;
    }

    private static async Task<(string? TableName, string? TokenColumn, string? OrderColumn)> ResolveMailboxTokenSourceAsync(
        MySqlConnection connection,
        string databaseName)
    {
        const string sql = @"
            SELECT table_name, column_name
            FROM information_schema.columns
            WHERE table_schema = @databaseName
              AND table_name IN (
                  SELECT table_name
                  FROM information_schema.columns
                  WHERE table_schema = @databaseName
                    AND column_name = 'mailbox_account_id'
              )";

        var columnsByTable = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        using var command = new MySqlCommand(sql, connection);
        command.Parameters.AddWithValue("@databaseName", databaseName);
        using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            var tableName = reader["table_name"]?.ToString();
            var columnName = reader["column_name"]?.ToString();
            if (string.IsNullOrWhiteSpace(tableName) || string.IsNullOrWhiteSpace(columnName))
            {
                continue;
            }

            if (!columnsByTable.TryGetValue(tableName, out var columns))
            {
                columns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                columnsByTable[tableName] = columns;
            }

            columns.Add(columnName);
        }

        if (columnsByTable.Count == 0)
        {
            return (null, null, null);
        }

        var preferredTables = new[]
        {
            "mailbox_token",
            "mailbox_account_token",
            "mailbox_oauth_token",
            "mailbox_access_token",
            "mailbox_auth_token"
        };

        var preferredTokenColumns = new[]
        {
            "access_token",
            "token",
            "oauth_token",
            "mailbox_token",
            "token_value",
            "encrypted_token",
            "token_encrypted"
        };

        var preferredOrderColumns = new[]
        {
            "updated_at",
            "refreshed_at",
            "created_at",
            "id"
        };

        var orderedTables = columnsByTable.Keys
            .OrderBy(table =>
            {
                var index = Array.FindIndex(preferredTables, x => string.Equals(x, table, StringComparison.OrdinalIgnoreCase));
                return index >= 0 ? index : int.MaxValue;
            })
            .ThenBy(table => table, StringComparer.OrdinalIgnoreCase)
            .ToList();

        foreach (var tableName in orderedTables)
        {
            var columns = columnsByTable[tableName];
            var tokenColumn = preferredTokenColumns.FirstOrDefault(columns.Contains);
            if (string.IsNullOrWhiteSpace(tokenColumn))
            {
                continue;
            }

            var orderColumn = preferredOrderColumns.FirstOrDefault(columns.Contains);
            return (tableName, tokenColumn, orderColumn);
        }

        return (null, null, null);
    }

    private static (string? Token, string? ErrorReason) NormalizeMailboxToken(string? rawToken)
    {
        if (string.IsNullOrWhiteSpace(rawToken))
        {
            return (null, "TOKEN_MISSING");
        }

        var token = StripBearerPrefix(rawToken.Trim());
        if (token.StartsWith("CfDJ", StringComparison.OrdinalIgnoreCase))
        {
            return (null, "TOKEN_DECRYPT_REQUIRED");
        }

        if (token.StartsWith("enc:", StringComparison.OrdinalIgnoreCase))
        {
            token = DecodeEncodedToken(token[4..]);
            if (token == null)
            {
                return (null, "TOKEN_DECRYPT_FAILED");
            }
        }
        else if (token.StartsWith("base64:", StringComparison.OrdinalIgnoreCase))
        {
            token = DecodeEncodedToken(token[7..]);
            if (token == null)
            {
                return (null, "TOKEN_DECRYPT_FAILED");
            }
        }

        token = StripBearerPrefix(token);
        if (!IsValidTokenFormat(token))
        {
            return (null, "TOKEN_FORMAT_INVALID");
        }

        return (token, null);
    }

    private static string? DecodeEncodedToken(string tokenBody)
    {
        if (string.IsNullOrWhiteSpace(tokenBody))
        {
            return null;
        }

        try
        {
            var bytes = Convert.FromBase64String(tokenBody.Trim());
            return Encoding.UTF8.GetString(bytes).Trim();
        }
        catch
        {
            return null;
        }
    }

    private static string StripBearerPrefix(string value)
    {
        const string bearerPrefix = "Bearer ";
        return value.StartsWith(bearerPrefix, StringComparison.OrdinalIgnoreCase)
            ? value[bearerPrefix.Length..].Trim()
            : value;
    }

    private static bool IsValidTokenFormat(string token)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            return false;
        }

        if (token.Length < 20)
        {
            return false;
        }

        return !token.Any(char.IsWhiteSpace);
    }

    private static string EscapeIdentifier(string identifier)
    {
        return $"`{identifier.Replace("`", "``")}`";
    }

    private static string? ConvertSecretValueToString(object? value)
    {
        if (value == null || value == DBNull.Value)
        {
            return null;
        }

        if (value is byte[] bytes)
        {
            return Encoding.UTF8.GetString(bytes);
        }

        return value.ToString();
    }

    private static async Task EnsureStartupRollbackTableAsync(MySqlConnection connection, MySqlTransaction transaction)
    {
        const string sql = @"
            CREATE TABLE IF NOT EXISTS mailbox_startup_rollback (
                mailbox_account_id VARCHAR(64) NOT NULL PRIMARY KEY,
                rollback_count INT NOT NULL DEFAULT 0,
                created_at DATETIME NOT NULL,
                updated_at DATETIME NOT NULL
            ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4";

        using var command = new MySqlCommand(sql, connection, transaction);
        await command.ExecuteNonQueryAsync();
    }

    private static async Task MarkMailboxPickUsedByIdAsync(
        MySqlConnection connection,
        MySqlTransaction transaction,
        string pickId,
        DateTime usedAt)
    {
        const string sql = @"
            UPDATE mailbox_pick
            SET used = 1, used_at = @usedAt
            WHERE id = @pickId
              AND used = 0";

        using var command = new MySqlCommand(sql, connection, transaction);
        command.Parameters.AddWithValue("@pickId", pickId);
        command.Parameters.AddWithValue("@usedAt", usedAt);
        await command.ExecuteNonQueryAsync();
    }

    private static async Task<int> IncreaseStartupRollbackCountAsync(
        MySqlConnection connection,
        MySqlTransaction transaction,
        string mailboxAccountId,
        DateTime updatedAt)
    {
        const string upsertSql = @"
            INSERT INTO mailbox_startup_rollback (mailbox_account_id, rollback_count, created_at, updated_at)
            VALUES (@mailboxAccountId, 1, @updatedAt, @updatedAt)
            ON DUPLICATE KEY UPDATE
                rollback_count = rollback_count + 1,
                updated_at = VALUES(updated_at)";

        using (var upsertCommand = new MySqlCommand(upsertSql, connection, transaction))
        {
            upsertCommand.Parameters.AddWithValue("@mailboxAccountId", mailboxAccountId);
            upsertCommand.Parameters.AddWithValue("@updatedAt", updatedAt);
            await upsertCommand.ExecuteNonQueryAsync();
        }

        const string selectSql = @"
            SELECT rollback_count
            FROM mailbox_startup_rollback
            WHERE mailbox_account_id = @mailboxAccountId
            LIMIT 1";

        using var selectCommand = new MySqlCommand(selectSql, connection, transaction);
        selectCommand.Parameters.AddWithValue("@mailboxAccountId", mailboxAccountId);
        var result = await selectCommand.ExecuteScalarAsync();
        if (result == null || result == DBNull.Value)
        {
            return 0;
        }

        return Convert.ToInt32(result);
    }

    private static async Task<bool> InvalidateMailboxAsync(
        MySqlConnection connection,
        MySqlTransaction transaction,
        string mailboxAccountId,
        DateTime updatedAt)
    {
        const string sql = @"
            UPDATE mailbox_account
            SET status = 'Invalid',
                is_enabled = 0,
                updated_at = @updatedAt
            WHERE id = @mailboxAccountId
              AND is_enabled = 1
              AND status = 'Ok'";

        using var command = new MySqlCommand(sql, connection, transaction);
        command.Parameters.AddWithValue("@mailboxAccountId", mailboxAccountId);
        command.Parameters.AddWithValue("@updatedAt", updatedAt);
        var affectedRows = await command.ExecuteNonQueryAsync();
        return affectedRows > 0;
    }

    public sealed class StartupRollbackSummary
    {
        public int CandidateCount { get; set; }

        public int RolledBackCount { get; set; }

        public int InvalidatedCount { get; set; }

        public List<string> InvalidatedEmails { get; } = new List<string>();

        public string? ErrorMessage { get; set; }
    }

    private sealed class StartupRollbackCandidate
    {
        public string PickId { get; set; } = string.Empty;

        public string OwnerUserId { get; set; } = string.Empty;

        public string MailboxAccountId { get; set; } = string.Empty;

        public string Email { get; set; } = string.Empty;
    }

    public sealed class AcquireMailboxResult
    {
        public OutlookAccount? Account { get; set; }

        public List<AcquireSkippedMailboxInfo> SkippedCandidates { get; } = new List<AcquireSkippedMailboxInfo>();
    }

    public sealed class AcquireBenchmarkResult
    {
        public BenchmarkPoolItem? Item { get; set; }
    }

    public sealed class AcquireSkippedMailboxInfo
    {
        public string MailboxAccountId { get; set; } = string.Empty;

        public string OwnerUserId { get; set; } = string.Empty;

        public string Email { get; set; } = string.Empty;

        public string InvalidReason { get; set; } = string.Empty;

        public string? DatabaseError { get; set; }
    }

    public sealed class BenchmarkPoolItem
    {
        public string Id { get; set; } = string.Empty;

        public string Value { get; set; } = string.Empty;

        public DateTime UsedAt { get; set; }
    }

    public sealed class BenchmarkListItem
    {
        public string BenchmarkValue { get; set; } = string.Empty;

        public string Status { get; set; } = string.Empty;
    }
}
