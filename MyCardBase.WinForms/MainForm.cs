namespace MyCardBase.WinForms;

internal sealed class MainForm : Form
{
    private const int FormPadding = 12;
    private const int SidebarWidth = 260;
    private const int SidebarGap = 16;
    private const int MaxConcurrentImageLoads = 6;
    private const int LazyLoadAheadRowCount = 4;
    private const int ReloadDebounceDelayMs = 250;

    private readonly CardRepository _repository;
    private readonly CardImageCache _imageCache;
    private readonly YgoCardSearchService _searchService;
    private readonly YgoCardDetailService _cardDetailService;
    private readonly FlowLayoutPanel _imageFlowPanel;
    private readonly Label _statusLabel;
    private readonly Button _importButton;
    private readonly ComboBox _cardTypeComboBox;
    private readonly TextBox _cardNameSearchTextBox;
    private readonly List<Image> _loadedImages = [];
    private readonly Image _loadingPlaceholderImage;
    private readonly SemaphoreSlim _imageLoadingSemaphore = new(MaxConcurrentImageLoads, MaxConcurrentImageLoads);
    private readonly List<CardTypeFilterOption> _allCardTypeOptions = [];
    private readonly Dictionary<(int CardNumber, int IllustrationOffset), CardTileControls> _tileLookup = [];
    private readonly Dictionary<(int CardNumber, int IllustrationOffset), CardLookupResult> _cardLookup = [];
    private readonly HashSet<(int CardNumber, int IllustrationOffset)> _loadedCardKeys = [];
    private readonly HashSet<(int CardNumber, int IllustrationOffset)> _failedCardKeys = [];
    private readonly HashSet<(int CardNumber, int IllustrationOffset)> _queuedCardKeys = [];
    private CancellationTokenSource? _reloadDebounceCancellationTokenSource;
    private CancellationTokenSource? _imageLoadingCancellationTokenSource;
    private IReadOnlyList<CardLookupResult> _currentCards = [];
    private bool _isInitializingCardTypeFilter;
    private bool _isFilteringCardTypeOptions;
    private bool _isLoadingCards;
    private bool _reloadCardsPending;
    private bool _viewportLoadRequestPending;
    private bool _cancelViewportLoadRequested;
    private int _imageLoadingSessionId;
    private string? _currentSelectedCardType;
    private string? _currentCardNameKeyword;

