using System.Globalization;
using Microsoft.Data.Sqlite;
using Npgsql;
using NpgsqlTypes;

namespace MyCardBase.Migrator;

internal static class Program
{
    private static readonly string[] TableNames =
    [
        "card_types",
        "cards",
        "card_versions",
        "storage_locations",
        "inventory_lots"
    ];

    private static int Main(string[] args)
    {
        try
        {
            var sourcePath = ResolveSourcePath(args);
            var connectionString = ResolveConnectionString();
            var schemaPath = Path.Combine(AppContext.BaseDirectory, "postgresql_schema.sql");

            using var source = new SqliteConnection(new SqliteConnectionStringBuilder
            {
                DataSource = sourcePath,
                Mode = SqliteOpenMode.ReadOnly
            }.ToString());
            using var target = new NpgsqlConnection(connectionString);

            source.Open();
            target.Open();

            EnsureTargetIsUnused(target);
            ApplySchema(target, schemaPath);

            using var transaction = target.BeginTransaction();
            CopyCardTypes(source, target, transaction);
            CopyCards(source, target, transaction);
            CopyCardVersions(source, target, transaction);
            CopyStorageLocations(source, target, transaction);
            CopyInventoryLots(source, target, transaction);
            ResetIdentitySequences(target, transaction);
            ValidateCounts(source, target, transaction);
            transaction.Commit();

            Console.WriteLine("SQLite 数据已成功迁移到 PostgreSQL。");
            return 0;
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine("迁移失败：");
            for (var current = exception; current is not null; current = current.InnerException)
            {
                Console.Error.WriteLine($"- {current.GetType().Name}: {current.Message}");
            }

            return 1;
        }
    }

    private static string ResolveSourcePath(string[] args)
    {
        var sourceArgumentIndex = Array.IndexOf(args, "--source");
        var configuredPath = sourceArgumentIndex >= 0 && sourceArgumentIndex + 1 < args.Length
            ? args[sourceArgumentIndex + 1]
            : Path.Combine(Environment.CurrentDirectory, "card_collection.db");
        var sourcePath = Path.GetFullPath(configuredPath);

        return File.Exists(sourcePath)
            ? sourcePath
            : throw new FileNotFoundException($"找不到 SQLite 数据库：{sourcePath}", sourcePath);
    }

    private static string ResolveConnectionString()
    {
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__MyCardBase")
            ?? Environment.GetEnvironmentVariable("MYCARDBASE_POSTGRESQL");

        return !string.IsNullOrWhiteSpace(connectionString)
            ? connectionString
            : throw new InvalidOperationException(
                "请先设置 ConnectionStrings__MyCardBase 环境变量，内容为目标 PostgreSQL 连接字符串。");
    }

    private static void ApplySchema(NpgsqlConnection target, string schemaPath)
    {
        if (!File.Exists(schemaPath))
        {
            throw new FileNotFoundException($"找不到 PostgreSQL schema：{schemaPath}", schemaPath);
        }

        using var command = target.CreateCommand();
        command.CommandText = File.ReadAllText(schemaPath);
        command.ExecuteNonQuery();
    }

    private static void EnsureTargetIsUnused(NpgsqlConnection target)
    {
        using var command = target.CreateCommand();
        command.CommandText = """
            SELECT EXISTS (
                SELECT 1
                FROM pg_catalog.pg_class AS relation
                JOIN pg_catalog.pg_namespace AS namespace
                  ON namespace.oid = relation.relnamespace
                WHERE namespace.nspname = current_schema()
                  AND relation.relkind IN ('r', 'p')
                  AND relation.relname IN (
                      'card_types',
                      'cards',
                      'card_versions',
                      'storage_locations',
                      'inventory_lots'
                  )
            );
            """;

        if (command.ExecuteScalar() is true)
        {
            throw new InvalidOperationException("目标 PostgreSQL 已存在 MyCardBase 表；为防止覆盖，迁移已停止。请使用空数据库重试。");
        }
    }

    private static void CopyCardTypes(SqliteConnection source, NpgsqlConnection target, NpgsqlTransaction transaction)
    {
        using var select = source.CreateCommand();
        select.CommandText = "SELECT type_id, type_name FROM card_types ORDER BY type_id;";
        using var reader = select.ExecuteReader();
        using var insert = CreateInsertCommand(
            target,
            transaction,
            "INSERT INTO card_types (type_id, type_name) VALUES (@type_id, @type_name);",
            ("type_id", NpgsqlDbType.Integer),
            ("type_name", NpgsqlDbType.Text));

        while (reader.Read())
        {
            insert.Parameters["type_id"].Value = reader.GetInt32(0);
            insert.Parameters["type_name"].Value = DbValue(reader, 1);
            insert.ExecuteNonQuery();
        }
    }

