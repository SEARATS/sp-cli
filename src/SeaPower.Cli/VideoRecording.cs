using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace SpCli.Cli;

internal partial class GameClient
{
    private async Task<JsonElement> RecordAsync(CliCommand command, CancellationToken cancellation)
    {
        string output = command.VideoOutput!;
        if (!Path.GetExtension(output).Equals(".mp4", StringComparison.OrdinalIgnoreCase) || File.Exists(output))
            throw new ArgumentException("Choose a new .mp4 output file.");
        string executable = OperatingSystem.IsWindows() ? "ffmpeg.exe" : "ffmpeg";
        string ffmpeg = (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator)
            .Select(dir => Path.Combine(dir.Trim('"'), executable)).FirstOrDefault(File.Exists)
            ?? throw new FileNotFoundException("Install FFmpeg with libx264 and add ffmpeg to PATH before recording.");
        Directory.CreateDirectory(Path.GetDirectoryName(output)!);
        string token = Guid.NewGuid().ToString("N");
        string folder = Path.Combine(directory, "recordings", token);
        string receipt = Path.Combine(folder, "finished.json");
        string encoded = Path.Combine(Path.GetDirectoryName(output)!, $".{token}.mp4");
        Regex? marker = command.UntilLog is { } pattern ? new(pattern, RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1)) : null;
        using var log = marker == null ? null : GameDiagnostics.OpenLog(GameDiagnostics.ResolvePlayerLog(command.LogFile));
        log?.BaseStream.Seek(0, SeekOrigin.End);
        bool matched = false;
        string pending = "";
        try
        {
            await SendAsync(command.Request with { Text = token }, cancellation);
            while (!File.Exists(receipt))
            {
                await Task.Delay(500, cancellation);
                if (File.Exists(receipt)) break;
                await CheckSessionAsync(cancellation);
                if (log == null || matched) continue;
                // A poll can end halfway through a line. Retain its suffix until the next poll.
                var fresh = pending + await log.ReadToEndAsync(cancellation);
                int end = fresh.LastIndexOf('\n') + 1;
                matched = end > 0 && fresh[..end].Split('\n').Any(line => marker!.IsMatch(line.TrimEnd('\r')));
                pending = fresh[end..];
                if (matched) await SendAsync(new("record-stop") { Text = token }, cancellation);
            }
            using var result = JsonDocument.Parse(await File.ReadAllTextAsync(receipt, cancellation));
            var root = result.RootElement;
            if (root.GetProperty("error").GetString() is { } error) throw new IOException(error);
            int frames = root.GetProperty("frames").GetInt32(), fps = root.GetProperty("fps").GetInt32();
            if (frames == 0) throw new IOException("Recording stopped before the first frame.");
            ProcessStartInfo start = new(ffmpeg) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true };
            foreach (string arg in new[] { "-nostdin", "-hide_banner", "-loglevel", "error", "-n", "-framerate", fps.ToString(),
                "-i", Path.Combine(folder, "frame-%06d.jpg"), "-vf", "pad=ceil(iw/2)*2:ceil(ih/2)*2", "-c:v", "libx264",
                "-preset", "fast", "-crf", "18", "-pix_fmt", "yuv420p", "-movflags", "+faststart", encoded })
                start.ArgumentList.Add(arg);
            using var encoder = Process.Start(start) ?? throw new IOException("Could not start FFmpeg.");
            try
            {
                var errors = encoder.StandardError.ReadToEndAsync(cancellation);
                await encoder.WaitForExitAsync(cancellation);
                string diagnostic = await errors;
                if (encoder.ExitCode != 0) throw new IOException($"FFmpeg: {diagnostic}");
            }
            finally { if (!encoder.HasExited) { encoder.Kill(); encoder.WaitForExit(); } }
            File.Move(encoded, output);
            foreach (string frame in Directory.EnumerateFiles(folder, "frame-*.jpg")) DeleteOwnFile(frame);
            DeleteOwnFile(receipt);
            if (!Directory.EnumerateFileSystemEntries(folder).Any()) Directory.Delete(folder);
            return JsonSerializer.SerializeToElement(new { path = output, frames, fps, matchedLog = marker == null ? (bool?)null : matched, seconds = frames / (double)fps }, WireJson.Options);
        }
        catch (Exception ex)
        {
            if (!File.Exists(receipt))
            {
                using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(4));
                try { await SendAsync(new("record-stop") { Text = token }, stop.Token); } catch (Exception) { }
            }
            if (Directory.Exists(folder) && ex is not OperationCanceledException)
                throw new IOException($"{ex.Message} Captured frames: {folder}", ex);
            throw;
        }
        finally { DeleteOwnFile(encoded); }
    }
}
