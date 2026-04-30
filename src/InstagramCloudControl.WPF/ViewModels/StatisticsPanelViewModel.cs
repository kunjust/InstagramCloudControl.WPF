using System;
using CommunityToolkit.Mvvm.ComponentModel;
using InstagramCloudControl.WPF.Services;

namespace InstagramCloudControl.WPF.ViewModels;

/// <summary>
/// 统计面板 ViewModel。
/// </summary>
internal sealed partial class StatisticsPanelViewModel : ObservableObject
{
    private readonly StatisticsService _statisticsService;

    [ObservableProperty]
    private int _emailTotalCount;

    [ObservableProperty]
    private int _emailActiveCount;

    [ObservableProperty]
    private int _emailUsedCount;

    [ObservableProperty]
    private int _instagramSuccessCount;

    [ObservableProperty]
    private int _instagramPendingCount;

    [ObservableProperty]
    private int _userIdCount;

    [ObservableProperty]
    private string _statisticsUpdateTime = string.Empty;

    /// <summary>
    /// 构造函数。
    /// </summary>
    /// <param name="statisticsService">统计服务。</param>
    public StatisticsPanelViewModel(StatisticsService statisticsService)
    {
        _statisticsService = statisticsService;
    }

    /// <summary>
    /// 更新统计数据。
    /// </summary>
    public void UpdateStatistics()
    {
        try
        {
            var emailStats = _statisticsService.GetEmailStats();
            EmailTotalCount = emailStats.total;
            EmailActiveCount = emailStats.active;
            EmailUsedCount = emailStats.used;

            var igStats = _statisticsService.GetInstagramStats();
            InstagramSuccessCount = igStats.success;
            InstagramPendingCount = igStats.pending;

            UserIdCount = _statisticsService.GetUserIdCount();
            StatisticsUpdateTime = DateTime.Now.ToString("HH:mm:ss");
        }
        catch
        {
        }
    }

    /// <summary>
    /// 导出统计数据。
    /// </summary>
    /// <param name="filePath">导出路径。</param>
    public void ExportStatistics(string filePath)
    {
        _statisticsService.ExportStatistics(filePath);
    }
}
