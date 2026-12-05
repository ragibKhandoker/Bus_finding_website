namespace SmartCommute.Server.Models;

// The database copy of an uploaded file (see Services/FileVault.cs). Key is the random file name the owning record
// already stores, e.g. "3f2a…9c.jpg". Read and written with plain SQL; declared here so migrations create the table.
public class StoredFile
{
    public string Key { get; set; } = "";
    public string ContentType { get; set; } = "image/jpeg";
    public byte[] Content { get; set; } = [];
    public long SizeBytes { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
