using System;
using System.Collections.Generic;

namespace InstagramCloudControl.WPF.Models;

/// <summary>
/// Outlook 邮箱账号模型（5000端口API）
/// </summary>
public class OutlookAccount
{
    /// <summary>
    /// 账号ID
    /// </summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>
    /// 邮箱地址
    /// </summary>
    public string Email { get; set; } = string.Empty;

    /// <summary>
    /// 是否启用
    /// </summary>
    public bool IsEnabled { get; set; } = true;

    /// <summary>
    /// 状态 (Ok, Error, Pending)
    /// </summary>
    public string Status { get; set; } = "Ok";

    /// <summary>
    /// 排序顺序
    /// </summary>
    public int SortOrder { get; set; } = 0;

    /// <summary>
    /// 所有者用户ID
    /// </summary>
    public string? OwnerUserId { get; set; }

    /// <summary>
    /// 创建时间
    /// </summary>
    public DateTime? CreatedAt { get; set; }

    /// <summary>
    /// 更新时间
    /// </summary>
    public DateTime? UpdatedAt { get; set; }

    /// <summary>
    /// 最后验证码
    /// </summary>
    public string? LastCode { get; set; }

    /// <summary>
    /// 最后验证码时间
    /// </summary>
    public DateTime? LastCodeAt { get; set; }

    public bool IsCodeIssued { get; set; }

    public string CodeIssueStatus => IsCodeIssued ? "已出码" : "未出码";
}

/// <summary>
/// 分页结果
/// </summary>
public class PagedResult<T>
{
    /// <summary>
    /// 数据列表
    /// </summary>
    public List<T> Items { get; set; } = new List<T>();

    /// <summary>
    /// 总记录数
    /// </summary>
    public int TotalCount { get; set; }

    /// <summary>
    /// 当前页码
    /// </summary>
    public int Page { get; set; }

    /// <summary>
    /// 每页大小
    /// </summary>
    public int PageSize { get; set; }

    /// <summary>
    /// 总页数
    /// </summary>
    public int TotalPages => (TotalCount + PageSize - 1) / PageSize;
}

/// <summary>
/// 导入来源
/// </summary>
public class ImportSource
{
    /// <summary>
    /// 类型 (text, file, url)
    /// </summary>
    public string Type { get; set; } = "text";

    /// <summary>
    /// 内容
    /// </summary>
    public string Content { get; set; } = string.Empty;
}

/// <summary>
/// 导入请求
/// </summary>
public class ImportRequest
{
    /// <summary>
    /// 导入来源
    /// </summary>
    public ImportSource Source { get; set; } = new ImportSource();

    /// <summary>
    /// 导入模式 (replace, append, merge)
    /// </summary>
    public string Mode { get; set; } = "replace";

    /// <summary>
    /// 目标用户ID（仅管理员可用）
    /// </summary>
    public string? OwnerUserId { get; set; }
}

/// <summary>
/// 更新排序请求
/// </summary>
public class UpdateSortOrderRequest
{
    /// <summary>
    /// 排序顺序
    /// </summary>
    public int SortOrder { get; set; }
}
