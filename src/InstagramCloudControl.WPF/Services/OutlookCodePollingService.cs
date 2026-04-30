using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;

namespace InstagramCloudControl.WPF.Services;

public class OutlookCodePollingService
{
    private const int DefaultVerificationCodeWindowMinutes = 10;
    private static readonly int[] DegradeRetrySeconds = { 10, 30, 50, 60 };
    private readonly EmailManagementDbService _emailDb;
    private readonly MailboxSecretProtector _secretProtector;
    private readonly GraphTokenRefreshService _tokenRefreshService;
    private readonly HttpClient _httpClient;
    private readonly ConcurrentDictionary<string, CancellationTokenSource> _activePollers = new();

    public OutlookCodePollingService(
        EmailManagementDbService emailDb,
        MailboxSecretProtector secretProtector,
        GraphTokenRefreshService tokenRefreshService)
    {
        _emailDb = emailDb;
        _secretProtector = secretProtector;
        _tokenRefreshService = tokenRefreshService;
        _httpClient = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(10)
        };
    }

    public bool TryStartPolling(string ownerUserId, string mailboxAccountId, string email)
    {
        if (string.IsNullOrWhiteSpace(ownerUserId) ||
            string.IsNullOrWhiteSpace(mailboxAccountId) ||
            string.IsNullOrWhiteSpace(email))
        {
            Log("[验证码轮询] 创建任务失败：参数无效");
            return false;
        }

        var cts = new CancellationTokenSource();
        if (!_activePollers.TryAdd(mailboxAccountId, cts))
        {
            Log($"[验证码轮询] 跳过重复任务：{email} ({mailboxAccountId})");
            return false;
        }

        Log($"[验证码轮询] 创建任务成功：{email} ({mailboxAccountId})");
        _ = Task.Run(() => PollLoopAsync(ownerUserId, mailboxAccountId, email, cts.Token), cts.Token);
        return true;
    }

    public void StopPolling(string mailboxAccountId)
    {
        if (_activePollers.TryRemove(mailboxAccountId, out var cts))
        {
            cts.Cancel();
            cts.Dispose();
        }
    }

    public void StopAll()
    {
        foreach (var key in _activePollers.Keys)
        {
            StopPolling(key);
        }
    }

    private async Task PollLoopAsync(string ownerUserId, string mailboxAccountId, string email, CancellationToken token)
    {
        var maxDuration = TimeSpan.FromMinutes(1);
        var startedAt = DateTime.UtcNow;
        var attempts = 0;
        var pickReleased = false;
        var timedOut = false;

        try
        {
            var refreshContext = await _emailDb.GetMailboxRefreshTokenContextAsync(mailboxAccountId);
            if (refreshContext.RefreshTokenCiphertext == null || refreshContext.RefreshTokenCiphertext.Length == 0)
            {
                Log($"[验证码轮询] 邮箱 {email} token 不可用：{MapTokenErrorReason(refreshContext.ErrorReason)}，快速降级结束");
                return;
            }

            if (!_secretProtector.TryDecryptFromBytes(refreshContext.RefreshTokenCiphertext, out var refreshToken) ||
                string.IsNullOrWhiteSpace(refreshToken))
            {
                Log($"[验证码轮询] 邮箱 {email} token 不可用：{MapTokenErrorReason("TOKEN_DECRYPT_FAILED")}，快速降级结束");
                return;
            }

            var refreshResult = await TryRefreshWithDegradeRetryAsync(
                email,
                refreshContext.ClientId ?? string.Empty,
                refreshToken,
                token);
            if (!refreshResult.Success || string.IsNullOrWhiteSpace(refreshResult.AccessToken))
            {
                return;
            }

            UpdateAuthorization(refreshResult.AccessToken);
            if (!string.IsNullOrWhiteSpace(refreshResult.RefreshToken))
            {
                refreshToken = refreshResult.RefreshToken;
            }
            var verificationCodeWindow = ResolveVerificationCodeWindow();

            while (!token.IsCancellationRequested)
            {
                if (DateTime.UtcNow - startedAt >= maxDuration)
                {
                    timedOut = true;
                    await _emailDb.MarkMailboxTaskTimedOutAsync(ownerUserId, mailboxAccountId, "TIMEOUT_1_MINUTE");
                    pickReleased = true;
                    Log($"[验证码轮询] 邮箱 {email} 已超时 1 分钟，任务丢弃");
                    return;
                }

                attempts++;
                Log($"[验证码轮询] 第 {attempts} 次拉取：{email}");
                var fetchResult = await FetchLatestCodeAsync(email, token);
                if (fetchResult.TokenInvalid)
                {
                    Log($"[验证码轮询] 邮箱 {email} access_token 已失效（401/403），开始阶梯式刷新");
                    refreshResult = await TryRefreshWithDegradeRetryAsync(
                        email,
                        refreshContext.ClientId ?? string.Empty,
                        refreshToken,
                        token);
                    if (!refreshResult.Success || string.IsNullOrWhiteSpace(refreshResult.AccessToken))
                    {
                        return;
                    }

                    UpdateAuthorization(refreshResult.AccessToken);
                    if (!string.IsNullOrWhiteSpace(refreshResult.RefreshToken))
                    {
                        refreshToken = refreshResult.RefreshToken;
                    }

                    continue;
                }

                if (fetchResult.InvalidReason == InvalidCodeReason.EmailMismatch)
                {
                    Log($"[验证码轮询] 邮箱 {email} 邮箱不匹配忽略：邮件内容未包含当前领取邮箱");
                }
                else if (fetchResult.InvalidReason == InvalidCodeReason.CodeFormatInvalid)
                {
                    Log($"[验证码轮询] 邮箱 {email} 验证码格式无效忽略：仅允许严格6位连续数字");
                }

                if (!string.IsNullOrWhiteSpace(fetchResult.Code))
                {
                    var pickedAt = await _emailDb.GetLatestPickedAtAsync(ownerUserId, mailboxAccountId);
                    if (!pickedAt.HasValue)
                    {
                        Log($"[验证码轮询] 邮箱 {email} 缺少领取时间，历史验证码已忽略：{fetchResult.Code}");
                        continue;
                    }

                    if (!fetchResult.EmailReceivedAtUtc.HasValue)
                    {
                        Log($"[验证码轮询] 邮箱 {email} 缺少邮件时间，历史验证码已忽略：{fetchResult.Code}");
                        continue;
                    }

                    var diff = (fetchResult.EmailReceivedAtUtc.Value - pickedAt.Value).Duration();
                    if (diff > verificationCodeWindow)
                    {
                        Log($"[验证码轮询] 邮箱 {email} 超窗忽略：{fetchResult.Code}，邮件时间与领取时间差 {Math.Round(diff.TotalSeconds)} 秒，时间窗 {verificationCodeWindow.TotalMinutes} 分钟");
                        continue;
                    }

                    await _emailDb.SaveVerificationCodeAsync(mailboxAccountId, fetchResult.Code, fetchResult.EmailReceivedAtUtc.Value);
                    await _emailDb.MarkMailboxPickUsedAsync(ownerUserId, mailboxAccountId);
                    pickReleased = true;
                    Log($"[验证码轮询] 邮箱 {email} 获取成功，任务结束");
                    return;
                }

                var retryDelaySeconds = ResolveRetryDelaySeconds(attempts);
                Log($"[验证码轮询] 邮箱 {email} {retryDelaySeconds} 秒后重试");
                await Task.Delay(TimeSpan.FromSeconds(retryDelaySeconds), token);
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            Log($"[验证码轮询] 邮箱 {email} 异常: {ex.Message}");
        }
        finally
        {
            if (!pickReleased && !timedOut)
            {
                try
                {
                    await _emailDb.MarkMailboxPickUsedAsync(ownerUserId, mailboxAccountId);
                }
                catch
                {
                }
            }

            StopPolling(mailboxAccountId);
        }
    }

    private async Task<(bool Success, string? AccessToken, string? RefreshToken, string? ErrorReason)> TryRefreshWithDegradeRetryAsync(
        string email,
        string clientId,
        string refreshToken,
        CancellationToken token)
    {
        for (var attempt = 1; ; attempt++)
        {
            var refreshResult = await _tokenRefreshService.RefreshAsync(clientId, refreshToken, token);
            if (!string.IsNullOrWhiteSpace(refreshResult.AccessToken))
            {
                if (attempt > 1)
                {
                    Log($"[验证码轮询] 邮箱 {email} token 刷新成功（第 {attempt} 次）");
                }

                return (true, refreshResult.AccessToken, refreshResult.RefreshToken, null);
            }

            var reason = MapTokenErrorReason(refreshResult.ErrorReason);
            if (attempt > DegradeRetrySeconds.Length)
            {
                Log($"[验证码轮询] 邮箱 {email} token 刷新失败：{reason}，阶梯重试已结束");
                return (false, null, null, refreshResult.ErrorReason);
            }

            var delaySeconds = DegradeRetrySeconds[attempt - 1];
            Log($"[验证码轮询] 邮箱 {email} token 刷新失败：{reason}，{delaySeconds} 秒后第 {attempt + 1} 次重试");
            await Task.Delay(TimeSpan.FromSeconds(delaySeconds), token);
        }
    }

    private async Task<CodeFetchResult> FetchLatestCodeAsync(string email, CancellationToken token)
    {
        var endpoints = new[]
        {
            "https://graph.microsoft.com/v1.0/me/messages?$top=10&$select=subject,bodyPreview,body,receivedDateTime,toRecipients",
            "https://outlook.office.com/api/v2.0/me/messages?$top=10&$select=Subject,BodyPreview,Body,DateTimeReceived,ToRecipients"
        };

        var lastInvalidReason = InvalidCodeReason.None;

        foreach (var endpoint in endpoints)
        {
            try
            {
                using var response = await _httpClient.GetAsync(endpoint, token);
                if (response.StatusCode == HttpStatusCode.Unauthorized || response.StatusCode == HttpStatusCode.Forbidden)
                {
                    return new CodeFetchResult(null, null, true, InvalidCodeReason.None);
                }

                if (!response.IsSuccessStatusCode)
                {
                    continue;
                }

                var body = await response.Content.ReadAsStringAsync(token);
                if (string.IsNullOrWhiteSpace(body))
                {
                    continue;
                }

                using var json = JsonDocument.Parse(body);
                if (TryExtractLatestCodeWithReceivedAt(json.RootElement, email, out var code, out var emailReceivedAtUtc, out var invalidReason) &&
                    !string.IsNullOrWhiteSpace(code))
                {
                    return new CodeFetchResult(code, emailReceivedAtUtc, false, InvalidCodeReason.None);
                }

                if (invalidReason != InvalidCodeReason.None)
                {
                    lastInvalidReason = invalidReason;
                }
            }
            catch
            {
            }
        }

        return new CodeFetchResult(null, null, false, lastInvalidReason);
    }

    private void UpdateAuthorization(string mailboxToken)
    {
        _httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", mailboxToken);
    }

    private static string MapTokenErrorReason(string? errorReason)
    {
        return errorReason switch
        {
            "TOKEN_MISSING" => "数据库未找到 token",
            "TOKEN_TABLE_NOT_FOUND" => "未找到 token 存储表",
            "TOKEN_DECRYPT_REQUIRED" => "token 为受保护密文，当前服务无法解密",
            "TOKEN_DECRYPT_FAILED" => "token 解密失败",
            "TOKEN_FORMAT_INVALID" => "token 格式错误",
            "TOKEN_QUERY_FAILED" => "token 查询失败",
            "CLIENT_ID_MISSING" => "邮箱缺少 client_id",
            "REFRESH_TOKEN_MISSING" => "邮箱缺少 refresh_token",
            "TOKEN_REFRESH_TRANSPORT_ERROR" => "token 刷新网络异常",
            "TOKEN_REFRESH_INVALID_GRANT" => "refresh_token 已失效",
            "TOKEN_REFRESH_PARSE_FAILED" => "token 刷新响应解析失败",
            "TOKEN_REFRESH_EMPTY_ACCESS_TOKEN" => "token 刷新返回空 access_token",
            "DATABASE_NAME_MISSING" => "数据库配置缺失",
            "INVALID_MAILBOX_ACCOUNT_ID" => "mailbox_account_id 无效",
            _ => "未知错误"
        };
    }

    private static TimeSpan ResolveVerificationCodeWindow()
    {
        try
        {
            var appConfig = AppSession.Instance.Shared.LoadAppConfig();
            var minutes = appConfig?.VerificationCodeWindowMinutes ?? DefaultVerificationCodeWindowMinutes;
            if (minutes <= 0)
            {
                minutes = DefaultVerificationCodeWindowMinutes;
            }

            return TimeSpan.FromMinutes(minutes);
        }
        catch
        {
            return TimeSpan.FromMinutes(DefaultVerificationCodeWindowMinutes);
        }
    }

    private static int ResolveRetryDelaySeconds(int attempts)
    {
        if (attempts <= 0)
        {
            return DegradeRetrySeconds[0];
        }

        var index = attempts - 1;
        if (index >= DegradeRetrySeconds.Length)
        {
            return DegradeRetrySeconds[^1];
        }

        return DegradeRetrySeconds[index];
    }

    private static bool TryExtractLatestCodeWithReceivedAt(
        JsonElement root,
        string expectedEmail,
        out string? code,
        out DateTime? emailReceivedAtUtc,
        out InvalidCodeReason invalidReason)
    {
        code = null;
        emailReceivedAtUtc = null;
        invalidReason = InvalidCodeReason.None;
        var fallbackReason = InvalidCodeReason.None;

        if (root.ValueKind == JsonValueKind.Object &&
            root.TryGetProperty("value", out var valueElement) &&
            valueElement.ValueKind == JsonValueKind.Array)
        {
            if (TryExtractCodeFromMessages(valueElement, expectedEmail, out code, out emailReceivedAtUtc, out invalidReason))
            {
                return true;
            }
        }

        if (root.ValueKind == JsonValueKind.Array)
        {
            if (TryExtractCodeFromMessages(root, expectedEmail, out code, out emailReceivedAtUtc, out invalidReason))
            {
                return true;
            }
        }

        if (root.ValueKind == JsonValueKind.Object &&
            TryExtractCodeFromMessage(root, expectedEmail, out var fallbackCode, out var fallbackReceivedAt, out var fallbackReasonInMessage))
        {
            if (!string.IsNullOrWhiteSpace(fallbackCode))
            {
                code = fallbackCode;
                emailReceivedAtUtc = fallbackReceivedAt;
                return true;
            }

            fallbackReason = fallbackReasonInMessage;
        }

        if (invalidReason == InvalidCodeReason.None)
        {
            invalidReason = fallbackReason;
        }

        return false;
    }

    private static bool TryExtractCodeFromMessages(
        JsonElement messages,
        string expectedEmail,
        out string? code,
        out DateTime? emailReceivedAtUtc,
        out InvalidCodeReason invalidReason)
    {
        code = null;
        emailReceivedAtUtc = null;
        invalidReason = InvalidCodeReason.None;

        if (messages.ValueKind != JsonValueKind.Array)
        {
            return false;
        }

        foreach (var message in messages.EnumerateArray())
        {
            if (TryExtractCodeFromMessage(message, expectedEmail, out var currentCode, out var receivedAtUtc, out var currentReason))
            {
                code = currentCode;
                emailReceivedAtUtc = receivedAtUtc;
                return true;
            }

            if (invalidReason == InvalidCodeReason.None && currentReason != InvalidCodeReason.None)
            {
                invalidReason = currentReason;
            }
        }

        return false;
    }

    private static bool TryExtractCodeFromMessage(
        JsonElement message,
        string expectedEmail,
        out string? code,
        out DateTime? emailReceivedAtUtc,
        out InvalidCodeReason invalidReason)
    {
        code = null;
        emailReceivedAtUtc = null;
        invalidReason = InvalidCodeReason.None;

        if (message.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        var messageText = BuildMessageSearchText(message);
        if (!string.IsNullOrWhiteSpace(expectedEmail) &&
            !messageText.Contains(expectedEmail, StringComparison.OrdinalIgnoreCase))
        {
            invalidReason = InvalidCodeReason.EmailMismatch;
            return false;
        }

        if (!TryParseCodeFromText(messageText, out code) || string.IsNullOrWhiteSpace(code))
        {
            invalidReason = InvalidCodeReason.CodeFormatInvalid;
            return false;
        }

        emailReceivedAtUtc = TryExtractMessageReceivedAtUtc(message);
        return true;
    }

    private static string BuildMessageSearchText(JsonElement message)
    {
        if (message.ValueKind != JsonValueKind.Object)
        {
            return string.Empty;
        }

        var parts = new List<string>();
        AppendStringProperty(parts, message, "subject");
        AppendStringProperty(parts, message, "bodyPreview");

        if (TryGetPropertyIgnoreCase(message, "body", out var body) &&
            body.ValueKind == JsonValueKind.Object &&
            TryGetPropertyIgnoreCase(body, "content", out var bodyContent) &&
            bodyContent.ValueKind == JsonValueKind.String)
        {
            var content = bodyContent.GetString();
            if (!string.IsNullOrWhiteSpace(content))
            {
                parts.Add(content);
            }
        }

        AppendRecipientAddresses(parts, message, "toRecipients");
        AppendRecipientAddresses(parts, message, "ccRecipients");

        return string.Join("\n", parts);
    }

    private static DateTime? TryExtractMessageReceivedAtUtc(JsonElement message)
    {
        if (message.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        if (TryGetPropertyIgnoreCase(message, "receivedDateTime", out var graphReceived) &&
            graphReceived.ValueKind == JsonValueKind.String &&
            TryParseUtcDateTime(graphReceived.GetString(), out var graphReceivedAt))
        {
            return graphReceivedAt;
        }

        if (TryGetPropertyIgnoreCase(message, "DateTimeReceived", out var outlookReceived) &&
            outlookReceived.ValueKind == JsonValueKind.String &&
            TryParseUtcDateTime(outlookReceived.GetString(), out var outlookReceivedAt))
        {
            return outlookReceivedAt;
        }

        return null;
    }

    private static bool TryGetPropertyIgnoreCase(JsonElement element, string propertyName, out JsonElement value)
    {
        foreach (var property in element.EnumerateObject())
        {
            if (string.Equals(property.Name, propertyName, StringComparison.OrdinalIgnoreCase))
            {
                value = property.Value;
                return true;
            }
        }

        value = default;
        return false;
    }

    private static bool TryParseUtcDateTime(string? raw, out DateTime utcDateTime)
    {
        utcDateTime = default;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        if (DateTimeOffset.TryParse(raw, out var dateTimeOffset))
        {
            utcDateTime = dateTimeOffset.UtcDateTime;
            return true;
        }

        if (DateTime.TryParse(raw, out var dateTime))
        {
            utcDateTime = dateTime.Kind == DateTimeKind.Utc ? dateTime : DateTime.SpecifyKind(dateTime, DateTimeKind.Utc);
            return true;
        }

        return false;
    }

    private static bool TryParseCodeFromText(string? text, out string? code)
    {
        code = null;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var match = Regex.Match(text, "(?<!\\d)\\d{6}(?!\\d)");
        if (!match.Success)
        {
            return false;
        }

        code = match.Value;
        return true;
    }

    private static void AppendStringProperty(List<string> parts, JsonElement message, string propertyName)
    {
        if (TryGetPropertyIgnoreCase(message, propertyName, out var property) &&
            property.ValueKind == JsonValueKind.String)
        {
            var value = property.GetString();
            if (!string.IsNullOrWhiteSpace(value))
            {
                parts.Add(value);
            }
        }
    }

    private static void AppendRecipientAddresses(List<string> parts, JsonElement message, string propertyName)
    {
        if (!TryGetPropertyIgnoreCase(message, propertyName, out var recipients) ||
            recipients.ValueKind != JsonValueKind.Array)
        {
            return;
        }

        foreach (var recipient in recipients.EnumerateArray())
        {
            if (recipient.ValueKind != JsonValueKind.Object ||
                !TryGetPropertyIgnoreCase(recipient, "emailAddress", out var emailAddress) ||
                emailAddress.ValueKind != JsonValueKind.Object ||
                !TryGetPropertyIgnoreCase(emailAddress, "address", out var address) ||
                address.ValueKind != JsonValueKind.String)
            {
                continue;
            }

            var addressValue = address.GetString();
            if (!string.IsNullOrWhiteSpace(addressValue))
            {
                parts.Add(addressValue);
            }
        }
    }

    private readonly record struct CodeFetchResult(
        string? Code,
        DateTime? EmailReceivedAtUtc,
        bool TokenInvalid,
        InvalidCodeReason InvalidReason);

    private enum InvalidCodeReason
    {
        None = 0,
        EmailMismatch = 1,
        CodeFormatInvalid = 2
    }

    private static void Log(string message)
    {
        var vm = AppSession.Instance.MainViewModel;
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
