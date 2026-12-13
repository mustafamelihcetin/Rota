using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Xml.Linq;

namespace Rota.Core;

/// <summary>
/// Saves everything to one JSON file in the given folder (the app uses %LOCALAPPDATA%\Rota).
/// Writes are atomic (temp file + replace) and one copy per day is kept in backups\ for 14 days.
/// </summary>
public sealed class Store(string folder)
{
    public static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public string Folder { get; } = folder;
    public string DataPath => Path.Combine(Folder, "rota.json");
    public string FilesRoot => Path.Combine(Folder, "files");
    private string BackupDir => Path.Combine(Folder, "backups");

    public RotaData Load()
    {
        if (!File.Exists(DataPath)) return new RotaData();
        try { return JsonSerializer.Deserialize<RotaData>(File.ReadAllText(DataPath), Json) ?? new RotaData(); }
        catch (JsonException)
        {
            // Keep the unreadable file aside rather than overwriting it, and fall back to the newest backup.
            File.Copy(DataPath, DataPath + ".broken", overwrite: true);
            var last = Directory.Exists(BackupDir) ? Directory.GetFiles(BackupDir, "rota-*.json").Order().LastOrDefault() : null;
            return last is null ? new RotaData() : JsonSerializer.Deserialize<RotaData>(File.ReadAllText(last), Json) ?? new RotaData();
        }
    }

    public void Save(RotaData data)
    {
        Directory.CreateDirectory(Folder);
        var tmp = DataPath + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(data, Json));
        File.Move(tmp, DataPath, overwrite: true);

        Directory.CreateDirectory(BackupDir);
        var today = Path.Combine(BackupDir, $"rota-{DateTime.Now:yyyy-MM-dd}.json");
        if (!File.Exists(today)) File.Copy(DataPath, today);
        foreach (var old in Directory.GetFiles(BackupDir, "rota-*.json").Order().SkipLast(14)) File.Delete(old);
    }

    /// <summary>The application's own folder for CVs, letters and PDFs (created on demand).</summary>
    public string FolderFor(JobApplication a)
    {
        if (a.Folder.Length == 0)
        {
            var name = string.Join("-", new[] { a.Company, a.Role }.Where(s => s.Length > 0));
            foreach (var c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            name = name.Length == 0 ? a.Id.ToString("N")[..8] : name[..Math.Min(name.Length, 60)].Trim();
            var unique = name; var n = 2;
            while (Directory.Exists(Path.Combine(FilesRoot, unique))) unique = $"{name} ({n++})";
            a.Folder = unique;
        }
        var full = Path.Combine(FilesRoot, a.Folder);
        Directory.CreateDirectory(full);
        return full;
    }

    /// <summary>Plain text of a .txt, .md, .pdf or .docx file (for CV fit scoring).</summary>
    public static string ReadText(string path)
    {
        if (path.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
        {
            using var pdf = UglyToad.PdfPig.PdfDocument.Open(path);
            return string.Join("\n", pdf.GetPages().Select(p => UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor.ContentOrderTextExtractor.GetText(p)));
        }
        if (!path.EndsWith(".docx", StringComparison.OrdinalIgnoreCase)) return File.ReadAllText(path);
        using var zip = ZipFile.OpenRead(path);
        var entry = zip.GetEntry("word/document.xml");
        if (entry is null) return "";
        using var s = entry.Open();
        XNamespace w = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
        var doc = XDocument.Load(s);
        return string.Join("\n", doc.Descendants(w + "p").Select(p => string.Concat(p.Descendants(w + "t").Select(t => t.Value))));
    }
}
