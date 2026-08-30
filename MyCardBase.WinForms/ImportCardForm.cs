namespace MyCardBase.WinForms;

internal sealed class ImportCardForm : Form
{
    private readonly CardRepository _repository;
    private readonly YgoCardSearchService _searchService;
    private readonly TextBox _searchTextBox;
    private readonly Button _searchButton;
    private readonly Button _templateButton;
    private readonly Button _excelImportButton;
    private readonly ListBox _resultListBox;
    private readonly CheckBox _alternateArtCheckBox;
    private readonly NumericUpDown _alternateArtNumberInput;
    private readonly TextBox _boxCodeTextBox;
    private readonly TextBox _rarityTextBox;
    private readonly ComboBox _cardTypeComboBox;
    private readonly ComboBox _languageComboBox;
    private readonly ComboBox _locationComboBox;
    private readonly Label _statusLabel;
    private readonly Button _confirmButton;
    private readonly Button _cancelButton;

    public IReadOnlyList<ImportCardRequest>? ImportRequests { get; private set; }

    public ImportCardForm(CardRepository repository, YgoCardSearchService searchService)
    {
        _repository = repository;
        _searchService = searchService;

        Text = "导入";
        StartPosition = FormStartPosition.CenterParent;
        MinimumSize = new Size(760, 620);
        Size = new Size(820, 680);

        var rootLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 5,
            Padding = new Padding(16)
        };
        rootLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        rootLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        rootLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        rootLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        rootLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

