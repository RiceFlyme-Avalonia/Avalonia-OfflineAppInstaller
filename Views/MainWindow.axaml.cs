using System.Collections.ObjectModel;
using System.Text;
using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using OfflineAppInstaller.Core;

namespace OfflineAppInstaller.Views;

public partial class MainWindow : Window
{
    private readonly OfflineConfig _config = new();
    private readonly ObservableCollection<OfflineEntry> _entries = new();

    /// <summary>是否正在后台执行安装（执行期间禁用操作按钮）。</summary>
    private bool _busy;
    private CancellationTokenSource? _cts;

    private static string LogPath => Path.Combine(SettingsStore.ResolveOutputRoot(), "offline.log");

    public MainWindow()
    {
        InitializeComponent();
        lstEntries.ItemsSource = _entries;
        LoadPersistedConfig();
        WireEvents();
        LoadLogTail();
    }

    // ===================== 配置持久化 =====================

    private void LoadPersistedConfig()
    {
        var saved = SettingsStore.Load();
        if (saved?.Entries is { Count: > 0 })
        {
            foreach (var e in saved.Entries)
                _entries.Add(e);
        }
    }

    private void SaveConfig()
    {
        _config.Entries = _entries.ToList();
        SettingsStore.Save(_config);
    }

    // ===================== 事件接线 =====================

    private void WireEvents()
    {
        menuAddFile.Click += async (_, _) => await PickAddFilesAsync();
        menuAddFolder.Click += async (_, _) => await PickAddFolderAsync();
        menuImport.Click += async (_, _) => await ImportManifestAsync();
        menuExport.Click += async (_, _) => await ExportManifestAsync();
        menuUp.Click += (_, _) => MoveSelected(-1);
        menuDown.Click += (_, _) => MoveSelected(1);
        menuEdit.Click += async (_, _) => await EditSelectedAsync();
        menuDelete.Click += async (_, _) => await DeleteSelectedAsync();
        menuClear.Click += async (_, _) => await ClearAllAsync();
        btnInstall.Click += OnInstallClick;
    }

    /// <summary>右键菜单按是否选中条目与清单是否为空启用对应操作。</summary>
    private void OnCtxOpening(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        bool hasSel = SelectedEntry() != null;
        bool hasAny = _entries.Count > 0;
        menuUp.IsEnabled = hasSel;
        menuDown.IsEnabled = hasSel;
        menuEdit.IsEnabled = hasSel;
        menuDelete.IsEnabled = hasSel;
        menuClear.IsEnabled = hasAny;
    }

    // ===================== 添加条目 =====================

