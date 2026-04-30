using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using InstagramCloudControl.WPF.Models;
using MessageBox = System.Windows.MessageBox;
using MessageBoxButton = System.Windows.MessageBoxButton;
using MessageBoxImage = System.Windows.MessageBoxImage;
using WpfControls = System.Windows.Controls;

namespace InstagramCloudControl.WPF.Services;

/// <summary>
/// 单设备操作工作流服务。
/// </summary>
internal sealed class SimulatorDeviceWorkflowService
{
    /// <summary>
    /// 启动模拟器。
    /// </summary>
    public Task StartSimulatorAsync(
        LDPlayerManager? ldManager,
        SimulatorInfo? sim,
        SynchronizationContext? syncContext,
        Action<string> log,
        Action refreshSimulators)
    {
        log($"[调试] StartSimulator 开始执行，sim={sim?.Name ?? "null"}");

        if (ldManager == null || sim == null)
        {
            log("错误：参数无效");
            return Task.CompletedTask;
        }

        try
        {
            ldManager.Start(sim.Index);
            log($"启动模拟器：{sim.Name}");
            sim.Status = "启动中...";

            Task.Delay(8000).ContinueWith(_ =>
            {
                Post(syncContext, () =>
                {
                    refreshSimulators();
                    log("[调试] 启动后状态刷新完成");
                });
            });
        }
        catch (Exception ex)
        {
            log($"启动失败：{ex.Message}");
        }

        return Task.CompletedTask;
    }

    /// <summary>
    /// 停止模拟器。
    /// </summary>
    public Task StopSimulatorAsync(
        LDPlayerManager? ldManager,
        SimulatorInfo? sim,
        SynchronizationContext? syncContext,
        Action<string> log,
        Action refreshSimulators)
    {
        log($"[调试] StopSimulator 开始执行，sim={sim?.Name ?? "null"}");

        if (ldManager == null || sim == null)
        {
            log("错误：参数无效");
            return Task.CompletedTask;
        }

        try
        {
            ldManager.Stop(sim.Index);
            log($"关闭模拟器：{sim.Name}");
            sim.Status = "关闭中...";

            Task.Delay(5000).ContinueWith(_ =>
            {
                Post(syncContext, () =>
                {
                    refreshSimulators();
                    log("[调试] 关闭后状态刷新完成");
                });
            });
        }
        catch (Exception ex)
        {
            log($"关闭失败：{ex.Message}");
        }

        return Task.CompletedTask;
    }

