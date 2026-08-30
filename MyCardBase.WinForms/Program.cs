namespace MyCardBase.WinForms;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();

        var settings = ResolveServerSettings();
        if (settings is null)
        {
            return;
        }

        var imageDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "MyCardBase",
            "Img");

        using var repository = new CardRepository(settings.GetServerUri());
        using var imageCache = new CardImageCache(imageDirectory);
        using var searchService = new YgoCardSearchService();
        using var cardDetailService = new YgoCardDetailService();

        Application.Run(new MainForm(repository, imageCache, searchService, cardDetailService));
    }

    private static ServerSettings? ResolveServerSettings()
    {
        var settings = ServerSettingsStore.Load();
        string? connectionError = null;

        if (settings is not null)
        {
            try
            {
                using var repository = new CardRepository(settings.GetServerUri());
                repository.GetServerHealth();
                return settings;
            }
            catch (Exception exception)
            {
                connectionError = $"上次保存的服务器无法连接：{exception.Message}";
            }
        }

        using var connectionForm = new ConnectionForm(settings?.ServerUrl, connectionError);
        return connectionForm.ShowDialog() == DialogResult.OK
            ? connectionForm.SelectedSettings
            : null;
    }
}
