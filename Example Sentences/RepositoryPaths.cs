namespace Example_Sentences;

public static class RepositoryPaths
{
    /// <summary>The folder with the .sln file, so paths in appsettings.json work from anywhere.</summary>
    public static string Root()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (directory.GetFiles("*.sln").Length > 0) return directory.FullName;
            directory = directory.Parent;
        }
        return Directory.GetCurrentDirectory();
    }

    public static string Resolve(string relativePath) => Path.GetFullPath(Path.Combine(Root(), relativePath));
}
