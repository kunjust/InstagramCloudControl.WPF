using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;

namespace InstagramCloudControl.WPF.Services;

public class Api2SqliteService
{
    private const string GlobalConfigScope = "__global__";
    private readonly DatabaseService _databaseService;
    private readonly JsonSerializerOptions _jsonOptions = new()
    {
        WriteIndented = false
    };

    public Api2SqliteService(DatabaseService databaseService)
    {
        _databaseService = databaseService;
        EnsureSchema();
    }

    public sealed class Api2ConfigRecord
    {
        public string InstanceId { get; set; } = string.Empty;
        public string TargetLang { get; set; } = "zh";
        public int MaxReels { get; set; } = 10;
        public int MaxFollowsPerReel { get; set; } = 2;
        public int FollowersLimit { get; set; } = 10;
        public int MaxLoops { get; set; } = -1;
        public int DailyFollowLimit { get; set; } = 50;
        public int MinWaitBetweenActions { get; set; } = 3000;
        public int MaxWaitBetweenActions { get; set; } = 8000;
        public int UiTimeout { get; set; } = 5000;
        public int UiLongTimeout { get; set; } = 10000;
        public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    }

    public sealed class Api2TaskIdItem
    {
        public long Id { get; set; }
        public string Username { get; set; } = string.Empty;
        public double SampleRate { get; set; } = 1.0;
        public int MaxScrolls { get; set; } = 20;
        public string Status { get; set; } = "Pending";
        public string AssignedInstanceId { get; set; } = string.Empty;
        public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
        public DateTimeOffset? UpdatedAt { get; set; }
        public string StatusDisplay => TranslateTaskStatus(Status);
    }

    public sealed class Api2DispatchTaskIdItem
    {
        public string Username { get; set; } = string.Empty;
        public double SampleRate { get; set; }
        public int MaxScrolls { get; set; }
    }

    public sealed class Api2LexiconRecord
    {
        public string Lang { get; set; } = "zh";
        public List<string> Keywords { get; set; } = new();
        public List<string> Stopwords { get; set; } = new();
        public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    }

    public sealed class Api2ResultReportRecord
    {
        public string InstanceId { get; set; } = string.Empty;
        public string TargetId { get; set; } = string.Empty;
        public bool Success { get; set; }
        public string Message { get; set; } = string.Empty;
        public long Timestamp { get; set; }
    }

    public sealed class Api2HeartbeatRecord
    {
        public string InstanceId { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
        public long Timestamp { get; set; }
    }

    public sealed class Api2ResultLogItem
    {
        public long Id { get; set; }
        public string InstanceId { get; set; } = string.Empty;
        public string TargetId { get; set; } = string.Empty;
        public bool Success { get; set; }
        public string Message { get; set; } = string.Empty;
        public long Timestamp { get; set; }
        public DateTimeOffset CreatedAt { get; set; }
        public string SuccessDisplay => Success ? "成功" : "失败";
    }

    public sealed class Api2HeartbeatLogItem
    {
        public long Id { get; set; }
        public string InstanceId { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
        public long Timestamp { get; set; }
        public DateTimeOffset CreatedAt { get; set; }
        public string StatusDisplay => TranslateRuntimeStatus(Status);
    }

    public sealed class Api2InstanceStatusItem
    {
        public string InstanceId { get; set; } = string.Empty;
        public string LastStatus { get; set; } = string.Empty;
        public long LastTimestamp { get; set; }
        public DateTimeOffset LastSeenAt { get; set; }
        public DateTimeOffset UpdatedAt { get; set; }
        public string LastStatusDisplay => TranslateRuntimeStatus(LastStatus);
    }

    public sealed class Api2TaskStatusOption
    {
        public string Value { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
    }

