namespace MyCardBase.WinForms;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();

        var appRoot = ResolveAppRoot();
        var databasePath = Path.Combine(appRoot, "card_collection.db");
        var imageDirectory = Path.Combine(appRoot, "Img");

        using var repository = new CardRepository(databasePath);
        using var imageCache = new CardImageCache(imageDirectory);
        using var searchService = new YgoCardSearchService();

        Application.Run(new MainForm(repository, imageCache, searchService));
    }

    private static string ResolveAppRoot()
    {
        var candidateDirectories = new[]
        {
            AppContext.BaseDirectory,
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..")),
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..")),
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..")),
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..")),
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."))
        };

        foreach (var directory in candidateDirectories.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (File.Exists(Path.Combine(directory, "card_collection.db")))
            {
                return directory;
            }
        }

        throw new FileNotFoundException("未找到 card_collection.db，请确认数据库文件位于应用目录或其上级目录。");
    }
}
