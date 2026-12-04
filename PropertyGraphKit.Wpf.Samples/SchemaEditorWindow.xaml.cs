using System.ComponentModel;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace PropertyGraphKit.Wpf.Samples;

/// <summary>外部定義から動的モデルを開き、親子の編集状態を保存するサンプルウィンドウ。</summary>
public partial class SchemaEditorWindow : Window
{
    private const string WindowTitle = "PropertyGraphKit — JSON スキーマ編集";
    private SchemaWorkspace? _workspace;
    private string? _savedPath;
    private bool _hasEdits;

    public SchemaEditorWindow()
    {
        InitializeComponent();
        OpenSchema(Path.Combine(AppContext.BaseDirectory, "Schemas", "Enemy.json"));
        RefreshCommands();
    }

    private void OpenSchema_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Title = "JSON 定義を開く", Filter = "JSON 定義 (*.json)|*.json" };
        if (dialog.ShowDialog(this) == true && ConfirmDiscard())
            OpenSchema(dialog.FileName);
    }

    private void OpenWorkspace_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Title = "編集状態を開く", Filter = "編集状態 (*.pgk.json)|*.pgk.json|JSON (*.json)|*.json" };
        if (dialog.ShowDialog(this) == true && ConfirmDiscard())
            OpenWorkspace(dialog.FileName);
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog
        {
            Title = "編集状態を保存",
            Filter = "編集状態 (*.pgk.json)|*.pgk.json",
            DefaultExt = ".pgk.json",
            FileName = _savedPath is null ? "workspace.pgk.json" : Path.GetFileName(_savedPath),
            InitialDirectory = _savedPath is null ? "" : Path.GetDirectoryName(_savedPath)
        };
        if (dialog.ShowDialog(this) == true)
            SaveWorkspace(dialog.FileName);
    }

    private void OpenSchema(string path)
        => WithStatus(() => ReplaceWorkspace(SchemaWorkspace.FromSchema(path), null), $"定義を開きました — {path}");

    private void OpenWorkspace(string path)
        => WithStatus(() => ReplaceWorkspace(SchemaWorkspace.Open(path), path), $"編集状態を開きました — {path}");

    private void AddAsset_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Asset を追加",
            Filter = "Asset 定義 (*.asset.json)|*.asset.json|JSON (*.json)|*.json",
            InitialDirectory = Path.Combine(AppContext.BaseDirectory, "Assets")
        };
        if (dialog.ShowDialog(this) == true)
            AddAsset(dialog.FileName);
    }

    private void AddAsset(string path)
    {
        if (_workspace is not { } workspace)
            return;
        WithStatus(() =>
        {
            workspace.AddAsset(path);
            AssetsChanged(workspace.Assets.Count - 1);
        }, $"Asset を追加しました — {path}");
    }

    private void RemoveAsset_Click(object sender, RoutedEventArgs e)
    {
        var index = AssetList.SelectedIndex;
        if (_workspace is not { } workspace || index < 0)
            return;
        workspace.RemoveAsset(index);
        AssetsChanged(Math.Min(index, workspace.Assets.Count - 1));
        Status.Text = "Asset を外しました。";
    }

    private void MoveAssetUp_Click(object sender, RoutedEventArgs e) => MoveAsset(-1);
    private void MoveAssetDown_Click(object sender, RoutedEventArgs e) => MoveAsset(1);

    private void MoveAsset(int direction)
    {
        var from = AssetList.SelectedIndex;
        var to = from + direction;
        if (_workspace is not { } workspace || from < 0 || to < 0 || to >= workspace.Assets.Count)
            return;
        workspace.MoveAsset(from, to);
        AssetsChanged(to);
        Status.Text = "Asset の優先順を更新しました。";
    }

    private void AssetsChanged(int selectedIndex)
    {
        _hasEdits = true;
        AssetList.ItemsSource = _workspace?.Assets;
        AssetList.SelectedIndex = selectedIndex;
        RefreshCommands();
    }

    private void SaveWorkspace(string path)
    {
        if (_workspace is not { } workspace)
            return;
        WithStatus(() =>
        {
            workspace.Save(path);
            _savedPath = path;
            _hasEdits = false;
            RefreshCommands();
        }, $"保存しました — {path}");
    }

    private void WithStatus(Action action, string success)
    {
        try
        {
            action();
            Status.Text = success;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException
            or ArgumentException or InvalidOperationException or NotSupportedException)
        {
            Status.Text = error is JsonException { Path: { } path }
                ? $"{path} — {error.Message}"
                : error.Message;
        }
    }

    private void ReplaceWorkspace(SchemaWorkspace workspace, string? savedPath)
    {
        ReleaseWorkspace();
        _workspace = workspace;
        _savedPath = savedPath;
        _hasEdits = false;
        AssetList.ItemsSource = workspace.Assets;
        ParentPanel.Model = workspace.Parent;
        ChildPanel.Model = workspace.Child;
        workspace.Document.InheritanceContext.HistoryChanged += HistoryChanged;
        RefreshCommands();
    }

    private void ReleaseWorkspace()
    {
        if (_workspace is not { } workspace)
            return;
        workspace.Document.InheritanceContext.HistoryChanged -= HistoryChanged;
        ChildPanel.Model = null;
        ParentPanel.Model = null;
        _workspace = null;
        AssetList.ItemsSource = null;
        workspace.Dispose();
    }

    private void HistoryChanged(object? sender, EventArgs e)
    {
        _hasEdits = true;
        RefreshCommands();
    }

    private void RefreshCommands()
    {
        var document = _workspace?.Document;
        SaveButton.IsEnabled = document is not null;
        UndoButton.IsEnabled = document?.CanUndo == true;
        RedoButton.IsEnabled = document?.CanRedo == true;
        RefreshAssetCommands();
        var name = _workspace?.Parent.Schema.Id;
        Title = name is null ? WindowTitle : $"{WindowTitle} — {name}{(_hasEdits ? " *" : "")}";
    }

    private void AssetList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        => RefreshAssetCommands();

    private void RefreshAssetCommands()
    {
        var selected = AssetList.SelectedIndex;
        AddAssetButton.IsEnabled = _workspace is not null;
        RemoveAssetButton.IsEnabled = selected >= 0;
        MoveAssetUpButton.IsEnabled = selected > 0;
        MoveAssetDownButton.IsEnabled = selected >= 0 && selected + 1 < AssetList.Items.Count;
    }

    private void Undo_Click(object sender, RoutedEventArgs e) => _workspace?.Document.Undo();
    private void Redo_Click(object sender, RoutedEventArgs e) => _workspace?.Document.Redo();

    private bool ConfirmDiscard() => !_hasEdits
        || MessageBox.Show(this, "保存していない編集を破棄しますか？", Title,
            MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (!e.Cancel)
            e.Cancel = !ConfirmDiscard();
    }

    protected override void OnClosed(EventArgs e)
    {
        ReleaseWorkspace();
        base.OnClosed(e);
    }
}
