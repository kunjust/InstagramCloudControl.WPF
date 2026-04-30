using System;

namespace InstagramCloudControl.WPF.Models;

/// <summary>
/// Instagram 账号信息模型
/// </summary>
public class AccountInfo
{
    /// <summary>
    /// 绑定的模拟器索引
    /// </summary>
    public int SimulatorIndex { get; set; }

    /// <summary>
    /// Instagram 用户名
    /// </summary>
    public string Username { get; set; } = string.Empty;

    /// <summary>
    /// Instagram 密码
    /// </summary>
    public string Password { get; set; } = string.Empty;

    /// <summary>
    /// 绑定邮箱
    /// </summary>
    public string Email { get; set; } = string.Empty;

    /// <summary>
    /// 代理 IP
    /// </summary>
    public string? Proxy { get; set; }

    /// <summary>
    /// 账号状态 (正常/异常/封禁)
    /// </summary>
    public string Status { get; set; } = "未知";

    /// <summary>
    /// 最后登录时间
    /// </summary>
    public DateTime? LastLogin { get; set; }

    /// <summary>
    /// 创建时间
    /// </summary>
    public DateTime CreatedAt { get; set; } = DateTime.Now;
}
