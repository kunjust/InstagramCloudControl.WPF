using System;
using System.Collections.ObjectModel;
using System.Threading.Tasks;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using InstagramCloudControl.WPF.Models;
using InstagramCloudControl.WPF.Services;

namespace InstagramCloudControl.WPF.ViewModels;

public partial class EmailManagementViewModel : ObservableObject
{
    private readonly EmailManagementDbService _dbService;

    [ObservableProperty]
    private ObservableCollection<OutlookAccount> _accounts = new();

    [ObservableProperty]
    private ObservableCollection<EmailManagementDbService.BenchmarkListItem> _benchmarkItems = new();

    [ObservableProperty]
    private string _benchmarkImportContent = string.Empty;

    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    private string _statusMessage = string.Empty;

    [ObservableProperty]
    private string _importContent = string.Empty;

    [ObservableProperty]
    private bool _isImportDialogOpen;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(NextPageCommand))]
    [NotifyCanExecuteChangedFor(nameof(PreviousPageCommand))]
    private int _currentPage = 1;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(NextPageCommand))]
    [NotifyCanExecuteChangedFor(nameof(PreviousPageCommand))]
    private int _totalPages = 1;

    [ObservableProperty]
    private int _pageSize = 20;

    public EmailManagementViewModel()
    {
        // For XAML designer
        _dbService = null!;
    }

    public EmailManagementViewModel(EmailManagementDbService dbService)
    {
        _dbService = dbService;
    }

    [RelayCommand]
    private async Task LoadAccountsAsync()
    {
        if (_dbService == null) return;

        try
        {
            IsLoading = true;
            StatusMessage = "正在加载账号列表...";
            
            var result = await _dbService.GetAccountsAsync(CurrentPage, PageSize);
            Accounts = new ObservableCollection<OutlookAccount>(result.Items);
            TotalPages = result.TotalPages > 0 ? result.TotalPages : 1;
            
            StatusMessage = $"加载成功，共 {result.TotalCount} 个账号";
        }
        catch (Exception ex)
        {
            StatusMessage = $"加载失败: {ex.Message}";
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand]
    private async Task LoadBenchmarksAsync()
    {
        if (_dbService == null) return;

        try
        {
            var items = await _dbService.GetBenchmarkListAsync();
            BenchmarkItems = new ObservableCollection<EmailManagementDbService.BenchmarkListItem>(items);
        }
        catch (Exception ex)
        {
            StatusMessage = $"加载对标列表失败: {ex.Message}";
        }
    }

    [RelayCommand]
    private async Task SaveBenchmarksAsync()
    {
        if (_dbService == null) return;
        if (string.IsNullOrWhiteSpace(BenchmarkImportContent))
        {
            StatusMessage = "请输入对标内容后再保存";
            return;
        }

        try
        {
            var inserted = await _dbService.SaveBenchmarksAsync(BenchmarkImportContent);
            BenchmarkImportContent = string.Empty;
            await LoadBenchmarksAsync();
            StatusMessage = inserted > 0 ? $"对标保存成功，新增 {inserted} 条" : "保存完成，未新增（可能已存在）";
        }
        catch (Exception ex)
        {
            StatusMessage = $"保存对标失败: {ex.Message}";
        }
    }

    private bool CanGoToNextPage() => CurrentPage < TotalPages;
    private bool CanGoToPreviousPage() => CurrentPage > 1;

    [RelayCommand(CanExecute = nameof(CanGoToNextPage))]
    private async Task NextPageAsync()
    {
        CurrentPage++;
        await LoadAccountsAsync();
    }

    [RelayCommand(CanExecute = nameof(CanGoToPreviousPage))]
    private async Task PreviousPageAsync()
    {
        CurrentPage--;
        await LoadAccountsAsync();
    }

    [RelayCommand]
    private void OpenImportDialog()
    {
        ImportContent = string.Empty;
        IsImportDialogOpen = true;
    }

    [RelayCommand]
    private void CloseImportDialog()
    {
        IsImportDialogOpen = false;
    }

    [RelayCommand]
    private async Task ConfirmImportAsync()
    {
        if (string.IsNullOrWhiteSpace(ImportContent))
        {
            StatusMessage = "导入内容不能为空";
            return;
        }

        try
        {
            IsLoading = true;
            StatusMessage = "正在导入到本地数据库...";
            
            bool success = await _dbService.ImportAccountsAsync(ImportContent);
            if (success)
            {
                IsImportDialogOpen = false;
                await LoadAccountsAsync();
                StatusMessage = "本地导入已完成，MySQL备份正在后台同步";
            }
            else
            {
                StatusMessage = "导入失败，请检查导入内容或登录状态";
            }
        }
        catch (Exception ex)
        {
            StatusMessage = $"导入出错: {ex.Message}";
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand]
    private async Task ToggleStatusAsync(OutlookAccount? account)
    {
        if (account == null || _dbService == null) return;

        try
        {
            StatusMessage = $"正在切换账号 {account.Email} 状态...";
            bool success = await _dbService.ToggleStatusAsync(account.Id);
            if (success)
            {
                StatusMessage = "状态切换成功";
                await LoadAccountsAsync();
            }
            else
            {
                StatusMessage = "状态切换失败";
            }
        }
        catch (Exception ex)
        {
            StatusMessage = $"状态切换出错: {ex.Message}";
        }
    }

    [RelayCommand]
    private async Task MoveUpAsync(OutlookAccount? account)
    {
        if (account == null || _dbService == null) return;
        
        try
        {
            int newOrder = account.SortOrder - 1;
            if (newOrder < 0) newOrder = 0;

            StatusMessage = $"正在更新排序...";
            bool success = await _dbService.UpdateSortOrderAsync(account.Id, newOrder);
            if (success)
            {
                StatusMessage = "排序更新成功";
                await LoadAccountsAsync();
            }
            else
            {
                StatusMessage = "排序更新失败";
            }
        }
        catch (Exception ex)
        {
            StatusMessage = $"排序更新出错: {ex.Message}";
        }
    }

    [RelayCommand]
    private async Task DeleteAccountAsync(OutlookAccount? account)
    {
        if (account == null || _dbService == null) return;

        var confirm = MessageBox.Show(
            $"确定要删除邮箱账号 \"{account.Email}\" 吗？\n此操作会执行伪删除，账号将从默认列表中隐藏。",
            "确认删除",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);
        if (confirm != MessageBoxResult.Yes) return;

        try
        {
            IsLoading = true;
            StatusMessage = $"正在删除账号 {account.Email}...";
            bool success = await _dbService.SoftDeleteAccountAsync(account.Id);
            if (!success)
            {
                StatusMessage = "删除失败，账号可能已被删除";
                return;
            }

            await LoadAccountsAsync();
            if (Accounts.Count == 0 && CurrentPage > 1)
            {
                CurrentPage--;
                await LoadAccountsAsync();
            }

            StatusMessage = $"删除成功：{account.Email}";
        }
        catch (Exception ex)
        {
            StatusMessage = $"删除出错: {ex.Message}";
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand]
    private async Task DeleteAllAccountsAsync()
    {
        if (_dbService == null) return;

        var confirm = MessageBox.Show(
            "确定要删除当前列表中的全部邮箱账号吗？\n此操作会执行批量伪删除，且不可直接恢复显示。",
            "确认全部删除",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);
        if (confirm != MessageBoxResult.Yes) return;

        try
        {
            IsLoading = true;
            StatusMessage = "正在批量删除账号...";
            int deletedCount = await _dbService.SoftDeleteAllAccountsAsync();
            CurrentPage = 1;
            await LoadAccountsAsync();
            StatusMessage = deletedCount > 0 ? $"全部删除完成，共删除 {deletedCount} 个账号" : "没有可删除的账号";
        }
        catch (Exception ex)
        {
            StatusMessage = $"全部删除出错: {ex.Message}";
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand]
    private async Task MarkBenchmarkAvailableAsync(EmailManagementDbService.BenchmarkListItem? item)
    {
        if (_dbService == null || item == null || string.IsNullOrWhiteSpace(item.BenchmarkValue))
        {
            return;
        }

        try
        {
            var success = await _dbService.MarkBenchmarkAsAvailableAsync(item.BenchmarkValue);
            if (!success)
            {
                StatusMessage = $"更新对标状态失败：{item.BenchmarkValue}";
                return;
            }

            StatusMessage = $"已设为可用：{item.BenchmarkValue}";
            await LoadBenchmarksAsync();
        }
        catch (Exception ex)
        {
            StatusMessage = $"更新对标状态出错: {ex.Message}";
        }
    }
}
