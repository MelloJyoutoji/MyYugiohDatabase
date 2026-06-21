using System.Text.Json;

namespace MyCardBase.WinForms;

internal sealed class YgoCardSearchService : IDisposable
{
    private static readonly HttpClient HttpClient = new();

    public async Task<IReadOnlyList<YgoSearchCard>> SearchAsync(string searchText, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(searchText))
        {
            return [];
        }

        var url = $"https://ygocdb.com/api/v0/?search={Uri.EscapeDataString(searchText.Trim())}";

        using var response = await HttpClient.GetAsync(url, cancellationToken);
        response.EnsureSuccessStatusCode();

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);

        if (!document.RootElement.TryGetProperty("result", out var resultElement) || resultElement.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var cards = new List<YgoSearchCard>();
        foreach (var item in resultElement.EnumerateArray())
        {
            if (!item.TryGetProperty("id", out var idElement) || idElement.ValueKind != JsonValueKind.Number)
            {
                continue;
            }

            var id = idElement.GetInt64();
            var nwbbsName = GetString(item, "nwbbs_n");
            var jpName = GetString(item, "jp_name");
            var scName = GetString(item, "sc_name");
            var searchTypes = GetStringList(item, "types");
            var displayName = string.IsNullOrWhiteSpace(nwbbsName)
                ? (string.IsNullOrWhiteSpace(scName) ? $"ID {id}" : scName!)
                : nwbbsName!;

            cards.Add(new YgoSearchCard(id, displayName, nwbbsName, jpName, scName, searchTypes));
        }

        return cards;
    }

    private static string? GetString(JsonElement item, string propertyName)
    {
        if (!item.TryGetProperty(propertyName, out var value) || value.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        return value.ValueKind == JsonValueKind.String ? value.GetString() : value.ToString();
    }

    private static IReadOnlyList<string> GetStringList(JsonElement item, string propertyName)
    {
        if (!item.TryGetProperty(propertyName, out var value) || value.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var result = new List<string>();
        foreach (var element in value.EnumerateArray())
        {
            var entry = element.ValueKind == JsonValueKind.String ? element.GetString() : element.ToString();
            if (!string.IsNullOrWhiteSpace(entry))
            {
                result.Add(entry);
            }
        }

        return result;
    }

    public void Dispose()
    {
    }
}
