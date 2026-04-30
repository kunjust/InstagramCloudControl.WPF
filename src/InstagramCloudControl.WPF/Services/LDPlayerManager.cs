using System;
using System.Diagnostics;
using System.Text;
using System.Collections.Generic;
using System.IO;
using System.Linq;

using System.Text.Json;
using System.Text.Json.Nodes;
using System.Runtime.InteropServices;

namespace InstagramCloudControl.WPF.Services;

/// <summary>
/// 雷电模拟器管理器
/// 封装雷电模拟器的控制台命令 (dnconsole/ldconsole) 和 ADB 命令
/// </summary>
public class LDPlayerManager
{
    private string _ldPlayerPath;
    private string _consoleExe = "dnconsole.exe";
    private string _adbExe = "adb.exe";
    private SharedDirectoryService _sharedDirectoryService = null!;

    /// <summary>
    /// 构造函数
    /// </summary>
    /// <param name="inputPath">雷电模拟器安装路径</param>
    public LDPlayerManager(string inputPath = @"C:\leidian\LDPlayer9")
    {
        _ldPlayerPath = ResolveLdPath(inputPath);
        CheckExecutable();
        _sharedDirectoryService = new SharedDirectoryService();
    }

    /// <summary>
    /// 解析正确的雷电路径
    /// </summary>
    private string ResolveLdPath(string inputPath)
    {
        if (string.IsNullOrWhiteSpace(inputPath)) return inputPath;

        string path = inputPath;

        // 如果是文件路径，获取目录
        if (File.Exists(path))
        {
            path = Path.GetDirectoryName(path)!;
        }

        // 检查是否包含控制台程序
        if (HasConsole(path)) return path;

        // 尝试查找兄弟目录
        string? parent = Directory.GetParent(path)?.FullName;
        if (parent != null)
        {
            string[] siblings = { "LDPlayer9", "LDPlayer4", "LDPlayer" };
            foreach (var sibling in siblings)
            {
                string siblingPath = Path.Combine(parent, sibling);
                if (HasConsole(siblingPath)) return siblingPath;
            }
        }

        // 尝试子目录
        string[] children = { "LDPlayer9", "LDPlayer4", "LDPlayer" };
        foreach (var child in children)
        {
            string childPath = Path.Combine(path, child);
            if (HasConsole(childPath)) return childPath;
        }

        return path;
    }

    /// <summary>
    /// 检查目录是否包含控制台程序
    /// </summary>
    private bool HasConsole(string path)
    {
        if (!Directory.Exists(path)) return false;
        return File.Exists(Path.Combine(path, "dnconsole.exe")) ||
               File.Exists(Path.Combine(path, "ldconsole.exe"));
    }

    /// <summary>
    /// 检测可用的控制台程序
    /// </summary>
    private void CheckExecutable()
    {
        if (Directory.Exists(_ldPlayerPath))
        {
            if (File.Exists(Path.Combine(_ldPlayerPath, "dnconsole.exe")))
            {
                _consoleExe = "dnconsole.exe";
            }
            else if (File.Exists(Path.Combine(_ldPlayerPath, "ldconsole.exe")))
            {
                _consoleExe = "ldconsole.exe";
            }
        }
    }

    /// <summary>
    /// 验证环境是否有效
    /// </summary>
    public bool IsValid(out string message)
    {
        if (!Directory.Exists(_ldPlayerPath))
        {
            message = $"目录不存在：{_ldPlayerPath}";
            return false;
        }

        if (!File.Exists(Path.Combine(_ldPlayerPath, _consoleExe)))
        {
            message = $"未找到控制台程序 ({_consoleExe})";
            return false;
        }

        if (!File.Exists(Path.Combine(_ldPlayerPath, _adbExe)))
        {
            message = $"未找到 ADB 程序 ({_adbExe})";
            return false;
        }

        message = "环境检测正常";
        return true;
    }

    /// <summary>
    /// 获取雷电安装路径
    /// </summary>
    public string GetPath() => _ldPlayerPath;

