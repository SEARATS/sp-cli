using Newtonsoft.Json;
using HarmonyLib;
using UnityEngine;
using UI;
using SeapowerUI.ViewModels;

namespace SpCli.GameBridge;

public class GameBridge : MonoBehaviour
{
    private static readonly ModIdentity ActivityOwner = new("crimean-tom.game-bridge");
    private readonly UiControls controls = new();
    private readonly WorkshopControls workshop = new();
    private readonly string session = Guid.NewGuid().ToString("N");
    private readonly string directory = Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.LocalApplicationData), "SeaPowerGameBridge");
    private FilmCamera filmCamera = null!;
    private FilmCapture filmCapture = null!;
    private EncyclopediaShot shot = null!;
    private float nextPoll;
    private bool ready;

    private System.Collections.IEnumerator Start()
    {
        // Patching the briefing constructor runs its Noesis dependency-property initializer.
        while (!UnityEngine.Object.FindObjectsByType<NoesisView>(FindObjectsSortMode.None).Any(view => view.Content != null))
            yield return new WaitForSecondsRealtime(0.1f);
        Harmony harmony = new("crimean-tom.game-bridge");
        harmony.CreateClassProcessor(typeof(PlayerBriefing)).Patch();
        harmony.CreateClassProcessor(typeof(PlayerCombat)).Patch();
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "session.json"), JsonConvert.SerializeObject(new { session, capabilities = new[] { "load-scenario", "cancel-scenario", "menu", "encyclopedia", "encyclopedia-shot", "framed-shot", "details", "screenshot", "still-capture", "double-click", "workshop-update", "workshop-create", "workshop-preview-images", "workshop-content-only", "workshop-add-dependencies", "player-view", "player-waypoint", "player-standing-orders", "ooda-status", "keel", "film" } }));
        shot = gameObject.AddComponent<EncyclopediaShot>();
        filmCamera = gameObject.AddComponent<FilmCamera>();
        filmCapture = gameObject.AddComponent<FilmCapture>();
        ready = true;
        Debug.Log("[Sea Power Game Bridge] Enabled local command queue. Development use only.");
    }

    private void Update()
    {
        if (!ready || Time.realtimeSinceStartup < nextPoll) return;
        nextPoll = Time.realtimeSinceStartup + 0.1f;
        workshop.Tick();
        string request = Path.Combine(directory, "request.json");
        if (!File.Exists(request)) return;
        GameCommand? command = null;
        bool consumed = false;
        try
        {
            if (new FileInfo(request).Length > 16384) throw new ArgumentException("Request too large");
            command = JsonConvert.DeserializeObject<GameCommand>(File.ReadAllText(request));
            File.Delete(request);
            consumed = true;
            if (command == null || !Guid.TryParseExact(command.Request, "N", out _)) return;
            if (command.Session != session || command.Expires < DateTime.UtcNow)
                throw new InvalidOperationException("Expired request or stale game session. Inspect again.");
            if (command.Action == "encyclopedia-shot")
            {
                KeelInterop.EnsureReady();
                shot.Begin(command, WriteScreenshot, Reply);
            }
            else if (command.Action is "workshop-update" or "workshop-create" or "workshop-status") Reply(command, workshop.Execute(command));
            else if (command.Action == "camera") Reply(command, filmCamera.Follow(command));
            else if (command.Action == "camera-reset") { filmCamera.Release(); Reply(command, new { ok = true }); }
            else if (command.Action == "record") Reply(command, filmCapture.Begin(command, directory));
            else if (command.Action == "record-stop") Reply(command, filmCapture.Stop(command.Text));
            else if (command.Action == "screenshot") StartCoroutine(Capture(command));
            else
            {
                if (command.Action is not ("keel" or "inspect" or "details" or "status" or "units" or "ooda-status"
                    or "scenario-ready" or "encyclopedia-ready") && !(command.Action == "menu" && command.Text.Length == 0))
                    KeelInterop.EnsureReady();
                using var activity = command.Action is "inspect" or "details" or "status" or "units" or "ooda-status"
                    or "scenario-ready" or "encyclopedia-ready" or "keel" ? null
                    : ModActivity.Begin(ActivityOwner, command.ActivityKind, $"{command.Action}: control={command.Id}, index={command.Index}");
                Reply(command, controls.Execute(command));
            }
        }
        catch (Exception exception)
        {
            if (!consumed) File.Delete(request);
            if (command != null && Guid.TryParseExact(command.Request, "N", out _))
                Reply(command, new { error = exception.Message });
            else Debug.LogWarning($"[Sea Power Game Bridge] Rejected request: {exception.Message}");
        }
    }

    private void Reply(GameCommand command, object value)
    {
        string path = Path.Combine(directory, command.Request + ".json");
        File.WriteAllText(path + ".tmp", JsonConvert.SerializeObject(value));
        File.Move(path + ".tmp", path);
    }

    private System.Collections.IEnumerator Capture(GameCommand command)
    {
        bool restoreHud = command.HideHud && PlayerTime.Available && MainGameViewModel.GetHudVisible();
        try
        {
            if (restoreHud) MainGameViewModel.SetHudVisible(false);
            yield return new WaitForEndOfFrame();
            WriteScreenshot(command);
        }
        finally { if (restoreHud) MainGameViewModel.SetHudVisible(true); }
    }

    private void WriteScreenshot(GameCommand command)
    {
        Texture2D? texture = null;
        try
        {
            if (command.Expires < DateTime.UtcNow) throw new TimeoutException("Screenshot request expired before a frame rendered.");
            if (command.Action == "encyclopedia-shot" && command.FrameAspect > 0)
            {
                var frame = ShotFrame.Fit(Screen.width, Screen.height, command.FrameAspect, command.Fov);
                texture = new Texture2D(frame.Width, frame.Height, TextureFormat.RGB24, false);
                var previous = RenderTexture.active;
                try
                {
                    RenderTexture.active = null;
                    texture.ReadPixels(new Rect(frame.X, frame.Y, frame.Width, frame.Height), 0, 0, false);
                }
                finally { RenderTexture.active = previous; }
            }
            else texture = ScreenCapture.CaptureScreenshotAsTexture();
            if (texture == null) throw new InvalidOperationException("The game has no rendered frame to capture.");
            string folder = Path.Combine(directory, "screenshots");
            Directory.CreateDirectory(folder);
            bool jpeg = command.Action == "screenshot" && command.Text == "jpeg";
            string path = Path.Combine(folder, command.Request + (jpeg ? ".jpg" : ".png"));
            File.WriteAllBytes(path, jpeg ? texture.EncodeToJPG(96) : texture.EncodeToPNG());
            Reply(command, new { ok = true, action = "screenshot", path, frame = command.Request, width = texture.width,
                height = texture.height, capturedUtc = DateTime.UtcNow, time = TimeControls.Read(), keel = KeelInterop.Read() });
        }
        catch (Exception error) { Reply(command, new { error = error.Message }); }
        finally { if (texture != null) Destroy(texture); }
    }

    private void OnDestroy()
    {
        workshop.Dispose();
        string path = Path.Combine(directory, "session.json");
        if (File.Exists(path) && File.ReadAllText(path).Contains(session)) File.Delete(path);
    }
}

