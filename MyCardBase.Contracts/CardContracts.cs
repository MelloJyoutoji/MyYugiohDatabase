namespace MyCardBase.Contracts;

public sealed record CardLookupResult(
    int CardNumber,
    int IllustrationOffset,
    int IllustrationNumber,
    string? CardName,
    int TotalQuantity,
    int JapaneseQuantity,
    int HongKongQuantity,
    int SimplifiedChineseQuantity);

public sealed record GroupedCardDetail(
    long VersionId,
    long LocationId,
    int Quantity,
    string BoxCode,
    string IllustrationType,
    string Rarity,
    string Language,
    string StorageLocation,
    decimal SampleUnitPrice,
    string? SampleRemark)
{
    public string IllustrationDisplay =>
        string.IsNullOrWhiteSpace(BoxCode)
            ? IllustrationType
            : $"{BoxCode} / {IllustrationType}";
}

public sealed record GroupedCardQuantityChange(
    long VersionId,
    long LocationId,
    string Language,
    int DesiredQuantity);

public sealed record MoveGroupedCardsRequest(
    long VersionId,
    long SourceLocationId,
    long TargetLocationId,
    string Language,
    int Quantity);

public sealed record StorageLocationOption(
    long LocationId,
    string LocationName)
{
    public override string ToString() => LocationName;
}

public sealed record ImportCardRequest(
    string CardName,
    long CardNumber,
    string CardType,
    string BoxCode,
    string Rarity,
    string IllustrationType,
    int IllustrationOffset,
    long LocationId,
    string Language,
    decimal UnitPrice);

public sealed record ImportedCardIdentity(
    long CardId,
    long CardNumber);

public sealed record CardCatalogSearchResult(
    long CardNumber,
    string DisplayName,
    string? JapaneseName,
    string? SimplifiedChineseName,
    IReadOnlyList<string> SearchTypes);

public sealed record ImportCardsResult(
    int ImportedInventoryCount,
    IReadOnlyList<ImportedCardIdentity> NewCards);

public sealed record ServerHealth(
    string Status,
    string Database,
    DateTimeOffset ServerTime);

public sealed record ApiError(
    string Error,
    string Message);