    private static void CopyCards(SqliteConnection source, NpgsqlConnection target, NpgsqlTransaction transaction)
    {
        using var select = source.CreateCommand();
        select.CommandText = """
            SELECT card_id, card_name, card_number, created_at, updated_at, card_type, card_typeName
            FROM cards
            ORDER BY card_id;
            """;
        using var reader = select.ExecuteReader();
        using var insert = CreateInsertCommand(
            target,
            transaction,
            """
                INSERT INTO cards (
                    card_id, card_name, card_number, created_at, updated_at, card_type, card_type_name
                ) VALUES (
                    @card_id, @card_name, @card_number, @created_at, @updated_at, @card_type, @card_type_name
                );
                """,
            ("card_id", NpgsqlDbType.Bigint),
            ("card_name", NpgsqlDbType.Text),
            ("card_number", NpgsqlDbType.Integer),
            ("created_at", NpgsqlDbType.Timestamp),
            ("updated_at", NpgsqlDbType.Timestamp),
            ("card_type", NpgsqlDbType.Text),
            ("card_type_name", NpgsqlDbType.Text));

        while (reader.Read())
        {
            insert.Parameters["card_id"].Value = reader.GetInt64(0);
            insert.Parameters["card_name"].Value = reader.GetString(1);
            insert.Parameters["card_number"].Value = checked((int)reader.GetInt64(2));
            insert.Parameters["created_at"].Value = ReadTimestamp(reader, 3);
            insert.Parameters["updated_at"].Value = ReadTimestamp(reader, 4);
            insert.Parameters["card_type"].Value = Convert.ToString(reader.GetValue(5), CultureInfo.InvariantCulture)!;
            insert.Parameters["card_type_name"].Value = DbValue(reader, 6);
            insert.ExecuteNonQuery();
        }
    }

    private static void CopyCardVersions(SqliteConnection source, NpgsqlConnection target, NpgsqlTransaction transaction)
    {
        using var select = source.CreateCommand();
        select.CommandText = """
            SELECT version_id, card_id, box_code, rarity, illustration_type, illustration_offset,
                   remark, created_at, updated_at
            FROM card_versions
            ORDER BY version_id;
            """;
        using var reader = select.ExecuteReader();
        using var insert = CreateInsertCommand(
            target,
            transaction,
            """
                INSERT INTO card_versions (
                    version_id, card_id, box_code, rarity, illustration_type, illustration_offset,
                    remark, created_at, updated_at
                ) VALUES (
                    @version_id, @card_id, @box_code, @rarity, @illustration_type, @illustration_offset,
                    @remark, @created_at, @updated_at
                );
                """,
            ("version_id", NpgsqlDbType.Bigint),
            ("card_id", NpgsqlDbType.Bigint),
            ("box_code", NpgsqlDbType.Text),
            ("rarity", NpgsqlDbType.Text),
            ("illustration_type", NpgsqlDbType.Text),
            ("illustration_offset", NpgsqlDbType.Integer),
            ("remark", NpgsqlDbType.Text),
            ("created_at", NpgsqlDbType.Timestamp),
            ("updated_at", NpgsqlDbType.Timestamp));

        while (reader.Read())
        {
            insert.Parameters["version_id"].Value = reader.GetInt64(0);
            insert.Parameters["card_id"].Value = reader.GetInt64(1);
            insert.Parameters["box_code"].Value = reader.GetString(2);
            insert.Parameters["rarity"].Value = reader.GetString(3);
            insert.Parameters["illustration_type"].Value = reader.GetString(4);
            insert.Parameters["illustration_offset"].Value = reader.GetInt32(5);
            insert.Parameters["remark"].Value = DbValue(reader, 6);
            insert.Parameters["created_at"].Value = ReadTimestamp(reader, 7);
            insert.Parameters["updated_at"].Value = ReadTimestamp(reader, 8);
            insert.ExecuteNonQuery();
        }
    }

    private static void CopyStorageLocations(SqliteConnection source, NpgsqlConnection target, NpgsqlTransaction transaction)
    {
        using var select = source.CreateCommand();
        select.CommandText = """
            SELECT location_id, location_name, remark, created_at, updated_at
            FROM storage_locations
            ORDER BY location_id;
            """;
        using var reader = select.ExecuteReader();
        using var insert = CreateInsertCommand(
            target,
            transaction,
            """
                INSERT INTO storage_locations (location_id, location_name, remark, created_at, updated_at)
                VALUES (@location_id, @location_name, @remark, @created_at, @updated_at);
                """,
            ("location_id", NpgsqlDbType.Bigint),
            ("location_name", NpgsqlDbType.Text),
            ("remark", NpgsqlDbType.Text),
            ("created_at", NpgsqlDbType.Timestamp),
            ("updated_at", NpgsqlDbType.Timestamp));

        while (reader.Read())
        {
            insert.Parameters["location_id"].Value = reader.GetInt64(0);
            insert.Parameters["location_name"].Value = reader.GetString(1);
            insert.Parameters["remark"].Value = DbValue(reader, 2);
            insert.Parameters["created_at"].Value = ReadTimestamp(reader, 3);
            insert.Parameters["updated_at"].Value = ReadTimestamp(reader, 4);
            insert.ExecuteNonQuery();
        }
    }

