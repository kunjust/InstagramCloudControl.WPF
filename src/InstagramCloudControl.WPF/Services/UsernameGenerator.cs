using System;
using System.Collections.Generic;

namespace InstagramCloudControl.WPF.Services;

/// <summary>
/// 真人风格用户名生成器
/// </summary>
public class UsernameGenerator
{
    // 英文名字库（50 个）
    private static readonly string[] FirstNames = {
        "sarah", "mike", "emma", "james", "olivia", "john", "ava", "william", "isabella", "david",
        "mia", "richard", "charlotte", "joseph", "amelia", "thomas", "harper", "christopher", "evelyn", "daniel",
        "abigail", "matthew", "emily", "anthony", "elizabeth", "mark", "sofia", "donald", "avery", "steven",
        "ella", "paul", "madison", "andrew", "scarlett", "joshua", "grace", "kenneth", "chloe", "kevin",
        "victoria", "brian", "riley", "george", "aria", "edward", "lily", "ronald", "aurora", "eric", "zoe"
    };

    // 英文姓氏库（50 个）
    private static readonly string[] LastNames = {
        "smith", "johnson", "williams", "brown", "jones", "garcia", "miller", "davis", "rodriguez", "martinez",
        "hernandez", "lopez", "gonzalez", "wilson", "anderson", "thomas", "taylor", "moore", "jackson", "martin",
        "lee", "perez", "thompson", "white", "harris", "sanchez", "clark", "ramirez", "lewis", "robinson",
        "walker", "young", "allen", "king", "wright", "scott", "torres", "nguyen", "hill", "flores",
        "green", "adams", "nelson", "baker", "hall", "rivera", "campbell", "mitchell", "carter", "roberts"
    };

    private readonly Random _random = new Random();

    /// <summary>
    /// 生成单个用户名
    /// </summary>
    public string Generate()
    {
        var firstName = FirstNames[_random.Next(FirstNames.Length)];
        var lastName = LastNames[_random.Next(LastNames.Length)];
        var year = _random.Next(1990, 2006);
        
        // 随机选择格式
        int format = _random.Next(4);
        return format switch
        {
            0 => $"{firstName}.{lastName}.{year}",      // sarah.smith.2024
            1 => $"{firstName}_{lastName}_{_random.Next(10, 99)}",  // mike_johnson_99
            2 => $"{firstName}{lastName}",               // emmawilliams
            3 => $"{firstName}.{lastName}",              // james.brown
            _ => $"{firstName}{lastName}{year}"          // davidmiller1995
        };
    }

    /// <summary>
    /// 批量生成用户名
    /// </summary>
    public List<string> GenerateBatch(int count)
    {
        var usernames = new List<string>();
        var usedNames = new HashSet<string>();
        
        int attempts = 0;
        while (usernames.Count < count && attempts < count * 3)
        {
            string username = Generate();
            if (usedNames.Add(username))
            {
                usernames.Add(username);
            }
            attempts++;
        }
        
        return usernames;
    }

    /// <summary>
    /// 生成带前缀的用户名
    /// </summary>
    public string GenerateWithPrefix(string prefix)
    {
        var firstName = FirstNames[_random.Next(FirstNames.Length)];
        var num = _random.Next(1000, 9999);
        
        int format = _random.Next(3);
        return format switch
        {
            0 => $"{prefix}_{firstName}",
            1 => $"{firstName}.{prefix}",
            2 => $"{prefix}{num}",
            _ => $"{firstName}_{prefix}_{num}"
        };
    }

    /// <summary>
    /// 生成密码（12 位随机）
    /// </summary>
    public static string GeneratePassword(int length = 12)
    {
        const string chars = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789";
        var result = new System.Text.StringBuilder(length);
        var random = new Random();
        
        for (int i = 0; i < length; i++)
        {
            result.Append(chars[random.Next(chars.Length)]);
        }
        
        return result.ToString();
    }

    /// <summary>
    /// 生成随机生日（18-35 岁）
    /// </summary>
    public static string GenerateBirthday()
    {
        var random = new Random();
        int age = random.Next(18, 36);
        int year = DateTime.Now.Year - age;
        int month = random.Next(1, 13);
        int day = random.Next(1, 29); // 避免月末问题
        
        return $"{year:D4}-{month:D2}-{day:D2}";
    }
}
