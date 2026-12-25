using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.Storage.Pickers;

namespace NottMee.Tags.WinUI;

public sealed class TagItem
{
    public string Emoji { get; set; } = "";
    public string AccessKey { get; set; } = "";
    public bool Separator { get; set; }
    public string DisplayText => Separator ? "鈥斺€斺€斺€? : string.IsNullOrEmpty(AccessKey) ? Emoji : AccessKey + "涓? + Emoji;
}

public sealed class FileRow
{
    public string FullPath { get; init; } = "";
    public string Name { get; init; } = "";
    public string TagsText { get; init; } = "";
    public string PathLine { get; init; } = "";
    public bool Exists { get; init; }
    public long Size { get; init; }
    public DateTime Modified { get; init; }
    public IReadOnlyList<string> Tags { get; init; } = Array.Empty<string>();
}

public sealed partial class MainWindow : Window
{
    private readonly ObservableCollection<TagItem> _tags = new();
    private readonly List<FileRow> _allRows = new();
    private readonly HashSet<string> _filters = new(StringComparer.Ordinal);
    private readonly HashSet<string> _batchTags = new(StringComparer.Ordinal);
    private readonly HashSet<string> _pendingPaths = new(StringComparer.OrdinalIgnoreCase);
    private TagItem? _selectedTag;
    private bool _missingOnly;
    private bool _andMode = true;
    private bool _showPending;
    private string _sort = "name";
    private bool _ascending = true;
    private int _theme;

