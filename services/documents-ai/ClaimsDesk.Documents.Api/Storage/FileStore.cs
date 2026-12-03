using ClaimsDesk.Shared.Security;

namespace ClaimsDesk.Documents.Api.Storage;

public sealed class FileStore(FieldCipher cipher, IConfiguration config, IWebHostEnvironment env)
{
    private readonly string _root = Path.GetFullPath(
        config["Storage:Path"] ?? Path.Combine(env.ContentRootPath, "..", "..", "..", "uploads"));   // repo-root uploads/ when run locally

    public async Task<string> SaveAsync(byte[] plain, CancellationToken ct)
    {
        Directory.CreateDirectory(_root);
        var name = $"{Guid.NewGuid():N}.bin";           // nothing from the user's file name, no extension
        await File.WriteAllBytesAsync(Path.Combine(_root, name), cipher.EncryptBytes(plain), ct);
        return name;
    }

    public async Task<byte[]> ReadAsync(string name, CancellationToken ct) =>
        cipher.DecryptBytes(await File.ReadAllBytesAsync(Path.Combine(_root, Path.GetFileName(name)), ct));
}