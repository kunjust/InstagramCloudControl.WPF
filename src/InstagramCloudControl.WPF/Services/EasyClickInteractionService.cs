using System;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using InstagramCloudControl.WPF.Models;
using InstagramCloudControl.WPF.ViewModels;

namespace InstagramCloudControl.WPF.Services;

/// <summary>
/// EasyClick 交互服务，提供本地 HTTP 接口供模拟器内脚本调用
/// </summary>
public class EasyClickInteractionService
{
    private HttpListener? _listener;
    private CancellationTokenSource? _cts;
    private readonly int _port;
    private readonly string _prefix;
    private static readonly Queue<string> _pendingLogs = new();
    private static readonly object _pendingLogsLock = new();

    /// <summary>
    /// 构造函数
    /// </summary>
    /// <param name="port">监听端口</param>
    /// <param name="listenHost">监听主机，默认使用 + 以支持外部访问</param>
    public EasyClickInteractionService(int port = 25565, string listenHost = "+")
    {
        if (port < 1 || port > 65535)
        {
            throw new ArgumentOutOfRangeException(nameof(port), "端口范围必须在 1-65535 之间");
        }

        var host = string.IsNullOrWhiteSpace(listenHost) ? "+" : listenHost.Trim();
        _port = port;
        _prefix = $"http://{host}:{port}/";
    }

    /// <summary>
    /// 启动服务
    /// </summary>
    public void Start()
    {
        if (_listener != null && _listener.IsListening)
            return;

        try
        {
            _listener = new HttpListener();
            _listener.Prefixes.Add(_prefix);
            _listener.Start();
            EmitStartupHints();

            _cts = new CancellationTokenSource();
            _ = Task.Run(() => ListenAsync(_cts.Token));
        }
        catch (Exception ex)
        {
            throw new Exception($"启动 EasyClick 交互服务失败: {ex.Message}", ex);
        }
    }

    /// <summary>
    /// 停止服务
    /// </summary>
    public void Stop()
    {
        if (_listener == null)
            return;

        _cts?.Cancel();

        try
        {
            if (_listener.IsListening)
                _listener.Stop();

            _listener.Close();
        }
        catch
        {
            // Ignore exceptions during stop
        }
        finally
        {
            _listener = null;
        }
    }

    public void NotifyMainViewModelReady()
    {
        var hasPendingLogs = false;
        lock (_pendingLogsLock)
        {
            hasPendingLogs = _pendingLogs.Count > 0;
        }

        EmitStartupHints();

        if (hasPendingLogs)
        {
            AppendMainLog("[EasyClick服务] 已同步启动日志到主界面");
        }
    }

