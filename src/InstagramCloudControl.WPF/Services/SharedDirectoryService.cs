using System;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using InstagramCloudControl.WPF.Models;

namespace InstagramCloudControl.WPF.Services;

/// <summary>
/// 共享目录服务，用于管理 Token 和模拟器共享目录
/// </summary>
public class SharedDirectoryService
{
    private readonly string _baseDirectory;
    private readonly string _sharedDirectory;
    private readonly string _tokenFilePath;
    private readonly string _configFilePath;

    /// <summary>
    /// 共享目录路径（供模拟器挂载）
    /// </summary>
    public string SharedDirectoryPath => _sharedDirectory;

    /// <summary>
    /// Token 文件路径
    /// </summary>
    public string TokenFilePath => _tokenFilePath;

    /// <summary>
    /// 构造函数
    /// </summary>
    public SharedDirectoryService()
    {
        _baseDirectory = AppDomain.CurrentDomain.BaseDirectory;

        string devSharedDirectory = Path.GetFullPath(Path.Combine(
            _baseDirectory, "..", "..", "..", "..", "..", "shared"));

        if (Directory.Exists(devSharedDirectory) || Directory.Exists(Path.GetDirectoryName(devSharedDirectory)!))
        {
            _sharedDirectory = devSharedDirectory;
        }
        else
        {
            _sharedDirectory = Path.Combine(_baseDirectory, "shared");
        }
        _tokenFilePath = Path.Combine(_sharedDirectory, "auth_token.json");
        _configFilePath = Path.Combine(_sharedDirectory, "app_config.json");

        // 确保共享目录存在
        EnsureSharedDirectoryExists();
    }

    /// <summary>
    /// 确保共享目录存在
    /// </summary>
    private void EnsureSharedDirectoryExists()
    {
        if (!Directory.Exists(_sharedDirectory))
        {
            Directory.CreateDirectory(_sharedDirectory);
        }
    }

