using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JsonTreeViewer.Models;
using Microsoft.Win32;
using Svm.Common.SvmJson;

namespace JsonTreeViewer.ViewModels;

public partial class MainViewModel : ObservableObject
{
    private readonly FileLinkStore _linkStore = new();
    private readonly FormFieldStore _formStore = new();
    private Dictionary<string, List<FormFieldState>> _formSelections = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, TabState> _tabStates = new(StringComparer.OrdinalIgnoreCase);
    private JsonNode? _fullRoot;
    private List<JsonLeaf> _fullLeaves = new();
    private bool _syncingSelection;
    private string? _activeTabPath;
    private bool _restoringTab;

    /// <summary>All view state that belongs to a single tab.</summary>
    private sealed class TabState
    {
        public JsonNode? Root;
        public List<JsonLeaf> Leaves = new();
        public int MaxDepth;
        public int DepthLimit;
        public string FilterText = string.Empty;
        public string ValueFilterText = string.Empty;
        public TreeShape Shape = TreeShape.All;
        public bool[] Types = System.Array.Empty<bool>();
    }

    [ObservableProperty]
    private string _fileName = "No file loaded";

    [ObservableProperty]
    private string? _errorMessage;

    [ObservableProperty]
    private bool _hasError;

    [ObservableProperty]
    private string _filterText = string.Empty;

    [ObservableProperty]
    private string _valueFilterText = string.Empty;

    /// <summary>How many levels below the current filter origin are shown.</summary>
    [ObservableProperty]
    private int _depthLimit;

    /// <summary>Deepest level in the loaded document (slider maximum).</summary>
    [ObservableProperty]
    private int _maxDepth;

    /// <summary>Which node kinds the tree view shows.</summary>
    [ObservableProperty]
    private TreeShape _treeShape = TreeShape.All;

    /// <summary>True when a JSON document is loaded; false shows the home page.</summary>
    [ObservableProperty]
    private bool _hasDocument;

    [ObservableProperty]
    private JsonNode? _selectedNode;

    [ObservableProperty]
    private JsonLeaf? _selectedLeaf;

    [ObservableProperty]
    private string _selectedKey = "—";

    [ObservableProperty]
    private string _selectedValue = "—";

    partial void OnSelectedNodeChanged(JsonNode? value)
    {
        if (value is null)
        {
            return;
        }

        SelectedKey = value.Name;
        SelectedValue = value.IsLeaf ? value.Value ?? "null" : value.Display;
        SyncFromTree(value);
    }

    partial void OnSelectedLeafChanged(JsonLeaf? value)
    {
        if (value is null)
        {
            return;
        }

        SelectedKey = value.Path;
        SelectedValue = value.Value;
        SyncFromList(value);
    }

    /// <summary>Selects the matching leaf on the right when a tree node is chosen.</summary>
    private void SyncFromTree(JsonNode node)
    {
        if (_syncingSelection)
        {
            return;
        }

        _syncingSelection = true;
        try
        {
            SelectedLeaf = Leaves.FirstOrDefault(l =>
                string.Equals(l.Path, node.Path, StringComparison.Ordinal));
        }
        finally
        {
            _syncingSelection = false;
        }
    }

    /// <summary>Selects the matching tree node on the left when a leaf is chosen.</summary>
    private void SyncFromList(JsonLeaf leaf)
    {
        if (_syncingSelection)
        {
            return;
        }

        _syncingSelection = true;
        try
        {
            var node = FindNodeByPath(_fullRoot, leaf.Path);
            if (node is not null)
            {
                SetTreeSelection(node);
            }
        }
        finally
        {
            _syncingSelection = false;
        }
    }

    private static JsonNode? FindNodeByPath(JsonNode? node, string path)
    {
        if (node is null)
        {
            return null;
        }

        if (string.Equals(node.Path, path, StringComparison.Ordinal))
        {
            return node;
        }

        foreach (var child in node.Children)
        {
            var match = FindNodeByPath(child, path);
            if (match is not null)
            {
                return match;
            }
        }

        return null;
    }

