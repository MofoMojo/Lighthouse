using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Lighthouse.Core.Markdown;
using Lighthouse.Core.Models;
using Lighthouse.Core.Plugins;
using Lighthouse.UI;
using MindMapper.Controls;
using MindMapper.Models;
using MindMapper.Services;

namespace lighthouse.plugin.MindMapper;

public sealed class MindMapperPluginView : UserControl
{
    private readonly IPluginHost _host;
    private readonly MindMapCanvas _canvas;
    private readonly UndoManager _undo = new();
    private readonly ComboBox _filePicker;
    private readonly ComboBox _layoutPicker;
    private readonly ComboBox _themePicker;
    private readonly TextBlock _statusText;
    private string? _currentFilePath;
    private bool _suppressPickers;

    public MindMapperPluginView(IPluginHost host, string? initialFilePath = null)
    {
        _host = host;

        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        _canvas = new MindMapCanvas { Focusable = true };
        WireCanvasEvents();

        // Top toolbar
        var barBorder = new Border
        {
            BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(12, 8, 12, 8)
        };
        barBorder.SetResourceReference(Border.BackgroundProperty, "CardBrush");
        barBorder.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");

        var toolbar = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };

        _filePicker = new ComboBox { MinWidth = 200, MaxWidth = 280, Margin = new Thickness(0, 0, 8, 0), Padding = new Thickness(6, 4, 6, 4) };
        _filePicker.SelectionChanged += (_, _) =>
        {
            if (_suppressPickers) return;
            if (_filePicker.SelectedItem is ComboBoxItem cbi && cbi.Tag is string path && File.Exists(path))
                LoadFile(path);
        };
        toolbar.Children.Add(_filePicker);

        toolbar.Children.Add(ToolBtn("＋ New", (_, _) => CreateNewStandaloneMap()));
        toolbar.Children.Add(ToolBtn("💾 Save", (_, _) => SaveCurrent()));
        toolbar.Children.Add(ToolBtn("🗑 Delete", (_, _) => DeleteCurrentMap(), "Delete the currently open .mmap file"));
        toolbar.Children.Add(ToolBtn("＋ Subtopic", (_, _) => InsertSubtopic()));
        toolbar.Children.Add(ToolBtn("＋ Sibling", (_, _) => InsertSibling()));
        toolbar.Children.Add(ToolBtn("↶", (_, _) => DoUndo(), "Undo (Ctrl+Z)"));
        toolbar.Children.Add(ToolBtn("↷", (_, _) => DoRedo(), "Redo (Ctrl+Y)"));
        toolbar.Children.Add(ToolBtn("⊞ Fit", (_, _) => _canvas.FitToView(), "Fit to view (F8)"));

        _layoutPicker = new ComboBox { Width = 128, Margin = new Thickness(4, 0, 6, 0), Padding = new Thickness(6, 4, 6, 4), ToolTip = "Layout" };
        foreach (var mode in new[] { LayoutMode.MindomoBalanced, LayoutMode.RightTree, LayoutMode.OrgChart, LayoutMode.LeftTree })
            _layoutPicker.Items.Add(mode);
        _layoutPicker.SelectionChanged += (_, _) =>
        {
            if (_suppressPickers || _layoutPicker.SelectedItem is not LayoutMode m) return;
            RecordUndo();
            _canvas.Document.Layout = m;
            _canvas.RefreshLayout();
        };
        toolbar.Children.Add(_layoutPicker);

        _themePicker = new ComboBox { Width = 132, Margin = new Thickness(0, 0, 8, 0), Padding = new Thickness(6, 4, 6, 4), ToolTip = "Map Theme" };
        foreach (var t in MindMapTheme.All) _themePicker.Items.Add(t.Name);
        _themePicker.SelectionChanged += (_, _) =>
        {
            if (_suppressPickers || _themePicker.SelectedItem is not string name) return;
            _canvas.Document.ThemeName = name;
            _canvas.RefreshLayout();
        };
        toolbar.Children.Add(_themePicker);