    private static void CopyInventoryLots(SqliteConnection source, NpgsqlConnection target, NpgsqlTransaction transaction)
    {
        using var select = source.CreateCommand();
        select.CommandText = """
            SELECT lot_id, version_id, location_id, language, unit_price, remark, created_at, updated_at
            FROM inventory_lots
            ORDER BY lot_id;
            """;
        using var reader = select.ExecuteReader();
        using var insert = CreateInsertCommand(
            target,
            transaction,
            """
                INSERT INTO inventory_lots (
                    lot_id, version_id, location_id, language, unit_price, remark, created_at, updated_at
                ) VALUES (
                    @lot_id, @version_id, @location_id, @language, @unit_price, @remark, @created_at, @updated_at
                );
                """,
            ("lot_id", NpgsqlDbType.Bigint),
            ("version_id", NpgsqlDbType.Bigint),
            ("location_id", NpgsqlDbType.Bigint),
            ("language", NpgsqlDbType.Text),
            ("unit_price", NpgsqlDbType.Numeric),
            ("remark", NpgsqlDbType.Text),
            ("created_at", NpgsqlDbType.Timestamp),
            ("updated_at", NpgsqlDbType.Timestamp));

        while (reader.Read())
        {
            insert.Parameters["lot_id"].Value = reader.GetInt64(0);
            insert.Parameters["version_id"].Value = reader.GetInt64(1);
            insert.Parameters["location_id"].Value = reader.GetInt64(2);
            insert.Parameters["language"].Value = reader.GetString(3);
            insert.Parameters["unit_price"].Value = reader.GetDecimal(4);
            insert.Parameters["remark"].Value = DbValue(reader, 5);
            insert.Parameters["created_at"].Value = ReadTimestamp(reader, 6);
            insert.Parameters["updated_at"].Value = ReadTimestamp(reader, 7);
            insert.ExecuteNonQuery();
        }
    }

    private static NpgsqlCommand CreateInsertCommand(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        string sql,
        params (string Name, NpgsqlDbType Type)[] parameters)
    {
        var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        foreach (var parameter in parameters)
        {
            command.Parameters.Add(parameter.Name, parameter.Type);
        }

        return command;
    }

    private static void ResetIdentitySequences(NpgsqlConnection target, NpgsqlTransaction transaction)
    {
        using var command = target.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            SELECT setval(pg_get_serial_sequence('card_types', 'type_id'),
                          COALESCE((SELECT MAX(type_id) FROM card_types), 1),
                          EXISTS (SELECT 1 FROM card_types));
            SELECT setval(pg_get_serial_sequence('cards', 'card_id'),
                          COALESCE((SELECT MAX(card_id) FROM cards), 1),
                          EXISTS (SELECT 1 FROM cards));
            SELECT setval(pg_get_serial_sequence('card_versions', 'version_id'),
                          COALESCE((SELECT MAX(version_id) FROM card_versions), 1),
                          EXISTS (SELECT 1 FROM card_versions));
            SELECT setval(pg_get_serial_sequence('storage_locations', 'location_id'),
                          COALESCE((SELECT MAX(location_id) FROM storage_locations), 1),
                          EXISTS (SELECT 1 FROM storage_locations));
            SELECT setval(pg_get_serial_sequence('inventory_lots', 'lot_id'),
                          COALESCE((SELECT MAX(lot_id) FROM inventory_lots), 1),
                          EXISTS (SELECT 1 FROM inventory_lots));
            """;
        command.ExecuteNonQuery();
    }

    private static void ValidateCounts(
        SqliteConnection source,
        NpgsqlConnection target,
        NpgsqlTransaction transaction)
    {
        foreach (var tableName in TableNames)
        {
            using var sourceCommand = source.CreateCommand();
            sourceCommand.CommandText = $"SELECT COUNT(*) FROM {tableName};";
            var sourceCount = Convert.ToInt64(sourceCommand.ExecuteScalar(), CultureInfo.InvariantCulture);

            using var targetCommand = target.CreateCommand();
            targetCommand.Transaction = transaction;
            targetCommand.CommandText = $"SELECT COUNT(*) FROM {tableName};";
            var targetCount = Convert.ToInt64(targetCommand.ExecuteScalar(), CultureInfo.InvariantCulture);

            if (sourceCount != targetCount)
            {
                throw new InvalidOperationException(
                    $"表 {tableName} 数量校验失败：SQLite={sourceCount}，PostgreSQL={targetCount}。");
            }

            Console.WriteLine($"{tableName}: {targetCount}");
        }
    }

    private static object DbValue(SqliteDataReader reader, int ordinal)
    {
        return reader.IsDBNull(ordinal) ? DBNull.Value : reader.GetValue(ordinal);
    }

    private static DateTime ReadTimestamp(SqliteDataReader reader, int ordinal)
    {
        var value = reader.GetString(ordinal);
        return DateTime.SpecifyKind(
            DateTime.Parse(value, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces),
            DateTimeKind.Unspecified);
    }
}
