namespace Watch2Gether.Shared;

static class MovieDiscovery
{
    private static readonly HashSet<string> VideoExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".3g2", ".3gp", ".asf", ".avi", ".divx", ".f4v", ".flv", ".m2ts",
        ".m2v", ".m4v", ".mkv", ".mov", ".mp4", ".mpe", ".mpeg", ".mpg",
        ".mts", ".mxf", ".ogv", ".rm", ".rmvb", ".ts", ".vob", ".webm", ".wmv"
    };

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
        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.ReparsePoint // Avoid junction and symlink loops.
        };

        return Directory.EnumerateFiles(folder, "*", options)
            .Where(path => VideoExtensions.Contains(Path.GetExtension(path)))
            .OrderBy(path => Path.GetFileName(path), StringComparer.OrdinalIgnoreCase)
            .ThenBy(path => path, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }
}