    /// <summary>Expands ancestors and selects the given node in the tree.</summary>
    private void SetTreeSelection(JsonNode node)
    {
        // Expand every ancestor so the node is visible.
        var chain = new List<JsonNode>();
        BuildChain(_fullRoot, node.Path, chain);
        foreach (var ancestor in chain)
        {
            ancestor.IsExpanded = true;
        }

        // Clear any previous selection flag, then flag this node so the
        // two-way bound TreeViewItem style selects it.
        if (_fullRoot is not null)
        {
            ClearSelection(_fullRoot);
        }

        node.IsSelected = true;
    }

    private static bool BuildChain(JsonNode? node, string path, List<JsonNode> chain)
    {
        if (node is null)
        {
            return false;
        }

        if (string.Equals(node.Path, path, StringComparison.Ordinal))
        {
            return true;
        }

        foreach (var child in node.Children)
        {
            chain.Add(node);
            if (BuildChain(child, path, chain))
            {
                return true;
            }
            chain.RemoveAt(chain.Count - 1);
        }

        return false;
    }

    private static void ClearSelection(JsonNode node)
    {
        if (node.IsSelected)
        {
            node.IsSelected = false;
        }

        foreach (var child in node.Children)
        {
            ClearSelection(child);
        }
    }

    /// <summary>Tree shown on the left (full tree when no filter is active).</summary>
    public ObservableCollection<JsonNode> RootNodes { get; } = new();

    /// <summary>Flattened leaves shown on the right (full list when no filter is active).</summary>
    public ObservableCollection<JsonLeaf> Leaves { get; } = new();

    /// <summary>Remembered file links, restored from disk on startup.</summary>
    public ObservableCollection<FileLink> Links { get; } = new();

    /// <summary>Value-type toggles shown under the filter box.</summary>
    public ObservableCollection<TypeFilterItem> TypeFilters { get; } = new();

    /// <summary>Leaves the user added to the form view for editing.</summary>
    public ObservableCollection<FormField> FormFields { get; } = new();

    /// <summary>When true the form shows each field as a single "name [editor]" row.</summary>
    [ObservableProperty]
    private bool _isCompactForm = true;

    public MainViewModel()
    {
        foreach (var link in _linkStore.Load())
        {
            Links.Add(link);
        }

        _formSelections = _formStore.Load();

        foreach (var type in new[] { "string", "number", "boolean", "null" })
        {
            var item = new TypeFilterItem(type);
            item.PropertyChanged += OnTypeFilterChanged;
            TypeFilters.Add(item);
        }
    }