    /// <summary>
    /// 修改模拟器配置。
    /// </summary>
    public void EditSimulator(
        LDPlayerManager? ldManager,
        SimulatorInfo? sim,
        Action<string> log)
    {
        log($"[调试] EditSimulator 开始执行，sim={sim?.Name ?? "null"}");

        if (ldManager == null || sim == null)
        {
            log("错误：参数无效");
            return;
        }

        var configWindow = new System.Windows.Window
        {
            Title = $"配置模拟器 - {sim.Name}",
            Width = 400,
            SizeToContent = System.Windows.SizeToContent.Height,
            WindowStartupLocation = System.Windows.WindowStartupLocation.CenterScreen,
            ResizeMode = System.Windows.ResizeMode.NoResize,
            WindowStyle = System.Windows.WindowStyle.SingleBorderWindow,
            Background = System.Windows.Media.Brushes.White
        };

        var grid = new WpfControls.Grid { Margin = new System.Windows.Thickness(20) };
        grid.RowDefinitions.Add(new WpfControls.RowDefinition { Height = new System.Windows.GridLength(0, System.Windows.GridUnitType.Auto) });
        grid.RowDefinitions.Add(new WpfControls.RowDefinition { Height = new System.Windows.GridLength(0, System.Windows.GridUnitType.Auto) });
        grid.RowDefinitions.Add(new WpfControls.RowDefinition { Height = new System.Windows.GridLength(0, System.Windows.GridUnitType.Auto) });
        grid.RowDefinitions.Add(new WpfControls.RowDefinition { Height = new System.Windows.GridLength(0, System.Windows.GridUnitType.Auto) });
        grid.RowDefinitions.Add(new WpfControls.RowDefinition { Height = new System.Windows.GridLength(0, System.Windows.GridUnitType.Auto) });

        var cpuLabel = new WpfControls.TextBlock { Text = "CPU 核心数:", Margin = new System.Windows.Thickness(0, 0, 0, 5) };
        var cpuCombo = new WpfControls.ComboBox { Margin = new System.Windows.Thickness(0, 0, 0, 15), SelectedIndex = 0 };
        cpuCombo.Items.Add("1 核");
        cpuCombo.Items.Add("2 核");
        cpuCombo.Items.Add("4 核");
        var cpuPanel = new WpfControls.StackPanel();
        cpuPanel.Children.Add(cpuLabel);
        cpuPanel.Children.Add(cpuCombo);
        WpfControls.Grid.SetRow(cpuPanel, 0);
        grid.Children.Add(cpuPanel);

        var memLabel = new WpfControls.TextBlock { Text = "内存大小 (MB):", Margin = new System.Windows.Thickness(0, 0, 0, 5) };
        var memCombo = new WpfControls.ComboBox { Margin = new System.Windows.Thickness(0, 0, 0, 15), SelectedIndex = 1 };
        memCombo.Items.Add("1024 MB");
        memCombo.Items.Add("2048 MB");
        memCombo.Items.Add("4096 MB");
        var memPanel = new WpfControls.StackPanel();
        memPanel.Children.Add(memLabel);
        memPanel.Children.Add(memCombo);
        WpfControls.Grid.SetRow(memPanel, 1);
        grid.Children.Add(memPanel);

        var resLabel = new WpfControls.TextBlock { Text = "分辨率:", Margin = new System.Windows.Thickness(0, 0, 0, 5) };
        var resCombo = new WpfControls.ComboBox { Margin = new System.Windows.Thickness(0, 0, 0, 15), SelectedIndex = 1 };
        resCombo.Items.Add("手机版 480x740 (DPI 120)");
        resCombo.Items.Add("手机版 400x800 (DPI 120)");
        resCombo.Items.Add("手机版 540x960 (DPI 240)");
        resCombo.Items.Add("手机版 720x1280 (DPI 320)");
        resCombo.Items.Add("手机版 1080x1920 (DPI 480)");
        var resPanel = new WpfControls.StackPanel();
        resPanel.Children.Add(resLabel);
        resPanel.Children.Add(resCombo);
        WpfControls.Grid.SetRow(resPanel, 2);
        grid.Children.Add(resPanel);

        var saveButton = new WpfControls.Button
        {
            Content = "保存配置",
            Height = 35,
            Margin = new System.Windows.Thickness(0, 10, 0, 0)
        };
        WpfControls.Grid.SetRow(saveButton, 4);
        grid.Children.Add(saveButton);

        configWindow.Content = grid;

        bool saved = false;
        saveButton.Click += (s, e) =>
        {
            saved = true;
            configWindow.Close();
        };

        configWindow.ShowDialog();
        if (!saved)
        {
            return;
        }

        try
        {
            int cpu = cpuCombo.SelectedIndex switch
            {
                0 => 1,
                1 => 2,
                2 => 4,
                _ => 1
            };

            int memory = memCombo.SelectedIndex switch
            {
                0 => 1024,
                1 => 2048,
                2 => 4096,
                _ => 2048
            };

            int w = 400;
            int h = 800;
            int dpi = 120;
            switch (resCombo.SelectedIndex)
            {
                case 0: w = 480; h = 740; dpi = 120; break;
                case 1: w = 400; h = 800; dpi = 120; break;
                case 2: w = 540; h = 960; dpi = 240; break;
                case 3: w = 720; h = 1280; dpi = 320; break;
                case 4: w = 1080; h = 1920; dpi = 480; break;
            }

            ldManager.ModifyCpuMemory(sim.Index, cpu, memory);
            log($"✓ 修改 {sim.Name} 配置：CPU {cpu}核, 内存 {memory}MB");

            ldManager.ModifyResolution(sim.Index, w, h, dpi);
            log($"✓ 修改 {sim.Name} 分辨率：{w}x{h} (DPI {dpi})");

            MessageBox.Show("配置已保存，重启模拟器生效。", "成功", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            log($"✗ 配置修改失败：{ex.Message}");
            MessageBox.Show($"配置修改失败：{ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    /// <summary>
    /// 删除单个模拟器。
    /// </summary>
    public void DeleteSimulator(
        LDPlayerManager? ldManager,
        SimulatorInfo? sim,
        Action<string> log,
        Action refreshSimulators)
    {
        log($"[调试] DeleteSimulator 开始执行，sim={sim?.Name ?? "null"}");

        if (ldManager == null || sim == null)
        {
            log("错误：参数无效");
            return;
        }

        var confirm = MessageBox.Show(
            $"确定要删除模拟器 \"{sim.Name}\" 吗？\n\n此操作将：\n• 删除模拟器配置\n• 清空所有数据文件\n• 无法恢复",
            "确认删除",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);

        if (confirm != System.Windows.MessageBoxResult.Yes)
        {
            return;
        }

        try
        {
            ldManager.RemoveSimulator(sim.Index);
            log($"✓ 删除模拟器：{sim.Name}（包含数据文件）");
            refreshSimulators();
        }
        catch (Exception ex)
        {
            log($"✗ 删除失败：{ex.Message}");
        }
    }

    /// <summary>
    /// 安装单个 APK。
    /// </summary>
    public async Task InstallApkAsync(
        LDPlayerManager? ldManager,
        SimulatorInfo? sim,
        Action<string> log)
    {
        if (ldManager == null || sim == null)
        {
            log("错误：参数无效");
            return;
        }

        using var dialog = new System.Windows.Forms.OpenFileDialog
        {
            Title = "选择 APK 文件",
            Filter = "APK 文件|*.apk|所有文件|*.*",
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.Desktop)
        };

        if (dialog.ShowDialog() != System.Windows.Forms.DialogResult.OK)
        {
            return;
        }

        string apkPath = dialog.FileName;
        log($"[调试] 准备为 {sim.Name} 安装 APK: {apkPath}");

        try
        {
            string? packageName = null;
            if (ldManager.TryGetPackageNameFromApk(apkPath, out string parsedPackage, out string parseDetail))
            {
                packageName = parsedPackage;
                log($"[调试] APK 包名：{packageName}");
            }
            else
            {
                log($"[调试] APK 包名解析失败，将仅依赖 adb 返回判断：{parseDetail}");
            }

            bool startedByMe = false;
            if (!sim.IsOnline)
            {
                log($"启动模拟器：{sim.Name}");
                await Task.Run(() => ldManager.Start(sim.Index));
                startedByMe = true;
            }

            log("等待 ADB 上线...");
            bool adbOk = await Task.Run(() => ldManager.WaitForAdbOnline(sim.Index, TimeSpan.FromMinutes(4)));
            if (!adbOk)
            {
                throw new Exception("等待 ADB 上线超时（device not found）");
            }

            log("等待系统启动完成...");
            bool bootOk = await Task.Run(() => ldManager.WaitForBootCompleted(sim.Index, TimeSpan.FromMinutes(8)));
            if (!bootOk)
            {
                throw new Exception("等待系统启动完成超时");
            }

            log($"安装 APK：{Path.GetFileName(apkPath)}...");
            string installDetail = string.Empty;
            bool installOk = await Task.Run(() => ldManager.InstallApkReplaceVerified(sim.Index, apkPath, packageName, out installDetail));
            if (!installOk)
            {
                throw new Exception(string.IsNullOrWhiteSpace(installDetail) ? "安装失败" : installDetail);
            }

            log($"✓ 安装成功：{sim.Name} - {Path.GetFileName(apkPath)}");

            if (!string.IsNullOrWhiteSpace(packageName))
            {
                bool isInstalled = ldManager.IsPackageInstalled(sim.Index, packageName);
                if (isInstalled)
                {
                    log($"✓ 校验通过：{sim.Name} 已安装 {packageName}");
                }
                else
                {
                    log($"⚠️ 校验警告：{sim.Name} 未检测到 {packageName}，但安装返回成功");
                }
            }

            MessageBox.Show(
                $"APK 安装成功！\n\n模拟器：{sim.Name}\n文件：{Path.GetFileName(apkPath)}{(packageName != null ? $"\n包名：{packageName}" : "")}",
                "完成",
                MessageBoxButton.OK,
                MessageBoxImage.Information);

            if (startedByMe)
            {
                await Task.Run(() => ldManager.Stop(sim.Index));
                log($"关闭模拟器：{sim.Name}");
            }
        }
        catch (Exception ex)
        {
            log($"✗ 安装失败：{sim.Name} - {ex.Message}");
            MessageBox.Show($"安装失败：{ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    /// <summary>
    /// 卸载单个应用。
    /// </summary>
    public void UninstallApk(
        LDPlayerManager? ldManager,
        SimulatorInfo? sim,
        Action<string> log)
    {
        if (ldManager == null || sim == null)
        {
            log("错误：参数无效");
            return;
        }

        string? packageName = ShowPackageInputDialog();
        if (string.IsNullOrWhiteSpace(packageName))
        {
            log("错误：包名不能为空");
            return;
        }

        log($"[调试] 准备从 {sim.Name} 卸载应用：{packageName}");
        try
        {
            ldManager.UninstallApp(sim.Index, packageName);
            log($"✓ 已从 {sim.Name} 卸载应用：{packageName}");
            MessageBox.Show("应用卸载成功！", "完成", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            log($"✗ 卸载失败：{ex.Message}");
            MessageBox.Show($"卸载失败：{ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private static void Post(SynchronizationContext? syncContext, Action action)
    {
        if (syncContext != null)
        {
            syncContext.Post(_ => action(), null);
        }
        else
        {
            var dispatcher = System.Windows.Application.Current?.Dispatcher;
            if (dispatcher != null && !dispatcher.CheckAccess())
            {
                dispatcher.BeginInvoke(action);
            }
            else
            {
                action();
            }
        }
    }

    private static string? ShowPackageInputDialog()
    {
        var inputBox = new System.Windows.Window
        {
            Title = "卸载应用",
            Width = 350,
            Height = 180,
            WindowStartupLocation = System.Windows.WindowStartupLocation.CenterScreen,
            ResizeMode = System.Windows.ResizeMode.NoResize
        };

        var grid = new WpfControls.Grid { Margin = new System.Windows.Thickness(20) };
        grid.RowDefinitions.Add(new WpfControls.RowDefinition { Height = new System.Windows.GridLength(0, System.Windows.GridUnitType.Auto) });
        grid.RowDefinitions.Add(new WpfControls.RowDefinition { Height = new System.Windows.GridLength(0, System.Windows.GridUnitType.Auto) });
        grid.RowDefinitions.Add(new WpfControls.RowDefinition { Height = new System.Windows.GridLength(0, System.Windows.GridUnitType.Auto) });

        var textBlock = new WpfControls.TextBlock
        {
            Text = "请输入应用包名：\n(例如：com.instagram.android)",
            FontSize = 13,
            Margin = new System.Windows.Thickness(0, 0, 0, 10)
        };

        var textBox = new WpfControls.TextBox
        {
            FontSize = 14,
            Padding = new System.Windows.Thickness(10)
        };

        var button = new WpfControls.Button
        {
            Content = "卸载",
            FontSize = 14,
            Padding = new System.Windows.Thickness(20, 8, 20, 8),
            Margin = new System.Windows.Thickness(0, 15, 0, 0),
            HorizontalAlignment = System.Windows.HorizontalAlignment.Right
        };

        WpfControls.Grid.SetRow(textBlock, 0);
        WpfControls.Grid.SetRow(textBox, 1);
        WpfControls.Grid.SetRow(button, 2);
        grid.Children.Add(textBlock);
        grid.Children.Add(textBox);
        grid.Children.Add(button);

        inputBox.Content = grid;
        textBox.Focus();

        bool? result = null;
        button.Click += (s, e) => { result = true; inputBox.Close(); };
        inputBox.Closed += (s, e) => { if (result != true) result = false; };
        inputBox.ShowDialog();

        if (result != true)
        {
            return null;
        }

        return textBox.Text.Trim();
    }
}
