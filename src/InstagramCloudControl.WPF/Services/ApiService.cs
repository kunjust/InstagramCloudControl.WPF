using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using InstagramCloudControl.WPF.Models;

namespace InstagramCloudControl.WPF.Services;

/// <summary>
/// API 服务类，处理所有 HTTP 请求
/// </summary>
public class ApiService
{
    private readonly HttpClient _httpClient;
    private readonly string _baseUrl = "http://162.251.92.8:5000";

    /// <summary>
    /// 当前访问令牌
    /// </summary>
    public string? AccessToken { get; private set; }

    /// <summary>
    /// 是否已登录
    /// </summary>
    public bool IsAuthenticated => !string.IsNullOrWhiteSpace(AccessToken);

    /// <summary>
    /// 构造函数
    /// </summary>
    public ApiService()
    {
        _httpClient = new HttpClient();
        _httpClient.BaseAddress = new Uri(_baseUrl);
        _httpClient.Timeout = TimeSpan.FromSeconds(30);

        // 设置默认请求头
        _httpClient.DefaultRequestHeaders.Accept.Add(
            new MediaTypeWithQualityHeaderValue("application/json"));
    }

    /// <summary>
    /// 设置访问令牌
    /// </summary>
    public void SetAccessToken(string token)
    {
        AccessToken = token;
        _httpClient.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", token);
    }

    /// <summary>
    /// 清除访问令牌
    /// </summary>
    public void ClearAccessToken()
    {
        AccessToken = null;
        _httpClient.DefaultRequestHeaders.Authorization = null;
    }

    /// <summary>
    /// 用户登录
    /// </summary>
    public async Task<LoginResponse> LoginAsync(string email, string password)
    {
        var request = new LoginRequest
        {
            Email = email,
            Password = password
        };

        var response = await _httpClient.PostAsJsonAsync("/api/auth/login", request);
        var content = await response.Content.ReadAsStringAsync();

        if (response.IsSuccessStatusCode)
        {
            var result = JsonSerializer.Deserialize<LoginResponse>(content, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            });

            if (result != null && !string.IsNullOrWhiteSpace(result.AccessToken))
            {
                SetAccessToken(result.AccessToken);
                return result;
            }

            throw new Exception("登录响应格式错误");
        }

