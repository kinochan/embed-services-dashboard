using System.Globalization;
using System.IO;
using System.Text;
using EmbedDashboard.Models;

namespace EmbedDashboard.Services;

public sealed class HistoryStore(string historyDirectory)
{
    private const string Header = "Time,ServiceName,Group,OldStatus,NewStatus,Note";

    public IReadOnlyList<HistoryEntry> Load()
    {
        if (!Directory.Exists(historyDirectory))
        {
            return [];
        }

        var entries = new List<HistoryEntry>();
        foreach (var path in Directory.EnumerateFiles(historyDirectory, "History_*.csv"))
        {
            var records = ParseCsv(File.ReadAllText(path, Encoding.UTF8));
            foreach (var record in records.Skip(1))
            {
                if (record.Count < 6 ||
                    !DateTime.TryParseExact(
                        record[0],
                        "yyyy-MM-dd HH:mm:ss",
                        CultureInfo.InvariantCulture,
                        DateTimeStyles.None,
                        out var time))
                {
                    continue;
                }

                entries.Add(new HistoryEntry(
                    time,
                    record[1],
                    record[2],
                    record[3],
                    record[4],
                    record[5]));
            }
        }

        return entries.OrderByDescending(entry => entry.Time).ToArray();
    }

    public void Append(HistoryEntry entry)
    {
        Directory.CreateDirectory(historyDirectory);
        var path = Path.Combine(historyDirectory, $"History_{entry.Time:yyyy-MM-dd}.csv");
        var includeHeader = !File.Exists(path) || new FileInfo(path).Length == 0;
        var line = string.Join(",", new[]
        {
            entry.Time.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
            entry.ServiceName,
            entry.Group,
            entry.OldStatus,
            entry.NewStatus,
            entry.Note
        }.Select(EscapeField));

        if (includeHeader)
        {
            line = $"{Header}{Environment.NewLine}{line}";
        }

        File.AppendAllText(path, line + Environment.NewLine, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }

    public static void Export(string path, IEnumerable<HistoryEntry> entries)
    {
        using var writer = new StreamWriter(path, false, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        writer.WriteLine("Time,Service,Group,Was,Now,Note");
        foreach (var entry in entries)
        {
            var fields = new[]
            {
                entry.Time.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                entry.ServiceName,
                entry.Group,
                entry.OldStatus,
                entry.NewStatus,
                entry.Note
            };
            writer.WriteLine(string.Join(",", fields.Select(EscapeExportField)));
        }
    }

    public void Clear()
    {
        if (!Directory.Exists(historyDirectory))
        {
            return;
        }

        foreach (var path in Directory.EnumerateFiles(historyDirectory, "History_*.csv"))
        {
            File.Delete(path);
        }
    }

    private static string EscapeField(string value)
    {
        var normalized = value.Replace('\r', ' ').Replace('\n', ' ');
        return $"\"{normalized.Replace("\"", "\"\"")}\"";
    }

    internal static string EscapeExportField(string value)
    {
        var trimmed = value.AsSpan().TrimStart();
        if ((value.Length > 0 && value[0] is '\t' or '\r' or '\n') ||
            (!trimmed.IsEmpty && trimmed[0] is '=' or '+' or '-' or '@'))
        {
            value = "'" + value;
        }
        return $"\"{value.Replace("\"", "\"\"")}\"";
    }

    private static List<List<string>> ParseCsv(string content)
    {
        var records = new List<List<string>>();
        var record = new List<string>();
        var field = new StringBuilder();
        var inQuotes = false;

        for (var index = 0; index < content.Length; index++)
        {
            var character = content[index];
            if (inQuotes)
            {
                if (character == '"' && index + 1 < content.Length && content[index + 1] == '"')
                {
                    field.Append('"');
                    index++;
                }
                else if (character == '"')
                {
                    inQuotes = false;
                }
                else
                {
                    field.Append(character);
                }

                continue;
            }

            switch (character)
            {
                case '"':
                    inQuotes = true;
                    break;
                case ',':
                    record.Add(field.ToString());
                    field.Clear();
                    break;
                case '\r':
                    break;
                case '\n':
                    record.Add(field.ToString());
                    records.Add(record);
                    record = [];
                    field.Clear();
                    break;
                default:
                    field.Append(character);
                    break;
            }
        }

        if (field.Length > 0 || record.Count > 0)
        {
            record.Add(field.ToString());
            records.Add(record);
        }

        return records;
    }
}
