namespace MyCardBase.WinForms;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();

        var apiKey = Environment.GetEnvironmentVariable("MYCARDBASE_API_KEY");
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            MessageBox.Show(
                "未配置 API Key。请设置 MYCARDBASE_API_KEY 用户环境变量后重新启动。",
                "MyCardBase",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
            return;
        }

        var settings = ResolveServerSettings(apiKey);
        if (settings is null)
        {
            return;
        }

        var imageDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "MyCardBase",
            "Img");

        using var repository = new CardRepository(settings.GetServerUri(), apiKey);
        using var imageCache = new CardImageCache(imageDirectory);
        using var searchService = new YgoCardSearchService();
        using var cardDetailService = new YgoCardDetailService();

        Application.Run(new MainForm(repository, imageCache, searchService, cardDetailService));
    }

    private static ServerSettings? ResolveServerSettings(string apiKey)
    {
        var settings = ServerSettingsStore.Load();
        string? connectionError = null;

        if (settings is not null)
        {
            try
            {
                using var repository = new CardRepository(settings.GetServerUri(), apiKey);
                repository.GetServerHealth();
                return settings;
            }
            catch (Exception exception)
            {
                connectionError = $"上次保存的服务器无法连接：{exception.Message}";
            }
        }

        using var connectionForm = new ConnectionForm(apiKey, settings?.ServerUrl, connectionError);
        return connectionForm.ShowDialog() == DialogResult.OK
            ? connectionForm.SelectedSettings
            : null;
    }
}
