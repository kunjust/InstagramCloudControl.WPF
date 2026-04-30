using System;
using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;

namespace InstagramCloudControl.WPF.ViewModels;

/// <summary>
/// 日志面板 ViewModel。
/// </summary>
internal sealed class LogPanelViewModel : ObservableObject
{
    private readonly string _logFilePath;

    /// <summary>
    /// 构造函数。
    /// </summary>
    public LogPanelViewModel()
    {
        _logFilePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "logs.txt");
        Logs = new ObservableCollection<string>();
        InitializeLogFile();
    }

    /// <summary>
    /// 日志集合。
    /// </summary>
    public ObservableCollection<string> Logs { get; }

    /// <summary>
    /// 日志文本。
    /// </summary>
    public string LogsText => string.Join("\n", Logs);

    /// <summary>
    /// 添加日志。
    /// </summary>
    /// <param name="message">日志内容。</param>
    public void AppendLog(string message)
    {
        string time = DateTime.Now.ToString("HH:mm:ss");
        string logLine = $"[{time}] {message}";

        var dispatcher = System.Windows.Application.Current?.Dispatcher;
        if (dispatcher != null && !dispatcher.CheckAccess())
        {
            dispatcher.BeginInvoke(() => AddLogInternal(logLine));
        }
        else
        {
            AddLogInternal(logLine);
        }
    }

    private void AddLogInternal(string logLine)
    {
        Logs.Add(logLine);
        while (Logs.Count > 100)
        {
            Logs.RemoveAt(0);
        }

        try
        {
            File.AppendAllText(_logFilePath, logLine + "\n");
        }
        catch
        {
        }

        OnPropertyChanged(nameof(LogsText));
    }

    /// <summary>
    /// 清空日志。
    /// </summary>
    public void Clear()
    {
        var dispatcher = System.Windows.Application.Current?.Dispatcher;
        if (dispatcher != null && !dispatcher.CheckAccess())
        {
            dispatcher.BeginInvoke(ClearInternal);
        }
        else
        {
            ClearInternal();
        }
    }

    private void ClearInternal()
    {
        Logs.Clear();
        OnPropertyChanged(nameof(LogsText));
        AppendLog("日志已清空");
    }

    private void InitializeLogFile()
    {
        try
        {
            if (File.Exists(_logFilePath))
            {
                var fileInfo = new FileInfo(_logFilePath);
                if (fileInfo.Length > 1024 * 1024)
                {
                    File.WriteAllText(_logFilePath, $"=== 日志文件已重置 ({DateTime.Now:yyyy-MM-dd HH:mm:ss}) ===\n");
                }
            }
            else
            {
                File.WriteAllText(_logFilePath, $"=== 日志文件已创建 ({DateTime.Now:yyyy-MM-dd HH:mm:ss}) ===\n");
            }
        }
        catch
        {
        }
    }
}
