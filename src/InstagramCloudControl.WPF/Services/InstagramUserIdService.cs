using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Data.Sqlite;

namespace InstagramCloudControl.WPF.Services;

public class InstagramUserIdService
{
    private readonly DatabaseService _db;

    public InstagramUserIdService()
    {
        _db = DatabaseService.Instance;
    }

    public (int added, int skipped) AddUserIds(string rawText)
    {
        if (rawText == null)
        {
            return (0, 0);
        }

        var ids = rawText
            .Split(new[] { "\r\n", "\n" }, StringSplitOptions.None)
            .Select(s => (s ?? string.Empty).Trim())
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .ToList();

        return AddUserIds(ids);
    }

    public (int added, int skipped) AddUserIds(IEnumerable<string> userIds)
    {
        var list = userIds
            .Select(s => (s ?? string.Empty).Trim())
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .ToList();

        if (list.Count == 0)
        {
            return (0, 0);
        }

        var unique = new HashSet<string>(list, StringComparer.OrdinalIgnoreCase);

        int skipped = list.Count - unique.Count;
        int added = 0;

        using var connection = _db.CreateConnection();
        connection.Open();

        using var transaction = connection.BeginTransaction();
        using var cmd = connection.CreateCommand();
        cmd.Transaction = transaction;
        cmd.CommandText = "INSERT OR IGNORE INTO instagram_user_ids (user_id) VALUES (@user_id)";
        var p = cmd.CreateParameter();
        p.ParameterName = "@user_id";
        cmd.Parameters.Add(p);

        foreach (var id in unique)
        {
            p.Value = id;
            int changed = cmd.ExecuteNonQuery();
            if (changed > 0)
            {
                added += changed;
            }
            else
            {
                skipped += 1;
            }
        }

        transaction.Commit();
        connection.Close();

        return (added, skipped);
    }

    public List<string> GetAllUserIds()
    {
        var result = new List<string>();
        try
        {
            const string sql = "SELECT user_id FROM instagram_user_ids ORDER BY created_at DESC";
            using var reader = _db.ExecuteReader(sql);
            while (reader.Read())
            {
                if (!reader.IsDBNull(0))
                {
                    result.Add(reader.GetString(0));
                }
            }
        }
        catch
        {
            return result;
        }

        return result;
    }
}
