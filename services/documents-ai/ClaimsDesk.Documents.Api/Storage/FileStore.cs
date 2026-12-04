using ClaimsDesk.Documents.Api.Data;
using ClaimsDesk.Shared.Security;
using Microsoft.EntityFrameworkCore;

namespace ClaimsDesk.Documents.Api.Storage;

// Files are encrypted before they are stored. Storage:Mode "Disk" (default) keeps them in a folder;
// "Database" keeps them in documents.stored_files, for hosts whose disk is wiped on restart (Render free).
public sealed class FileStore(FieldCipher cipher, IConfiguration config, IWebHostEnvironment env, DocumentsDb db)
{
    private readonly bool _inDatabase = string.Equals(config["Storage:Mode"], "Database", StringComparison.OrdinalIgnoreCase);
    private readonly string _root = Path.GetFullPath(
        config["Storage:Path"] ?? Path.Combine(env.ContentRootPath, "..", "..", "..", "uploads"));   // repo-root uploads/ when run locally

    public async Task<string> SaveAsync(byte[] plain, CancellationToken ct)
    {
        var name = $"{Guid.NewGuid():N}.bin";           // nothing from the user's file name, no extension
        var encrypted = cipher.EncryptBytes(plain);
        if (_inDatabase)
        {
            db.StoredFiles.Add(new StoredFile { Name = name, Content = encrypted });
            await db.SaveChangesAsync(ct);
        }
        else
        {
            Directory.CreateDirectory(_root);
            await File.WriteAllBytesAsync(Path.Combine(_root, name), encrypted, ct);
        }
        return name;
    }

    public async Task<byte[]> ReadAsync(string name, CancellationToken ct)
    {
        var safeName = Path.GetFileName(name);
        var encrypted = _inDatabase
            ? await db.StoredFiles.AsNoTracking().Where(f => f.Name == safeName).Select(f => f.Content).SingleAsync(ct)
            : await File.ReadAllBytesAsync(Path.Combine(_root, safeName), ct);
        return cipher.DecryptBytes(encrypted);
    }
}