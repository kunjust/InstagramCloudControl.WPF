using System;
using System.IO;
using Microsoft.Data.Sqlite;

namespace InstagramCloudControl.WPF.Services;

/// <summary>
/// 数据库服务，管理 MySQL 连接配置并提供旧版 SQLite 操作支持
/// </summary>
public class DatabaseService
{
    private static DatabaseService? _instance;
    private readonly string _sqliteConnectionString;

    /// <summary>
    /// 获取 DatabaseService 的单例实例
    /// </summary>
    public static DatabaseService Instance => _instance ??= new DatabaseService();

    /// <summary>
    /// 获取 MySQL 数据库连接字符串（新版直连配置）
    /// </summary>
    public string ConnectionString { get; }

    public DatabaseService()
    {
        // 临时硬编码的 MySQL 数据库连接字符串（主机：162.251.92.8:3306，用户：root）
        ConnectionString = "Server=139.9.207.224;Port=3307;Database=outlook;Uid=root;Pwd=sa123456..;SslMode=None;";

        // 配置本地 SQLite 数据库路径
        string dbPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "data", "app.db");
        
        // 确保目录存在
        var dir = Path.GetDirectoryName(dbPath);
        if (dir != null && !Directory.Exists(dir))
        {
            Directory.CreateDirectory(dir);
        }

