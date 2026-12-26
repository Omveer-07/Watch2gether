static class MovieDiscovery
{
    private static readonly string[] VideoExtensions = [".mp4", ".mkv", ".avi", ".mov", ".webm"];

    public static string GetDownloadsFolder()
    {
        if (OperatingSystem.IsWindows())
        {
            // Windows stores the Downloads folder under its known folder ID, even when moved.
            const string folders = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Explorer\User Shell Folders";
            const string downloadsId = "{374DE290-123F-4565-9164-39C4925E467B}";
            if (Microsoft.Win32.Registry.GetValue(folders, downloadsId, null) is string path
                && Path.IsPathFullyQualified(path))
            {
                return path;
            }
        }

        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (string.IsNullOrEmpty(home))
        {
            throw new DirectoryNotFoundException();
        }

        return Path.Combine(home, "Downloads");
    }

    public static List<string> FindMovies(string folder)
    {
        return Directory.EnumerateFiles(folder)
            .Where(path => VideoExtensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase))
            .OrderBy(path => Path.GetFileName(path), StringComparer.OrdinalIgnoreCase)
            .ToList();
    }
}
