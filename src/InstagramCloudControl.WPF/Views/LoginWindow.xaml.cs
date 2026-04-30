using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using InstagramCloudControl.WPF.Models;
using InstagramCloudControl.WPF.ViewModels;

namespace InstagramCloudControl.WPF.Views;

/// <summary>
/// 登录窗口
/// </summary>
public partial class LoginWindow : Window
{
    private bool _isPasswordVisible = false;

    public LoginWindow()
    {
        InitializeComponent();
        var viewModel = new LoginViewModel();
        viewModel.LoginSuccessful += OnLoginSuccessful;
        DataContext = viewModel;
    }

    /// <summary>
    /// 登录成功处理
    /// </summary>
    private void OnLoginSuccessful(object? sender, UserInfo user)
    {
        // 打开主窗口
        var mainWindow = new MainWindow();
        mainWindow.Show();
        
        // 关闭登录窗口
        Close();
    }

    /// <summary>
    /// 标题栏拖动
    /// </summary>
    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        DragMove();
    }

    /// <summary>
    /// 最小化
    /// </summary>
    private void MinimizeButton_Click(object sender, RoutedEventArgs e)
    {
        WindowState = WindowState.Minimized;
    }

    /// <summary>
    /// 关闭
    /// </summary>
    private void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    /// <summary>
    /// 密码框内容变化
    /// </summary>
    private void PasswordBox_PasswordChanged(object sender, RoutedEventArgs e)
    {
        if (DataContext is LoginViewModel viewModel)
        {
            viewModel.Password = PasswordBox.Password;
        }
    }

    /// <summary>
    /// 切换密码可见性
    /// </summary>
    private void TogglePasswordVisibility_Click(object sender, RoutedEventArgs e)
    {
        _isPasswordVisible = !_isPasswordVisible;
        
        if (_isPasswordVisible)
        {
            // 显示密码
            PasswordBox.ClearValue(PasswordBox.StyleProperty);
            PasswordBox.Style = (Style)FindResource("MaterialDesignTextBox");
        }
        else
        {
            // 隐藏密码
            PasswordBox.Style = (Style)FindResource("MaterialDesignPasswordBox");
        }
    }
}