        _sqliteConnectionString = $"Data Source={dbPath}";
        InitializeSqliteDatabase();
    }

    /// <summary>
    /// 初始化 SQLite 数据库表结构
    /// </summary>
    private void InitializeSqliteDatabase()
    {
        try
        {
            ExecuteNonQuery(@"
                CREATE TABLE IF NOT EXISTS email_accounts (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    email TEXT UNIQUE NOT NULL,
                    password TEXT NOT NULL,
                    domain TEXT,
                    status TEXT,
                    created_at TEXT,
                    used_count INTEGER DEFAULT 0,
                    last_used_at TEXT
                )");

            ExecuteNonQuery(@"
                CREATE TABLE IF NOT EXISTS instagram_accounts (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    email TEXT UNIQUE NOT NULL,
                    username TEXT NOT NULL,
                    password TEXT NOT NULL,
                    birthday TEXT,
                    device_name TEXT,
                    status TEXT,
                    created_at TEXT
                )");

            ExecuteNonQuery(@"
                CREATE TABLE IF NOT EXISTS instagram_user_ids (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    user_id TEXT UNIQUE NOT NULL,
                    created_at DATETIME DEFAULT CURRENT_TIMESTAMP
                )");

            ExecuteNonQuery(@"
                CREATE TABLE IF NOT EXISTS local_mailbox_account (
                    id TEXT PRIMARY KEY,
                    owner_user_id TEXT NOT NULL,
                    email TEXT NOT NULL,
                    client_id TEXT,
                    refresh_token TEXT,
                    is_enabled INTEGER NOT NULL DEFAULT 1,
                    status TEXT NOT NULL DEFAULT 'Ok',
                    sort_order INTEGER NOT NULL DEFAULT 0,
                    last_verification_code TEXT,
                    last_verification_code_at TEXT,
                    created_at TEXT NOT NULL,
                    updated_at TEXT NOT NULL
                )");

            ExecuteNonQuery("CREATE UNIQUE INDEX IF NOT EXISTS idx_local_mailbox_email_owner ON local_mailbox_account(owner_user_id, email)");
            ExecuteNonQuery("CREATE INDEX IF NOT EXISTS idx_local_mailbox_status_sort ON local_mailbox_account(owner_user_id, is_enabled, status, sort_order, created_at)");

            ExecuteNonQuery(@"
                CREATE TABLE IF NOT EXISTS local_verification_code_event (
                    id TEXT PRIMARY KEY,
                    mailbox_account_id TEXT NOT NULL,
                    code TEXT NOT NULL,
                    email_received_at TEXT NOT NULL,
                    extracted_at TEXT NOT NULL,
                    created_at TEXT NOT NULL
                )");
            ExecuteNonQuery("CREATE INDEX IF NOT EXISTS idx_local_code_event_mailbox_extracted ON local_verification_code_event(mailbox_account_id, extracted_at DESC)");

            ExecuteNonQuery(@"
                CREATE TABLE IF NOT EXISTS local_mailbox_pick (
                    id TEXT PRIMARY KEY,
                    owner_user_id TEXT NOT NULL,
                    mailbox_account_id TEXT NOT NULL,
                    picked_at TEXT NOT NULL,
                    used INTEGER NOT NULL DEFAULT 0,
                    used_at TEXT
                )");
            ExecuteNonQuery("CREATE INDEX IF NOT EXISTS idx_local_pick_owner_mailbox ON local_mailbox_pick(owner_user_id, mailbox_account_id, picked_at DESC)");
            ExecuteNonQuery("CREATE UNIQUE INDEX IF NOT EXISTS idx_local_pick_active ON local_mailbox_pick(owner_user_id, mailbox_account_id) WHERE used = 0");

            ExecuteNonQuery(@"
                CREATE TABLE IF NOT EXISTS local_mailbox_task_status (
                    mailbox_account_id TEXT PRIMARY KEY,
                    owner_user_id TEXT NOT NULL,
                    status TEXT NOT NULL,
                    picked_at TEXT,
                    completed_at TEXT,
                    timeout_at TEXT,
                    timeout_reason TEXT,
                    updated_at TEXT NOT NULL
                )");
            ExecuteNonQuery("CREATE INDEX IF NOT EXISTS idx_local_task_owner_status ON local_mailbox_task_status(owner_user_id, status, updated_at DESC)");

            ExecuteNonQuery(@"
                CREATE TABLE IF NOT EXISTS mysql_backup_queue (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    operation_type TEXT NOT NULL,
                    payload_json TEXT NOT NULL,
                    retry_count INTEGER NOT NULL DEFAULT 0,
                    status TEXT NOT NULL DEFAULT 'Pending',
                    last_error TEXT,
                    next_retry_at TEXT,
                    created_at TEXT NOT NULL,
                    updated_at TEXT NOT NULL
                )");
            ExecuteNonQuery("CREATE INDEX IF NOT EXISTS idx_mysql_backup_queue_pending ON mysql_backup_queue(status, next_retry_at, created_at)");

            ExecuteNonQuery(@"
                CREATE TABLE IF NOT EXISTS local_benchmark_pool (
                    id TEXT PRIMARY KEY,
                    benchmark_value TEXT NOT NULL,
                    used INTEGER NOT NULL DEFAULT 0,
                    used_at TEXT,
                    created_at TEXT NOT NULL,
                    updated_at TEXT NOT NULL
                )");
            ExecuteNonQuery("CREATE UNIQUE INDEX IF NOT EXISTS idx_local_benchmark_value ON local_benchmark_pool(benchmark_value)");
            ExecuteNonQuery("CREATE INDEX IF NOT EXISTS idx_local_benchmark_used_created ON local_benchmark_pool(used, created_at)");
            ExecuteNonQuery("CREATE INDEX IF NOT EXISTS idx_local_benchmark_unused_created ON local_benchmark_pool(created_at) WHERE used = 0");
        }
        catch
        {
            // 忽略初始化错误
        }
    }

    /// <summary>
    /// 创建并返回一个新的 SQLite 连接
    /// </summary>
    public SqliteConnection CreateConnection()
    {
        return new SqliteConnection(_sqliteConnectionString);
    }

    /// <summary>
    /// 执行查询并返回 SQLiteDataReader
    /// 注意：调用者需要负责关闭和释放 Reader 及其关联的连接
    /// </summary>
    public SqliteDataReader ExecuteReader(string sql, params SqliteParameter[] parameters)
    {
        var connection = CreateConnection();
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        if (parameters != null)
        {
            command.Parameters.AddRange(parameters);
        }
        
        // CommandBehavior.CloseConnection 确保在关闭 reader 时同时关闭连接
        return command.ExecuteReader(System.Data.CommandBehavior.CloseConnection);
    }

    /// <summary>
    /// 执行非查询 SQL 语句，返回受影响的行数
    /// </summary>
    public int ExecuteNonQuery(string sql, params SqliteParameter[] parameters)
    {
        using var connection = CreateConnection();
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        if (parameters != null)
        {
            command.Parameters.AddRange(parameters);
        }
        return command.ExecuteNonQuery();
    }

    /// <summary>
    /// 执行查询并返回结果集中第一行的第一列
    /// </summary>
    public object? ExecuteScalar(string sql, params SqliteParameter[] parameters)
    {
        using var connection = CreateConnection();
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        if (parameters != null)
        {
            command.Parameters.AddRange(parameters);
        }
        return command.ExecuteScalar();
    }

    /// <summary>
    /// 将注册成功的 Instagram 账号写入本地数据库
    /// </summary>
    public bool InsertInstagramAccount(Models.AccountInfo account)
    {
        try
        {
            string sql = @"
                INSERT INTO instagram_accounts 
                (email, username, password, birthday, device_name, status, created_at)
                VALUES 
                (@email, @username, @password, @birthday, @device_name, @status, @created_at)";

            int rows = ExecuteNonQuery(sql,
                new SqliteParameter("@email", account.Email ?? string.Empty),
                new SqliteParameter("@username", account.Username ?? string.Empty),
                new SqliteParameter("@password", account.Password ?? string.Empty),
                new SqliteParameter("@birthday", DBNull.Value), // 目前 AccountInfo 没有 Birthday，可以传 DBNull 或扩展模型
                new SqliteParameter("@device_name", $"Simulator_{account.SimulatorIndex}"),
                new SqliteParameter("@status", account.Status ?? "正常"),
                new SqliteParameter("@created_at", account.CreatedAt.ToString("yyyy-MM-dd HH:mm:ss"))
            );

            return rows > 0;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// 获取已成功注册入库的 Instagram 账号数量
    /// </summary>
    public int GetInstagramAccountsCount()
    {
        try
        {
            string sql = "SELECT COUNT(*) FROM instagram_accounts";
            var result = ExecuteScalar(sql);
            return Convert.ToInt32(result);
        }
        catch
        {
            return 0;
        }
    }
}
