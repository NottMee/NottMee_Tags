using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;

namespace NottMee.Tags.WinUI;

public sealed class TagItem
{
    public string Emoji { get; set; } = "";
    public bool Separator { get; set; }
    public string DisplayText => Separator ? "————" : Emoji;
}

public sealed class FileRow
{
    public string FullPath { get; init; } = "";
    public string Name { get; init; } = "";
    public string TagsText { get; init; } = "";
    public string PathLine { get; init; } = "";
    public string SizeText { get; init; } = "";
    public string ModifiedText { get; init; } = "";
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
    private bool _missingOnly;
    private bool _andMode = true;
    private string _sort = "name";
    private bool _ascending = true;
    private int _theme;
    private string DataRoot
    {
        get
        {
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
                    if (first >= 0) _tags.Add(new TagItem { Emoji = line[2..first] });
                }
                else if (line.Length > 0 && line != "NOTTMEE_TAGS 2")
                    _tags.Add(line == "|" ? new TagItem { Separator = true } : new TagItem { Emoji = line });
            }
        }
        else
        {
            _tags.Add(new TagItem { Emoji = "❣" });
            _tags.Add(new TagItem { Emoji = "🪄" });
            _tags.Add(new TagItem { Emoji = "🗑️" });
        }

        _allRows.Clear();
        if (File.Exists(FilesFile))
        {
            foreach (var path in File.ReadAllLines(FilesFile, Encoding.UTF8).Where(x => !string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.OrdinalIgnoreCase))
                _allRows.Add(ReadRow(path));
        }
        DataStatus.Text = $"{_tags.Count(x => !x.Separator)} 个标签 · {_allRows.Count} 条文件记录";
        RenderRows();
    }

    private static FileRow ReadRow(string path)
    {
        var exists = File.Exists(path) || Directory.Exists(path);
        var tags = new List<string>();
        if (exists)
        {
            try
            {
                using var stream = new FileStream(path + ":NottMee_Tags", FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var reader = new StreamReader(stream, new UTF8Encoding(false, true));
                var payload = reader.ReadToEnd();
                var elements = StringInfo.GetTextElementEnumerator(payload);
                while (elements.MoveNext())
                {
                    var item = elements.GetTextElement();
                    if (item != "\r" && item != "\n") tags.Add(item);
                }
            }
            catch { }
        }
        var dir = Directory.Exists(path);
        var info = dir ? (FileSystemInfo)new DirectoryInfo(path) : new FileInfo(path);
        long size = 0;
        DateTime modified = DateTime.MinValue;
        if (exists)
        {
            try { info.Refresh(); modified = info.LastWriteTime; if (!dir) size = ((FileInfo)info).Length; } catch { }
        }
        var name = Path.GetFileName(path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        return new FileRow
        {
            FullPath = path,
            Name = string.IsNullOrEmpty(name) ? path : name,
            Tags = tags,
            TagsText = exists ? string.Join(" ", tags) : "⚠️⚠️⚠️",
            PathLine = (Path.GetDirectoryName(path) ?? path) + " · " + (dir ? "文件夹" : exists ? FormatSize(size) : "") +
                (exists && modified != DateTime.MinValue ? " · " + modified.ToString("yyyy-MM-dd HH:mm") : ""),
            SizeText = dir ? "文件夹" : exists ? FormatSize(size) : "",
            ModifiedText = exists && modified != DateTime.MinValue ? modified.ToString("yyyy-MM-dd HH:mm") : "",
            Exists = exists,
            Size = size,
            Modified = modified
        };
    }

    private static string FormatSize(long size)
    {
        string[] units = ["B", "KB", "MB", "GB", "TB"];
        double value = size;
        var index = 0;
        while (value >= 1024 && index < units.Length - 1) { value /= 1024; index++; }
        return index == 0 ? $"{size} B" : $"{value:0.#} {units[index]}";
    }

    private void RenderRows()
    {
        var query = SearchBox?.Text?.Trim() ?? "";
        IEnumerable<FileRow> rows = _allRows;
        if (query.Length > 0) rows = rows.Where(x => x.Name.Contains(query, StringComparison.OrdinalIgnoreCase) || x.FullPath.Contains(query, StringComparison.OrdinalIgnoreCase));
        if (_missingOnly) rows = rows.Where(x => !x.Exists);
        if (_filters.Count > 0)
            rows = rows.Where(x => _andMode ? _filters.All(x.Tags.Contains) : _filters.Any(x.Tags.Contains));
        rows = _sort switch
        {
            "tags" => _ascending ? rows.OrderBy(x => x.TagsText, StringComparer.CurrentCulture) : rows.OrderByDescending(x => x.TagsText, StringComparer.CurrentCulture),
            "path" => _ascending ? rows.OrderBy(x => x.FullPath, StringComparer.OrdinalIgnoreCase) : rows.OrderByDescending(x => x.FullPath, StringComparer.OrdinalIgnoreCase),
            "size" => _ascending ? rows.OrderBy(x => Directory.Exists(x.FullPath)).ThenBy(x => x.Size) : rows.OrderByDescending(x => !Directory.Exists(x.FullPath)).ThenByDescending(x => x.Size),
            "modified" => _ascending ? rows.OrderBy(x => x.Modified) : rows.OrderByDescending(x => x.Modified),
            _ => _ascending ? rows.OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase) : rows.OrderByDescending(x => x.Name, StringComparer.OrdinalIgnoreCase)
        };
        var result = rows.ToList();
        FileRows.ItemsSource = result;
        FilterText.Text = _filters.Count == 0 ? (_missingOnly ? "筛选：缺失文件" : "筛选：全部标签") : "筛选：" + string.Join(_andMode ? " + " : " / ", _filters);
        Footer.Text = $"已标签 {result.Count} 项，已选中 0 项";
        ModeButton.Content = _andMode ? "AND" : "OR";
    }

    private void TagList_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is not TagItem tag || tag.Separator) return;
        if (!_filters.Add(tag.Emoji)) _filters.Remove(tag.Emoji);
        RenderRows();
    }

    private void TagList_DragItemsCompleted(ListViewBase sender, DragItemsCompletedEventArgs args)
    {
        try
        {
            using var sharedLock = new FileStream(Path.Combine(DataRoot, "worker.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            var old = File.Exists(TagsFile) ? File.ReadAllLines(TagsFile, Encoding.UTF8) : Array.Empty<string>();
            var labels = new Dictionary<string, Queue<string>>(StringComparer.Ordinal);
            foreach (var line in old.Where(x => x.StartsWith("T\t", StringComparison.Ordinal)))
            {
                var split = line.IndexOf('\t', 2);
                if (split < 0) continue;
                var emoji = line[2..split];
                if (!labels.TryGetValue(emoji, out var values)) labels[emoji] = values = new Queue<string>();
                values.Enqueue(line[(split + 1)..]);
            }
            var content = new StringBuilder("NOTTMEE_TAGS 2\n");
            foreach (var item in _tags)
            {
                if (item.Separator) content.Append("S\n");
                else
                {
                    var label = labels.TryGetValue(item.Emoji, out var values) && values.Count > 0 ? values.Dequeue() : "";
                    content.Append("T\t").Append(item.Emoji).Append('\t').Append(label).Append('\n');
                }
            }
            File.WriteAllText(TagsFile, content.ToString(), new UTF8Encoding(false));
            DataStatus.Text = "标签顺序已保存";
        }
        catch (Exception ex) { DataStatus.Text = "保存顺序失败：" + ex.Message; }
    }

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e) => RenderRows();
    private void Missing_Click(object sender, RoutedEventArgs e) { _missingOnly = !_missingOnly; MissingButton.Content = _missingOnly ? "⚠ 显示全部" : "⚠ 缺失文件"; RenderRows(); }
    private void Mode_Click(object sender, RoutedEventArgs e) { _andMode = !_andMode; RenderRows(); }
    private void ClearFilter_Click(object sender, RoutedEventArgs e) { _filters.Clear(); _missingOnly = false; MissingButton.Content = "⚠ 缺失文件"; RenderRows(); }
    private void Refresh_Click(object sender, RoutedEventArgs e) => LoadData();
    private void Sort(string key) { if (_sort == key) _ascending = !_ascending; else { _sort = key; _ascending = true; } RenderRows(); }
    private void SortTags_Click(object sender, RoutedEventArgs e) => Sort("tags");
    private void SortPath_Click(object sender, RoutedEventArgs e) => Sort("path");
    private void SortSize_Click(object sender, RoutedEventArgs e) => Sort("size");
    private void SortModified_Click(object sender, RoutedEventArgs e) => Sort("modified");

    private void Theme_Click(object sender, RoutedEventArgs e)
    {
        _theme = (_theme + 1) % 3;
        ThemeButton.Content = _theme switch { 0 => "色彩：自动", 1 => "色彩：浅色", _ => "色彩：深色" };
        ApplyTheme();
        SaveThemePreference();
    }
    private void ApplyTheme()
    {
        Root.RequestedTheme = _theme == 1 ? ElementTheme.Light : _theme == 2 ? ElementTheme.Dark : ElementTheme.Default;
    }

    private void ReadThemePreference()
    {
        try
        {
            var value = File.ReadAllLines(Path.Combine(DataRoot, "config.ini"), Encoding.UTF8)
                .FirstOrDefault(x => x.StartsWith("ColorScheme=", StringComparison.Ordinal))?[12..];
            _theme = value switch { "light" => 1, "dark" => 2, _ => 0 };
        }
        catch { _theme = 0; }
        ThemeButton.Content = _theme switch { 1 => "色彩：浅色", 2 => "色彩：深色", _ => "色彩：自动" };
    }

    private void SaveThemePreference()
    {
        try
        {
            using var sharedLock = new FileStream(Path.Combine(DataRoot, "worker.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            var configPath = Path.Combine(DataRoot, "config.ini");
            var lines = File.Exists(configPath) ? File.ReadAllLines(configPath, Encoding.UTF8).ToList() : ["NOTTMEE_CONFIG 1"];
            var key = "ColorScheme=" + (_theme switch { 1 => "light", 2 => "dark", _ => "auto" });
            var index = lines.FindIndex(x => x.StartsWith("ColorScheme=", StringComparison.Ordinal));
            if (index >= 0) lines[index] = key; else lines.Add(key);
            var temp = configPath + ".tmp";
            File.WriteAllText(temp, string.Join("\n", lines) + "\n", new UTF8Encoding(false));
            File.Move(temp, configPath, true);
        }
        catch (Exception ex) { DataStatus.Text = "无法保存配色：" + ex.Message; }
    }

    private void FileRow_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button button && button.DataContext is FileRow row) Footer.Text = $"已标签 {_allRows.Count} 项，已选中 1 项 · {row.Name}";
    }

    private void FileRow_DoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        if (sender is Button button && button.DataContext is FileRow row && row.Exists) OpenPath(row.FullPath);
    }

    private void FileRow_RightTapped(object sender, RightTappedRoutedEventArgs e)
    {
        if (sender is not Button button || button.DataContext is not FileRow row) return;
        var menu = new MenuFlyout();
        var open = new MenuFlyoutItem { Text = "打开" };
        open.Click += (_, _) => OpenPath(row.FullPath);
        menu.Items.Add(open);
        var pending = new MenuFlyoutItem { Text = "加入待打标签列表…" };
        pending.Click += (_, _) => OpenClassicWithPending([row.FullPath]);
        menu.Items.Add(pending);
        menu.ShowAt(button, e.GetPosition(button));
    }

    private void OpenClassic_Click(object sender, RoutedEventArgs e) => OpenClassicWithPending([]);

    private void OpenClassicWithPending(IReadOnlyList<string> paths)
    {
        var exe = Path.Combine(DataRoot, "NottMee_Tags.exe");
        if (!File.Exists(exe)) { DataStatus.Text = "找不到 NottMee_Tags.exe；请将新 EXE 与原有 DLL、EXE 放在同一目录。"; return; }
        var arguments = "";
        if (paths.Count > 0)
        {
            var pendingDir = Path.Combine(DataRoot, "pending");
            Directory.CreateDirectory(pendingDir);
            var list = Path.Combine(pendingDir, Guid.NewGuid().ToString("N") + ".pending");
            File.WriteAllText(list, "NOTTMEE_PENDING 1\n" + string.Join("\n", paths) + "\n", new UTF8Encoding(false));
            arguments = "--open-list \"" + list + "\"";
        }
        try { Process.Start(new ProcessStartInfo(exe, arguments) { WorkingDirectory = DataRoot, UseShellExecute = true }); }
        catch (Exception ex) { DataStatus.Text = "打开完整管理工具失败：" + ex.Message; }
    }

    private static void OpenPath(string path)
    {
        try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); } catch { }
    }
}