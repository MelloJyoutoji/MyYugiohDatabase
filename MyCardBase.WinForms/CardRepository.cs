using Microsoft.Data.Sqlite;

namespace MyCardBase.WinForms;

internal sealed class CardRepository : IDisposable
{
    private readonly string _readConnectionString;
    private readonly string _writeConnectionString;

    public CardRepository(string databasePath)
    {
        if (!File.Exists(databasePath))
        {
            throw new FileNotFoundException($"找不到数据库文件: {databasePath}", databasePath);
        }

        _readConnectionString = new SqliteConnectionStringBuilder
        {
            DataSource = databasePath,
            Mode = SqliteOpenMode.ReadOnly
        }.ToString();

        _writeConnectionString = new SqliteConnectionStringBuilder
        {
            DataSource = databasePath,
            Mode = SqliteOpenMode.ReadWrite
        }.ToString();
    }

    public CardLookupResult? TryGetByCardNumberAndOffset(int cardNumber, int illustrationOffset)
    {
        const string sql = """
            SELECT
                c.card_number,
                COALESCE(v.illustration_offset, @illustration_offset) AS illustration_offset,
                c.card_number + COALESCE(v.illustration_offset, @illustration_offset) AS illustration_number,
                c.card_name,
                COUNT(l.lot_id) AS total_quantity
            FROM cards AS c
            LEFT JOIN card_versions AS v
              ON v.card_id = c.card_id
             AND v.illustration_offset = @illustration_offset
            LEFT JOIN inventory_lots AS l
              ON l.version_id = v.version_id
            WHERE c.card_number = @card_number
            GROUP BY c.card_number, c.card_name, v.illustration_offset
            ORDER BY v.version_id
            LIMIT 1;
            """;

        using var connection = CreateReadConnection();
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.Parameters.AddWithValue("@card_number", cardNumber);
        command.Parameters.AddWithValue("@illustration_offset", illustrationOffset);

        using var reader = command.ExecuteReader();
        if (!reader.Read())
        {
            return null;
        }

        return new CardLookupResult(
            reader.GetInt32(0),
            reader.GetInt32(1),
            reader.GetInt32(2),
            reader.IsDBNull(3) ? null : reader.GetString(3),
            reader.GetInt32(4));
    }

    public IReadOnlyList<string> GetCardTypes()
    {
        const string sql = """
            SELECT type_name
            FROM card_types
            WHERE type_name IS NOT NULL
              AND TRIM(type_name) <> ''
            ORDER BY type_id;
            """;

        var result = new List<string>();

        using var connection = CreateReadConnection();
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = sql;

        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            result.Add(reader.GetString(0));
        }

