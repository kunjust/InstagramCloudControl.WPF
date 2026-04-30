using System;
using System.Threading;

namespace InstagramCloudControl.WPF.Services;

/// <summary>
/// 环境初始化与检测工作流服务。
/// </summary>
internal sealed class EnvironmentWorkflowService
{
    /// <summary>
    /// 根据路径初始化 LDPlayer 管理器。
    /// </summary>
    public LDPlayerManager? InitializeManager(
        string? path,
        SynchronizationContext? syncContext,
        Action<string> log,
        Action loadSimulators)
    {
        log($"[调试] 路径变更：{path}");
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        var manager = new LDPlayerManager(path);
        log("[调试] LDPlayerManager 已初始化");

        System.Threading.Tasks.Task.Delay(500).ContinueWith(_ =>
        {
            if (manager.IsValid(out string _))
            {
                if (syncContext != null)
                {
                    syncContext.Post(__ => loadSimulators(), null);
                }
                else
                {
                    var dispatcher = System.Windows.Application.Current?.Dispatcher;
                    if (dispatcher != null && !dispatcher.CheckAccess())
                    {
                        dispatcher.BeginInvoke(loadSimulators);
                    }
                    else
                    {
                        loadSimulators();
                    }
                }
            }
        });

        return manager;
    }

    /// <summary>
    /// 检查环境。
    /// </summary>
    public void CheckEnvironment(
        LDPlayerManager? ldManager,
        string ldPlayerPath,
        Action<string> log,
        Action<string, bool> applyStatus,
        Action loadSimulators)
    {
        log($"[调试] CheckEnvironment 开始执行，_ldManager={(ldManager == null ? "null" : "ok")}");
        log($"[调试] LdPlayerPath={ldPlayerPath}");

        if (ldManager == null)
        {
            applyStatus("请先设置雷电模拟器路径", false);
            return;
        }

        if (ldManager.IsValid(out string message))
        {
            applyStatus(message, true);
            loadSimulators();
        }
        else
        {
            applyStatus($"环境检测失败：{message}", false);
        }
    }

    /// <summary>
    /// 后台检查环境。
    /// </summary>
    public void CheckEnvironmentAsync(
        LDPlayerManager? ldManager,
        SynchronizationContext? syncContext,
        Action<string, bool> applyStatus,
        Action loadSimulators)
    {
        System.Threading.Tasks.Task.Delay(500).ContinueWith(_ =>
        {
            if (ldManager != null && ldManager.IsValid(out string msg))
            {
                if (syncContext != null)
                {
                    syncContext.Post(__ =>
                    {
                        applyStatus(msg, true);
                        loadSimulators();
                    }, null);
                }
                else
                {
                    var dispatcher = System.Windows.Application.Current?.Dispatcher;
                    if (dispatcher != null && !dispatcher.CheckAccess())
                    {
                        dispatcher.BeginInvoke(() =>
                        {
                            applyStatus(msg, true);
                            loadSimulators();
                        });
                    }
                    else
                    {
                        applyStatus(msg, true);
                        loadSimulators();
                    }
                }
            }
        });
    }

    /// <summary>
    /// 选择路径。
    /// </summary>
    public string? BrowsePath(string currentPath)
    {
        using var dialog = new System.Windows.Forms.FolderBrowserDialog
        {
            Description = "选择雷电模拟器安装目录",
            UseDescriptionForTitle = true,
            SelectedPath = currentPath
        };

        return dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK
            ? dialog.SelectedPath
            : null;
    }
}
