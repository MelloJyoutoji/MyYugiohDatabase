namespace MyCardBase.WinForms;

internal sealed record CardTileControls(
    Panel Container,
    PictureBox PictureBox,
    Label TitleLabel,
    Label QuantityLabel);

internal sealed record CardTypeFilterOption(
    string? TypeName,
    string DisplayName,
    long? LocationId = null,
    bool IsSeparator = false)
{
    public override string ToString() => DisplayName;
}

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

internal sealed record CardTypeNameBatchResult(
    IReadOnlyDictionary<long, string> CardTypeNamesByCardNumber,
    IReadOnlyList<long> FailedCardNumbers);

internal sealed record ExcelImportRow(
    string CardName,
    string CardType,
    string BoxCode,
    string IllustrationType,
    string Rarity,
    string Language,
    string LocationValue);
