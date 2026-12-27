namespace MACleaner.Services;

public static class FormatHelper
{
    public static string FormatBytes(long bytes)
    {
        if (bytes <= 0) return "0 B";
        string[] units = ["B", "KB", "MB", "GB", "TB"];
        double value = bytes;
        int unitIndex = 0;
        while (value >= 1024.0 && unitIndex < units.Length - 1)
        {
            value /= 1024.0;
            unitIndex++;
        }
        return unitIndex >= 3
            ? $"{value:0.00} {units[unitIndex]}"
            : unitIndex >= 2
                ? $"{value:0.0} {units[unitIndex]}"
                : $"{value:0} {units[unitIndex]}";
    }
}
