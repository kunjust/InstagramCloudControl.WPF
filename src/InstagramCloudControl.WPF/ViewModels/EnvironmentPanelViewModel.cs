using CommunityToolkit.Mvvm.ComponentModel;

namespace InstagramCloudControl.WPF.ViewModels;

/// <summary>
/// 环境配置与状态面板 ViewModel。
/// </summary>
internal sealed partial class EnvironmentPanelViewModel : ObservableObject
{
    [ObservableProperty]
    private string _ldPlayerPath = string.Empty;

    [ObservableProperty]
    private string _statusMessage = "就绪";

    [ObservableProperty]
    private bool _isEnvironmentValid;

    [ObservableProperty]
    private string _apiIpAddress = string.Empty;
}
