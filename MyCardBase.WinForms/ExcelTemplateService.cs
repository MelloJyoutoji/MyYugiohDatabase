using System.IO.Compression;
using System.Security;
using System.Xml.Linq;

namespace MyCardBase.WinForms;

internal static class ExcelTemplateService
{
    public const string CardNameHeader = "卡名(通过这个内容在https://ygocdb.com/?search={}搜索结果)";
    public const string CardTypeHeader = "卡片类型(可选, 不填则从搜索结果 types 自动提取)";
    public const string BoxCodeHeader = "盒号(box_code)";
    public const string IllustrationHeader = "插画(可选值: 原画, 异画1, 异画2....; 留空默认原画)";
    public const string RarityHeader = "罕贵(留空默认N)";
    public const string LanguageHeader = "语种(留空默认日版)";
    public const string LocationHeader = "位置";
    private const string LegacyIllustrationHeader = "插画(可选值: 原画, 异画1, 异画2....)";
    private const string LegacyRarityHeader = "罕贵";
    private const string LegacyLanguageHeader = "语种";

    private static readonly XNamespace SpreadsheetNs = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private static readonly XNamespace RelationshipsNs = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private static readonly XNamespace PackageRelationshipsNs = "http://schemas.openxmlformats.org/package/2006/relationships";

    public static void SaveTemplate(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);

        Directory.CreateDirectory(Path.GetDirectoryName(filePath)!);
        if (File.Exists(filePath))
        {
            File.Delete(filePath);
        }

