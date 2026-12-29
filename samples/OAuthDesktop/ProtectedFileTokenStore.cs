using System.Security.Cryptography;
using System.Text;
using Polhem.OAuth2;

namespace OAuthDesktop
{
    /// <summary>
    /// Keeps the tokens of one client in a file that only the current Windows user can decrypt (DPAPI).
    /// </summary>
    internal sealed class ProtectedFileTokenStore(string path) : ITokenStore
    {
        public async Task<string?> ReadAsync(CancellationToken cancellationToken)
        {
            if (!File.Exists(path))
                return null;
            byte[] content = await File.ReadAllBytesAsync(path, cancellationToken);
            return Encoding.UTF8.GetString(ProtectedData.Unprotect(content, null, DataProtectionScope.CurrentUser));
        }

        public async Task WriteAsync(string value, CancellationToken cancellationToken)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            byte[] content = ProtectedData.Protect(Encoding.UTF8.GetBytes(value), null, DataProtectionScope.CurrentUser);
            // The move replaces the file in one step, so an application that ends here still has the old tokens or the new ones.
            string temporary = path + ".tmp";
            await File.WriteAllBytesAsync(temporary, content, cancellationToken);
            File.Move(temporary, path, overwrite: true);
        }

        public Task DeleteAsync(CancellationToken cancellationToken)
        {
            if (Directory.Exists(Path.GetDirectoryName(path)))
            {
                File.Delete(path);
                // A write that could not replace the file leaves this one, which has tokens too.
                File.Delete(path + ".tmp");
            }
            return Task.CompletedTask;
        }
    }
}
