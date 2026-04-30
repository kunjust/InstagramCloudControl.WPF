using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using InstagramCloudControl.WPF.Models;
using InstagramCloudControl.WPF.ViewModels;
using MessageBox = System.Windows.MessageBox;
using MessageBoxButton = System.Windows.MessageBoxButton;
using MessageBoxImage = System.Windows.MessageBoxImage;
using WpfControls = System.Windows.Controls;

namespace InstagramCloudControl.WPF.Services;

/// <summary>
/// 模拟器批量操作工作流服务。
/// </summary>
internal sealed class SimulatorBatchWorkflowService
{
    /// <summary>
    /// 批量添加模拟器。
    /// </summary>
    public async Task AddSimulatorsBatchAsync(
        LDPlayerManager? ldManager,
        string ldPlayerPath,
        IReadOnlyCollection<SimulatorInfo> simulators,
        BusyStateViewModel busyState,
        SynchronizationContext? syncContext,
        Action<string> log,
        Action refreshSimulators)
    {
        log($"[调试] AddSimulatorsBatch 开始执行，_ldManager={(ldManager == null ? "null" : "ok")}");
        log($"[调试] LDPlayer 路径：{ldPlayerPath}");

        if (ldManager == null)
        {
            log("错误：请先设置雷电模拟器路径");
            MessageBox.Show("请先设置雷电模拟器路径", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        try
        {
            int? count = ShowAddCountDialog();
            if (!count.HasValue)
            {
                return;
            }

            if (count.Value > 20)
            {
                log("警告：单次添加数量过多");
                var confirm = MessageBox.Show($"确定要添加 {count.Value} 台模拟器吗？", "确认", MessageBoxButton.YesNo, MessageBoxImage.Question);
                if (confirm != System.Windows.MessageBoxResult.Yes)
                {
                    return;
                }
            }

            if (!Directory.Exists(ldPlayerPath))
            {
                log($"错误：路径不存在 - {ldPlayerPath}");
                MessageBox.Show($"路径不存在：{ldPlayerPath}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            string consolePath = Path.Combine(ldPlayerPath, "dnconsole.exe");
            if (!File.Exists(consolePath))
            {
                consolePath = Path.Combine(ldPlayerPath, "ldconsole.exe");
                if (!File.Exists(consolePath))
                {
                    log("错误：未找到控制台程序 (dnconsole.exe 或 ldconsole.exe)");
                    MessageBox.Show("未找到雷电控制台程序，请检查路径是否正确", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }
            }

            log($"[调试] 控制台程序：{consolePath}");

            busyState.IsBusy = true;
            busyState.ProgressMax = count.Value;
            busyState.ProgressValue = 0;
            busyState.ProgressMessage = "正在批量添加模拟器...";

            int successCount = 0;
            int currentBaseCount = simulators.Count;
            int maxSuffix = 0;
            foreach (var sim in simulators)
            {
                if (sim.Name.StartsWith("IG_") && int.TryParse(sim.Name.Substring(3), out int suffix) && suffix > maxSuffix)
                {
                    maxSuffix = suffix;
                }
            }

            if (maxSuffix == 0)
            {
                maxSuffix = currentBaseCount;
            }

            await Task.Run(() =>
            {
                for (int i = 0; i < count.Value; i++)
                {
                    string name = $"IG_{maxSuffix + i + 1:D2}";
                    Post(syncContext, () => log($"[调试] 尝试创建：{name}"));
                    try
                    {
                        ldManager.AddSimulator(name);
                        Post(syncContext, () => log($"✓ 创建模拟器：{name}"));
                        successCount++;
                    }
                    catch (Exception ex)
                    {
                        Post(syncContext, () => log($"✗ 创建失败 {name}：{ex.Message}"));
                    }

                    Post(syncContext, () => busyState.ProgressValue++);
                }
            });

            refreshSimulators();
            log($"✓ 批量创建完成，成功 {successCount}/{count.Value} 台");
            MessageBox.Show($"成功创建 {successCount} 台模拟器", "完成", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            log($"✗ 批量创建失败：{ex.Message}");
            MessageBox.Show($"操作失败：{ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            busyState.IsBusy = false;
            busyState.ProgressMessage = string.Empty;
        }
    }

    /// <summary>
    /// 批量启动模拟器。
    /// </summary>
    public async Task StartAllAsync(
        LDPlayerManager? ldManager,
        int simulatorCount,
        BusyStateViewModel busyState,
        SynchronizationContext? syncContext,
        Action<string> log,
        Action refreshSimulators)
    {
        log($"[调试] StartAll 开始执行，_ldManager={(ldManager == null ? "null" : "ok")}");

        if (ldManager == null)
        {
            log("错误：请先设置雷电模拟器路径");
            return;
        }

        try
        {
            busyState.IsBusy = true;
            busyState.ProgressMessage = "正在批量启动模拟器...";
            busyState.ProgressMax = simulatorCount;
            busyState.ProgressValue = 0;

            await Task.Run(() =>
            {
                var list = ldManager.GetSimulatorList();
                foreach (var (index, _, _) in list)
                {
                    ldManager.Start(index);
                    Thread.Sleep(200);
                    Post(syncContext, () => busyState.ProgressValue++);
                }

                Thread.Sleep(1000);
            });

            log("批量启动指令已发送...");
            await Task.Delay(5000);
            refreshSimulators();
            log("[调试] 批量启动后状态刷新完成");
        }
        catch (Exception ex)
        {
            log($"批量启动失败：{ex.Message}");
        }
        finally
        {
            busyState.IsBusy = false;
            busyState.ProgressMessage = string.Empty;
        }
    }

    /// <summary>
    /// 批量关闭模拟器。
    /// </summary>
    public async Task StopAllAsync(
        LDPlayerManager? ldManager,
        BusyStateViewModel busyState,
        Action<string> log,
        Action refreshSimulators)
    {
        log($"[调试] StopAll 开始执行，_ldManager={(ldManager == null ? "null" : "ok")}");

        if (ldManager == null)
        {
            log("错误：请先设置雷电模拟器路径");
            return;
        }

        try
        {
            busyState.IsBusy = true;
            busyState.ProgressMessage = "正在批量关闭模拟器...";
            busyState.ProgressMax = 100;
            busyState.ProgressValue = 50;

            await Task.Run(ldManager.StopAll);

            log("批量关闭所有模拟器...");
            busyState.ProgressValue = 100;
            await Task.Delay(500);
            refreshSimulators();
        }
        catch (Exception ex)
        {
            log($"批量关闭失败：{ex.Message}");
        }
        finally
        {
            busyState.IsBusy = false;
            busyState.ProgressMessage = string.Empty;
        }
    }

    /// <summary>
    /// 批量删除模拟器。
    /// </summary>
    public async Task DeleteAllAsync(
        LDPlayerManager? ldManager,
        IReadOnlyCollection<SimulatorInfo> simulators,
        int totalCount,
        BusyStateViewModel busyState,
        SynchronizationContext? syncContext,
        Action<string> log,
        Action refreshSimulators)
    {
        log($"[调试] DeleteAll 开始执行，总数={totalCount}");

        if (ldManager == null || totalCount == 0)
        {
            log("错误：没有可删除的设备");
            return;
        }

        try
        {
            var indexes = simulators.Select(s => s.Index).Reverse().ToList();
            busyState.IsBusy = true;
            busyState.ProgressMax = indexes.Count;
            busyState.ProgressValue = 0;
            busyState.ProgressMessage = "正在批量删除模拟器...";

            int successCount = 0;
            int total = indexes.Count;

            await Task.Run(() =>
            {
                foreach (var index in indexes)
                {
                    try
                    {
                        ldManager.RemoveSimulator(index);
                        successCount++;
                        Post(syncContext, () => log($"✓ 删除模拟器：{index}"));
                    }
                    catch (Exception ex)
                    {
                        Post(syncContext, () => log($"✗ 删除模拟器 {index} 失败：{ex.Message}"));
                    }

                    Post(syncContext, () => busyState.ProgressValue++);
                }
            });

            refreshSimulators();
            log($"✓ 批量删除完成，成功 {successCount}/{total} 台");
            MessageBox.Show($"成功删除 {successCount} 台设备", "完成", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            log($"✗ 批量删除失败：{ex.Message}");
            MessageBox.Show($"删除失败：{ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            busyState.IsBusy = false;
            busyState.ProgressMessage = string.Empty;
        }
    }

    /// <summary>
    /// 复制模拟器。
    /// </summary>
    public async Task CopySimulatorAsync(
        LDPlayerManager? ldManager,
        IReadOnlyCollection<SimulatorInfo> simulators,
        BusyStateViewModel busyState,
        SynchronizationContext? syncContext,
        Action<string> log,
        Action refreshSimulators)
    {
        if (ldManager == null)
        {
            log("错误：请先设置雷电模拟器路径");
            return;
        }

        var options = simulators
            .OrderBy(s => s.Index)
            .Select(s => new CopySourceOption(s))
            .ToList();

        if (options.Count == 0)
        {
            log("错误：未检测到模拟器");
            MessageBox.Show("未检测到模拟器，请先刷新列表。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var dialogResult = ShowCopyDialog(options);
        if (dialogResult == null)
        {
            return;
        }

        var selected = dialogResult.Selected;
        string baseName = dialogResult.BaseName;
        int copyCount = dialogResult.CopyCount;
        int parallelism = dialogResult.Parallelism;

        var existingNames = new HashSet<string>(simulators.Select(s => s.Name), StringComparer.OrdinalIgnoreCase);
        var namesToCreate = new List<string>();
        for (int i = 1; i <= copyCount; i++)
        {
            string candidateBase = copyCount == 1 ? baseName : $"{baseName}_{i}";
            string candidate = candidateBase;
            int suffix = 1;
            while (existingNames.Contains(candidate))
            {
                candidate = $"{candidateBase}_{suffix}";
                suffix++;
            }

            existingNames.Add(candidate);
            namesToCreate.Add(candidate);
        }

        busyState.IsBusy = true;
        busyState.ProgressMax = namesToCreate.Count;
        busyState.ProgressValue = 0;
        busyState.ProgressMessage = "正在复制模拟器...";
        try
        {
            log($"开始复制：来源 {selected.Sim.Name}({selected.Sim.Index})，数量 {namesToCreate.Count}，并发 {parallelism}");

            var semaphore = new SemaphoreSlim(parallelism, parallelism);
            int completed = 0;

            var tasks = namesToCreate.Select(async name =>
            {
                await semaphore.WaitAsync();
                try
                {
                    Post(syncContext, () => log($"复制中：{name}"));
                    await Task.Run(() => ldManager.CopySimulator(name, selected.Sim.Index));
                }
                finally
                {
                    semaphore.Release();
                    int value = Interlocked.Increment(ref completed);
                    Post(syncContext, () => busyState.ProgressValue = value);
                }
            }).ToList();

            await Task.WhenAll(tasks);
            semaphore.Dispose();

            refreshSimulators();
            log("✓ 复制指令已发送，列表已刷新");
            MessageBox.Show(
                $"复制完成！\n\n来源：{selected.Sim.Name}\n数量：{namesToCreate.Count}\n名称：{namesToCreate.First()} {(namesToCreate.Count > 1 ? $"... {namesToCreate.Last()}" : string.Empty)}",
                "完成",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            log($"✗ 复制失败：{ex.Message}");
            MessageBox.Show($"复制失败：{ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            busyState.IsBusy = false;
            busyState.ProgressMessage = string.Empty;
        }
    }

    /// <summary>
    /// 批量安装 APK。
    /// </summary>
    public async Task BatchInstallApkAsync(
        LDPlayerManager? ldManager,
        IReadOnlyCollection<SimulatorInfo> simulators,
        BusyStateViewModel busyState,
        SynchronizationContext? syncContext,
        Action<string> log,
        Action refreshSimulators)
    {
        if (ldManager == null)
        {
            log("错误：请先设置雷电模拟器路径");
            return;
        }

        using var dialog = new System.Windows.Forms.OpenFileDialog
        {
            Title = "选择要批量安装的 APK 文件",
            Filter = "APK 文件|*.apk|所有文件|*.*",
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.Desktop)
        };

        if (dialog.ShowDialog() != System.Windows.Forms.DialogResult.OK)
        {
            return;
        }

        string apkPath = dialog.FileName;
        if (!File.Exists(apkPath))
        {
            log("错误：APK 文件不存在");
            return;
        }

        string? packageName = null;
        if (ldManager.TryGetPackageNameFromApk(apkPath, out string parsedPackage, out string parseDetail))
        {
            packageName = parsedPackage;
            log($"[调试] APK 包名解析成功：{packageName}");
        }
        else
        {
            log($"[调试] APK 包名解析失败，将仅依据 adb 返回判断安装是否成功：{parseDetail}");
        }

        var targets = simulators
            .Where(s => !s.IsOnline)
            .OrderBy(s => s.Index)
            .ToList();

        if (targets.Count == 0)
        {
            log("没有可安装的模拟器：当前所有模拟器都在运行中");
            return;
        }

        busyState.IsBusy = true;
        busyState.ProgressMax = targets.Count;
        busyState.ProgressValue = 0;
        busyState.ProgressMessage = "正在批量安装 APK...";

        int successCount = 0;
        int failCount = 0;
        var failedNames = new ConcurrentBag<string>();

        try
        {
            log($"开始批量安装：{Path.GetFileName(apkPath)}，目标 {targets.Count} 台（每批 5 台）");

            const int batchSize = 5;
            for (int offset = 0; offset < targets.Count; offset += batchSize)
            {
                var batch = targets.Skip(offset).Take(batchSize).ToList();
                log($"开始第 {offset / batchSize + 1} 批：{batch.Count} 台");

                var batchTasks = batch.Select(async sim =>
                {
                    bool installedOk = false;
                    try
                    {
                        Post(syncContext, () => log($"启动模拟器：{sim.Name}"));
                        await Task.Run(() => ldManager.Start(sim.Index));
                        await Task.Delay(2000);

                        bool adbOk = await Task.Run(() => ldManager.WaitForAdbOnline(sim.Index, TimeSpan.FromMinutes(4)));
                        if (!adbOk)
                        {
                            throw new Exception("等待 ADB 上线超时（device not found）");
                        }

                        bool bootOk = await Task.Run(() => ldManager.WaitForBootCompleted(sim.Index, TimeSpan.FromMinutes(8)));
                        if (!bootOk)
                        {
                            throw new Exception("等待系统启动完成超时");
                        }

                        string lastDetail = string.Empty;
                        for (int attempt = 1; attempt <= 3; attempt++)
                        {
                            int attemptLocal = attempt;
                            Post(syncContext, () => log($"安装中：{sim.Name}（第 {attemptLocal}/3 次）"));

                            bool ok = await Task.Run(() => ldManager.InstallApkReplaceVerified(sim.Index, apkPath, packageName, out lastDetail));
                            if (ok)
                            {
                                installedOk = true;
                                break;
                            }

                            Post(syncContext, () => log($"[调试] 安装未通过校验：{sim.Name} - {lastDetail}"));
                            await Task.Delay(2500);
                        }

                        if (!installedOk)
                        {
                            throw new Exception(string.IsNullOrWhiteSpace(lastDetail) ? "安装校验失败" : lastDetail);
                        }

                        Interlocked.Increment(ref successCount);
                        Post(syncContext, () => log($"✓ 安装成功：{sim.Name}"));
                    }
                    catch (Exception ex)
                    {
                        Interlocked.Increment(ref failCount);
                        failedNames.Add(sim.Name);
                        Post(syncContext, () => log($"✗ 安装失败：{sim.Name} - {ex.Message}"));
                    }
                    finally
                    {
                        try
                        {
                            await Task.Run(() => ldManager.Stop(sim.Index));
                            Post(syncContext, () => log($"关闭模拟器：{sim.Name}"));
                        }
                        catch (Exception ex)
                        {
                            Post(syncContext, () => log($"警告：关闭失败 {sim.Name} - {ex.Message}"));
                        }

                        Post(syncContext, () => busyState.ProgressValue++);
                    }
                }).ToList();

                await Task.WhenAll(batchTasks);
                if (failCount > 0)
                {
                    log("检测到失败，暂停后续批次以防止继续占用资源。");
                    break;
                }
            }

            string failedList = failedNames.Count == 0 ? string.Empty : "\n失败设备：\n" + string.Join("\n", failedNames.Distinct());
            log($"✓ 批量安装结束：成功 {successCount}，失败 {failCount}");
            MessageBox.Show(
                $"批量安装结束\n成功：{successCount}\n失败：{failCount}{failedList}",
                "完成",
                MessageBoxButton.OK,
                failCount == 0 ? MessageBoxImage.Information : MessageBoxImage.Warning);
        }
        catch (Exception ex)
        {
            log($"✗ 批量安装异常：{ex.Message}");
            MessageBox.Show($"批量安装失败：{ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            busyState.IsBusy = false;
            busyState.ProgressMessage = string.Empty;
            refreshSimulators();
        }
    }

    private static void Post(SynchronizationContext? syncContext, Action action)
    {
        if (syncContext == null)
        {
            action();
            return;
        }

        syncContext.Post(_ => action(), null);
    }

    private static int? ShowAddCountDialog()
    {
        var inputDialog = new System.Windows.Window
        {
            Title = "添加模拟器",
            Width = 350,
            SizeToContent = System.Windows.SizeToContent.Height,
            WindowStartupLocation = System.Windows.WindowStartupLocation.CenterScreen,
            ResizeMode = System.Windows.ResizeMode.NoResize,
            WindowStyle = System.Windows.WindowStyle.SingleBorderWindow,
            Background = System.Windows.Media.Brushes.White
        };

        var grid = new WpfControls.Grid { Margin = new System.Windows.Thickness(20) };
        var textBlock = new WpfControls.TextBlock
        {
            Text = "请输入要添加的模拟器数量：",
            FontSize = 14,
            Margin = new System.Windows.Thickness(0, 0, 0, 10),
            TextWrapping = System.Windows.TextWrapping.Wrap
        };
        var textBox = new WpfControls.TextBox
        {
            FontSize = 16,
            Padding = new System.Windows.Thickness(5),
            Height = 35,
            VerticalContentAlignment = System.Windows.VerticalAlignment.Center,
            Text = "5"
        };
        var button = new WpfControls.Button
        {
            Content = "确定",
            FontSize = 14,
            Padding = new System.Windows.Thickness(20, 8, 20, 8),
            Margin = new System.Windows.Thickness(0, 20, 0, 0),
            HorizontalAlignment = System.Windows.HorizontalAlignment.Right,
            Height = 35
        };

        grid.RowDefinitions.Add(new WpfControls.RowDefinition { Height = new System.Windows.GridLength(0, System.Windows.GridUnitType.Auto) });
        grid.RowDefinitions.Add(new WpfControls.RowDefinition { Height = new System.Windows.GridLength(0, System.Windows.GridUnitType.Auto) });
        grid.RowDefinitions.Add(new WpfControls.RowDefinition { Height = new System.Windows.GridLength(0, System.Windows.GridUnitType.Auto) });
        WpfControls.Grid.SetRow(textBlock, 0);
        WpfControls.Grid.SetRow(textBox, 1);
        WpfControls.Grid.SetRow(button, 2);
        grid.Children.Add(textBlock);
        grid.Children.Add(textBox);
        grid.Children.Add(button);
        inputDialog.Content = grid;
        textBox.Focus();

        bool? result = null;
        button.Click += (s, e) => { result = true; inputDialog.Close(); };
        inputDialog.Closed += (s, e) => { if (result != true) result = false; };
        inputDialog.ShowDialog();

        if (result != true)
        {
            return null;
        }

        if (!int.TryParse(textBox.Text, out int count) || count <= 0)
        {
            MessageBox.Show("请输入有效的数字（大于 0）", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
            return null;
        }

        return count;
    }

    private static CopyDialogResult? ShowCopyDialog(List<CopySourceOption> options)
    {
        var window = new System.Windows.Window
        {
            Title = "复制模拟器",
            Width = 420,
            Height = 390,
            WindowStartupLocation = System.Windows.WindowStartupLocation.CenterScreen,
            ResizeMode = System.Windows.ResizeMode.NoResize
        };

        var grid = new WpfControls.Grid { Margin = new System.Windows.Thickness(20) };
        for (int i = 0; i < 8; i++)
        {
            grid.RowDefinitions.Add(new WpfControls.RowDefinition { Height = new System.Windows.GridLength(0, System.Windows.GridUnitType.Auto) });
        }

        var sourceLabel = new WpfControls.TextBlock { Text = "请选择要复制的模拟器：", FontSize = 13, Margin = new System.Windows.Thickness(0, 0, 0, 8) };
        var sourceCombo = new WpfControls.ComboBox { ItemsSource = options, SelectedIndex = -1, FontSize = 13, Margin = new System.Windows.Thickness(0, 0, 0, 12) };
        var nameLabel = new WpfControls.TextBlock { Text = "新模拟器名称：", FontSize = 13, Margin = new System.Windows.Thickness(0, 0, 0, 8) };
        var nameBox = new WpfControls.TextBox { FontSize = 14, Padding = new System.Windows.Thickness(10), Margin = new System.Windows.Thickness(0, 0, 0, 12) };
        var countLabel = new WpfControls.TextBlock { Text = "复制数量：", FontSize = 13, Margin = new System.Windows.Thickness(0, 0, 0, 8) };
        var countBox = new WpfControls.TextBox { FontSize = 14, Padding = new System.Windows.Thickness(10), Text = "1", Margin = new System.Windows.Thickness(0, 0, 0, 12) };
        var parallelLabel = new WpfControls.TextBlock { Text = "并发数（越大越吃资源）：", FontSize = 13, Margin = new System.Windows.Thickness(0, 0, 0, 8) };
        var parallelBox = new WpfControls.TextBox { FontSize = 14, Padding = new System.Windows.Thickness(10), Text = "1" };

        sourceCombo.SelectionChanged += (s, e) =>
        {
            if (sourceCombo.SelectedItem is CopySourceOption opt)
            {
                nameBox.Text = $"{opt.Sim.Name}_copy";
                nameBox.CaretIndex = nameBox.Text.Length;
            }
        };

        var copyButton = new WpfControls.Button
        {
            Content = "开始复制",
            FontSize = 14,
            Padding = new System.Windows.Thickness(20, 8, 20, 8),
            Margin = new System.Windows.Thickness(0, 16, 0, 0),
            HorizontalAlignment = System.Windows.HorizontalAlignment.Right
        };

        WpfControls.Grid.SetRow(sourceLabel, 0);
        WpfControls.Grid.SetRow(sourceCombo, 1);
        WpfControls.Grid.SetRow(nameLabel, 2);
        WpfControls.Grid.SetRow(nameBox, 3);
        WpfControls.Grid.SetRow(countLabel, 4);
        WpfControls.Grid.SetRow(countBox, 5);
        WpfControls.Grid.SetRow(parallelLabel, 6);
        WpfControls.Grid.SetRow(parallelBox, 7);

        grid.Children.Add(sourceLabel);
        grid.Children.Add(sourceCombo);
        grid.Children.Add(nameLabel);
        grid.Children.Add(nameBox);
        grid.Children.Add(countLabel);
        grid.Children.Add(countBox);
        grid.Children.Add(parallelLabel);
        grid.Children.Add(parallelBox);

        var dock = new WpfControls.DockPanel { LastChildFill = false };
        WpfControls.DockPanel.SetDock(copyButton, WpfControls.Dock.Bottom);
        dock.Children.Add(copyButton);
        dock.Children.Add(grid);
        window.Content = dock;

        bool? confirmed = null;
        copyButton.Click += (s, e) => { confirmed = true; window.Close(); };
        window.Closed += (s, e) => { if (confirmed != true) confirmed = false; };

        window.ShowDialog();
        if (confirmed != true)
        {
            return null;
        }

        if (sourceCombo.SelectedItem is not CopySourceOption selected)
        {
            MessageBox.Show("请先选择需要复制的模拟器。", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return null;
        }

        string baseName = nameBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(baseName))
        {
            MessageBox.Show("新模拟器名称不能为空。", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return null;
        }

        if (!int.TryParse(countBox.Text.Trim(), out int copyCount) || copyCount <= 0)
        {
            MessageBox.Show("复制数量必须是大于 0 的整数。", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return null;
        }

        if (copyCount > 20)
        {
            MessageBox.Show("复制数量过大（最大 20）。", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return null;
        }

        if (!int.TryParse(parallelBox.Text.Trim(), out int parallelism) || parallelism <= 0)
        {
            MessageBox.Show("并发数必须是大于 0 的整数。", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return null;
        }

        if (parallelism > 3)
        {
            MessageBox.Show("并发数过大（最大 3）。", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return null;
        }

        return new CopyDialogResult(selected, baseName, copyCount, parallelism);
    }

    private sealed class CopySourceOption
    {
        public CopySourceOption(SimulatorInfo sim)
        {
            Sim = sim;
            Display = $"[{sim.Index}] {sim.Name}";
        }

        public SimulatorInfo Sim { get; }

        public string Display { get; }

        public override string ToString()
        {
            return Display;
        }
    }

    private sealed record CopyDialogResult(CopySourceOption Selected, string BaseName, int CopyCount, int Parallelism);
}
