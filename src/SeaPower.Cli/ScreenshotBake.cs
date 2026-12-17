using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace SpCli.Cli;

internal sealed record ScreenshotView(string Name, string Unit = "", int Variant = 0, float Yaw = 35,
    float Pitch = 12, float Distance = 300, float Fov = 42, float Right = 0, float Up = 10,
    float Forward = 0, int SettleFrames = 12, bool ShowHud = false, string Frame = "16:10")
{
    internal static float Aspect(string frame)
    {
        if (!Regex.IsMatch(frame, @"^[0-9]{1,5}:[0-9]{1,5}$")) return 0;
        var parts = frame.Split(':');
        return float.Parse(parts[0], CultureInfo.InvariantCulture) / float.Parse(parts[1], CultureInfo.InvariantCulture);
    }

    internal GameRequest Request() => new("encyclopedia-shot")
    {
        Text = Unit, Index = Variant, Confirm = true, Yaw = Yaw, Pitch = Pitch, Distance = Distance,
        FrameAspect = Aspect(Frame), Fov = Fov, Right = Right, Up = Up, Forward = Forward, SettleFrames = SettleFrames, ShowHud = ShowHud
    };
}

internal static class ScreenshotBake
{
    // Other sections belong to the unit INI. Shot names are labels, never paths.
    internal static List<ScreenshotView> Parse(IEnumerable<string> lines)
    {
        ScreenshotView defaults = new("");
        List<ScreenshotView> views = [];
        HashSet<string> names = new(StringComparer.OrdinalIgnoreCase);
        HashSet<string> keys = new(StringComparer.OrdinalIgnoreCase);
        ScreenshotView? current = null;
        int line = 0;
        InvalidDataException Invalid(string reason) => new($"Line {line}: {reason}");
        void Finish()
        {
            if (current == null) return;
            if (current.Name.Length == 0) defaults = current;
            else
            {
                if (current.Unit.Length == 0) throw Invalid($"Missing Unit for screenshot '{current.Name}'.");
                views.Add(current);
            }
            current = null;
        }

        foreach (var raw in lines)
        {
            line++;
            string text = raw.Split(["//", ";", "#"], 2, StringSplitOptions.None)[0].Trim();
            if (text.Length == 0) continue;
            if (text.StartsWith('['))
            {
                Finish();
                keys.Clear();
                if (text.Equals("[ScreenshotDefaults]", StringComparison.OrdinalIgnoreCase))
                {
                    if (views.Count != 0 || !names.Add("")) throw Invalid("Put one [ScreenshotDefaults] before the shots.");
                    current = defaults;
                }
                else if (text.StartsWith("[Screenshot.", StringComparison.OrdinalIgnoreCase))
                {
                    if (!Regex.IsMatch(text, @"^\[Screenshot\.[a-zA-Z0-9_-]{1,64}\]$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
                        throw Invalid("Use [Screenshot.name] with up to 64 letters, digits, underscores or hyphens.");
                    string name = text[12..^1];
                    if (!names.Add(name)) throw Invalid($"Duplicate screenshot '{name}'.");
                    if (views.Count >= 128) throw Invalid("A bake can contain up to 128 screenshots.");
                    current = defaults with { Name = name };
                }
                continue;
            }
            if (current == null) continue;
            int separator = text.IndexOf('=');
            if (separator < 1) throw Invalid("Expected Key=Value.");
            string key = text[..separator].Trim(), value = text[(separator + 1)..].Trim();
            if (!keys.Add(key)) throw Invalid($"Duplicate key '{key}'.");
            float Scalar(float min, float max) =>
                float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) && number >= min && number <= max
                    ? number : throw Invalid($"{key} must be between {min} and {max}.");
            int Integer(int min, int max) =>
                int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int number) && number >= min && number <= max
                    ? number : throw Invalid($"{key} must be a whole number from {min} to {max}.");
            current = key.ToLowerInvariant() switch
            {
                "unit" => current with { Unit = value.Length is > 0 and <= 180 && value.IndexOfAny(['/', '\\', ':', '[', ']']) < 0
                    && !value.Any(char.IsControl) && !value.EndsWith(".ini", StringComparison.OrdinalIgnoreCase)
                    ? value : throw Invalid("Use the unit INI name without a path or extension.") },
                "variant" => current with { Variant = Integer(0, int.MaxValue) },
                "yaw" => current with { Yaw = Scalar(-360, 360) },
                "pitch" => current with { Pitch = Scalar(-89, 89) },
                "distance" => current with { Distance = Scalar(1, 100000) },
                "fov" => current with { Fov = Scalar(5, 120) },
                "frame" => current with { Frame = ScreenshotView.Aspect(value) is >= 0.25f and <= 4f
                    ? value : throw Invalid("Use Frame=width:height with a ratio from 1:4 to 4:1.") },
                "right" => current with { Right = Scalar(-100000, 100000) },
                "up" => current with { Up = Scalar(-100000, 100000) },
                "forward" => current with { Forward = Scalar(-100000, 100000) },
                "settleframes" => current with { SettleFrames = Integer(1, 120) },
                "showhud" => current with { ShowHud = bool.TryParse(value, out var flag) ? flag : throw Invalid("Use ShowHud=true or false.") },
                _ => throw Invalid($"Unknown screenshot key '{key}'.")
            };
        }
        Finish();
        if (views.Count == 0) throw Invalid("No [Screenshot.name] sections found.");
        return views;
    }

