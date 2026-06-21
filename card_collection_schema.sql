PRAGMA foreign_keys = ON;

-- 1. 卡名主表
-- 同一个卡名只对应一个数字编号。
CREATE TABLE IF NOT EXISTS cards (
    -- 主键，卡名表自增 ID。
    card_id INTEGER PRIMARY KEY AUTOINCREMENT,
    -- 卡名，例如：灰流丽。
    card_name TEXT NOT NULL UNIQUE,
    -- 卡的数字编号；同一个卡名只有一个数字编号。
    card_number INTEGER NOT NULL UNIQUE,
    -- 记录创建时间。
    created_at TEXT NOT NULL DEFAULT CURRENT_TIMESTAMP,
    -- 记录最后更新时间。
    updated_at TEXT NOT NULL DEFAULT CURRENT_TIMESTAMP
);

-- 2. 卡种版本表
-- 一张卡在不同盒号、罕贵、插图种类下视为不同卡种版本。
-- 插图编号不单独存储，查询时由 card_number + illustration_offset 计算得出。
CREATE TABLE IF NOT EXISTS card_versions (
    -- 主键，卡种版本表自增 ID。
    version_id INTEGER PRIMARY KEY AUTOINCREMENT,
    -- 外键，关联 cards.card_id。
    card_id INTEGER NOT NULL,
    -- 卡的盒号，例如：QCAC。
    box_code TEXT NOT NULL,
    -- 卡的罕贵，例如：SER、UR、SE。
    rarity TEXT NOT NULL,
    -- 插图种类，例如：原画、异画1、异画2。
    illustration_type TEXT NOT NULL DEFAULT '原画',
    -- 插图编号偏移量；原画=0，异画1=1，异画2=2。
    illustration_offset INTEGER NOT NULL DEFAULT 0 CHECK (illustration_offset >= 0),
    -- 备注，可记录额外说明。
    remark TEXT,
    -- 记录创建时间。
    created_at TEXT NOT NULL DEFAULT CURRENT_TIMESTAMP,
    -- 记录最后更新时间。
    updated_at TEXT NOT NULL DEFAULT CURRENT_TIMESTAMP,
    FOREIGN KEY (card_id) REFERENCES cards(card_id) ON DELETE CASCADE,
    UNIQUE (card_id, box_code, rarity, illustration_type),
    CHECK (
        (illustration_type = '原画' AND illustration_offset = 0)
        OR (illustration_type <> '原画' AND illustration_offset >= 0)
    )
);

-- 3. 存放位置配置表
-- 用于统一管理位置，例如：卡本、码丽丝卡组、海晶少女卡组。
CREATE TABLE IF NOT EXISTS storage_locations (
    -- 主键，存放位置表自增 ID。
    location_id INTEGER PRIMARY KEY AUTOINCREMENT,
    -- 位置名称，例如：卡本、码丽丝卡组。
    location_name TEXT NOT NULL UNIQUE,
    -- 备注，可记录位置说明。
    remark TEXT,
    -- 记录创建时间。
    created_at TEXT NOT NULL DEFAULT CURRENT_TIMESTAMP,
    -- 记录最后更新时间。
    updated_at TEXT NOT NULL DEFAULT CURRENT_TIMESTAMP
);

-- 4. 实体卡库存表
-- 一条记录对应一张实体卡，不再使用 quantity。
CREATE TABLE IF NOT EXISTS inventory_lots (
    -- 主键，实体卡表自增 ID。
    lot_id INTEGER PRIMARY KEY AUTOINCREMENT,
    -- 外键，关联 card_versions.version_id，表示这张卡属于哪个版本。
    version_id INTEGER NOT NULL,
    -- 外键，关联 storage_locations.location_id，表示当前存放位置。
    location_id INTEGER NOT NULL,
    -- 语种，仅允许：简中、日版、港版。
    language TEXT NOT NULL CHECK (language IN ('简中', '日版', '港版')),
    -- 这张实体卡当前价格。
    unit_price NUMERIC NOT NULL DEFAULT 0 CHECK (unit_price >= 0),
    -- 备注，可记录卡况、来源等额外信息。
    remark TEXT,
    -- 记录创建时间。
    created_at TEXT NOT NULL DEFAULT CURRENT_TIMESTAMP,
    -- 记录最后更新时间。
    updated_at TEXT NOT NULL DEFAULT CURRENT_TIMESTAMP,
    FOREIGN KEY (version_id) REFERENCES card_versions(version_id) ON DELETE CASCADE,
    FOREIGN KEY (location_id) REFERENCES storage_locations(location_id) ON DELETE RESTRICT
);

CREATE INDEX IF NOT EXISTS idx_cards_card_number
    ON cards (card_number);

