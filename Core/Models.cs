using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;

namespace OfflineAppInstaller.Core;

/// <summary>本地安装包 / 离线源条目（不联网，路径全部来自本地）。</summary>
public class OfflineEntry : INotifyPropertyChanged
{
    /// <summary>清单内稳定标识。</summary>
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    /// <summary>显示名（默认取文件名）。</summary>
    public string Name { get; set; } = "";

    /// <summary>本地安装包路径（文件或目录）。</summary>
    public string Path { get; set; } = "";

    /// <summary>静默安装参数（可编辑；不同安装包开关不同，留空则按类型走默认）。</summary>
    public string Args { get; set; } = "";

    /// <summary>条目类型：exe / msi / msu / bat / cmd / reg / vbs / msix / appx / 目录。</summary>
    public string Kind { get; set; } = "exe";

    private bool _selected = true;
    private string _status = "待安装";
    private string _note = "";

    /// <summary>是否勾选待安装。</summary>
    public bool Selected
    {
        get => _selected;
        set { _selected = value; OnPropertyChanged(); }
    }

    /// <summary>最近一次执行状态（运行态，不持久化）。</summary>
    [JsonIgnore]
    public string Status
    {
        get => _status;
        set { _status = value; OnPropertyChanged(); }
    }

    /// <summary>执行备注 / 错误摘要（运行态，不持久化）。</summary>
    [JsonIgnore]
    public string Note
    {
        get => _note;
        set { _note = value; OnPropertyChanged(); }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

/// <summary>离线安装器持久化配置：清单条目整体落盘，下次打开续编。</summary>
public class OfflineConfig
{
    /// <summary>本地安装包 / 离线源条目列表。</summary>
    public List<OfflineEntry> Entries { get; set; } = new();
}
