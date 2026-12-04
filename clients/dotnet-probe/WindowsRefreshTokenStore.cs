using System.Security.Cryptography;
using System.Text;

namespace SerenityApi.DotnetProbe;

internal sealed class WindowsRefreshTokenStore : IDisposable
{
    private readonly string tokenPath;
    private readonly byte[] entropy;
    private readonly FileStream lease;

    private WindowsRefreshTokenStore(string directory, Uri authority)
    {
        Directory.CreateDirectory(directory);
        entropy = SHA256.HashData(Encoding.UTF8.GetBytes($"sapi-dotnet-probe\n{authority.GetLeftPart(UriPartial.Authority)}"));
        var name = Convert.ToHexString(entropy);
        tokenPath = Path.Combine(directory, name + ".dpapi");
        // Keep the file entry so every process opens the same cross-process lease.
        lease = new FileStream(Path.Combine(directory, name + ".lock"), FileMode.OpenOrCreate,
            FileAccess.ReadWrite, FileShare.None);
    }

    internal static WindowsRefreshTokenStore Open(string directory, Uri authority)
    {
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException("The persistent refresh vault requires Windows DPAPI.");
        return new(directory, authority);
    }

    internal string? Read()
    {
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException();
        byte[] protectedData;
        try
        {
            protectedData = File.ReadAllBytes(tokenPath);
        }
        catch (FileNotFoundException)
        {
            return null;
        }

        var plaintext = ProtectedData.Unprotect(protectedData, entropy, DataProtectionScope.CurrentUser);
        try
        {
            return Encoding.UTF8.GetString(plaintext);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
        }
    }

    internal void Save(string refreshToken)
    {
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException();
        var plaintext = Encoding.UTF8.GetBytes(refreshToken);
        var temporaryPath = tokenPath + ".replacement";
        try
        {
            var ciphertext = ProtectedData.Protect(plaintext, entropy, DataProtectionScope.CurrentUser);
            using (var file = new FileStream(temporaryPath, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                file.Write(ciphertext);
                file.Flush(flushToDisk: true);
            }
            File.Move(temporaryPath, tokenPath, overwrite: true);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
            File.Delete(temporaryPath);
        }
    }

    internal void Clear()
    {
        File.Delete(tokenPath);
        File.Delete(tokenPath + ".replacement");
    }

    public void Dispose() => lease.Dispose();
}
