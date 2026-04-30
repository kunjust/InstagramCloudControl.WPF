using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using InstagramCloudControl.WPF.Models;
using InstagramCloudControl.WPF.Services;
using Microsoft.Win32;

namespace InstagramCloudControl.WPF.ViewModels;

/// <summary>
/// 主窗口 ViewModel
/// </summary>
public partial class MainWindowViewModel : ObservableObject
{
    private LDPlayerManager? _ldManager;
    private readonly EnvironmentPanelViewModel _environmentPanel;
    private readonly LogPanelViewModel _logPanel;
    private readonly StatisticsPanelViewModel _statisticsPanel;
    private readonly BusyStateViewModel _busyState;
    private readonly SimulatorListViewModel _simulatorList;
    private readonly SimulatorBatchWorkflowService _simulatorBatchWorkflow;
    private readonly SimulatorDeviceWorkflowService _simulatorDeviceWorkflow;
    private readonly EnvironmentWorkflowService _environmentWorkflow;
    private readonly MainWindowNavigationService _navigationService;

    [RelayCommand]
    private void OpenEmailManagement()
    {
        _navigationService.OpenEmailManagement();
    }

    [RelayCommand]
    private void OpenApi2Management()
    {
        _navigationService.OpenApi2Management();
    }

    private readonly System.Windows.Threading.DispatcherTimer _statisticsTimer;

    private System.Threading.SynchronizationContext? _syncContext;
    private System.Windows.Threading.DispatcherTimer? _statusTimer;

    /// <summary>
    /// 构造函数
    /// </summary>
    public MainWindowViewModel()
    {
        _environmentPanel = new EnvironmentPanelViewModel();
        _logPanel = new LogPanelViewModel();
        _statisticsPanel = new StatisticsPanelViewModel(new StatisticsService());
        _busyState = new BusyStateViewModel();
        _simulatorList = new SimulatorListViewModel();
        _simulatorBatchWorkflow = new SimulatorBatchWorkflowService();
        _simulatorDeviceWorkflow = new SimulatorDeviceWorkflowService();
        _environmentWorkflow = new EnvironmentWorkflowService();
        _navigationService = new MainWindowNavigationService();

        // 捕获 UI 线程的同步上下文
        _syncContext = System.Threading.SynchronizationContext.Current;

        _environmentPanel.PropertyChanged += EnvironmentPanelOnPropertyChanged;
        _logPanel.PropertyChanged += LogPanelOnPropertyChanged;
        _statisticsPanel.PropertyChanged += StatisticsPanelOnPropertyChanged;
        _busyState.PropertyChanged += BusyStateOnPropertyChanged;
        _simulatorList.PropertyChanged += SimulatorListOnPropertyChanged;

        // 设置默认路径，这会触发环境初始化
        LdPlayerPath = @"C:\leidian\LDPlayer9";

        // 初始化定时器，每 5 秒刷新一次状态（原来 3 秒，优化性能）
        _statusTimer = new System.Windows.Threading.DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(5)
        };
        _statusTimer.Tick += (s, e) =>
        {
            if (Simulators.Count > 10)
            {
                if ((DateTime.Now.Second % 10) == 0)
                {
                    LoadSimulatorsInternal(true);
                }
            }
            else
            {
                LoadSimulatorsInternal(true);
            }
        };
        _statusTimer.Start();

