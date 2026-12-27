using Avalonia.Controls;
using OfflineAppInstaller.Core;

namespace OfflineAppInstaller.Views;

/// <summary>条目编辑弹窗：修改显示名称与静默参数；路径与类型只读展示。</summary>
public partial class EntryEditorDialog : Window
{
    /// <summary>正在编辑的条目（确定后写回名称与参数）。</summary>
    public OfflineEntry? Entry { get; set; }

    public EntryEditorDialog()
    {
        InitializeComponent();
        btnOk.Click += (_, _) =>
        {
            if (Entry != null)
            {
                Entry.Name = txtName.Text?.Trim() == "" ? Entry.Name : (txtName.Text ?? Entry.Name);
                Entry.Args = txtArgs.Text ?? "";
                Close(Entry);
            }
            else Close(null);
        };
        btnCancel.Click += (_, _) => Close(null);
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        if (Entry == null) return;
        txtName.Text = Entry.Name;
        txtPath.Text = Entry.Path;
        txtKind.Text = Entry.Kind;
        txtArgs.Text = Entry.Args;
    }
}
