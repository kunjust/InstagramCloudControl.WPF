using System.Collections.Generic;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace InstagramCloudControl.WPF.Services;

public class GraphTokenRefreshService
{
    private const string TokenEndpoint = "https://login.microsoftonline.com/consumers/oauth2/v2.0/token";
    private readonly HttpClient _httpClient;

    public GraphTokenRefreshService()
    {
        _httpClient = new HttpClient();
    }

    public async Task<(string? AccessToken, string? RefreshToken, string? ErrorReason)> RefreshAsync(string clientId, string refreshToken, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(clientId))
        {
            return (null, null, "CLIENT_ID_MISSING");
        }

        if (string.IsNullOrWhiteSpace(refreshToken))
        {
            return (null, null, "REFRESH_TOKEN_MISSING");
        }

        var tokenRequest = new Dictionary<string, string>
        {
            ["client_id"] = clientId,
            ["grant_type"] = "refresh_token",
            ["refresh_token"] = refreshToken,
            ["scope"] = "https://graph.microsoft.com/.default"
        };

        HttpResponseMessage response;
        string content;
        try
        {
            response = await _httpClient.PostAsync(TokenEndpoint, new FormUrlEncodedContent(tokenRequest), ct);
            content = await response.Content.ReadAsStringAsync(ct);
        }
        catch
        {
            return (null, null, "TOKEN_REFRESH_TRANSPORT_ERROR");
        }

        if (!response.IsSuccessStatusCode)
        {
            try
            {
                var error = JsonSerializer.Deserialize<OAuthErrorResponse>(content);
                if (error != null && !string.IsNullOrWhiteSpace(error.Error))
                {
                    if (error.Error.Equals("invalid_grant", System.StringComparison.OrdinalIgnoreCase))
                    {
                        return (null, null, "TOKEN_REFRESH_INVALID_GRANT");
                    }

                    return (null, null, $"TOKEN_REFRESH_HTTP_{error.Error.ToUpperInvariant()}");
                }
            }
            catch
            {
            }

            return (null, null, $"TOKEN_REFRESH_HTTP_{(int)response.StatusCode}");
        }

        OAuthTokenResponse? tokenResponse;
        try
        {
            tokenResponse = JsonSerializer.Deserialize<OAuthTokenResponse>(content);
        }
        catch
        {
            return (null, null, "TOKEN_REFRESH_PARSE_FAILED");
        }

        if (string.IsNullOrWhiteSpace(tokenResponse?.AccessToken))
        {
            return (null, null, "TOKEN_REFRESH_EMPTY_ACCESS_TOKEN");
        }

        return (tokenResponse.AccessToken, tokenResponse.RefreshToken, null);
    }

    private sealed class OAuthTokenResponse
    {
        [JsonPropertyName("access_token")]
        public string AccessToken { get; set; } = string.Empty;

        [JsonPropertyName("refresh_token")]
        public string RefreshToken { get; set; } = string.Empty;
    }

    private sealed class OAuthErrorResponse
    {
        [JsonPropertyName("error")]
        public string Error { get; set; } = string.Empty;
    }
}

