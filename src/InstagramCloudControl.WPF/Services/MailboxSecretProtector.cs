using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;

namespace InstagramCloudControl.WPF.Services;

public class MailboxSecretProtector
{
    private readonly IDataProtector[] _protectors;

    public MailboxSecretProtector()
    {
        static IDataProtector CreateProtectorFromServices(string appName)
        {
            var services = new ServiceCollection();
            services.AddDataProtection().SetApplicationName(appName);
            var provider = services.BuildServiceProvider();
            var dp = provider.GetRequiredService<IDataProtectionProvider>();
            return dp.CreateProtector("Outlook.Secrets.v1");
        }

        static IDataProtector CreateProtectorFromDirectory(string keyDir, string appName)
        {
            var services = new ServiceCollection();
            services.AddDataProtection()
                .PersistKeysToFileSystem(new DirectoryInfo(keyDir))
                .SetApplicationName(appName);
            var provider = services.BuildServiceProvider();
            var dp = provider.GetRequiredService<IDataProtectionProvider>();
            return dp.CreateProtector("Outlook.Secrets.v1");
        }

        var protectors = new List<IDataProtector>
        {
            CreateProtectorFromServices("Outlook.Transport"),
            CreateProtectorFromServices("Outlook"),
            CreateProtectorFromServices("InstagramCloudControl.WPF"),
            CreateProtectorFromServices(@"D:\代码\AI开发的项目\outlook\src\Outlook.Transport"),
            CreateProtectorFromServices(@"D:\代码\AI开发的项目\outlook")
        };

        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var candidateKeyDirs = new[]
        {
            Path.Combine(localAppData, "ASP.NET", "DataProtection-Keys"),
            Path.Combine(localAppData, "DataProtection-Keys"),
            Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "DataProtection-Keys")
        };
        var candidateAppNames = new[]
        {
            "Outlook.Transport",
            "Outlook",
            @"D:\代码\AI开发的项目\outlook\src\Outlook.Transport",
            @"D:\代码\AI开发的项目\outlook",
            "InstagramCloudControl.WPF"
        };

        foreach (var dir in candidateKeyDirs)
        {
            if (!Directory.Exists(dir))
            {
                continue;
            }

            foreach (var appName in candidateAppNames)
            {
                try
                {
                    protectors.Add(CreateProtectorFromDirectory(dir, appName));
                }
                catch
                {
                }
            }
        }

        _protectors = protectors.ToArray();
    }

    public bool TryDecryptFromBytes(byte[] ciphertext, out string? plaintext)
    {
        plaintext = null;
        if (ciphertext == null || ciphertext.Length == 0)
        {
            return false;
        }

        var protectedPayload = System.Text.Encoding.UTF8.GetString(ciphertext);
        foreach (var protector in _protectors)
        {
            try
            {
                plaintext = protector.Unprotect(protectedPayload);
                return !string.IsNullOrWhiteSpace(plaintext);
            }
            catch
            {
            }
        }

        var rawToken = protectedPayload.Trim();
        if (LooksLikePlainToken(rawToken))
        {
            plaintext = rawToken;
            return true;
        }

        return false;
    }

    private static bool LooksLikePlainToken(string token)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            return false;
        }

        if (token.Length < 20)
        {
            return false;
        }

        return !token.Contains(' ');
    }
}
