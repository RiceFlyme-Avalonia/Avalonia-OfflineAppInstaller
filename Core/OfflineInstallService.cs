using System.Diagnostics;
using System.Text;

namespace OfflineAppInstaller.Core;

/// <summary>单条安装结果：状态文案与备注。</summary>
public sealed record InstallResult(string Status, string Note);

/// <summary>
/// 离线安装服务：本地安装包 / 离线源批量静默安装。全程不联网，不接入在线下载引擎。
/// 命令按包类型构造：MSI / MSU / BAT / CMD / REG / VBS / MSIX / APPX / 目录主程序。
/// </summary>
public static class OfflineInstallService
{
    /// <summary>受支持的安装包扩展名（小写，含点）。</summary>
    public static readonly string[] SupportedExtensions =
    {
        ".exe", ".msi", ".msu", ".bat", ".cmd", ".reg", ".vbs",
        ".msix", ".msixbundle", ".appx", ".appxbundle",
    };

    /// <summary>按路径扩展名推断条目类型；目录归为「目录」。</summary>
    public static string InferKind(string path)
    {
        if (Directory.Exists(path)) return "目录";
        string ext = Path.GetExtension(path).ToLowerInvariant();
        return ext switch
        {
            ".msi" => "msi",
            ".msu" => "msu",
            ".bat" => "bat",
            ".cmd" => "cmd",
            ".reg" => "reg",
            ".vbs" => "vbs",
            ".msix" or ".msixbundle" => "msix",
            ".appx" or ".appxbundle" => "appx",
            _ => "exe",
        };
    }

    /// <summary>各类型默认静默参数；exe 不强加开关（各安装包静默约定不同，由条目参数填写）。</summary>
    public static string DefaultArgs(string kind) => kind switch
    {
        "msi" => "/qn /norestart",
        "msu" => "/quiet /norestart",
        _ => "",
    };

    /// <summary>扫描目录内受支持的安装包（默认仅顶层；可递归）。</summary>
    public static List<OfflineEntry> ScanDirectory(string dir, bool recursive = false)
    {
        var list = new List<OfflineEntry>();
        if (!Directory.Exists(dir)) return list;

        var opt = recursive ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly;
        foreach (var file in Directory.EnumerateFiles(dir, "*", opt))
        {
            string ext = Path.GetExtension(file).ToLowerInvariant();
            if (!SupportedExtensions.Contains(ext)) continue;
            list.Add(CreateEntry(file, InferKind(file)));
        }
        return list;
    }

    /// <summary>由本地文件路径构造条目：名称取文件名（去扩展名），类型与默认参数填充。</summary>
    public static OfflineEntry CreateEntry(string path, string kind)
    {
        string name = Path.GetFileName(path);
        if (kind != "目录" && name.Contains('.'))
            name = name[..name.LastIndexOf('.')];
        return new OfflineEntry
        {
            Name = name,
            Path = path,
            Kind = kind,
            Args = DefaultArgs(kind),
            Selected = true,
        };
    }

    /// <summary>探测目录内主启动文件（优先 exe &gt; bat/cmd &gt; lnk &gt; vbs）；无则返回 null。</summary>
    public static string? FindMainFile(string dir)
    {
        if (!Directory.Exists(dir)) return null;
        string? found = null;
        int prio = 99;
        foreach (var file in Directory.EnumerateFiles(dir))
        {
            string ext = Path.GetExtension(file).ToLowerInvariant();
            int p = ext switch
            {
                ".exe" => 0,
                ".bat" or ".cmd" => 1,
                ".lnk" => 2,
                ".vbs" => 3,
                _ => 99,
            };
            if (p < prio) { prio = p; found = file; }
        }
        return found;
    }

