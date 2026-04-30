using System.Windows;
using InstagramCloudControl.WPF.Views;

namespace InstagramCloudControl.WPF;

/// <summary>
/// App.xaml 的交互逻辑
/// </summary>
public partial class App : Application
{
    private void Application_Startup(object sender, StartupEventArgs e)
    {
        // 打开登录窗口
        var loginWindow = new LoginWindow();
        loginWindow.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        Services.AppSession.Instance.OutlookCodePolling.StopAll();
        //Services.AppSession.Instance.AutoJsInteraction.Stop();
        
        base.OnExit(e);
    }
}
