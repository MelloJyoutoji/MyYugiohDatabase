namespace MyCardBase.WinForms;

internal sealed class MainForm : Form
{
    private const int FormPadding = 12;
    private const int SidebarWidth = 260;
    private const int SidebarGap = 16;

    private readonly CardRepository _repository;
    private readonly CardImageCache _imageCache;
    private readonly YgoCardSearchService _searchService;
    private readonly FlowLayoutPanel _imageFlowPanel;
    private readonly Label _statusLabel;
    private readonly Button _importButton;
    private readonly ComboBox _cardTypeComboBox;
    private readonly TextBox _cardNameSearchTextBox;
    private readonly List<Image> _loadedImages = [];
    private readonly List<CardTypeFilterOption> _allCardTypeOptions = [];
    private readonly Dictionary<(int CardNumber, int IllustrationOffset), CardTileControls> _tileLookup = [];
    private bool _isInitializingCardTypeFilter;
    private bool _isFilteringCardTypeOptions;
    private bool _isLoadingCards;
    private bool _reloadCardsPending;

    public MainForm(CardRepository repository, CardImageCache imageCache, YgoCardSearchService searchService)
    {
        _repository = repository;
        _imageCache = imageCache;
        _searchService = searchService;

        Text = "MyCardBase";
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(1100, 720);
        Size = new Size(1320, 820);

        _imageFlowPanel = new FlowLayoutPanel
        {
            AutoScroll = true,
            WrapContents = true,
            FlowDirection = FlowDirection.LeftToRight,
            Padding = new Padding(0),
            Margin = new Padding(0),
            Location = new Point(FormPadding, FormPadding),
            Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right
        };

        _importButton = CreateActionButton("导入");
        _importButton.Location = new Point(0, 0);
        _importButton.Size = new Size(SidebarWidth, 40);
        _importButton.AutoSize = false;
        _importButton.Anchor = AnchorStyles.Top | AnchorStyles.Right;

        _cardTypeComboBox = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDown,
            Location = new Point(0, _importButton.Bottom + 12),
            Size = new Size(SidebarWidth, 32),
            Anchor = AnchorStyles.Top | AnchorStyles.Right
        };

        _cardNameSearchTextBox = new TextBox
        {
            Location = new Point(0, _cardTypeComboBox.Bottom + 8),
            Size = new Size(SidebarWidth, 32),
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            PlaceholderText = "搜索卡名，留空显示全部"
        };

        _statusLabel = new Label
        {
            AutoSize = false,
            ForeColor = Color.DimGray,
            Padding = new Padding(0, 12, 0, 0),
            Location = new Point(0, _cardNameSearchTextBox.Bottom + 8),
            Size = new Size(SidebarWidth, 180),
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Text = "正在准备卡图总览..."
        };

        _importButton.Click += async (_, _) => await ShowImportDialogAsync();
        _cardTypeComboBox.SelectedIndexChanged += async (_, _) => await HandleCardTypeChangedAsync();
        _cardTypeComboBox.TextUpdate += CardTypeComboBox_TextUpdate;
        _cardTypeComboBox.Leave += async (_, _) => await NormalizeCardTypeSelectionAsync();
        _cardNameSearchTextBox.TextChanged += async (_, _) => await HandleCardNameSearchChangedAsync();

        Controls.Add(_imageFlowPanel);
        Controls.Add(_importButton);
        Controls.Add(_cardTypeComboBox);
        Controls.Add(_cardNameSearchTextBox);
        Controls.Add(_statusLabel);

        Layout += (_, _) => UpdateMainLayout();

