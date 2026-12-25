using System.Drawing;

namespace YiDaZi.Services;

public static class ScreenSelectionGeometry
{
    public static Rectangle? Normalize(
        int startX,
        int startY,
        int endX,
        int endY,
        int minimumWidth,
        int minimumHeight)
    {
        var left = Math.Min(startX, endX);
        var top = Math.Min(startY, endY);
        var width = Math.Abs(endX - startX);
        var height = Math.Abs(endY - startY);
        return width < minimumWidth || height < minimumHeight
            ? null
            : new Rectangle(left, top, width, height);
    }

    public static bool ExceedsDragThreshold(
        int startX,
        int startY,
        int currentX,
        int currentY,
        int thresholdPixels)
    {
        var threshold = Math.Max(1, thresholdPixels);
        return Math.Abs(currentX - startX) >= threshold ||
               Math.Abs(currentY - startY) >= threshold;
    }

    public static int ScaleThresholdForDpi(int logicalPixels, double dpiScale)
    {
        return Math.Max(1, (int)Math.Round(logicalPixels * Math.Max(1d, dpiScale)));
    }
}
