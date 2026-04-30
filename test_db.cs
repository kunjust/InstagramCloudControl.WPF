using System;
using MySqlConnector;

class Program
{
    static void Main()
    {
        string connStr = "Server=139.9.207.224;Port=3307;Database=outlook;Uid=root;Pwd=sa123456..;SslMode=None;";
        using var conn = new MySqlConnection(connStr);
        conn.Open();
        
        using var cmd = new MySqlCommand("DESCRIBE verification_code_event", conn);
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            Console.WriteLine($"{reader["Field"]} - {reader["Type"]}");
        }
    }
}