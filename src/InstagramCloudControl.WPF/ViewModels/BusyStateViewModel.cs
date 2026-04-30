using CommunityToolkit.Mvvm.ComponentModel;

namespace InstagramCloudControl.WPF.ViewModels;

/// <summary>
/// 全局忙碌状态与进度反馈 ViewModel。
/// </summary>
internal sealed partial class BusyStateViewModel : ObservableObject
{
    [ObservableProperty]
    private bool _isBusy;

    [ObservableProperty]
    private int _progressValue;

    [ObservableProperty]
    private int _progressMax;

    [ObservableProperty]
    private string _progressMessage = string.Empty;

    /// <summary>
    /// 重置进度状态。
    /// </summary>
    public void Reset()
    {
        IsBusy = false;
        ProgressValue = 0;
        ProgressMax = 0;
        ProgressMessage = string.Empty;
    }
}