    private string DataRoot
    {
        get
        {
            var overridePath = Environment.GetEnvironmentVariable("NOTTMEE_DATA");
            if (!string.IsNullOrWhiteSpace(overridePath)) return overridePath;
            var current = AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar);
            var parent = Directory.GetParent(current)?.FullName;
            return parent is not null && File.Exists(Path.Combine(parent, "NottMee_Tags.exe")) ? parent : current;
        }
    }
    private string TagsFile => Path.Combine(DataRoot, "!NottMee_Tags.txt");
    private string FilesFile => Path.Combine(DataRoot, "!NottMee_Files.txt");

    public MainWindow()
    {
        InitializeComponent();
        TagList.ItemsSource = _tags;
        LoadData();
        ReadThemePreference();
        ApplyTheme();
    }

    private void LoadData()
    {
        _tags.Clear();
        if (File.Exists(TagsFile))
        {
            foreach (var line in File.ReadAllLines(TagsFile, Encoding.UTF8))
            {
                if (line == "S") _tags.Add(new TagItem { Separator = true });
                else if (line.StartsWith("T\t", StringComparison.Ordinal))
                {
                    var first = line.IndexOf('\t', 2);
                    if (first < 0) continue;
                    _tags.Add(new TagItem { Emoji = line[2..first], AccessKey = line[(first + 1)..] });
                }
                else if (line.Length > 0 && line != "NOTTMEE_TAGS 2")
                    _tags.Add(line == "|" ? new TagItem { Separator = true } : new TagItem { Emoji = line });
            }
        }
        else
        {
            _tags.Add(new TagItem { Emoji = "鉂? });
            _tags.Add(new TagItem { Emoji = "馃獎" });
            _tags.Add(new TagItem { Emoji = "馃棏锔? });
        }

        _allRows.Clear();
        if (File.Exists(FilesFile))
        {
            foreach (var path in File.ReadAllLines(FilesFile, Encoding.UTF8).Where(x => !string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.OrdinalIgnoreCase))
                _allRows.Add(ReadRow(path));
        }
        _pendingPaths.RemoveWhere(path => _allRows.Any(x => string.Equals(x.FullPath, path, StringComparison.OrdinalIgnoreCase)));
        DataStatus.Text = $"{_tags.Count(x => !x.Separator)} 涓爣绛?路 {_allRows.Count} 鏉℃枃浠惰褰?;
        RenderRows();
    }

    private static FileRow ReadRow(string path)
    {
        var exists = File.Exists(path) || Directory.Exists(path);
        var tags = exists ? ReadAds(path) : new List<string>();
        var directory = Directory.Exists(path);
        long size = 0;
        DateTime modified = DateTime.MinValue;
        if (exists)
        {
            try
            {
                var info = directory ? (FileSystemInfo)new DirectoryInfo(path) : new FileInfo(path);
                info.Refresh();
                modified = info.LastWriteTime;
                if (!directory) size = ((FileInfo)info).Length;
            }
            catch { }
        }
        var name = Path.GetFileName(path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        var pathText = Path.GetDirectoryName(path) ?? path;
        var sizeText = directory ? "鏂囦欢澶? : exists ? FormatSize(size) : "";
        if (exists && modified != DateTime.MinValue) pathText += " 路 " + sizeText + " 路 " + modified.ToString("yyyy-MM-dd HH:mm");
        else if (sizeText.Length > 0) pathText += " 路 " + sizeText;
        return new FileRow
        {
            FullPath = path,
            Name = string.IsNullOrEmpty(name) ? path : name,
            Tags = tags,
            TagsText = exists ? string.Join(" ", tags) : "鈿狅笍鈿狅笍鈿狅笍",
            PathLine = pathText,
            Exists = exists,
            Size = size,
            Modified = modified
        };
    }

    private static List<string> ReadAds(string path)
    {
        try
        {
            using var stream = new FileStream(path + ":NottMee_Tags", FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream, new UTF8Encoding(false, true));
            var payload = reader.ReadToEnd();
            var result = new List<string>();
            var elements = StringInfo.GetTextElementEnumerator(payload);
            while (elements.MoveNext())
            {
                var item = elements.GetTextElement();
                if (item != "\r" && item != "\n") result.Add(item);
            }
            return result;
        }
        catch { return new List<string>(); }
    }

    private static string FormatSize(long size)
    {
        string[] units = ["B", "KB", "MB", "GB", "TB"];
        double value = size;
        var index = 0;
        while (value >= 1024 && index < units.Length - 1) { value /= 1024; index++; }
        return index == 0 ? $"{size} B" : $"{value:0.#} {units[index]}";
    }

    private IEnumerable<FileRow> CurrentSource()
    {
        IEnumerable<FileRow> rows = _showPending ? _pendingPaths.Select(ReadRow) : _allRows;
        var query = SearchBox?.Text?.Trim() ?? "";
        if (query.Length > 0) rows = rows.Where(x => x.Name.Contains(query, StringComparison.OrdinalIgnoreCase) || x.FullPath.Contains(query, StringComparison.OrdinalIgnoreCase));
        if (_missingOnly) rows = rows.Where(x => !x.Exists);
        if (!_showPending && _filters.Count > 0)
            rows = rows.Where(x => _andMode ? _filters.All(x.Tags.Contains) : _filters.Any(x.Tags.Contains));
        return _sort switch
        {
            "tags" => _ascending ? rows.OrderBy(x => x.TagsText, StringComparer.CurrentCulture) : rows.OrderByDescending(x => x.TagsText, StringComparer.CurrentCulture),
            "path" => _ascending ? rows.OrderBy(x => x.FullPath, StringComparer.OrdinalIgnoreCase) : rows.OrderByDescending(x => x.FullPath, StringComparer.OrdinalIgnoreCase),
            "size" => _ascending ? rows.OrderBy(x => Directory.Exists(x.FullPath)).ThenBy(x => x.Size) : rows.OrderByDescending(x => !Directory.Exists(x.FullPath)).ThenByDescending(x => x.Size),
            "modified" => _ascending ? rows.OrderBy(x => x.Modified) : rows.OrderByDescending(x => x.Modified),
            _ => _ascending ? rows.OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase) : rows.OrderByDescending(x => x.Name, StringComparer.OrdinalIgnoreCase)
        };
    }

    private void RenderRows()
    {
        if (FileRows is null) return;
        var rows = CurrentSource().ToList();
        FileRows.ItemsSource = rows;
        var chosen = _showPending ? _batchTags : _filters;
        FilterText.Text = _showPending ? "寰呮墦鏍囩 路 閫夋嫨宸︿晶鏍囩鍚庢壒閲忓啓鍏?ADS" : chosen.Count == 0 ? (_missingOnly ? "绛涢€夛細缂哄け鏂囦欢" : "绛涢€夛細鍏ㄩ儴鏍囩") : "绛涢€夛細" + string.Join(_andMode ? " + " : " / ", chosen);
        Footer.Text = $"{(_showPending ? "寰呮墦鏍囩" : "宸叉爣绛?)} {rows.Count} 椤癸紝宸查€変腑 {FileRows.SelectedItems.Count} 椤?;
        ModeButton.Content = _andMode ? "AND" : "OR";
        PendingButton.Content = _showPending ? "宸叉爣绛炬枃浠? : $"寰呮墦鏍囩 ({_pendingPaths.Count})";
    }

    private void TagList_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is not TagItem tag) return;
        _selectedTag = tag;
        if (tag.Separator) return;
        TagInput.Text = tag.Emoji;
        HotkeyInput.Text = tag.AccessKey;
        if (_showPending)
        {
            if (!_batchTags.Add(tag.Emoji)) _batchTags.Remove(tag.Emoji);
        }
        else if (!_filters.Add(tag.Emoji)) _filters.Remove(tag.Emoji);
        RenderRows();
    }

    private void TagList_DragItemsCompleted(ListViewBase sender, DragItemsCompletedEventArgs args) => SaveTags();

    private void SaveTags()
    {
        try
        {
            using var sharedLock = new FileStream(Path.Combine(DataRoot, "worker.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            var content = new StringBuilder("NOTTMEE_TAGS 2\n");
            foreach (var tag in _tags)
                if (tag.Separator) content.Append("S\n");
                else content.Append("T\t").Append(tag.Emoji).Append('\t').Append(tag.AccessKey).Append('\n');
            AtomicWrite(TagsFile, content.ToString());
            DataStatus.Text = $"宸蹭繚瀛?{_tags.Count(x => !x.Separator)} 涓爣绛?;
        }
        catch (Exception ex) { DataStatus.Text = "淇濆瓨鏍囩澶辫触锛? + ex.Message; }
    }

    private void AddTag_Click(object sender, RoutedEventArgs e)
    {
        var emoji = TagInput.Text.Trim();
        if (emoji.Length == 0 || _tags.Any(x => !x.Separator && x.Emoji == emoji)) { DataStatus.Text = "璇疯緭鍏ユ湭浣跨敤鐨勫疄闄呮爣绛惧悕"; return; }
        _tags.Add(new TagItem { Emoji = emoji, AccessKey = HotkeyInput.Text.Trim() });
        SaveTags();
        RenderRows();
    }

    private void DeleteTag_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedTag is null || !_tags.Contains(_selectedTag)) return;
        _tags.Remove(_selectedTag);
        _filters.Remove(_selectedTag.Emoji);
        _batchTags.Remove(_selectedTag.Emoji);
        _selectedTag = null;
        SaveTags();
        RenderRows();
    }

    private async void RenameTag_Click(object sender, RoutedEventArgs e)
    {
        var selected = _selectedTag;
        var replacement = TagInput.Text.Trim();
        if (selected is null || selected.Separator || replacement.Length == 0) return;
        if (replacement == selected.Emoji)
        {
            selected.AccessKey = HotkeyInput.Text.Trim();
            TagList.ItemsSource = null;
            TagList.ItemsSource = _tags;
            SaveTags();
            return;
        }
        var dialog = new ContentDialog
        {
            Title = "纭鎵归噺淇敼鏍囩",
            Content = $"灏?{selected.Emoji} 鏀逛负 {replacement}锛屽苟鏇存柊 {_allRows.Count} 鏉℃枃浠惰褰曚腑瀵瑰簲鏂囦欢鐨?ADS 鏍囩銆傛鎿嶄綔鍙兘闇€瑕佷竴浜涙椂闂淬€?,
            PrimaryButtonText = "纭淇敼",
            CloseButtonText = "鍙栨秷",
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = Root.XamlRoot
        };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;
        try
        {
            var paths = _allRows.Where(x => x.Exists && x.Tags.Contains(selected.Emoji)).Select(x => x.FullPath).ToList();
            foreach (var path in paths)
            {
                var tags = ReadAds(path);
                var index = tags.IndexOf(selected.Emoji);
                if (index >= 0) { tags[index] = replacement; WriteAds(path, tags); }
            }
            _filters.Remove(selected.Emoji);
            _batchTags.Remove(selected.Emoji);
            selected.Emoji = replacement;
            selected.AccessKey = HotkeyInput.Text.Trim();
            SaveTags();
            LoadData();
            DataStatus.Text = $"宸叉洿鏂?{paths.Count} 涓枃浠剁殑 ADS 鏍囩";
        }
        catch (Exception ex) { DataStatus.Text = "鎵归噺淇敼澶辫触锛? + ex.Message; }
    }

    private void MoveTagUp_Click(object sender, RoutedEventArgs e) => MoveSelectedTag(-1);
    private void MoveTagDown_Click(object sender, RoutedEventArgs e) => MoveSelectedTag(1);
    private void MoveSelectedTag(int direction)
    {
        if (_selectedTag is null) return;
        var index = _tags.IndexOf(_selectedTag);
        var next = index + direction;
        if (index < 0 || next < 0 || next >= _tags.Count) return;
        _tags.Move(index, next);
        SaveTags();
    }

    private void AddSeparator_Click(object sender, RoutedEventArgs e)
    {
        var index = _selectedTag is null ? _tags.Count : _tags.IndexOf(_selectedTag) + 1;
        _tags.Insert(index, new TagItem { Separator = true });
        SaveTags();
    }

    private static void AtomicWrite(string path, string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + ".tmp";
        File.WriteAllText(temp, content, new UTF8Encoding(false));
        File.Move(temp, path, true);
    }

    private void SaveFiles()
    {
        try
        {
            using var sharedLock = new FileStream(Path.Combine(DataRoot, "worker.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            AtomicWrite(FilesFile, string.Join("\n", _allRows.Select(x => x.FullPath)) + (_allRows.Count > 0 ? "\n" : ""));
        }
        catch (Exception ex) { DataStatus.Text = "淇濆瓨鏂囦欢璁板綍澶辫触锛? + ex.Message; }
    }

    private static void WriteAds(string path, IReadOnlyList<string> tags)
    {
        var write = File.GetLastWriteTimeUtc(path);
        var access = File.GetLastAccessTimeUtc(path);
        var ads = path + ":NottMee_Tags";
        if (tags.Count == 0)
        {
            try { File.Delete(ads); } catch (FileNotFoundException) { }
        }
        else
        {
            using var stream = new FileStream(ads, FileMode.Create, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
            using var writer = new StreamWriter(stream, new UTF8Encoding(false));
            writer.Write(string.Concat(tags));
        }
        File.SetLastWriteTimeUtc(path, write);
        File.SetLastAccessTimeUtc(path, access);
    }

    private async void AddFiles_Click(object sender, RoutedEventArgs e)
    {
        var picker = new FileOpenPicker { ViewMode = PickerViewMode.List, SuggestedStartLocation = PickerLocationId.ComputerFolder };
        picker.FileTypeFilter.Add("*");
        WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(this));
        var files = await picker.PickMultipleFilesAsync();
        if (files is null) return;
        foreach (var file in files) _pendingPaths.Add(file.Path);
        EnterPending();
    }

    private async void AddFolder_Click(object sender, RoutedEventArgs e)
    {
        var picker = new FolderPicker { SuggestedStartLocation = PickerLocationId.ComputerFolder };
        picker.FileTypeFilter.Add("*");
        WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(this));
        var folder = await picker.PickSingleFolderAsync();
        if (folder is null) return;
        _pendingPaths.Add(folder.Path);
        EnterPending();
    }

    private void EnterPending()
    {
        _showPending = true;
        _filters.Clear();
        FileRows.SelectedItems.Clear();
        RenderRows();
    }

    private void PendingView_Click(object sender, RoutedEventArgs e)
    {
        _showPending = !_showPending;
        FileRows.SelectedItems.Clear();
        RenderRows();
    }

    private List<FileRow> SelectedOrPendingRows()
    {
        var selected = FileRows.SelectedItems.OfType<FileRow>().ToList();
        if (selected.Count == 0 && _showPending) selected = _pendingPaths.Select(ReadRow).ToList();
        return selected;
    }

    private void BatchAdd_Click(object sender, RoutedEventArgs e) => ApplyTags(add: true);
    private void BatchRemove_Click(object sender, RoutedEventArgs e) => ApplyTags(add: false);
    private void ApplyTags(bool add)
    {
        var rows = SelectedOrPendingRows();
        var chosen = (_showPending ? _batchTags : _filters).ToHashSet(StringComparer.Ordinal);
        if (chosen.Count == 0 && _selectedTag is { Separator: false }) chosen.Add(_selectedTag.Emoji);
        if (rows.Count == 0 || chosen.Count == 0) { DataStatus.Text = "璇峰厛閫夋嫨鏂囦欢鍜岃嚦灏戜竴涓乏渚ф爣绛?; return; }
        var completed = 0;
        foreach (var row in rows.Where(x => x.Exists))
        {
            try
            {
                var tags = ReadAds(row.FullPath);
                if (add)
                {
                    foreach (var tag in _tags.Where(x => !x.Separator).Select(x => x.Emoji).Where(chosen.Contains))
                        if (!tags.Contains(tag, StringComparer.Ordinal)) tags.Add(tag);
                }
                else tags.RemoveAll(chosen.Contains);
                WriteAds(row.FullPath, tags);
                if (!_allRows.Any(x => string.Equals(x.FullPath, row.FullPath, StringComparison.OrdinalIgnoreCase))) _allRows.Add(ReadRow(row.FullPath));
                if (_showPending) _pendingPaths.Remove(row.FullPath);
                completed++;
            }
            catch (Exception ex) { DataStatus.Text = "閮ㄥ垎鏂囦欢鎿嶄綔澶辫触锛? + ex.Message; }
        }
        SaveFiles();
        _batchTags.Clear();
        LoadData();
        DataStatus.Text = $"宸插鐞?{completed} 涓」鐩?;
    }

    private async void ScanFolder_Click(object sender, RoutedEventArgs e)
    {
        var picker = new FolderPicker { SuggestedStartLocation = PickerLocationId.ComputerFolder };
        picker.FileTypeFilter.Add("*");
        WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(this));
        var folder = await picker.PickSingleFolderAsync();
        if (folder is null) return;
        try
        {
            var paths = new List<string> { folder.Path };
            paths.AddRange(Directory.EnumerateFileSystemEntries(folder.Path, "*", SearchOption.AllDirectories));
            var found = paths.Select(ReadRow).Where(x => x.Exists && x.Tags.Count > 0).ToList();
            foreach (var row in found)
                if (!_allRows.Any(x => string.Equals(x.FullPath, row.FullPath, StringComparison.OrdinalIgnoreCase))) _allRows.Add(row);
            SaveFiles();
            _showPending = false;
            LoadData();
            DataStatus.Text = $"鎵弿瀹屾垚锛氳褰?{found.Count} 涓凡鏈?ADS 鏍囩鐨勬枃浠舵垨鏂囦欢澶?;
        }
        catch (Exception ex) { DataStatus.Text = "鎵弿澶辫触锛? + ex.Message; }
    }

    private async void Relocate_Click(object sender, RoutedEventArgs e)
    {
        var rows = FileRows.SelectedItems.OfType<FileRow>().Where(x => !x.Exists).ToList();
        if (rows.Count != 1) { DataStatus.Text = "璇烽€変腑涓€涓け韪褰曞悗閲嶆柊瀹氫綅"; return; }
        var picker = new FileOpenPicker { ViewMode = PickerViewMode.List, SuggestedStartLocation = PickerLocationId.ComputerFolder };
        picker.FileTypeFilter.Add("*");
        WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(this));
        var file = await picker.PickSingleFileAsync();
        if (file is null) return;
        var index = _allRows.FindIndex(x => string.Equals(x.FullPath, rows[0].FullPath, StringComparison.OrdinalIgnoreCase));
        if (index >= 0) _allRows[index] = ReadRow(file.Path);
        SaveFiles();
        LoadData();
    }

    private void RemoveRecords_Click(object sender, RoutedEventArgs e)
    {
        var selected = FileRows.SelectedItems.OfType<FileRow>().ToList();
        if (_showPending)
        {
            foreach (var row in selected) _pendingPaths.Remove(row.FullPath);
        }
        else
        {
            foreach (var row in selected) _allRows.RemoveAll(x => string.Equals(x.FullPath, row.FullPath, StringComparison.OrdinalIgnoreCase));
            SaveFiles();
        }
        RenderRows();
    }

    private void ClearPending_Click(object sender, RoutedEventArgs e)
    {
        _pendingPaths.Clear();
        _batchTags.Clear();
        _showPending = false;
        FileRows.SelectedItems.Clear();
        RenderRows();
    }

    private void FileRows_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        Footer.Text = $"{(_showPending ? "寰呮墦鏍囩" : "宸叉爣绛?)} {FileRows.Items.Count} 椤癸紝宸查€変腑 {FileRows.SelectedItems.Count} 椤?;
    }

    private void FileRows_RightTapped(object sender, RightTappedRoutedEventArgs e)
    {
        var element = e.OriginalSource as FrameworkElement;
        while (element is not null && element.DataContext is not FileRow) element = element.Parent as FrameworkElement;
        if (element?.DataContext is not FileRow row) return;
        if (!FileRows.SelectedItems.Contains(row)) { FileRows.SelectedItems.Clear(); FileRows.SelectedItem = row; }
        var menu = new MenuFlyout();
        if (row.Exists)
        {
            var open = new MenuFlyoutItem { Text = "鎵撳紑" };
            open.Click += (_, _) => OpenPath(row.FullPath);
            menu.Items.Add(open);
        }
        var pending = new MenuFlyoutItem { Text = "鍔犲叆寰呮墦鏍囩鍒楄〃" };
        pending.Click += (_, _) => { _pendingPaths.Add(row.FullPath); EnterPending(); };
        menu.Items.Add(pending);
        var remove = new MenuFlyoutItem { Text = "鍒犻櫎璁板綍" };
        remove.Click += (_, _) => { _allRows.RemoveAll(x => x.FullPath == row.FullPath); SaveFiles(); RenderRows(); };
        menu.Items.Add(remove);
        menu.ShowAt(element, e.GetPosition(element));
    }

    private void FileRow_DoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        if (sender is FrameworkElement element && element.DataContext is FileRow row && row.Exists) OpenPath(row.FullPath);
    }

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e) => RenderRows();
    private void Missing_Click(object sender, RoutedEventArgs e) { _missingOnly = !_missingOnly; MissingButton.Content = _missingOnly ? "鈿?鏄剧ず鍏ㄩ儴" : "鈿?缂哄け鏂囦欢"; RenderRows(); }
    private void Mode_Click(object sender, RoutedEventArgs e) { _andMode = !_andMode; RenderRows(); }
    private void ClearFilter_Click(object sender, RoutedEventArgs e) { _filters.Clear(); _batchTags.Clear(); _missingOnly = false; MissingButton.Content = "鈿?缂哄け鏂囦欢"; RenderRows(); }
    private void Refresh_Click(object sender, RoutedEventArgs e) => LoadData();
    private void Sort(string key) { if (_sort == key) _ascending = !_ascending; else { _sort = key; _ascending = true; } RenderRows(); }
    private void SortTags_Click(object sender, RoutedEventArgs e) => Sort("tags");
    private void SortPath_Click(object sender, RoutedEventArgs e) => Sort("path");
    private void SortSize_Click(object sender, RoutedEventArgs e) => Sort("size");
    private void SortModified_Click(object sender, RoutedEventArgs e) => Sort("modified");

    private void Theme_Click(object sender, RoutedEventArgs e)
    {
        _theme = (_theme + 1) % 3;
        ApplyTheme();
        SaveThemePreference();
    }
    private void ApplyTheme()
    {
        Root.RequestedTheme = _theme == 1 ? ElementTheme.Light : _theme == 2 ? ElementTheme.Dark : ElementTheme.Default;
        ThemeButton.Content = _theme switch { 1 => "鑹插僵锛氭祬鑹?, 2 => "鑹插僵锛氭繁鑹?, _ => "鑹插僵锛氳嚜鍔? };
    }
    private void ReadThemePreference()
    {
        try
        {
            var value = File.ReadAllLines(Path.Combine(DataRoot, "config.ini"), Encoding.UTF8).FirstOrDefault(x => x.StartsWith("ColorScheme=", StringComparison.Ordinal))?[12..];
            _theme = value switch { "light" => 1, "dark" => 2, _ => 0 };
        }
        catch { _theme = 0; }
    }
    private void SaveThemePreference()
    {
        try
        {
            using var sharedLock = new FileStream(Path.Combine(DataRoot, "worker.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            var configPath = Path.Combine(DataRoot, "config.ini");
            var lines = File.Exists(configPath) ? File.ReadAllLines(configPath, Encoding.UTF8).ToList() : new List<string> { "NOTTMEE_CONFIG 1" };
            var key = "ColorScheme=" + (_theme switch { 1 => "light", 2 => "dark", _ => "auto" });
            var index = lines.FindIndex(x => x.StartsWith("ColorScheme=", StringComparison.Ordinal));
            if (index >= 0) lines[index] = key; else lines.Add(key);
            AtomicWrite(configPath, string.Join("\n", lines) + "\n");
        }
        catch (Exception ex) { DataStatus.Text = "鏃犳硶淇濆瓨閰嶈壊锛? + ex.Message; }
    }

    private void OpenClassic_Click(object sender, RoutedEventArgs e)
    {
        var exe = Path.Combine(DataRoot, "NottMee_Tags.exe");
        if (!File.Exists(exe)) { DataStatus.Text = "鏈壘鍒板悓鐩綍鐨?NottMee_Tags.exe锛涚粡鍏哥鐞嗗櫒鍙彁渚涙敞鍐屼笌楂樼骇缁存姢鍔熻兘"; return; }
        try { Process.Start(new ProcessStartInfo(exe) { WorkingDirectory = DataRoot, UseShellExecute = true }); }
        catch (Exception ex) { DataStatus.Text = "鎵撳紑缁忓吀绠＄悊鍣ㄥけ璐ワ細" + ex.Message; }
    }

    private static void OpenPath(string path)
    {
        try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); } catch { }
    }
}