    public MainForm(
        CardRepository repository,
        CardImageCache imageCache,
        YgoCardSearchService searchService,
        YgoCardDetailService cardDetailService)
    {
        _repository = repository;
        _imageCache = imageCache;
        _searchService = searchService;
        _cardDetailService = cardDetailService;
        _loadingPlaceholderImage = CreateLoadingPlaceholderImage();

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
            Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
            HorizontalScroll = { Enabled = false, Visible = false }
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
        _imageFlowPanel.Scroll += (_, _) => RequestViewportImageLoading(cancelPendingLoads: true);
        _imageFlowPanel.ClientSizeChanged += (_, _) => RequestViewportImageLoading(cancelPendingLoads: true);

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

    private static Image CreateLoadingPlaceholderImage()
    {
        var bitmap = new Bitmap(360, 512);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.Clear(Color.FromArgb(245, 245, 245));

        using var cardBrush = new SolidBrush(Color.FromArgb(226, 232, 240));
        graphics.FillRectangle(cardBrush, 24, 24, bitmap.Width - 48, bitmap.Height - 48);

        using var lineBrush = new SolidBrush(Color.FromArgb(203, 213, 225));
        graphics.FillRectangle(lineBrush, 48, bitmap.Height - 116, bitmap.Width - 96, 18);
        graphics.FillRectangle(lineBrush, 48, bitmap.Height - 84, bitmap.Width - 132, 18);

        return bitmap;
    }

    private void UpdateMainLayout()
    {
        var sidebarLeft = ClientSize.Width - FormPadding - SidebarWidth;
        var contentWidth = Math.Max(200, sidebarLeft - SidebarGap - FormPadding);
        var contentHeight = Math.Max(200, ClientSize.Height - (FormPadding * 2));

        _imageFlowPanel.Bounds = new Rectangle(FormPadding, FormPadding, contentWidth, contentHeight);
        _imageFlowPanel.AutoScrollPosition = new Point(0, Math.Abs(_imageFlowPanel.AutoScrollPosition.Y));
        _importButton.Location = new Point(sidebarLeft, FormPadding);
        _cardTypeComboBox.Location = new Point(sidebarLeft, _importButton.Bottom + 12);
        _cardNameSearchTextBox.Location = new Point(sidebarLeft, _cardTypeComboBox.Bottom + 8);
        _statusLabel.Location = new Point(sidebarLeft, _cardNameSearchTextBox.Bottom + 8);
        _statusLabel.Height = Math.Max(180, ClientSize.Height - _statusLabel.Top - FormPadding);
    }

    private async Task InitializeAsync()
    {
        await LoadCardTypeOptionsAsync();
        await LoadAllCardsAsync();
    }

    private async Task LoadCardTypeOptionsAsync()
    {
        var cardTypes = await Task.Run(_repository.GetCardTypes);

        _isInitializingCardTypeFilter = true;
        try
        {
            _allCardTypeOptions.Clear();
            _allCardTypeOptions.Add(new CardTypeFilterOption(null, "全部"));

            foreach (var cardType in cardTypes)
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

        var selectedCardType = GetSelectedCardType();
        if (string.Equals(_currentSelectedCardType, selectedCardType, StringComparison.Ordinal))
        {
            return;
        }

        ScheduleReloadCards();
    }

    private async Task HandleCardNameSearchChangedAsync()
    {
        if (!IsHandleCreated)
        {
            return;
        }

        ScheduleReloadCards();
    }

    private void ScheduleReloadCards()
    {
        CancelPendingReloadDebounce();
        var cancellationTokenSource = new CancellationTokenSource();
        _reloadDebounceCancellationTokenSource = cancellationTokenSource;
        _ = DebounceReloadCardsAsync(cancellationTokenSource);
    }

    private async Task DebounceReloadCardsAsync(CancellationTokenSource cancellationTokenSource)
    {
        try
        {
            await Task.Delay(ReloadDebounceDelayMs, cancellationTokenSource.Token);
            if (cancellationTokenSource.Token.IsCancellationRequested || IsDisposed || !IsHandleCreated)
            {
                return;
            }

            await RequestReloadCardsAsync();
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            if (ReferenceEquals(_reloadDebounceCancellationTokenSource, cancellationTokenSource))
            {
                _reloadDebounceCancellationTokenSource = null;
            }

            cancellationTokenSource.Dispose();
        }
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
            _statusLabel.Text = "正在从服务器读取数据库...";

            _currentSelectedCardType = GetSelectedCardType();
            _currentCardNameKeyword = GetCardNameKeyword();
            _currentCards = await Task.Run(() =>
                _repository.GetAllCardSummaries(_currentSelectedCardType, _currentCardNameKeyword).ToList());

            ResetCardViewState();

            _imageFlowPanel.SuspendLayout();

            foreach (var card in _currentCards)
            {
                var tile = CreateCardTile(card);
                var key = GetCardKey(card);
                _tileLookup[key] = tile;
                _cardLookup[key] = card;
                _imageFlowPanel.Controls.Add(tile.Container);
            }

            _imageFlowPanel.ResumeLayout(performLayout: true);

            UpdateLazyLoadingStatus();

            if (_currentCards.Count > 0)
            {
                ScheduleViewportImageLoading(cancelPendingLoads: false);
            }
        }
        catch (Exception ex)
        {
            _statusLabel.Text = $"加载失败: {ex.Message}";
        }
        finally
        {
            _isLoadingCards = false;

            if (_reloadCardsPending)
            {
                _reloadCardsPending = false;
                await LoadAllCardsAsync();
            }
        }
    }

    private void ResetCardViewState()
    {
        CancelActiveImageLoading();
        _imageFlowPanel.Controls.Clear();
        DisposeLoadedImages();
        _tileLookup.Clear();
        _cardLookup.Clear();
        _loadedCardKeys.Clear();
        _failedCardKeys.Clear();
        _queuedCardKeys.Clear();
        _imageFlowPanel.AutoScrollPosition = Point.Empty;
    }

    private CardTileControls CreateCardTile(CardLookupResult card)
    {
        var container = new Panel
        {
            Width = 182,
            Height = 301,
            Margin = new Padding(0, 0, 16, 16),
            BorderStyle = BorderStyle.FixedSingle,
            BackColor = Color.White
        };

        var pictureBox = new PictureBox
        {
            Dock = DockStyle.Top,
            Height = 231,
            BackColor = Color.FromArgb(245, 245, 245),
            SizeMode = PictureBoxSizeMode.Zoom,
            Cursor = Cursors.Hand,
            Image = _loadingPlaceholderImage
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
            Text = BuildCardQuantityText(card)
        };

        var tile = new CardTileControls(container, pictureBox, titleLabel, quantityLabel);

        pictureBox.Click += (_, _) => ShowGroupedDetails(card);
        titleLabel.Click += (_, _) => ShowGroupedDetails(card);
        quantityLabel.Click += (_, _) => ShowGroupedDetails(card);
        container.Click += (_, _) => ShowGroupedDetails(card);
        pictureBox.MouseWheel += HandleTileMouseWheel;
        titleLabel.MouseWheel += HandleTileMouseWheel;
        quantityLabel.MouseWheel += HandleTileMouseWheel;
        container.MouseWheel += HandleTileMouseWheel;

        container.Controls.Add(quantityLabel);
        container.Controls.Add(titleLabel);
        container.Controls.Add(pictureBox);

        return tile;
    }

    private void HandleTileMouseWheel(object? sender, MouseEventArgs e)
    {
        RequestViewportImageLoading(cancelPendingLoads: true);
    }

    private void RequestViewportImageLoading(bool cancelPendingLoads)
    {
        if (_isLoadingCards || _currentCards.Count == 0 || !IsHandleCreated || IsDisposed)
        {
            return;
        }

        _cancelViewportLoadRequested |= cancelPendingLoads;
        if (_viewportLoadRequestPending)
        {
            return;
        }

        _viewportLoadRequestPending = true;
        try
        {
            BeginInvoke(new Action(() =>
            {
                _viewportLoadRequestPending = false;
                var shouldCancelPendingLoads = _cancelViewportLoadRequested;
                _cancelViewportLoadRequested = false;
                ScheduleViewportImageLoading(shouldCancelPendingLoads);
            }));
        }
        catch (InvalidOperationException)
        {
            _viewportLoadRequestPending = false;
        }
    }

    private void ScheduleViewportImageLoading(bool cancelPendingLoads)
    {
        if (_currentCards.Count == 0)
        {
            UpdateLazyLoadingStatus();
            return;
        }

        if (cancelPendingLoads)
        {
            CancelActiveImageLoading();
        }

        var imageLoadingSession = GetOrCreateImageLoadingSession();
        if (imageLoadingSession is null)
        {
            return;
        }

        foreach (var card in GetViewportCandidates())
        {
            var key = GetCardKey(card);
            if (_loadedCardKeys.Contains(key) || _failedCardKeys.Contains(key) || _queuedCardKeys.Contains(key))
            {
                continue;
            }

            _queuedCardKeys.Add(key);
            _ = LoadCardImageAsync(card, imageLoadingSession.Value.SessionId, imageLoadingSession.Value.CancellationToken);
        }

        UpdateLazyLoadingStatus();
    }

    private (int SessionId, CancellationToken CancellationToken)? GetOrCreateImageLoadingSession()
    {
        if (_imageLoadingCancellationTokenSource is null)
        {
            _imageLoadingCancellationTokenSource = new CancellationTokenSource();
            Interlocked.Increment(ref _imageLoadingSessionId);
        }

        return (Volatile.Read(ref _imageLoadingSessionId), _imageLoadingCancellationTokenSource.Token);
    }

    private IReadOnlyList<CardLookupResult> GetViewportCandidates()
    {
        var viewportTop = 0;
        var viewportBottom = _imageFlowPanel.ClientSize.Height;
        var lazyLoadBottom = viewportBottom + (GetEstimatedRowHeight() * LazyLoadAheadRowCount);
        var candidates = new List<CardLookupResult>();

        foreach (var card in _currentCards)
        {
            if (!_tileLookup.TryGetValue(GetCardKey(card), out var tile))
            {
                continue;
            }

            var bounds = _imageFlowPanel.RectangleToClient(tile.Container.RectangleToScreen(tile.Container.ClientRectangle));
            if (bounds.Bottom < viewportTop)
            {
                continue;
            }

            if (bounds.Top > lazyLoadBottom)
            {
                continue;
            }

            candidates.Add(card);
        }

        return candidates;
    }

    private int GetEstimatedRowHeight()
    {
        if (_tileLookup.Count == 0)
        {
            return 317;
        }

        var firstTile = _tileLookup.Values.First();
        return firstTile.Container.Height + firstTile.Container.Margin.Vertical;
    }

    private async Task LoadCardImageAsync(
        CardLookupResult card,
        int sessionId,
        CancellationToken cancellationToken)
    {
        var key = GetCardKey(card);
        var semaphoreEntered = false;

        try
        {
            await _imageLoadingSemaphore.WaitAsync(cancellationToken);
            semaphoreEntered = true;

            var image = await _imageCache.GetImageAsync(card.IllustrationNumber, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();

            if (image is null)
            {
                RunOnUiThread(() => ApplyImageLoadFailure(card, sessionId));
                return;
            }

            if (!RunOnUiThread(() => ApplyLoadedImage(card, image, sessionId)))
            {
                image.Dispose();
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            RunOnUiThread(() =>
            {
                if (IsCurrentImageLoadingSession(sessionId))
                {
                    _statusLabel.Text = $"图片后台加载失败: {ex.Message}";
                }
            });
        }
        finally
        {
            if (semaphoreEntered)
            {
                _imageLoadingSemaphore.Release();
            }

            RunOnUiThread(() =>
            {
                _queuedCardKeys.Remove(key);
                UpdateLazyLoadingStatus();
            });
        }
    }

    private void ApplyLoadedImage(CardLookupResult card, Image image, int sessionId)
    {
        var key = GetCardKey(card);
        if (!IsCurrentImageLoadingSession(sessionId)
            || !_tileLookup.TryGetValue(key, out var tile))
        {
            image.Dispose();
            return;
        }

        tile.PictureBox.Image = image;
        tile.PictureBox.BackColor = Color.White;
        tile.TitleLabel.Text = BuildCardTitle(card);
        _loadedCardKeys.Add(key);
        _failedCardKeys.Remove(key);
        _loadedImages.Add(image);
    }

    private void ApplyImageLoadFailure(CardLookupResult card, int sessionId)
    {
        var key = GetCardKey(card);
        if (!IsCurrentImageLoadingSession(sessionId)
            || !_tileLookup.TryGetValue(key, out var tile))
        {
            return;
        }

        tile.PictureBox.Image = null;
        tile.PictureBox.BackColor = Color.Gainsboro;
        tile.TitleLabel.Text = $"{BuildCardTitle(card)}\n图片下载失败";
        _failedCardKeys.Add(key);
    }

    private void UpdateLazyLoadingStatus()
    {
        var totalCount = _currentCards.Count;
        if (totalCount == 0)
        {
            _statusLabel.Text = BuildLoadedStatus(0, 0);
            return;
        }

        var readyCount = _loadedCardKeys.Count;
        var failedCount = _failedCardKeys.Count;
        var pendingCount = _queuedCardKeys.Count;

        if (readyCount + failedCount >= totalCount)
        {
            _statusLabel.Text = BuildLoadedStatus(readyCount, failedCount);
            return;
        }

        _statusLabel.Text = pendingCount > 0
            ? BuildLazyLoadingStatus(readyCount, failedCount, "正在按视口加载图片")
            : BuildLazyLoadingStatus(readyCount, failedCount, "继续滚动会加载更多图片");
    }

    private static (int CardNumber, int IllustrationOffset) GetCardKey(CardLookupResult card)
    {
        return (card.CardNumber, card.IllustrationOffset);
    }

    private static string BuildCardTitle(CardLookupResult card)
    {
        return string.IsNullOrWhiteSpace(card.CardName) ? "未命名卡片" : card.CardName;
    }

    private static string BuildCardQuantityText(CardLookupResult card)
    {
        var languageParts = new List<string>();

        AppendLanguageQuantity(languageParts, "日版", card.JapaneseQuantity);
        AppendLanguageQuantity(languageParts, "港版", card.HongKongQuantity);
        AppendLanguageQuantity(languageParts, "简中", card.SimplifiedChineseQuantity);

        return languageParts.Count == 0
            ? $"总数量: {card.TotalQuantity}"
            : $"总数量: {card.TotalQuantity} ({string.Join("/", languageParts)})";
    }

    private static void AppendLanguageQuantity(List<string> parts, string languageName, int quantity)
    {
        if (quantity > 0)
        {
            parts.Add($"{languageName}{quantity}");
        }
    }

    private string BuildLazyLoadingStatus(int readyCount, int failedCount, string suffix)
    {
        return $"已加载 {_currentCards.Count} 张卡图{BuildFilterStatusSuffix(_currentSelectedCardType, _currentCardNameKeyword)}，{suffix}，已就绪 {readyCount}/{_currentCards.Count}"
            + (failedCount > 0 ? $"，失败 {failedCount}" : string.Empty);
    }

    private string BuildLoadedStatus(int readyCount, int failedCount)
    {
        return $"已加载 {_currentCards.Count} 张卡图{BuildFilterStatusSuffix(_currentSelectedCardType, _currentCardNameKeyword)}，已就绪 {readyCount}/{_currentCards.Count}"
            + (failedCount > 0 ? $"，失败 {failedCount}" : string.Empty)
            + $"，缓存目录: {_imageCache.ImageDirectory}";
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

        if (selectedOption == normalizedOption
            && string.Equals(_cardTypeComboBox.Text, normalizedOption.DisplayName, StringComparison.Ordinal))
        {
            return;
        }

        ApplyCardTypeFilter(normalizedOption.DisplayName, normalizedOption);
        ScheduleReloadCards();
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

    private bool IsCurrentImageLoadingSession(int sessionId)
    {
        return sessionId == Volatile.Read(ref _imageLoadingSessionId);
    }

    private bool RunOnUiThread(Action action)
    {
        if (IsDisposed || !IsHandleCreated)
        {
            return false;
        }

        if (InvokeRequired)
        {
            try
            {
                BeginInvoke(action);
                return true;
            }
            catch (ObjectDisposedException)
            {
                return false;
            }
            catch (InvalidOperationException)
            {
                return false;
            }
        }

        action();
        return true;
    }

    private string BuildFilterStatusSuffix(string? cardType, string? cardNameKeyword)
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
            _statusLabel.Text = "正在写入服务器数据库...";
            var importResult = await Task.Run(() => _repository.ImportCards(dialog.ImportRequests));
            var cardTypeNameUpdateSummary = await PopulateImportedCardTypeNamesAsync(importResult.NewCards);
            _statusLabel.Text = $"已导入 {importResult.ImportedInventoryCount} 条记录{cardTypeNameUpdateSummary}，正在刷新总览...";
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

    private async Task<string> PopulateImportedCardTypeNamesAsync(IReadOnlyList<ImportedCardIdentity> newCards)
    {
        if (newCards.Count == 0)
        {
            return string.Empty;
        }

        _statusLabel.Text = $"已新增 {newCards.Count} 张卡片，正在补全 card_typeName...";
        var batchResult = await _cardDetailService.GetCardTypeNamesAsync(
            newCards.Select(static item => item.CardNumber).ToArray());

        var updatedCount = await Task.Run(() =>
            _repository.UpdateCardTypeNames(batchResult.CardTypeNamesByCardNumber));
        if (batchResult.FailedCardNumbers.Count == 0)
        {
            return updatedCount > 0 ? $"，已补全 {updatedCount} 个 card_typeName" : string.Empty;
        }

        return updatedCount > 0
            ? $"，已补全 {updatedCount} 个 card_typeName，另有 {batchResult.FailedCardNumbers.Count} 张未补全"
            : $"，但有 {batchResult.FailedCardNumbers.Count} 张未能补全 card_typeName";
    }

    private void ToggleLoadingState(bool enabled)
    {
        _importButton.Enabled = enabled;
        _cardTypeComboBox.Enabled = enabled;
        _cardNameSearchTextBox.Enabled = enabled;
    }

    private void CancelActiveImageLoading()
    {
        var cancellationTokenSource = Interlocked.Exchange(ref _imageLoadingCancellationTokenSource, null);
        if (cancellationTokenSource is null)
        {
            return;
        }

        cancellationTokenSource.Cancel();
        cancellationTokenSource.Dispose();
        Interlocked.Increment(ref _imageLoadingSessionId);
    }

    private void CancelPendingReloadDebounce()
    {
        var cancellationTokenSource = Interlocked.Exchange(ref _reloadDebounceCancellationTokenSource, null);
        if (cancellationTokenSource is null)
        {
            return;
        }

        cancellationTokenSource.Cancel();
        cancellationTokenSource.Dispose();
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
            CancelPendingReloadDebounce();
            CancelActiveImageLoading();
            DisposeLoadedImages();
            _imageLoadingSemaphore.Dispose();
            _loadingPlaceholderImage.Dispose();
            _cardDetailService.Dispose();
            _searchService.Dispose();
        }

        base.Dispose(disposing);
    }
}