internal class GameCommand
{
    internal ModActivityKind ActivityKind => Action is "click" or "double-click" or "select" or "expand" or "collapse" or "open" or "set-text" or "set-value"
        ? ModActivityKind.UiInput : ModActivityKind.GameAction;
    public string Session { get; set; } = "";
    public string Request { get; set; } = "";
    public DateTime Expires { get; set; }
    public string Action { get; set; } = "inspect";
    public string Snapshot { get; set; } = "";
    public int Id { get; set; }
    public int Depth { get; set; } = 8;
    public int Index { get; set; } = -1;
    public string Text { get; set; } = "";
    public string Setting { get; set; } = "";
    public string SettingValue { get; set; } = "";
    public bool Confirm { get; set; }
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    public string ModDirectory { get; set; } = "";
    public string PreviewDirectory { get; set; } = "";
    public bool ContentOnly { get; set; }
    public string ChangeLog { get; set; } = "";
    public string Visibility { get; set; } = "";
    public ulong[] Dependencies { get; set; } = [];
    public string[] Tags { get; set; } = [];
    public float Right { get; set; }
    public float Up { get; set; }
    public float Forward { get; set; }
    public float Pitch { get; set; }
    public float Yaw { get; set; }
    public float Distance { get; set; }
    public float Fov { get; set; }
    public int Fps { get; set; }
    public int Duration { get; set; }
    public bool HideHud { get; set; }
    public bool ShowHud { get; set; }
    public int SettleFrames { get; set; }
    public float FrameAspect { get; set; }
    public float Speed { get; set; } = 1;
    public float Value { get; set; }
}
