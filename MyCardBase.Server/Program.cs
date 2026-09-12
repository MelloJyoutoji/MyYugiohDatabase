using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Diagnostics;
using MyCardBase.Contracts;

namespace MyCardBase.Server;

internal static class Program
{
    private static readonly HttpClient CardCatalogClient = new();

    private static void Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            Args = args,
            ContentRootPath = AppContext.BaseDirectory
        });
        var connectionString = ResolveConnectionString(builder.Configuration);
        var apiKey = ResolveApiKey(builder.Configuration);

        var allowedOrigins = builder.Configuration
            .GetSection("Cors:AllowedOrigins")
            .GetChildren()
            .Select(section => section.Value)
            .Where(origin => !string.IsNullOrWhiteSpace(origin))
            .Cast<string>()
            .ToArray();
        builder.Services.AddCors(options => options.AddPolicy("Mobile", policy =>
        {
            if (allowedOrigins.Length > 0)
            {
                policy.WithOrigins(allowedOrigins).AllowAnyHeader().AllowAnyMethod();
            }
        }));
        builder.Services.AddSingleton(new CardRepository(connectionString));

        var app = builder.Build();

        app.UseExceptionHandler(errorApplication =>
        {
            errorApplication.Run(async context =>
            {
                var exception = context.Features.Get<IExceptionHandlerFeature>()?.Error;
                context.Response.StatusCode = exception is InvalidOperationException
                    ? StatusCodes.Status409Conflict
                    : StatusCodes.Status500InternalServerError;

                await context.Response.WriteAsJsonAsync(new ApiError(
                    exception is InvalidOperationException ? "operation_conflict" : "server_error",
                    exception?.Message ?? "服务器发生未知错误。"));
            });
        });

        app.UseCors("Mobile");
        app.Use(async (context, next) =>
        {
            if (context.Request.Path.StartsWithSegments("/api")
                && !HasValidApiKey(context.Request, apiKey))
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                await context.Response.WriteAsJsonAsync(new ApiError(
                    "unauthorized",
                    $"缺少或无效的 {ApiAuthenticationDefaults.HeaderName} 请求头。"));
                return;
            }

            await next(context);
        });

        app.MapGet("/api/health", (CardRepository repository) =>
        {
            repository.CheckConnection();
            return Results.Ok(new ServerHealth("ok", "connected", DateTimeOffset.UtcNow));
        });

        app.MapGet("/api/card-types", (CardRepository repository) =>
            Results.Ok(repository.GetCardTypes()));

        app.MapGet("/api/cards", (
            string? cardType,
            string? cardNameKeyword,
            long? locationId,
            CardRepository repository) =>
            Results.Ok(repository.GetAllCardSummaries(cardType, cardNameKeyword, locationId)));

        app.MapGet("/api/card-catalog", async (string searchText, CancellationToken cancellationToken) =>
            Results.Ok(await SearchCardCatalogAsync(searchText, cancellationToken)));

        app.MapGet("/api/cards/{cardNumber:int}/{illustrationOffset:int}", (
            int cardNumber,
            int illustrationOffset,
            CardRepository repository) =>
        {
            var card = repository.TryGetByCardNumberAndOffset(cardNumber, illustrationOffset);
            return card is null ? Results.NotFound() : Results.Ok(card);
        });

        app.MapGet("/api/cards/{cardNumber:int}/{illustrationOffset:int}/details", (
            int cardNumber,
            int illustrationOffset,
            CardRepository repository) =>
            Results.Ok(repository.GetGroupedDetails(cardNumber, illustrationOffset)));

        app.MapGet("/api/storage-locations", (CardRepository repository) =>
            Results.Ok(repository.GetStorageLocations()));

        app.MapPatch("/api/inventory/quantities", (
            IReadOnlyCollection<GroupedCardQuantityChange> changes,
            CardRepository repository) =>
        {
            repository.UpdateGroupedQuantities(changes);
            return Results.NoContent();
        });

        app.MapPost("/api/inventory/move", (
            MoveGroupedCardsRequest request,
            CardRepository repository) =>
        {
            repository.MoveGroupedCards(request);
            return Results.NoContent();
        });

        app.MapPost("/api/cards/import", (
            IReadOnlyCollection<ImportCardRequest> requests,
            CardRepository repository) =>
            Results.Ok(repository.ImportCards(requests)));

        app.MapPatch("/api/cards/type-names", (
            IReadOnlyDictionary<long, string> cardTypeNamesByCardNumber,
            CardRepository repository) =>
            Results.Ok(repository.UpdateCardTypeNames(cardTypeNamesByCardNumber)));

        app.Run();
    }

    private static async Task<IReadOnlyList<CardCatalogSearchResult>> SearchCardCatalogAsync(
        string searchText,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(searchText))
        {
            return [];
        }

        var url = $"https://ygocdb.com/api/v0/?search={Uri.EscapeDataString(searchText.Trim())}";
        using var response = await CardCatalogClient.GetAsync(url, cancellationToken);
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);

        if (!document.RootElement.TryGetProperty("result", out var resultElement)
            || resultElement.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var results = new List<CardCatalogSearchResult>();
        foreach (var item in resultElement.EnumerateArray())
        {
            if (!item.TryGetProperty("id", out var idElement) || idElement.ValueKind != JsonValueKind.Number)
            {
                continue;
            }

            var cardNumber = idElement.GetInt64();
            var displayName = GetCatalogString(item, "nwbbs_n")
                ?? GetCatalogString(item, "sc_name")
                ?? $"ID {cardNumber}";
            results.Add(new CardCatalogSearchResult(
                cardNumber,
                displayName,
                GetCatalogString(item, "jp_name"),
                GetCatalogString(item, "sc_name"),
                GetCatalogStrings(item, "types")));
        }

        return results;
    }

    private static string? GetCatalogString(JsonElement item, string propertyName)
    {
        if (!item.TryGetProperty(propertyName, out var value) || value.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        return value.ValueKind == JsonValueKind.String ? value.GetString() : value.ToString();
    }

    private static IReadOnlyList<string> GetCatalogStrings(JsonElement item, string propertyName)
    {
        if (!item.TryGetProperty(propertyName, out var value) || value.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        return value.EnumerateArray()
            .Select(element => element.ValueKind == JsonValueKind.String ? element.GetString() : element.ToString())
            .Where(entry => !string.IsNullOrWhiteSpace(entry))
            .Cast<string>()
            .ToList();
    }

    private static string ResolveConnectionString(IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("MyCardBase")
            ?? configuration["Database:ConnectionString"];

        return !string.IsNullOrWhiteSpace(connectionString)
            ? connectionString
            : throw new InvalidOperationException(
                "未配置 PostgreSQL。请设置 ConnectionStrings__MyCardBase 环境变量或 ConnectionStrings:MyCardBase 配置项。");
    }

    private static string ResolveApiKey(IConfiguration configuration)
    {
        var apiKey = configuration["Authentication:ApiKey"];
        return !string.IsNullOrWhiteSpace(apiKey)
            ? apiKey
            : throw new InvalidOperationException(
                "未配置 API Key。请设置 Authentication__ApiKey 环境变量或 Authentication:ApiKey 配置项。");
    }

    private static bool HasValidApiKey(HttpRequest request, string expectedApiKey)
    {
        if (!request.Headers.TryGetValue(ApiAuthenticationDefaults.HeaderName, out var values)
            || values.Count != 1)
        {
            return false;
        }

        var suppliedApiKey = values[0];
        if (string.IsNullOrEmpty(suppliedApiKey))
        {
            return false;
        }

        var suppliedHash = SHA256.HashData(Encoding.UTF8.GetBytes(suppliedApiKey));
        var expectedHash = SHA256.HashData(Encoding.UTF8.GetBytes(expectedApiKey));
        return CryptographicOperations.FixedTimeEquals(suppliedHash, expectedHash);
    }
}
