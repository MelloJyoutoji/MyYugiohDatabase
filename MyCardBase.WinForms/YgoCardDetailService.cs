using System.Text.Json;

namespace MyCardBase.WinForms;

internal sealed class YgoCardDetailService : IDisposable
{
    private static readonly HttpClient HttpClient = new();

    public async Task<CardTypeNameBatchResult> GetCardTypeNamesAsync(
        IReadOnlyCollection<long> cardNumbers,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(cardNumbers);

        var cardTypeNamesByCardNumber = new Dictionary<long, string>();
        var failedCardNumbers = new List<long>();

        foreach (var cardNumber in cardNumbers.Distinct().OrderBy(static number => number))
        {
            try
            {
                var cardTypeName = await GetCardTypeNameAsync(cardNumber, cancellationToken);
                if (!string.IsNullOrWhiteSpace(cardTypeName))
                {
                    cardTypeNamesByCardNumber[cardNumber] = cardTypeName;
                }
                else
                {
                    failedCardNumbers.Add(cardNumber);
                }
            }
            catch
            {
                failedCardNumbers.Add(cardNumber);
            }
        }

        return new CardTypeNameBatchResult(cardTypeNamesByCardNumber, failedCardNumbers);
    }

    private static async Task<string?> GetCardTypeNameAsync(long cardNumber, CancellationToken cancellationToken)
    {
        var requestUri = $"https://ygocdb.com/api/v0/card/{cardNumber}";
        using var response = await HttpClient.GetAsync(requestUri, cancellationToken);
        response.EnsureSuccessStatusCode();

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);

        if (!document.RootElement.TryGetProperty("text", out var textElement)
            || textElement.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        if (!textElement.TryGetProperty("types", out var typesElement))
        {
            return null;
        }

        return typesElement.ValueKind == JsonValueKind.String
            ? typesElement.GetString()?.Trim()
            : typesElement.ToString().Trim();
    }

    public void Dispose()
    {
    }
}
