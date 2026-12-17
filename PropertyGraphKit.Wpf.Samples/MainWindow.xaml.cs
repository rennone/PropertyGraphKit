using System.Windows;
using PropertyGraphKit.Core.Inheritance;
using PropertyGraphKit.Samples.Models;

namespace PropertyGraphKit.Wpf.Samples;

public partial class MainWindow : Window
{
    private readonly InheritanceContext _history = new();
    private readonly InheritanceAsset _asset = new(Hoge.Definition);
    private readonly Hoge _parent;
    private readonly Hoge _child;

    public MainWindow()
    {
        InitializeComponent();
        _parent = new Hoge(null, _history);
        _child = new Hoge(_parent, _history);
        _asset.Field("value-a").SetScalar(42);
        ParentPanel.Model = _parent;
        ChildPanel.Model = _child;
        _history.HistoryChanged += HistoryChanged;
        UpdateButtons();
    }

    private void HistoryChanged(object? sender, EventArgs e) => UpdateButtons();

    private void UpdateButtons()
    {
        UndoButton.IsEnabled = _history.CanUndo;
        RedoButton.IsEnabled = _history.CanRedo;
    }

    private void Undo_Click(object sender, RoutedEventArgs e) => _history.Undo();
    private void Redo_Click(object sender, RoutedEventArgs e) => _history.Redo();

    private void OpenSchemaEditor_Click(object sender, RoutedEventArgs e)
        => new SchemaEditorWindow { Owner = this }.ShowDialog();

    private void UseAsset_Click(object sender, RoutedEventArgs e)
        => _child.SetAssetSources(UseAsset.IsChecked == true ? [_asset] : []);

    private void AddItem_Click(object sender, RoutedEventArgs e)
    {
        using var item = new Child { Name = $"要素 {_parent.Children.Count + 1}" };
        _parent.Children.Add(item);
    }

    protected override void OnClosed(EventArgs e)
    {
        _history.HistoryChanged -= HistoryChanged;
        ChildPanel.Model = null;
        ParentPanel.Model = null;
        _child.Dispose();
        _parent.Dispose();
        base.OnClosed(e);
    }
}