    /// <summary>
    /// 构造进程执行信息。返回 (FileName, Arguments, WorkingDirectory, IsShellCommand)。
    /// 直接安装包走文件本体；MSI/MSU 走安装器；脚本/注册表走解释器；商店包走 PowerShell。
    /// </summary>
    public static (string FileName, string Arguments, string WorkingDir) BuildCommand(OfflineEntry entry)
    {
        string path = entry.Path;
        string workDir = Directory.Exists(path) ? path : Path.GetDirectoryName(path) ?? "";
        string args = string.IsNullOrWhiteSpace(entry.Args) ? DefaultArgs(entry.Kind) : entry.Args;

        return entry.Kind switch
        {
            "msi" => ("msiexec.exe", $"/i \"{path}\" {args}".Trim(), workDir),
            "msu" => ("wusa.exe", $"\"{path}\" {args}".Trim(), workDir),
            "bat" => ("cmd.exe", $"/c \"{path}\"", workDir),
            "cmd" => ("cmd.exe", $"/c \"{path}\"", workDir),
            "reg" => ("reg.exe", $"import \"{path}\"", workDir),
            "vbs" => ("cscript.exe", $"//nologo \"{path}\"", workDir),
            "msix" or "appx" =>
                (PwshHost.Resolve() ?? "", $"-NoProfile -ExecutionPolicy Bypass -Command \"Add-AppxPackage -Path '{path}'\"", workDir),
            "目录" =>
                FindMainFile(path) is string main
                    ? (main, args, path)
                    : ("cmd.exe", "/c echo 目录内无主启动文件", path),
            _ => (path, args, workDir),
        };
    }

    /// <summary>执行单条安装包，回填条目状态与备注；退出码 0 / 3010 视为成功。</summary>
    public static async Task<InstallResult> InstallEntryAsync(OfflineEntry entry, Action<string> log, CancellationToken ct)
    {
        if (!File.Exists(entry.Path) && !Directory.Exists(entry.Path))
        {
            entry.Status = "跳过";
            entry.Note = "路径不存在";
            log($"[跳过] {entry.Name}：路径不存在（{entry.Path}）");
            return new InstallResult("跳过", "路径不存在");
        }

        entry.Status = "运行中";
        entry.Note = "";
        var (fileName, arguments, workDir) = BuildCommand(entry);
        if (string.IsNullOrWhiteSpace(fileName))
        {
            entry.Status = "跳过";
            entry.Note = "缺少 PowerShell，无法安装商店包";
            log($"[跳过] {entry.Name}：当前环境未找到 PowerShell 运行时，无法安装 {entry.Kind} 包；请携带 pwsh-min 或在完整系统中安装。");
            return new InstallResult("跳过", entry.Note);
        }
        log($"[开始] {entry.Name}（{entry.Kind}）");

        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = fileName,
                Arguments = arguments,
                WorkingDirectory = workDir,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.GetEncoding(936),
                StandardErrorEncoding = Encoding.GetEncoding(936),
            };

            using var proc = new Process { StartInfo = psi };
            var sbOut = new StringBuilder();
            var sbErr = new StringBuilder();
            proc.OutputDataReceived += (_, e) => { if (e.Data != null) sbOut.AppendLine(e.Data); };
            proc.ErrorDataReceived += (_, e) => { if (e.Data != null) sbErr.AppendLine(e.Data); };

            proc.Start();
            proc.BeginOutputReadLine();
            proc.BeginErrorReadLine();

            await proc.WaitForExitAsync(ct).ConfigureAwait(false);
            int code = proc.ExitCode;

            string tail = sbErr.ToString().Trim();
            if (string.IsNullOrWhiteSpace(tail)) tail = sbOut.ToString().Trim();
            if (tail.Length > 200) tail = tail[..200] + "…";

            if (code == 0 || code == 3010)
            {
                entry.Status = "成功";
                entry.Note = code == 3010 ? "成功（需重启）" : "";
                log($"[成功] {entry.Name}" + (code == 3010 ? "（安装完成，需重启）" : ""));
                return new InstallResult("成功", entry.Note);
            }

            entry.Status = "失败";
            entry.Note = $"退出码 {code}";
            log($"[失败] {entry.Name}：退出码 {code}" + (string.IsNullOrWhiteSpace(tail) ? "" : $"；{tail}"));
            return new InstallResult("失败", entry.Note);
        }
        catch (OperationCanceledException)
        {
            entry.Status = "已取消";
            log($"[取消] {entry.Name}");
            return new InstallResult("已取消", "");
        }
        catch (Exception ex)
        {
            entry.Status = "失败";
            entry.Note = ex.Message;
            log($"[失败] {entry.Name}：{ex.Message}");
            return new InstallResult("失败", ex.Message);
        }
    }
}
