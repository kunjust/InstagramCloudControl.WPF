using System;
using InstagramCloudControl.WPF.Models;

namespace InstagramCloudControl.WPF.Services;

/// <summary>
/// 注册任务业务流服务，负责串联脚本注册结果的上报、入库和相关错误处理。
/// </summary>
public class RegistrationWorkflowService
{
    private readonly DatabaseService _databaseService;
    private readonly Action<string> _logAction;

    public RegistrationWorkflowService(DatabaseService databaseService, Action<string> logAction)
    {
        _databaseService = databaseService;
        _logAction = logAction;
    }

    /// <summary>
    /// 处理注册成功上报
    /// </summary>
    public bool HandleRegistrationSuccess(AccountInfo account)
    {
        try
        {
            _logAction?.Invoke($"[注册流] 开始写入成功账号：{account.Username}");
            
            // 写入本地 SQLite 数据库
            bool inserted = _databaseService.InsertInstagramAccount(account);
            if (inserted)
            {
                _logAction?.Invoke($"[注册流] ✓ 账号写入成功：{account.Username}");
                return true;
            }
            else
            {
                _logAction?.Invoke($"[注册流] ✗ 账号写入数据库失败：{account.Username}");
                return false;
            }
        }
        catch (Exception ex)
        {
            _logAction?.Invoke($"[注册流] ✗ 处理成功上报异常：{ex.Message}");
            return false;
        }
    }

    /// <summary>
    /// 处理注册失败上报
    /// </summary>
    public void HandleRegistrationFailure(string email, string deviceName, string reason)
    {
        try
        {
            _logAction?.Invoke($"[注册流] 设备 {deviceName} 注册失败：{reason} (关联邮箱: {email})");
            
            // TODO: 后续可以在此处扩展：根据不同的 reason (如被封、拦截等)，
            // 调用 EmailManagementDbService 来把该邮箱标记为报废，或者标记为可重试。
            // 目前先以日志的形式通知控制端。
        }
        catch (Exception ex)
        {
            _logAction?.Invoke($"[注册流] ✗ 处理失败上报异常：{ex.Message}");
        }
    }
}