using System.Text;

namespace UPlant.Mobile;

internal static class AttachmentCache
{
    public static string PrepareFile(string name, bool image)
    {
        var root = Path.Combine(FileSystem.CacheDirectory, "attachments", image ? "preview" : "sharing-root");
        Directory.CreateDirectory(root);
        foreach (var oldFile in new DirectoryInfo(root).GetFiles("*", SearchOption.AllDirectories))
        {
            if (oldFile.LastWriteTimeUtc < DateTime.UtcNow.AddDays(-1)) Delete(oldFile.FullName);
        }

        var directory = Path.Combine(root, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var fileName = Path.GetFileName(name.Replace('\\', '/'));
        if (string.IsNullOrWhiteSpace(fileName) || fileName is "." or ".." || fileName.Any(char.IsControl)
            || Encoding.UTF8.GetByteCount(fileName) > 240)
        {
            var extension = Path.GetExtension(fileName);
            fileName = "attachment" + (extension.Length <= 16 && extension.Skip(1).All(char.IsAsciiLetterOrDigit) ? extension : "");
        }
        return Path.Combine(directory, fileName);
    }

    public static void Delete(string path)
    {
        try
        {
            File.Delete(path);
            Directory.Delete(Path.GetDirectoryName(path)!);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Debug.WriteLine(ex);
        }
    }
}