        // GTD Bridge actions
        var inboxBtn = ToolBtn("📥 → Inbox", (_, _) => SendSelectedToInbox(), "Send selected topic to GTD Inbox");
        inboxBtn.SetResourceReference(Control.BackgroundProperty, "AccentBrush");
        inboxBtn.Foreground = Brushes.White;
        toolbar.Children.Add(inboxBtn);

        toolbar.Children.Add(ToolBtn("⚡ → Next Action", (_, _) => PromoteSelectedToNextAction(), "Promote selected topic to GTD Next Action (linked to project if inside 10_Projects)"));
        toolbar.Children.Add(ToolBtn("📝 Export .md", (_, _) => ExportMarkdownOutline(), "Export map as a Markdown outline alongside the .mmap file"));

        _statusText = new TextBlock { VerticalAlignment = VerticalAlignment.Center, FontSize = 11.5, Margin = new Thickness(8, 0, 0, 0) };
        _statusText.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
        toolbar.Children.Add(_statusText);

        barBorder.Child = toolbar;
        Grid.SetRow(barBorder, 0);
        root.Children.Add(barBorder);

        // MindMapCanvas
        Grid.SetRow(_canvas, 1);
        root.Children.Add(_canvas);

        Content = root;
        Focusable = true;
        PreviewKeyDown += OnPreviewKeyDown;

        RefreshFilePicker();

        if (!string.IsNullOrWhiteSpace(initialFilePath) && File.Exists(initialFilePath))
        {
            LoadFile(initialFilePath);
        }
        else if (_host.Vault.CurrentSnapshot.MindMapFiles.Count > 0)
        {
            LoadFile(_host.Vault.CurrentSnapshot.MindMapFiles[0]);
        }
        else
        {
            var doc = DocumentService.CreateStarterDocument();
            doc.Title = "Brainstorm";
            _canvas.SetDocument(doc, doc.Root.Id, recenter: true);
            SyncPickers();
            UpdateStatus("Unsaved draft (click Save to store in vault)");
        }

