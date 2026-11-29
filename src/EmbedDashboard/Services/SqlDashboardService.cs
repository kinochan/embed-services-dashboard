using System.Data;
using System.Globalization;
using System.IO;
using Microsoft.Data.SqlClient;
using EmbedDashboard.Models;

namespace EmbedDashboard.Services;

public sealed class SqlMaintenanceException(string stage, bool backupCompleted, string message)
    : Exception(message)
{
    public string Stage { get; } = stage;
    public bool BackupCompleted { get; } = backupCompleted;
}

public sealed class SqlDashboardService
{
    private const int ConnectionTimeoutSeconds = 5;

    public SqlDashboardInfo ReadDashboard(string server, string knownDatabase = "")
    {
        var notes = new List<string>();
        using var master = CreateConnection(server, "master");
        master.Open();

        string serverName;
        string edition;
        string productVersion;
        string productLevel;
        string updateLevel;
        using (var command = master.CreateCommand())
        {
            command.CommandTimeout = 20;
            command.CommandText = """
                SELECT CAST(@@SERVERNAME AS nvarchar(256)) AS ServerName,
                       CAST(SERVERPROPERTY('Edition') AS nvarchar(256)) AS Edition,
                       CAST(SERVERPROPERTY('ProductVersion') AS nvarchar(64)) AS ProductVersion,
                       CAST(SERVERPROPERTY('ProductLevel') AS nvarchar(64)) AS ProductLevel,
                       CAST(SERVERPROPERTY('ProductUpdateLevel') AS nvarchar(64)) AS UpdateLevel;
                """;
            using var reader = command.ExecuteReader();
            if (!reader.Read())
            {
                throw new InvalidOperationException("SQL Server returned no instance information.");
            }

            serverName = ReadString(reader, "ServerName");
            edition = ReadString(reader, "Edition");
            productVersion = ReadString(reader, "ProductVersion");
            productLevel = ReadString(reader, "ProductLevel");
            updateLevel = ReadString(reader, "UpdateLevel");
        }

        DateTime? startTime = null;
        try
        {
            using var command = master.CreateCommand();
            command.CommandText = "SELECT sqlserver_start_time FROM sys.dm_os_sys_info;";
            command.CommandTimeout = 20;
            var value = command.ExecuteScalar();
            if (value is DateTime valueTime)
            {
                startTime = valueTime;
            }
        }
        catch (SqlException)
        {
            notes.Add("SQL Server uptime requires VIEW SERVER STATE permission.");
        }

        var defaultBackupPath = ReadDefaultBackupPath(master, notes);
        var databases = ReadOnlineDatabaseNames(master);
        var orderedDatabases = databases
            .OrderBy(name => string.Equals(name, knownDatabase, StringComparison.OrdinalIgnoreCase) ? 0 : 1)
            .ThenBy(name => name, StringComparer.OrdinalIgnoreCase);

        var database = string.Empty;
        var databaseVersion = string.Empty;
        var databaseFullVersion = string.Empty;
        var databaseInfo = string.Empty;
        var files = new List<SqlFileInfo>();
        double dataMb = 0;
        double dataUsedMb = 0;
        double logMb = 0;
        double logUsedMb = 0;

        foreach (var candidateDatabase in orderedDatabases)
        {
            try
            {
                using var connection = CreateConnection(server, candidateDatabase);
                connection.Open();
                var propertyTable = FindPropertyTable(connection);
                if (propertyTable is null)
                {
                    continue;
                }

                var properties = ReadDatabaseProperties(connection, propertyTable);
                if (properties.Count == 0)
                {
                    continue;
                }

                database = candidateDatabase;
                foreach (var property in properties)
                {
                    var value = property.Value.Trim();
                    var descriptor = property.Descriptor.Trim();
                    if (property.Id == "22608" || descriptor == "Database Version")
                    {
                        databaseVersion = value;
                    }
                    else if (property.Id == "22609" || descriptor == "Database Full Version")
                    {
                        databaseFullVersion = value;
                    }
                    else if (property.Id == "22610" || descriptor == "Database Informational Version")
                    {
                        databaseInfo = value;
                    }
                }

                files = ReadDatabaseFiles(connection);
                foreach (var file in files)
                {
                    if (file.FileType == "LOG")
                    {
                        logMb += file.SizeMb;
                        logUsedMb += file.UsedMb ?? 0;
                    }
                    else if (file.FileType == "ROWS")
                    {
                        dataMb += file.SizeMb;
                        dataUsedMb += file.UsedMb ?? 0;
                    }
                }

                break;
            }
            catch (SqlException exception)
            {
                notes.Add($"Could not inspect database '{candidateDatabase}': {exception.Message}");
            }
        }

        if (database.Length == 0)
        {
            notes.Add("EMBED database not found (no Database Version property was found).");
        }

        var recoveryModel = string.Empty;
        var logReuseWait = string.Empty;
        SqlBackupInfo? fullBackup = null;
        SqlBackupInfo? differentialBackup = null;
        SqlBackupInfo? logBackup = null;
        var lastBackupPath = string.Empty;

        if (database.Length > 0)
        {
            ReadDatabaseRecovery(master, database, out recoveryModel, out logReuseWait);
            try
            {
                fullBackup = ReadLatestBackup(master, database, "D");
                differentialBackup = ReadLatestBackup(master, database, "I");
                logBackup = ReadLatestBackup(master, database, "L");
                lastBackupPath = new[] { fullBackup, differentialBackup, logBackup }
                    .Where(backup => backup is not null)
                    .OrderByDescending(backup => backup!.Finished)
                    .FirstOrDefault()?.Device ?? string.Empty;
            }
            catch (SqlException exception)
            {
                notes.Add($"Backup history could not be read: {exception.Message}");
            }
        }

        return new SqlDashboardInfo(
            serverName,
            edition,
            productVersion,
            productLevel,
            updateLevel,
            GetFriendlyVersion(productVersion),
            startTime,
            database,
            databaseVersion,
            databaseFullVersion,
            databaseInfo,
            recoveryModel,
            logReuseWait,
            files,
            dataMb,
            dataUsedMb,
            logMb,
            logUsedMb,
            fullBackup,
            differentialBackup,
            logBackup,
            lastBackupPath,
            defaultBackupPath,
            notes);
    }