        Shown += async (_, _) => await InitializeAsync();
    }

    private Button CreateActionButton(string text)
    {
        return new Button
        {
            Text = text,
            AutoSize = false,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Anchor = AnchorStyles.Top | AnchorStyles.Left,
            Padding = new Padding(18, 6, 18, 6),
            MinimumSize = new Size(96, 40),
            Margin = new Padding(0, 0, 0, 12)
        };
    }

    private void UpdateMainLayout()
    {
        var sidebarLeft = ClientSize.Width - FormPadding - SidebarWidth;
        var contentWidth = Math.Max(200, sidebarLeft - SidebarGap - FormPadding);
        var contentHeight = Math.Max(200, ClientSize.Height - (FormPadding * 2));

        _imageFlowPanel.Bounds = new Rectangle(FormPadding, FormPadding, contentWidth, contentHeight);
        _importButton.Location = new Point(sidebarLeft, FormPadding);
        _cardTypeComboBox.Location = new Point(sidebarLeft, _importButton.Bottom + 12);
        _cardNameSearchTextBox.Location = new Point(sidebarLeft, _cardTypeComboBox.Bottom + 8);
        _statusLabel.Location = new Point(sidebarLeft, _cardNameSearchTextBox.Bottom + 8);
        _statusLabel.Height = Math.Max(180, ClientSize.Height - _statusLabel.Top - FormPadding);
    }

    private async Task InitializeAsync()
    {
        LoadCardTypeOptions();
        await LoadAllCardsAsync();
    }

    private void LoadCardTypeOptions()
    {
        _isInitializingCardTypeFilter = true;
        try
        {
            _allCardTypeOptions.Clear();
            _allCardTypeOptions.Add(new CardTypeFilterOption(null, "全部"));

            foreach (var cardType in _repository.GetCardTypes())
            {
                _allCardTypeOptions.Add(new CardTypeFilterOption(cardType, cardType));
            }

            ApplyCardTypeFilter(string.Empty, _allCardTypeOptions[0]);
        }
        finally
        {
            _isInitializingCardTypeFilter = false;
        }
    }

    private async Task HandleCardTypeChangedAsync()
    {
        if (_isInitializingCardTypeFilter || _isFilteringCardTypeOptions || !IsHandleCreated)
        {
            return;
        }

        await RequestReloadCardsAsync();
    }

    private async Task HandleCardNameSearchChangedAsync()
    {
        if (!IsHandleCreated)
        {
            return;
        }

        await RequestReloadCardsAsync();
    }

    private async Task RequestReloadCardsAsync()
    {
        if (_isLoadingCards)
        {
            _reloadCardsPending = true;
            return;
        }

        await LoadAllCardsAsync();
    }

    private async Task LoadAllCardsAsync()
    {
        if (_isLoadingCards)
        {
            _reloadCardsPending = true;
            return;
        }

        _isLoadingCards = true;
        try
        {
            ToggleLoadingState(false);
            _statusLabel.Text = "正在读取数据库...";

            var selectedCardType = GetSelectedCardType();
            var cardNameKeyword = GetCardNameKeyword();
            var cards = _repository.GetAllCardSummaries(selectedCardType, cardNameKeyword);
            _imageFlowPanel.SuspendLayout();
            _imageFlowPanel.Controls.Clear();
            DisposeLoadedImages();
            _tileLookup.Clear();

            foreach (var card in cards)
            {
                var tile = CreateCardTile(card);
                _imageFlowPanel.Controls.Add(tile.Container);
                _tileLookup[(card.CardNumber, card.IllustrationOffset)] = tile;
            }

            _imageFlowPanel.ResumeLayout();

            _statusLabel.Text = $"已加载 {cards.Count} 张卡图{BuildFilterStatusSuffix(selectedCardType, cardNameKeyword)}，正在补全图片缓存...";

            foreach (var card in cards)
            {
                var tile = _tileLookup[(card.CardNumber, card.IllustrationOffset)];

                var image = await _imageCache.GetImageAsync(card.IllustrationNumber);
                if (image is not null)
                {
                    _loadedImages.Add(image);
                    tile.PictureBox.Image = image;
                }
                else
                {
                    tile.PictureBox.BackColor = Color.Gainsboro;
                    tile.TitleLabel.Text = $"{BuildCardTitle(card)}\n图片下载失败";
                }
            }

            _statusLabel.Text = $"已加载 {cards.Count} 张卡图{BuildFilterStatusSuffix(selectedCardType, cardNameKeyword)}，缓存目录: {_imageCache.ImageDirectory}";
        }
        catch (Exception ex)
        {
            _statusLabel.Text = $"加载失败: {ex.Message}";
        }
        finally
        {
            _isLoadingCards = false;
            ToggleLoadingState(true);

            if (_reloadCardsPending)
            {
                _reloadCardsPending = false;
                await LoadAllCardsAsync();
            }
        }
    }

    private CardTileControls CreateCardTile(CardLookupResult card)
    {
        var container = new Panel
        {
            Width = 182,
            Height = 301,
            Margin = new Padding(0, 0, 16, 16),
            BorderStyle = BorderStyle.FixedSingle,
            BackColor = Color.White,
            Tag = default((CardLookupResult Card, CardTileControls Tile))
        };

        var pictureBox = new PictureBox
        {
            Dock = DockStyle.Top,
            Height = 231,
            BackColor = Color.FromArgb(245, 245, 245),
            SizeMode = PictureBoxSizeMode.Zoom,
            Cursor = Cursors.Hand
        };

        var titleLabel = new Label
        {
            Dock = DockStyle.Top,
            Height = 38,
            Padding = new Padding(8, 10, 8, 0),
            Font = new Font("Microsoft YaHei UI", 10F, FontStyle.Bold, GraphicsUnit.Point),
            Text = BuildCardTitle(card)
        };

        var quantityLabel = new Label
        {
            Dock = DockStyle.Top,
            Height = 30,
            Padding = new Padding(8, 0, 8, 8),
            Font = new Font("Microsoft YaHei UI", 9.5F, FontStyle.Regular, GraphicsUnit.Point),
            Text = $"总数量: {card.TotalQuantity}"
        };

        var tile = new CardTileControls(container, pictureBox, titleLabel, quantityLabel);

        pictureBox.Click += (_, _) => ShowGroupedDetails(card);
        titleLabel.Click += (_, _) => ShowGroupedDetails(card);
        quantityLabel.Click += (_, _) => ShowGroupedDetails(card);
        container.Click += (_, _) => ShowGroupedDetails(card);

        container.Controls.Add(quantityLabel);
        container.Controls.Add(titleLabel);
        container.Controls.Add(pictureBox);

        return tile;
    }

    private static string BuildCardTitle(CardLookupResult card)
    {
        return string.IsNullOrWhiteSpace(card.CardName) ? "未命名卡片" : card.CardName;
    }

    private void CardTypeComboBox_TextUpdate(object? sender, EventArgs e)
    {
        if (_isInitializingCardTypeFilter || _isFilteringCardTypeOptions)
        {
            return;
        }

        var currentText = _cardTypeComboBox.Text;
        var filteredOptions = BuildFilteredCardTypeOptions(currentText);
        var matchedOption = FindExactCardTypeOption(currentText);
        ApplyCardTypeFilter(currentText, matchedOption, filteredOptions);
    }

    private async Task NormalizeCardTypeSelectionAsync()
    {
        if (_isInitializingCardTypeFilter || _isFilteringCardTypeOptions || !IsHandleCreated)
        {
            return;
        }

        var currentText = _cardTypeComboBox.Text.Trim();
        var selectedOption = _cardTypeComboBox.SelectedItem as CardTypeFilterOption;
        var normalizedOption = currentText.Length == 0
            ? _allCardTypeOptions.FirstOrDefault()
            : FindExactCardTypeOption(currentText);

        if (normalizedOption is null)
        {
            ApplyCardTypeFilter(currentText, selectedOption, BuildFilteredCardTypeOptions(currentText));
            return;
        }

        if (selectedOption == normalizedOption && string.Equals(_cardTypeComboBox.Text, normalizedOption.DisplayName, StringComparison.Ordinal))
        {
            return;
        }

        ApplyCardTypeFilter(normalizedOption.DisplayName, normalizedOption);
        await RequestReloadCardsAsync();
    }

    private IReadOnlyList<CardTypeFilterOption> BuildFilteredCardTypeOptions(string filterText)
    {
        var keyword = filterText.Trim();
        if (keyword.Length == 0)
        {
            return _allCardTypeOptions;
        }

        var filtered = _allCardTypeOptions
            .Where(option => option.TypeName is null
                || option.DisplayName.Contains(keyword, StringComparison.CurrentCultureIgnoreCase))
            .ToList();

        return filtered.Count == 0 ? _allCardTypeOptions : filtered;
    }

    private CardTypeFilterOption? FindExactCardTypeOption(string text)
    {
        var keyword = text.Trim();
        if (keyword.Length == 0)
        {
            return _allCardTypeOptions.FirstOrDefault();
        }

        return _allCardTypeOptions.FirstOrDefault(option =>
            string.Equals(option.DisplayName, keyword, StringComparison.CurrentCultureIgnoreCase));
    }

    private void ApplyCardTypeFilter(
        string text,
        CardTypeFilterOption? selectedOption,
        IReadOnlyList<CardTypeFilterOption>? filteredOptions = null)
    {
        filteredOptions ??= BuildFilteredCardTypeOptions(text);

        var selectionStart = text.Length;
        _isFilteringCardTypeOptions = true;
        try
        {
            _cardTypeComboBox.BeginUpdate();
            _cardTypeComboBox.Items.Clear();
            _cardTypeComboBox.Items.AddRange(filteredOptions.Cast<object>().ToArray());

            if (selectedOption is not null && filteredOptions.Contains(selectedOption))
            {
                _cardTypeComboBox.SelectedItem = selectedOption;
            }
            else
            {
                _cardTypeComboBox.SelectedItem = null;
                _cardTypeComboBox.Text = text;
                _cardTypeComboBox.SelectionStart = selectionStart;
                _cardTypeComboBox.SelectionLength = 0;
            }

            _cardTypeComboBox.DroppedDown = true;
            Cursor.Current = Cursors.Default;
        }
        finally
        {
            _cardTypeComboBox.EndUpdate();
            _isFilteringCardTypeOptions = false;
        }
    }

    private string? GetSelectedCardType()
    {
        return _cardTypeComboBox.SelectedItem is CardTypeFilterOption option
            ? option.TypeName
            : null;
    }

    private string? GetCardNameKeyword()
    {
        var keyword = _cardNameSearchTextBox.Text.Trim();
        return keyword.Length == 0 ? null : keyword;
    }

    private static string BuildFilterStatusSuffix(string? cardType, string? cardNameKeyword)
    {
        var parts = new List<string>();

        if (!string.IsNullOrWhiteSpace(cardType))
        {
            parts.Add($"类型: {cardType}");
        }

        if (!string.IsNullOrWhiteSpace(cardNameKeyword))
        {
            parts.Add($"卡名: {cardNameKeyword}");
        }

        return parts.Count == 0
            ? string.Empty
            : $"（{string.Join("，", parts)}）";
    }

    private async void ShowGroupedDetails(CardLookupResult card)
    {
        using var detailForm = new GroupedDetailsForm(
            _repository,
            $"{card.CardName ?? "卡片"} 分组明细",
            card.CardNumber,
            card.IllustrationOffset);
        if (detailForm.ShowDialog(this) == DialogResult.OK)
        {
            await LoadAllCardsAsync();
        }
    }

    private async Task ShowImportDialogAsync()
    {
        using var dialog = new ImportCardForm(_repository, _searchService);
        if (dialog.ShowDialog(this) != DialogResult.OK || dialog.ImportRequests is null || dialog.ImportRequests.Count == 0)
        {
            return;
        }

        try
        {
            ToggleLoadingState(false);
            _statusLabel.Text = "正在写入数据库...";
            _repository.ImportCards(dialog.ImportRequests);
            _statusLabel.Text = $"已导入 {dialog.ImportRequests.Count} 条记录，正在刷新总览...";
            await LoadAllCardsAsync();
        }
        catch (Exception ex)
        {
            _statusLabel.Text = $"导入失败: {ex.Message}";
            MessageBox.Show(this, ex.Message, "导入失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            ToggleLoadingState(true);
        }
    }

    private void ToggleLoadingState(bool enabled)
    {
        _importButton.Enabled = enabled;
        _cardTypeComboBox.Enabled = enabled;
        _cardNameSearchTextBox.Enabled = enabled;
    }

    private void DisposeLoadedImages()
    {
        foreach (var image in _loadedImages)
        {
            image.Dispose();
        }

        _loadedImages.Clear();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            DisposeLoadedImages();
            _searchService.Dispose();
        }

        base.Dispose(disposing);
    }
}
