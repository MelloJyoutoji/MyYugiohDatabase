using System.Text.Json;

namespace MyCardBase.WinForms;

internal sealed record ServerSettings(string ServerUrl)
{
    public Uri GetServerUri()
    {
        var normalizedUrl = NormalizeServerUrl(ServerUrl);
        if (!Uri.TryCreate(normalizedUrl, UriKind.Absolute, out var uri)
            || uri.Scheme is not ("http" or "https"))
        {
            throw new InvalidOperationException("请输入有效的服务器地址，例如 http://friend-server:5080。");
        }

        return uri;
    }

    public static string NormalizeServerUrl(string serverUrl)
    {
        var value = serverUrl.Trim();
        if (value.Length == 0)
        {
            return value;
        }

        if (!value.Contains("://", StringComparison.Ordinal))
        {
            value = $"http://{value}";
        }

        return value.TrimEnd('/');
    }
}

internal static class ServerSettingsStore
{
    private const string DefaultServerUrl = "http://127.0.0.1:5080";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true
    };

    public static string SettingsPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "MyCardBase",
        "settings.json");

    public static ServerSettings? Load()
    {
        var environmentServerUrl = Environment.GetEnvironmentVariable("MYCARDBASE_SERVER_URL");
        if (!string.IsNullOrWhiteSpace(environmentServerUrl))
        {
            return new ServerSettings(ServerSettings.NormalizeServerUrl(environmentServerUrl));
        }

        if (!File.Exists(SettingsPath))
        {
            return new ServerSettings(DefaultServerUrl);
        }

        try
        {
            var json = File.ReadAllText(SettingsPath);
            return JsonSerializer.Deserialize<ServerSettings>(json, JsonOptions);
        }
        catch (JsonException)
        {
            return new ServerSettings(DefaultServerUrl);
        }
        catch (IOException)
        {
            return new ServerSettings(DefaultServerUrl);
        }
    }

    public static void Save(ServerSettings settings)
    {
        var directory = Path.GetDirectoryName(SettingsPath)
            ?? throw new InvalidOperationException("无法确定设置文件目录。");
        Directory.CreateDirectory(directory);

        var normalizedSettings = new ServerSettings(
            ServerSettings.NormalizeServerUrl(settings.ServerUrl));
        File.WriteAllText(
            SettingsPath,
            JsonSerializer.Serialize(normalizedSettings, JsonOptions));
    }
}
