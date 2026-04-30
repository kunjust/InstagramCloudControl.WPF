using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace InstagramCloudControl.WPF;

/// <summary>
/// MainWindow.xaml 的交互逻辑
/// </summary>
public partial class MainWindow : Window
{
    private bool _isMaximized = false;
    private Rect _normalBounds;

    public MainWindow()
    {
        InitializeComponent();
        var vm = new ViewModels.MainWindowViewModel();
        DataContext = vm;
        
        // 监听日志变化，实现自动滚动
        vm.Logs.CollectionChanged += (s, e) =>
        {
            Dispatcher.Invoke(() =>
            {
                if (FindName("LogScrollViewer") is ScrollViewer scrollViewer)
                {
                    scrollViewer.ScrollToEnd();
                }
            });
        };
    }

    #region 窗口控制

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            ToggleMaximize();
        }
        else
        {
            DragMove();
        }
    }

    private void MinimizeButton_Click(object sender, RoutedEventArgs e)
    {
        WindowState = WindowState.Minimized;
    }

    private void MaximizeButton_Click(object sender, RoutedEventArgs e)
    {
        ToggleMaximize();
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void ToggleMaximize()
    {
        if (_isMaximized)
        {
            WindowState = WindowState.Normal;
            Width = _normalBounds.Width;
            Height = _normalBounds.Height;
            Left = _normalBounds.Left;
            Top = _normalBounds.Top;
        }
        else
        {
            _normalBounds = new Rect(Left, Top, Width, Height);
            WindowState = WindowState.Maximized;
        }
        _isMaximized = !_isMaximized;
    }

    #endregion

    #region 顶部配置栏

    private void BrowsePath_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is ViewModels.MainWindowViewModel vm)
        {
            vm.BrowsePathCommand.Execute(null);
        }
    }

    private void CheckEnvironment_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is ViewModels.MainWindowViewModel vm)
        {
            vm.CheckEnvironmentCommand.Execute(null);
        }
    }

    private void EmailManagement_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is ViewModels.MainWindowViewModel vm)
        {
            vm.OpenEmailManagementCommand.Execute(null);
        }
    }

    private void Api2Management_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is ViewModels.MainWindowViewModel vm)
        {
            vm.OpenApi2ManagementCommand.Execute(null);
        }
    }

    #endregion

    #region 功能入口

    private void InstagramUserId_Click(object sender, RoutedEventArgs e)
    {
        var window = new InstagramUserIdWindow();
        window.Owner = this;
        window.WindowStartupLocation = WindowStartupLocation.CenterOwner;
        window.ShowDialog();
    }

    #endregion

    #region 设备管理

    private void DeviceButton_Click(object sender, RoutedEventArgs e)
    {
        if (e.OriginalSource is Button button &&
            DataContext is ViewModels.MainWindowViewModel vm)
        {
            var sim = button.Tag as Models.SimulatorInfo;
            if (sim == null) return;

            var content = button.Content?.ToString();
            
            if (content == "▶️")
            {
                vm.StartSimulatorCommand.Execute(sim);
            }
            else if (content == "⏹️")
            {
                vm.StopSimulatorCommand.Execute(sim);
            }
            else if (content == "🗑️")
            {
                vm.DeleteSimulatorCommand.Execute(sim);
            }
            else if (content == "📦")
            {
                vm.InstallApkCommand.Execute(sim);
            }
            else if (content == "⚙️")
            {
                vm.EditSimulatorCommand.Execute(sim);
            }
        }
    }

    private void BatchInstallApk_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is ViewModels.MainWindowViewModel vm)
        {
            vm.BatchInstallApkCommand.Execute(null);
        }
    }

    private void CopySimulator_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is ViewModels.MainWindowViewModel vm)
        {
            vm.CopySimulatorCommand.Execute(null);
        }
    }

    private void StartAll_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is ViewModels.MainWindowViewModel vm)
        {
            vm.StartAllCommand.Execute(null);
        }
    }

    private void StopAll_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is ViewModels.MainWindowViewModel vm)
        {
            vm.StopAllCommand.Execute(null);
        }
    }

    private void Refresh_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is ViewModels.MainWindowViewModel vm)
        {
            vm.LoadSimulatorsCommand.Execute(null);
        }
    }

    private void AddDevice_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is ViewModels.MainWindowViewModel vm)
        {
            vm.AddSimulatorsBatchCommand.Execute(null);
        }
    }

    private void AutoArrange_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is ViewModels.MainWindowViewModel vm)
        {
            vm.AutoArrangeCommand.Execute(null);
        }
    }

    private void DeleteAll_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is ViewModels.MainWindowViewModel vm)
        {
            vm.DeleteAllCommand.Execute(null);
        }
    }

    #endregion

    #region 日志面板

    private void ClearLogs_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is ViewModels.MainWindowViewModel vm)
        {
            vm.ClearLogsCommand.Execute(null);
        }
    }

    private void LogTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (sender is TextBox textBox)
        {
            textBox.CaretIndex = textBox.Text.Length;
            textBox.ScrollToEnd();
        }
    }

    #endregion
}
