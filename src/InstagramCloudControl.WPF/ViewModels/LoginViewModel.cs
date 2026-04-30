using System;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using InstagramCloudControl.WPF.Models;
using InstagramCloudControl.WPF.Services;

namespace InstagramCloudControl.WPF.ViewModels;

/// <summary>
/// 登录窗口 ViewModel
/// </summary>
public partial class LoginViewModel : ObservableObject
{
    private const string SavedCredentialsFile = "saved_credentials.json";

    private readonly ApiService _apiService;
    private readonly AuthDbService _authDbService;
    private readonly SharedDirectoryService _sharedDirectoryService;
    private readonly TokenRefreshService _tokenRefreshService;

    [ObservableProperty]
    private string _username = string.Empty;

    [ObservableProperty]
    private string _password = string.Empty;

    [ObservableProperty]
    private bool _rememberMe;

    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    private string _errorMessage = string.Empty;

    [ObservableProperty]
    private string _passwordVisibilityIcon = "👁️";

    /// <summary>
    /// 当前登录用户信息
    /// </summary>
    public UserInfo? CurrentUser { get; private set; }

    /// <summary>
    /// API 服务实例（供外部使用）
    /// </summary>
    public ApiService ApiService => _apiService;

    /// <summary>
    /// 是否有错误
    /// </summary>
    public bool HasError => !string.IsNullOrWhiteSpace(ErrorMessage);

    /// <summary>
    /// 登录成功事件
    /// </summary>
    public event EventHandler<UserInfo>? LoginSuccessful;

    /// <summary>
    /// 构造函数
    /// </summary>
    public LoginViewModel()
    {
        _apiService = AppSession.Instance.Api;
        _authDbService = AppSession.Instance.AuthDb;
        _sharedDirectoryService = AppSession.Instance.Shared;
        _tokenRefreshService = AppSession.Instance.TokenRefresh;

        // 加载保存的凭据
        LoadSavedCredentials();

        // 尝试加载已保存的 Token
        LoadSavedToken();
    }

    /// <summary>
    /// 加载保存的凭据
    /// </summary>
    private void LoadSavedCredentials()
    {
        try
        {
            string basePath = AppDomain.CurrentDomain.BaseDirectory;
            string credentialsPath = Path.Combine(basePath, SavedCredentialsFile);

            if (File.Exists(credentialsPath))
            {
                var json = File.ReadAllText(credentialsPath);
                var credentials = JsonSerializer.Deserialize<SavedCredentials>(json);
                if (credentials != null)
                {
                    Username = credentials.Username;
                    Password = credentials.Password;
                    RememberMe = credentials.RememberMe;
                }
            }
        }
        catch
        {
            // 加载失败，忽略
        }
    }

    /// <summary>
    /// 加载保存的 Token
    /// </summary>
    private void LoadSavedToken()
    {
        try
        {
            var auth = _sharedDirectoryService.LoadAuthInfo();
            if (auth == null || string.IsNullOrWhiteSpace(auth.AccessToken))
            {
                return;
            }

            var expiresAt = auth.CreatedAt.AddSeconds(auth.ExpiresIn);
            if (expiresAt > DateTime.Now)
            {
                _apiService.SetAccessToken(auth.AccessToken);
                _tokenRefreshService.Start();
            }
        }
        catch
        {
            // 加载失败，忽略
        }
    }

    /// <summary>
    /// 保存凭据
    /// </summary>
    private void SaveCredentials(string accessToken, int expiresIn, UserInfo user)
    {
        try
        {
            string basePath = AppDomain.CurrentDomain.BaseDirectory;

            if (RememberMe)
            {
                // 保存用户名密码
                var credentials = new SavedCredentials
                {
                    Username = Username,
                    Password = Password,
                    RememberMe = true
                };
                File.WriteAllText(
                    Path.Combine(basePath, SavedCredentialsFile),
                    JsonSerializer.Serialize(credentials));
            }
            else
            {
                // 删除保存的凭据
                var credentialsPath = Path.Combine(basePath, SavedCredentialsFile);
                if (File.Exists(credentialsPath))
                {
                    File.Delete(credentialsPath);
                }
            }

            // 保存到共享目录（供 EasyClick 和模拟器使用）
            var loginResponse = new LoginResponse
            {
                AccessToken = accessToken,
                TokenType = "Bearer",
                ExpiresIn = expiresIn,
                User = user
            };
            _sharedDirectoryService.SaveAuthInfo(loginResponse);
            _sharedDirectoryService.SaveTokenText(accessToken);
            _sharedDirectoryService.SaveAppConfig(new AppConfig
            {
                ApiBaseUrl = "http://162.251.92.8:5000",
                Version = "1.0.0",
                LastUpdated = DateTime.Now,
                SharedPathInSimulator = "/sdcard/Download/shared"
            });

            _tokenRefreshService.Start();
        }
        catch
        {
            // 保存失败，忽略
        }
    }

    /// <summary>
    /// 错误消息变化时更新 HasError
    /// </summary>
    partial void OnErrorMessageChanged(string value)
    {
        OnPropertyChanged(nameof(HasError));
    }

    /// <summary>
    /// 登录命令
    /// </summary>
    [RelayCommand]
    private async Task LoginAsync()
    {
        // 清除之前的错误
        ErrorMessage = string.Empty;

        // 验证输入
        if (string.IsNullOrWhiteSpace(Username))
        {
            ErrorMessage = "请输入邮箱/用户名";
            return;
        }

        if (string.IsNullOrWhiteSpace(Password))
        {
            ErrorMessage = "请输入密码";
            return;
        }

        IsLoading = true;

        try
        {
            // 使用数据库直连验证登录
            var user = await _authDbService.LoginAsync(Username, Password);

            if (user != null)
            {
                CurrentUser = user;

                // 生成假 Token 替代原本从 API 获取的 Token
                string fakeToken = $"fake-token-{Guid.NewGuid()}";
                int expiresIn = 3600 * 24; // 1天过期

                // 更新 ApiService 的 Token（如果其他地方仍然需要）
                _apiService.SetAccessToken(fakeToken);

                // 保存凭据和 Token
                SaveCredentials(fakeToken, expiresIn, user);

                // 触发登录成功事件
                LoginSuccessful?.Invoke(this, user);
            }
            else
            {
                ErrorMessage = "登录成功但未返回用户信息";
            }
        }
        catch (Exception ex)
        {
            ErrorMessage = ex.Message;
        }
        finally
        {
            IsLoading = false;
        }
    }

    /// <summary>
    /// 退出登录
    /// </summary>
    public void Logout()
    {
        _apiService.ClearAccessToken();
        CurrentUser = null;

        // 清除共享目录中的认证信息
        try
        {
            _tokenRefreshService.Stop();
            _sharedDirectoryService.ClearAuthInfo();
            _sharedDirectoryService.ClearAllSimulatorTokens();
        }
        catch
        {
            // 忽略错误
        }
    }

    /// <summary>
    /// 保存的凭据数据
    /// </summary>
    private class SavedCredentials
    {
        public string Username { get; set; } = string.Empty;
        public string Password { get; set; } = string.Empty;
        public bool RememberMe { get; set; }
    }

}