    #region 模拟器基础操作

    /// <summary>
    /// 获取模拟器列表
    /// </summary>
    public List<(int index, string name, bool running)> GetSimulatorList()
    {
        var list = new List<(int, string, bool)>();
        try
        {
            string output = ExecuteLd("list2");
            if (!string.IsNullOrEmpty(output))
            {
                string[] lines = output.Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries);
                foreach (var line in lines)
                {
                    var parts = line.Split(',');
                    if (parts.Length >= 5 && int.TryParse(parts[0], out int index))
                    {
                        string name = parts.Length > 1 ? parts[1] : $"模拟器{index}";
                        // 判断逻辑：第3项（索引2）是顶层窗口句柄，不为0即为运行中
                        // 或者第6项（索引5）是PID，不为-1或0
                        bool running = false;
                        if (parts.Length > 2 && parts[2] != "0")
                        {
                            running = true;
                        }
                        list.Add((index, name, running));
                    }
                }
            }
        }
        catch
        {
            // 返回空列表
        }
        return list;
    }

    /// <summary>
    /// 创建模拟器（手机分辨率 400*800, DPI 120）
    /// </summary>
    public void AddSimulator(string name)
    {
        // 创建模拟器
        string result = ExecuteLd($"add --name \"{name}\"");
        if (result.Contains("Exception") || result.Contains("failed") || result.Contains("错误"))
        {
            throw new Exception($"创建模拟器失败：{result}");
        }
        
        // 等待 2 秒让模拟器创建完成
        System.Threading.Thread.Sleep(2000);
        
        // 获取新创建的模拟器索引（最后一个）
        var simList = GetSimulatorList();
        int newIndex = simList.Count > 0 ? simList[simList.Count - 1].Item1 : -1;
        
        if (newIndex >= 0)
        {
            // 设置手机分辨率 400*800，DPI 120
            // 注意：雷电命令行格式通常为 --resolution width,height,dpi
            string modifyResult = ExecuteLd($"modify --index {newIndex} --resolution 400,800,120");
            if (modifyResult.Contains("Exception") || modifyResult.Contains("failed") || modifyResult.Contains("错误"))
            {
                // 分辨率设置失败不影响主流程
            }

            // 设置共享目录，让 EasyClick 可以读取 Token
            ConfigureSharedDirectory(newIndex);
        }
    }

    /// <summary>
    /// 复制模拟器
    /// </summary>
    public void CopySimulator(string name, int fromIndex)
    {
        ExecuteLd($"copy --name \"{name}\" --from {fromIndex}");
        
        // 等待 2 秒让模拟器复制完成
        System.Threading.Thread.Sleep(2000);
        
        // 获取新创建的模拟器索引
        var simList = GetSimulatorList();
        int newIndex = -1;
        foreach (var (idx, simName, _) in simList)
        {
            if (simName == name)
            {
                newIndex = idx;
                break;
            }
        }
        
        if (newIndex >= 0)
        {
            // 设置共享目录
            ConfigureSharedDirectory(newIndex);
        }
    }

    /// <summary>
    /// 删除模拟器（包括数据文件）
    /// </summary>
    public void RemoveSimulator(int index)
    {
        // 先获取模拟器名称用于查找数据目录
        var simList = GetSimulatorList();
        string? simName = null;
        foreach (var (idx, name, _) in simList)
        {
            if (idx == index)
            {
                simName = name;
                break;
            }
        }
        
        // 删除模拟器
        string result = ExecuteLd($"remove --index {index}");
        
        // 如果删除成功，尝试删除数据文件
        if (!string.IsNullOrEmpty(simName) && !result.Contains("Exception") && !result.Contains("failed"))
        {
            // 雷电模拟器数据目录通常在：C:\leidian\LDPlayer9\vms\模拟器名称
            string dataPath = Path.Combine(_ldPlayerPath, "vms", simName);
            if (Directory.Exists(dataPath))
            {
                try
                {
                    Directory.Delete(dataPath, true);
                }
                catch
                {
                    // 数据目录删除失败不影响主流程
                }
            }
            
            // 同时也删除配置目录（如果存在）
            string configPath = Path.Combine(_ldPlayerPath, "cache", simName);
            if (Directory.Exists(configPath))
            {
                try
                {
                    Directory.Delete(configPath, true);
                }
                catch
                {
                    // 配置目录删除失败不影响主流程
                }
            }
        }
    }

    /// <summary>
    /// 启动模拟器
    /// </summary>
    public void Start(int index)
    {
        ExecuteLd($"launch --index {index}");
        // 等待 500ms 让命令生效
        System.Threading.Thread.Sleep(500);
    }

    /// <summary>
    /// 关闭模拟器
    /// </summary>
    public void Stop(int index)
    {
        ExecuteLd($"quit --index {index}");
        // 等待 500ms 让命令生效
        System.Threading.Thread.Sleep(500);
    }

    /// <summary>
    /// 批量启动所有模拟器
    /// </summary>
    public void StartAll()
    {
        // ExecuteLd("launchall"); // dnconsole 可能不支持 launchall
        // 改为循环启动所有
        var list = GetSimulatorList();
        foreach (var (index, _, _) in list)
        {
            ExecuteLd($"launch --index {index}");
            System.Threading.Thread.Sleep(200); // 间隔启动，避免卡顿
        }
        
        // 等待 1 秒让命令生效
        System.Threading.Thread.Sleep(1000);
    }

    /// <summary>
    /// 批量关闭所有模拟器
    /// </summary>
    public void StopAll()
    {
        ExecuteLd("quitall");
        // 等待 1 秒让命令生效
        System.Threading.Thread.Sleep(1000);
    }

    #endregion

    #region 排列窗口功能
    
    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc enumProc, IntPtr lParam);
    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool MoveWindow(IntPtr hWnd, int X, int Y, int nWidth, int nHeight, bool bRepaint);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    /// <summary>
    /// 调用排列窗口功能
    /// 废弃雷电自带的 ldconsole sortWnd (因为它无法自适应屏幕)
    /// 改用原生的 Win32 API 动态计算屏幕分辨率并缩放雷电主窗口
    /// </summary>
    public void SortWindows()
    {
        var emulators = new List<(IntPtr hWnd, string title)>();

        // 1. 获取所有雷电模拟器的主窗口 (LDPlayerMainFrame)
        EnumWindows((hWnd, lParam) =>
        {
            if (IsWindowVisible(hWnd))
            {
                StringBuilder sbClass = new StringBuilder(256);
                GetClassName(hWnd, sbClass, 256);
                if (sbClass.ToString() == "LDPlayerMainFrame")
                {
                    uint pid = 0;
                    GetWindowThreadProcessId(hWnd, out pid);
                    
                    // 确保是 dnplayer.exe 进程的窗口
                    try
                    {
                        var proc = Process.GetProcessById((int)pid);
                        if (proc.ProcessName.Contains("dnplayer", StringComparison.OrdinalIgnoreCase))
                        {
                            StringBuilder sbTitle = new StringBuilder(256);
                            GetWindowText(hWnd, sbTitle, 256);
                            emulators.Add((hWnd, sbTitle.ToString()));
                        }
                    }
                    catch { }
                }
            }
            return true;
        }, IntPtr.Zero);

        if (emulators.Count == 0) return;

        // 2. 按名称排序 (如 IG_01, IG_02 等)
        emulators.Sort((a, b) => string.Compare(a.title, b.title, StringComparison.OrdinalIgnoreCase));

        // 3. 获取主屏幕实际物理工作区大小 (排除任务栏)
        var workArea = System.Windows.Forms.Screen.PrimaryScreen?.WorkingArea ?? new System.Drawing.Rectangle(0, 0, 1920, 1080);
        int screenWidth = workArea.Width;
        int screenHeight = workArea.Height;

        // 4. 计算宫格 (列数和行数)
        int count = emulators.Count;
        int cols = (int)Math.Ceiling(Math.Sqrt(count));
        int rows = (int)Math.Ceiling((double)count / cols);

        // 如果长宽比失调，比如 2个模拟器时 2列1行 会导致极扁，我们可以微调
        // 但简单起见，按列行平分屏幕即可
        int w = screenWidth / cols;
        int h = screenHeight / rows;

        // 5. 遍历并调整每一个模拟器窗口大小
        for (int i = 0; i < count; i++)
        {
            int row = i / cols;
            int col = i % cols;
            int x = workArea.X + (col * w);
            int y = workArea.Y + (row * h);

            IntPtr hWnd = emulators[i].hWnd;
            // 1 = SW_SHOWNORMAL (如果是最小化则恢复)
            ShowWindow(hWnd, 1);
            // 调整窗口位置和大小
            MoveWindow(hWnd, x, y, w, h, true);
        }
    }

    #endregion

    #region 设备配置

    /// <summary>
    /// 修改 CPU 和内存
    /// </summary>
    public void ModifyCpuMemory(int index, int cpu, int memory)
    {
        ExecuteLd($"modify --index {index} --cpu {cpu} --memory {memory}");
    }

    /// <summary>
    /// 修改设备型号
    /// </summary>
    public void ModifyDevice(int index, string vendor, string model)
    {
        ExecuteLd($"modify --index {index} --vendor {vendor} --model {model}");
    }

    /// <summary>
    /// 修改分辨率
    /// </summary>
    public void ModifyResolution(int index, int width, int height, int dpi = 480)
    {
        ExecuteLd($"modify --index {index} --resolution {width},{height},{dpi}");
    }

    /// <summary>
    /// 修改 IMEI
    /// </summary>
    public void ModifyIMEI(int index, string imei)
    {
        ExecuteLd($"modify --index {index} --imei {imei}");
    }

    /// <summary>
    /// 修改 MAC 地址
    /// </summary>
    public void ModifyMAC(int index, string mac)
    {
        ExecuteLd($"modify --index {index} --mac {mac}");
    }

    #endregion

    #region 应用管理

    /// <summary>
    /// 安装 APK
    /// </summary>
    public void InstallApk(int index, string apkPath)
    {
        if (!File.Exists(apkPath))
        {
            throw new FileNotFoundException("APK 文件不存在", apkPath);
        }
        ExecuteLd($"installapp --index {index} --filename \"{apkPath}\"");
    }

    /// <summary>
    /// 安装 APK（覆盖安装）
    /// </summary>
    public void InstallApkReplace(int index, string apkPath)
    {
        if (!File.Exists(apkPath))
        {
            throw new FileNotFoundException("APK 文件不存在", apkPath);
        }
        ExecuteAdb(index, $"install -r \"{apkPath}\"");
    }

    /// <summary>
    /// 尝试从 APK 中解析包名（需要本机已安装 Android SDK Build-Tools）
    /// </summary>
    public bool TryGetPackageNameFromApk(string apkPath, out string packageName, out string detail)
    {
        packageName = string.Empty;
        detail = string.Empty;

        if (!File.Exists(apkPath))
        {
            detail = "APK 文件不存在";
            return false;
        }

        string? aaptPath = TryFindAaptPath();
        if (string.IsNullOrWhiteSpace(aaptPath) || !File.Exists(aaptPath))
        {
            detail = "未找到 aapt.exe（Android SDK Build-Tools 未安装或未在默认目录）";
            return false;
        }

        string output = ExecuteCmd(aaptPath, $"dump badging \"{apkPath}\"");
        if (string.IsNullOrWhiteSpace(output) || output.StartsWith("Exception:", StringComparison.OrdinalIgnoreCase))
        {
            detail = output;
            return false;
        }

        foreach (var line in output.Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries))
        {
            if (!line.StartsWith("package:", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            int idx = line.IndexOf("name='", StringComparison.Ordinal);
            if (idx < 0)
            {
                continue;
            }

            int start = idx + "name='".Length;
            int end = line.IndexOf("'", start, StringComparison.Ordinal);
            if (end <= start)
            {
                continue;
            }

            packageName = line.Substring(start, end - start);
            if (!string.IsNullOrWhiteSpace(packageName))
            {
                return true;
            }
        }

        detail = "aapt 输出中未找到 package name";
        return false;
    }

    /// <summary>
    /// 判断指定包名是否已安装
    /// </summary>
    public bool IsPackageInstalled(int index, string packageName)
    {
        if (string.IsNullOrWhiteSpace(packageName))
        {
            return false;
        }

        EnsureAdbConnected(index, TimeSpan.FromSeconds(20), out _);

        string output = ExecuteAdb(index, $"shell pm path {packageName}");
        return !string.IsNullOrWhiteSpace(output) && output.Contains("package:", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// 覆盖安装 APK，并校验安装结果（优先校验 aapt 解析到的包名）
    /// </summary>
    public bool InstallApkReplaceVerified(int index, string apkPath, string? packageName, out string detail)
    {
        detail = string.Empty;
        if (!File.Exists(apkPath))
        {
            detail = "APK 文件不存在";
            return false;
        }

        if (!EnsureAdbConnected(index, TimeSpan.FromMinutes(1), out string adbDetail))
        {
            detail = string.IsNullOrWhiteSpace(adbDetail) ? "ADB 设备未找到" : adbDetail;
            return false;
        }

        string output = ExecuteAdb(index, $"install -r \"{apkPath}\"");
        if (!string.IsNullOrWhiteSpace(output))
        {
            output = output.Trim();
        }

        // 处理版本降级问题
        if (output.Contains("INSTALL_FAILED_VERSION_DOWNGRADE", StringComparison.OrdinalIgnoreCase))
        {
            output = ExecuteAdb(index, $"install -r -d \"{apkPath}\"").Trim();
        }

        // 处理兼容性问题
        if (output.Contains("INSTALL_FAILED_UPDATE_INCOMPATIBLE", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(packageName))
        {
            ExecuteAdb(index, $"uninstall {packageName}");
            output = ExecuteAdb(index, $"install -r \"{apkPath}\"").Trim();
        }

        // 检查 adb 输出
        if (!output.Contains("Success", StringComparison.OrdinalIgnoreCase))
        {
            detail = string.IsNullOrWhiteSpace(output) ? "adb install 无输出" : output;
            return false;
        }

        // 关键修复：必须校验包名是否真的安装了
        if (!string.IsNullOrWhiteSpace(packageName))
        {
            // 等待 2 秒让安装完成
            System.Threading.Thread.Sleep(2000);
            
            bool installed = IsPackageInstalled(index, packageName);
            if (!installed)
            {
                detail = "adb install 返回 Success，但 pm path 未找到包";
                return false;
            }
        }
        else
        {
            // 如果没有包名，尝试从 APK 文件名判断（备用方案）
            System.Threading.Thread.Sleep(2000);
            string apkFileName = Path.GetFileName(apkPath).ToLower();
            string output2 = ExecuteAdb(index, "shell pm list packages");
            if (!string.IsNullOrWhiteSpace(output2) && !output2.Contains("package:"))
            {
                detail = "安装后未检测到任何包（可能安装失败）";
                return false;
            }
        }

        detail = output;
        return true;
    }

    /// <summary>
    /// 等待模拟器 ADB 设备上线
    /// </summary>
    public bool WaitForAdbOnline(int index, TimeSpan timeout)
    {
        var start = DateTime.UtcNow;
        while (DateTime.UtcNow - start < timeout)
        {
            EnsureAdbConnected(index, TimeSpan.FromSeconds(10), out _);
            string output = ExecuteAdb(index, "get-state");
            if (!string.IsNullOrWhiteSpace(output) && output.Contains("device", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
            System.Threading.Thread.Sleep(1000);
        }
        return false;
    }

    /// <summary>
    /// 等待模拟器系统启动完成
    /// </summary>
    public bool WaitForBootCompleted(int index, TimeSpan timeout)
    {
        var start = DateTime.UtcNow;
        while (DateTime.UtcNow - start < timeout)
        {
            EnsureAdbConnected(index, TimeSpan.FromSeconds(10), out _);
            string output = ExecuteAdb(index, "shell getprop sys.boot_completed");
            if (!string.IsNullOrWhiteSpace(output) && output.Trim().Contains("1", StringComparison.Ordinal))
            {
                return true;
            }
            System.Threading.Thread.Sleep(1500);
        }
        return false;
    }

    private string? TryFindAaptPath()
    {
        try
        {
            string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string sdkRoot = Path.Combine(localAppData, "Android", "Sdk", "build-tools");
            if (!Directory.Exists(sdkRoot))
            {
                return null;
            }

            string? best = null;
            Version? bestVersion = null;

            foreach (var dir in Directory.GetDirectories(sdkRoot))
            {
                string name = Path.GetFileName(dir);
                if (!Version.TryParse(name, out var v))
                {
                    continue;
                }

                string candidate = Path.Combine(dir, "aapt.exe");
                if (!File.Exists(candidate))
                {
                    continue;
                }

                if (bestVersion == null || v > bestVersion)
                {
                    bestVersion = v;
                    best = candidate;
                }
            }

            return best;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// 卸载应用
    /// </summary>
    public void UninstallApp(int index, string packageName)
    {
        ExecuteLd($"uninstallapp --index {index} --packagename {packageName}");
    }

    /// <summary>
    /// 启动应用
    /// </summary>
    public void RunApp(int index, string packageName)
    {
        ExecuteLd($"runapp --index {index} --packagename {packageName}");
    }

    /// <summary>
    /// 停止应用
    /// </summary>
    public void KillApp(int index, string packageName)
    {
        ExecuteLd($"killapp --index {index} --packagename {packageName}");
    }

    #endregion

    #region 文件管理

    /// <summary>
    /// 推送文件到模拟器
    /// </summary>
    public void PushFile(int index, string localPath, string remotePath)
    {
        ExecuteAdb(index, $"push \"{localPath}\" \"{remotePath}\"");
    }

    /// <summary>
    /// 从模拟器拉取文件
    /// </summary>
    public void PullFile(int index, string remotePath, string localPath)
    {
        ExecuteAdb(index, $"pull \"{remotePath}\" \"{localPath}\"");
    }

    /// <summary>
    /// 屏幕截图
    /// </summary>
    public void Screenshot(int index, string savePath)
    {
        string remotePath = "/sdcard/screenshot.png";
        ExecuteAdb(index, $"shell screencap -p {remotePath}");
        PullFile(index, remotePath, savePath);
        ExecuteAdb(index, $"shell rm {remotePath}");
    }

    #endregion

    #region 辅助方法

    private string GetDeviceId(int index)
    {
        int port = 5555 + index * 2;
        return $"127.0.0.1:{port}";
    }

    private bool IsDeviceListed(string devicesOutput, string deviceId)
    {
        if (string.IsNullOrWhiteSpace(devicesOutput))
        {
            return false;
        }

        foreach (var line in devicesOutput.Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries))
        {
            var trimmed = line.Trim();
            if (trimmed.StartsWith(deviceId + "\t", StringComparison.OrdinalIgnoreCase) &&
                trimmed.Contains("\tdevice", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private bool EnsureAdbConnected(int index, TimeSpan timeout, out string detail)
    {
        detail = string.Empty;
        string deviceId = GetDeviceId(index);
        string adbPath = Path.Combine(_ldPlayerPath, _adbExe);

        if (!File.Exists(adbPath))
        {
            detail = $"adb 不存在: {adbPath}";
            return false;
        }

        var start = DateTime.UtcNow;
        while (DateTime.UtcNow - start < timeout)
        {
            ExecuteCmd(adbPath, "start-server");

            string devices = ExecuteCmd(adbPath, "devices");
            if (IsDeviceListed(devices, deviceId))
            {
                return true;
            }

            string connect = ExecuteCmd(adbPath, $"connect {deviceId}");
            if (!string.IsNullOrWhiteSpace(connect) && connect.StartsWith("Exception:", StringComparison.OrdinalIgnoreCase))
            {
                detail = connect;
            }

            devices = ExecuteCmd(adbPath, "devices");
            if (IsDeviceListed(devices, deviceId))
            {
                return true;
            }

            detail = string.IsNullOrWhiteSpace(connect) ? devices : connect;
            System.Threading.Thread.Sleep(1200);
        }

        return false;
    }

    /// <summary>
    /// 执行 ADB 命令
    /// </summary>
    private string ExecuteAdb(int index, string command)
    {
        string deviceId = GetDeviceId(index);
        return ExecuteCmd(Path.Combine(_ldPlayerPath, _adbExe), $"-s {deviceId} {command}");
    }

    /// <summary>
    /// 执行雷电控制台命令
    /// </summary>
    private string ExecuteLd(string command)
    {
        return ExecuteCmd(Path.Combine(_ldPlayerPath, _consoleExe), command);
    }

    /// <summary>
    /// 执行外部命令
    /// </summary>
    private string ExecuteCmd(string fileName, string arguments)
    {
        try
        {
            if (!File.Exists(fileName))
            {
                return $"Exception: File not found: {fileName}";
            }

            // 注册编码提供程序以支持 GBK
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            
            ProcessStartInfo psi = new ProcessStartInfo
            {
                FileName = fileName,
                Arguments = arguments,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.GetEncoding("gbk", 
                    new EncoderExceptionFallback(), 
                    new DecoderExceptionFallback()),
                StandardErrorEncoding = Encoding.GetEncoding("gbk",
                    new EncoderExceptionFallback(),
                    new DecoderExceptionFallback()),
                WorkingDirectory = _ldPlayerPath,
                Verb = "runas"
            };

            using (Process? process = Process.Start(psi))
            {
                if (process == null)
                {
                    return "Exception: Failed to start process";
                }

                string output = process.StandardOutput.ReadToEnd();
                string error = process.StandardError.ReadToEnd();
                process.WaitForExit();

                if (!string.IsNullOrEmpty(error) && string.IsNullOrEmpty(output))
                {
                    return error;
                }

                return output;
            }
        }
        catch (Exception ex)
        {
            return $"Exception: {ex.Message}";
        }
    }

    #endregion

    #region 共享目录配置

    /// <summary>
    /// 配置模拟器的共享目录
    /// </summary>
    public void ConfigureSharedDirectory(int index)
    {
        try
        {
            _sharedDirectoryService.GetSimulatorSharedPath(index);

            string sharedRoot = _sharedDirectoryService.SharedDirectoryPath;
            string sharedConfig = $"{sharedRoot};/sdcard/Download/shared";
            ExecuteLd($"modify --index {index} --shared \"{sharedConfig}\"");
            
            // 复制当前 Token 到模拟器专用目录
            var authInfo = _sharedDirectoryService.LoadAuthInfo();
            if (authInfo != null)
            {
                _sharedDirectoryService.SaveTokenText(authInfo.AccessToken);
            }
            
            Debug.WriteLine($"模拟器 {index} 共享目录配置完成: {sharedRoot}");
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"配置模拟器 {index} 共享目录失败: {ex.Message}");
            // 共享目录配置失败不影响主流程
        }
    }

    /// <summary>
    /// 为所有模拟器配置共享目录
    /// </summary>
    public void ConfigureSharedDirectoryForAll()
    {
        try
        {
            var simulators = GetSimulatorList();
            foreach (var (index, _, _) in simulators)
            {
                ConfigureSharedDirectory(index);
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"配置所有模拟器共享目录失败: {ex.Message}");
        }
    }

    #endregion
}
