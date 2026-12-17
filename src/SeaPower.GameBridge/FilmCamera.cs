using SeaPower;
using UnityEngine;

namespace SpCli.GameBridge;

[DefaultExecutionOrder(32000)]
internal class FilmCamera : MonoBehaviour
{
    private ObjectBase? ship;
    private GameObject? pivot;
    private Camera? camera;
    private float originalFov;
    private Vector3 focusMeters;
    private float yaw, pitch, distance, fov;

    internal object Follow(GameCommand command)
    {
        if (!Singleton<SceneCreator>.InstanceExists() || !PlayerTime.Available ||
            !Singleton<SceneCreator>.Instance.ObjectsByPvKey.TryGetValue(command.Text, out var target) || target == null)
            throw new ArgumentException("Use a vessel or aircraft mission key, such as Taskforce1Vessel1, in an active mission.");
        if (Singleton<CameraManager>.Instance.getCurrentCamera() is not FollowCamera)
            throw new InvalidOperationException("Switch to the 3D follow camera first.");
        if (pivot == null)
        {
            camera = CameraManager.Main;
            originalFov = camera.fieldOfView;
            pivot = new GameObject("CLI camera pivot");
            pivot.transform.position = target.transform.position;
            Singleton<RenderPosition>.Instance.switchToPivot(pivot);
        }
        ship = target;
        focusMeters = new Vector3(command.Right, command.Up, command.Forward);
        yaw = command.Yaw;
        pitch = command.Pitch;
        distance = Utils.heightInMeterToUnity(command.Distance);
        fov = command.Fov;
        LateUpdate();
        return new { ok = true, following = command.Text };
    }

    private void LateUpdate()
    {
        if (pivot == null) return;
        if (ship == null || camera == null || !PlayerTime.Available) { Release(); return; }
        Frame(camera, ship, focusMeters, yaw, pitch, distance, pivot);
        camera.fieldOfView = fov;
    }

    internal static void Frame(Camera camera, ObjectBase ship, Vector3 focusMeters, float yaw, float pitch, float distance, GameObject? pivot = null)
    {
        var heading = Quaternion.Euler(0, ship.Heading.Value, 0);
        var focus = ship.transform.position + heading * (focusMeters * Utils.heightInMeterToUnity(1));
        var rotation = heading * Quaternion.Euler(pitch, yaw, 0);
        if (pivot != null) pivot.transform.position = focus;
        camera.transform.SetPositionAndRotation(focus - rotation * Vector3.forward * distance, rotation);
    }

    internal void Release()
    {
        if (pivot == null) return;
        if (camera != null) camera.fieldOfView = originalFov;
        if (Singleton<RenderPosition>.InstanceExists()) Singleton<RenderPosition>.Instance.releasePivot();
        Destroy(pivot);
        pivot = null;
        ship = null;
    }

    private void OnDestroy() => Release();
}
