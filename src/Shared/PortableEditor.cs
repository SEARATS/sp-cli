using System.Diagnostics;
using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;

namespace SpCli.Editor;

internal static class PortableEditor
{
    internal static Task LaunchAsync(string applicationId, string game) => Task.Run(() =>
    {
        var assembly = typeof(PortableEditor).Assembly;
        var archive = Path.Combine(Path.GetDirectoryName(assembly.Location)!, "Editor.zip");
        var hash = assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Single(a => a.Key == "EditorSHA256").Value;
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(local)) throw new IOException("Local application data is unavailable.");
        var root = Path.Combine(local, "SEARATS", applicationId);
        var mods = Path.Combine(Path.GetDirectoryName(local)!, "LocalLow", "Triassic Games", "Sea Power", "Mods");
        var info = Prepare(root, archive, hash, game, mods);
        using var editor = Process.Start(info) ?? throw new IOException("VSCodium failed to start.");
    });

    internal static string Digest(Stream stream)
    {
        using var sha = SHA256.Create();
        return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "");
    }

    internal static ProcessStartInfo Prepare(string root, string archive, string? hash, string game, string mods)
    {
        if (hash == null || hash.Length != 64 || !hash.All(Uri.IsHexDigit))
            throw new InvalidDataException("Use the Workshop build script to bundle the editor.");
        var app = Path.Combine(root, hash.Substring(0, 16));
        var exe = Path.Combine(app, "VSCodium.exe");
        if (!File.Exists(exe))
        {
            // Verify and extract from the same open handle. Never run a partially staged update.
            using var stream = File.OpenRead(archive);
            var digest = Digest(stream);
            if (!string.Equals(digest, hash, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Editor.zip does not match this plugin. Check the Workshop download.");
            stream.Position = 0;
            var stage = Path.Combine(root, Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(stage);
            try
            {
                using var zip = new ZipArchive(stream, ZipArchiveMode.Read);
                zip.ExtractToDirectory(stage);
                if (!File.Exists(Path.Combine(stage, "VSCodium.exe")) ||
                    !File.Exists(Path.Combine(stage, "data", "user-data", "User", "settings.json")) ||
                    !Directory.Exists(Path.Combine(stage, "data", "extensions")))
                    throw new InvalidDataException("Incomplete editor bundle.");
                Directory.Move(stage, app);
            }
            finally
            {
                if (Directory.Exists(stage)) Directory.Delete(stage, true);
            }
        }
        var profile = Directory.CreateDirectory(Path.Combine(root, "profile")).FullName;
        var user = Directory.CreateDirectory(Path.Combine(profile, "user-data", "User")).FullName;
        var settings = Path.Combine(user, "settings.json");
        if (!File.Exists(settings)) File.Copy(Path.Combine(app, "data", "user-data", "User", "settings.json"), settings);
        Directory.CreateDirectory(mods);
        var extensions = Path.Combine(app, "data", "extensions");
        var info = new ProcessStartInfo(exe, $"--reuse-window --extensions-dir \"{extensions}\" \"{mods}\"")
        {
            WorkingDirectory = app,
            UseShellExecute = false
        };
        info.EnvironmentVariables["VSCODE_PORTABLE"] = profile;
        info.EnvironmentVariables["SEA_POWER_DIR"] = game;
        return info;
    }
}