        // 处理错误
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            throw new Exception("账号或密码错误");
        }
        else if (response.StatusCode == System.Net.HttpStatusCode.Forbidden)
        {
            throw new Exception("账号待审核或已禁用");
        }
        else
        {
            var error = JsonSerializer.Deserialize<ApiErrorResponse>(content, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            });
            var errorMessage = error?.Title ?? $"登录失败：{response.StatusCode}";
            throw new Exception(errorMessage);
        }
    }

    /// <summary>
    /// 用户注册
    /// </summary>
    public async Task RegisterAsync(string email, string password)
    {
        var request = new { email, password };

        var response = await _httpClient.PostAsJsonAsync("/api/auth/register", request);
        var content = await response.Content.ReadAsStringAsync();

        if (!response.IsSuccessStatusCode)
        {
            var error = JsonSerializer.Deserialize<ApiErrorResponse>(content, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            });
            var errorMessage = error?.Title ?? $"注册失败：{response.StatusCode}";
            throw new Exception(errorMessage);
        }
    }

    /// <summary>
    /// 获取当前用户信息
    /// </summary>
    public async Task<UserInfo?> GetCurrentUserAsync()
    {
        EnsureAuthenticated();

        var response = await _httpClient.GetAsync("/api/auth/me");
        var content = await response.Content.ReadAsStringAsync();

        if (response.IsSuccessStatusCode)
        {
            return JsonSerializer.Deserialize<UserInfo>(content, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            });
        }

        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            ClearAccessToken();
            throw new Exception("登录已过期，请重新登录");
        }

        return null;
    }

    /// <summary>
    /// 确保已登录
    /// </summary>
    private void EnsureAuthenticated()
    {
        if (!IsAuthenticated)
        {
            throw new InvalidOperationException("请先登录");
        }
    }

    /// <summary>
    /// 通用的 GET 请求
    /// </summary>
    public async Task<T?> GetAsync<T>(string url) where T : class
    {
        EnsureAuthenticated();

        var response = await _httpClient.GetAsync(url);

        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            ClearAccessToken();
            throw new Exception("登录已过期，请重新登录");
        }

        response.EnsureSuccessStatusCode();

        var content = await response.Content.ReadAsStringAsync();
        return JsonSerializer.Deserialize<T>(content, new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        });
    }

    /// <summary>
    /// 通用的 POST 请求
    /// </summary>
    public async Task<TResponse?> PostAsync<TRequest, TResponse>(string url, TRequest data)
        where TRequest : class
        where TResponse : class
    {
        EnsureAuthenticated();

        var response = await _httpClient.PostAsJsonAsync(url, data);

        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            ClearAccessToken();
            throw new Exception("登录已过期，请重新登录");
        }

        response.EnsureSuccessStatusCode();

        var content = await response.Content.ReadAsStringAsync();
        return JsonSerializer.Deserialize<TResponse>(content, new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        });
    }

    /// <summary>
    /// 通用的 POST 请求（无响应内容）
    /// </summary>
    public async Task PostAsync<TRequest>(string url, TRequest data) where TRequest : class
    {
        EnsureAuthenticated();

        var response = await _httpClient.PostAsJsonAsync(url, data);

        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            ClearAccessToken();
            throw new Exception("登录已过期，请重新登录");
        }

        response.EnsureSuccessStatusCode();
    }

    /// <summary>
    /// 通用的 PUT 请求
    /// </summary>
    public async Task PutAsync<TRequest>(string url, TRequest data) where TRequest : class
    {
        EnsureAuthenticated();

        var response = await _httpClient.PutAsJsonAsync(url, data);

        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            ClearAccessToken();
            throw new Exception("登录已过期，请重新登录");
        }

        response.EnsureSuccessStatusCode();
    }

    /// <summary>
    /// 通用的 DELETE 请求
    /// </summary>
    public async Task DeleteAsync(string url)
    {
        EnsureAuthenticated();

        var response = await _httpClient.DeleteAsync(url);

        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            ClearAccessToken();
            throw new Exception("登录已过期，请重新登录");
        }

        response.EnsureSuccessStatusCode();
    }

    #region 邮箱账号管理

    /// <summary>
    /// 获取当前用户的所有邮箱账号
    /// </summary>
    public async Task<List<OutlookAccount>> GetMyAccountsAsync()
    {
        EnsureAuthenticated();

        var response = await _httpClient.GetAsync("/api/accounts/my");
        var content = await response.Content.ReadAsStringAsync();

        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            ClearAccessToken();
            throw new Exception("登录已过期，请重新登录");
        }

        response.EnsureSuccessStatusCode();

        return JsonSerializer.Deserialize<List<OutlookAccount>>(content, new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        }) ?? new List<OutlookAccount>();
    }

    /// <summary>
    /// 查询邮箱账号列表（分页）
    /// </summary>
    public async Task<PagedResult<OutlookAccount>> GetAccountsAsync(string? keyword = null, int page = 1, int pageSize = 20)
    {
        EnsureAuthenticated();

        var url = $"/api/accounts?page={page}&pageSize={pageSize}";
        if (!string.IsNullOrWhiteSpace(keyword))
        {
            url += $"&keyword={Uri.EscapeDataString(keyword)}";
        }

        var response = await _httpClient.GetAsync(url);
        var content = await response.Content.ReadAsStringAsync();

        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            ClearAccessToken();
            throw new Exception("登录已过期，请重新登录");
        }

        response.EnsureSuccessStatusCode();

        return JsonSerializer.Deserialize<PagedResult<OutlookAccount>>(content, new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        }) ?? new PagedResult<OutlookAccount>();
    }

    /// <summary>
    /// 获取第一个可用的邮箱账号
    /// </summary>
    public async Task<OutlookAccount?> GetFirstAvailableAccountAsync()
    {
        EnsureAuthenticated();

        var response = await _httpClient.GetAsync("/api/accounts/first-available");
        
        if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            return null;
        }

        var content = await response.Content.ReadAsStringAsync();

        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            ClearAccessToken();
            throw new Exception("登录已过期，请重新登录");
        }

        response.EnsureSuccessStatusCode();

        return JsonSerializer.Deserialize<OutlookAccount>(content, new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        });
    }

    /// <summary>
    /// 批量导入邮箱账号
    /// </summary>
    public async Task ImportAccountsAsync(string content, string mode = "replace", string? ownerUserId = null)
    {
        EnsureAuthenticated();

        var request = new ImportRequest
        {
            Source = new ImportSource
            {
                Type = "text",
                Content = content
            },
            Mode = mode,
            OwnerUserId = ownerUserId
        };

        var response = await _httpClient.PostAsJsonAsync("/api/accounts/import", request);

        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            ClearAccessToken();
            throw new Exception("登录已过期，请重新登录");
        }

        if (!response.IsSuccessStatusCode)
        {
            var responseContent = await response.Content.ReadAsStringAsync();
            var error = JsonSerializer.Deserialize<ApiErrorResponse>(responseContent, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            });
            throw new Exception(error?.Title ?? $"导入失败：{response.StatusCode}");
        }
    }

    /// <summary>
    /// 切换账号启用状态
    /// </summary>
    public async Task ToggleAccountAsync(string accountId)
    {
        EnsureAuthenticated();

        var response = await _httpClient.PostAsync($"/api/accounts/{accountId}/toggle", null);

        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            ClearAccessToken();
            throw new Exception("登录已过期，请重新登录");
        }

        response.EnsureSuccessStatusCode();
    }

    /// <summary>
    /// 更新账号排序
    /// </summary>
    public async Task UpdateAccountSortOrderAsync(string accountId, int sortOrder)
    {
        EnsureAuthenticated();

        var request = new UpdateSortOrderRequest { SortOrder = sortOrder };
        var response = await _httpClient.PostAsJsonAsync($"/api/accounts/{accountId}/sort", request);

        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            ClearAccessToken();
            throw new Exception("登录已过期，请重新登录");
        }

        response.EnsureSuccessStatusCode();
    }

    #endregion
}