    private void OnTypeFilterChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_restoringTab)
        {
            return;
        }

        if (e.PropertyName == nameof(TypeFilterItem.IsSelected))
        {
            ApplyFilter();
        }
    }

    /// <summary>Enables every type filter.</summary>
    [RelayCommand]
    private void SelectAllTypes() => SetAllTypes(true);

    /// <summary>Disables every type filter.</summary>
    [RelayCommand]
    private void SelectNoTypes() => SetAllTypes(false);

    private void SetAllTypes(bool selected)
    {
        // Toggling each item fires ApplyFilter via OnTypeFilterChanged.
        foreach (var item in TypeFilters)
        {
            item.IsSelected = selected;
        }
    }

    /// <summary>Flips every type toggle except the clicked one (Ctrl+click).</summary>
    public void ToggleOtherTypes(TypeFilterItem clicked)
    {
        foreach (var item in TypeFilters)
        {
            if (!ReferenceEquals(item, clicked))
            {
                item.IsSelected = !item.IsSelected;
            }
        }
    }

    private bool IsTypeEnabled(string typeLabel)
    {
        var item = TypeFilters.FirstOrDefault(t => t.TypeLabel == typeLabel);
        return item is null || item.IsSelected;
    }

    private readonly Stack<string> _filterHistory = new();
    private bool _isZoomingFilter;

    partial void OnFilterTextChanged(string value)
    {
        if (_restoringTab)
        {
            return;
        }

        // A manual edit invalidates the zoom history.
        if (!_isZoomingFilter)
        {
            _filterHistory.Clear();
        }

        ApplyFilter();
    }

    partial void OnValueFilterTextChanged(string value)
    {
        if (_restoringTab)
        {
            return;
        }

        ApplyFilter();
    }

    /// <summary>Makes the filter one level more general (wheel down).</summary>
    public void ZoomFilterOut()
    {
        var current = string.IsNullOrWhiteSpace(FilterText) ? "$" : FilterText.Trim();
        var ancestors = JsonPathHelper.Ancestors(current);
        if (ancestors.Count <= 1)
        {
            return;
        }

        _filterHistory.Push(current);
        SetFilterFromZoom(ancestors[1]);
    }

    /// <summary>
    /// Restores the previous, more specific filter, or - when there is no history -
    /// descends one level to the first child of the current filter (wheel up).
    /// </summary>
    public void ZoomFilterIn()
    {
        if (_filterHistory.Count > 0)
        {
            SetFilterFromZoom(_filterHistory.Pop());
            return;
        }

        if (_fullRoot is null)
        {
            return;
        }

        // No history yet: descend into the first child of whatever the filter points at.
        var current = FilterText?.Trim() ?? string.Empty;
        var node = current.Length == 0
            ? _fullRoot
            : FindNodeByPath(_fullRoot, current) ?? FindShallowestContaining(_fullRoot, current);

        if (node is not null && node.Children.Count > 0)
        {
            SetFilterFromZoom(node.Children[0].Path);
        }
    }

    /// <summary>
    /// Moves the filter to the next/previous sibling at the current level (Ctrl+wheel).
    /// Array indices step by one; object properties step to the adjacent property.
    /// </summary>
    public void MoveToSibling(int direction)
    {
        if (_fullRoot is null)
        {
            return;
        }

        var filter = FilterText?.Trim() ?? string.Empty;
        if (filter.Length == 0)
        {
            return;
        }

        // Prefer an exact node; otherwise the shallowest node the filter points at.
        var node = FindNodeByPath(_fullRoot, filter) ?? FindShallowestContaining(_fullRoot, filter);
        if (node is null)
        {
            return;
        }

        var chain = new List<JsonNode>();
        if (!BuildChain(_fullRoot, node.Path, chain) || chain.Count == 0)
        {
            return; // root (or not found) has no siblings
        }

        var parent = chain[^1];
        var index = parent.Children.IndexOf(node);
        if (index < 0)
        {
            return;
        }

        var target = index + direction;
        if (target < 0 || target >= parent.Children.Count)
        {
            return;
        }

        // Sibling navigation is a discrete jump; drop the ancestor-zoom history.
        _filterHistory.Clear();
        SetFilterFromZoom(parent.Children[target].Path);
    }

    private static JsonNode? FindShallowestContaining(JsonNode? node, string filter)
    {
        if (node is null)
        {
            return null;
        }

        if (node.Path.Contains(filter, StringComparison.OrdinalIgnoreCase))
        {
            return node;
        }

        foreach (var child in node.Children)
        {
            var match = FindShallowestContaining(child, filter);
            if (match is not null)
            {
                return match;
            }
        }

        return null;
    }

    private void SetFilterFromZoom(string value)
    {
        _isZoomingFilter = true;
        try
        {
            FilterText = value;
        }
        finally
        {
            _isZoomingFilter = false;
        }
    }

    partial void OnDepthLimitChanged(int value)
    {
        if (!_restoringTab)
        {
            ApplyFilter();
        }
    }

    partial void OnTreeShapeChanged(TreeShape value)
    {
        if (!_restoringTab)
        {
            ApplyFilter();
        }
    }

    [RelayCommand]
    private void SetTreeShapeAll() => TreeShape = TreeShape.All;

    [RelayCommand]
    private void SetTreeShapeLeavesOnly() => TreeShape = TreeShape.LeavesOnly;

    [RelayCommand]
    private void SetTreeShapeContainersOnly() => TreeShape = TreeShape.ContainersOnly;

    [RelayCommand]
    private void ClearFilter() => FilterText = string.Empty;

    [RelayCommand]
    private void ClearValueFilter() => ValueFilterText = string.Empty;

    [RelayCommand]
    private void OpenFile()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Open JSON file",
            Filter = "JSON files (*.json)|*.json|All files (*.*)|*.*",
            CheckFileExists = true
        };

        if (dialog.ShowDialog() == true)
        {
            Load(dialog.FileName);
        }
    }

    /// <summary>Opens the file referenced by a link.</summary>
    [RelayCommand]
    private void OpenLink(FileLink? link)
    {
        if (link is not null)
        {
            Load(link.Path);
        }
    }

    /// <summary>Removes a single remembered link, after confirmation.</summary>
    [RelayCommand]
    private void RemoveLink(FileLink? link)
    {
        if (link is null)
        {
            return;
        }

        var answer = MessageBox.Show(
            $"Close the tab for '{link.Name}'?",
            "Close tab",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);
        if (answer != MessageBoxResult.Yes)
        {
            return;
        }

        var existing = Links.FirstOrDefault(l =>
            string.Equals(l.Path, link.Path, StringComparison.OrdinalIgnoreCase));
        if (existing is null)
        {
            return;
        }

        var wasActive = existing.IsActive;
        var index = Links.IndexOf(existing);
        Links.Remove(existing);
        _tabStates.Remove(existing.Path);
        PersistLinks();

        if (wasActive)
        {
            ActivateNeighborTab(index);
        }
    }

    /// <summary>
    /// After the active tab closes, opens the tab that took its place (or the
    /// last one); if no tabs remain, shows the home page.
    /// </summary>
    private void ActivateNeighborTab(int closedIndex)
    {
        if (Links.Count == 0)
        {
            CloseDocument();
            return;
        }

        var next = closedIndex < Links.Count ? closedIndex : Links.Count - 1;
        Load(Links[next].Path);
    }

    /// <summary>Clears the document and shows the home page.</summary>
    private void CloseDocument()
    {
        _fullRoot = null;
        _fullLeaves = new List<JsonLeaf>();
        _activeTabPath = null;
        RootNodes.Clear();
        Leaves.Clear();
        MaxDepth = 0;
        DepthLimit = 0;
        FilterText = string.Empty;
        ValueFilterText = string.Empty;
        SelectedNode = null;
        SelectedLeaf = null;
        SelectedKey = "—";
        SelectedValue = "—";
        FileName = "No file loaded";
        ErrorMessage = null;
        HasError = false;
        HasDocument = false;
        ClearForm();
    }

    /// <summary>Removes every remembered link.</summary>
    [RelayCommand]
    private void ClearLinks()
    {
        Links.Clear();
        PersistLinks();
    }

    private FileLink AddLink(string path)
    {
        var existing = Links.FirstOrDefault(l =>
            string.Equals(l.Path, path, StringComparison.OrdinalIgnoreCase));
        if (existing is null)
        {
            existing = new FileLink(path);
            Links.Add(existing);
            PersistLinks();
        }

        SetActiveLink(existing);
        return existing;
    }

    /// <summary>Highlights the link whose file is currently open.</summary>
    private void SetActiveLink(FileLink active)
    {
        foreach (var link in Links)
        {
            link.IsActive = ReferenceEquals(link, active);
        }
    }

    private void PersistLinks() => _linkStore.Save(Links);

    /// <summary>Selects the leaf with the given path in both the tree and the list views.</summary>
    public void SelectPath(string path)
    {
        var node = FindNodeByPath(_fullRoot, path);
        if (node is null)
        {
            return;
        }

        // Force a change notification (and thus a scroll) when re-selecting the
        // same node, so double-clicking always brings the item into view.
        if (ReferenceEquals(SelectedNode, node))
        {
            SelectedNode = null;
        }

        SetTreeSelection(node);
        SelectedNode = node;
    }

    /// <summary>The tree node for the current selection, if any.</summary>
    public JsonNode? ResolveSelectedNode()
    {
        if (SelectedNode is not null)
        {
            return SelectedNode;
        }

        return SelectedLeaf is not null ? FindNodeByPath(_fullRoot, SelectedLeaf.Path) : null;
    }

    /// <summary>Adds a tree node or leaf to the form view.</summary>
    [RelayCommand]
    private void AddToForm(object? item)
    {
        var path = item switch
        {
            JsonNode node when node.IsLeaf => node.Path,
            JsonLeaf leaf => leaf.Path,
            _ => null
        };

        if (path is null
            || FormFields.Any(f => string.Equals(f.Path, path, StringComparison.Ordinal)))
        {
            return;
        }

        var treeNode = FindNodeByPath(_fullRoot, path);
        if (treeNode is null || !treeNode.IsLeaf)
        {
            return;
        }

        FormFields.Add(CreateField(treeNode, null));
        SaveFormSelection();
    }

    /// <summary>Creates a form field, wires its events and applies any saved validation.</summary>
    private FormField CreateField(JsonNode treeNode, FormFieldState? state)
    {
        var field = new FormField(treeNode.Path, treeNode.Name, treeNode.TypeLabel, treeNode.Value ?? "null");
        field.ValueCommitted += OnFormValueCommitted;

        if (state is not null)
        {
            field.DisplayName = string.IsNullOrEmpty(state.DisplayName) ? treeNode.Name : state.DisplayName;
            field.Validation.CopyFrom(new FormValidation
            {
                Type = state.ValidationType,
                Min = state.Min,
                Max = state.Max,
                ListItems = state.ListItems
            });
        }

        // Persist when the friendly name changes.
        field.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(FormField.DisplayName))
            {
                SaveFormSelection();
            }
        };

        // Re-validate and persist whenever the rule changes.
        field.Validation.PropertyChanged += (_, _) =>
        {
            field.Revalidate();
            SaveFormSelection();
        };

        return field;
    }

    /// <summary>Removes a field from the form view.</summary>
    [RelayCommand]
    private void RemoveFormField(FormField? field)
    {
        if (field is null)
        {
            return;
        }

        field.ValueCommitted -= OnFormValueCommitted;
        FormFields.Remove(field);
        SaveFormSelection();
    }

    /// <summary>Saves a value committed by a form field.</summary>
    private void OnFormValueCommitted(FormField field, string value)
    {
        var node = FindNodeByPath(_fullRoot, field.Path);
        if (node is not null && node.IsLeaf)
        {
            ApplyValueEdit(node, value);
        }
    }

    /// <summary>Detaches and clears every form field (without touching persisted state).</summary>
    private void ClearForm()
    {
        foreach (var field in FormFields)
        {
            field.ValueCommitted -= OnFormValueCommitted;
        }

        FormFields.Clear();
    }

    /// <summary>Records the active file's current form selection and persists it.</summary>
    private void SaveFormSelection()
    {
        if (_activeTabPath is null)
        {
            return;
        }

        _formSelections[_activeTabPath] = FormFields.Select(f => new FormFieldState
        {
            Path = f.Path,
            DisplayName = f.DisplayName,
            ValidationType = f.Validation.Type,
            Min = f.Validation.Min,
            Max = f.Validation.Max,
            ListItems = f.Validation.ListItems
        }).ToList();
        _formStore.Save(_formSelections);
    }

    /// <summary>Rebuilds the form view from the persisted selection for the given file.</summary>
    private void RestoreForm(string path)
    {
        if (!_formSelections.TryGetValue(path, out var states))
        {
            return;
        }

        foreach (var state in states)
        {
            var treeNode = FindNodeByPath(_fullRoot, state.Path);
            if (treeNode is null || !treeNode.IsLeaf)
            {
                continue; // the leaf no longer exists in this file
            }

            FormFields.Add(CreateField(treeNode, state));
        }
    }

    /// <summary>Applies an edited leaf value, refreshes the views and saves the document.</summary>
    public void ApplyValueEdit(JsonNode node, string newValue)
    {
        if (!node.IsLeaf)
        {
            return;
        }

        node.Value = newValue;
        UpdateLeafValue(node.Path, newValue);
        PersistDocument(node.Path, newValue);

        if (SelectedNode is not null
            && string.Equals(SelectedNode.Path, node.Path, StringComparison.Ordinal))
        {
            SelectedValue = newValue;
        }
    }

    private void UpdateLeafValue(string path, string value)
    {
        ReplaceLeafValue(Leaves, path, value);
        ReplaceLeafValue(_fullLeaves, path, value);
    }

    private static void ReplaceLeafValue(IList<JsonLeaf> leaves, string path, string value)
    {
        for (var i = 0; i < leaves.Count; i++)
        {
            if (string.Equals(leaves[i].Path, path, StringComparison.Ordinal))
            {
                leaves[i] = leaves[i] with { Value = value };
                return;
            }
        }
    }

    private void PersistDocument(string path, string value)
    {
        if (_activeTabPath is null)
        {
            return;
        }

        try
        {
            // Re-read the on-disk text and update only the edited value's
            // section, preserving all other whitespace, formatting and comments.
            var text = File.ReadAllText(_activeTabPath);
            JsonSvmSerizalizer.Deserialize(text, out var root, out var flat);

            if (!flat.TryGetValue(path, out var section))
            {
                return;
            }

            section.Value = value;
            // Splice only the edited section back into the original text so all
            // other whitespace, formatting and comments stay byte-for-byte identical.
            File.WriteAllText(_activeTabPath, JsonSvmSerizalizer.Serialize(root, text));
            ErrorMessage = null;
            HasError = false;
        }
        catch (Exception ex)
        {
            ErrorMessage = ex.Message;
            HasError = true;
        }
    }

    /// <summary>Loads and displays the given JSON file. Safe to call from tests/tools.</summary>
    public void Load(string path)
    {
        // Persist the outgoing tab's state so switching back restores it.
        SaveActiveTabState();

        // Form fields are tied to the previous document's paths.
        ClearForm();

        try
        {
            var text = File.ReadAllText(path);
            _fullRoot = JsonLoader.Parse(text);
            _fullLeaves = JsonLoader.FlattenLeaves(_fullRoot);

            MaxDepth = JsonLoader.MaxDepth(_fullRoot);

            // Every successfully opened file is remembered as a link.
            AddLink(path);
            _activeTabPath = path;

            if (_tabStates.TryGetValue(path, out var saved))
            {
                // Restore this tab's previous view state.
                RestoreTabState(saved);
            }
            else
            {
                DepthLimit = MaxDepth;
                FilterText = string.Empty;
                ValueFilterText = string.Empty;
                TreeShape = TreeShape.All;
                foreach (var type in TypeFilters)
                {
                    type.IsSelected = true;
                }
            }

            FileName = Path.GetFileName(path);
            ErrorMessage = null;
            HasError = false;
            HasDocument = true;
            RestoreForm(path);
            ApplyFilter();
        }
        catch (Exception ex)
        {
            _fullRoot = null;
            _fullLeaves = new List<JsonLeaf>();
            _activeTabPath = null;
            RootNodes.Clear();
            Leaves.Clear();
            FileName = Path.GetFileName(path);
            ErrorMessage = ex.Message;
            HasError = true;
            HasDocument = false;
        }
    }

    /// <summary>Stores the active tab's view state.</summary>
    private void SaveActiveTabState()
    {
        if (_activeTabPath is null || _fullRoot is null)
        {
            return;
        }

        _tabStates[_activeTabPath] = new TabState
        {
            Root = _fullRoot,
            Leaves = _fullLeaves,
            MaxDepth = MaxDepth,
            DepthLimit = DepthLimit,
            FilterText = FilterText,
            ValueFilterText = ValueFilterText,
            Shape = TreeShape,
            Types = TypeFilters.Select(t => t.IsSelected).ToArray()
        };
    }

    /// <summary>Applies a saved tab's view state without triggering re-entrancy loops.</summary>
    private void RestoreTabState(TabState state)
    {
        _restoringTab = true;
        try
        {
            _fullRoot = state.Root;
            _fullLeaves = state.Leaves;
            MaxDepth = state.MaxDepth;
            DepthLimit = state.DepthLimit;
            FilterText = state.FilterText;
            ValueFilterText = state.ValueFilterText;
            TreeShape = state.Shape;

            for (var i = 0; i < TypeFilters.Count && i < state.Types.Length; i++)
            {
                TypeFilters[i].IsSelected = state.Types[i];
            }
        }
        finally
        {
            _restoringTab = false;
        }
    }

    /// <summary>Rebuilds both views based on the text filter, type toggles, depth limit and tree shape.</summary>
    private void ApplyFilter()
    {
        RootNodes.Clear();
        Leaves.Clear();

        if (_fullRoot is null)
        {
            return;
        }

        var filter = FilterText?.Trim() ?? string.Empty;
        var valueFilter = ValueFilterText?.Trim() ?? string.Empty;
        var allTypesEnabled = TypeFilters.All(t => t.IsSelected);
        var shapeNeutral = TreeShape == TreeShape.All;

        // No active constraint: reuse the original tree so expansion and
        // selection state is preserved.
        if (filter.Length == 0 && valueFilter.Length == 0 && allTypesEnabled && DepthLimit >= MaxDepth && shapeNeutral)
        {
            RootNodes.Add(_fullRoot);
            foreach (var leaf in _fullLeaves)
            {
                Leaves.Add(leaf);
            }
            return;
        }

        // Depth is measured from the filter origin: the shallowest matching node
        // when filtering, otherwise the document root.
        var anchorDepth = filter.Length == 0 ? 0 : (FindAnchorDepth(_fullRoot, filter) ?? 0);

        var baseRoot = BuildFilteredTree(_fullRoot, filter, valueFilter, anchorDepth, DepthLimit, includeAll: false);
        if (baseRoot is null)
        {
            return;
        }

        // The leaf list reflects the text/type/depth filters but is independent of tree shape.
        foreach (var leaf in JsonLoader.FlattenLeaves(baseRoot))
        {
            Leaves.Add(leaf);
        }

        // The tree additionally honors the shape filter.
        var displayRoot = TreeShape switch
        {
            TreeShape.LeavesOnly => PruneToLeaves(baseRoot),
            TreeShape.ContainersOnly => PruneToContainers(baseRoot),
            _ => baseRoot
        };

        if (displayRoot is not null)
        {
            RootNodes.Add(displayRoot);
        }
    }

    /// <summary>Keeps only leaf nodes; containers survive only as ancestors of kept leaves.</summary>
    private static JsonNode? PruneToLeaves(JsonNode node)
    {
        if (node.IsLeaf)
        {
            return node;
        }

        JsonNode? clone = null;
        foreach (var child in node.Children)
        {
            var kept = PruneToLeaves(child);
            if (kept is null)
            {
                continue;
            }

            clone ??= new JsonNode(node.Name, node.Path, node.TypeLabel, depth: node.Depth);
            clone.Children.Add(kept);
        }

        return clone;
    }

    /// <summary>Keeps only objects and arrays; value leaves are removed.</summary>
    private static JsonNode? PruneToContainers(JsonNode node)
    {
        if (node.IsLeaf)
        {
            return null;
        }

        var clone = new JsonNode(node.Name, node.Path, node.TypeLabel, depth: node.Depth);
        foreach (var child in node.Children)
        {
            var kept = PruneToContainers(child);
            if (kept is not null)
            {
                clone.Children.Add(kept);
            }
        }

        return clone;
    }

    /// <summary>Shallowest depth of any node whose path contains the filter.</summary>
    private static int? FindAnchorDepth(JsonNode node, string filter)
    {
        int? best = node.Path.Contains(filter, StringComparison.OrdinalIgnoreCase)
            ? node.Depth
            : null;

        foreach (var child in node.Children)
        {
            var childBest = FindAnchorDepth(child, filter);
            if (childBest is not null && (best is null || childBest < best))
            {
                best = childBest;
            }
        }

        return best;
    }

    private JsonNode? BuildFilteredTree(JsonNode node, string filter, string valueFilter, int anchorDepth, int depthLimit, bool includeAll)
    {
        var textActive = filter.Length > 0;
        var valueActive = valueFilter.Length > 0;
        var selfMatch = textActive && node.Path.Contains(filter, StringComparison.OrdinalIgnoreCase);
        var keepSubtree = includeAll || selfMatch;

        // Levels below the filter origin; negative values are ancestors of the origin.
        var withinDepth = node.Depth - anchorDepth <= depthLimit;
        if (!withinDepth)
        {
            return null;
        }

        if (node.IsLeaf)
        {
            if (!IsTypeEnabled(node.TypeLabel))
            {
                return null;
            }

            if (valueActive && !(node.Value ?? string.Empty).Contains(valueFilter, StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            return !textActive || keepSubtree ? node : null;
        }

        JsonNode? clone = null;
        foreach (var child in node.Children)
        {
            var filteredChild = BuildFilteredTree(child, filter, valueFilter, anchorDepth, depthLimit, keepSubtree);
            if (filteredChild is null)
            {
                continue;
            }

            clone ??= new JsonNode(node.Name, node.Path, node.TypeLabel, depth: node.Depth);
            clone.Children.Add(filteredChild);
        }

        clone ??= new JsonNode(node.Name, node.Path, node.TypeLabel, depth: node.Depth);

        if (!textActive)
        {
            // The value filter still hides containers that lost every leaf;
            // otherwise keep containers (even empty ones) within the depth window.
            if (valueActive && !keepSubtree && node.Children.Count > 0 && clone.Children.Count == 0)
            {
                return null;
            }

            return clone;
        }

        // When filtering, show the container if it matched or leads to a match.
        return keepSubtree || clone.Children.Count > 0 ? clone : null;
    }
}