    internal static async Task<JsonElement> RunAsync(CliCommand command, string bridge,
        Func<GameRequest, CancellationToken, Task<JsonElement>> select,
        Func<GameRequest, CancellationToken, Task<JsonElement>> capture, CancellationToken token)
    {
        var views = Parse(File.ReadLines(command.ScreenshotIni!));
        if (!command.Request.Confirm)
            return JsonSerializer.SerializeToElement(new { ok = true, state = "validated", count = views.Count, views }, WireJson.Options);

        string output = Path.Combine(command.ScreenshotOutput!, $"bake-{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}");
        List<object> frames = [];
        ScreenshotView? previous = null;
        foreach (var view in views)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                if (previous?.Unit != view.Unit || previous.Variant != view.Variant)
                {
                    var selected = await select(new("encyclopedia") { Text = view.Unit, Index = view.Variant, Confirm = true }, token);
                    if (!string.Equals(selected.GetProperty("unit").GetString(), view.Unit, StringComparison.OrdinalIgnoreCase)
                        || selected.GetProperty("variant").GetInt32() != view.Variant)
                        throw new InvalidDataException("The Encyclopedia selected a different unit or variant.");
                }
                var result = await capture(view.Request(), token);
                string id = result.GetProperty("frame").GetString()!;
                if (!Guid.TryParseExact(id, "N", out _)) throw new InvalidDataException("Invalid screenshot receipt.");
                string file = $"{frames.Count + 1:D3}-{view.Name}.png";
                Directory.CreateDirectory(output);
                File.Move(Path.Combine(bridge, "screenshots", id + ".png"), Path.Combine(output, file));
                // The bridge's temporary path is gone after the move. Keep the manifest portable.
                frames.Add(new
                {
                    file, view, width = result.GetProperty("width"), height = result.GetProperty("height"),
                    capturedUtc = result.GetProperty("capturedUtc")
                });
                string manifest = Path.Combine(output, "manifest.json");
                await File.WriteAllTextAsync(manifest + ".tmp",
                    JsonSerializer.Serialize(new { requested = views.Count, frames }, WireJson.Options), token);
                File.Move(manifest + ".tmp", manifest, true);
                previous = view;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                string partial = frames.Count == 0 ? "" : $" {frames.Count} saved in {output}.";
                throw new InvalidOperationException($"Screenshot '{view.Name}' failed. {ex.Message}{partial}", ex);
            }
        }
        return JsonSerializer.SerializeToElement(new { ok = true, state = "baked", count = frames.Count, output });
    }
}
