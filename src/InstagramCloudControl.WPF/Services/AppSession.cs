using System;
using System.Threading.Tasks;
using System.Windows;
using InstagramCloudControl.WPF.ViewModels;

namespace InstagramCloudControl.WPF.Services;

public sealed class AppSession
{
    private static readonly object SyncRoot = new();
    private static AppSession? _instance;

    public static AppSession Instance
    {
        get
        {
            if (_instance != null)
            {
                return _instance;
            }

            lock (SyncRoot)
            {
                _instance ??= new AppSession();
                return _instance;
            }
        }
    }

    public ApiService Api { get; }

    public SharedDirectoryService Shared { get; }

    public TokenRefreshService TokenRefresh { get; }

    public DatabaseService Database { get; }

    public AuthDbService AuthDb { get; }

    public EmailManagementDbService EmailDb { get; }

    public Api2SqliteService Api2Db { get; }

    public MailboxSecretProtector MailboxSecretProtector { get; }

    public GraphTokenRefreshService GraphTokenRefresh { get; }

    public OutlookCodePollingService OutlookCodePolling { get; }

    public EasyClickInteractionService EasyClickInteraction { get; }

    public RegistrationWorkflowService RegistrationWorkflow { get; }

    private MainWindowViewModel? _mainViewModel;
    public MainWindowViewModel? MainViewModel
    {
        get => _mainViewModel;
        set
        {
            _mainViewModel = value;
            if (_mainViewModel != null)
            {
                EasyClickInteraction.NotifyMainViewModelReady();
            }
        }
    }

    private AppSession()
    {
        _instance = this;
        Api = new ApiService();
        Shared = new SharedDirectoryService();
        TokenRefresh = new TokenRefreshService(Api, Shared);
        Database = new DatabaseService();
        AuthDb = new AuthDbService(Database);
        EmailDb = new EmailManagementDbService(Database);
        Api2Db = new Api2SqliteService(Database);
        MailboxSecretProtector = new MailboxSecretProtector();
        GraphTokenRefresh = new GraphTokenRefreshService();
        OutlookCodePolling = new OutlookCodePollingService(EmailDb, MailboxSecretProtector, GraphTokenRefresh);
        RegistrationWorkflow = new RegistrationWorkflowService(Database, LogToMain);
        EasyClickInteraction = new EasyClickInteractionService();

        _ = Task.Run(ExecuteStartupMailboxRollbackAsync);
        EasyClickInteraction.Start();
    }

    private async Task ExecuteStartupMailboxRollbackAsync()
    {
        try
        {
            await EmailDb.TrySyncBackupQueueAsync();
            LogToMain("[启动回滚] 开始执行未出码邮箱回滚");
            var result = await EmailDb.RollbackUncodedMailboxPicksOnStartupAsync();
            if (!string.IsNullOrWhiteSpace(result.ErrorMessage))
            {
                LogToMain($"[启动回滚] 执行失败：{result.ErrorMessage}");
                return;
            }

            LogToMain($"[启动回滚] 扫描 {result.CandidateCount} 条占用，回滚 {result.RolledBackCount} 条，作废 {result.InvalidatedCount} 个邮箱");
            foreach (var email in result.InvalidatedEmails)
            {
                LogToMain($"[启动回滚] 邮箱回滚超过 5 次已作废：{email}");
            }
        }
        catch (Exception ex)
        {
            LogToMain($"[启动回滚] 执行异常：{ex.Message}");
        }
    }

    private void LogToMain(string message)
    {
        var vm = MainViewModel;
        if (vm == null)
        {
            return;
        }

        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher == null || dispatcher.CheckAccess())
        {
            vm.Log(message);
            return;
        }

        dispatcher.Invoke(() => vm.Log(message));
    }
}
