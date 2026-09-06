namespace MyCardBase.WinForms;

internal sealed class ConnectionForm : Form
{
    private readonly TextBox _serverUrlTextBox;
    private readonly Label _statusLabel;
    private readonly Button _testButton;
    private readonly Button _saveButton;
    private readonly Button _cancelButton;
    private readonly string _apiKey;

    public ConnectionForm(string apiKey, string? initialServerUrl = null, string? initialError = null)
    {
        _apiKey = apiKey;
        Text = "MyCardBase 服务器连接";
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ClientSize = new Size(560, 238);
        Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Regular, GraphicsUnit.Point);

        var rootLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 5,
            Padding = new Padding(20)
        };
        rootLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        rootLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        rootLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        rootLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        rootLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var descriptionLabel = new Label
        {
            AutoSize = true,
            MaximumSize = new Size(510, 0),
            Text = "客户端连接当前终端上的 MyCardBase Server，本地后端再访问共享的 PostgreSQL 数据库。",
            Margin = new Padding(0, 0, 0, 14)
        };

        var addressLabel = new Label
        {
            AutoSize = true,
            Text = "服务器地址",
            Margin = new Padding(0, 0, 0, 6)
        };

        _serverUrlTextBox = new TextBox
        {
            Dock = DockStyle.Top,
            PlaceholderText = "例如 http://127.0.0.1:5080",
            Text = initialServerUrl ?? "http://127.0.0.1:5080",
            Margin = new Padding(0, 0, 0, 10)
        };

        _statusLabel = new Label
        {
            AutoSize = true,
            ForeColor = string.IsNullOrWhiteSpace(initialError) ? Color.DimGray : Color.Firebrick,
            Text = initialError ?? "连接成功后，地址会保存在当前电脑。",
            Margin = new Padding(0, 0, 0, 12)
        };

        var buttonPanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false,
            Margin = new Padding(0)
        };

        _saveButton = CreateButton("保存并进入");
        _testButton = CreateButton("测试连接");
        _cancelButton = CreateButton("取消");

        _saveButton.Click += async (_, _) => await SaveAsync();
        _testButton.Click += async (_, _) => await TestConnectionAsync(saveOnSuccess: false);
        _cancelButton.Click += (_, _) =>
        {
            DialogResult = DialogResult.Cancel;
            Close();
        };

        buttonPanel.Controls.Add(_saveButton);
        buttonPanel.Controls.Add(_testButton);
        buttonPanel.Controls.Add(_cancelButton);

        rootLayout.Controls.Add(descriptionLabel, 0, 0);
        rootLayout.Controls.Add(addressLabel, 0, 1);
        rootLayout.Controls.Add(_serverUrlTextBox, 0, 2);
        rootLayout.Controls.Add(_statusLabel, 0, 3);
        rootLayout.Controls.Add(buttonPanel, 0, 4);
        Controls.Add(rootLayout);

        AcceptButton = _saveButton;
        CancelButton = _cancelButton;
        Shown += (_, _) =>
        {
            _serverUrlTextBox.Focus();
            _serverUrlTextBox.SelectAll();
        };
    }

    public ServerSettings? SelectedSettings { get; private set; }

    private static Button CreateButton(string text)
    {
        return new Button
        {
            Text = text,
            AutoSize = true,
            MinimumSize = new Size(100, 34),
            Margin = new Padding(8, 0, 0, 0),
            Padding = new Padding(8, 2, 8, 2)
        };
    }

    private async Task SaveAsync()
    {
        await TestConnectionAsync(saveOnSuccess: true);
    }

    private async Task TestConnectionAsync(bool saveOnSuccess)
    {
        try
        {
            ToggleBusy(true);
            _statusLabel.ForeColor = Color.DimGray;
            _statusLabel.Text = "正在连接服务器...";

            var settings = new ServerSettings(
                ServerSettings.NormalizeServerUrl(_serverUrlTextBox.Text));
            var serverUri = settings.GetServerUri();

            var health = await Task.Run(() =>
            {
                using var repository = new CardRepository(serverUri, _apiKey);
                return repository.GetServerHealth();
            });

            if (!string.Equals(health.Status, "ok", StringComparison.OrdinalIgnoreCase)
                || !string.Equals(health.Database, "connected", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("服务器已响应，但数据库不可用。");
            }

            _statusLabel.ForeColor = Color.SeaGreen;
            _statusLabel.Text = "连接成功，服务器数据库可用。";

            if (!saveOnSuccess)
            {
                return;
            }

            ServerSettingsStore.Save(settings);
            SelectedSettings = settings;
            DialogResult = DialogResult.OK;
            Close();
        }
        catch (Exception exception)
        {
            _statusLabel.ForeColor = Color.Firebrick;
            _statusLabel.Text = exception.Message;
        }
        finally
        {
            ToggleBusy(false);
        }
    }

    private void ToggleBusy(bool isBusy)
    {
        _serverUrlTextBox.Enabled = !isBusy;
        _testButton.Enabled = !isBusy;
        _saveButton.Enabled = !isBusy;
        _cancelButton.Enabled = !isBusy;
        UseWaitCursor = isBusy;
    }
}
