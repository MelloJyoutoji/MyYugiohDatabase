using System.ComponentModel;

namespace MyCardBase.WinForms;

internal sealed class GroupedDetailsForm : Form
{
    private readonly CardRepository _repository;
    private readonly int _cardNumber;
    private readonly int _illustrationOffset;
    private readonly BindingSource _bindingSource = new();
    private readonly DataGridView _gridView;
    private readonly Button _confirmButton;
    private readonly Label _summaryLabel;
    private List<GroupedDetailRowModel> _rows = [];

    public GroupedDetailsForm(CardRepository repository, string title, int cardNumber, int illustrationOffset)
    {
        _repository = repository;
        _cardNumber = cardNumber;
        _illustrationOffset = illustrationOffset;

        Text = title;
        StartPosition = FormStartPosition.CenterParent;
        MinimumSize = new Size(880, 420);
        Size = new Size(980, 520);

        _gridView = CreateGridView();
        _confirmButton = new Button
        {
            Text = "确认",
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(18, 6, 18, 6),
            Anchor = AnchorStyles.Right
        };
        _summaryLabel = new Label
        {
            AutoSize = true,
            Anchor = AnchorStyles.Left,
            ForeColor = Color.DimGray,
            Padding = new Padding(0, 8, 0, 0)
        };

        _confirmButton.Click += ConfirmButton_Click;
        _gridView.CellContentClick += GridView_CellContentClick;
        _gridView.CellFormatting += GridView_CellFormatting;
        _gridView.DataError += (_, _) => { };

        var bottomPanel = new TableLayoutPanel
        {
            Dock = DockStyle.Bottom,
            Height = 56,
            ColumnCount = 2,
            Padding = new Padding(12, 8, 12, 12)
        };
        bottomPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        bottomPanel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bottomPanel.Controls.Add(_summaryLabel, 0, 0);
        bottomPanel.Controls.Add(_confirmButton, 1, 0);

        Controls.Add(_gridView);
        Controls.Add(bottomPanel);

        Load += async (_, _) => await ReloadDataAsync();
    }

    private DataGridView CreateGridView()
    {
        var grid = new DataGridView
        {
            Dock = DockStyle.Fill,
            AutoGenerateColumns = false,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            AllowUserToResizeRows = false,
            MultiSelect = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            RowHeadersVisible = false,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            EditMode = DataGridViewEditMode.EditOnEnter,
            DataSource = _bindingSource,
            BackgroundColor = Color.White,
            BorderStyle = BorderStyle.None
        };

        grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "Quantity",
            HeaderText = "数量",
            DataPropertyName = nameof(GroupedDetailRowModel.Quantity),
            SortMode = DataGridViewColumnSortMode.Automatic,
            FillWeight = 60,
            ValueType = typeof(int)
        });
        grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "Illustration",
            HeaderText = "插画",
            DataPropertyName = nameof(GroupedDetailRowModel.IllustrationDisplay),
            SortMode = DataGridViewColumnSortMode.Automatic,
            FillWeight = 120
        });
        grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "Rarity",
            HeaderText = "罕贵",
            DataPropertyName = nameof(GroupedDetailRowModel.Rarity),
            SortMode = DataGridViewColumnSortMode.Automatic,
            FillWeight = 80
        });
        grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "Language",
            HeaderText = "语种",
            DataPropertyName = nameof(GroupedDetailRowModel.Language),
            SortMode = DataGridViewColumnSortMode.Automatic,
            FillWeight = 80
        });
        grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "Location",
            HeaderText = "位置",
            DataPropertyName = nameof(GroupedDetailRowModel.StorageLocation),
            SortMode = DataGridViewColumnSortMode.Automatic,
            FillWeight = 120
        });
        grid.Columns.Add(new DataGridViewButtonColumn
        {
            Name = "Action",
            HeaderText = "操作",
            Text = "修改",
            UseColumnTextForButtonValue = true,
            SortMode = DataGridViewColumnSortMode.NotSortable,
            FillWeight = 70
        });

        return grid;
    }

    private async Task ReloadDataAsync()
    {
        var details = await Task.Run(() =>
            _repository.GetGroupedDetails(_cardNumber, _illustrationOffset));
        _rows = details.Select(detail => new GroupedDetailRowModel(detail)).ToList();
        _bindingSource.DataSource = new BindingList<GroupedDetailRowModel>(_rows);
        _confirmButton.Enabled = _rows.Count > 0;
        _summaryLabel.Text = _rows.Count == 0
            ? "没有找到对应明细。"
            : $"共 {_rows.Count} 组，当前总数 {_rows.Sum(row => row.Quantity)}。";
    }

    private async void ConfirmButton_Click(object? sender, EventArgs e)
    {
        try
        {
            _gridView.EndEdit();
            _bindingSource.EndEdit();

            var invalidRow = _rows.FirstOrDefault(row => row.Quantity < 0);
            if (invalidRow is not null)
            {
                throw new InvalidOperationException("数量不能小于 0。");
            }

            var changes = _rows
                .Where(row => row.Quantity != row.OriginalQuantity)
                .Select(row => new GroupedCardQuantityChange(
                    row.VersionId,
                    row.LocationId,
                    row.Language,
                    row.Quantity))
                .ToArray();

            await Task.Run(() => _repository.UpdateGroupedQuantities(changes));
            DialogResult = DialogResult.OK;
            Close();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "保存失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
            await ReloadDataAsync();
        }
    }

    private async void GridView_CellContentClick(object? sender, DataGridViewCellEventArgs e)
    {
        if (e.RowIndex < 0 || e.ColumnIndex < 0)
        {
            return;
        }

        if (_gridView.Columns[e.ColumnIndex].Name != "Action")
        {
            return;
        }

        if (_bindingSource[e.RowIndex] is not GroupedDetailRowModel row)
        {
            return;
        }

        var locations = await Task.Run(() => _repository.GetStorageLocations()
            .Where(location => location.LocationId != row.LocationId)
            .ToArray());

        using var form = new MoveGroupedCardsForm(row.Detail, locations);
        if (form.ShowDialog(this) != DialogResult.OK || form.MoveRequest is null)
        {
            return;
        }

        try
        {
            await Task.Run(() => _repository.MoveGroupedCards(form.MoveRequest));
            await ReloadDataAsync();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "修改失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private static void GridView_CellFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
    {
        if (sender is not DataGridView grid || e.RowIndex < 0 || e.ColumnIndex < 0)
        {
            return;
        }

        if (grid.Columns[e.ColumnIndex].Name == "Quantity" && e.Value is int quantity)
        {
            e.Value = quantity.ToString();
            e.FormattingApplied = true;
        }
    }

    private sealed class GroupedDetailRowModel
    {
        public GroupedDetailRowModel(GroupedCardDetail detail)
        {
            Detail = detail;
            Quantity = detail.Quantity;
            OriginalQuantity = detail.Quantity;
        }

        public GroupedCardDetail Detail { get; }

        public long VersionId => Detail.VersionId;

        public long LocationId => Detail.LocationId;

        public string IllustrationDisplay => Detail.IllustrationDisplay;

        public string Rarity => Detail.Rarity;

        public string Language => Detail.Language;

        public string StorageLocation => Detail.StorageLocation;

        public int OriginalQuantity { get; }

        public int Quantity { get; set; }
    }
}
