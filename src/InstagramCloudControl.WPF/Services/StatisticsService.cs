using System;
using System.IO;
using System.Text.Json;

namespace InstagramCloudControl.WPF.Services;

/// <summary>
/// 数据统计服务
/// </summary>
public class StatisticsService
{
    private readonly DatabaseService _database;

    public StatisticsService()
    {
        _database = DatabaseService.Instance;
    }

    /// <summary>
    /// 获取模拟器统计
    /// </summary>
    public (int total, int online, int offline) GetSimulatorStats()
    {
        try
        {
            // 简化处理，从内存中统计
            return (0, 0, 0); // 由 ViewModel 直接计算
        }
        catch
        {
            return (0, 0, 0);
        }
    }

    /// <summary>
    /// 获取邮箱统计
    /// </summary>
    public (int total, int active, int used) GetEmailStats()
    {
        try
        {
            var sql = "SELECT COUNT(*) as total, " +
                     "SUM(CASE WHEN status = 'active' THEN 1 ELSE 0 END) as active, " +
                     "SUM(CASE WHEN used_count > 0 THEN 1 ELSE 0 END) as used " +
                     "FROM email_accounts";
            
            using var reader = _database.ExecuteReader(sql);
            if (reader.Read())
            {
                return (
                    reader.GetInt32(0),  // total
                    reader.GetInt32(1),  // active
                    reader.GetInt32(2)   // used
                );
            }
            
            return (0, 0, 0);
        }
        catch
        {
            return (0, 0, 0);
        }
    }

    /// <summary>
    /// 获取 Instagram 账号统计
    /// </summary>
    public (int total, int success, int pending) GetInstagramStats()
    {
        try
        {
            var sql = "SELECT COUNT(*) as total, " +
                     "SUM(CASE WHEN status = '正常' OR status = 'success' THEN 1 ELSE 0 END) as success, " +
                     "SUM(CASE WHEN status = 'pending' THEN 1 ELSE 0 END) as pending " +
                     "FROM instagram_accounts";
            
            using var reader = _database.ExecuteReader(sql);
            if (reader.Read())
            {
                return (
                    reader.IsDBNull(0) ? 0 : reader.GetInt32(0),  // total
                    reader.IsDBNull(1) ? 0 : reader.GetInt32(1),  // success
                    reader.IsDBNull(2) ? 0 : reader.GetInt32(2)   // pending
                );
            }
            
            return (0, 0, 0);
        }
        catch
        {
            return (0, 0, 0);
        }
    }

    /// <summary>
    /// 获取用户 ID 统计
    /// </summary>
    public int GetUserIdCount()
    {
        try
        {
            var sql = "SELECT COUNT(*) FROM instagram_user_ids";
            var result = _database.ExecuteScalar(sql);
            return Convert.ToInt32(result ?? 0);
        }
        catch
        {
            return 0;
        }
    }

    /// <summary>
    /// 导出统计数据到 JSON
    /// </summary>
    public void ExportStatistics(string filePath)
    {
        try
        {
            var stats = new
            {
                timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                simulators = GetSimulatorStats(),
                emails = GetEmailStats(),
                instagram = GetInstagramStats(),
                userIds = GetUserIdCount()
            };

            var json = JsonSerializer.Serialize(stats, new JsonSerializerOptions
            {
                WriteIndented = true
            });

            File.WriteAllText(filePath, json);
        }
        catch
        {
            // 忽略导出错误
        }
    }
}
