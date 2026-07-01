using System.Collections.ObjectModel;
using System.IO;
using Microsoft.Data.Sqlite;
using StockManagerApp.Models;

namespace StockManagerApp.Services;

public static class InventoryRepository
{
    private static readonly string DataDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "StockManagerApp");

    private static readonly string DatabasePath = Path.Combine(DataDirectory, "inventory.db");
    private static readonly string ConnectionString = $"Data Source={DatabasePath}";

    public static ObservableCollection<InventoryItem> Load()
    {
        Initialize();

        var items = new ObservableCollection<InventoryItem>();
        using var connection = new SqliteConnection(ConnectionString);
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = "SELECT Id, Barcode, DisplayName, ModelName, Price, SystemQuantity, ActualQuantity, UpdatedAt FROM InventoryItems ORDER BY datetime(UpdatedAt) DESC, Id DESC;";

        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            items.Add(ReadItem(reader));
        }

        if (items.Count == 0)
        {
            SeedSampleData(connection);
            return Load();
        }

        return items;
    }

    public static void Save(IEnumerable<InventoryItem> items)
    {
        Initialize();

        using var connection = new SqliteConnection(ConnectionString);
        connection.Open();
        using var transaction = connection.BeginTransaction();

        using (var deleteCommand = connection.CreateCommand())
        {
            deleteCommand.Transaction = transaction;
            deleteCommand.CommandText = "DELETE FROM InventoryItems;";
            deleteCommand.ExecuteNonQuery();
        }

        foreach (var item in items)
        {
            UpsertInternal(connection, transaction, item);
        }

        transaction.Commit();
    }

    public static void Upsert(InventoryItem item)
    {
        Initialize();

        using var connection = new SqliteConnection(ConnectionString);
        connection.Open();
        UpsertInternal(connection, null, item);
    }

    public static void Delete(int id)
    {
        Initialize();

        using var connection = new SqliteConnection(ConnectionString);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM InventoryItems WHERE Id = $id;";
        command.Parameters.AddWithValue("$id", id);
        command.ExecuteNonQuery();
    }

    private static void UpsertInternal(SqliteConnection connection, SqliteTransaction? transaction, InventoryItem item)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = @"
            INSERT INTO InventoryItems (Id, Barcode, DisplayName, ModelName, Price, SystemQuantity, ActualQuantity, UpdatedAt)
            VALUES ($id, $barcode, $displayName, $modelName, $price, $systemQuantity, $actualQuantity, $updatedAt)
            ON CONFLICT(Id) DO UPDATE SET
                Barcode = excluded.Barcode,
                DisplayName = excluded.DisplayName,
                ModelName = excluded.ModelName,
                Price = excluded.Price,
                SystemQuantity = excluded.SystemQuantity,
                ActualQuantity = excluded.ActualQuantity,
                UpdatedAt = excluded.UpdatedAt;";
        command.Parameters.AddWithValue("$id", item.Id == 0 ? DBNull.Value : item.Id);
        command.Parameters.AddWithValue("$barcode", item.Barcode);
        command.Parameters.AddWithValue("$displayName", item.DisplayName);
        command.Parameters.AddWithValue("$modelName", item.ModelName);
        command.Parameters.AddWithValue("$price", item.Price);
        command.Parameters.AddWithValue("$systemQuantity", item.SystemQuantity);
        command.Parameters.AddWithValue("$actualQuantity", item.ActualQuantity);
        command.Parameters.AddWithValue("$updatedAt", item.UpdatedAt);
        command.ExecuteNonQuery();
    }

    public static void EnsureInitialized()
    {
        Initialize();
    }

    private static void Initialize()
    {
        Directory.CreateDirectory(DataDirectory);

        using var connection = new SqliteConnection(ConnectionString);
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = "SELECT name FROM sqlite_master WHERE type='table' AND name='InventoryItems';";
        var tableExists = command.ExecuteScalar() is not null;

        if (tableExists)
        {
            if (!HasIdColumn(connection))
            {
                MigrateLegacyInventoryTable(connection);
            }
        }
        else
        {
            CreateInventoryTable(connection);
        }

        CreateUsersTable(connection);
        SeedAdminUser(connection);
    }

    private static bool HasIdColumn(SqliteConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA table_info(InventoryItems);";
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            if (reader.GetString(1).Equals("Id", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static void MigrateLegacyInventoryTable(SqliteConnection connection)
    {
        using var transaction = connection.BeginTransaction();

        using (var renameCommand = connection.CreateCommand())
        {
            renameCommand.Transaction = transaction;
            renameCommand.CommandText = "ALTER TABLE InventoryItems RENAME TO InventoryItems_Legacy;";
            renameCommand.ExecuteNonQuery();
        }

        CreateInventoryTable(connection, transaction);

        using (var copyCommand = connection.CreateCommand())
        {
            copyCommand.Transaction = transaction;
            copyCommand.CommandText = @"
                INSERT INTO InventoryItems (Barcode, DisplayName, ModelName, Price, SystemQuantity, ActualQuantity, UpdatedAt)
                SELECT Barcode, DisplayName, ModelName, Price, SystemQuantity, ActualQuantity, UpdatedAt
                FROM InventoryItems_Legacy;";
            copyCommand.ExecuteNonQuery();
        }

        using (var dropCommand = connection.CreateCommand())
        {
            dropCommand.Transaction = transaction;
            dropCommand.CommandText = "DROP TABLE InventoryItems_Legacy;";
            dropCommand.ExecuteNonQuery();
        }

        transaction.Commit();
    }

    private static void CreateInventoryTable(SqliteConnection connection, SqliteTransaction? transaction = null)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = @"
            CREATE TABLE IF NOT EXISTS InventoryItems (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                Barcode TEXT NOT NULL UNIQUE,
                DisplayName TEXT NOT NULL,
                ModelName TEXT NOT NULL,
                Price INTEGER NOT NULL,
                SystemQuantity INTEGER NOT NULL,
                ActualQuantity INTEGER NOT NULL,
                UpdatedAt TEXT NOT NULL
            );";
        command.ExecuteNonQuery();
    }

    private static void CreateUsersTable(SqliteConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = @"
            CREATE TABLE IF NOT EXISTS Users (
                UserName TEXT PRIMARY KEY,
                Password TEXT NOT NULL
            );";
        command.ExecuteNonQuery();
    }

    private static void SeedAdminUser(SqliteConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "INSERT OR IGNORE INTO Users (UserName, Password) VALUES ('admin', 'admin');";
        command.ExecuteNonQuery();
    }

    private static void SeedSampleData(SqliteConnection connection)
    {
        using var transaction = connection.BeginTransaction();

        foreach (var item in CreateSampleItems())
        {
            using var insertCommand = connection.CreateCommand();
            insertCommand.Transaction = transaction;
            insertCommand.CommandText = @"
                INSERT INTO InventoryItems (Barcode, DisplayName, ModelName, Price, SystemQuantity, ActualQuantity, UpdatedAt)
                VALUES ($barcode, $displayName, $modelName, $price, $systemQuantity, $actualQuantity, $updatedAt);";
            insertCommand.Parameters.AddWithValue("$barcode", item.Barcode);
            insertCommand.Parameters.AddWithValue("$displayName", item.DisplayName);
            insertCommand.Parameters.AddWithValue("$modelName", item.ModelName);
            insertCommand.Parameters.AddWithValue("$price", item.Price);
            insertCommand.Parameters.AddWithValue("$systemQuantity", item.SystemQuantity);
            insertCommand.Parameters.AddWithValue("$actualQuantity", item.ActualQuantity);
            insertCommand.Parameters.AddWithValue("$updatedAt", item.UpdatedAt);
            insertCommand.ExecuteNonQuery();
        }

        transaction.Commit();
    }

    private static InventoryItem ReadItem(SqliteDataReader reader)
        => new()
        {
            Id = reader.GetInt32(0),
            Barcode = reader.GetString(1),
            DisplayName = reader.GetString(2),
            ModelName = reader.GetString(3),
            Price = reader.GetInt32(4),
            SystemQuantity = reader.GetInt32(5),
            ActualQuantity = reader.GetInt32(6),
            UpdatedAt = reader.GetString(7)
        };

    private static List<InventoryItem> CreateSampleItems()
    {
        return
        [
            new InventoryItem { Barcode = "8801234567890", DisplayName = "콜라 355ml", ModelName = "COKE-355", Price = 1800, SystemQuantity = 42, ActualQuantity = 40, UpdatedAt = "2026-07-01 20:10" },
            new InventoryItem { Barcode = "8802345678901", DisplayName = "사이다 355ml", ModelName = "CIDER-355", Price = 1700, SystemQuantity = 28, ActualQuantity = 28, UpdatedAt = "2026-07-01 19:42" },
            new InventoryItem { Barcode = "8803456789012", DisplayName = "컵라면 매운맛", ModelName = "RAMEN-SPICY", Price = 1500, SystemQuantity = 65, ActualQuantity = 61, UpdatedAt = "2026-07-01 18:55" },
            new InventoryItem { Barcode = "8804567890123", DisplayName = "삼각김밥 참치마요", ModelName = "KIMBAP-TM", Price = 1400, SystemQuantity = 18, ActualQuantity = 16, UpdatedAt = "2026-07-01 17:28" },
            new InventoryItem { Barcode = "8805678901234", DisplayName = "생수 500ml", ModelName = "WATER-500", Price = 1000, SystemQuantity = 103, ActualQuantity = 103, UpdatedAt = "2026-07-01 16:40" }
        ];
    }
}