        return result;
    }

    public IReadOnlyList<CardLookupResult> GetAllCardSummaries(string? cardType = null, string? cardNameKeyword = null)
    {
        const string sql = """
            SELECT
                c.card_number,
                v.illustration_offset,
                c.card_number + v.illustration_offset AS illustration_number,
                c.card_name,
                COUNT(l.lot_id) AS total_quantity
            FROM card_versions AS v
            JOIN cards AS c
              ON v.card_id = c.card_id
            LEFT JOIN card_types AS ct
              ON CAST(c.card_type AS TEXT) = CAST(ct.type_id AS TEXT)
              OR c.card_type = ct.type_name
            LEFT JOIN inventory_lots AS l
              ON l.version_id = v.version_id
            WHERE (
                    @card_type IS NULL
                 OR c.card_type = @card_type
                 OR ct.type_name = @card_type
                  )
              AND (
                    @card_name_keyword IS NULL
                 OR c.card_name LIKE '%' || @card_name_keyword || '%'
                  )
            GROUP BY c.card_number, v.illustration_offset, c.card_name
            ORDER BY c.card_number, v.illustration_offset;
            """;

        var result = new List<CardLookupResult>();

        using var connection = CreateReadConnection();
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.Parameters.AddWithValue("@card_type", (object?)cardType ?? DBNull.Value);
        command.Parameters.AddWithValue("@card_name_keyword", (object?)cardNameKeyword ?? DBNull.Value);

        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            result.Add(new CardLookupResult(
                reader.GetInt32(0),
                reader.GetInt32(1),
                reader.GetInt32(2),
                reader.IsDBNull(3) ? null : reader.GetString(3),
                reader.GetInt32(4)));
        }

        return result;
    }

    public IReadOnlyList<GroupedCardDetail> GetGroupedDetails(int cardNumber, int illustrationOffset)
    {
        const string sql = """
            SELECT
                v.version_id,
                s.location_id,
                COUNT(l.lot_id) AS quantity,
                v.box_code,
                v.illustration_type,
                v.rarity,
                l.language,
                s.location_name,
                COALESCE(MIN(l.unit_price), 0) AS sample_unit_price,
                MIN(l.remark) AS sample_remark
            FROM inventory_lots AS l
            JOIN card_versions AS v
              ON l.version_id = v.version_id
            JOIN cards AS c
              ON v.card_id = c.card_id
            JOIN storage_locations AS s
              ON l.location_id = s.location_id
            WHERE c.card_number = @card_number
              AND v.illustration_offset = @illustration_offset
            GROUP BY v.version_id, s.location_id, v.box_code, v.illustration_type, v.rarity, l.language, s.location_name
            ORDER BY v.box_code, v.illustration_type, v.rarity, l.language, s.location_name;
            """;

        var result = new List<GroupedCardDetail>();

        using var connection = CreateReadConnection();
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.Parameters.AddWithValue("@card_number", cardNumber);
        command.Parameters.AddWithValue("@illustration_offset", illustrationOffset);

        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            result.Add(new GroupedCardDetail(
                reader.GetInt64(0),
                reader.GetInt64(1),
                reader.GetInt32(2),
                reader.GetString(3),
                reader.GetString(4),
                reader.GetString(5),
                reader.GetString(6),
                reader.GetString(7),
                reader.GetDecimal(8),
                reader.IsDBNull(9) ? null : reader.GetString(9)));
        }

        return result;
    }

    public void UpdateGroupedQuantities(IReadOnlyCollection<GroupedCardQuantityChange> changes)
    {
        if (changes.Count == 0)
        {
            return;
        }

        using var connection = CreateWriteConnection();
        connection.Open();

        using var transaction = connection.BeginTransaction();

        foreach (var change in changes)
        {
            if (change.DesiredQuantity < 0)
            {
                throw new InvalidOperationException("数量不能小于 0。");
            }

            var samples = GetInventorySamples(
                connection,
                transaction,
                change.VersionId,
                change.LocationId,
                change.Language);

            var currentQuantity = samples.Count;
            if (change.DesiredQuantity == currentQuantity)
            {
                continue;
            }

            if (change.DesiredQuantity < currentQuantity)
            {
                DeleteInventoryLots(
                    connection,
                    transaction,
                    samples
                        .Take(currentQuantity - change.DesiredQuantity)
                        .Select(sample => sample.LotId)
                        .ToArray());
                continue;
            }

            var template = samples.FirstOrDefault()
                ?? throw new InvalidOperationException("无法新增数量：没有找到现有记录作为模板。");

            var quantityToAdd = change.DesiredQuantity - currentQuantity;
            for (var index = 0; index < quantityToAdd; index++)
            {
                InsertInventoryLot(
                    connection,
                    transaction,
                    template.VersionId,
                    template.LocationId,
                    template.Language,
                    template.UnitPrice,
                    template.Remark);
            }
        }

        transaction.Commit();
    }

    public void MoveGroupedCards(MoveGroupedCardsRequest request)
    {
        if (request.Quantity <= 0)
        {
            throw new InvalidOperationException("移动数量必须大于 0。");
        }

        if (request.SourceLocationId == request.TargetLocationId)
        {
            throw new InvalidOperationException("目标位置不能与当前位置相同。");
        }

        using var connection = CreateWriteConnection();
        connection.Open();

        using var transaction = connection.BeginTransaction();

        var samples = GetInventorySamples(
            connection,
            transaction,
            request.VersionId,
            request.SourceLocationId,
            request.Language);

        if (samples.Count < request.Quantity)
        {
            throw new InvalidOperationException("可移动数量不足，数据库可能已经被其他操作修改。");
        }

        var selectedSamples = samples.Take(request.Quantity).ToArray();

        DeleteInventoryLots(
            connection,
            transaction,
            selectedSamples.Select(sample => sample.LotId).ToArray());

        foreach (var sample in selectedSamples)
        {
            InsertInventoryLot(
                connection,
                transaction,
                sample.VersionId,
                request.TargetLocationId,
                sample.Language,
                sample.UnitPrice,
                sample.Remark);
        }

        transaction.Commit();
    }

    public IReadOnlyList<StorageLocationOption> GetStorageLocations()
    {
        const string sql = """
            SELECT location_id, location_name
            FROM storage_locations
            ORDER BY location_name;
            """;

        var result = new List<StorageLocationOption>();

        using var connection = CreateReadConnection();
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = sql;

        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            result.Add(new StorageLocationOption(
                reader.GetInt64(0),
                reader.GetString(1)));
        }

        return result;
    }

    public void ImportCard(ImportCardRequest request)
    {
        ImportCards([request]);
    }

    public void ImportCards(IReadOnlyCollection<ImportCardRequest> requests)
    {
        if (requests.Count == 0)
        {
            return;
        }

        using var connection = CreateWriteConnection();
        connection.Open();

        using var transaction = connection.BeginTransaction();

        foreach (var request in requests)
        {
            var cardId = EnsureCard(connection, transaction, request.CardName, request.CardNumber, request.CardType);
            var versionId = EnsureCardVersion(
                connection,
                transaction,
                cardId,
                request.BoxCode,
                request.Rarity,
                request.IllustrationType,
                request.IllustrationOffset);

            using var insertInventory = connection.CreateCommand();
            insertInventory.Transaction = transaction;
            insertInventory.CommandText = """
                INSERT INTO inventory_lots (
                    version_id,
                    location_id,
                    language,
                    unit_price
                ) VALUES (
                    @version_id,
                    @location_id,
                    @language,
                    @unit_price
                );
                """;
            insertInventory.Parameters.AddWithValue("@version_id", versionId);
            insertInventory.Parameters.AddWithValue("@location_id", request.LocationId);
            insertInventory.Parameters.AddWithValue("@language", request.Language);
            insertInventory.Parameters.AddWithValue("@unit_price", request.UnitPrice);
            insertInventory.ExecuteNonQuery();
        }

        transaction.Commit();
    }

    private static long EnsureCard(
        SqliteConnection connection,
        SqliteTransaction transaction,
        string cardName,
        long cardNumber,
        string cardType)
    {
        using var selectCommand = connection.CreateCommand();
        selectCommand.Transaction = transaction;
        selectCommand.CommandText = """
            SELECT card_id, card_type
            FROM cards
            WHERE card_number = @card_number;
            """;
        selectCommand.Parameters.AddWithValue("@card_number", cardNumber);

        using var reader = selectCommand.ExecuteReader();
        if (reader.Read())
        {
            var cardId = reader.GetInt64(0);
            var existingCardType = reader.IsDBNull(1) ? null : reader.GetString(1);
            if (string.IsNullOrWhiteSpace(existingCardType) && !string.IsNullOrWhiteSpace(cardType))
            {
                using var updateCommand = connection.CreateCommand();
                updateCommand.Transaction = transaction;
                updateCommand.CommandText = """
                    UPDATE cards
                    SET card_type = @card_type
                    WHERE card_id = @card_id;
                    """;
                updateCommand.Parameters.AddWithValue("@card_type", cardType);
                updateCommand.Parameters.AddWithValue("@card_id", cardId);
                updateCommand.ExecuteNonQuery();
            }

            return cardId;
        }

        using var insertCommand = connection.CreateCommand();
        insertCommand.Transaction = transaction;
        insertCommand.CommandText = """
            INSERT INTO cards (card_name, card_number, card_type)
            VALUES (@card_name, @card_number, @card_type);
            SELECT last_insert_rowid();
            """;
        insertCommand.Parameters.AddWithValue("@card_name", cardName);
        insertCommand.Parameters.AddWithValue("@card_number", cardNumber);
        insertCommand.Parameters.AddWithValue("@card_type", cardType);

        return (long)(insertCommand.ExecuteScalar() ?? throw new InvalidOperationException("插入 cards 失败。"));
    }

    private static long EnsureCardVersion(
        SqliteConnection connection,
        SqliteTransaction transaction,
        long cardId,
        string boxCode,
        string rarity,
        string illustrationType,
        int illustrationOffset)
    {
        using var selectCommand = connection.CreateCommand();
        selectCommand.Transaction = transaction;
        selectCommand.CommandText = """
            SELECT version_id
            FROM card_versions
            WHERE card_id = @card_id
              AND box_code = @box_code
              AND rarity = @rarity
              AND illustration_type = @illustration_type;
            """;
        selectCommand.Parameters.AddWithValue("@card_id", cardId);
        selectCommand.Parameters.AddWithValue("@box_code", boxCode);
        selectCommand.Parameters.AddWithValue("@rarity", rarity);
        selectCommand.Parameters.AddWithValue("@illustration_type", illustrationType);

        var existing = selectCommand.ExecuteScalar();
        if (existing is long versionId)
        {
            return versionId;
        }

        using var insertCommand = connection.CreateCommand();
        insertCommand.Transaction = transaction;
        insertCommand.CommandText = """
            INSERT INTO card_versions (
                card_id,
                box_code,
                rarity,
                illustration_type,
                illustration_offset
            ) VALUES (
                @card_id,
                @box_code,
                @rarity,
                @illustration_type,
                @illustration_offset
            );
            SELECT last_insert_rowid();
            """;
        insertCommand.Parameters.AddWithValue("@card_id", cardId);
        insertCommand.Parameters.AddWithValue("@box_code", boxCode);
        insertCommand.Parameters.AddWithValue("@rarity", rarity);
        insertCommand.Parameters.AddWithValue("@illustration_type", illustrationType);
        insertCommand.Parameters.AddWithValue("@illustration_offset", illustrationOffset);

        return (long)(insertCommand.ExecuteScalar() ?? throw new InvalidOperationException("插入 card_versions 失败。"));
    }

    private static List<InventoryLotSample> GetInventorySamples(
        SqliteConnection connection,
        SqliteTransaction transaction,
        long versionId,
        long locationId,
        string language)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            SELECT lot_id, version_id, location_id, language, unit_price, remark
            FROM inventory_lots
            WHERE version_id = @version_id
              AND location_id = @location_id
              AND language = @language
            ORDER BY lot_id;
            """;
        command.Parameters.AddWithValue("@version_id", versionId);
        command.Parameters.AddWithValue("@location_id", locationId);
        command.Parameters.AddWithValue("@language", language);

        var result = new List<InventoryLotSample>();
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            result.Add(new InventoryLotSample(
                reader.GetInt64(0),
                reader.GetInt64(1),
                reader.GetInt64(2),
                reader.GetString(3),
                reader.GetDecimal(4),
                reader.IsDBNull(5) ? null : reader.GetString(5)));
        }

        return result;
    }

    private static void DeleteInventoryLots(
        SqliteConnection connection,
        SqliteTransaction transaction,
        IReadOnlyCollection<long> lotIds)
    {
        if (lotIds.Count == 0)
        {
            return;
        }

        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = string.Join(
            Environment.NewLine,
            [
                $"DELETE FROM inventory_lots WHERE lot_id IN ({string.Join(", ", lotIds.Select((_, index) => $"@id{index}"))});"
            ]);

        var parameterIndex = 0;
        foreach (var lotId in lotIds)
        {
            command.Parameters.AddWithValue($"@id{parameterIndex}", lotId);
            parameterIndex++;
        }

        command.ExecuteNonQuery();
    }

    private static void InsertInventoryLot(
        SqliteConnection connection,
        SqliteTransaction transaction,
        long versionId,
        long locationId,
        string language,
        decimal unitPrice,
        string? remark)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            INSERT INTO inventory_lots (
                version_id,
                location_id,
                language,
                unit_price,
                remark
            ) VALUES (
                @version_id,
                @location_id,
                @language,
                @unit_price,
                @remark
            );
            """;
        command.Parameters.AddWithValue("@version_id", versionId);
        command.Parameters.AddWithValue("@location_id", locationId);
        command.Parameters.AddWithValue("@language", language);
        command.Parameters.AddWithValue("@unit_price", unitPrice);
        command.Parameters.AddWithValue("@remark", (object?)remark ?? DBNull.Value);
        command.ExecuteNonQuery();
    }

    private SqliteConnection CreateReadConnection() => new(_readConnectionString);

    private SqliteConnection CreateWriteConnection() => new(_writeConnectionString);

    public void Dispose()
    {
    }

    private sealed record InventoryLotSample(
        long LotId,
        long VersionId,
        long LocationId,
        string Language,
        decimal UnitPrice,
        string? Remark);
}
