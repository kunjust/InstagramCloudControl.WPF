using System;
using System.Threading.Tasks;
using InstagramCloudControl.WPF.Models;
using Microsoft.AspNetCore.Identity;
using MySqlConnector;

namespace InstagramCloudControl.WPF.Services;

/// <summary>
/// 数据库直连授权服务
/// </summary>
public class AuthDbService
{
    private readonly DatabaseService _databaseService;
    private readonly PasswordHasher<UserInfo> _passwordHasher;

    /// <summary>
    /// 构造函数
    /// </summary>
    public AuthDbService(DatabaseService databaseService)
    {
        _databaseService = databaseService;
        _passwordHasher = new PasswordHasher<UserInfo>();
    }

    /// <summary>
    /// 验证用户登录
    /// </summary>
    /// <param name="email">用户邮箱</param>
    /// <param name="password">用户密码</param>
    /// <returns>登录成功返回用户信息</returns>
    /// <exception cref="Exception">登录失败时抛出异常</exception>
    public async Task<UserInfo> LoginAsync(string email, string password)
    {
        using var connection = new MySqlConnection(_databaseService.ConnectionString);
        await connection.OpenAsync();

        string sql = "SELECT id, email, password_hash, role, status FROM app_user WHERE email = @email";
        using var command = new MySqlCommand(sql, connection);
        command.Parameters.AddWithValue("@email", email);

        using var reader = await command.ExecuteReaderAsync();
        if (await reader.ReadAsync())
        {
            var user = new UserInfo
            {
                Id = reader["id"].ToString() ?? string.Empty,
                Email = reader["email"].ToString() ?? string.Empty,
                Role = reader["role"].ToString() ?? string.Empty,
                Status = reader["status"].ToString() ?? string.Empty
            };

            string passwordHash = reader["password_hash"].ToString() ?? string.Empty;

            // 验证密码
            var result = _passwordHasher.VerifyHashedPassword(user, passwordHash, password);
            if (result == PasswordVerificationResult.Failed)
            {
                throw new Exception("账号或密码错误");
            }

            // 检查账号状态，通常 "active" 或 "1" 为可用状态
            if (user.Status != "active" && user.Status != "Active" && user.Status != "1")
            {
                throw new Exception("账号待审核或已禁用");
            }

            return user;
        }

        throw new Exception("账号或密码错误");
    }
}
