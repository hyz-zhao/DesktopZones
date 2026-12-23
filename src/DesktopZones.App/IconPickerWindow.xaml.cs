using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using DesktopZones.Core.Desktop;
using DesktopZones.Core.Zones;

namespace DesktopZones.App;

public partial class IconPickerWindow : Window
{
    private readonly DesktopIconPickerCatalog _catalog;
    private readonly Dictionary<DesktopIconPickerEntry, PickerRow> _rows;
    private readonly Func<IReadOnlyList<DesktopIconPickerEntry>, string?> _confirm;

    internal IconPickerWindow(string zoneTitle, DesktopIconPickerCatalog catalog, Func<IReadOnlyList<DesktopIconPickerEntry>, string?> confirm)
    {
        _catalog = catalog;
        _confirm = confirm;
        _rows = catalog.Items.ToDictionary(entry => entry, entry => new PickerRow(entry));
        InitializeComponent();
        TargetText.Text = $"添加到「{zoneTitle}」";
        ConfirmButton.ToolTip = TargetText.Text;
        SearchInput.TextChanged += (_, _) => ApplyFilters();
        KindFilter.SelectionChanged += (_, _) => ApplyFilters();
        UngroupedFilter.Checked += (_, _) => ApplyFilters();
        UngroupedFilter.Unchecked += (_, _) => ApplyFilters();
        foreach (var row in _rows.Values) row.PropertyChanged += (_, _) => UpdateSelectionSummary();
        ApplyFilters();
    }

    private void ApplyFilters()
    {
        var kind = (KindFilter.SelectedItem as ComboBoxItem)?.Tag as DesktopIconKind?;
        var matches = _catalog.Filter(SearchInput.Text, kind, UngroupedFilter.IsChecked == true);
        ResultList.ItemsSource = matches.Select(entry => _rows[entry]).ToArray();
        if (ResultList.Items.Count > 0) ResultList.ScrollIntoView(ResultList.Items[0]);
        ResultText.Text = $"显示 {matches.Count} / {_catalog.Items.Count} 个桌面图标 · 未分组优先";
        EmptyState.Visibility = matches.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        EmptyTitle.Text = _catalog.Items.Count == 0 ? "还没有扫描到桌面图标" : "没有符合条件的图标";
        EmptyDetail.Text = _catalog.Items.Count == 0 ? "请返回管理窗口，重新扫描桌面。" : "试试其他关键词，或点「重置筛选」。";
        UpdateSelectionSummary();
    }

    private void UpdateSelectionSummary()
    {
        var checkedRows = _rows.Values.Where(row => row.IsChecked).ToArray();
        var hidden = checkedRows.Length - ResultList.Items.OfType<PickerRow>().Count(row => row.IsChecked);
        SelectionText.Text = $"已勾选 {checkedRows.Length} 项" + (hidden > 0 ? $" · {hidden} 项不在当前筛选中" : "");
        var moving = checkedRows.Count(row => row.Entry.Status == DesktopIconPickerStatus.InAnotherZone);
        TransferText.Text = moving > 0 ? $"其中 {moving} 项将从其他区域移入，只更改归属。" : "只添加打开入口，原桌面图标和文件保留。";
        ClearSelectionButton.IsEnabled = ConfirmButton.IsEnabled = checkedRows.Length > 0;
    }

    private void Confirm_Click(object sender, RoutedEventArgs e)
    {
        var entries = _catalog.Items.Where(entry => _rows[entry].IsChecked && entry.CanAdd).ToArray();
        if (entries.Length == 0) return;
        var error = _confirm(entries);
        if (error is null)
        {
            DialogResult = true;
        }
        else
        {
            ErrorText.Text = error;
            ErrorText.Visibility = Visibility.Visible;
        }
    }

    private void ResetFilters_Click(object sender, RoutedEventArgs e)
    {
        SearchInput.Clear();
        KindFilter.SelectedIndex = 0;
        UngroupedFilter.IsChecked = false;
        SearchInput.Focus();
    }

    private void ClearSelection_Click(object sender, RoutedEventArgs e)
    {
        foreach (var row in _rows.Values) row.IsChecked = false;
        ErrorText.Visibility = Visibility.Collapsed;
    }

    private sealed class PickerRow(DesktopIconPickerEntry entry) : INotifyPropertyChanged
    {
        private bool _isChecked;
        public DesktopIconPickerEntry Entry { get; } = entry;
        public DesktopIcon Icon => Entry.Icon;
        public string Name => Icon.DisplayName;
        public string Source => DesktopIconLabels.Location(Icon);
        public string Kind => DesktopIconLabels.Kind(Icon.Kind);
        public bool CanAdd => Entry.CanAdd;
        public string AccessibleName => $"勾选 {Name}，{Ownership}";
        public string Ownership => Entry.Status switch
        {
            DesktopIconPickerStatus.InTargetZone => "已添加到此区域",
            DesktopIconPickerStatus.InAnotherZone => $"将从「{Entry.OwnerTitle}」移入",
            DesktopIconPickerStatus.Ambiguous => "身份重复，无法添加",
            _ => "未分组",
        };
        public string Detail => $"{Name} · {Kind}\n{DesktopIconLabels.Source(Icon)}\n{Ownership}";

        public bool IsChecked
        {
            get => _isChecked;
            set
            {
                var next = value && CanAdd;
                if (_isChecked == next) return;
                _isChecked = next;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsChecked)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }
}
