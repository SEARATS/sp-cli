using System.IO.Compression;
using System.Text.Json;
using SpCli.Editor;

namespace SpCli.Cli;

internal static class EditorStatus
{
    // Never load the mod assembly or execute bundled content during inspection.
    internal static JsonElement Inspect(string directory)
    {
        var archive = Path.Combine(directory, "Editor.zip");
        using var input = File.OpenRead(archive);
        var sha256 = PortableEditor.Digest(input);
        input.Position = 0;
        using var zip = new ZipArchive(input, ZipArchiveMode.Read);
        foreach (var name in new[] { "VSCodium.exe", "data/user-data/User/settings.json", "Text Editor.cmd" })
            if (zip.GetEntry(name) is not { Length: > 0 })
                throw new InvalidDataException($"Missing or empty editor file: {name}");
        var extensions = zip.Entries.Select(e => e.FullName.Split('/'))
            .Where(parts => parts is ["data", "extensions", _, "package.json"])
            .Select(parts => parts[2]).Order().ToArray();
        if (extensions.Length == 0) throw new InvalidDataException("No bundled extensions found.");
        return JsonSerializer.SerializeToElement(new { archive, bytes = input.Length, sha256, extensions });
    }
}
