using System;
using System.Threading.Tasks;
using System.Windows.Threading;
using Microsoft.Data.SqlClient;

namespace EmbedDashboard.Services;

public class SupportLoginService
{
    private readonly string _sqlServer;
    private readonly string _database;
    private readonly Dispatcher _dispatcher;

    public event Action<string>? StatusChanged;

    public SupportLoginService(string sqlServer, string database, Dispatcher dispatcher)
    {
        _sqlServer = sqlServer;
        _database = database;
        _dispatcher = dispatcher;
    }

    public void CheckUserExists(string userName)
    {
        var fullUserName = "EMBED " + userName;
        var checkQuery = $@"SELECT COUNT(*) FROM [dbo].[Users] WHERE [User_Name] = '{fullUserName.Replace("'", "''")}'";

        _ = Task.Run(() =>
        {
            try
            {
                var builder = new SqlConnectionStringBuilder
                {
                    DataSource = _sqlServer,
                    InitialCatalog = _database ?? "master",
                    IntegratedSecurity = true,
                    TrustServerCertificate = true,
                    ConnectTimeout = 5,
                    ApplicationName = "EMBED Services Dashboard"
                };

                using (var connection = new SqlConnection(builder.ConnectionString))
                {
                    connection.Open();
                    using (var command = new SqlCommand(checkQuery, connection))
                    {
                        var result = (int?)command.ExecuteScalar() ?? 0;
                        _dispatcher.Invoke(() =>
                        {
                            if (result > 0)
                            {
                                StatusChanged?.Invoke($"User '{fullUserName}' exists in this database.");
                            }
                            else
                            {
                                StatusChanged?.Invoke($"User '{fullUserName}' does NOT exist in this database.");
                            }
                        });
                    }
                }
            }
            catch (Exception ex)
            {
                _dispatcher.Invoke(() =>
                {
                    StatusChanged?.Invoke($"Error checking user: {ex.Message}");
                });
            }
        });
    }

    public async Task CreateOrUpdateUserAsync(string userName, string passwordHash)
    {
        try
        {
            StatusChanged?.Invoke("Applying support login...");

            await Task.Run(() =>
            {
                try
                {
                    var builder = new SqlConnectionStringBuilder
                    {
                        DataSource = _sqlServer,
                        InitialCatalog = _database ?? "master",
                        IntegratedSecurity = true,
                        TrustServerCertificate = true,
                        ConnectTimeout = 5,
                        ApplicationName = "EMBED Services Dashboard"
                    };

                    using (var connection = new SqlConnection(builder.ConnectionString))
                    {
                        connection.Open();

                        // STEP 1: Pull location_id from database
                        int locationId = 0;
                        var locationQuery = "SELECT TOP 1 [Location_id] FROM [dbo].[Users] WHERE [User_Name] LIKE 'EMBED%' AND [Location_id] IS NOT NULL ORDER BY [User_Id]";
                        
                        using (var locCommand = new SqlCommand(locationQuery, connection))
                        {
                            var locResult = locCommand.ExecuteScalar();
                            if (locResult != null && locResult != DBNull.Value)
                            {
                                                                // Location_id might come as byte or int from SQL
                                if (locResult is byte b)
                                    locationId = (int)b;
                                else if (locResult is int i)
                                    locationId = i;
                                else
                                    locationId = Convert.ToInt32(locResult);
                            }
                        }

                        if (locationId == 0)
                        {
                            _dispatcher.Invoke(() =>
                            {
                                StatusChanged?.Invoke("Error: Could not find a valid Location_id in the database.");
                            });
                            return;
                        }

                        // Now check if user exists
                        string fullUserName = "EMBED " + userName;
                        var checkQuery = $@"SELECT User_Id FROM [dbo].[Users] WHERE [User_Name] = '{fullUserName.Replace("'", "''")}'";
                        int? userId = null;

                        using (var command = new SqlCommand(checkQuery, connection))
                        {
                            var result = command.ExecuteScalar();
                            if (result != null && result != DBNull.Value)
                            {
                                if (result is int i)
                                    userId = i;
                                else if (result is byte b)
                                    userId = (int)b;
                                else
                                    userId = Convert.ToInt32(result);
                            }
                        }

                        string updateQuery;
                        bool isUpdate = false;
                        
                        if (userId.HasValue)
                        {
                            // STEP 2: Update existing user
                            isUpdate = true;
                            updateQuery = $@"UPDATE [dbo].[Users] SET [Password_Hash] = '{passwordHash}', [User_Type] = 1, [Deleted] = 0 WHERE [User_Id] = {userId}";
                        }
                        else
                        {
                            // STEP 2: Create new user with location_id that was pulled from database
                            var templateQuery = "SELECT TOP 1 [User_Group_Id], [User_Disabled], [Exported] FROM [dbo].[Users] ORDER BY [User_Id]";
                            int userGroupId = 0;
                            int userDisabled = 0;
                            int exported = 0;
                            
                            using (var templateCommand = new SqlCommand(templateQuery, connection))
                            {
                                using (var reader = templateCommand.ExecuteReader())
                                {
                                    if (reader.Read())
                                    {
                                        userGroupId = reader.IsDBNull(0) ? 0 : reader.GetInt32(0);
                                        userDisabled = reader.IsDBNull(1) ? 0 : reader.GetInt32(1);
                                        exported = reader.IsDBNull(2) ? 0 : reader.GetInt32(2);
                                    }
                                }
                            }

                            // Build the INSERT with locationId
                            updateQuery = "INSERT INTO [dbo].[Users] ([User_Name], [Password_Hash], [User_Type], [User_Group_Id], [User_Disabled], [Deleted], [Location_id], [Exported], [Last_Modified]) " +
                                $"VALUES ('{fullUserName.Replace("'", "''")}', '{passwordHash}', 1, {userGroupId}, {userDisabled}, 0, {locationId}, {exported}, GETUTCDATE())";
                        }

                        using (var command = new SqlCommand(updateQuery, connection))
                        {
                            command.ExecuteNonQuery();
                        }

                        _dispatcher.Invoke(() =>
                        {
                            string message = $"Success! Support login '{fullUserName}' has been " +
                                (isUpdate ? "updated." : "created.");
                            StatusChanged?.Invoke(message);
                        });
                    }
                }
                catch (Exception ex)
                {
                    _dispatcher.Invoke(() =>
                    {
                        StatusChanged?.Invoke($"Error applying support login: {ex.Message}");
                    });
                }
            });
        }
        catch (Exception ex)
        {
            StatusChanged?.Invoke($"Error: {ex.Message}");
        }
    }
}




