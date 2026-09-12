using System.Net.Http.Json;
using System.Text.Json;
using MyCardBase.Contracts;

namespace MyCardBase.Mobile;

public sealed class MobileApiClient(HttpClient httpClient)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public Task<ServerHealth?> GetHealthAsync(CancellationToken cancellationToken = default) =>
        GetAsync<ServerHealth>("api/health", cancellationToken);

    public Task<List<string>?> GetCardTypesAsync(CancellationToken cancellationToken = default) =>
        GetAsync<List<string>>("api/card-types", cancellationToken);

    public Task<List<CardLookupResult>?> SearchCardsAsync(string? cardType, string? keyword, long? locationId = null, CancellationToken cancellationToken = default)
    {
        var query = new List<string>();
        AddQuery(query, "cardType", cardType);
        AddQuery(query, "cardNameKeyword", keyword);
        AddQuery(query, "locationId", locationId?.ToString());
        var path = query.Count == 0 ? "api/cards" : $"api/cards?{string.Join("&", query)}";
        return GetAsync<List<CardLookupResult>>(path, cancellationToken);
    }

    public Task<List<CardCatalogSearchResult>?> SearchCardCatalogAsync(string searchText, CancellationToken cancellationToken = default) =>
        GetAsync<List<CardCatalogSearchResult>>($"api/card-catalog?searchText={Uri.EscapeDataString(searchText)}", cancellationToken);

    public Task<List<GroupedCardDetail>?> GetDetailsAsync(int cardNumber, int illustrationOffset, CancellationToken cancellationToken = default) =>
        GetAsync<List<GroupedCardDetail>>($"api/cards/{cardNumber}/{illustrationOffset}/details", cancellationToken);

    public Task<List<StorageLocationOption>?> GetStorageLocationsAsync(CancellationToken cancellationToken = default) =>
        GetAsync<List<StorageLocationOption>>("api/storage-locations", cancellationToken);

    public async Task UpdateQuantitiesAsync(IReadOnlyCollection<GroupedCardQuantityChange> changes, CancellationToken cancellationToken = default)
    {
        using var response = await httpClient.PatchAsJsonAsync("api/inventory/quantities", changes, JsonOptions, cancellationToken);
        await EnsureSuccessAsync(response);
    }

    public async Task MoveCardsAsync(MoveGroupedCardsRequest request, CancellationToken cancellationToken = default)
    {
        using var response = await httpClient.PostAsJsonAsync("api/inventory/move", request, JsonOptions, cancellationToken);
        await EnsureSuccessAsync(response);
    }

    public async Task<ImportCardsResult?> ImportCardAsync(ImportCardRequest request, CancellationToken cancellationToken = default)
    {
        using var response = await httpClient.PostAsJsonAsync("api/cards/import", new[] { request }, JsonOptions, cancellationToken);
        await EnsureSuccessAsync(response);
        return await response.Content.ReadFromJsonAsync<ImportCardsResult>(JsonOptions, cancellationToken);
    }

    private async Task<T?> GetAsync<T>(string path, CancellationToken cancellationToken)
    {
        HttpResponseMessage response;
        try
        {
            response = await httpClient.GetAsync(path, cancellationToken);
        }
        catch (HttpRequestException exception)
        {
            throw new InvalidOperationException(
                $"无法连接服务器（{httpClient.BaseAddress}）。如果在手机上访问，请把 ApiBaseUrl 配置为手机可访问的服务器地址，不要使用 127.0.0.1 或 localhost。",
                exception);
        }

        using (response)
        {
            await EnsureSuccessAsync(response);
            var payload = await response.Content.ReadAsStringAsync(cancellationToken);
            if (response.Content.Headers.ContentType?.MediaType?.Contains("html", StringComparison.OrdinalIgnoreCase) == true
                || payload.TrimStart().StartsWith('<'))
            {
                throw new InvalidOperationException("API 地址返回了网页而不是 JSON。请在 wwwroot/appsettings.json 中配置 MyCardBase.Server 地址。手机访问时不要使用 127.0.0.1 或 localhost。");
            }

            try
            {
                return JsonSerializer.Deserialize<T>(payload, JsonOptions);
            }
            catch (JsonException exception)
            {
                throw new InvalidOperationException("服务器返回的数据格式无效，请检查 API 地址和服务端版本。", exception);
            }
        }
    }

    private static async Task EnsureSuccessAsync(HttpResponseMessage response)
    {
        if (response.IsSuccessStatusCode) return;
        var message = $"请求失败：{(int)response.StatusCode} {response.ReasonPhrase}";
        try
        {
            var error = await response.Content.ReadFromJsonAsync<ApiError>(JsonOptions);
            if (!string.IsNullOrWhiteSpace(error?.Message)) message = error.Message;
        }
        catch (JsonException) { }
        throw new InvalidOperationException(message);
    }

    public void SetApiKey(string apiKey)
    {
        httpClient.DefaultRequestHeaders.Remove(ApiAuthenticationDefaults.HeaderName);
        httpClient.DefaultRequestHeaders.Add(ApiAuthenticationDefaults.HeaderName, apiKey);
    }

    private static void AddQuery(List<string> parts, string name, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value)) parts.Add($"{Uri.EscapeDataString(name)}={Uri.EscapeDataString(value)}");
    }
}
