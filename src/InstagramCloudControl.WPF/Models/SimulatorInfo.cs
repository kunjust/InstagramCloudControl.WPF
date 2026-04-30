using CommunityToolkit.Mvvm.ComponentModel;

namespace InstagramCloudControl.WPF.Models;

/// <summary>
/// 模拟器信息模型
/// </summary>
public partial class SimulatorInfo : ObservableObject
{
    /// <summary>
    /// 模拟器索引
    /// </summary>
    [ObservableProperty]
    private int _index;

    /// <summary>
    /// 模拟器名称
    /// </summary>
    [ObservableProperty]
    private string _name = string.Empty;

    /// <summary>
    /// 运行状态 (运行中/已关闭/异常)
    /// </summary>
    [ObservableProperty]
    private string _status = "未知";

    /// <summary>
    /// 详细状态信息
    /// </summary>
    [ObservableProperty]
    private string _statusMessage = string.Empty;

    /// <summary>
    /// 任务进度
    /// </summary>
    [ObservableProperty]
    private int _progressValue;

    /// <summary>
    /// 是否在线
    /// </summary>
    [ObservableProperty]
    private bool _isOnline;

    /// <summary>
    /// 绑定的账号
    /// </summary>
    [ObservableProperty]
    private string? _account;

    /// <summary>
    /// 代理 IP
    /// </summary>
    [ObservableProperty]
    private string? _proxy;

    /// <summary>
    /// 设备型号
    /// </summary>
    [ObservableProperty]
    private string? _deviceModel;

    /// <summary>
    /// 分辨率
    /// </summary>
    [ObservableProperty]
    private string? _resolution;

    /// <summary>
    /// 是否被选中
    /// </summary>
    [ObservableProperty]
    private bool _isSelected;
}
