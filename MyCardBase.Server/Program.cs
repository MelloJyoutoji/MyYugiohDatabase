using Microsoft.AspNetCore.Diagnostics;
using MyCardBase.Contracts;

namespace MyCardBase.Server;

internal static class Program
{
    private static void Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            Args = args,
            ContentRootPath = AppContext.BaseDirectory
        });
        var connectionString = ResolveConnectionString(builder.Configuration);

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
            CardRepository repository) =>
            Results.Ok(repository.GetAllCardSummaries(cardType, cardNameKeyword)));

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

    private static string ResolveConnectionString(IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("MyCardBase")
            ?? configuration["Database:ConnectionString"];

        return !string.IsNullOrWhiteSpace(connectionString)
            ? connectionString
            : throw new InvalidOperationException(
                "未配置 PostgreSQL。请设置 ConnectionStrings__MyCardBase 环境变量或 ConnectionStrings:MyCardBase 配置项。");
    }
}
