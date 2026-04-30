using InstagramCloudControl.WPF.ViewModels;

namespace InstagramCloudControl.WPF.Services;

/// <summary>
/// 主窗口页面导航服务。
/// </summary>
internal sealed class MainWindowNavigationService
{
    /// <summary>
    /// 打开邮箱管理窗口。
    /// </summary>
    public void OpenEmailManagement()
    {
        var vm = new EmailManagementViewModel(AppSession.Instance.EmailDb);
        var view = new Views.EmailManagementView(vm);
        view.Show();
    }

    /// <summary>
    /// 打开 API2 管理窗口。
    /// </summary>
    public void OpenApi2Management()
    {
        var vm = new Api2ManagementViewModel(AppSession.Instance.Api2Db);
        var view = new Views.Api2ManagementView(vm);
        view.Show();
    }
}
