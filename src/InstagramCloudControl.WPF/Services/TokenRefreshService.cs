using System;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using InstagramCloudControl.WPF.Models;

namespace InstagramCloudControl.WPF.Services;

public sealed class TokenRefreshService : IDisposable
{
    private readonly ApiService _api;
    private readonly SharedDirectoryService _shared;
    private readonly TimeSpan _interval;

    private Timer? _timer;
    private int _running;

    public bool IsRunning => _timer != null;

    public TokenRefreshService(ApiService api, SharedDirectoryService shared, TimeSpan? interval = null)
    {
        _api = api;
        _shared = shared;
        _interval = interval ?? TimeSpan.FromMinutes(30);
    }

    public void Start()
    {
        if (_timer != null)
        {
            return;
        }

        _timer = new Timer(async _ => await TickAsync().ConfigureAwait(false), null, _interval, _interval);
    }

    public void Stop()
    {
        _timer?.Dispose();
        _timer = null;
    }

    private async Task TickAsync()
    {
        if (Interlocked.Exchange(ref _running, 1) == 1)
        {
            return;
        }

        try
        {
            var auth = _shared.LoadAuthInfo();
            if (auth == null || string.IsNullOrWhiteSpace(auth.AccessToken))
            {
                return;
            }

            _api.SetAccessToken(auth.AccessToken);

            var creds = TryLoadSavedCredentials();
            if (creds != null)
            {
                try
                {
                    var response = await _api.LoginAsync(creds.Username, creds.Password).ConfigureAwait(false);
                    if (!string.IsNullOrWhiteSpace(response.AccessToken) && response.User != null)
                    {
                        _shared.SaveAuthInfo(response);
                        _shared.SaveTokenText(response.AccessToken);
                        return;
                    }
                }
                catch
                {
                }
            }

            _shared.SaveTokenText(auth.AccessToken);
        }
        finally
        {
            Interlocked.Exchange(ref _running, 0);
        }
    }

    private SavedCredentials? TryLoadSavedCredentials()
    {
        try
        {
            string basePath = AppDomain.CurrentDomain.BaseDirectory;
            string credentialsPath = Path.Combine(basePath, "saved_credentials.json");
            if (!File.Exists(credentialsPath))
            {
                return null;
            }

            var json = File.ReadAllText(credentialsPath);
            var credentials = JsonSerializer.Deserialize<SavedCredentials>(json);
            if (credentials == null)
            {
                return null;
            }

            if (!credentials.RememberMe)
            {
                return null;
            }

            if (string.IsNullOrWhiteSpace(credentials.Username) || string.IsNullOrWhiteSpace(credentials.Password))
            {
                return null;
            }

            return credentials;
        }
        catch
        {
            return null;
        }
    }

    public void Dispose()
    {
        Stop();
    }

    private sealed class SavedCredentials
    {
        public string Username { get; set; } = string.Empty;
        public string Password { get; set; } = string.Empty;
        public bool RememberMe { get; set; }
    }
}
