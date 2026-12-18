using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using static Shiji.Ui;

namespace Shiji;

partial class Home
{
    const string StartupKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    static string LaunchPath => "\"" + System.Reflection.Assembly.GetExecutingAssembly().Location + "\"";
    static void Startup(bool on)
    {
        using var key = Registry.CurrentUser.CreateSubKey(StartupKey);
        if (on) key.SetValue("ShijiCalendar", LaunchPath); else key.DeleteValue("ShijiCalendar", false);
    }
    UIElement Preferences()
    {
        var list = Col(Txt("偏 好 设 置", 24, Ink, true).Space(0, 12));
        list.MaxWidth = 750;
        void Setting(string label, UIElement value)
        {
            list.Children.Add(Box(Docked(Txt(label, 15), (Dock.Right, value)), White, 13).Space(0, 3));
        }
        Button Switch(bool on, Action<bool> action) => Btn(on ? "已开启" : "已关闭", () => action(!on), on ? Green : Tint, on ? White : Green);
        var mode = OptionsBar(new[] { "跟随时间", "始终白天", "始终夜晚" }, i => Opt.LightMode == i,
            i => { Opt.LightMode = i; SaveOptions(); ApplyTheme(); }, out _);
        mode.Width = 302;
        Setting("昼夜模式", mode);
        list.Children.Add(Txt("跟随本机时间，06:00 切换白天，18:00 切换夜晚。夜间主题为「月照寒江」。", 13, Muted).Space(6, 5));
        int choice = Opt.Theme == 5 ? 4 : Opt.Theme >= 0 && Opt.Theme < 4 ? Opt.Theme : 0;
        var daytime = OptionsBar(new[] { "春", "夏", "秋", "冬", "自动" }, i => choice == i, i =>
        {
            choice = i;
            Opt.Theme = i == 4 ? 5 : i;
            SaveOptions(); ApplyTheme();
        }, out _);
        daytime.Width = 302;
        Setting("白天主题    ·    " + Seasons[choice], daytime);
        Setting("圆满动效    ·    当天首次全部完成时播放", Row(
            Btn("预览", () => Festival.Play(stage, Season, false)).Space(8),
            Switch(!Opt.QuietBloom, on => { Opt.QuietBloom = !on; SaveOptions(); Draw(); })));
        Setting("显示待办创建时间", Switch(!Opt.HideCreationTime, on =>
        {
            Opt.HideCreationTime = !on; SaveOptions(); Draw(); widget?.Draw();
        }));
        list.Children.Add(FullText("清单和小窗显示首次保存的时分。关闭只隐藏时间，提醒仍然有效。旧记录没有创建时间时留空。", 13, Muted).Space(6, 5));
        Setting("默认展开标签和截止日期", Switch(Opt.ExpandTaskDetails, on =>
        {
            Opt.ExpandTaskDetails = on; SaveOptions(); Draw();
        }));
        Setting("待办标签", Btn("管理标签", () => ManageTags(this), Tint));
        Setting("动态背景    ·    云雾流动与星光明灭", Switch(!Opt.StillBackground, on =>
        {
            Opt.StillBackground = !on; SaveOptions(); ApplyTheme();
        }));
        Setting("隐私模式    ·    隐藏心笺文字与图片    Ctrl + Shift + H", Switch(Opt.PrivateNotes, _ => TogglePrivacy()));
        Setting("页眉背景", Row(Btn("选择图片", () => SetCover(false), Tint), Btn("恢复默认", () => SetCover(true))));
        Setting("全局快速添加    Ctrl + Alt + N", Switch(Opt.Quick, on => { SetQuick(on); Draw(); }));
        Setting("启动口令（不加密文件）", Btn(File.Exists(lockPath) ? "关闭口令" : "设置口令", ChangeGate, Tint));
        Setting("悬停时加深小窗底色", Switch(Opt.Hover, on => { Opt.Hover = on; SaveOptions(); widget?.SetTint(); Draw(); }));
        Setting("显示桌面小窗", Switch(Opt.Widget, EnableWidget));
        void Apply() { if (Opt.Widget) EnableWidget(true); else { SaveOptions(); Draw(); } }
        Setting("小窗视图", Btn(Opt.Month ? "月历  ⇄  清单" : "清单  ⇄  月历", () => { Opt.Month = !Opt.Month; Apply(); }, Tint));
        void Pin(bool top) { Opt.Top = top; EnableWidget(true); }
        Setting("小窗位置", Row(
            Btn("固定到桌面", () => Pin(false), !Opt.Top ? Green : Clear, !Opt.Top ? White : Green),
            Btn("始终置顶", () => Pin(true), Opt.Top ? Green : Clear, Opt.Top ? White : Green)));
        list.Children.Add(Txt("固定后按 Win + D 查看。打开其他应用时，小窗会留在桌面。", 13, Muted).Space(6, 8));
        Setting("锁定小窗位置与尺寸", Switch(Opt.Locked, on => { Opt.Locked = on; Apply(); }));
        var alpha = new Slider { Minimum = 15, Maximum = 100, Value = Opt.Alpha * 100, Width = 200, VerticalAlignment = VerticalAlignment.Center };
        var percent = Txt(alpha.Value.ToString("0") + " %", 13, Green);
        alpha.ValueChanged += (_, _) => { Opt.Alpha = alpha.Value / 100; percent.Text = alpha.Value.ToString("0") + " %"; widget?.SetTint(); };
        alpha.PreviewMouseLeftButtonUp += (_, _) => SaveOptions();
        alpha.KeyUp += (_, _) => SaveOptions();
        Setting("小窗底色不透明度", Row(alpha, percent.Space(10)));
        using (var key = Registry.CurrentUser.OpenSubKey(StartupKey))
            Setting("登录 Windows 时启动", Switch((string)key?.GetValue("ShijiCalendar") == LaunchPath, on => { Startup(on); Draw(); }));
        list.Children.Add(Txt("本地数据", 19, Ink, true).Space(0, 15));
        Setting("数据目录", Btn("打开文件夹", () => Process.Start("explorer.exe", "\"" + Db.Data + "\""), Tint));
        list.Children.Add(Txt(Db.Data, 13, Muted).Space(5, 6));
        string retention = Opt.TrashDays == -1 ? "永久保留" : $"保留 {Opt.TrashDays} 天";
        Setting($"回收站    ·    {Db.TrashItems.Length} 项    ·    {retention}", Btn("管理回收站", Trash, Tint));
        Setting("备份与恢复", Row(Btn("导出完整备份", Export, Tint), Btn("从备份恢复", Import)));
        var help = Txt("每天首次运行自动备份数据库，保留最近 30 份。迁移或重装前请导出包含图片和设置的完整备份。", 13, Muted);
        help.TextWrapping = TextWrapping.Wrap;
        list.Children.Add(help.Space(6, 14));
        return Scroll(list);
    }
    void ManageTags(Window owner, Action<string, string> onChange = null)
    {
        var dialog = Dialog(owner, "管理标签", 540, 460);
        var rows = Col();
        var intro = Txt("重命名或删除会同步到所有待办和重复规则。待办与心笺都会保留。", 13, Muted);
        intro.TextWrapping = TextWrapping.Wrap;
        void Changed(string name, string replacement)
        {
            if (searchTag == name) searchTag = replacement;
            onChange?.Invoke(name, replacement);
            Render();
            Draw();
            widget?.Draw();
        }
        void Rename(string name)
        {
            var edit = Dialog(dialog, "重命名标签", 405, 265);
            var input = Input(name);
            var hint = Txt("所有使用此标签的待办会一起更新。", 13, Muted);
            var save = Btn("保存", () =>
            {
                string replacement = input.Text.Trim();
                if (name == replacement) { edit.Close(); return; }
                try { Db.RenameTag(name, replacement); }
                catch (ArgumentException ex) { hint.Text = ex.Message; input.Focus(); return; }
                edit.Close();
                Changed(name, replacement);
            }, Green, White);
            save.IsDefault = true;
            edit.Content = Col(Txt("标签名称", 16, Ink, true), input.Space(0, 10), hint, save.Space(0, 16)).Space(24, 20);
            edit.Loaded += (_, _) => { input.Focus(); input.SelectAll(); };
            edit.ShowDialog();
        }
        void Render()
        {
            rows.Children.Clear();
            if (Db.Tags.Count == 0)
                rows.Children.Add(Txt("还没有标签。编辑待办时可以直接输入新标签。", 14, Muted).Space(4, 20));
            var usage = Db.Items.Concat(Db.RemovedTasks).ToLookup(t => t.Tag);
            foreach (var pair in Db.Tags)
            {
                string name = pair.Key;
                int count = usage[name].Count();
                var dot = Box(null, ColorsByTag[pair.Value], 0, 7).Space(8);
                dot.Width = dot.Height = 14;
                var label = Txt(name, 15);
                label.ToolTip = name;
                var actions = Row(Btn("重命名", () => Rename(name)), Btn("删除", () =>
                {
                    if (!Ask(dialog, $"删除标签「{name}」？\n\n将从 {count} 项待办（含回收站）和相关重复规则中移除此标签。待办、心笺和图片都会保留。")) return;
                    Db.DeleteTag(name);
                    Changed(name, "");
                }, Clear, "#A05B48"));
                var line = Docked(label, (Dock.Left, dot), (Dock.Right, actions),
                    (Dock.Right, Txt(count == 0 ? "未使用" : $"{count} 项", 12, Muted).Space(6)));
                rows.Children.Add(Box(line, White, 8).Space(0, 3));
            }
        }
        Render();
        dialog.Content = Docked(Scroll(rows), (Dock.Top, intro.Space(0, 12)),
            (Dock.Bottom, Btn("完成", dialog.Close, Tint).Space(0, 8))).Space(18, 10);
        dialog.ShowDialog();
    }

    void Export()
    {
        var save = new SaveFileDialog { InitialDirectory = Db.Backups, Filter = "拾记完整备份|*.zip", FileName = "拾记-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".zip" };
        if (save.ShowDialog(this) != true) return;
        SaveOptions(); Db.Export(save.FileName);
        MessageBox.Show(this, "图文与设置已备份。", "拾记");
    }
    void Import()
    {
        var open = new OpenFileDialog { InitialDirectory = Db.Backups, Filter = "拾记备份|*.zip;*.db" };
        if (open.ShowDialog(this) != true || !Ask(this, "用备份替换当前记录？现有数据将保留在 backups 文件夹下。")) return;
        Db.Restore(open.FileName);
        detailShelf.Reset();
        widget?.Close(); widget = null;
        Opt = Options.Load(Db.Settings);
        Db.Populate(today); LoadCover(); SetQuick(Opt.Quick); ApplyTheme(); EnableWidget(Opt.Widget);
        MessageBox.Show(this, "恢复完成。", "拾记");
    }
    public void WidgetSettings() { Reveal(); Go(3); }
}
