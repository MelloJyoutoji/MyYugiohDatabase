using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace MyCardBase.WinForms;

internal sealed class CardRepository : IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly HttpClient _httpClient;

    public CardRepository(Uri serverUrl, string apiKey)
    {
        ArgumentNullException.ThrowIfNull(serverUrl);

        if (string.IsNullOrWhiteSpace(apiKey))
        {
            throw new ArgumentException("API Key 不能为空。", nameof(apiKey));
        }

        if (!serverUrl.IsAbsoluteUri || serverUrl.Scheme is not ("http" or "https"))
        {
            throw new ArgumentException("服务器地址必须是有效的 http 或 https 地址。", nameof(serverUrl));
        }

        var normalizedUrl = serverUrl.AbsoluteUri.EndsWith('/')
            ? serverUrl
            : new Uri($"{serverUrl.AbsoluteUri}/");

        _httpClient = new HttpClient
        {
            BaseAddress = normalizedUrl,
            Timeout = TimeSpan.FromSeconds(15)
        };
        _httpClient.DefaultRequestHeaders.Add(ApiAuthenticationDefaults.HeaderName, apiKey);
    }

    public ServerHealth GetServerHealth()
    {
        return Get<ServerHealth>("api/health");
    }

    public CardLookupResult? TryGetByCardNumberAndOffset(int cardNumber, int illustrationOffset)
    {
        var path = $"api/cards/{cardNumber}/{illustrationOffset}";
        using var response = Send(new HttpRequestMessage(HttpMethod.Get, path), allowNotFound: true);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        return ReadRequired<CardLookupResult>(response);
    }

    public IReadOnlyList<string> GetCardTypes()
    {
        return Get<List<string>>("api/card-types");
    }

    public IReadOnlyList<CardLookupResult> GetAllCardSummaries(
        string? cardType = null,
        string? cardNameKeyword = null,
        long? locationId = null)
    {
        var queryParts = new List<string>();
        AddQueryParameter(queryParts, "cardType", cardType);
        AddQueryParameter(queryParts, "cardNameKeyword", cardNameKeyword);
        AddQueryParameter(queryParts, "locationId", locationId?.ToString());

        var path = queryParts.Count == 0
            ? "api/cards"
            : $"api/cards?{string.Join("&", queryParts)}";

        return Get<List<CardLookupResult>>(path);
    }

    public IReadOnlyList<GroupedCardDetail> GetGroupedDetails(int cardNumber, int illustrationOffset)
    {
        return Get<List<GroupedCardDetail>>(
            $"api/cards/{cardNumber}/{illustrationOffset}/details");
    }

    public void UpdateGroupedQuantities(IReadOnlyCollection<GroupedCardQuantityChange> changes)
    {
        if (changes.Count == 0)
        {
            return;
        }

        SendJson(HttpMethod.Patch, "api/inventory/quantities", changes);
    }

    public void MoveGroupedCards(MoveGroupedCardsRequest request)
    {
        SendJson(HttpMethod.Post, "api/inventory/move", request);
    }

    public IReadOnlyList<StorageLocationOption> GetStorageLocations()
    {
        return Get<List<StorageLocationOption>>("api/storage-locations");
    }

    public ImportCardsResult ImportCard(ImportCardRequest request)
    {
        return ImportCards([request]);
    }

    public ImportCardsResult ImportCards(IReadOnlyCollection<ImportCardRequest> requests)
    {
        if (requests.Count == 0)
        {
            return new ImportCardsResult(0, []);
        }

        return SendJson<ImportCardsResult, IReadOnlyCollection<ImportCardRequest>>(
            HttpMethod.Post,
            "api/cards/import",
            requests);
    }

    public int UpdateCardTypeNames(IReadOnlyDictionary<long, string> cardTypeNamesByCardNumber)
    {
        if (cardTypeNamesByCardNumber.Count == 0)
        {
            return 0;
        }

        return SendJson<int, IReadOnlyDictionary<long, string>>(
            HttpMethod.Patch,
            "api/cards/type-names",
            cardTypeNamesByCardNumber);
    }

    private T Get<T>(string path)
    {
        using var response = Send(new HttpRequestMessage(HttpMethod.Get, path));
        return ReadRequired<T>(response);
    }

    private void SendJson<TRequest>(HttpMethod method, string path, TRequest request)
    {
        using var message = new HttpRequestMessage(method, path)
        {
            Content = JsonContent.Create(request, options: JsonOptions)
        };
        using var response = Send(message);
    }

    private TResponse SendJson<TResponse, TRequest>(HttpMethod method, string path, TRequest request)
    {
        using var message = new HttpRequestMessage(method, path)
        {
            Content = JsonContent.Create(request, options: JsonOptions)
        };
        using var response = Send(message);
        return ReadRequired<TResponse>(response);
    }

    private HttpResponseMessage Send(HttpRequestMessage request, bool allowNotFound = false)
    {
        try
        {
            var response = _httpClient.Send(request);
            if (response.IsSuccessStatusCode || allowNotFound && response.StatusCode == HttpStatusCode.NotFound)
            {
                return response;
            }

            var errorMessage = ReadErrorMessage(response);
            response.Dispose();
            throw new InvalidOperationException(errorMessage);
        }
        catch (TaskCanceledException exception)
        {
            throw new InvalidOperationException("连接服务器超时，请检查朋友电脑和 Tailscale 是否在线。", exception);
        }
        catch (HttpRequestException exception)
        {
            throw new InvalidOperationException(
                $"无法连接 MyCardBase 服务器：{exception.Message}",
                exception);
        }
    }

    private static T ReadRequired<T>(HttpResponseMessage response)
    {
        var value = response.Content
            .ReadFromJsonAsync<T>(JsonOptions)
            .GetAwaiter()
            .GetResult();

        return value ?? throw new InvalidOperationException("服务器返回了空响应。");
    }

    private static string ReadErrorMessage(HttpResponseMessage response)
    {
        var content = response.Content.ReadAsStringAsync().GetAwaiter().GetResult();
        if (!string.IsNullOrWhiteSpace(content))
        {
            try
            {
                var error = JsonSerializer.Deserialize<ApiError>(content, JsonOptions);
                if (!string.IsNullOrWhiteSpace(error?.Message))
                {
                    return error.Message;
                }
            }
            catch (JsonException)
            {
            }
        }

        return $"服务器请求失败：{(int)response.StatusCode} {response.ReasonPhrase}";
    }

    private static void AddQueryParameter(List<string> parts, string name, string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return;
        }

        parts.Add($"{Uri.EscapeDataString(name)}={Uri.EscapeDataString(value)}");
    }

    public void Dispose()
    {
        _httpClient.Dispose();
    }
}
