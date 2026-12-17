namespace SpCli.GameBridge;

internal static class ShotFrame
{
    // Crop the back buffer instead of changing the user's display resolution.
    // If cropping top and bottom, widen the rendered FOV to keep the INI's vertical framing.
    internal static (int X, int Y, int Width, int Height, float VerticalFov) Fit(
        int width, int height, float aspect, float fov)
    {
        if (width <= 0 || height <= 0 || !(aspect >= 0.25f && aspect <= 4f))
            throw new ArgumentException("Invalid screenshot frame.");
        int w = Math.Min(width, Math.Max(1, (int)Math.Round(height * aspect)));
        int h = Math.Min(height, Math.Max(1, (int)Math.Round(width / aspect)));
        float vertical = h == height ? fov :
            (float)(Math.Atan(Math.Tan(fov * Math.PI / 360) * height / h) * 360 / Math.PI);
        return ((width - w) / 2, (height - h) / 2, w, h, vertical);
    }
}
