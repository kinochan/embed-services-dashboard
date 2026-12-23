using System.Data;
using System.Globalization;
using EmbedDashboard.Models;
using Microsoft.Data.SqlClient;

namespace EmbedDashboard.Services;

public sealed class ReaderDashboardService
{
    public IReadOnlySet<string> ReadDiscoveryIps(string server)
    {
        var snapshot = Read(server);
        var ips = snapshot.Readers.Select(reader => reader.IpAddress)
            .Where(PingMonitorService.IsCanonicalIpv4).ToHashSet(StringComparer.OrdinalIgnoreCase);
        using var connection = CreateConnection(server, snapshot.Database);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandTimeout = 30;
        command.CommandText = "SELECT IP_Address FROM dbo.Cash_Infinity_Settings;";
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            if (!reader.IsDBNull(0))
            {
                var ip = Convert.ToString(reader.GetValue(0), CultureInfo.InvariantCulture)?.Trim() ?? "";
                if (PingMonitorService.IsCanonicalIpv4(ip)) ips.Add(ip);
            }
        }
        return ips;
    }

    public ReaderDatabaseSnapshot Read(string server, string knownDatabase = "")
    {
        using var master = CreateConnection(server, "master");
        master.Open();

        var databases = new List<string>();
        using (var command = master.CreateCommand())
        {
            command.CommandTimeout = 30;
            command.CommandText = """
                SELECT name
                FROM sys.databases
                WHERE database_id > 4 AND state = 0
                ORDER BY name;
                """;
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                databases.Add(reader.GetString(0));
            }
        }

        var candidates = databases
            .OrderBy(name => string.Equals(name, knownDatabase, StringComparison.OrdinalIgnoreCase) ? 0 : 1)
            .ThenBy(name => name, StringComparer.OrdinalIgnoreCase);
        Exception? lastError = null;
        foreach (var database in candidates)
        {
            var containsReaderTables = false;
            try
            {
                using var connection = CreateConnection(server, database);
                connection.Open();
                containsReaderTables = HasReaderTables(connection);
                if (!containsReaderTables)
                {
                    continue;
                }

                return new ReaderDatabaseSnapshot(
                    database,
                    ReadSwipers(connection),
                    ReadReaders(connection));
            }
            catch (SqlException exception)
            {
                if (containsReaderTables)
                {
                    throw new InvalidOperationException(
                        $"Could not read the EMBED reader tables from database '{database}': {exception.Message}",
                        exception);
                }

                lastError = exception;
            }
        }

        if (lastError is not null)
        {
            throw new InvalidOperationException(
                $"Could not read the EMBED reader tables from SQL Server '{server}': {lastError.Message}",
                lastError);
        }

        throw new InvalidOperationException(
            $"No online database on '{server}' contains Swiper_Units, Reader_Units, Game_Swipers, and Game_Master_List.");
    }

    public (string Database, ReaderRow? Row) ReadReader(
        string server, string database, string swiperId, string locationId)
    {
        if (string.IsNullOrWhiteSpace(database))
        {
            throw new ArgumentException("Load the reader list before refreshing a reader from SQL.", nameof(database));
        }

        using var connection = CreateConnection(server, database);
        connection.Open();
        if (!HasReaderTables(connection))
        {
            throw new InvalidOperationException(
                $"Database '{database}' no longer contains the EMBED reader tables.");
        }

        var snapshot = new ReaderDatabaseSnapshot(database, ReadSwipers(connection), ReadReaders(connection));
        var matches = BuildDashboard(snapshot).Rows
            .Where(row =>
                string.Equals(row.SwiperId, swiperId, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(row.LocationId, locationId, StringComparison.OrdinalIgnoreCase))
            .Take(2)
            .ToArray();
        if (matches.Length > 1)
        {
            throw new InvalidOperationException("More than one reader row matches this swiper and location.");
        }

        return (database, matches.SingleOrDefault());
    }

    public static ReaderDashboardLoad BuildDashboard(ReaderDatabaseSnapshot snapshot)
    {
        var readerBySwiper = new Dictionary<string, ReaderUnit>(StringComparer.OrdinalIgnoreCase);
        foreach (var reader in snapshot.Readers)
        {
            readerBySwiper[BuildKey(reader.SwiperId, reader.LocationId)] = reader;
        }

        var usedKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var rows = new List<ReaderRow>();
        foreach (var swiper in snapshot.Swipers)
        {
            var key = BuildKey(swiper.SwiperId, swiper.LocationId);
            readerBySwiper.TryGetValue(key, out var reader);
            if (reader is not null)
            {
                usedKeys.Add(key);
            }

            rows.Add(new ReaderRow(
                reader?.Type ?? "—",
                swiper.Description,
                swiper.GameId,
                reader?.ReaderId ?? string.Empty,
                reader?.IpAddress ?? string.Empty,
                swiper.Paused == 1 ? "Yes" : "No",
                swiper.LastComms?.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) ?? string.Empty,
                swiper.Retired,
                locationId: swiper.LocationId,
                swiperId: swiper.SwiperId));
        }

        var attachedReaders = snapshot.Readers
            .Where(reader => usedKeys.Contains(BuildKey(reader.SwiperId, reader.LocationId)))
            .ToArray();
        var activeSwipers = snapshot.Swipers.Where(swiper => !swiper.Retired).ToArray();
        return new ReaderDashboardLoad(
            snapshot.Database,
            rows.OrderBy(row => row.Description, StringComparer.OrdinalIgnoreCase)
                .ThenBy(row => row.GameId, StringComparer.OrdinalIgnoreCase)
                .ToArray(),
            activeSwipers.Length,
            snapshot.Swipers.Count(swiper => swiper.Retired),
            attachedReaders.Length,
            attachedReaders.Count(reader => reader.Type == "STS"),
            attachedReaders.Count(reader => reader.Type == "STP"),
            activeSwipers.Count(swiper => swiper.Paused == 1),
            snapshot.Readers.Count(reader => !usedKeys.Contains(BuildKey(reader.SwiperId, reader.LocationId))));
    }

    private static bool HasReaderTables(SqlConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandTimeout = 30;
        command.CommandText = """
            SELECT OBJECT_ID('dbo.Swiper_Units'),
                   OBJECT_ID('dbo.Reader_Units'),
                   OBJECT_ID('dbo.Game_Swipers'),
                   OBJECT_ID('dbo.Game_Master_List');
            """;
        using var reader = command.ExecuteReader();
        return reader.Read() && Enumerable.Range(0, 4).All(index => !reader.IsDBNull(index));
    }

    private static IReadOnlyList<ReaderSwiper> ReadSwipers(SqlConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandTimeout = 30;
        command.CommandText = """
            SELECT su.Swiper_Id,
                   su.Location_Id,
                   RTRIM(su.Game_Id) AS Game_Id,
                   CAST(su.Paused AS int) AS Paused,
                   su.LastComms,
                   RTRIM(gs.Swiper_Description) AS Swiper_Description,
                   gs.Retired AS Swiper_Retired,
                   gml.Retired AS Game_Retired
            FROM dbo.Swiper_Units su
            OUTER APPLY (
                SELECT TOP 1 g.*
                FROM dbo.Game_Swipers g
                WHERE g.Game_Id = su.Game_Id
                ORDER BY CASE WHEN g.Location_Id = su.Location_Id THEN 0 ELSE 1 END
            ) gs
            LEFT JOIN dbo.Game_Master_List gml ON gml.Game_ML_Id = gs.Game_ML_Id;
            """;

        using var reader = command.ExecuteReader();
        var rows = new List<ReaderSwiper>();
        while (reader.Read())
        {
            rows.Add(new ReaderSwiper(
                ReadValue(reader, "Swiper_Id"),
                ReadValue(reader, "Location_Id"),
                ReadValue(reader, "Game_Id"),
                reader.GetInt32(reader.GetOrdinal("Paused")),
                reader.IsDBNull(reader.GetOrdinal("LastComms"))
                    ? null
                    : reader.GetDateTime(reader.GetOrdinal("LastComms")),
                ReadValue(reader, "Swiper_Description"),
                !reader.IsDBNull(reader.GetOrdinal("Swiper_Retired")) ||
                !reader.IsDBNull(reader.GetOrdinal("Game_Retired"))));
        }

        return rows;
    }

    private static IReadOnlyList<ReaderUnit> ReadReaders(SqlConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandTimeout = 30;
        command.CommandText = """
            SELECT RTRIM(Reader_Id) AS Reader_Id,
                   Swiper_Id,
                   Location_Id,
                   RTRIM(IPAddress) AS IPAddress,
                   CASE
                       WHEN NULLIF(LTRIM(RTRIM(STP_Software_Hash)), '') IS NULL THEN 'STS'
                       ELSE 'STP'
                   END AS ReaderType
            FROM dbo.Reader_Units;
            """;

        using var reader = command.ExecuteReader();
        var rows = new List<ReaderUnit>();
        while (reader.Read())
        {
            rows.Add(new ReaderUnit(
                ReadValue(reader, "Reader_Id"),
                ReadValue(reader, "Swiper_Id"),
                ReadValue(reader, "Location_Id"),
                ReadValue(reader, "IPAddress"),
                ReadValue(reader, "ReaderType")));
        }

        return rows;
    }

    private static SqlConnection CreateConnection(string server, string database)
    {
        var builder = new SqlConnectionStringBuilder
        {
            DataSource = server,
            InitialCatalog = database,
            IntegratedSecurity = true,
            TrustServerCertificate = true,
            ConnectTimeout = 5,
            ApplicationName = "EMBED Dashboard"
        };
        return new SqlConnection(builder.ConnectionString);
    }

    private static string ReadValue(IDataRecord reader, string columnName)
    {
        var value = reader[columnName];
        return value is DBNull ? string.Empty : Convert.ToString(value, CultureInfo.InvariantCulture)?.Trim() ?? string.Empty;
    }

    private static string BuildKey(string swiperId, string locationId) => $"{swiperId}|{locationId}";
}