CREATE INDEX IF NOT EXISTS idx_card_versions_lookup
    ON card_versions (card_id, box_code, rarity, illustration_type);

CREATE INDEX IF NOT EXISTS idx_inventory_lots_lookup
    ON inventory_lots (version_id, language, location_id);

CREATE INDEX IF NOT EXISTS idx_inventory_lots_location
    ON inventory_lots (location_id);

CREATE TRIGGER IF NOT EXISTS trg_storage_locations_updated_at
AFTER UPDATE ON storage_locations
FOR EACH ROW
BEGIN
    UPDATE storage_locations
       SET updated_at = CURRENT_TIMESTAMP
     WHERE location_id = NEW.location_id;
END;

-- 自动维护 updated_at
CREATE TRIGGER IF NOT EXISTS trg_cards_updated_at
AFTER UPDATE ON cards
FOR EACH ROW
BEGIN
    UPDATE cards
       SET updated_at = CURRENT_TIMESTAMP
     WHERE card_id = NEW.card_id;
END;

CREATE TRIGGER IF NOT EXISTS trg_card_versions_updated_at
AFTER UPDATE ON card_versions
FOR EACH ROW
BEGIN
    UPDATE card_versions
       SET updated_at = CURRENT_TIMESTAMP
     WHERE version_id = NEW.version_id;
END;

CREATE TRIGGER IF NOT EXISTS trg_inventory_lots_updated_at
AFTER UPDATE ON inventory_lots
FOR EACH ROW
BEGIN
    UPDATE inventory_lots
       SET updated_at = CURRENT_TIMESTAMP
     WHERE lot_id = NEW.lot_id;
END;

-- 明细视图
-- 这里直接展示你关心的业务字段。
CREATE VIEW IF NOT EXISTS v_card_inventory_detail AS
SELECT
    l.lot_id,
    c.card_name,
    v.box_code,
    c.card_number,
    c.card_number + v.illustration_offset AS illustration_number,
    v.illustration_type,
    v.rarity,
    l.language,
    s.location_id,
    s.location_name AS storage_location,
    l.unit_price,
    l.remark AS lot_remark,
    v.remark AS version_remark
FROM inventory_lots AS l
JOIN card_versions AS v
  ON l.version_id = v.version_id
JOIN cards AS c
  ON v.card_id = c.card_id
JOIN storage_locations AS s
  ON l.location_id = s.location_id;

-- 卡名总数量视图
CREATE VIEW IF NOT EXISTS v_card_name_total_quantity AS
SELECT
    c.card_id,
    c.card_name,
    c.card_number,
    COUNT(l.lot_id) AS total_quantity
FROM cards AS c
LEFT JOIN card_versions AS v
  ON v.card_id = c.card_id
LEFT JOIN inventory_lots AS l
  ON l.version_id = v.version_id
GROUP BY c.card_id, c.card_name, c.card_number;

-- 版本维度汇总视图
-- 用于查看“同一盒号 + 同一罕贵 + 同一插图种类 + 同一语种”的合计数量。
CREATE VIEW IF NOT EXISTS v_card_variant_language_summary AS
SELECT
    c.card_name,
    v.box_code,
    c.card_number,
    c.card_number + v.illustration_offset AS illustration_number,
    v.illustration_type,
    v.rarity,
    l.language,
    COUNT(l.lot_id) AS total_quantity,
    AVG(l.unit_price) AS avg_unit_price,
    MIN(l.unit_price) AS min_unit_price,
    MAX(l.unit_price) AS max_unit_price
FROM inventory_lots AS l
JOIN card_versions AS v
  ON l.version_id = v.version_id
JOIN cards AS c
  ON v.card_id = c.card_id
GROUP BY
    c.card_name,
    v.box_code,
    c.card_number,
    v.illustration_offset,
    v.illustration_type,
    v.rarity,
    l.language;

-- 示例录入
-- 1. 先录入卡名
-- INSERT INTO cards (card_name, card_number) VALUES ('灰流丽', 20);
--
-- 2. 再录入卡种版本
-- INSERT INTO card_versions (
--     card_id, box_code, rarity, illustration_type, illustration_offset
-- ) VALUES (
--     1, 'QCAC', 'SER', '异画1', 1
-- );
--
-- 3. 录入存放位置
-- INSERT INTO storage_locations (location_name) VALUES ('卡本'), ('码丽丝卡组'), ('海晶少女卡组');
--
-- 4. 最后录入实体卡库存
-- INSERT INTO inventory_lots (
--     version_id, location_id, language, unit_price
-- ) VALUES
--     (1, 1, '港版', 45.00),
--     (1, 2, '简中', 38.00);
