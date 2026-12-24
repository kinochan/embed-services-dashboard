using System.Security.Cryptography;
using System.Text;

namespace EmbedDashboard.Services;

internal static class WindowsProtectedSecret
{
    public static string Protect(string secret, string entropy)
    {
        var clearBytes = Encoding.UTF8.GetBytes(secret);
        try
        {
            return Convert.ToBase64String(ProtectedData.Protect(
                clearBytes, Encoding.UTF8.GetBytes(entropy), DataProtectionScope.CurrentUser));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(clearBytes);
        }
    }

    public static string Unprotect(string encryptedSecret, string entropy)
    {
        var encryptedBytes = Convert.FromBase64String(encryptedSecret);
        var clearBytes = ProtectedData.Unprotect(
            encryptedBytes, Encoding.UTF8.GetBytes(entropy), DataProtectionScope.CurrentUser);
        try
        {
            return Encoding.UTF8.GetString(clearBytes);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(clearBytes);
        }
    }
}