        _host.Events.VaultChanged += OnVaultChanged;
        Unloaded += (_, _) => _host.Events.VaultChanged -= OnVaultChanged;
    }

    private void OnVaultChanged(VaultSnapshot snap) => Dispatcher.BeginInvoke(RefreshFilePicker);

    private void WireCanvasEvents()
    {
        _canvas.NodeTextCommitted += (node, newText) =>
        {
            RecordUndo();
            node.Text = newText;
            _canvas.RefreshLayout();
            AutoSaveIfBacked();
        };

        _canvas.QuickAddChildRequested += (parent, side) =>
        {
            RecordUndo();
            var child = TreeOperations.InsertChild(parent, "Subtopic", side);
            _canvas.RefreshLayout();
            _canvas.SelectNode(child);
            _canvas.BeginInlineEdit(child);
        };

        _canvas.CollapseToggled += node =>
        {
            node.IsCollapsed = !node.IsCollapsed;
            _canvas.RefreshLayout();
        };

        _canvas.TaskToggled += node =>
        {
            RecordUndo();
            node.IsTask = true;
            node.IsCompleted = !node.IsCompleted;
            _canvas.RefreshLayout();
            AutoSaveIfBacked();
        };

        _canvas.NodeReparented += (node, target, pos, side) =>
        {
            RecordUndo();
            if (pos == DropPosition.Inside)
                TreeOperations.ReparentNode(_canvas.Document, node, target, side);
            else
                TreeOperations.MoveNodeRelativeTo(_canvas.Document, node, target, pos);
            _canvas.RefreshLayout();
            AutoSaveIfBacked();
        };

        _canvas.TopicRightClicked += (node, _) =>
        {
            _canvas.SelectNode(node);
            var menu = new ContextMenu();
            menu.Items.Add(MenuItem("＋ Add Subtopic (Tab)", InsertSubtopic));
            menu.Items.Add(MenuItem("＋ Add Sibling (Enter)", InsertSibling));
            menu.Items.Add(MenuItem("✏ Edit Text (F2)", () => _canvas.BeginInlineEdit(node)));
            menu.Items.Add(new Separator());
            menu.Items.Add(MenuItem("📥 Send to GTD Inbox", SendSelectedToInbox));
            menu.Items.Add(MenuItem("⚡ Promote to GTD Next Action", PromoteSelectedToNextAction));
            menu.Items.Add(new Separator());
            menu.Items.Add(MenuItem("🗑 Delete Topic", DeleteSelected));
            menu.IsOpen = true;
        };
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (_canvas.IsEditing) return;

        var ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
        if (ctrl && e.Key == Key.S) { SaveCurrent(); e.Handled = true; return; }
        if (ctrl && e.Key == Key.Z) { DoUndo(); e.Handled = true; return; }
        if (ctrl && e.Key == Key.Y) { DoRedo(); e.Handled = true; return; }

        switch (e.Key)
        {
            case Key.Tab:
            case Key.Insert:
                InsertSubtopic();
                e.Handled = true;
                break;
            case Key.Enter:
                InsertSibling();
                e.Handled = true;
                break;
            case Key.F2:
                if (_canvas.SelectedNode != null) _canvas.BeginInlineEdit(_canvas.SelectedNode);
                e.Handled = true;
                break;
            case Key.Delete:
                DeleteSelected();
                e.Handled = true;
                break;
            case Key.Space:
                if (_canvas.SelectedNode != null)
                {
                    _canvas.SelectedNode.IsCollapsed = !_canvas.SelectedNode.IsCollapsed;
                    _canvas.RefreshLayout();
                }
                e.Handled = true;
                break;
            case Key.F8:
                _canvas.FitToView();
                e.Handled = true;
                break;
            case Key.Up:
            case Key.Down:
            case Key.Left:
            case Key.Right:
                if (_canvas.SelectedNode != null)
                {
                    var dir = e.Key switch
                    {
                        Key.Up => NavDirection.Up,
                        Key.Down => NavDirection.Down,
                        Key.Left => NavDirection.Left,
                        _ => NavDirection.Right
                    };
                    var next = TreeOperations.Navigate(_canvas.Document, _canvas.SelectedNode, dir);
                    if (next != null) _canvas.SelectNode(next);
                    e.Handled = true;
                }
                break;
        }
    }

    public void LoadFile(string filePath)
    {
        try
        {
            var doc = DocumentService.Load(filePath);
            _currentFilePath = filePath;
            _undo.Clear();
            _canvas.SetDocument(doc, doc.Root.Id, recenter: true);
            SyncPickers();
            UpdateStatus(Path.GetFileName(filePath));
            SelectFileInPicker(filePath);
        }
        catch (Exception ex)
        {
            _host.ShowToast("Failed to load mind map: " + ex.Message);
        }
    }

    private void CreateNewStandaloneMap()
    {
        var dir = Path.Combine(_host.Vault.ActiveVault.RootPath, "_mindmaps");
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, $"mindmap-{DateTime.Now:yyyyMMdd-HHmmss}.mmap");
        var doc = new MindMapDocument
        {
            Title = "New Mind Map",
            Root = new TopicNode { Text = "Central Idea" }
        };
        DocumentService.Save(doc, path);
        _host.Vault.RefreshIndex();
        LoadFile(path);
        _host.ShowToast("Created new mind map");
    }

    private void DeleteCurrentMap()
    {
        if (string.IsNullOrWhiteSpace(_currentFilePath) || !File.Exists(_currentFilePath))
        {
            _host.ShowToast("No saved mind map file to delete");
            return;
        }

        var mapName = Path.GetFileName(_currentFilePath);
        if (!Lighthouse.UI.ThemedDialog.Confirm(
            Window.GetWindow(this),
            "Delete Mind Map",
            $"Delete mind map \"{mapName}\" from this vault?",
            confirmLabel: "Delete",
            isDanger: true))
            return;

        var toDelete = _currentFilePath;
        _currentFilePath = null;
        _host.Vault.DeleteFileWithUndo(toDelete, mapName);

        var remaining = _host.Vault.CurrentSnapshot.MindMapFiles;
        if (remaining.Count > 0)
        {
            LoadFile(remaining[0]);
        }
        else
        {
            var doc = DocumentService.CreateStarterDocument();
            doc.Title = "Brainstorm";
            _canvas.SetDocument(doc, doc.Root.Id, recenter: true);
            SyncPickers();
            UpdateStatus("Unsaved draft");
        }
    }

    private void SaveCurrent()
    {
        if (string.IsNullOrWhiteSpace(_currentFilePath))
        {
            var dir = Path.Combine(_host.Vault.ActiveVault.RootPath, "_mindmaps");
            Directory.CreateDirectory(dir);
            var slug = MarkdownParser.Slugify(_canvas.Document.Root.Text);
            _currentFilePath = Path.Combine(dir, slug + ".mmap");
        }
        _canvas.Document.Title = _canvas.Document.Root.Text;
        DocumentService.Save(_canvas.Document, _currentFilePath);
        _host.Vault.RefreshIndex();
        UpdateStatus("Saved " + Path.GetFileName(_currentFilePath));
        _host.ShowToast("Saved " + Path.GetFileName(_currentFilePath));
    }

    private void AutoSaveIfBacked()
    {
        if (string.IsNullOrWhiteSpace(_currentFilePath)) return;
        try
        {
            DocumentService.Save(_canvas.Document, _currentFilePath);
            UpdateStatus("Saved " + Path.GetFileName(_currentFilePath));
        }
        catch { }
    }

    private void ExportMarkdownOutline()
    {
        var md = DocumentService.ExportToMarkdown(_canvas.Document);
        var targetDir = !string.IsNullOrWhiteSpace(_currentFilePath)
            ? Path.GetDirectoryName(_currentFilePath)!
            : Path.Combine(_host.Vault.ActiveVault.RootPath, "30_Resources");
        var stem = !string.IsNullOrWhiteSpace(_currentFilePath)
            ? Path.GetFileNameWithoutExtension(_currentFilePath)
            : MarkdownParser.Slugify(_canvas.Document.Root.Text);
        var mdPath = Path.Combine(targetDir, stem + ".md");
        _host.Vault.SaveMarkdownFile(mdPath, md);
        _host.ShowToast("Exported Markdown outline: " + Path.GetFileName(mdPath));
    }

    private void SendSelectedToInbox()
    {
        var node = _canvas.SelectedNode;
        if (node == null) { _host.ShowToast("Select a topic first"); return; }
        _host.Vault.QuickCapture(node.Text);
    }

    private void PromoteSelectedToNextAction()
    {
        var node = _canvas.SelectedNode;
        if (node == null) { _host.ShowToast("Select a topic first"); return; }

        var task = new GtdTask { Title = node.Text, Context = "@computer" };
        // If this .mmap lives inside a PARA project folder, add directly to that project's _project.md!
        if (!string.IsNullOrWhiteSpace(_currentFilePath))
        {
            var dir = Path.GetDirectoryName(_currentFilePath);
            var projFile = dir != null ? Path.Combine(dir, "_project.md") : null;
            if (projFile != null && File.Exists(projFile))
            {
                _host.Vault.AddTaskToFile(projFile, "Next Actions", task);
                _host.ShowToast($"Added Next Action to project: {node.Text}");
                return;
            }
        }

        _host.Vault.AddTaskToList(GtdListKind.NextAction, task);
        _host.ShowToast($"Added Next Action: {node.Text}");
    }

    private void InsertSubtopic()
    {
        var parent = _canvas.SelectedNode ?? _canvas.Document.Root;
        RecordUndo();
        var child = TreeOperations.InsertChild(parent, "Subtopic");
        _canvas.RefreshLayout();
        _canvas.SelectNode(child);
        _canvas.BeginInlineEdit(child);
    }

    private void InsertSibling()
    {
        var sel = _canvas.SelectedNode;
        if (sel == null || sel.Id == _canvas.Document.Root.Id) { InsertSubtopic(); return; }
        RecordUndo();
        var sib = TreeOperations.InsertSibling(_canvas.Document, sel, insertAbove: false, "Topic");
        _canvas.RefreshLayout();
        _canvas.SelectNode(sib);
        _canvas.BeginInlineEdit(sib);
    }

    private void DeleteSelected()
    {
        var sel = _canvas.SelectedNode;
        if (sel == null || sel.Id == _canvas.Document.Root.Id) return;
        RecordUndo();
        var next = TreeOperations.DeleteNode(_canvas.Document, sel);
        _canvas.RefreshLayout();
        _canvas.SelectNode(next ?? _canvas.Document.Root);
        AutoSaveIfBacked();
    }

    private void RecordUndo() => _undo.RecordSnapshot(_canvas.Document, _canvas.SelectedNodeId);

    private void DoUndo()
    {
        var snap = _undo.Undo(_canvas.Document, _canvas.SelectedNodeId);
        if (snap == null) return;
        _canvas.SetDocument(snap.Document, snap.SelectedNodeId);
        AutoSaveIfBacked();
    }

    private void DoRedo()
    {
        var snap = _undo.Redo(_canvas.Document, _canvas.SelectedNodeId);
        if (snap == null) return;
        _canvas.SetDocument(snap.Document, snap.SelectedNodeId);
        AutoSaveIfBacked();
    }

    private void RefreshFilePicker()
    {
        _suppressPickers = true;
        try
        {
            _filePicker.Items.Clear();
            var root = _host.Vault.ActiveVault.RootPath;
            foreach (var f in _host.Vault.CurrentSnapshot.MindMapFiles)
            {
                var rel = Path.GetRelativePath(root, f);
                _filePicker.Items.Add(new ComboBoxItem { Content = rel, Tag = f });
            }
            if (_currentFilePath != null) SelectFileInPicker(_currentFilePath);
        }
        finally { _suppressPickers = false; }
    }

    private void SelectFileInPicker(string path)
    {
        _suppressPickers = true;
        try
        {
            foreach (ComboBoxItem item in _filePicker.Items)
            {
                if (item.Tag is string p && p.Equals(path, StringComparison.OrdinalIgnoreCase))
                {
                    _filePicker.SelectedItem = item;
                    break;
                }
            }
        }
        finally { _suppressPickers = false; }
    }

    private void SyncPickers()
    {
        _suppressPickers = true;
        try
        {
            _layoutPicker.SelectedItem = _canvas.Document.Layout;
            _themePicker.SelectedItem = _canvas.Document.ThemeName;
        }
        finally { _suppressPickers = false; }
    }

    private void UpdateStatus(string text) => _statusText.Text = text;

    private static Button ToolBtn(string text, RoutedEventHandler onClick, string? tip = null)
    {
        var btn = new Button
        {
            Content = text,
            Padding = new Thickness(9, 4, 9, 4),
            Margin = new Thickness(0, 0, 5, 0),
            FontSize = 12,
            Cursor = Cursors.Hand,
            BorderThickness = new Thickness(1),
            ToolTip = tip
        };
        btn.SetResourceReference(Control.BackgroundProperty, "SubtleBrush");
        btn.SetResourceReference(Control.ForegroundProperty, "TextPrimaryBrush");
        btn.SetResourceReference(Control.BorderBrushProperty, "BorderBrush");
        btn.Click += onClick;
        return btn;
    }

    private static MenuItem MenuItem(string header, Action action)
    {
        var mi = new MenuItem { Header = header };
        mi.Click += (_, _) => action();
        return mi;
    }
}
