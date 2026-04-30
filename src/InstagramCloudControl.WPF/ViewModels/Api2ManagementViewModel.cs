using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using InstagramCloudControl.WPF.Services;

namespace InstagramCloudControl.WPF.ViewModels;

public partial class Api2ManagementViewModel : ObservableObject
{
    private readonly Api2SqliteService _api2Service;

    [ObservableProperty]
    private string _statusMessage = "就绪";

    [ObservableProperty]
    private bool _isBusy;

    [ObservableProperty]
    private string _configInstanceId = string.Empty;

    [ObservableProperty]
    private string _targetLang = "zh";

    [ObservableProperty]
    private int _maxReels = 10;

    [ObservableProperty]
    private int _maxFollowsPerReel = 2;

    [ObservableProperty]
    private int _followersLimit = 10;

    [ObservableProperty]
    private int _maxLoops = -1;

    [ObservableProperty]
    private int _dailyFollowLimit = 50;

    [ObservableProperty]
    private int _minWaitBetweenActions = 3000;

    [ObservableProperty]
    private int _maxWaitBetweenActions = 8000;

    [ObservableProperty]
    private int _uiTimeout = 5000;

    [ObservableProperty]
    private int _uiLongTimeout = 10000;

    [ObservableProperty]
    private string _idImportContent = string.Empty;

    [ObservableProperty]
    private ObservableCollection<Api2SqliteService.Api2TaskIdItem> _taskIds = new();

    [ObservableProperty]
    private Api2SqliteService.Api2TaskIdItem? _selectedTaskId;

    [ObservableProperty]
    private Api2SqliteService.Api2TaskStatusOption? _selectedTaskStatus;

    [ObservableProperty]
    private string _lexiconLang = "zh";

    [ObservableProperty]
    private string _keywordsText = string.Empty;

    [ObservableProperty]
    private string _stopwordsText = string.Empty;

    [ObservableProperty]
    private ObservableCollection<Api2SqliteService.Api2ResultLogItem> _recentResults = new();

    [ObservableProperty]
    private ObservableCollection<Api2SqliteService.Api2HeartbeatLogItem> _recentHeartbeats = new();

    [ObservableProperty]
    private ObservableCollection<Api2SqliteService.Api2InstanceStatusItem> _instanceStatuses = new();

    public ObservableCollection<Api2SqliteService.Api2TaskStatusOption> TaskStatuses { get; } = new(
        new[]
        {
            new Api2SqliteService.Api2TaskStatusOption { Value = "Pending", DisplayName = "待分配" },
            new Api2SqliteService.Api2TaskStatusOption { Value = "Issued", DisplayName = "已下发" },
            new Api2SqliteService.Api2TaskStatusOption { Value = "Done", DisplayName = "已完成" },
            new Api2SqliteService.Api2TaskStatusOption { Value = "Disabled", DisplayName = "已禁用" }
        });

    public Api2ManagementViewModel()
    {
        _api2Service = null!;
    }

    public Api2ManagementViewModel(Api2SqliteService api2Service)
    {
        _api2Service = api2Service;
        SelectedTaskStatus = TaskStatuses.FirstOrDefault();
    }

    [RelayCommand]
    private async Task InitializeAsync()
    {
        if (_api2Service == null)
        {
            return;
        }

        await LoadConfigAsync();
        await LoadTaskIdsAsync();
        await LoadLexiconAsync();
        await LoadMonitoringAsync();
    }