        using var archive = ZipFile.Open(filePath, ZipArchiveMode.Create);
        WriteEntry(archive, "[Content_Types].xml", BuildContentTypesXml());
        WriteEntry(archive, "_rels/.rels", BuildRootRelationshipsXml());
        WriteEntry(archive, "xl/workbook.xml", BuildWorkbookXml());
        WriteEntry(archive, "xl/_rels/workbook.xml.rels", BuildWorkbookRelationshipsXml());
        WriteEntry(archive, "xl/styles.xml", BuildStylesXml());
        WriteEntry(archive, "xl/worksheets/sheet1.xml", BuildWorksheetXml());
    }

    public static IReadOnlyList<ExcelImportRow> ReadRows(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);

        using var archive = ZipFile.OpenRead(filePath);
        var worksheetPath = ResolveFirstWorksheetPath(archive);
        var sharedStrings = LoadSharedStrings(archive);

        var worksheetEntry = archive.GetEntry(worksheetPath)
            ?? throw new InvalidOperationException("Excel 文件中缺少工作表内容。");
        var worksheetDocument = LoadDocument(worksheetEntry);
        var sheetData = worksheetDocument.Root?.Element(SpreadsheetNs + "sheetData")
            ?? throw new InvalidOperationException("Excel 工作表缺少 sheetData。");

        var rows = sheetData.Elements(SpreadsheetNs + "row").ToList();
        if (rows.Count == 0)
        {
            return [];
        }

        var headerMap = ReadHeaderMap(rows[0], sharedStrings);
        EnsureRequiredHeader(headerMap, CardNameHeader);
        EnsureRequiredHeader(headerMap, CardTypeHeader);
        EnsureRequiredHeader(headerMap, BoxCodeHeader);
        EnsureRequiredHeader(headerMap, IllustrationHeader, LegacyIllustrationHeader);
        EnsureRequiredHeader(headerMap, RarityHeader, LegacyRarityHeader);
        EnsureRequiredHeader(headerMap, LanguageHeader, LegacyLanguageHeader);
        EnsureRequiredHeader(headerMap, LocationHeader);

        var result = new List<ExcelImportRow>();
        foreach (var row in rows.Skip(1))
        {
            var values = ReadRowValues(row, sharedStrings);
            var cardName = GetRequiredCellValue(values, headerMap, CardNameHeader);
            var cardType = GetRequiredCellValue(values, headerMap, CardTypeHeader);
            var boxCode = GetRequiredCellValue(values, headerMap, BoxCodeHeader);
            var illustrationType = GetRequiredCellValue(values, headerMap, IllustrationHeader, LegacyIllustrationHeader);
            var rarity = GetRequiredCellValue(values, headerMap, RarityHeader, LegacyRarityHeader);
            var language = GetRequiredCellValue(values, headerMap, LanguageHeader, LegacyLanguageHeader);
            var locationValue = GetRequiredCellValue(values, headerMap, LocationHeader);

            if (string.IsNullOrWhiteSpace(cardName) &&
                string.IsNullOrWhiteSpace(cardType) &&
                string.IsNullOrWhiteSpace(boxCode) &&
                string.IsNullOrWhiteSpace(illustrationType) &&
                string.IsNullOrWhiteSpace(rarity) &&
                string.IsNullOrWhiteSpace(language) &&
                string.IsNullOrWhiteSpace(locationValue))
            {
                continue;
            }

            result.Add(new ExcelImportRow(
                cardName.Trim(),
                cardType.Trim(),
                boxCode.Trim(),
                illustrationType.Trim(),
                rarity.Trim(),
                language.Trim(),
                locationValue.Trim()));
        }

        return result;
    }

    private static Dictionary<string, int> ReadHeaderMap(XElement headerRow, IReadOnlyList<string> sharedStrings)
    {
        var values = ReadRowValues(headerRow, sharedStrings);
        var map = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var pair in values)
        {
            var value = pair.Value.Trim();
            if (value.Length > 0 && !map.ContainsKey(value))
            {
                map[value] = pair.Key;
            }
        }

        return map;
    }

    private static Dictionary<int, string> ReadRowValues(XElement row, IReadOnlyList<string> sharedStrings)
    {
        var values = new Dictionary<int, string>();
        foreach (var cell in row.Elements(SpreadsheetNs + "c"))
        {
            var cellReference = (string?)cell.Attribute("r");
            if (string.IsNullOrWhiteSpace(cellReference))
            {
                continue;
            }

            values[GetColumnIndex(cellReference)] = GetCellValue(cell, sharedStrings);
        }

        return values;
    }

    private static void EnsureRequiredHeader(
        IReadOnlyDictionary<string, int> headerMap,
        params string[] headers)
    {
        if (TryGetHeaderIndex(headerMap, headers, out _))
        {
            return;
        }

        throw new InvalidOperationException($"Excel 缺少必填表头: {headers[0]}");
    }

    private static string GetRequiredCellValue(
        IReadOnlyDictionary<int, string> values,
        IReadOnlyDictionary<string, int> headerMap,
        params string[] headers)
    {
        if (!TryGetHeaderIndex(headerMap, headers, out var columnIndex))
        {
            return string.Empty;
        }

        return values.TryGetValue(columnIndex, out var value) ? value : string.Empty;
    }

    private static bool TryGetHeaderIndex(
        IReadOnlyDictionary<string, int> headerMap,
        IReadOnlyList<string> headers,
        out int columnIndex)
    {
        foreach (var header in headers)
        {
            if (headerMap.TryGetValue(header, out columnIndex))
            {
                return true;
            }
        }

        columnIndex = default;
        return false;
    }

    private static string GetCellValue(XElement cell, IReadOnlyList<string> sharedStrings)
    {
        var type = (string?)cell.Attribute("t");
        return type switch
        {
            "inlineStr" => string.Concat(
                cell.Element(SpreadsheetNs + "is")?
                    .Descendants(SpreadsheetNs + "t")
                    .Select(static item => item.Value)
                ?? []),
            "s" => ResolveSharedString(cell.Element(SpreadsheetNs + "v")?.Value, sharedStrings),
            _ => cell.Element(SpreadsheetNs + "v")?.Value ?? string.Empty
        };
    }

    private static string ResolveSharedString(string? rawIndex, IReadOnlyList<string> sharedStrings)
    {
        return int.TryParse(rawIndex, out var index) && index >= 0 && index < sharedStrings.Count
            ? sharedStrings[index]
            : string.Empty;
    }

    private static IReadOnlyList<string> LoadSharedStrings(ZipArchive archive)
    {
        var sharedStringsEntry = archive.GetEntry("xl/sharedStrings.xml");
        if (sharedStringsEntry is null)
        {
            return [];
        }

        var document = LoadDocument(sharedStringsEntry);
        return document.Root?
            .Elements(SpreadsheetNs + "si")
            .Select(static item => string.Concat(item.Descendants(SpreadsheetNs + "t").Select(static text => text.Value)))
            .ToList()
            ?? [];
    }

    private static string ResolveFirstWorksheetPath(ZipArchive archive)
    {
        var workbookEntry = archive.GetEntry("xl/workbook.xml")
            ?? throw new InvalidOperationException("Excel 文件中缺少 workbook.xml。");
        var workbookRelsEntry = archive.GetEntry("xl/_rels/workbook.xml.rels")
            ?? throw new InvalidOperationException("Excel 文件中缺少 workbook.xml.rels。");

        var workbookDocument = LoadDocument(workbookEntry);
        var workbookRelsDocument = LoadDocument(workbookRelsEntry);

        var firstSheet = workbookDocument.Root?
            .Element(SpreadsheetNs + "sheets")?
            .Elements(SpreadsheetNs + "sheet")
            .FirstOrDefault()
            ?? throw new InvalidOperationException("Excel 文件中没有工作表。");

        var relationId = (string?)firstSheet.Attribute(RelationshipsNs + "id")
            ?? throw new InvalidOperationException("Excel 工作表缺少关系 ID。");

        var relation = workbookRelsDocument.Root?
            .Elements(PackageRelationshipsNs + "Relationship")
            .FirstOrDefault(item => string.Equals((string?)item.Attribute("Id"), relationId, StringComparison.Ordinal))
            ?? throw new InvalidOperationException("Excel 文件中找不到工作表关系。");

        var target = (string?)relation.Attribute("Target")
            ?? throw new InvalidOperationException("Excel 工作表关系缺少 Target。");

        return NormalizeWorksheetPath(target);
    }

    private static string NormalizeWorksheetPath(string target)
    {
        var normalized = target.Replace('\\', '/');
        return normalized.StartsWith("/", StringComparison.Ordinal)
            ? normalized.TrimStart('/')
            : $"xl/{normalized.TrimStart('/')}";
    }

    private static int GetColumnIndex(string cellReference)
    {
        var columnName = new string(cellReference.TakeWhile(static character => char.IsLetter(character)).ToArray());
        var columnIndex = 0;
        foreach (var character in columnName)
        {
            columnIndex = (columnIndex * 26) + (char.ToUpperInvariant(character) - 'A' + 1);
        }

        return columnIndex;
    }

    private static XDocument LoadDocument(ZipArchiveEntry entry)
    {
        using var stream = entry.Open();
        return XDocument.Load(stream);
    }

    private static void WriteEntry(ZipArchive archive, string entryName, string content)
    {
        var entry = archive.CreateEntry(entryName, CompressionLevel.SmallestSize);
        using var stream = entry.Open();
        using var writer = new StreamWriter(stream, new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        writer.Write(content);
    }

    private static string BuildWorksheetXml()
    {
        var headers = new[]
        {
            CardNameHeader,
            CardTypeHeader,
            BoxCodeHeader,
            IllustrationHeader,
            RarityHeader,
            LanguageHeader,
            LocationHeader
        };

        var cells = string.Concat(headers.Select((header, index) =>
            $"<c r=\"{GetColumnName(index + 1)}1\" t=\"inlineStr\"><is><t xml:space=\"preserve\">{SecurityElement.Escape(header)}</t></is></c>"));

        return
            "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
            "<worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\">" +
            "<dimension ref=\"A1:G1\"/>" +
            "<sheetViews><sheetView workbookViewId=\"0\"/></sheetViews>" +
            "<sheetFormatPr defaultRowHeight=\"15\"/>" +
            "<sheetData><row r=\"1\">" +
            cells +
            "</row></sheetData>" +
            "<pageMargins left=\"0.7\" right=\"0.7\" top=\"0.75\" bottom=\"0.75\" header=\"0.3\" footer=\"0.3\"/>" +
            "</worksheet>";
    }

    private static string GetColumnName(int index)
    {
        var result = string.Empty;
        while (index > 0)
        {
            index--;
            result = (char)('A' + (index % 26)) + result;
            index /= 26;
        }

        return result;
    }

    private static string BuildStylesXml() =>
        """
        <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
        <styleSheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main">
          <fonts count="1">
            <font>
              <sz val="11"/>
              <name val="Calibri"/>
            </font>
          </fonts>
          <fills count="2">
            <fill><patternFill patternType="none"/></fill>
            <fill><patternFill patternType="gray125"/></fill>
          </fills>
          <borders count="1">
            <border><left/><right/><top/><bottom/><diagonal/></border>
          </borders>
          <cellStyleXfs count="1">
            <xf numFmtId="0" fontId="0" fillId="0" borderId="0"/>
          </cellStyleXfs>
          <cellXfs count="1">
            <xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/>
          </cellXfs>
          <cellStyles count="1">
            <cellStyle name="Normal" xfId="0" builtinId="0"/>
          </cellStyles>
        </styleSheet>
        """;

    private static string BuildWorkbookXml() =>
        """
        <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
        <workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"
                  xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships">
          <sheets>
            <sheet name="导入模板" sheetId="1" r:id="rId1"/>
          </sheets>
        </workbook>
        """;

    private static string BuildWorkbookRelationshipsXml() =>
        """
        <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
        <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
          <Relationship Id="rId1"
                        Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet"
                        Target="worksheets/sheet1.xml"/>
          <Relationship Id="rId2"
                        Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles"
                        Target="styles.xml"/>
        </Relationships>
        """;

    private static string BuildRootRelationshipsXml() =>
        """
        <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
        <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
          <Relationship Id="rId1"
                        Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument"
                        Target="xl/workbook.xml"/>
        </Relationships>
        """;

    private static string BuildContentTypesXml() =>
        """
        <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
        <Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">
          <Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>
          <Default Extension="xml" ContentType="application/xml"/>
          <Override PartName="/xl/workbook.xml"
                    ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/>
          <Override PartName="/xl/worksheets/sheet1.xml"
                    ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/>
          <Override PartName="/xl/styles.xml"
                    ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml"/>
        </Types>
        """;
}
