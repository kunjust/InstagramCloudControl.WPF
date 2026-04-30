using System;
using CommunityToolkit.Mvvm.ComponentModel;

namespace InstagramCloudControl.WPF.Models;

/// <summary>
/// 邮箱账号模型
/// </summary>
public partial class EmailAccount : ObservableObject
{
    /// <summary>
    /// 邮箱地址
    /// </summary>
    [ObservableProperty]
    private string _email = string.Empty;
    
    /// <summary>
    /// 密码
    /// </summary>
    [ObservableProperty]
    private string _password = string.Empty;
    
    /// <summary>
    /// 域名
    /// </summary>
    [ObservableProperty]
    private string _domain = string.Empty;
    
    /// <summary>
    /// 状态 (active/blacklisted/used)
    /// </summary>
    [ObservableProperty]
    private string _status = "active";
    
    /// <summary>
    /// 创建时间
    /// </summary>
    [ObservableProperty]
    private DateTime _createdAt;
    
    /// <summary>
    /// 使用次数（注册了多少 Instagram）
    /// </summary>
    [ObservableProperty]
    private int _usedCount;
    
    /// <summary>
    /// 最后使用时间
    /// </summary>
    [ObservableProperty]
    private DateTime? _lastUsedAt;
    
    /// <summary>
    /// 是否选中（用于批量操作）
    /// </summary>
    [ObservableProperty]
    private bool _isSelected;
}