    private void EnsureSchema()
    {
        _databaseService.ExecuteNonQuery(@"
            CREATE TABLE IF NOT EXISTS api2_config (
                instance_id TEXT PRIMARY KEY,
                target_lang TEXT NOT NULL,
                max_reels INTEGER NOT NULL,
                max_follows_per_reel INTEGER NOT NULL,
                followers_limit INTEGER NOT NULL,
                max_loops INTEGER NOT NULL,
                daily_follow_limit INTEGER NOT NULL,
                min_wait_between_actions INTEGER NOT NULL,
                max_wait_between_actions INTEGER NOT NULL,
                ui_timeout INTEGER NOT NULL,
                ui_long_timeout INTEGER NOT NULL,
                updated_at TEXT NOT NULL
            )");

        _databaseService.ExecuteNonQuery(@"
            CREATE TABLE IF NOT EXISTS api2_task_id_pool (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                username TEXT NOT NULL UNIQUE,
                sample_rate REAL NOT NULL DEFAULT 1.0,
                max_scrolls INTEGER NOT NULL DEFAULT 20,
                status TEXT NOT NULL DEFAULT 'Pending',
                assigned_instance_id TEXT,
                assigned_at TEXT,
                created_at TEXT NOT NULL,
                updated_at TEXT NOT NULL
            )");
        _databaseService.ExecuteNonQuery("CREATE INDEX IF NOT EXISTS idx_api2_task_id_pool_status_created ON api2_task_id_pool(status, created_at, id)");

        _databaseService.ExecuteNonQuery(@"
            CREATE TABLE IF NOT EXISTS api2_lexicon (
                lang TEXT PRIMARY KEY,
                keywords_json TEXT NOT NULL,
                stopwords_json TEXT NOT NULL,
                updated_at TEXT NOT NULL
            )");

        _databaseService.ExecuteNonQuery(@"
            CREATE TABLE IF NOT EXISTS api2_report_result (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                instance_id TEXT NOT NULL,
                target_id TEXT NOT NULL,
                success INTEGER NOT NULL,
                message TEXT,
                timestamp_ms INTEGER NOT NULL,
                created_at TEXT NOT NULL
            )");
        _databaseService.ExecuteNonQuery("CREATE INDEX IF NOT EXISTS idx_api2_report_result_instance_time ON api2_report_result(instance_id, timestamp_ms DESC)");

        _databaseService.ExecuteNonQuery(@"
            CREATE TABLE IF NOT EXISTS api2_report_heartbeat (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                instance_id TEXT NOT NULL,
                status TEXT NOT NULL,
                timestamp_ms INTEGER NOT NULL,
                created_at TEXT NOT NULL
            )");
        _databaseService.ExecuteNonQuery("CREATE INDEX IF NOT EXISTS idx_api2_report_heartbeat_instance_time ON api2_report_heartbeat(instance_id, timestamp_ms DESC)");

        _databaseService.ExecuteNonQuery(@"
            CREATE TABLE IF NOT EXISTS api2_instance_status (
                instance_id TEXT PRIMARY KEY,
                last_status TEXT NOT NULL,
                last_timestamp_ms INTEGER NOT NULL,
                last_seen_at TEXT NOT NULL,
                updated_at TEXT NOT NULL
            )");

        var now = DateTimeOffset.UtcNow.ToString("O");
        _databaseService.ExecuteNonQuery(@"
            INSERT OR IGNORE INTO api2_config (
                instance_id, target_lang, max_reels, max_follows_per_reel, followers_limit,
                max_loops, daily_follow_limit, min_wait_between_actions, max_wait_between_actions,
                ui_timeout, ui_long_timeout, updated_at
            ) VALUES (
                @instance_id, @target_lang, @max_reels, @max_follows_per_reel, @followers_limit,
                @max_loops, @daily_follow_limit, @min_wait_between_actions, @max_wait_between_actions,
                @ui_timeout, @ui_long_timeout, @updated_at
            )",
            new SqliteParameter("@instance_id", GlobalConfigScope),
            new SqliteParameter("@target_lang", "zh"),
            new SqliteParameter("@max_reels", 10),
            new SqliteParameter("@max_follows_per_reel", 2),
            new SqliteParameter("@followers_limit", 10),
            new SqliteParameter("@max_loops", -1),
            new SqliteParameter("@daily_follow_limit", 50),
            new SqliteParameter("@min_wait_between_actions", 3000),
            new SqliteParameter("@max_wait_between_actions", 8000),
            new SqliteParameter("@ui_timeout", 5000),
            new SqliteParameter("@ui_long_timeout", 10000),
            new SqliteParameter("@updated_at", now));
    }

    public static string TranslateTaskStatus(string? status)
    {
        return status switch
        {
            "Pending" => "待分配",
            "Issued" => "已下发",
            "Done" => "已完成",
            "Disabled" => "已禁用",
            _ => string.IsNullOrWhiteSpace(status) ? "未知" : status
        };
    }

    public static string TranslateRuntimeStatus(string? status)
    {
        return status switch
        {
            "running" => "运行中",
            "idle" => "空闲",
            "error" => "异常",
            _ => string.IsNullOrWhiteSpace(status) ? "未知" : status
        };
    }

    public async Task<Api2ConfigRecord> GetConfigAsync(string instanceId)
    {
        var normalized = NormalizeInstanceId(instanceId);
        using var connection = _databaseService.CreateConnection();
        await connection.OpenAsync();

        var instanceRecord = await GetConfigByScopeAsync(connection, normalized);
        if (instanceRecord != null)
        {
            return instanceRecord;
        }

        var globalRecord = await GetConfigByScopeAsync(connection, GlobalConfigScope);
        return globalRecord ?? new Api2ConfigRecord();
    }

    public async Task<Api2ConfigRecord> GetConfigForEditAsync(string? instanceId)
    {
        var normalized = NormalizeInstanceId(instanceId);
        using var connection = _databaseService.CreateConnection();
        await connection.OpenAsync();

        var record = await GetConfigByScopeAsync(connection, normalized);
        if (record != null)
        {
            record.InstanceId = DenormalizeInstanceId(record.InstanceId);
            return record;
        }

        var baseRecord = await GetConfigByScopeAsync(connection, GlobalConfigScope) ?? new Api2ConfigRecord();
        baseRecord.InstanceId = DenormalizeInstanceId(normalized);
        return baseRecord;
    }

    public async Task SaveConfigAsync(string? instanceId, Api2ConfigRecord config)
    {
        var normalized = NormalizeInstanceId(instanceId);
        var now = DateTimeOffset.UtcNow.ToString("O");
        using var connection = _databaseService.CreateConnection();
        await connection.OpenAsync();

        using var command = connection.CreateCommand();
        command.CommandText = @"
            INSERT INTO api2_config (
                instance_id, target_lang, max_reels, max_follows_per_reel, followers_limit,
                max_loops, daily_follow_limit, min_wait_between_actions, max_wait_between_actions,
                ui_timeout, ui_long_timeout, updated_at
            ) VALUES (
                @instance_id, @target_lang, @max_reels, @max_follows_per_reel, @followers_limit,
                @max_loops, @daily_follow_limit, @min_wait_between_actions, @max_wait_between_actions,
                @ui_timeout, @ui_long_timeout, @updated_at
            )
            ON CONFLICT(instance_id) DO UPDATE SET
                target_lang = excluded.target_lang,
                max_reels = excluded.max_reels,
                max_follows_per_reel = excluded.max_follows_per_reel,
                followers_limit = excluded.followers_limit,
                max_loops = excluded.max_loops,
                daily_follow_limit = excluded.daily_follow_limit,
                min_wait_between_actions = excluded.min_wait_between_actions,
                max_wait_between_actions = excluded.max_wait_between_actions,
                ui_timeout = excluded.ui_timeout,
                ui_long_timeout = excluded.ui_long_timeout,
                updated_at = excluded.updated_at";
        command.Parameters.AddWithValue("@instance_id", normalized);
        command.Parameters.AddWithValue("@target_lang", NullIfEmpty(config.TargetLang) ?? "zh");
        command.Parameters.AddWithValue("@max_reels", config.MaxReels);
        command.Parameters.AddWithValue("@max_follows_per_reel", config.MaxFollowsPerReel);
        command.Parameters.AddWithValue("@followers_limit", config.FollowersLimit);
        command.Parameters.AddWithValue("@max_loops", config.MaxLoops);
        command.Parameters.AddWithValue("@daily_follow_limit", config.DailyFollowLimit);
        command.Parameters.AddWithValue("@min_wait_between_actions", config.MinWaitBetweenActions);
        command.Parameters.AddWithValue("@max_wait_between_actions", config.MaxWaitBetweenActions);
        command.Parameters.AddWithValue("@ui_timeout", config.UiTimeout);
        command.Parameters.AddWithValue("@ui_long_timeout", config.UiLongTimeout);
        command.Parameters.AddWithValue("@updated_at", now);
        await command.ExecuteNonQueryAsync();
    }

    public async Task<List<Api2DispatchTaskIdItem>> AcquireTaskIdsAsync(string instanceId, int limit)
    {
        var normalizedInstanceId = NullIfEmpty(instanceId) ?? "unknown";
        var safeLimit = Math.Clamp(limit, 1, 100);
        var now = DateTimeOffset.UtcNow.ToString("O");
        using var connection = _databaseService.CreateConnection();
        await connection.OpenAsync();
        using var transaction = connection.BeginTransaction();

        var items = new List<Api2TaskIdItem>();
        using (var selectCommand = connection.CreateCommand())
        {
            selectCommand.Transaction = transaction;
            selectCommand.CommandText = @"
                SELECT id, username, sample_rate, max_scrolls, status, assigned_instance_id, created_at, updated_at
                FROM api2_task_id_pool
                WHERE status = 'Pending'
                ORDER BY created_at ASC, id ASC
                LIMIT @limit";
            selectCommand.Parameters.AddWithValue("@limit", safeLimit);

            using var reader = await selectCommand.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                items.Add(new Api2TaskIdItem
                {
                    Id = reader.GetInt64(0),
                    Username = reader.GetString(1),
                    SampleRate = reader.GetDouble(2),
                    MaxScrolls = reader.GetInt32(3),
                    Status = reader.GetString(4),
                    AssignedInstanceId = reader.IsDBNull(5) ? string.Empty : reader.GetString(5),
                    CreatedAt = ParseDateTimeOffset(reader.IsDBNull(6) ? null : reader.GetString(6)) ?? DateTimeOffset.UtcNow,
                    UpdatedAt = ParseDateTimeOffset(reader.IsDBNull(7) ? null : reader.GetString(7))
                });
            }
        }

        foreach (var item in items)
        {
            using var updateCommand = connection.CreateCommand();
            updateCommand.Transaction = transaction;
            updateCommand.CommandText = @"
                UPDATE api2_task_id_pool
                SET status = 'Issued',
                    assigned_instance_id = @assigned_instance_id,
                    assigned_at = @assigned_at,
                    updated_at = @updated_at
                WHERE id = @id";
            updateCommand.Parameters.AddWithValue("@assigned_instance_id", normalizedInstanceId);
            updateCommand.Parameters.AddWithValue("@assigned_at", now);
            updateCommand.Parameters.AddWithValue("@updated_at", now);
            updateCommand.Parameters.AddWithValue("@id", item.Id);
            await updateCommand.ExecuteNonQueryAsync();
        }

        transaction.Commit();
        return items.Select(item => new Api2DispatchTaskIdItem
        {
            Username = item.Username,
            SampleRate = item.SampleRate,
            MaxScrolls = item.MaxScrolls
        }).ToList();
    }

    public async Task<List<Api2TaskIdItem>> GetTaskIdsAsync(int limit)
    {
        var safeLimit = Math.Clamp(limit, 1, 1000);
        var items = new List<Api2TaskIdItem>();
        using var connection = _databaseService.CreateConnection();
        await connection.OpenAsync();
        using var command = connection.CreateCommand();
        command.CommandText = @"
            SELECT id, username, sample_rate, max_scrolls, status, assigned_instance_id, created_at, updated_at
            FROM api2_task_id_pool
            ORDER BY created_at DESC, id DESC
            LIMIT @limit";
        command.Parameters.AddWithValue("@limit", safeLimit);

        using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            items.Add(new Api2TaskIdItem
            {
                Id = reader.GetInt64(0),
                Username = reader.GetString(1),
                SampleRate = reader.GetDouble(2),
                MaxScrolls = reader.GetInt32(3),
                Status = reader.GetString(4),
                AssignedInstanceId = reader.IsDBNull(5) ? string.Empty : reader.GetString(5),
                CreatedAt = ParseDateTimeOffset(reader.IsDBNull(6) ? null : reader.GetString(6)) ?? DateTimeOffset.UtcNow,
                UpdatedAt = ParseDateTimeOffset(reader.IsDBNull(7) ? null : reader.GetString(7))
            });
        }

        return items;
    }

    public async Task<int> ImportTaskIdsAsync(string rawText)
    {
        if (string.IsNullOrWhiteSpace(rawText))
        {
            return 0;
        }

        var now = DateTimeOffset.UtcNow.ToString("O");
        var inserted = 0;
        using var connection = _databaseService.CreateConnection();
        await connection.OpenAsync();
        using var transaction = connection.BeginTransaction();

        foreach (var line in rawText.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var trimmed = line.Trim();
            if (string.IsNullOrWhiteSpace(trimmed))
            {
                continue;
            }

            var parts = trimmed.Split(new[] { ',', '\t', '|' }, StringSplitOptions.None)
                .Select(part => part.Trim())
                .ToArray();
            if (parts.Length == 0 || string.IsNullOrWhiteSpace(parts[0]))
            {
                continue;
            }

            var username = parts[0];
            var sampleRate = TryParseDouble(parts.ElementAtOrDefault(1), 1.0);
            var maxScrolls = TryParseInt(parts.ElementAtOrDefault(2), 20);

            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = @"
                INSERT OR IGNORE INTO api2_task_id_pool
                (username, sample_rate, max_scrolls, status, created_at, updated_at)
                VALUES (@username, @sample_rate, @max_scrolls, 'Pending', @created_at, @updated_at)";
            command.Parameters.AddWithValue("@username", username);
            command.Parameters.AddWithValue("@sample_rate", sampleRate);
            command.Parameters.AddWithValue("@max_scrolls", maxScrolls);
            command.Parameters.AddWithValue("@created_at", now);
            command.Parameters.AddWithValue("@updated_at", now);
            inserted += await command.ExecuteNonQueryAsync();
        }

        transaction.Commit();
        return inserted;
    }

    public async Task<bool> UpdateTaskIdStatusAsync(long id, string status)
    {
        var safeStatus = NormalizeTaskStatus(status);
        var now = DateTimeOffset.UtcNow.ToString("O");
        using var connection = _databaseService.CreateConnection();
        await connection.OpenAsync();
        using var command = connection.CreateCommand();
        command.CommandText = @"
            UPDATE api2_task_id_pool
            SET status = @status,
                updated_at = @updated_at
            WHERE id = @id";
        command.Parameters.AddWithValue("@status", safeStatus);
        command.Parameters.AddWithValue("@updated_at", now);
        command.Parameters.AddWithValue("@id", id);
        var rows = await command.ExecuteNonQueryAsync();
        return rows > 0;
    }

    public async Task<Api2LexiconRecord> GetLexiconAsync(string lang)
    {
        var normalizedLang = NormalizeLang(lang);
        using var connection = _databaseService.CreateConnection();
        await connection.OpenAsync();
        using var command = connection.CreateCommand();
        command.CommandText = @"
            SELECT lang, keywords_json, stopwords_json, updated_at
            FROM api2_lexicon
            WHERE lang = @lang
            LIMIT 1";
        command.Parameters.AddWithValue("@lang", normalizedLang);
        using var reader = await command.ExecuteReaderAsync();
        if (await reader.ReadAsync())
        {
            return new Api2LexiconRecord
            {
                Lang = reader.GetString(0),
                Keywords = DeserializeStringList(reader.GetString(1)),
                Stopwords = DeserializeStringList(reader.GetString(2)),
                UpdatedAt = ParseDateTimeOffset(reader.GetString(3)) ?? DateTimeOffset.UtcNow
            };
        }

        return new Api2LexiconRecord
        {
            Lang = normalizedLang,
            Keywords = new List<string>(),
            Stopwords = new List<string>(),
            UpdatedAt = DateTimeOffset.UtcNow
        };
    }

    public async Task SaveLexiconAsync(Api2LexiconRecord lexicon)
    {
        var lang = NormalizeLang(lexicon.Lang);
        var now = DateTimeOffset.UtcNow.ToString("O");
        using var connection = _databaseService.CreateConnection();
        await connection.OpenAsync();
        using var command = connection.CreateCommand();
        command.CommandText = @"
            INSERT INTO api2_lexicon (lang, keywords_json, stopwords_json, updated_at)
            VALUES (@lang, @keywords_json, @stopwords_json, @updated_at)
            ON CONFLICT(lang) DO UPDATE SET
                keywords_json = excluded.keywords_json,
                stopwords_json = excluded.stopwords_json,
                updated_at = excluded.updated_at";
        command.Parameters.AddWithValue("@lang", lang);
        command.Parameters.AddWithValue("@keywords_json", JsonSerializer.Serialize(lexicon.Keywords, _jsonOptions));
        command.Parameters.AddWithValue("@stopwords_json", JsonSerializer.Serialize(lexicon.Stopwords, _jsonOptions));
        command.Parameters.AddWithValue("@updated_at", now);
        await command.ExecuteNonQueryAsync();
    }

    public async Task SaveResultReportAsync(Api2ResultReportRecord payload)
    {
        var now = DateTimeOffset.UtcNow.ToString("O");
        using var connection = _databaseService.CreateConnection();
        await connection.OpenAsync();
        using var command = connection.CreateCommand();
        command.CommandText = @"
            INSERT INTO api2_report_result (instance_id, target_id, success, message, timestamp_ms, created_at)
            VALUES (@instance_id, @target_id, @success, @message, @timestamp_ms, @created_at)";
        command.Parameters.AddWithValue("@instance_id", NullIfEmpty(payload.InstanceId) ?? "unknown");
        command.Parameters.AddWithValue("@target_id", NullIfEmpty(payload.TargetId) ?? string.Empty);
        command.Parameters.AddWithValue("@success", payload.Success ? 1 : 0);
        command.Parameters.AddWithValue("@message", NullIfEmpty(payload.Message) ?? string.Empty);
        command.Parameters.AddWithValue("@timestamp_ms", payload.Timestamp);
        command.Parameters.AddWithValue("@created_at", now);
        await command.ExecuteNonQueryAsync();
    }

    public async Task SaveHeartbeatAsync(Api2HeartbeatRecord payload)
    {
        var now = DateTimeOffset.UtcNow.ToString("O");
        var instanceId = NullIfEmpty(payload.InstanceId) ?? "unknown";
        using var connection = _databaseService.CreateConnection();
        await connection.OpenAsync();
        using var transaction = connection.BeginTransaction();

        using (var command = connection.CreateCommand())
        {
            command.Transaction = transaction;
            command.CommandText = @"
                INSERT INTO api2_report_heartbeat (instance_id, status, timestamp_ms, created_at)
                VALUES (@instance_id, @status, @timestamp_ms, @created_at)";
            command.Parameters.AddWithValue("@instance_id", instanceId);
            command.Parameters.AddWithValue("@status", NullIfEmpty(payload.Status) ?? "unknown");
            command.Parameters.AddWithValue("@timestamp_ms", payload.Timestamp);
            command.Parameters.AddWithValue("@created_at", now);
            await command.ExecuteNonQueryAsync();
        }

        using (var upsert = connection.CreateCommand())
        {
            upsert.Transaction = transaction;
            upsert.CommandText = @"
                INSERT INTO api2_instance_status (instance_id, last_status, last_timestamp_ms, last_seen_at, updated_at)
                VALUES (@instance_id, @last_status, @last_timestamp_ms, @last_seen_at, @updated_at)
                ON CONFLICT(instance_id) DO UPDATE SET
                    last_status = excluded.last_status,
                    last_timestamp_ms = excluded.last_timestamp_ms,
                    last_seen_at = excluded.last_seen_at,
                    updated_at = excluded.updated_at";
            upsert.Parameters.AddWithValue("@instance_id", instanceId);
            upsert.Parameters.AddWithValue("@last_status", NullIfEmpty(payload.Status) ?? "unknown");
            upsert.Parameters.AddWithValue("@last_timestamp_ms", payload.Timestamp);
            upsert.Parameters.AddWithValue("@last_seen_at", now);
            upsert.Parameters.AddWithValue("@updated_at", now);
            await upsert.ExecuteNonQueryAsync();
        }

        transaction.Commit();
    }

    public async Task<List<Api2ResultLogItem>> GetRecentResultsAsync(int limit)
    {
        var safeLimit = Math.Clamp(limit, 1, 500);
        var items = new List<Api2ResultLogItem>();
        using var connection = _databaseService.CreateConnection();
        await connection.OpenAsync();
        using var command = connection.CreateCommand();
        command.CommandText = @"
            SELECT id, instance_id, target_id, success, message, timestamp_ms, created_at
            FROM api2_report_result
            ORDER BY id DESC
            LIMIT @limit";
        command.Parameters.AddWithValue("@limit", safeLimit);
        using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            items.Add(new Api2ResultLogItem
            {
                Id = reader.GetInt64(0),
                InstanceId = reader.GetString(1),
                TargetId = reader.GetString(2),
                Success = reader.GetInt32(3) == 1,
                Message = reader.IsDBNull(4) ? string.Empty : reader.GetString(4),
                Timestamp = reader.GetInt64(5),
                CreatedAt = ParseDateTimeOffset(reader.IsDBNull(6) ? null : reader.GetString(6)) ?? DateTimeOffset.UtcNow
            });
        }

        return items;
    }

    public async Task<List<Api2HeartbeatLogItem>> GetRecentHeartbeatsAsync(int limit)
    {
        var safeLimit = Math.Clamp(limit, 1, 500);
        var items = new List<Api2HeartbeatLogItem>();
        using var connection = _databaseService.CreateConnection();
        await connection.OpenAsync();
        using var command = connection.CreateCommand();
        command.CommandText = @"
            SELECT id, instance_id, status, timestamp_ms, created_at
            FROM api2_report_heartbeat
            ORDER BY id DESC
            LIMIT @limit";
        command.Parameters.AddWithValue("@limit", safeLimit);
        using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            items.Add(new Api2HeartbeatLogItem
            {
                Id = reader.GetInt64(0),
                InstanceId = reader.GetString(1),
                Status = reader.GetString(2),
                Timestamp = reader.GetInt64(3),
                CreatedAt = ParseDateTimeOffset(reader.IsDBNull(4) ? null : reader.GetString(4)) ?? DateTimeOffset.UtcNow
            });
        }

        return items;
    }

    public async Task<List<Api2InstanceStatusItem>> GetInstanceStatusesAsync(int limit)
    {
        var safeLimit = Math.Clamp(limit, 1, 500);
        var items = new List<Api2InstanceStatusItem>();
        using var connection = _databaseService.CreateConnection();
        await connection.OpenAsync();
        using var command = connection.CreateCommand();
        command.CommandText = @"
            SELECT instance_id, last_status, last_timestamp_ms, last_seen_at, updated_at
            FROM api2_instance_status
            ORDER BY updated_at DESC
            LIMIT @limit";
        command.Parameters.AddWithValue("@limit", safeLimit);
        using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            items.Add(new Api2InstanceStatusItem
            {
                InstanceId = reader.GetString(0),
                LastStatus = reader.GetString(1),
                LastTimestamp = reader.GetInt64(2),
                LastSeenAt = ParseDateTimeOffset(reader.GetString(3)) ?? DateTimeOffset.UtcNow,
                UpdatedAt = ParseDateTimeOffset(reader.GetString(4)) ?? DateTimeOffset.UtcNow
            });
        }

        return items;
    }

    private static string NormalizeInstanceId(string? instanceId)
    {
        return string.IsNullOrWhiteSpace(instanceId) ? GlobalConfigScope : instanceId.Trim();
    }

    private static string DenormalizeInstanceId(string? instanceId)
    {
        return string.Equals(instanceId, GlobalConfigScope, StringComparison.Ordinal) ? string.Empty : instanceId ?? string.Empty;
    }

    private static string? NullIfEmpty(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    private static string NormalizeTaskStatus(string? status)
    {
        if (string.IsNullOrWhiteSpace(status))
        {
            return "Pending";
        }

        var normalized = status.Trim();
        return normalized switch
        {
            "Pending" => "Pending",
            "Issued" => "Issued",
            "Done" => "Done",
            "Disabled" => "Disabled",
            _ => "Pending"
        };
    }

    private static string NormalizeLang(string? lang)
    {
        return string.IsNullOrWhiteSpace(lang) ? "zh" : lang.Trim().ToLowerInvariant();
    }

    private async Task<Api2ConfigRecord?> GetConfigByScopeAsync(SqliteConnection connection, string scope)
    {
        using var command = connection.CreateCommand();
        command.CommandText = @"
            SELECT instance_id, target_lang, max_reels, max_follows_per_reel, followers_limit,
                   max_loops, daily_follow_limit, min_wait_between_actions, max_wait_between_actions,
                   ui_timeout, ui_long_timeout, updated_at
            FROM api2_config
            WHERE instance_id = @instance_id
            LIMIT 1";
        command.Parameters.AddWithValue("@instance_id", scope);

        using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync())
        {
            return null;
        }

        return new Api2ConfigRecord
        {
            InstanceId = reader.GetString(0),
            TargetLang = reader.GetString(1),
            MaxReels = reader.GetInt32(2),
            MaxFollowsPerReel = reader.GetInt32(3),
            FollowersLimit = reader.GetInt32(4),
            MaxLoops = reader.GetInt32(5),
            DailyFollowLimit = reader.GetInt32(6),
            MinWaitBetweenActions = reader.GetInt32(7),
            MaxWaitBetweenActions = reader.GetInt32(8),
            UiTimeout = reader.GetInt32(9),
            UiLongTimeout = reader.GetInt32(10),
            UpdatedAt = ParseDateTimeOffset(reader.GetString(11)) ?? DateTimeOffset.UtcNow
        };
    }

    private static DateTimeOffset? ParseDateTimeOffset(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        if (DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var parsed))
        {
            return parsed;
        }

        return null;
    }

    private static List<string> DeserializeStringList(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return new List<string>();
        }

        try
        {
            return JsonSerializer.Deserialize<List<string>>(json) ?? new List<string>();
        }
        catch
        {
            return new List<string>();
        }
    }

    private static int TryParseInt(string? value, int defaultValue)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return defaultValue;
        }

        return int.TryParse(value, out var parsed) ? parsed : defaultValue;
    }

    private static double TryParseDouble(string? value, double defaultValue)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return defaultValue;
        }

        return double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed) ? parsed : defaultValue;
    }
}