    /// <summary>
    /// 监听请求
    /// </summary>
    private async Task ListenAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested && _listener != null && _listener.IsListening)
        {
            try
            {
                var context = await _listener.GetContextAsync();
                _ = Task.Run(() => HandleRequestAsync(context), token);
            }
            catch (HttpListenerException)
            {
                // Listener stopped
                break;
            }
            catch (ObjectDisposedException)
            {
                // Listener disposed
                break;
            }
            catch (Exception)
            {
                // Continue on other exceptions
            }
        }
    }

    /// <summary>
    /// 处理 HTTP 请求路由
    /// </summary>
    private async Task HandleRequestAsync(HttpListenerContext context)
    {
        var request = context.Request;
        var response = context.Response;

        try
        {
            var path = request.Url?.AbsolutePath.ToLower();
            var method = request.HttpMethod.ToUpper();

            // 设置跨域
            response.AppendHeader("Access-Control-Allow-Origin", "*");
            response.AppendHeader("Access-Control-Allow-Headers", "*");
            response.AppendHeader("Access-Control-Allow-Methods", "GET, POST, OPTIONS");

            if (method == "OPTIONS")
            {
                response.StatusCode = 200;
                return;
            }

            if (method == "GET" && path == "/api/task")
            {
                response.ContentType = "application/json";
                response.ContentEncoding = Encoding.UTF8;
                await HandleGetSingleTaskAsync(context);
            }
            else if (method == "GET" && path == "/api/task/single")
            {
                response.ContentType = "application/json";
                response.ContentEncoding = Encoding.UTF8;
                await HandleGetSingleTaskAsync(context);
            }
            else if (method == "GET" && path == "/api/benchmark")
            {
                response.ContentType = "application/json";
                response.ContentEncoding = Encoding.UTF8;
                await HandleGetSingleBenchmarkAsync(context);
            }
            else if (method == "GET" && path == "/api/benchmark/single")
            {
                response.ContentType = "application/json";
                response.ContentEncoding = Encoding.UTF8;
                await HandleGetSingleBenchmarkAsync(context);
            }
            else if (method == "GET" && path == "/api/benchmark/list")
            {
                response.ContentType = "application/json";
                response.ContentEncoding = Encoding.UTF8;
                await HandleGetBenchmarkListAsync(context);
            }
            else if (method == "POST" && path == "/api/benchmark/available")
            {
                response.ContentType = "application/json";
                response.ContentEncoding = Encoding.UTF8;
                await HandleMarkBenchmarkAvailableAsync(context);
            }
            else if (method == "GET" && path == "/api/config")
            {
                response.ContentType = "application/json";
                response.ContentEncoding = Encoding.UTF8;
                await HandleGetApi2ConfigAsync(context);
            }
            else if (method == "GET" && path == "/api/ids")
            {
                response.ContentType = "application/json";
                response.ContentEncoding = Encoding.UTF8;
                await HandleGetApi2IdsAsync(context);
            }
            else if (method == "GET" && path == "/api/lexicon")
            {
                response.ContentType = "application/json";
                response.ContentEncoding = Encoding.UTF8;
                await HandleGetApi2LexiconAsync(context);
            }
            else if (method == "POST" && path == "/api/report/result")
            {
                response.ContentType = "application/json";
                response.ContentEncoding = Encoding.UTF8;
                await HandlePostApi2ResultAsync(context);
            }
            else if (method == "POST" && path == "/api/report/registration")
            {
                response.ContentType = "application/json";
                response.ContentEncoding = Encoding.UTF8;
                await HandlePostRegistrationResultAsync(context);
            }
            else if (method == "POST" && path == "/api/report/heartbeat")
            {
                response.ContentType = "application/json";
                response.ContentEncoding = Encoding.UTF8;
                await HandlePostApi2HeartbeatAsync(context);
            }
            else if (method == "GET" && path == "/api/code")
            {
                response.ContentType = "application/json";
                response.ContentEncoding = Encoding.UTF8;
                await HandleGetCodeAsync(context);
            }
            else if (method == "POST" && path == "/api/report")
            {
                response.ContentType = "application/json";
                response.ContentEncoding = Encoding.UTF8;
                await HandlePostReportAsync(context);
            }
            else if (method == "GET" && path == "/api/ping")
            {
                response.ContentType = "application/json";
                response.ContentEncoding = Encoding.UTF8;
                await HandlePingAsync(context);
            }
            else if (method == "GET" && path == "/api/network")
            {
                response.ContentType = "application/json";
                response.ContentEncoding = Encoding.UTF8;
                await HandleNetworkAsync(context);
            }
            else if (method == "GET" && path == "/swagger.json")
            {
                response.ContentType = "application/json";
                response.ContentEncoding = Encoding.UTF8;
                await HandleSwaggerJsonAsync(context);
            }
            else if (method == "GET" && (path == "/" || path == "/swagger" || path == "/index.html"))
            {
                await HandleSwaggerUiAsync(context);
            }
            else
            {
                response.ContentType = "application/json";
                response.ContentEncoding = Encoding.UTF8;
                response.StatusCode = 404;
                await WriteResponseAsync(response, new { success = false, message = "未找到接口" });
            }
        }
        catch (Exception ex)
        {
            response.ContentType = "application/json";
            response.ContentEncoding = Encoding.UTF8;
            response.StatusCode = 500;
            await WriteResponseAsync(response, new { success = false, message = ex.Message });
        }
        finally
        {
            response.Close();
        }
    }

    /// <summary>
    /// 响应内容写入
    /// </summary>
    private async Task WriteResponseAsync(HttpListenerResponse response, object data)
    {
        var json = JsonSerializer.Serialize(data, new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        });

        var buffer = Encoding.UTF8.GetBytes(json);
        response.ContentLength64 = buffer.Length;
        await response.OutputStream.WriteAsync(buffer, 0, buffer.Length);
    }

    #region 接口实现

    private void EmitStartupHints()
    {
        AppendMainLog($"[EasyClick服务] ✓ 已启动，监听地址：{_prefix}");
        var addresses = GetRecommendedHostAddresses();
        var preferredUrl = $"http://127.0.0.1:{_port}/";
        var preferredHost = "127.0.0.1";
        if (addresses.Count > 0)
        {
            var formatted = string.Join("，", addresses.Select(address => $"http://{address}:{_port}/"));
            AppendMainLog($"[EasyClick服务] 推荐宿主机访问地址：{formatted}");
            preferredHost = GetPreferredHostAddress(addresses);
            preferredUrl = $"http://{preferredHost}:{_port}/";
        }
        else
        {
            AppendMainLog($"[EasyClick服务] 推荐宿主机访问地址：http://127.0.0.1:{_port}/");
        }

        var vm = AppSession.Instance.MainViewModel;
        if (vm != null)
        {
            var dispatcher = Application.Current?.Dispatcher;
            if (dispatcher == null || dispatcher.CheckAccess())
            {
                vm.ApiIpAddress = preferredHost;
            }
            else
            {
                dispatcher.Invoke(() => vm.ApiIpAddress = preferredHost);
            }
        }

        AppendMainLog($"[EasyClick服务] 模拟器常用别名提示：10.0.2.2（示例：http://10.0.2.2:{_port}/）");
    }

    private static List<string> GetRecommendedHostAddresses()
    {
        var result = new List<string>();
        foreach (var networkInterface in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (networkInterface.OperationalStatus != OperationalStatus.Up)
            {
                continue;
            }

            if (networkInterface.NetworkInterfaceType == NetworkInterfaceType.Loopback)
            {
                continue;
            }

            var description = networkInterface.Description.ToLowerInvariant();
            if (description.Contains("virtual") || 
                description.Contains("hyper-v") || 
                description.Contains("vmware") || 
                description.Contains("vbox") ||
                description.Contains("loopback"))
            {
                continue; // 过滤掉常见的虚拟网卡
            }

            var ipProperties = networkInterface.GetIPProperties();
            foreach (var unicastAddress in ipProperties.UnicastAddresses)
            {
                if (unicastAddress.Address.AddressFamily != AddressFamily.InterNetwork)
                {
                    continue;
                }

                var ip = unicastAddress.Address.ToString();
                if (ip.StartsWith("169.254.", StringComparison.Ordinal))
                {
                    continue; // 过滤自动专用 IP
                }

                if (!result.Contains(ip))
                {
                    result.Add(ip);
                }
            }
        }

        return result;
    }

    private static string GetPreferredHostAddress(List<string> addresses)
    {
        foreach (var address in addresses)
        {
            if (address.StartsWith("192.168.", StringComparison.Ordinal))
            {
                return address;
            }
        }

        foreach (var address in addresses)
        {
            if (address.StartsWith("10.", StringComparison.Ordinal) || address.StartsWith("172.", StringComparison.Ordinal))
            {
                return address;
            }
        }

        return addresses[0];
    }

    /// <summary>
    /// 返回在线接口调试文档页面 (类似 Swagger)
    /// </summary>
    private async Task HandleSwaggerUiAsync(HttpListenerContext context)
    {
        var html = @"<!doctype html>
<html>
<head>
  <meta charset=""utf-8"">
  <title>EasyClick 控制端 API 接口文档</title>
  <script type=""module"" src=""https://unpkg.com/rapidoc/dist/rapidoc-min.js""></script>
</head>
<body>
  <rapi-doc
    spec-url=""/swagger.json""
    theme=""dark""
    render-style=""read""
    show-header=""false""
    allow-authentication=""false""
    allow-server-selection=""false"">
  </rapi-doc>
</body>
</html>";

        context.Response.ContentType = "text/html";
        context.Response.ContentEncoding = Encoding.UTF8;
        context.Response.StatusCode = 200;
        var buffer = Encoding.UTF8.GetBytes(html);
        context.Response.ContentLength64 = buffer.Length;
        await context.Response.OutputStream.WriteAsync(buffer, 0, buffer.Length);
    }

    /// <summary>
    /// 返回 Swagger JSON 定义
    /// </summary>
    private async Task HandleSwaggerJsonAsync(HttpListenerContext context)
    {
        var jsonTemplate = @"{
  ""openapi"": ""3.0.0"",
  ""info"": {
    ""title"": ""EasyClick 控制端 API 接口文档"",
    ""version"": ""1.2.0"",
    ""description"": ""用于控制端 (WPF) 与操作端 (EasyClick) 交互的本地 HTTP 接口。已包含用户隔离单邮箱领取、对标领取与验证码轮询说明。filterReason 枚举：AUTH_REQUIRED、NO_UNUSED_MAILBOX、NO_UNUSED_BENCHMARK。""
  },
  ""servers"": [
    { ""url"": ""http://127.0.0.1:__PORT__"" }
  ],
  ""paths"": {
    ""/api/task"": {
      ""get"": {
        ""summary"": ""按当前登录用户领取单个邮箱任务(兼容路径)"",
        ""responses"": {
          ""200"": {
            ""description"": ""成功"",
            ""content"": {
              ""application/json"": {
                ""schema"": { ""$ref"": ""#/components/schemas/TaskResult"" },
                ""examples"": {
                  ""success"": {
                    ""value"": {
                      ""success"": true,
                      ""data"": {
                        ""action"": ""register"",
                        ""mailboxAccountId"": ""7c51d8a5-28c4-4da2-9d6a-a7d6e27e8f73"",
                        ""email"": ""user1@outlook.com"",
                        ""password"": """",
                        ""ownerUserId"": ""2ad9b064-2341-460a-acef-c61a68a8fd9f"",
                        ""message"": ""获取任务成功""
                      }
                    }
                  }
                }
              }
            }
          }
        }
      }
    },
    ""/api/task/single"": {
      ""get"": {
        ""summary"": ""按当前登录用户领取单个邮箱任务"",
        ""description"": ""仅分配“未出码邮箱”：要求 last_verification_code 为空且 verification_code_event 不存在记录。并发安全：同一邮箱不会在并发请求中被重复分配。领取成功后后台自动启动验证码轮询任务。"",
        ""responses"": {
          ""200"": {
            ""description"": ""成功"",
            ""content"": {
              ""application/json"": {
                ""schema"": { ""$ref"": ""#/components/schemas/TaskResult"" },
                ""examples"": {
                  ""success"": {
                    ""value"": {
                      ""success"": true,
                      ""data"": {
                        ""action"": ""register"",
                        ""mailboxAccountId"": ""7c51d8a5-28c4-4da2-9d6a-a7d6e27e8f73"",
                        ""email"": ""user1@outlook.com"",
                        ""password"": """",
                        ""ownerUserId"": ""2ad9b064-2341-460a-acef-c61a68a8fd9f"",
                        ""message"": ""获取未出码邮箱任务成功""
                      }
                    }
                  },
                  ""wait"": {
                    ""value"": {
                      ""success"": true,
                      ""data"": {
                        ""action"": ""wait"",
                        ""ownerUserId"": ""2ad9b064-2341-460a-acef-c61a68a8fd9f"",
                        ""filterReason"": ""NO_UNUSED_MAILBOX"",
                        ""message"": ""当前用户暂无未出码可用邮箱账号""
                      }
                    }
                  }
                }
              }
            },
            ""401"": {
              ""description"": ""未登录或登录态失效"",
              ""content"": {
                ""application/json"": {
                  ""example"": { ""success"": false, ""filterReason"": ""AUTH_REQUIRED"", ""message"": ""未登录或登录信息失效"" }
                }
              }
            }
          }
        }
      }
    },
    ""/api/benchmark"": {
      ""get"": {
        ""summary"": ""领取单个对标（兼容路径）"",
        ""responses"": {
          ""200"": {
            ""description"": ""成功"",
            ""content"": {
              ""application/json"": {
                ""schema"": { ""$ref"": ""#/components/schemas/TaskResult"" },
                ""examples"": {
                  ""success"": {
                    ""value"": {
                      ""success"": true,
                      ""data"": {
                        ""action"": ""benchmark"",
                        ""benchmarkId"": ""b1ed282e-bfca-4f0d-bf24-f5f6cc84f252"",
                        ""benchmarkValue"": ""@target_account_001"",
                        ""message"": ""获取对标成功""
                      }
                    }
                  }
                }
              }
            }
          }
        }
      }
    },
    ""/api/benchmark/single"": {
      ""get"": {
        ""summary"": ""领取单个对标"",
        ""description"": ""每次仅返回一个未使用对标，并在同一事务内立即标记为已用。并发请求不会重复领取同一个对标。"",
        ""responses"": {
          ""200"": {
            ""description"": ""成功"",
            ""content"": {
              ""application/json"": {
                ""schema"": { ""$ref"": ""#/components/schemas/TaskResult"" },
                ""examples"": {
                  ""success"": {
                    ""value"": {
                      ""success"": true,
                      ""data"": {
                        ""action"": ""benchmark"",
                        ""benchmarkId"": ""b1ed282e-bfca-4f0d-bf24-f5f6cc84f252"",
                        ""benchmarkValue"": ""@target_account_001"",
                        ""message"": ""获取对标成功""
                      }
                    }
                  },
                  ""wait"": {
                    ""value"": {
                      ""success"": true,
                      ""data"": {
                        ""action"": ""wait"",
                        ""filterReason"": ""NO_UNUSED_BENCHMARK"",
                        ""message"": ""当前暂无可用对标""
                      }
                    }
                  }
                }
              }
            }
          }
        }
      }
    },
    ""/api/benchmark/list"": {
      ""get"": {
        ""summary"": ""获取对标列表"",
        ""description"": ""返回对标内容与当前状态，仅包含 benchmarkValue 与 status 两个字段。"",
        ""responses"": {
          ""200"": {
            ""description"": ""成功"",
            ""content"": {
              ""application/json"": {
                ""example"": {
                  ""success"": true,
                  ""data"": {
                    ""items"": [
                      { ""benchmarkValue"": ""@target_account_001"", ""status"": ""Available"" },
                      { ""benchmarkValue"": ""@target_account_002"", ""status"": ""Used"" }
                    ],
                    ""total"": 2,
                    ""message"": ""获取对标列表成功""
                  }
                }
              }
            }
          }
        }
      }
    },
    ""/api/benchmark/available"": {
      ""post"": {
        ""summary"": ""将指定对标状态更新为可用"",
        ""requestBody"": {
          ""required"": true,
          ""content"": {
            ""application/json"": {
              ""example"": {
                ""benchmarkValue"": ""@target_account_001""
              }
            }
          }
        },
        ""responses"": {
          ""200"": {
            ""description"": ""更新成功"",
            ""content"": {
              ""application/json"": {
                ""example"": {
                  ""success"": true,
                  ""data"": {
                    ""benchmarkValue"": ""@target_account_001"",
                    ""status"": ""Available"",
                    ""message"": ""更新对标状态成功""
                  }
                }
              }
            }
          },
          ""400"": {
            ""description"": ""参数错误"",
            ""content"": {
              ""application/json"": {
                ""example"": { ""success"": false, ""message"": ""缺少 benchmarkValue 参数"" }
              }
            }
          },
          ""404"": {
            ""description"": ""对标不存在"",
            ""content"": {
              ""application/json"": {
                ""example"": { ""success"": false, ""message"": ""未找到指定对标"", ""benchmarkValue"": ""@target_account_001"" }
              }
            }
          }
        }
      }
    },
    ""/api/code"": {
      ""get"": {
        ""summary"": ""获取邮箱最新验证码"",
        ""parameters"": [
          { ""name"": ""email"", ""in"": ""query"", ""required"": true, ""schema"": { ""type"": ""string"" } }
        ],
        ""responses"": {
          ""200"": {
            ""description"": ""成功"",
            ""content"": {
              ""application/json"": {
                ""example"": {
                  ""success"": true,
                  ""data"": { ""code"": ""123456"", ""message"": ""获取验证码成功"" }
                }
              }
            }
          },
          ""400"": {
            ""description"": ""参数错误"",
            ""content"": {
              ""application/json"": {
                ""example"": { ""success"": false, ""message"": ""缺少 email 参数"" }
              }
            }
          }
        }
      }
    },
    ""/api/report"": {
      ""post"": {
        ""summary"": ""上报执行进度和状态"",
        ""requestBody"": {
          ""required"": true,
          ""content"": {
            ""application/json"": {
              ""schema"": { ""$ref"": ""#/components/schemas/ReportPayload"" },
              ""example"": {
                ""index"": 1,
                ""status"": ""Running"",
                ""progress"": 60,
                ""message"": ""正在输入验证码...""
              }
            }
          }
        },
        ""responses"": {
          ""200"": {
            ""description"": ""上报成功"",
            ""content"": {
              ""application/json"": {
                ""example"": { ""success"": true, ""message"": ""上报成功"" }
              }
            }
          }
        }
      }
    },
    ""/api/ping"": {
      ""get"": {
        ""summary"": ""最小健康检查"",
        ""responses"": {
          ""200"": {
            ""description"": ""成功"",
            ""content"": {
              ""application/json"": {
                ""example"": {
                  ""success"": true,
                  ""data"": {
                    ""message"": ""pong"",
                    ""serverTime"": ""2026-03-30T18:30:00.0000000+08:00"",
                    ""port"": 25565,
                    ""listenPrefix"": ""http://+:25565/"",
                    ""remoteIp"": ""127.0.0.1""
                  }
                }
              }
            }
          }
        }
      }
    },
    ""/api/network"": {
      ""get"": {
        ""summary"": ""返回网络诊断信息"",
        ""responses"": {
          ""200"": {
            ""description"": ""成功"",
            ""content"": {
              ""application/json"": {
                ""example"": {
                  ""success"": true,
                  ""data"": {
                    ""port"": 25565,
                    ""listenPrefix"": ""http://+:25565/"",
                    ""hostIpv4"": [""192.168.1.23""],
                    ""recommendedBaseUrls"": [""http://192.168.1.23:25565/""],
                    ""emulatorAliasUrls"": [""http://10.0.2.2:25565/""]
                  }
                }
              }
            }
          }
        }
      }
    }
  },
  ""components"": {
    ""schemas"": {
      ""TaskResult"": {
        ""type"": ""object"",
        ""properties"": {
          ""success"": { ""type"": ""boolean"" },   
          ""data"": { ""type"": ""object"", ""description"": ""当 action=wait 时，可能包含 filterReason 字段；可取值见 FilterReason 枚举。"" }
        }
      },
      ""ReportPayload"": {
        ""type"": ""object"",
        ""properties"": {
          ""deviceId"": { ""type"": ""string"" },
          ""index"": { ""type"": ""integer"" },
          ""status"": { ""type"": ""string"" },
          ""progress"": { ""type"": ""integer"" },
          ""message"": { ""type"": ""string"" }
        }
      },
      ""FilterReason"": {
        ""type"": ""string"",
        ""description"": ""任务分配过滤原因枚举。"",
        ""enum"": [""AUTH_REQUIRED"", ""NO_UNUSED_MAILBOX"", ""NO_UNUSED_BENCHMARK""]
      }
    }
  }
}";
        var json = jsonTemplate.Replace("__PORT__", _port.ToString());

        context.Response.StatusCode = 200;
        var buffer = Encoding.UTF8.GetBytes(json);
        context.Response.ContentLength64 = buffer.Length;
        await context.Response.OutputStream.WriteAsync(buffer, 0, buffer.Length);
    }

    /// <summary>
    /// 处理获取任务接口
    /// </summary>
    private async Task HandleGetSingleTaskAsync(HttpListenerContext context)
    {
        var ownerUserId = GetCurrentUserId();
        if (string.IsNullOrWhiteSpace(ownerUserId))
        {
            AppendMainLog("[任务分配] 领取单邮箱失败：未登录或登录态失效");
            context.Response.StatusCode = 401;
            await WriteResponseAsync(context.Response, new
            {
                success = false,
                filterReason = "AUTH_REQUIRED",
                message = "未登录或登录信息失效"
            });
            return;
        }

        var acquireResult = await AppSession.Instance.EmailDb.AcquireSingleMailboxForUserAsync(ownerUserId);
        foreach (var skipped in acquireResult.SkippedCandidates)
        {
            var errorSuffix = string.IsNullOrWhiteSpace(skipped.DatabaseError) ? string.Empty : $"，状态落库异常：{skipped.DatabaseError}";
            AppendMainLog($"[任务分配] 跳过邮箱 {skipped.Email} ({skipped.MailboxAccountId})：{MapTokenErrorReason(skipped.InvalidReason)}，已标记异常{errorSuffix}");
        }

        var account = acquireResult.Account;
        if (account != null)
        {
            var pollingStarted = AppSession.Instance.OutlookCodePolling.TryStartPolling(ownerUserId, account.Id, account.Email);
            AppendMainLog($"[任务分配] 用户 {ownerUserId} 领取邮箱成功：{account.Email} ({account.Id})");
            if (pollingStarted)
            {
                AppendMainLog($"[任务分配] 已创建验证码轮询任务：{account.Email} ({account.Id})");
            }
            else
            {
                AppendMainLog($"[任务分配] 验证码轮询任务未创建（可能已存在）：{account.Email} ({account.Id})");
            }
            context.Response.StatusCode = 200;
            await WriteResponseAsync(context.Response, new
            {
                success = true,
                data = new
                {
                    action = "register",
                    mailboxAccountId = account.Id,
                    email = account.Email,
                    password = "",
                    ownerUserId = ownerUserId,
                    message = "获取任务成功"
                }
            });
            return;
        }

        context.Response.StatusCode = 200;
        AppendMainLog($"[任务分配] 用户 {ownerUserId} 暂无未出码可用邮箱");
        await WriteResponseAsync(context.Response, new
        {
            success = true,
            data = new
            {
                action = "wait",
                ownerUserId = ownerUserId,
                filterReason = "NO_UNUSED_MAILBOX",
                message = "当前用户暂无未出码可用邮箱账号"
            }
        });
    }

    private async Task HandleGetSingleBenchmarkAsync(HttpListenerContext context)
    {
        var acquireResult = await AppSession.Instance.EmailDb.AcquireUnusedBenchmarkAsync();
        var item = acquireResult.Item;
        if (item != null)
        {
            AppendMainLog($"[对标分配] 领取成功：{item.Value} ({item.Id})");
            context.Response.StatusCode = 200;
            await WriteResponseAsync(context.Response, new
            {
                success = true,
                data = new
                {
                    action = "benchmark",
                    benchmarkId = item.Id,
                    benchmarkValue = item.Value,
                    usedAt = item.UsedAt,
                    message = "获取对标成功"
                }
            });
            return;
        }

        context.Response.StatusCode = 200;
        AppendMainLog("[对标分配] 暂无可用对标");
        await WriteResponseAsync(context.Response, new
        {
            success = true,
            data = new
            {
                action = "wait",
                filterReason = "NO_UNUSED_BENCHMARK",
                message = "当前暂无可用对标"
            }
        });
    }

    private async Task HandleGetBenchmarkListAsync(HttpListenerContext context)
    {
        var items = await AppSession.Instance.EmailDb.GetBenchmarkListAsync();
        context.Response.StatusCode = 200;
        await WriteResponseAsync(context.Response, new
        {
            success = true,
            data = new
            {
                items = items.Select(item => new
                {
                    benchmarkValue = item.BenchmarkValue,
                    status = item.Status
                }),
                total = items.Count,
                message = "获取对标列表成功"
            }
        });
    }

    private async Task HandleMarkBenchmarkAvailableAsync(HttpListenerContext context)
    {
        using var reader = new StreamReader(context.Request.InputStream, context.Request.ContentEncoding);
        var body = await reader.ReadToEndAsync();
        var payload = JsonSerializer.Deserialize<BenchmarkStatusUpdatePayload>(body, new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        });

        var benchmarkValue = payload?.BenchmarkValue?.Trim();
        if (string.IsNullOrWhiteSpace(benchmarkValue))
        {
            context.Response.StatusCode = 400;
            await WriteResponseAsync(context.Response, new
            {
                success = false,
                message = "缺少 benchmarkValue 参数"
            });
            return;
        }

        var updated = await AppSession.Instance.EmailDb.MarkBenchmarkAsAvailableAsync(benchmarkValue);
        if (!updated)
        {
            context.Response.StatusCode = 404;
            await WriteResponseAsync(context.Response, new
            {
                success = false,
                message = "未找到指定对标",
                benchmarkValue = benchmarkValue
            });
            return;
        }

        AppendMainLog($"[对标分配] 状态已重置为可用：{benchmarkValue}");
        context.Response.StatusCode = 200;
        await WriteResponseAsync(context.Response, new
        {
            success = true,
            data = new
            {
                benchmarkValue = benchmarkValue,
                status = "Available",
                message = "更新对标状态成功"
            }
        });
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
            "INVALID_MAILBOX_ACCOUNT_ID" => "mailbox_account_id 无效",
            _ => "未知错误"
        };
    }

    /// <summary>
    /// 处理获取验证码接口
    /// </summary>
    private async Task HandleGetCodeAsync(HttpListenerContext context)
    {
        var email = context.Request.QueryString["email"];

        if (string.IsNullOrWhiteSpace(email))
        {
            context.Response.StatusCode = 400;
            await WriteResponseAsync(context.Response, new { success = false, message = "缺少 email 参数" });
            return;
        }

        var code = await AppSession.Instance.EmailDb.GetLatestCodeAsync(email);

        object result;
        if (!string.IsNullOrEmpty(code))
        {
            result = new
            {
                success = true,
                data = new { code = code, message = "获取验证码成功" }
            };
        }
        else
        {
            result = new
            {
                success = true,
                data = new { code = "", message = "暂无验证码或等待状态" }
            };
        }

        context.Response.StatusCode = 200;
        await WriteResponseAsync(context.Response, result);
    }

    private async Task HandleGetApi2ConfigAsync(HttpListenerContext context)
    {
        var instanceId = context.Request.QueryString["instance_id"];
        if (string.IsNullOrWhiteSpace(instanceId))
        {
            context.Response.StatusCode = 400;
            await WriteResponseAsync(context.Response, new { status = "error", message = "缺少 instance_id 参数" });
            return;
        }

        var config = await AppSession.Instance.Api2Db.GetConfigAsync(instanceId);
        context.Response.StatusCode = 200;
        await WriteResponseAsync(context.Response, new
        {
            targetLang = config.TargetLang,
            maxReels = config.MaxReels,
            maxFollowsPerReel = config.MaxFollowsPerReel,
            followersLimit = config.FollowersLimit,
            maxLoops = config.MaxLoops,
            dailyFollowLimit = config.DailyFollowLimit,
            minWaitBetweenActions = config.MinWaitBetweenActions,
            maxWaitBetweenActions = config.MaxWaitBetweenActions,
            uiTimeout = config.UiTimeout,
            uiLongTimeout = config.UiLongTimeout
        });
    }

    private async Task HandleGetApi2IdsAsync(HttpListenerContext context)
    {
        var instanceId = context.Request.QueryString["instance_id"];
        if (string.IsNullOrWhiteSpace(instanceId))
        {
            context.Response.StatusCode = 400;
            await WriteResponseAsync(context.Response, new { status = "error", message = "缺少 instance_id 参数" });
            return;
        }

        var limitText = context.Request.QueryString["limit"];
        var limit = 10;
        if (!string.IsNullOrWhiteSpace(limitText) && int.TryParse(limitText, out var parsedLimit))
        {
            limit = parsedLimit;
        }

        var items = await AppSession.Instance.Api2Db.AcquireTaskIdsAsync(instanceId, limit);
        context.Response.StatusCode = 200;
        await WriteResponseAsync(context.Response, items);
    }

    private async Task HandleGetApi2LexiconAsync(HttpListenerContext context)
    {
        var lang = context.Request.QueryString["lang"];
        if (string.IsNullOrWhiteSpace(lang))
        {
            context.Response.StatusCode = 400;
            await WriteResponseAsync(context.Response, new { status = "error", message = "缺少 lang 参数" });
            return;
        }

        var lexicon = await AppSession.Instance.Api2Db.GetLexiconAsync(lang);
        context.Response.StatusCode = 200;
        await WriteResponseAsync(context.Response, new
        {
            lang = lexicon.Lang,
            keywords = lexicon.Keywords,
            stopwords = lexicon.Stopwords,
            updatedAt = lexicon.UpdatedAt.ToString("O")
        });
    }

    private async Task HandlePostApi2ResultAsync(HttpListenerContext context)
    {
        using var reader = new StreamReader(context.Request.InputStream, context.Request.ContentEncoding);
        var body = await reader.ReadToEndAsync();

        Api2ResultPayload? payload;
        try
        {
            payload = JsonSerializer.Deserialize<Api2ResultPayload>(body, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            });
        }
        catch (Exception ex)
        {
            context.Response.StatusCode = 400;
            await WriteResponseAsync(context.Response, new { status = "error", message = $"请求体解析失败: {ex.Message}" });
            return;
        }

        if (payload == null ||
            string.IsNullOrWhiteSpace(payload.InstanceId) ||
            string.IsNullOrWhiteSpace(payload.TargetId) ||
            payload.Success == null ||
            payload.Timestamp == null)
        {
            context.Response.StatusCode = 400;
            await WriteResponseAsync(context.Response, new { status = "error", message = "缺少必填字段" });
            return;
        }

        await AppSession.Instance.Api2Db.SaveResultReportAsync(new Api2SqliteService.Api2ResultReportRecord
        {
            InstanceId = payload.InstanceId,
            TargetId = payload.TargetId,
            Success = payload.Success.Value,
            Message = payload.Message ?? string.Empty,
            Timestamp = payload.Timestamp.Value
        });

        context.Response.StatusCode = 200;
        await WriteResponseAsync(context.Response, new { status = "ok" });
    }

    private async Task HandlePostApi2HeartbeatAsync(HttpListenerContext context)
    {
        using var reader = new StreamReader(context.Request.InputStream, context.Request.ContentEncoding);
        var body = await reader.ReadToEndAsync();

        Api2HeartbeatPayload? payload;
        try
        {
            payload = JsonSerializer.Deserialize<Api2HeartbeatPayload>(body, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            });
        }
        catch (Exception ex)
        {
            context.Response.StatusCode = 400;
            await WriteResponseAsync(context.Response, new { status = "error", message = $"请求体解析失败: {ex.Message}" });
            return;
        }

        if (payload == null ||
            string.IsNullOrWhiteSpace(payload.InstanceId) ||
            string.IsNullOrWhiteSpace(payload.Status) ||
            payload.Timestamp == null)
        {
            context.Response.StatusCode = 400;
            await WriteResponseAsync(context.Response, new { status = "error", message = "缺少必填字段" });
            return;
        }

        await AppSession.Instance.Api2Db.SaveHeartbeatAsync(new Api2SqliteService.Api2HeartbeatRecord
        {
            InstanceId = payload.InstanceId,
            Status = payload.Status,
            Timestamp = payload.Timestamp.Value
        });

        context.Response.StatusCode = 200;
        await WriteResponseAsync(context.Response, new { status = "ok" });
    }

    /// <summary>
    /// 处理健康检查接口
    /// </summary>
    private async Task HandlePingAsync(HttpListenerContext context)
    {
        context.Response.StatusCode = 200;
        await WriteResponseAsync(context.Response, new
        {
            success = true,
            data = new
            {
                message = "pong",
                serverTime = DateTimeOffset.Now,
                port = _port,
                listenPrefix = _prefix,
                remoteIp = context.Request.RemoteEndPoint?.Address.ToString() ?? "unknown"
            }
        });
    }

    /// <summary>
    /// 处理网络诊断接口
    /// </summary>
    private async Task HandleNetworkAsync(HttpListenerContext context)
    {
        var hostIpv4 = GetRecommendedHostAddresses();
        var recommendedBaseUrls = hostIpv4.Count > 0
            ? hostIpv4.Select(address => $"http://{address}:{_port}/").ToArray()
            : new[] { $"http://127.0.0.1:{_port}/" };

        context.Response.StatusCode = 200;
        await WriteResponseAsync(context.Response, new
        {
            success = true,
            data = new
            {
                port = _port,
                listenPrefix = _prefix,
                hostIpv4 = hostIpv4,
                recommendedBaseUrls = recommendedBaseUrls,
                emulatorAliasUrls = new[]
                {
                    $"http://10.0.2.2:{_port}/"
                }
            }
        });
    }

    private static string? GetCurrentUserId()
    {
        var auth = AppSession.Instance.Shared.LoadAuthInfo();
        if (auth?.User == null)
        {
            return null;
        }

        return string.IsNullOrWhiteSpace(auth.User.Id) ? null : auth.User.Id;
    }

    private static void AppendMainLog(string message)
    {
        var vm = AppSession.Instance.MainViewModel;
        if (vm == null)
        {
            lock (_pendingLogsLock)
            {
                _pendingLogs.Enqueue(message);
            }
            return;
        }

        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher == null || dispatcher.CheckAccess())
        {
            FlushPendingLogs(vm);
            vm.Log(message);
            return;
        }

        dispatcher.Invoke(() =>
        {
            FlushPendingLogs(vm);
            vm.Log(message);
        });
    }

    private static void FlushPendingLogs(MainWindowViewModel vm)
    {
        lock (_pendingLogsLock)
        {
            while (_pendingLogs.Count > 0)
            {
                vm.Log(_pendingLogs.Dequeue());
            }
        }
    }

    /// <summary>
    /// 上报数据模型
    /// </summary>
    public class ReportPayload
    {
        [JsonPropertyName("deviceId")]
        public string? DeviceId { get; set; }

        [JsonPropertyName("index")]
        public int? Index { get; set; }

        [JsonPropertyName("status")]
        public string? Status { get; set; }

        [JsonPropertyName("progress")]
        public int? Progress { get; set; }

        [JsonPropertyName("message")]
        public string? Message { get; set; }
    }

    public class BenchmarkStatusUpdatePayload
    {
        [JsonPropertyName("benchmarkValue")]
        public string? BenchmarkValue { get; set; }
    }

    public class Api2ResultPayload
    {
        [JsonPropertyName("instance_id")]
        public string? InstanceId { get; set; }

        [JsonPropertyName("target_id")]
        public string? TargetId { get; set; }

        [JsonPropertyName("success")]
        public bool? Success { get; set; }

        [JsonPropertyName("message")]
        public string? Message { get; set; }

        [JsonPropertyName("timestamp")]
        public long? Timestamp { get; set; }
    }

    public class Api2HeartbeatPayload
    {
        [JsonPropertyName("instance_id")]
        public string? InstanceId { get; set; }

        [JsonPropertyName("status")]
        public string? Status { get; set; }

        [JsonPropertyName("timestamp")]
        public long? Timestamp { get; set; }
    }

    /// <summary>
    /// 处理状态上报接口
    /// </summary>
    private async Task HandlePostReportAsync(HttpListenerContext context)
    {
        using var reader = new StreamReader(context.Request.InputStream, context.Request.ContentEncoding);
        var body = await reader.ReadToEndAsync();

        try
        {
            var payload = JsonSerializer.Deserialize<ReportPayload>(body, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            });

            if (payload != null)
            {
                var mainVm = AppSession.Instance.MainViewModel;
                if (mainVm != null && payload.Index.HasValue)
                {
                    // Ensure UI thread safety
                    Application.Current?.Dispatcher.Invoke(() =>
                    {
                        var sim = mainVm.Simulators.FirstOrDefault(s => s.Index == payload.Index.Value);
                        if (sim != null)
                        {
                            if (payload.Status != null)
                                sim.Status = payload.Status;

                            if (payload.Message != null)
                                sim.StatusMessage = payload.Message;

                            if (payload.Progress.HasValue)
                                sim.ProgressValue = payload.Progress.Value;

                            if (!string.IsNullOrEmpty(payload.Message))
                            {
                                mainVm.Log($"[设备 {sim.Name}] {payload.Message}");
                            }
                        }
                    });
                }
            }

            var result = new
            {
                success = true,
                message = "上报成功"
            };

            context.Response.StatusCode = 200;
            await WriteResponseAsync(context.Response, result);
        }
        catch (Exception ex)
        {
            context.Response.StatusCode = 400;
            await WriteResponseAsync(context.Response, new { success = false, message = $"处理上报失败: {ex.Message}" });
        }
    }

    public class RegistrationReportPayload
    {
        [JsonPropertyName("success")]
        public bool? Success { get; set; }

        [JsonPropertyName("username")]
        public string? Username { get; set; }

        [JsonPropertyName("password")]
        public string? Password { get; set; }

        [JsonPropertyName("email")]
        public string? Email { get; set; }

        [JsonPropertyName("birthday")]
        public string? Birthday { get; set; }

        [JsonPropertyName("device_name")]
        public string? DeviceName { get; set; }

        [JsonPropertyName("message")]
        public string? Message { get; set; }

        [JsonPropertyName("index")]
        public int? Index { get; set; }
    }

    private async Task HandlePostRegistrationResultAsync(HttpListenerContext context)
    {
        try
        {
            using var reader = new StreamReader(context.Request.InputStream, context.Request.ContentEncoding);
            var body = await reader.ReadToEndAsync();

            var payload = JsonSerializer.Deserialize<RegistrationReportPayload>(body);
            if (payload == null)
            {
                context.Response.StatusCode = 400;
                await WriteResponseAsync(context.Response, new { success = false, message = "解析请求体失败" });
                return;
            }

            var registrationWorkflow = AppSession.Instance.RegistrationWorkflow;

            if (payload.Success == true)
            {
                var account = new AccountInfo
                {
                    SimulatorIndex = payload.Index ?? 0,
                    Username = payload.Username ?? string.Empty,
                    Password = payload.Password ?? string.Empty,
                    Email = payload.Email ?? string.Empty,
                    Status = "正常",
                    CreatedAt = DateTime.Now
                };

                bool saved = registrationWorkflow.HandleRegistrationSuccess(account);

                var mainVm = AppSession.Instance.MainViewModel;
                if (mainVm != null && payload.Index.HasValue)
                {
                    Application.Current?.Dispatcher.Invoke(() =>
                    {
                        var sim = mainVm.Simulators.FirstOrDefault(s => s.Index == payload.Index.Value);
                        if (sim != null)
                        {
                            sim.StatusMessage = $"注册成功: {account.Username}";
                            mainVm.Log($"[设备 {sim.Name}] 注册成功: {account.Username}");
                        }
                    });
                }

                await WriteResponseAsync(context.Response, new { success = saved, message = saved ? "账号保存成功" : "账号保存失败" });
            }
            else
            {
                registrationWorkflow.HandleRegistrationFailure(
                    payload.Email ?? string.Empty,
                    payload.DeviceName ?? $"Simulator_{payload.Index}",
                    payload.Message ?? "未知错误"
                );

                var mainVm = AppSession.Instance.MainViewModel;
                if (mainVm != null && payload.Index.HasValue)
                {
                    Application.Current?.Dispatcher.Invoke(() =>
                    {
                        var sim = mainVm.Simulators.FirstOrDefault(s => s.Index == payload.Index.Value);
                        if (sim != null)
                        {
                            sim.StatusMessage = $"注册失败: {payload.Message}";
                            mainVm.Log($"[设备 {sim.Name}] 注册失败: {payload.Message}");
                        }
                    });
                }

                await WriteResponseAsync(context.Response, new { success = true, message = "失败上报已记录" });
            }
        }
        catch (Exception ex)
        {
            context.Response.StatusCode = 400;
            await WriteResponseAsync(context.Response, new { success = false, message = $"处理注册结果失败: {ex.Message}" });
        }
    }

    #endregion
}
