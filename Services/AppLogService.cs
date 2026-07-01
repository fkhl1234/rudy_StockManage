using System.IO;
using System.Text;
using System.Text.Json;
using StockManagerApp.Models;

namespace StockManagerApp.Services;

public static class AppLogService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = false
    };

    private static readonly string LogDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "StockManagerApp",
        "Logs");

    private static readonly string LogFilePath = Path.Combine(LogDirectory, "app.jsonl");

    public static void WriteText(string category, string title, string message)
    {
        Write(new AppLogEntry
        {
            Id = Guid.NewGuid(),
            Timestamp = DateTime.Now,
            Category = category,
            Title = title,
            Message = message
        });
    }

    public static void Write(string category, string message)
    {
        WriteText(category, message, message);
    }

    public static Guid WriteSettlement(string title, IReadOnlyList<SummaryLineItem> actualLines, IReadOnlyList<SummaryLineItem> systemLines, IReadOnlyList<SettlementLogItem> settlementItems)
    {
        var entry = new AppLogEntry
        {
            Id = Guid.NewGuid(),
            Timestamp = DateTime.Now,
            Category = "Settlement",
            Title = title,
            Message = title,
            ActualLines = actualLines,
            SystemLines = systemLines,
            SettlementItems = settlementItems
        };
        Write(entry);
        return entry.Id;
    }

    public static void WriteRestore(string title, Guid relatedLogId, string message)
    {
        Write(new AppLogEntry
        {
            Id = Guid.NewGuid(),
            RelatedLogId = relatedLogId,
            Timestamp = DateTime.Now,
            Category = "Restore",
            Title = title,
            Message = message
        });
    }

    public static IReadOnlyList<AppLogEntry> ReadRecent(int maxEntries = 500)
    {
        if (!File.Exists(LogFilePath))
        {
            return [];
        }

        var lines = File.ReadAllLines(LogFilePath, Encoding.UTF8);
        var entries = new List<AppLogEntry>();

        foreach (var line in lines)
        {
            try
            {
                var entry = JsonSerializer.Deserialize<AppLogEntry>(line, JsonOptions);
                if (entry is not null)
                {
                    entries.Add(entry);
                }
            }
            catch
            {
                entries.Add(new AppLogEntry
                {
                    Timestamp = DateTime.MinValue,
                    Category = "Legacy",
                    Title = "구형 로그",
                    Message = line
                });
            }
        }

        return entries.Count <= maxEntries ? entries : entries.TakeLast(maxEntries).ToList();
    }

    private static void Write(AppLogEntry entry)
    {
        Directory.CreateDirectory(LogDirectory);
        var json = JsonSerializer.Serialize(entry, JsonOptions);
        File.AppendAllText(LogFilePath, json + Environment.NewLine, Encoding.UTF8);
    }
}
