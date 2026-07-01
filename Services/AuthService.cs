using Microsoft.Data.Sqlite;
using System.IO;

namespace StockManagerApp.Services;

public static class AuthService
{
    public static bool Validate(string userName, string password)
    {
        InventoryRepository.EnsureInitialized();
        using var connection = OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT 1 FROM Users WHERE UserName = $userName AND Password = $password LIMIT 1;";
        command.Parameters.AddWithValue("$userName", userName);
        command.Parameters.AddWithValue("$password", password);
        return command.ExecuteScalar() is not null;
    }

    private static SqliteConnection OpenConnection()
    {
        var dataDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "StockManagerApp");
        var databasePath = Path.Combine(dataDirectory, "inventory.db");
        var connection = new SqliteConnection($"Data Source={databasePath}");
        connection.Open();
        return connection;
    }
}