    private async Task PickAddFilesAsync()
    {
        if (_busy) return;
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "选择本地安装包",
            AllowMultiple = true,
            FileTypeFilter = new[]
            {
                new FilePickerFileType("安装包 / 脚本")
                {
                    Patterns = SupportedPatterns(),
                },
                new FilePickerFileType("所有文件") { Patterns = ["*.*"] },
            },
        });

        int added = 0;
        foreach (var f in files)
        {
            string path = f.Path.LocalPath;
            if (_entries.Any(e => string.Equals(e.Path, path, StringComparison.OrdinalIgnoreCase)))
                continue;
            _entries.Add(OfflineInstallService.CreateEntry(path, OfflineInstallService.InferKind(path)));
            added++;
        }
        if (added > 0) { SaveConfig(); AppendLog($"已添加 {added} 个本地安装包。"); }
    }

    private async Task PickAddFolderAsync()
    {
        if (_busy) return;
        var dirs = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "选择包含安装包的文件夹",
            AllowMultiple = false,
        });
        if (dirs.Count == 0) return;

        string dir = dirs[0].Path.LocalPath;
        var found = OfflineInstallService.ScanDirectory(dir, recursive: false);
        int added = 0;
        foreach (var e in found)
        {
            if (_entries.Any(x => string.Equals(x.Path, e.Path, StringComparison.OrdinalIgnoreCase)))
                continue;
            _entries.Add(e);
            added++;
        }
        if (added > 0) { SaveConfig(); AppendLog($"已从文件夹导入 {added} 个安装包。"); }
        else AppendLog("该文件夹顶层未发现受支持的安装包。");
    }

    private static string[] SupportedPatterns() =>
        OfflineInstallService.SupportedExtensions.Select(e => "*" + e).ToArray();

    // ===================== 导入 / 导出清单 =====================

    private async Task ImportManifestAsync()
    {
        if (_busy) return;
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "导入离线安装清单 (JSON)",
            AllowMultiple = false,
            FileTypeFilter = new[] { new FilePickerFileType("清单 JSON") { Patterns = ["*.json"] } },
        });
        if (files.Count == 0) return;

        try
        {
            string json = File.ReadAllText(files[0].Path.LocalPath, Encoding.UTF8);
            var imported = JsonSerializer.Deserialize<OfflineConfig>(json, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true,
                TypeInfoResolver = AppSettingsJsonContext.Default,
            });
            if (imported?.Entries is not { Count: > 0 }) { AppendLog("清单为空或格式不正确。"); return; }

            int added = 0;
            foreach (var e in imported.Entries)
            {
                if (string.IsNullOrWhiteSpace(e.Path)) continue;
                if (_entries.Any(x => string.Equals(x.Path, e.Path, StringComparison.OrdinalIgnoreCase)))
                    continue;
                e.Status = "待安装";
                e.Note = "";
                _entries.Add(e);
                added++;
            }
            SaveConfig();
            AppendLog($"清单导入完成：新增 {added} 项。");
        }
        catch (Exception ex)
        {
            AppendLog($"清单导入失败：{ex.Message}");
        }
    }

    private async Task ExportManifestAsync()
    {
        if (_entries.Count == 0) { AppendLog("清单为空，无可导出内容。"); return; }
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "导出离线安装清单 (JSON)",
            SuggestedFileName = "离线安装清单",
            DefaultExtension = "json",
        });
        if (file == null) return;

        try
        {
            var cfg = new OfflineConfig { Entries = _entries.ToList() };
            string json = JsonSerializer.Serialize(cfg, new JsonSerializerOptions
            {
                WriteIndented = true,
                TypeInfoResolver = AppSettingsJsonContext.Default,
                Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            });
            File.WriteAllText(file.Path.LocalPath, json, new UTF8Encoding(false));
            AppendLog("清单已导出。");
        }
        catch (Exception ex)
        {
            AppendLog($"清单导出失败：{ex.Message}");
        }
    }

    // ===================== 条目排序 / 编辑 / 删除 =====================

    private OfflineEntry? SelectedEntry() => lstEntries.SelectedItem as OfflineEntry;

    private void MoveSelected(int delta)
    {
        if (_busy) return;
        int idx = lstEntries.SelectedIndex;
        int target = idx + delta;
        if (idx < 0 || target < 0 || target >= _entries.Count) return;
        var item = _entries[idx];
        _entries.RemoveAt(idx);
        _entries.Insert(target, item);
        lstEntries.SelectedIndex = target;
        SaveConfig();
    }

    private async Task EditSelectedAsync()
    {
        if (_busy) return;
        var entry = SelectedEntry();
        if (entry == null) { AppendLog("请先在列表中选择要编辑的条目。"); return; }

        var dlg = new EntryEditorDialog { Entry = entry };
        var result = await dlg.ShowDialog<OfflineEntry?>(this);
        if (result != null)
        {
            entry.Name = result.Name;
            entry.Args = result.Args;
            SaveConfig();
        }
    }

    private async Task DeleteSelectedAsync()
    {
        if (_busy) return;
        var entry = SelectedEntry();
        if (entry == null) { AppendLog("请先选择要删除的条目。"); return; }

        var confirm = new ConfirmDialog { Message = $"确定删除条目「{entry.Name}」？\n（仅移除清单记录，不删除磁盘文件）" };
        bool ok = await confirm.ShowDialog<bool>(this);
        if (!ok) return;

        _entries.Remove(entry);
        SaveConfig();
        AppendLog($"已删除条目「{entry.Name}」。");
    }

    private async Task ClearAllAsync()
    {
        if (_busy) return;
        if (_entries.Count == 0) return;
        var confirm = new ConfirmDialog { Message = $"确定清空全部 {_entries.Count} 个条目？\n（仅移除清单记录，不删除磁盘文件）" };
        bool ok = await confirm.ShowDialog<bool>(this);
        if (!ok) return;

        _entries.Clear();
        SaveConfig();
        AppendLog("清单已清空。");
    }

    // ===================== 批量安装 =====================

    private async void OnInstallClick(object? sender, RoutedEventArgs e)
    {
        if (_busy) return;

        var picked = _entries.Where(a => a.Selected).ToList();
        if (picked.Count == 0)
        {
            AppendLog("未勾选任何安装包，请先勾选要安装的条目。");
            return;
        }

        SaveConfig();
        _busy = true;
        SetBusy(true);
        SetStatus($"正在安装 0 / {picked.Count} …");
        _cts = new CancellationTokenSource();
        AppendLog($"════ 开始离线安装（共 {picked.Count} 项）════");

        int done = 0, ok = 0, fail = 0;
        foreach (var entry in picked)
        {
            if (_cts.IsCancellationRequested) break;
            var result = await OfflineInstallService.InstallEntryAsync(entry, AppendLog, _cts.Token);
            done++;
            if (result.Status == "成功") ok++;
            else if (result.Status == "失败" || result.Status == "已取消") fail++;
            SetStatus($"正在安装 {done} / {picked.Count}（成功 {ok}，失败 {fail}）…");
        }

        _busy = false;
        SetBusy(false);
        SetStatus($"完成：成功 {ok}，失败 {fail}，共 {picked.Count} 项。");
        AppendLog($"════ 离线安装结束：成功 {ok}，失败 {fail} ════");
    }

    // ===================== 日志与状态 =====================

    private void AppendLog(string message)
    {
        Dispatcher.UIThread.Post(() =>
        {
            txtLog.Text += message + Environment.NewLine;
            try { File.AppendAllText(LogPath, message + Environment.NewLine, new UTF8Encoding(false)); }
            catch { /* 日志写入失败不阻断主流程 */ }
        });
    }

    private void LoadLogTail()
    {
        try
        {
            if (!File.Exists(LogPath)) return;
            string data = File.ReadAllText(LogPath, Encoding.UTF8);
            if (data.Length > 40000) data = data[^40000..];
            txtLog.Text = data;
        }
        catch { /* 日志读取失败忽略 */ }
    }

    private void SetStatus(string text) => lblStatus.Text = text;

    private void SetBusy(bool busy)
    {
        btnInstall.IsEnabled = !busy;
    }
}