        var searchPanel = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            ColumnCount = 4,
            AutoSize = true
        };
        searchPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        searchPanel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        searchPanel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        searchPanel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        _searchTextBox = new TextBox
        {
            Dock = DockStyle.Top,
            PlaceholderText = "输入卡名，例如 灰流丽"
        };
        _searchButton = new Button
        {
            Text = "搜索",
            AutoSize = true,
            Margin = new Padding(12, 0, 0, 0)
        };
        _searchButton.Click += async (_, _) => await SearchAsync();

        _templateButton = new Button
        {
            Text = "模版",
            AutoSize = true,
            Margin = new Padding(12, 0, 0, 0)
        };
        _templateButton.Click += TemplateButton_Click;

        _excelImportButton = new Button
        {
            Text = "导入",
            AutoSize = true,
            Margin = new Padding(12, 0, 0, 0)
        };
        _excelImportButton.Click += async (_, _) => await ExcelImportButton_ClickAsync();

        searchPanel.Controls.Add(_searchTextBox, 0, 0);
        searchPanel.Controls.Add(_searchButton, 1, 0);
        searchPanel.Controls.Add(_templateButton, 2, 0);
        searchPanel.Controls.Add(_excelImportButton, 3, 0);

        _resultListBox = new ListBox
        {
            Dock = DockStyle.Top,
            Height = 32,
            IntegralHeight = false,
            HorizontalScrollbar = true
        };

        var formLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            ColumnCount = 2,
            AutoSize = true,
            Padding = new Padding(0, 12, 0, 0)
        };
        formLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        formLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));

        _alternateArtCheckBox = new CheckBox
        {
            Text = "是否异画",
            AutoSize = true
        };

        _alternateArtNumberInput = new NumericUpDown
        {
            Minimum = 1,
            Maximum = 99,
            Value = 1,
            Enabled = false,
            Width = 100
        };
        _alternateArtCheckBox.CheckedChanged += (_, _) => _alternateArtNumberInput.Enabled = _alternateArtCheckBox.Checked;

        _boxCodeTextBox = new TextBox { Dock = DockStyle.Top };
        _rarityTextBox = new TextBox { Dock = DockStyle.Top };
        _cardTypeComboBox = new ComboBox
        {
            Dock = DockStyle.Top,
            DropDownStyle = ComboBoxStyle.DropDownList
        };

        _languageComboBox = new ComboBox
        {
            Dock = DockStyle.Top,
            DropDownStyle = ComboBoxStyle.DropDownList
        };
        _languageComboBox.Items.AddRange(["简中", "日版", "港版"]);
        _languageComboBox.SelectedIndex = 0;

        _locationComboBox = new ComboBox
        {
            Dock = DockStyle.Top,
            DropDownStyle = ComboBoxStyle.DropDownList
        };

        AddFormRow(formLayout, 0, "异画", BuildAlternateArtPanel());
        AddFormRow(formLayout, 1, "card_type", _cardTypeComboBox);
        AddFormRow(formLayout, 2, "box_code", _boxCodeTextBox);
        AddFormRow(formLayout, 3, "rarity", _rarityTextBox);
        AddFormRow(formLayout, 4, "language", _languageComboBox);
        AddFormRow(formLayout, 5, "location_id", _locationComboBox);

        _statusLabel = new Label
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ForeColor = Color.DimGray,
            Padding = new Padding(0, 12, 0, 0),
            Text = "先搜索卡名，再填写其余字段。"
        };

        var buttonPanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Right,
            AutoSize = true,
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false
        };

        _confirmButton = new Button
        {
            Text = "确定",
            AutoSize = true
        };
        _confirmButton.Click += ConfirmButton_Click;

        _cancelButton = new Button
        {
            Text = "取消",
            AutoSize = true
        };
        _cancelButton.Click += (_, _) =>
        {
            DialogResult = DialogResult.Cancel;
            Close();
        };

        buttonPanel.Controls.Add(_confirmButton);
        buttonPanel.Controls.Add(_cancelButton);

        rootLayout.Controls.Add(searchPanel, 0, 0);
        rootLayout.Controls.Add(_resultListBox, 0, 1);
        rootLayout.Controls.Add(formLayout, 0, 2);
        rootLayout.Controls.Add(_statusLabel, 0, 3);
        rootLayout.Controls.Add(buttonPanel, 0, 4);

        Controls.Add(rootLayout);
        AcceptButton = _searchButton;

        Shown += async (_, _) => await LoadOptionsAsync();
    }

    private Control BuildAlternateArtPanel()
    {
        var panel = new TableLayoutPanel
        {
            ColumnCount = 3,
            AutoSize = true,
            Dock = DockStyle.Fill,
            Margin = new Padding(0)
        };
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        _alternateArtCheckBox.Margin = new Padding(0, 4, 12, 0);
        _alternateArtCheckBox.Anchor = AnchorStyles.Left;

        var alternateArtNumberLabel = new Label
        {
            AutoSize = true,
            Margin = new Padding(0, 8, 8, 0),
            Text = "异画编号",
            Anchor = AnchorStyles.Left
        };

        _alternateArtNumberInput.Margin = new Padding(0, 2, 0, 0);
        _alternateArtNumberInput.Anchor = AnchorStyles.Left;

        panel.Controls.Add(_alternateArtCheckBox, 0, 0);
        panel.Controls.Add(alternateArtNumberLabel, 1, 0);
        panel.Controls.Add(_alternateArtNumberInput, 2, 0);

        return panel;
    }

    private static void AddFormRow(TableLayoutPanel layout, int rowIndex, string labelText, Control control)
    {
        layout.RowCount = Math.Max(layout.RowCount, rowIndex + 1);
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var label = new Label
        {
            AutoSize = true,
            Text = labelText,
            Margin = new Padding(0, 8, 12, 8)
        };

        control.Margin = new Padding(0, 4, 0, 8);
        control.Width = Math.Max(control.Width, 240);

        layout.Controls.Add(label, 0, rowIndex);
        layout.Controls.Add(control, 1, rowIndex);
    }

    private async Task LoadOptionsAsync()
    {
        try
        {
            ToggleBusy(false);
            _statusLabel.Text = "正在读取服务器配置...";

            var options = await Task.Run(() => new
            {
                Locations = _repository.GetStorageLocations(),
                CardTypes = _repository.GetCardTypes()
            });

            LoadLocations(options.Locations);
            LoadCardTypes(options.CardTypes);
            _statusLabel.Text = "先搜索卡名，再填写其余字段。";
        }
        catch (Exception exception)
        {
            _statusLabel.Text = $"读取服务器配置失败: {exception.Message}";
            MessageBox.Show(this, exception.Message, "连接失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            ToggleBusy(true);
        }
    }

    private void LoadLocations(IReadOnlyList<StorageLocationOption> locations)
    {
        _locationComboBox.Items.Clear();
        foreach (var location in locations)
        {
            _locationComboBox.Items.Add(location);
        }

        if (_locationComboBox.Items.Count > 0)
        {
            _locationComboBox.SelectedIndex = 0;
        }
    }

    private void LoadCardTypes(IReadOnlyList<string> cardTypes)
    {
        _cardTypeComboBox.Items.Clear();
        foreach (var cardType in cardTypes)
        {
            _cardTypeComboBox.Items.Add(cardType);
        }

        if (_cardTypeComboBox.Items.Count > 0)
        {
            _cardTypeComboBox.SelectedIndex = 0;
        }
    }

    private async Task SearchAsync()
    {
        try
        {
            ToggleBusy(false);
            _statusLabel.Text = "正在搜索...";
            _resultListBox.Items.Clear();

            var cards = await _searchService.SearchAsync(_searchTextBox.Text);
            foreach (var card in cards)
            {
                _resultListBox.Items.Add(card);
            }

            if (_resultListBox.Items.Count > 0)
            {
                _resultListBox.SelectedIndex = 0;
                _statusLabel.Text = $"找到 {_resultListBox.Items.Count} 条结果。";
            }
            else
            {
                _statusLabel.Text = "没有找到匹配结果。";
            }
        }
        catch (Exception ex)
        {
            _statusLabel.Text = $"搜索失败: {ex.Message}";
        }
        finally
        {
            ToggleBusy(true);
        }
    }

    private void ConfirmButton_Click(object? sender, EventArgs e)
    {
        if (_resultListBox.SelectedItem is not YgoSearchCard selectedCard)
        {
            MessageBox.Show(this, "请先从搜索结果里选中一张卡。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        if (string.IsNullOrWhiteSpace(_boxCodeTextBox.Text))
        {
            MessageBox.Show(this, "请输入 box_code。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        if (string.IsNullOrWhiteSpace(_rarityTextBox.Text))
        {
            MessageBox.Show(this, "请输入 rarity。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        if (_languageComboBox.SelectedItem is not string language)
        {
            MessageBox.Show(this, "请选择 language。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        if (_locationComboBox.SelectedItem is not StorageLocationOption location)
        {
            MessageBox.Show(this, "请选择 location_id。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        if (_cardTypeComboBox.SelectedItem is not string cardType || string.IsNullOrWhiteSpace(cardType))
        {
            MessageBox.Show(this, "请选择 card_type。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        var illustrationOffset = _alternateArtCheckBox.Checked
            ? Decimal.ToInt32(_alternateArtNumberInput.Value)
            : 0;
        var illustrationType = _alternateArtCheckBox.Checked
            ? $"异画{illustrationOffset}"
            : "原画";

        ImportRequests =
        [
            new ImportCardRequest(
            selectedCard.NwbbsName ?? selectedCard.DisplayName,
            selectedCard.Id,
            cardType,
            _boxCodeTextBox.Text.Trim(),
            _rarityTextBox.Text.Trim(),
            illustrationType,
            illustrationOffset,
            location.LocationId,
            language,
            0m)
        ];

        DialogResult = DialogResult.OK;
        Close();
    }

    private void TemplateButton_Click(object? sender, EventArgs e)
    {
        using var dialog = new SaveFileDialog
        {
            Title = "保存导入模板",
            Filter = "Excel 文件 (*.xlsx)|*.xlsx",
            FileName = "MyCardBase-导入模板.xlsx",
            AddExtension = true,
            DefaultExt = "xlsx",
            OverwritePrompt = true
        };

        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        try
        {
            ExcelTemplateService.SaveTemplate(dialog.FileName);
            _statusLabel.Text = $"模板已保存: {dialog.FileName}";
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "保存模板失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
            _statusLabel.Text = $"保存模板失败: {ex.Message}";
        }
    }

    private async Task ExcelImportButton_ClickAsync()
    {
        using var dialog = new OpenFileDialog
        {
            Title = "选择 Excel 导入文件",
            Filter = "Excel 文件 (*.xlsx)|*.xlsx",
            Multiselect = false,
            CheckFileExists = true
        };

        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        try
        {
            ToggleBusy(false);
            _statusLabel.Text = "正在读取 Excel...";

            var rows = ExcelTemplateService.ReadRows(dialog.FileName);
            if (rows.Count == 0)
            {
                throw new InvalidOperationException("Excel 中没有可导入的数据行。");
            }

            var importRequests = await BuildImportRequestsFromExcelAsync(rows);
            ImportRequests = importRequests;
            DialogResult = DialogResult.OK;
            Close();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Excel 导入失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
            _statusLabel.Text = $"Excel 导入失败: {ex.Message}";
        }
        finally
        {
            ToggleBusy(true);
        }
    }

    private async Task<IReadOnlyList<ImportCardRequest>> BuildImportRequestsFromExcelAsync(IReadOnlyList<ExcelImportRow> rows)
    {
        var locations = await Task.Run(_repository.GetStorageLocations);
        var locationByName = locations.ToDictionary(item => item.LocationName, item => item.LocationId, StringComparer.OrdinalIgnoreCase);
        var locationById = locations.ToDictionary(item => item.LocationId.ToString(), item => item.LocationId, StringComparer.Ordinal);
        var requests = new List<ImportCardRequest>(rows.Count);

        for (var index = 0; index < rows.Count; index++)
        {
            var rowNumber = index + 2;
            var row = rows[index];
            _statusLabel.Text = $"正在解析第 {rowNumber} 行...";

            var cardName = row.CardName.Trim();
            if (cardName.Length == 0)
            {
                throw new InvalidOperationException($"第 {rowNumber} 行的“卡名”不能为空。");
            }

            var cards = await _searchService.SearchAsync(cardName);
            var selectedCard = SelectCardFromSearchResults(cards, cardName, rowNumber);

            var cardType = ResolveCardType(row.CardType, selectedCard, rowNumber);
            var illustrationType = NormalizeIllustrationType(row.IllustrationType);
            var illustrationOffset = ParseIllustrationOffset(illustrationType, rowNumber);
            var boxCode = NormalizeBoxCode(row.BoxCode, rowNumber);
            var rarity = NormalizeRarity(row.Rarity);
            var language = NormalizeLanguage(row.Language, rowNumber);
            var locationId = ResolveLocationId(row.LocationValue, rowNumber, locationById, locationByName);

            requests.Add(new ImportCardRequest(
                selectedCard.NwbbsName ?? selectedCard.DisplayName,
                selectedCard.Id,
                cardType,
                boxCode,
                rarity,
                illustrationType,
                illustrationOffset,
                locationId,
                language,
                0m));
        }

        return requests;
    }

    private static YgoSearchCard SelectCardFromSearchResults(
        IReadOnlyList<YgoSearchCard> cards,
        string cardName,
        int rowNumber)
    {
        if (cards.Count == 0)
        {
            throw new InvalidOperationException($"第 {rowNumber} 行未找到对应卡片: {cardName}");
        }

        var exactMatches = cards
            .Where(item =>
                string.Equals(item.DisplayName, cardName, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(item.NwbbsName, cardName, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(item.ScName, cardName, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(item.JpName, cardName, StringComparison.OrdinalIgnoreCase))
            .ToList();

        if (exactMatches.Count == 1)
        {
            return exactMatches[0];
        }

        if (cards.Count == 1)
        {
            return cards[0];
        }

        throw new InvalidOperationException($"第 {rowNumber} 行搜索“{cardName}”返回多条结果，请填写更精确的卡名。");
    }

    private static string NormalizeIllustrationType(string illustrationType)
    {
        var value = illustrationType.Trim();
        if (value.Length == 0)
        {
            return "原画";
        }

        return value;
    }

    private static string NormalizeRarity(string rarity)
    {
        var value = rarity.Trim();
        return value.Length == 0 ? "N" : value;
    }

    private static string NormalizeLanguage(string language, int rowNumber)
    {
        var value = language.Trim();
        if (value.Length == 0)
        {
            return "日版";
        }

        if (value is "简中" or "日版" or "港版")
        {
            return value;
        }

        throw new InvalidOperationException($"第 {rowNumber} 行的“语种”仅支持：简中、日版、港版。");
    }

    private string ResolveCardType(string cardType, YgoSearchCard selectedCard, int rowNumber)
    {
        var value = cardType.Trim();
        if (value.Length > 0)
        {
            return value;
        }

        var inferredCardType = TryExtractCardTypeFromSearchTypes(selectedCard.SearchTypes);
        if (!string.IsNullOrWhiteSpace(inferredCardType))
        {
            return inferredCardType;
        }

        throw new InvalidOperationException($"第 {rowNumber} 行的“卡片类型”为空，且无法从搜索结果 types 中自动识别。");
    }

    private static string? TryExtractCardTypeFromSearchTypes(IReadOnlyList<string> searchTypes)
    {
        foreach (var searchType in searchTypes)
        {
            if (string.IsNullOrWhiteSpace(searchType))
            {
                continue;
            }

            var startIndex = searchType.IndexOf('[', StringComparison.Ordinal);
            if (startIndex < 0)
            {
                continue;
            }

            var endIndex = searchType.IndexOf(']', startIndex + 1);
            if (endIndex <= startIndex + 1)
            {
                continue;
            }

            var bracketContent = searchType[(startIndex + 1)..endIndex];
            var typeName = bracketContent.Split('|', 2)[0].Trim();
            if (typeName.Length > 0)
            {
                return typeName;
            }
        }

        return null;
    }

    private static int ParseIllustrationOffset(string illustrationType, int rowNumber)
    {
        if (string.Equals(illustrationType, "原画", StringComparison.Ordinal))
        {
            return 0;
        }

        if (illustrationType.StartsWith("异画", StringComparison.Ordinal) &&
            int.TryParse(illustrationType["异画".Length..], out var illustrationOffset) &&
            illustrationOffset >= 0)
        {
            return illustrationOffset;
        }

        throw new InvalidOperationException($"第 {rowNumber} 行的“插画”格式不正确: {illustrationType}");
    }

    private static string NormalizeBoxCode(string boxCode, int rowNumber)
    {
        var value = boxCode.Trim();
        if (value.Length == 0)
        {
            throw new InvalidOperationException($"第 {rowNumber} 行的“盒号(box_code)”不能为空。");
        }

        return value;
    }

    private static long ResolveLocationId(
        string locationValue,
        int rowNumber,
        IReadOnlyDictionary<string, long> locationById,
        IReadOnlyDictionary<string, long> locationByName)
    {
        var value = locationValue.Trim();
        if (value.Length == 0)
        {
            throw new InvalidOperationException($"第 {rowNumber} 行的“位置”不能为空。");
        }

        if (locationById.TryGetValue(value, out var locationId))
        {
            return locationId;
        }

        if (locationByName.TryGetValue(value, out locationId))
        {
            return locationId;
        }

        throw new InvalidOperationException($"第 {rowNumber} 行的“位置”无效，找不到对应 location_id 或位置名称: {value}");
    }

    private void ToggleBusy(bool enabled)
    {
        _searchTextBox.Enabled = enabled;
        _searchButton.Enabled = enabled;
        _templateButton.Enabled = enabled;
        _excelImportButton.Enabled = enabled;
        _confirmButton.Enabled = enabled;
    }
}