    [RelayCommand]
    private async Task LoadConfigAsync()
    {
        if (_api2Service == null)
        {
            return;
        }

        try
        {
            IsBusy = true;
            var config = await _api2Service.GetConfigForEditAsync(ConfigInstanceId);
            TargetLang = config.TargetLang;
            MaxReels = config.MaxReels;
            MaxFollowsPerReel = config.MaxFollowsPerReel;
            FollowersLimit = config.FollowersLimit;
            MaxLoops = config.MaxLoops;
            DailyFollowLimit = config.DailyFollowLimit;
            MinWaitBetweenActions = config.MinWaitBetweenActions;
            MaxWaitBetweenActions = config.MaxWaitBetweenActions;
            UiTimeout = config.UiTimeout;
            UiLongTimeout = config.UiLongTimeout;
            StatusMessage = string.IsNullOrWhiteSpace(ConfigInstanceId) ? "已加载全局配置" : $"已加载实例 {ConfigInstanceId} 配置";
        }
        catch (Exception ex)
        {
            StatusMessage = $"加载配置失败: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task SaveConfigAsync()
    {
        if (_api2Service == null)
        {
            return;
        }

        try
        {
            IsBusy = true;
            await _api2Service.SaveConfigAsync(ConfigInstanceId, new Api2SqliteService.Api2ConfigRecord
            {
                InstanceId = ConfigInstanceId,
                TargetLang = TargetLang,
                MaxReels = MaxReels,
                MaxFollowsPerReel = MaxFollowsPerReel,
                FollowersLimit = FollowersLimit,
                MaxLoops = MaxLoops,
                DailyFollowLimit = DailyFollowLimit,
                MinWaitBetweenActions = MinWaitBetweenActions,
                MaxWaitBetweenActions = MaxWaitBetweenActions,
                UiTimeout = UiTimeout,
                UiLongTimeout = UiLongTimeout
            });
            StatusMessage = string.IsNullOrWhiteSpace(ConfigInstanceId) ? "全局配置已保存" : $"实例 {ConfigInstanceId} 配置已保存";
        }
        catch (Exception ex)
        {
            StatusMessage = $"保存配置失败: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task ImportTaskIdsAsync()
    {
        if (_api2Service == null)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(IdImportContent))
        {
            StatusMessage = "请输入要导入的任务列表内容";
            return;
        }

        try
        {
            IsBusy = true;
            var inserted = await _api2Service.ImportTaskIdsAsync(IdImportContent);
            IdImportContent = string.Empty;
            await LoadTaskIdsAsync();
            StatusMessage = $"任务导入完成，新增 {inserted} 条";
        }
        catch (Exception ex)
        {
            StatusMessage = $"导入任务失败: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task LoadTaskIdsAsync()
    {
        if (_api2Service == null)
        {
            return;
        }

        try
        {
            var items = await _api2Service.GetTaskIdsAsync(300);
            TaskIds = new ObservableCollection<Api2SqliteService.Api2TaskIdItem>(items);
        }
        catch (Exception ex)
        {
            StatusMessage = $"加载任务列表失败: {ex.Message}";
        }
    }

    [RelayCommand]
    private async Task UpdateSelectedTaskStatusAsync()
    {
        if (_api2Service == null || SelectedTaskId == null)
        {
            StatusMessage = "请先选择一条任务";
            return;
        }

        if (SelectedTaskStatus == null)
        {
            StatusMessage = "请先选择要更新的状态";
            return;
        }

        try
        {
            var success = await _api2Service.UpdateTaskIdStatusAsync(SelectedTaskId.Id, SelectedTaskStatus.Value);
            if (!success)
            {
                StatusMessage = "状态更新失败，记录可能不存在";
                return;
            }

            await LoadTaskIdsAsync();
            StatusMessage = $"已更新 {SelectedTaskId.Username} 状态为 {SelectedTaskStatus.DisplayName}";
        }
        catch (Exception ex)
        {
            StatusMessage = $"更新任务状态失败: {ex.Message}";
        }
    }

    [RelayCommand]
    private async Task LoadLexiconAsync()
    {
        if (_api2Service == null)
        {
            return;
        }

        try
        {
            var lexicon = await _api2Service.GetLexiconAsync(LexiconLang);
            KeywordsText = string.Join(Environment.NewLine, lexicon.Keywords);
            StopwordsText = string.Join(Environment.NewLine, lexicon.Stopwords);
            StatusMessage = $"已加载 {lexicon.Lang} 词库";
        }
        catch (Exception ex)
        {
            StatusMessage = $"加载词库失败: {ex.Message}";
        }
    }

    [RelayCommand]
    private async Task SaveLexiconAsync()
    {
        if (_api2Service == null)
        {
            return;
        }

        try
        {
            var keywords = KeywordsText.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(item => item.Trim())
                .Where(item => !string.IsNullOrWhiteSpace(item))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            var stopwords = StopwordsText.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(item => item.Trim())
                .Where(item => !string.IsNullOrWhiteSpace(item))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            await _api2Service.SaveLexiconAsync(new Api2SqliteService.Api2LexiconRecord
            {
                Lang = LexiconLang,
                Keywords = keywords,
                Stopwords = stopwords
            });
            StatusMessage = $"词库 {LexiconLang} 保存成功";
        }
        catch (Exception ex)
        {
            StatusMessage = $"保存词库失败: {ex.Message}";
        }
    }

    [RelayCommand]
    private async Task LoadMonitoringAsync()
    {
        if (_api2Service == null)
        {
            return;
        }

        try
        {
            var results = await _api2Service.GetRecentResultsAsync(200);
            var heartbeats = await _api2Service.GetRecentHeartbeatsAsync(200);
            var statuses = await _api2Service.GetInstanceStatusesAsync(200);
            RecentResults = new ObservableCollection<Api2SqliteService.Api2ResultLogItem>(results);
            RecentHeartbeats = new ObservableCollection<Api2SqliteService.Api2HeartbeatLogItem>(heartbeats);
            InstanceStatuses = new ObservableCollection<Api2SqliteService.Api2InstanceStatusItem>(statuses);
            StatusMessage = $"监控数据已刷新（结果 {results.Count} 条，心跳 {heartbeats.Count} 条）";
        }
        catch (Exception ex)
        {
            StatusMessage = $"加载监控数据失败: {ex.Message}";
        }
    }
}
