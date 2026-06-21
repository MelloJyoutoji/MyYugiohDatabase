namespace MyCardBase.WinForms;

internal sealed record CardLookupResult(
    int CardNumber,
    int IllustrationOffset,
    int IllustrationNumber,
    string? CardName,
    int TotalQuantity);

internal sealed record GroupedCardDetail(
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

internal sealed record GroupedCardQuantityChange(
    long VersionId,
    long LocationId,
    string Language,
    int DesiredQuantity);

internal sealed record MoveGroupedCardsRequest(
    long VersionId,
    long SourceLocationId,
    long TargetLocationId,
    string Language,
    int Quantity);

internal sealed record CardTileControls(
    Panel Container,
    PictureBox PictureBox,
    Label TitleLabel,
    Label QuantityLabel);

internal sealed record CardTypeFilterOption(
    string? TypeName,
    string DisplayName)
{
    public override string ToString() => DisplayName;
}

internal sealed record StorageLocationOption(
    long LocationId,
    string LocationName)
{
    public override string ToString() => LocationName;
}

internal sealed record ImportCardRequest(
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

internal sealed record YgoSearchCard(
    long Id,
    string DisplayName,
    string? NwbbsName,
    string? JpName,
    string? ScName,
    IReadOnlyList<string> SearchTypes)
{
    public override string ToString()
    {
        var names = new List<string> { DisplayName };
        if (!string.IsNullOrWhiteSpace(JpName))
        {
            names.Add(JpName);
        }

        if (!string.IsNullOrWhiteSpace(ScName) && !string.Equals(ScName, DisplayName, StringComparison.Ordinal))
        {
            names.Add(ScName);
        }

        return $"{Id} | {string.Join(" | ", names)}";
    }
}

internal sealed record ExcelImportRow(
    string CardName,
    string CardType,
    string BoxCode,
    string IllustrationType,
    string Rarity,
    string Language,
    string LocationValue);
