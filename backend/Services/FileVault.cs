using System.Text.RegularExpressions;
using Npgsql;

namespace SmartCommute.Server.Services;

// Keeps every uploaded file (bus photos, documents, evidence, report pictures) in the database as well as on disk.
//
// Why: the disk is not a safe home on its own. Render's free tier wipes it on every deploy and restart, and the local
// backend and the live one share one database but not one disk, so a file uploaded on one was "unavailable" on the
// other. The database copy is the one that lasts; the disk copy is a fast cache, refilled from the database when a
// file is missing.
//
// Static so the existing services keep their shape: Program.cs calls Use() once with the app's database. Without it
// (unit tests that build services by hand) only the disk is used, exactly as before.
public static partial class FileVault
{
    private static NpgsqlDataSource? source;

    [GeneratedRegex(@"^[0-9a-f]{32}\.(jpg|png|webp)$")]
    private static partial Regex KeyFormat();

    public static void Use(NpgsqlDataSource? dataSource) => source = dataSource;

    public static bool IsKey(string? key) => key is not null && KeyFormat().IsMatch(key);

    // Writes the file to the folder and the database. If the database write fails the file is removed again and the
    // error is thrown, so an upload either lands in both places or fails visibly.
    public static async Task WriteAsync(string folder, string key, ReadOnlyMemory<byte> content, string contentType, CancellationToken ct = default)
    {
        if (!IsKey(key))
        {
            throw new ArgumentException("Unsupported file type.");
        }
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, key);
        await using (var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write))
        {
            await file.WriteAsync(content, ct);
        }
        if (source is null)
        {
            return;
        }
        try
        {
            await using var command = source.CreateCommand(
                "INSERT INTO stored_files (key, content_type, content, size_bytes, created_at) VALUES ($1, $2, $3, $4, now()) ON CONFLICT (key) DO NOTHING");
            command.Parameters.AddWithValue(key);
            command.Parameters.AddWithValue(contentType);
            command.Parameters.AddWithValue(content.ToArray());
            command.Parameters.AddWithValue((long)content.Length);
            await command.ExecuteNonQueryAsync(ct);
        }
        catch
        {
            TryDeleteFile(path);
            throw;
        }
    }

    // The file from disk, or else from the database (and put back on disk for next time). Null when neither has it.
    public static StoredImage? Open(string folder, string key, string contentType)
    {
        if (!IsKey(key))
        {
            return null;
        }
        var path = Path.Combine(folder, key);
        if (File.Exists(path))
        {
            return new StoredImage(File.OpenRead(path), contentType);
        }
        if (source is null)
        {
            return null;
        }
        byte[]? bytes;
        try
        {
            using var command = source.CreateCommand("SELECT content FROM stored_files WHERE key = $1");
            command.Parameters.AddWithValue(key);
            bytes = command.ExecuteScalar() as byte[];
        }
        catch (NpgsqlException)
        {
            return null;
        }
        if (bytes is null)
        {
            return null;
        }
        try
        {
            Directory.CreateDirectory(folder);
            File.WriteAllBytes(path, bytes);
        }
        catch (IOException)
        {
            // Only the cache failed; the file is still served from memory.
        }
        catch (UnauthorizedAccessException)
        {
        }
        return new StoredImage(new MemoryStream(bytes, writable: false), contentType);
    }

    // Removes the file from disk and the database. Never throws: a leftover copy is only wasted space.
    public static void Delete(string folder, string? key)
    {
        if (!IsKey(key))
        {
            return;
        }
        TryDeleteFile(Path.Combine(folder, key!));
        if (source is null)
        {
            return;
        }
        try
        {
            using var command = source.CreateCommand("DELETE FROM stored_files WHERE key = $1");
            command.Parameters.AddWithValue(key!);
            command.ExecuteNonQuery();
        }
        catch (NpgsqlException)
        {
        }
    }

    // Copies files that exist only on this machine's disk into the database, so they show everywhere. Returns how
    // many were copied. Run once at startup; files already in the database are skipped without being read.
    public static async Task<int> CopyDiskToDatabaseAsync(IEnumerable<string> folders, CancellationToken ct = default)
    {
        if (source is null)
        {
            return 0;
        }
        var files = folders.Where(Directory.Exists).Distinct()
            .SelectMany(folder => Directory.EnumerateFiles(folder))
            .Where(path => IsKey(Path.GetFileName(path)))
            .GroupBy(path => Path.GetFileName(path)).Select(g => g.First())
            .ToList();
        if (files.Count == 0)
        {
            return 0;
        }
        var known = new HashSet<string>();
        await using (var command = source.CreateCommand("SELECT key FROM stored_files WHERE key = ANY($1)"))
        {
            command.Parameters.AddWithValue(files.Select(Path.GetFileName).ToArray());
            await using var reader = await command.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                known.Add(reader.GetString(0));
            }
        }
        var copied = 0;
        foreach (var path in files.Where(p => !known.Contains(Path.GetFileName(p))))
        {
            var key = Path.GetFileName(path);
            var type = Path.GetExtension(key) switch { ".png" => "image/png", ".webp" => "image/webp", _ => "image/jpeg" };
            var bytes = await File.ReadAllBytesAsync(path, ct);
            await using var command = source.CreateCommand(
                "INSERT INTO stored_files (key, content_type, content, size_bytes, created_at) VALUES ($1, $2, $3, $4, $5) ON CONFLICT (key) DO NOTHING");
            command.Parameters.AddWithValue(key);
            command.Parameters.AddWithValue(type);
            command.Parameters.AddWithValue(bytes);
            command.Parameters.AddWithValue((long)bytes.Length);
            command.Parameters.AddWithValue(File.GetLastWriteTimeUtc(path));
            copied += await command.ExecuteNonQueryAsync(ct);
        }
        return copied;
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
