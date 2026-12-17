using System.Collections;
using SeaPower;
using SeapowerUI.ViewModels;
using UnityEngine;

namespace SpCli.GameBridge;

// Apply the pose after the native controller, only for the frames being rendered.
// Leave the museum's own camera controller, selection and simulation running.
[DefaultExecutionOrder(32000)]
internal sealed class EncyclopediaShot : MonoBehaviour
{
    private GameCommand? pending;
    private Action<GameCommand> capture = null!;
    private Action<GameCommand, object> reply = null!;
    private Camera camera = null!;
    private ObjectBase unit = null!;
    private bool hud;
    private int remaining;
    private Vector3 position;
    private Quaternion rotation;
    private float fov;
    private bool posed;

    internal void Begin(GameCommand request, Action<GameCommand> write, Action<GameCommand, object> respond)
    {
        MenuControls.RequireConfirm(request);
        if (pending != null) throw new InvalidOperationException("Another screenshot is in progress.");
        if (request.SettleFrames is < 1 or > 120 || !(request.Distance >= 1 && request.Distance <= 100000
            && request.Fov >= 5 && request.Fov <= 120 && Math.Abs(request.Yaw) <= 360 && Math.Abs(request.Pitch) <= 89
            && Math.Abs(request.Right) <= 100000 && Math.Abs(request.Up) <= 100000 && Math.Abs(request.Forward) <= 100000))
            throw new ArgumentException("Invalid screenshot camera settings.");
        if (!EncyclopediaControls.Ready || CameraManager.Main == null)
            throw new InvalidOperationException("Screenshots require the active Encyclopedia.");
        unit = Singleton<RenderPosition>.Instance.SelectedObject;
        camera = CameraManager.Main;
        Verify(request);
        hud = MainGameViewModel.GetHudVisible();
        capture = write;
        reply = respond;
        remaining = request.SettleFrames;
        pending = request;
        try
        {
            if (hud != request.ShowHud) MainGameViewModel.SetHudVisible(request.ShowHud);
            StartCoroutine(Render(request));
        }
        catch { Restore(); throw; }
    }

    private void Verify(GameCommand request)
    {
        if (request.Expires < DateTime.UtcNow || !EncyclopediaControls.Ready || camera == null
            || CameraManager.Main != camera || !camera.isActiveAndEnabled || unit == null
            || Singleton<RenderPosition>.Instance.SelectedObject != unit || unit._obp == null
            || !string.Equals(unit.getObjectIniName(), request.Text, StringComparison.OrdinalIgnoreCase)
            || unit._obp._currentVariantReferenceIndex != request.Index)
            throw new InvalidOperationException("The Encyclopedia camera, selected unit or variant changed or was unavailable.");
    }

    private void LateUpdate()
    {
        if (pending is not { } request) return;
        try
        {
            Verify(request);
            if (!posed)
            {
                position = camera.transform.position;
                rotation = camera.transform.rotation;
                fov = camera.fieldOfView;
                posed = true;
            }
            FilmCamera.Frame(camera, unit, new Vector3(request.Right, request.Up, request.Forward),
                request.Yaw, request.Pitch, Utils.heightInMeterToUnity(request.Distance));
            SetFov(request.FrameAspect == 0 ? request.Fov :
                ShotFrame.Fit(Screen.width, Screen.height, request.FrameAspect, request.Fov).VerticalFov);
        }
        catch (Exception e) { Restore(); reply(request, new { error = e.Message }); }
    }

    private IEnumerator Render(GameCommand request)
    {
        var end = new WaitForEndOfFrame();
        while (pending == request)
        {
            yield return end;
            if (pending != request || !posed) continue;
            try
            {
                Verify(request);
                if (MainGameViewModel.GetHudVisible() != request.ShowHud)
                    throw new InvalidOperationException("HUD visibility changed during the screenshot.");
                if (--remaining == 0) capture(request);
            }
            catch (Exception e) { remaining = 0; reply(request, new { error = e.Message }); }
            finally
            {
                if (remaining == 0) Restore();
                else RestorePose();
            }
        }
    }

    private static void SetFov(float value)
    {
        // The game keeps the main and particle camera FOVs together.
        var manager = Singleton<CameraManager>.Instance;
        bool previous = manager.OverrideFOV;
        try { manager.OverrideFOV = true; manager.CameraFOV = value; }
        finally { manager.OverrideFOV = previous; }
    }

    private void RestorePose()
    {
        if (!posed) return;
        posed = false;
        if (camera == null) return;
        camera.transform.SetPositionAndRotation(position, rotation);
        if (Singleton<CameraManager>.InstanceExists() && CameraManager.Main == camera) SetFov(fov);
        else camera.fieldOfView = fov;
    }

    private void Restore()
    {
        if (pending == null) return;
        pending = null;
        try { RestorePose(); }
        finally
        {
            if (Globals._inMuseum && MainGameViewModel.GetHudVisible() != hud) MainGameViewModel.SetHudVisible(hud);
        }
    }

    private void OnDisable() => Restore();
}
