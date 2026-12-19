using System.Text.Json;
using SpCli.Editor;

namespace SpCli.Cli;

internal static class EditorStatus
{
    // Never load the mod assembly or execute bundled content during inspection.
    internal static JsonElement Inspect(string directory)
    {
        var app = Path.Combine(directory, "Editor");
        var executable = Path.Combine(app, "VSCodium.exe");
        using var input = File.OpenRead(executable);
        if (input.Length == 0) throw new InvalidDataException("Empty editor executable.");
        var sha256 = PortableEditor.Digest(input);
        using var settings = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(app, "settings.json")));
        var extensions = new List<string>();
        var builtins = Path.Combine(app, "resources", "app", "extensions");
        foreach (var id in File.ReadAllLines(Path.Combine(app, "bundled-extensions.txt")))
        {
            if (id.Length == 0 || id.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '-' && c != '.') || id is "." or "..")
                throw new InvalidDataException("Invalid bundled extension ID.");
            using var manifest = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(builtins, id, "package.json")));
            var package = manifest.RootElement;
            if ($"{package.GetProperty("publisher")}.{package.GetProperty("name")}" != id)
                throw new InvalidDataException($"Mismatched extension: {id}");
            extensions.Add($"{id}@{package.GetProperty("version")}");
        }
        if (extensions.Count == 0) throw new InvalidDataException("No bundled extensions found.");
        return JsonSerializer.SerializeToElement(new { executable, bytes = input.Length, sha256, extensions });
    }
}
