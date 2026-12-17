using System.Diagnostics;
using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;

namespace SpCli.Editor;

internal static class PortableEditor
{
    internal static Task LaunchAsync(string applicationId, string game, Action<string>? prepareWorkspace = null) => Task.Run(() =>
    {
        var assembly = typeof(PortableEditor).Assembly;
        var archive = Path.Combine(Path.GetDirectoryName(assembly.Location)!, "Editor.zip");
        var hash = assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Single(a => a.Key == "EditorSHA256").Value;
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(local)) throw new IOException("Local application data is unavailable.");
        var root = Path.Combine(local, "SEARATS", applicationId);
        var mods = Path.Combine(Path.GetDirectoryName(local)!, "LocalLow", "Triassic Games", "Sea Power", "Mods");
        var info = Prepare(root, archive, hash, game, mods);
        prepareWorkspace?.Invoke(mods);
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
        var extensions = Path.Combine(profile, "extensions");
        var bundled = Path.Combine(app, "data", "extensions");
        // Seed once. Future bundles share this profile, including any newer gallery installs.
        if (!Directory.Exists(extensions)) Directory.Move(bundled, extensions);
        else if (Directory.Exists(bundled) && !File.Exists(Path.Combine(app, ".extensions-ready")))
        {
            UpgradeExtensions(app, exe, profile, extensions);
            File.WriteAllText(Path.Combine(app, ".extensions-ready"), "");
        }
        var info = new ProcessStartInfo(exe, $"--reuse-window --extensions-dir \"{extensions}\" \"{mods}\"")
        {
            WorkingDirectory = app,
            UseShellExecute = false
        };
        info.EnvironmentVariables["VSCODE_PORTABLE"] = profile;
        info.EnvironmentVariables["SEA_POWER_DIR"] = game;
        return info;
    }

    private static void UpgradeExtensions(string app, string exe, string profile, string extensions)
    {
        // Use VSCodium's CLI for upgrades so its profile indexes remain under editor control.
        var cli = Path.Combine(app, "resources", "app", "out", "cli.js");
        string Run(string args)
        {
            var start = new ProcessStartInfo(exe, $"\"{cli}\" --extensions-dir \"{extensions}\" {args}")
            {
                UseShellExecute = false, WorkingDirectory = app, CreateNoWindow = true,
                RedirectStandardOutput = true
            };
            start.EnvironmentVariables["VSCODE_PORTABLE"] = profile;
            start.EnvironmentVariables["ELECTRON_RUN_AS_NODE"] = "1";
            using var process = Process.Start(start) ?? throw new IOException("Cannot run VSCodium CLI.");
            var output = process.StandardOutput.ReadToEndAsync();
            if (!process.WaitForExit(120000)) throw new IOException("Editor extension update timed out.");
            if (process.ExitCode != 0) throw new IOException("Editor extension update failed.");
            return output.GetAwaiter().GetResult();
        }

        var installed = Run("--list-extensions --show-versions").Split('\n');
        foreach (var vsix in Directory.GetFiles(Path.Combine(app, "bundled"), "*.vsix"))
        {
            var parts = Path.GetFileNameWithoutExtension(vsix).Split('@');
            if (parts.Length != 2 || !Version.TryParse(parts[1], out var version)) continue;
            var prefix = parts[0] + "@";
            var current = installed.FirstOrDefault(line => line.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
            // Leave intentionally uninstalled extensions alone.
            if (current != null && Version.TryParse(current.Substring(prefix.Length).Trim(), out var previous) && previous < version)
                Run($"--install-extension \"{vsix}\"");
        }
    }
}