        // 初始化统计更新定时器（每 5 秒更新一次）
        _statisticsTimer = new System.Windows.Threading.DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(5)
        };
        _statisticsTimer.Tick += (s, e) => UpdateStatistics();
        _statisticsTimer.Start();

        // 在日志面板等依赖完成初始化后，再注册到全局会话，避免启动日志回灌时出现空引用。
        AppSession.Instance.MainViewModel = this;

        UpdateStatistics();
    }

    /// <summary>
    /// 日志文本（用于显示）
    /// </summary>
    public string LogsText => string.Join("\n", Logs);

    /// <summary>
    /// 雷电路径。
    /// </summary>
    public string LdPlayerPath
    {
        get => _environmentPanel.LdPlayerPath;
        set => _environmentPanel.LdPlayerPath = value;
    }

    /// <summary>
    /// 状态提示文案。
    /// </summary>
    public string StatusMessage
    {
        get => _environmentPanel.StatusMessage;
        set => _environmentPanel.StatusMessage = value;
    }

    /// <summary>
    /// 环境是否有效。
    /// </summary>
    public bool IsEnvironmentValid
    {
        get => _environmentPanel.IsEnvironmentValid;
        set => _environmentPanel.IsEnvironmentValid = value;
    }

    /// <summary>
    /// API 注册 IP 地址。
    /// </summary>
    public string ApiIpAddress
    {
        get => _environmentPanel.ApiIpAddress;
        set => _environmentPanel.ApiIpAddress = value;
    }

    /// <summary>
    /// 日志集合。
    /// </summary>
    public ObservableCollection<string> Logs => _logPanel.Logs;

    /// <summary>
    /// 模拟器集合。
    /// </summary>
    public ObservableCollection<SimulatorInfo> Simulators => _simulatorList.Simulators;

    /// <summary>
    /// 模拟器视图。
    /// </summary>
    public System.ComponentModel.ICollectionView SimulatorsView => _simulatorList.SimulatorsView;

    /// <summary>
    /// 在线设备数。
    /// </summary>
    public int OnlineCount => _simulatorList.OnlineCount;

    /// <summary>
    /// 设备总数。
    /// </summary>
    public int TotalCount => _simulatorList.TotalCount;

    /// <summary>
    /// 搜索文本。
    /// </summary>
    public string SearchText
    {
        get => _simulatorList.SearchText;
        set => _simulatorList.SearchText = value;
    }

    /// <summary>
    /// 邮箱总数。
    /// </summary>
    public int EmailTotalCount => _statisticsPanel.EmailTotalCount;

    /// <summary>
    /// 可用邮箱数。
    /// </summary>
    public int EmailActiveCount => _statisticsPanel.EmailActiveCount;

    /// <summary>
    /// 已用邮箱数。
    /// </summary>
    public int EmailUsedCount => _statisticsPanel.EmailUsedCount;

    /// <summary>
    /// Instagram 成功数。
    /// </summary>
    public int InstagramSuccessCount => _statisticsPanel.InstagramSuccessCount;

    /// <summary>
    /// Instagram 待处理数。
    /// </summary>
    public int InstagramPendingCount => _statisticsPanel.InstagramPendingCount;

    /// <summary>
    /// 对标数量。
    /// </summary>
    public int UserIdCount => _statisticsPanel.UserIdCount;

    /// <summary>
    /// 统计更新时间。
    /// </summary>
    public string StatisticsUpdateTime => _statisticsPanel.StatisticsUpdateTime;

    /// <summary>
    /// 是否忙碌。
    /// </summary>
    public bool IsBusy
    {
        get => _busyState.IsBusy;
        set => _busyState.IsBusy = value;
    }

    /// <summary>
    /// 当前进度值。
    /// </summary>
    public int ProgressValue
    {
        get => _busyState.ProgressValue;
        set => _busyState.ProgressValue = value;
    }

    /// <summary>
    /// 进度最大值。
    /// </summary>
    public int ProgressMax
    {
        get => _busyState.ProgressMax;
        set => _busyState.ProgressMax = value;
    }

    /// <summary>
    /// 进度提示文案。
    /// </summary>
    public string ProgressMessage
    {
        get => _busyState.ProgressMessage;
        set => _busyState.ProgressMessage = value;
    }

    /// <summary>
    /// 初始化 LDPlayer 管理器
    /// </summary>
    private void HandleLdPlayerPathChanged(string value)
    {
        _ldManager = _environmentWorkflow.InitializeManager(
            value,
            _syncContext,
            Log,
            () => LoadSimulatorsInternal(false));
    }

    private void EnvironmentPanelOnPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(EnvironmentPanelViewModel.LdPlayerPath):
                OnPropertyChanged(nameof(LdPlayerPath));
                HandleLdPlayerPathChanged(_environmentPanel.LdPlayerPath);
                break;
            case nameof(EnvironmentPanelViewModel.StatusMessage):
                OnPropertyChanged(nameof(StatusMessage));
                break;
            case nameof(EnvironmentPanelViewModel.IsEnvironmentValid):
                OnPropertyChanged(nameof(IsEnvironmentValid));
                break;
            case nameof(EnvironmentPanelViewModel.ApiIpAddress):
                OnPropertyChanged(nameof(ApiIpAddress));
                break;
        }
    }

    /// <summary>
    /// 检查环境
    /// </summary>
    [RelayCommand]
    private void CheckEnvironment()
    {
        _environmentWorkflow.CheckEnvironment(
            _ldManager,
            LdPlayerPath,
            Log,
            (message, isValid) =>
            {
                StatusMessage = message;
                IsEnvironmentValid = isValid;
            },
            () => LoadSimulatorsInternal(false));
    }

    /// <summary>
    /// 异步检查环境（用于后台线程）
    /// </summary>
    public void CheckEnvironmentAsync()
    {
        _environmentWorkflow.CheckEnvironmentAsync(
            _ldManager,
            _syncContext,
            (message, isValid) =>
            {
                StatusMessage = message;
                IsEnvironmentValid = isValid;
            },
            () => LoadSimulatorsInternal(false));
    }

    /// <summary>
    /// 加载模拟器列表 (UI 命令)
    /// </summary>
    [RelayCommand]
    private void LoadSimulators()
    {
        LoadSimulatorsInternal(false);
    }

    /// <summary>
    /// 加载模拟器列表 (内部逻辑) - 优化性能版本
    /// </summary>
    /// <param name="isSilent">是否静默加载（不打日志）</param>
    private void LoadSimulatorsInternal(bool isSilent = false)
    {
        if (!isSilent)
            Log($"[调试] LoadSimulators 开始执行，_ldManager={(_ldManager == null ? "null" : "ok")}");
        
        if (_ldManager == null)
        {
            if (!isSilent) Log("错误：请先设置雷电模拟器路径");
            return;
        }

        var simList = _ldManager.GetSimulatorList();
        
        // 如果数量不一致，或者列表为空，直接重建
        bool shouldLogLoaded = Simulators.Count != simList.Count || Simulators.Count == 0;
        if (!isSilent && shouldLogLoaded)
        {
            Log($"获取到 {simList.Count} 台模拟器");
        }

        _simulatorList.ApplySimulatorSnapshot(simList);
        
        if (!isSilent)
        {
            if (shouldLogLoaded)
            {
                Log($"加载完成：{Simulators.Count} 台");
            }
            StatusMessage = $"检测到 {TotalCount} 台模拟器，{OnlineCount} 台运行中";
        }
    }

    /// <summary>
    /// 批量添加模拟器
    /// </summary>
    [RelayCommand]
    private async Task AddSimulatorsBatch()
    {
        await _simulatorBatchWorkflow.AddSimulatorsBatchAsync(
            _ldManager,
            LdPlayerPath,
            Simulators.ToList(),
            _busyState,
            _syncContext,
            Log,
            () => LoadSimulatorsInternal(false));
    }

    /// <summary>
    /// 批量启动所有
    /// </summary>
    [RelayCommand]
    private async Task StartAll()
    {
        await _simulatorBatchWorkflow.StartAllAsync(
            _ldManager,
            Simulators.Count,
            _busyState,
            _syncContext,
            Log,
            () => LoadSimulatorsInternal(false));
    }

    /// <summary>
    /// 批量关闭所有
    /// </summary>
    [RelayCommand]
    private async Task StopAll()
    {
        await _simulatorBatchWorkflow.StopAllAsync(
            _ldManager,
            _busyState,
            Log,
            () => LoadSimulatorsInternal(false));
    }

    /// <summary>

    /// <summary>
    /// 自动排版所有模拟器窗口
    /// </summary>
    [RelayCommand]
    private async Task AutoArrange()
    {
        if (_ldManager == null) return;
        
        IsBusy = true;
        ProgressMessage = "正在自动排版...";
        ProgressMax = 1;
        ProgressValue = 0;
        
        try
        {
            await Task.Run(() => _ldManager.SortWindows());
            Log("✓ 已发送自动排版指令");
        }
        catch (Exception ex)
        {
            Log($"✗ 排版失败: {ex.Message}");
        }
        finally
        {
            ProgressValue = 1;
            IsBusy = false;
        }
    }

    /// <summary>
    /// 启动选中的模拟器
    /// </summary>
    [RelayCommand]
    private async Task StartSimulator(SimulatorInfo? sim)
    {
        await _simulatorDeviceWorkflow.StartSimulatorAsync(
            _ldManager,
            sim,
            _syncContext,
            Log,
            () => LoadSimulatorsInternal(false));
    }

    /// <summary>
    /// 关闭选中的模拟器
    /// </summary>
    [RelayCommand]
    private async Task StopSimulator(SimulatorInfo? sim)
    {
        await _simulatorDeviceWorkflow.StopSimulatorAsync(
            _ldManager,
            sim,
            _syncContext,
            Log,
            () => LoadSimulatorsInternal(false));
    }

    /// <summary>
    /// 修改模拟器配置
    /// </summary>
    [RelayCommand]
    private void EditSimulator(SimulatorInfo? sim)
    {
        _simulatorDeviceWorkflow.EditSimulator(_ldManager, sim, Log);
    }

    /// <summary>
    /// 删除模拟器
    /// </summary>
    [RelayCommand]
    private void DeleteSimulator(SimulatorInfo? sim)
    {
        _simulatorDeviceWorkflow.DeleteSimulator(_ldManager, sim, Log, () => LoadSimulatorsInternal(false));
    }

    /// <summary>
    /// 全部删除
    /// </summary>
    [RelayCommand]
    private async Task DeleteAll()
    {
        await _simulatorBatchWorkflow.DeleteAllAsync(
            _ldManager,
            Simulators.ToList(),
            TotalCount,
            _busyState,
            _syncContext,
            Log,
            () => LoadSimulatorsInternal(false));
    }

    /// <summary>
    /// 安装 APK（单个设备）- 带校验
    /// </summary>
    [RelayCommand]
    private async Task InstallApk(SimulatorInfo? sim)
    {
        await _simulatorDeviceWorkflow.InstallApkAsync(_ldManager, sim, Log);
    }

    /// <summary>
    /// 复制模拟器（必须选择来源模拟器）
    /// </summary>
    [RelayCommand]
    private async Task CopySimulator()
    {
        await _simulatorBatchWorkflow.CopySimulatorAsync(
            _ldManager,
            Simulators.ToList(),
            _busyState,
            _syncContext,
            Log,
            () => LoadSimulatorsInternal(false));
    }

    /// <summary>
    /// 批量安装 APK（最多同时 5 台，覆盖安装）
    /// </summary>
    [RelayCommand]
    private async System.Threading.Tasks.Task BatchInstallApk()
    {
        await _simulatorBatchWorkflow.BatchInstallApkAsync(
            _ldManager,
            Simulators.ToList(),
            _busyState,
            _syncContext,
            Log,
            () => LoadSimulatorsInternal(false));
    }

    /// <summary>
    /// 卸载 APK
    /// </summary>
    [RelayCommand]
    private void UninstallApk(SimulatorInfo? sim)
    {
        _simulatorDeviceWorkflow.UninstallApk(_ldManager, sim, Log);
    }

    /// <summary>
    /// 浏览选择路径
    /// </summary>
    [RelayCommand]
    private void BrowsePath()
    {
        var selectedPath = _environmentWorkflow.BrowsePath(LdPlayerPath);
        if (!string.IsNullOrWhiteSpace(selectedPath))
        {
            LdPlayerPath = selectedPath;
        }
    }

    /// <summary>
    /// 清空日志
    /// </summary>
    [RelayCommand]
    private void ClearLogs()
    {
        _logPanel.Clear();
    }


    /// <summary>
    /// 更新统计数据
    /// </summary>
    private void UpdateStatistics()
    {
        _statisticsPanel.UpdateStatistics();
    }

    /// <summary>
    /// 导出统计数据
    /// </summary>
    [RelayCommand]
    private void ExportStatistics()
    {
        try
        {
            var dialog = new SaveFileDialog
            {
                Filter = "JSON 文件|*.json",
                Title = "导出统计数据",
                FileName = $"statistics_{DateTime.Now:yyyyMMdd_HHmmss}.json"
            };

            if (dialog.ShowDialog() == true)
            {
                _statisticsPanel.ExportStatistics(dialog.FileName);
                Log($"✓ 统计数据已导出：{dialog.FileName}");
            }
        }
        catch (Exception ex)
        {
            Log($"✗ 导出失败：{ex.Message}");
        }
    }
    /// <summary>
    /// 添加日志 (public 方法)
    /// </summary>
    public void Log(string message)
    {
        _logPanel.AppendLog(message);
    }

    private void LogPanelOnPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(LogPanelViewModel.LogsText))
        {
            OnPropertyChanged(nameof(LogsText));
        }
    }

    private void StatisticsPanelOnPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(StatisticsPanelViewModel.EmailTotalCount):
                OnPropertyChanged(nameof(EmailTotalCount));
                break;
            case nameof(StatisticsPanelViewModel.EmailActiveCount):
                OnPropertyChanged(nameof(EmailActiveCount));
                break;
            case nameof(StatisticsPanelViewModel.EmailUsedCount):
                OnPropertyChanged(nameof(EmailUsedCount));
                break;
            case nameof(StatisticsPanelViewModel.InstagramSuccessCount):
                OnPropertyChanged(nameof(InstagramSuccessCount));
                break;
            case nameof(StatisticsPanelViewModel.InstagramPendingCount):
                OnPropertyChanged(nameof(InstagramPendingCount));
                break;
            case nameof(StatisticsPanelViewModel.UserIdCount):
                OnPropertyChanged(nameof(UserIdCount));
                break;
            case nameof(StatisticsPanelViewModel.StatisticsUpdateTime):
                OnPropertyChanged(nameof(StatisticsUpdateTime));
                break;
        }
    }

    private void BusyStateOnPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(BusyStateViewModel.IsBusy):
                OnPropertyChanged(nameof(IsBusy));
                break;
            case nameof(BusyStateViewModel.ProgressValue):
                OnPropertyChanged(nameof(ProgressValue));
                break;
            case nameof(BusyStateViewModel.ProgressMax):
                OnPropertyChanged(nameof(ProgressMax));
                break;
            case nameof(BusyStateViewModel.ProgressMessage):
                OnPropertyChanged(nameof(ProgressMessage));
                break;
        }
    }

    private void SimulatorListOnPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(SimulatorListViewModel.Simulators):
                OnPropertyChanged(nameof(Simulators));
                break;
            case nameof(SimulatorListViewModel.SearchText):
                OnPropertyChanged(nameof(SearchText));
                break;
            case nameof(SimulatorListViewModel.OnlineCount):
                OnPropertyChanged(nameof(OnlineCount));
                break;
            case nameof(SimulatorListViewModel.TotalCount):
                OnPropertyChanged(nameof(TotalCount));
                break;
        }
    }
}