    public SqlMaintenanceResult RunLogMaintenance(string server, SqlMaintenanceSettings settings)
    {
        ValidateMaintenanceSettings(settings);
        var backupPath = settings.BackupDirectory.TrimEnd('\\') + @"\ECS7_Log.trn";
        var stage = "Connect";
        var backupCompleted = false;

        try
        {
            using var connection = CreateConnection(server, "master", timeoutSeconds: 10);
            connection.Open();

            stage = "Preflight";
            string databaseState;
            string recoveryModel;
            using (var command = connection.CreateCommand())
            {
                command.CommandTimeout = 15;
                command.CommandText = """
                    SELECT state_desc, recovery_model_desc
                    FROM sys.databases
                    WHERE name = @databaseName;
                    """;
                command.Parameters.Add("@databaseName", SqlDbType.NVarChar, 128).Value = "ECS7";
                using var reader = command.ExecuteReader();
                if (!reader.Read())
                {
                    throw new InvalidOperationException("Database ECS7 was not found on the configured SQL Server.");
                }

                databaseState = ReadString(reader, "state_desc");
                recoveryModel = ReadString(reader, "recovery_model_desc");
            }

            if (databaseState != "ONLINE")
            {
                throw new InvalidOperationException($"Database ECS7 is {databaseState}, not ONLINE.");
            }

            if (recoveryModel == "SIMPLE")
            {
                throw new InvalidOperationException(
                    "ECS7 uses SIMPLE recovery; SQL Server cannot take the requested transaction-log backup.");
            }

            int? fullBackupAgeMinutes;
            using (var command = connection.CreateCommand())
            {
                command.CommandTimeout = 15;
                command.CommandText = """
                    SELECT DATEDIFF(MINUTE, MAX(backup_finish_date), GETDATE())
                    FROM msdb.dbo.backupset
                    WHERE database_name = @databaseName AND type = 'D';
                    """;
                command.Parameters.Add("@databaseName", SqlDbType.NVarChar, 128).Value = "ECS7";
                var value = command.ExecuteScalar();
                fullBackupAgeMinutes = value is null or DBNull ? null : Convert.ToInt32(value, CultureInfo.InvariantCulture);
            }

            if (fullBackupAgeMinutes is null)
            {
                throw new InvalidOperationException("No successful full backup of ECS7 is recorded in msdb.");
            }

            if (fullBackupAgeMinutes > settings.FullBackupMaxAgeMinutes)
            {
                throw new InvalidOperationException(
                    $"The last full backup is {fullBackupAgeMinutes} minutes old; the configured maximum is " +
                    $"{settings.FullBackupMaxAgeMinutes} minutes.");
            }

            using (var command = connection.CreateCommand())
            {
                command.CommandTimeout = 15;
                command.CommandText = """
                    USE [ECS7];
                    SELECT COUNT(*)
                    FROM sys.database_files
                    WHERE name = @fileName AND type_desc = 'LOG';
                    """;
                command.Parameters.Add("@fileName", SqlDbType.NVarChar, 128).Value = settings.LogicalLogName;
                if (Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) < 1)
                {
                    throw new InvalidOperationException(
                        $"Logical log file '{settings.LogicalLogName}' was not found in database ECS7.");
                }
            }

            stage = "Log backup";
            var escapedBackupPath = EscapeSqlLiteral(backupPath);
            ExecuteNonQuery(
                connection,
                $"BACKUP LOG [ECS7] TO DISK = N'{escapedBackupPath}';",
                timeoutSeconds: 1800);
            backupCompleted = true;

            stage = "Shrink";
            var escapedLogName = EscapeSqlLiteral(settings.LogicalLogName);
            var quotedLogName = QuoteIdentifier(settings.LogicalLogName);
            long currentPages = 0;
            for (var pass = 1; pass <= 6; pass++)
            {
                ExecuteNonQuery(
                    connection,
                    $"DBCC SHRINKFILE (N'{escapedLogName}', {settings.ShrinkTargetMb});",
                    timeoutSeconds: 1800);

                using (var command = connection.CreateCommand())
                {
                    command.CommandTimeout = 15;
                    command.CommandText = """
                        SELECT CAST(size AS bigint)
                        FROM sys.database_files
                        WHERE name = @fileName AND type_desc = 'LOG';
                        """;
                    command.Parameters.Add("@fileName", SqlDbType.NVarChar, 128).Value = settings.LogicalLogName;
                    currentPages = Convert.ToInt64(command.ExecuteScalar(), CultureInfo.InvariantCulture);
                }

                if (currentPages <= settings.ShrinkTargetMb * 128L || pass == 6)
                {
                    break;
                }

                ExecuteNonQuery(connection, "CHECKPOINT;", timeoutSeconds: 1800);
                ExecuteNonQuery(
                    connection,
                    $"BACKUP LOG [ECS7] TO DISK = N'{escapedBackupPath}';",
                    timeoutSeconds: 1800);
            }

            stage = "Growth settings";
            ExecuteNonQuery(
                connection,
                $"ALTER DATABASE [ECS7] MODIFY FILE (NAME = {quotedLogName}, " +
                $"FILEGROWTH = {settings.GrowthMb}MB, MAXSIZE = 10240MB);",
                timeoutSeconds: 1800);

            stage = "Verification";
            long sizePages;
            long growthPages;
            long maxSizePages;
            bool isPercentGrowth;
            string finalLogReuseWait;
            using (var command = connection.CreateCommand())
            {
                command.CommandTimeout = 15;
                command.CommandText = """
                    USE [ECS7];
                    SELECT CAST(f.size AS bigint) AS SizePages,
                           CAST(f.growth AS bigint) AS GrowthPages,
                           CAST(f.max_size AS bigint) AS MaxSizePages,
                           f.is_percent_growth,
                           d.log_reuse_wait_desc AS LogReuseWait
                    FROM sys.database_files AS f
                    CROSS JOIN sys.databases AS d
                    WHERE f.name = @fileName
                      AND f.type_desc = 'LOG'
                      AND d.name = N'ECS7';
                    """;
                command.Parameters.Add("@fileName", SqlDbType.NVarChar, 128).Value = settings.LogicalLogName;
                using var reader = command.ExecuteReader();
                if (!reader.Read())
                {
                    throw new InvalidOperationException(
                        $"Could not find {settings.LogicalLogName} while verifying the final file settings.");
                }

                sizePages = Convert.ToInt64(reader["SizePages"], CultureInfo.InvariantCulture);
                growthPages = Convert.ToInt64(reader["GrowthPages"], CultureInfo.InvariantCulture);
                maxSizePages = Convert.ToInt64(reader["MaxSizePages"], CultureInfo.InvariantCulture);
                isPercentGrowth = Convert.ToBoolean(reader["is_percent_growth"], CultureInfo.InvariantCulture);
                finalLogReuseWait = ReadString(reader, "LogReuseWait");
            }

            if (isPercentGrowth ||
                growthPages != settings.GrowthMb * 128L ||
                maxSizePages != 1_310_720L)
            {
                throw new InvalidOperationException(
                    $"Final file growth settings do not match {settings.GrowthMb} MB growth and a 10,240 MB maximum.");
            }

            return new SqlMaintenanceResult(
                backupPath,
                settings.LogicalLogName,
                settings.ShrinkTargetMb,
                settings.GrowthMb,
                Math.Round(sizePages / 128.0, 1),
                sizePages <= settings.ShrinkTargetMb * 128L,
                finalLogReuseWait);
        }
        catch (Exception exception) when (exception is not SqlMaintenanceException)
        {
            throw new SqlMaintenanceException(
                stage,
                backupCompleted,
                $" {stage} failed: {GetDeepestMessage(exception)}".Trim());
        }
    }

    public static void ValidateMaintenanceSettings(SqlMaintenanceSettings settings)
    {
        if (string.IsNullOrWhiteSpace(settings.LogicalLogName) ||
            settings.LogicalLogName.Length > 128 ||
            settings.LogicalLogName.Any(char.IsControl))
        {
            throw new ArgumentException(
                "Logical log file name must be 1 to 128 characters and contain no control characters.");
        }

        if (settings.ShrinkTargetMb is < 1 or > 10240)
        {
            throw new ArgumentOutOfRangeException(
                nameof(settings.ShrinkTargetMb),
                "Shrink target must be from 1 to 10,240 MB.");
        }

        if (settings.GrowthMb is < 1 or > 10240)
        {
            throw new ArgumentOutOfRangeException(
                nameof(settings.GrowthMb),
                "File growth must be from 1 to 10,240 MB.");
        }

        if (settings.FullBackupMaxAgeMinutes is < 5 or > 1440)
        {
            throw new ArgumentOutOfRangeException(
                nameof(settings.FullBackupMaxAgeMinutes),
                "Maximum full backup age must be from 5 to 1,440 minutes.");
        }

        var directory = settings.BackupDirectory.Trim();
        var isDrivePath = directory.Length >= 3 &&
                          char.IsAsciiLetter(directory[0]) &&
                          directory[1] == ':' &&
                          directory[2] == '\\';
        var isUncPath = directory.StartsWith(@"\\", StringComparison.Ordinal) &&
                        directory.Split('\\', StringSplitOptions.RemoveEmptyEntries).Length >= 2;
        if (!(isDrivePath || isUncPath) || directory.Any(character => character is '\r' or '\n'))
        {
            throw new ArgumentException(
                "Enter an absolute drive or UNC directory on the SQL Server host.",
                nameof(settings.BackupDirectory));
        }
    }

    private static SqlConnection CreateConnection(string server, string database, int timeoutSeconds = ConnectionTimeoutSeconds)
    {
        var builder = new SqlConnectionStringBuilder
        {
            DataSource = server,
            InitialCatalog = database,
            IntegratedSecurity = true,
            TrustServerCertificate = true,
            ConnectTimeout = timeoutSeconds,
            ApplicationName = "EMBED Services Dashboard"
        };
        return new SqlConnection(builder.ConnectionString);
    }

    private static string? FindPropertyTable(SqlConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandTimeout = 20;
        command.CommandText = """
            SELECT TOP (1)
                QUOTENAME(SCHEMA_NAME(t.schema_id)) + '.' + QUOTENAME(t.name)
            FROM sys.tables AS t
            WHERE EXISTS (SELECT 1 FROM sys.columns AS c WHERE c.object_id = t.object_id AND c.name = 'Property_Id')
              AND EXISTS (SELECT 1 FROM sys.columns AS c WHERE c.object_id = t.object_id AND c.name = 'Descriptor')
              AND EXISTS (SELECT 1 FROM sys.columns AS c WHERE c.object_id = t.object_id AND c.name = 'Value');
            """;
        return command.ExecuteScalar() as string;
    }

    private static List<(string Id, string Descriptor, string Value)> ReadDatabaseProperties(
        SqlConnection connection,
        string quotedTableName)
    {
        using var command = connection.CreateCommand();
        command.CommandTimeout = 20;
        command.CommandText = $"""
            SELECT CAST(Property_Id AS nvarchar(20)) AS Id,
                   CAST(Descriptor AS nvarchar(400)) AS Descriptor,
                   CAST(Value AS nvarchar(400)) AS Value
            FROM {quotedTableName}
            WHERE Property_Id IN (22608, 22609, 22610)
               OR Descriptor IN ('Database Version', 'Database Full Version', 'Database Informational Version');
            """;
        using var reader = command.ExecuteReader();
        var properties = new List<(string Id, string Descriptor, string Value)>();
        while (reader.Read())
        {
            properties.Add((
                ReadString(reader, "Id"),
                ReadString(reader, "Descriptor"),
                ReadString(reader, "Value")));
        }

        return properties;
    }

    private static List<SqlFileInfo> ReadDatabaseFiles(SqlConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandTimeout = 20;
        command.CommandText = """
            SELECT type_desc AS FileType,
                   name AS Name,
                   physical_name AS Path,
                   CAST(size AS bigint) * 8 / 1024.0 AS SizeMb,
                   CAST(FILEPROPERTY(name, 'SpaceUsed') AS bigint) * 8 / 1024.0 AS UsedMb
            FROM sys.database_files;
            """;
        using var reader = command.ExecuteReader();
        var files = new List<SqlFileInfo>();
        while (reader.Read())
        {
            files.Add(new SqlFileInfo(
                ReadString(reader, "FileType"),
                ReadString(reader, "Name"),
                ReadString(reader, "Path"),
                Convert.ToDouble(reader["SizeMb"], CultureInfo.InvariantCulture),
                reader.IsDBNull(reader.GetOrdinal("UsedMb"))
                    ? null
                    : Convert.ToDouble(reader["UsedMb"], CultureInfo.InvariantCulture)));
        }

        return files;
    }

    private static List<string> ReadOnlineDatabaseNames(SqlConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandTimeout = 20;
        command.CommandText = """
            SELECT name
            FROM sys.databases
            WHERE database_id > 4 AND state = 0
            ORDER BY name;
            """;
        using var reader = command.ExecuteReader();
        var databases = new List<string>();
        while (reader.Read())
        {
            databases.Add(reader.GetString(0));
        }

        return databases;
    }

    private static void ReadDatabaseRecovery(
        SqlConnection connection,
        string database,
        out string recoveryModel,
        out string logReuseWait)
    {
        using var command = connection.CreateCommand();
        command.CommandTimeout = 20;
        command.CommandText = """
            SELECT recovery_model_desc AS RecoveryModel,
                   log_reuse_wait_desc AS LogReuseWait
            FROM sys.databases
            WHERE name = @databaseName;
            """;
        command.Parameters.Add("@databaseName", SqlDbType.NVarChar, 128).Value = database;
        using var reader = command.ExecuteReader();
        if (reader.Read())
        {
            recoveryModel = ReadString(reader, "RecoveryModel");
            logReuseWait = ReadString(reader, "LogReuseWait");
            return;
        }

        recoveryModel = string.Empty;
        logReuseWait = string.Empty;
    }

    private static SqlBackupInfo? ReadLatestBackup(SqlConnection connection, string database, string type)
    {
        using var command = connection.CreateCommand();
        command.CommandTimeout = 20;
        command.CommandText = """
            SELECT TOP (1)
                   b.backup_finish_date AS Finished,
                   b.backup_size / 1048576.0 AS SizeMb,
                   b.is_copy_only AS CopyOnly,
                   mf.physical_device_name AS Device,
                   mf.device_type AS DeviceType
            FROM msdb.dbo.backupset AS b
            INNER JOIN msdb.dbo.backupmediafamily AS mf
                ON mf.media_set_id = b.media_set_id
            WHERE b.database_name = @databaseName AND b.type = @backupType
            ORDER BY b.backup_finish_date DESC;
            """;
        command.Parameters.Add("@databaseName", SqlDbType.NVarChar, 128).Value = database;
        command.Parameters.Add("@backupType", SqlDbType.Char, 1).Value = type;
        using var reader = command.ExecuteReader();
        if (!reader.Read() || reader.IsDBNull(reader.GetOrdinal("Finished")))
        {
            return null;
        }

        return new SqlBackupInfo(
            reader.GetDateTime(reader.GetOrdinal("Finished")),
            Convert.ToDouble(reader["SizeMb"], CultureInfo.InvariantCulture),
            Convert.ToBoolean(reader["CopyOnly"], CultureInfo.InvariantCulture),
            ReadString(reader, "Device"),
            Convert.ToInt32(reader["DeviceType"], CultureInfo.InvariantCulture));
    }

    private static string ReadDefaultBackupPath(SqlConnection connection, ICollection<string> notes)
    {
        try
        {
            using var command = connection.CreateCommand();
            command.CommandTimeout = 15;
            command.CommandText =
                "SELECT CAST(SERVERPROPERTY('InstanceDefaultBackupPath') AS nvarchar(512));";
            var value = command.ExecuteScalar() as string;
            if (!string.IsNullOrWhiteSpace(value))
            {
                return value;
            }
        }
        catch (SqlException)
        {
            notes.Add("SQL Server default backup path could not be read from server properties.");
        }

        try
        {
            using var command = connection.CreateCommand();
            command.CommandTimeout = 15;
            command.CommandText = """
                DECLARE @backupDirectory nvarchar(512);
                EXEC master.dbo.xp_instance_regread
                    N'HKEY_LOCAL_MACHINE',
                    N'Software\Microsoft\MSSQLServer\MSSQLServer',
                    N'BackupDirectory',
                    @backupDirectory OUTPUT;
                SELECT @backupDirectory;
                """;
            var value = command.ExecuteScalar() as string;
            if (!string.IsNullOrWhiteSpace(value))
            {
                return value;
            }
        }
        catch (SqlException exception)
        {
            notes.Add($"SQL Server default backup path could not be read: {exception.Message}");
        }

        return string.Empty;
    }

    private static string GetFriendlyVersion(string productVersion)
    {
        var majorVersion = productVersion.Split('.').FirstOrDefault();
        return majorVersion switch
        {
            "17" => "SQL Server 2025",
            "16" => "SQL Server 2022",
            "15" => "SQL Server 2019",
            "14" => "SQL Server 2017",
            "13" => "SQL Server 2016",
            "12" => "SQL Server 2014",
            "11" => "SQL Server 2012",
            "10" => productVersion.Split('.').ElementAtOrDefault(1) is { } minor && int.TryParse(minor, out var value)
                ? value >= 50 ? "SQL Server 2008 R2" : "SQL Server 2008"
                : "SQL Server 2008",
            _ => string.Empty
        };
    }

    private static string ReadString(IDataRecord reader, string columnName)
    {
        var ordinal = reader.GetOrdinal(columnName);
        return reader.IsDBNull(ordinal)
            ? string.Empty
            : Convert.ToString(reader.GetValue(ordinal), CultureInfo.InvariantCulture) ?? string.Empty;
    }

    private static void ExecuteNonQuery(SqlConnection connection, string sql, int timeoutSeconds)
    {
        using var command = connection.CreateCommand();
        command.CommandTimeout = timeoutSeconds;
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    private static string EscapeSqlLiteral(string value) => value.Replace("'", "''");

    private static string QuoteIdentifier(string value) => $"[{value.Replace("]", "]]")}]";

    private static string GetDeepestMessage(Exception exception)
    {
        while (exception.InnerException is not null)
        {
            exception = exception.InnerException;
        }

        return exception.Message;
    }
}
