namespace MyCardBase.WinForms;

internal sealed class MoveGroupedCardsForm : Form
{
    private readonly GroupedCardDetail _detail;
    private readonly ComboBox _quantityComboBox;
    private readonly ComboBox _locationComboBox;

    public MoveGroupedCardsForm(GroupedCardDetail detail, IReadOnlyList<StorageLocationOption> targetLocations)
    {
        _detail = detail;

        Text = "修改位置";
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        ClientSize = new Size(360, 180);

        var rootLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 4,
            Padding = new Padding(16, 16, 16, 12)
        };
        rootLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        rootLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        rootLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        rootLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        rootLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        rootLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var quantityLabel = new Label
        {
            AutoSize = true,
            Text = "数量",
            Anchor = AnchorStyles.Left,
            Margin = new Padding(0, 6, 12, 0)
        };
        _quantityComboBox = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            Dock = DockStyle.Top,
            Margin = new Padding(0, 0, 0, 12)
        };
        _quantityComboBox.Items.AddRange(Enumerable.Range(1, detail.Quantity).Cast<object>().ToArray());
        if (_quantityComboBox.Items.Count > 0)
        {
            _quantityComboBox.SelectedIndex = 0;
        }

        var locationLabel = new Label
        {
            AutoSize = true,
            Text = "位置",
            Anchor = AnchorStyles.Left,
            Margin = new Padding(0, 6, 12, 0)
        };
        _locationComboBox = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            Dock = DockStyle.Top
        };
        _locationComboBox.Items.AddRange(targetLocations.Cast<object>().ToArray());
        if (_locationComboBox.Items.Count > 0)
        {
            _locationComboBox.SelectedIndex = 0;
        }

        var buttonPanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Right,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            AutoSize = true
        };

        var confirmButton = new Button
        {
            Text = "确定",
            AutoSize = true,
            Padding = new Padding(14, 6, 14, 6)
        };
        confirmButton.Click += ConfirmButton_Click;

        var cancelButton = new Button
        {
            Text = "取消",
            AutoSize = true,
            Padding = new Padding(14, 6, 14, 6),
            DialogResult = DialogResult.Cancel
        };

        buttonPanel.Controls.Add(confirmButton);
        buttonPanel.Controls.Add(cancelButton);

        rootLayout.Controls.Add(quantityLabel, 0, 0);
        rootLayout.Controls.Add(_quantityComboBox, 1, 0);
        rootLayout.Controls.Add(locationLabel, 0, 1);
        rootLayout.Controls.Add(_locationComboBox, 1, 1);
        rootLayout.SetColumnSpan(buttonPanel, 2);
        rootLayout.Controls.Add(buttonPanel, 0, 3);

        Controls.Add(rootLayout);

        AcceptButton = confirmButton;
        CancelButton = cancelButton;
    }

    public MoveGroupedCardsRequest? MoveRequest { get; private set; }

    private void ConfirmButton_Click(object? sender, EventArgs e)
    {
        if (_quantityComboBox.SelectedItem is not int quantity)
        {
            MessageBox.Show(this, "请选择要移动的数量。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        if (_locationComboBox.SelectedItem is not StorageLocationOption location)
        {
            MessageBox.Show(this, "请选择新的位置。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        MoveRequest = new MoveGroupedCardsRequest(
            _detail.VersionId,
            _detail.LocationId,
            location.LocationId,
            _detail.Language,
            quantity);

        DialogResult = DialogResult.OK;
        Close();
    }
}