    /// <summary>
    /// 保存认证信息到共享目录
    /// </summary>
    public void SaveAuthInfo(LoginResponse response)
    {
        try
        {
            EnsureSharedDirectoryExists();

            var authData = new AuthData
            {
                AccessToken = response.AccessToken,
                TokenType = response.TokenType,
                ExpiresIn = response.ExpiresIn,
                CreatedAt = DateTime.Now,
                User = response.User
            };

            var json = JsonSerializer.Serialize(authData, new JsonSerializerOptions
            {
                WriteIndented = true
            });

            File.WriteAllText(_tokenFilePath, json);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"保存认证信息失败: {ex.Message}");
        }
    }

    /// <summary>
    /// 从共享目录读取认证信息
    /// </summary>
    public AuthData? LoadAuthInfo()
    {
        try
        {
            if (!File.Exists(_tokenFilePath))
            {
                return null;
            }

            var json = File.ReadAllText(_tokenFilePath);
            return JsonSerializer.Deserialize<AuthData>(json);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"读取认证信息失败: {ex.Message}");
            return null;
        }
    }

    /// <summary>
    /// 清除认证信息
    /// </summary>
    public void ClearAuthInfo()
    {
        try
        {
            if (File.Exists(_tokenFilePath))
            {
                File.Delete(_tokenFilePath);
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"清除认证信息失败: {ex.Message}");
        }
    }

    /// <summary>
    /// 保存应用配置（供 EasyClick 使用）
    /// </summary>
    public void SaveAppConfig(AppConfig config)
    {
        try
        {
            EnsureSharedDirectoryExists();

            var json = JsonSerializer.Serialize(config, new JsonSerializerOptions
            {
                WriteIndented = true
            });

            File.WriteAllText(_configFilePath, json);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"保存应用配置失败: {ex.Message}");
        }
    }

    /// <summary>
    /// 读取应用配置
    /// </summary>
    public AppConfig? LoadAppConfig()
    {
        try
        {
            if (!File.Exists(_configFilePath))
            {
                return null;
            }

            var json = File.ReadAllText(_configFilePath);
            return JsonSerializer.Deserialize<AppConfig>(json);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"读取应用配置失败: {ex.Message}");
            return null;
        }
    }

    /// <summary>
    /// 保存简化 Token 文件（供 EasyClick 直接读取）
    /// </summary>
    public void SaveTokenText(string token)
    {
        try
        {
            EnsureSharedDirectoryExists();

            var tokenFile = Path.Combine(_sharedDirectory, "token.txt");
            File.WriteAllText(tokenFile, token);

            var localShared = Path.Combine(_baseDirectory, "shared");
            try
            {
                if (!Directory.Exists(localShared))
                {
                    Directory.CreateDirectory(localShared);
                }
                File.WriteAllText(Path.Combine(localShared, "token.txt"), token);
            }
            catch
            {
            }
        }
        catch
        {
        }
    }

    public void SaveServiceIpText(string serviceUrl)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(serviceUrl))
            {
                return;
            }

            EnsureSharedDirectoryExists();
            var content = serviceUrl.Trim();
            var ipFile = Path.Combine(_sharedDirectory, "IP.TXT");
            File.WriteAllText(ipFile, content);

            var localShared = Path.Combine(_baseDirectory, "shared");
            try
            {
                if (!Directory.Exists(localShared))
                {
                    Directory.CreateDirectory(localShared);
                }

                File.WriteAllText(Path.Combine(localShared, "IP.TXT"), content);
            }
            catch
            {
            }
        }
        catch
        {
        }
    }

    /// <summary>
    /// 获取模拟器共享目录路径
    /// </summary>
    public string GetSimulatorSharedPath(int simulatorIndex)
    {
        var simulatorDir = Path.Combine(_sharedDirectory, $"simulator_{simulatorIndex}");
        if (!Directory.Exists(simulatorDir))
        {
            Directory.CreateDirectory(simulatorDir);
        }

        string inDir = Path.Combine(simulatorDir, "in");
        if (!Directory.Exists(inDir))
        {
            Directory.CreateDirectory(inDir);
        }

        string outDir = Path.Combine(simulatorDir, "out");
        if (!Directory.Exists(outDir))
        {
            Directory.CreateDirectory(outDir);
        }
        return simulatorDir;
    }

    /// <summary>
    /// 清除所有模拟器 Token 文件
    /// </summary>
    public void ClearAllSimulatorTokens()
    {
        try
        {
            var tokenFile = Path.Combine(_sharedDirectory, "token.txt");
            if (File.Exists(tokenFile))
            {
                File.Delete(tokenFile);
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"清除模拟器 Token 文件失败: {ex.Message}");
        }
    }
}

/// <summary>
/// 认证数据
/// </summary>
public class AuthData
{
    public string AccessToken { get; set; } = string.Empty;
    public string TokenType { get; set; } = string.Empty;
    public int ExpiresIn { get; set; }
    public DateTime CreatedAt { get; set; }
    public UserInfo? User { get; set; }

    /// <summary>
    /// 是否已过期
    /// </summary>
    public bool IsExpired => DateTime.Now > CreatedAt.AddSeconds(ExpiresIn);
}

/// <summary>
/// 应用配置
/// </summary>
public class AppConfig
{
    /// <summary>
    /// API 基础地址
    /// </summary>
    public string ApiBaseUrl { get; set; } = "http://162.251.92.8:5000";

    /// <summary>
    /// 应用版本
    /// </summary>
    public string Version { get; set; } = "1.0.0";

    /// <summary>
    /// 最后更新时间
    /// </summary>
    public DateTime LastUpdated { get; set; } = DateTime.Now;

    /// <summary>
    /// 共享目录路径（在模拟器内的路径）
    /// </summary>
    public string SharedPathInSimulator { get; set; } = "/sdcard/Download/shared";

    /// <summary>
    /// 验证码有效时间窗（分钟）
    /// </summary>
    public int VerificationCodeWindowMinutes { get; set; } = 10;
}
