using System.Collections;
using Newtonsoft.Json;
using SeaPower;
using SeapowerUI.ViewModels;
using UnityEngine;

namespace SpCli.GameBridge;

internal class FilmCapture : MonoBehaviour
{
    private string? folder;
    private bool hud;
    private int originalRate, frames, fps;
    private Texture2D? pixels;
    private Coroutine? capture;

    internal object Begin(GameCommand command, string directory)
    {
        if (folder != null) throw new InvalidOperationException("A recording is already in progress.");
        if (!PlayerTime.Available || GameTime.IsPaused() || GameTime.TimeCompression != 1)
            throw new InvalidOperationException("Recording needs an active, unpaused mission running at 1x.");
        if (command.Fps is < 1 or > 60 || command.Duration is < 1 or > 3600 || !Guid.TryParseExact(command.Text, "N", out _))
            throw new ArgumentException("Invalid recording settings.");
        string output = Path.Combine(directory, "recordings", command.Text);
        Directory.CreateDirectory(output);
        hud = MainGameViewModel.GetHudVisible();
        originalRate = Time.captureFramerate;
        folder = output;
        fps = command.Fps;
        frames = 0;
        try
        {
            if (!command.ShowHud) MainGameViewModel.SetHudVisible(false);
            Time.captureFramerate = fps;
            pixels = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false);
            capture = StartCoroutine(Frames(command.Duration * fps));
        }
        catch (Exception ex) { Finish(ex.Message); throw; }
        return new { ok = true, folder = output };
    }

    private IEnumerator Frames(int limit)
    {
        var end = new WaitForEndOfFrame();
        while (frames < limit)
        {
            yield return end;
            try
            {
                if (!PlayerTime.Available || GameTime.IsPaused() || GameTime.TimeCompression != 1)
                    throw new InvalidOperationException("Mission ended, paused or changed speed during recording.");
                if (pixels!.width != Screen.width || pixels.height != Screen.height)
                    throw new InvalidOperationException("Game resolution changed during recording.");
                var previous = RenderTexture.active;
                try
                {
                    RenderTexture.active = null;
                    pixels.ReadPixels(new Rect(0, 0, pixels.width, pixels.height), 0, 0, false);
                }
                finally { RenderTexture.active = previous; }
                File.WriteAllBytes(Path.Combine(folder!, $"frame-{frames:D6}.jpg"), pixels.EncodeToJPG(90));
                frames++;
            }
            catch (Exception ex) { Finish(ex.Message); yield break; }
        }
        Finish(null);
    }

    internal object Stop(string token)
    {
        if (folder == null || token.Length > 0 && Path.GetFileName(folder) != token)
            return new { stopped = false };
        if (capture != null) StopCoroutine(capture);
        Finish(null);
        return new { stopped = true, frames };
    }

    private void Finish(string? error)
    {
        if (folder == null) return;
        string receipt = Path.Combine(folder, "finished.json");
        folder = null;
        capture = null;
        Time.captureFramerate = originalRate;
        MainGameViewModel.SetHudVisible(hud);
        if (pixels != null) Destroy(pixels);
        pixels = null;
        File.WriteAllText(receipt + ".tmp", JsonConvert.SerializeObject(new { frames, fps, error }));
        File.Move(receipt + ".tmp", receipt);
    }

    private void OnDestroy() => Finish("Game bridge stopped.");
}
