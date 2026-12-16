using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using static Shiji.Ui;

namespace Shiji;

partial class Home
{
    Button undo, privacy;
    readonly List<Action> curtains = new();

    internal void SetupUndoButton(Button button)
    {
        button.IsEnabled = Db.UndoName != null;
        button.Opacity = button.IsEnabled ? 1 : .5;
        button.ToolTip = button.IsEnabled ? $"撤销{Db.UndoName}    Ctrl+Z" : "本次运行中暂无可撤销的操作";
        ToolTipService.SetShowOnDisabled(button, true);
    }

    void UpdateActions()
    {
        SetupUndoButton(undo);
        privacy.Content = Opt.PrivateNotes ? "显示心笺" : "隐藏心笺";
        privacy.ToolTip = Opt.PrivateNotes ? "退出隐私模式，显示所有心笺图文    Ctrl+Shift+H" :
            "临时遮住心笺正文和图片，待办仍可见    Ctrl+Shift+H";
    }

    static void Feedback(Grid host, string text)
    {
        if (host == null || !host.IsVisible) return;
        var old = host.Children.OfType<Border>().FirstOrDefault(x => x.Name == "ActionFeedback");
        if (old != null) host.Children.Remove(old);
        var card = Box(Txt(text, 13, White), Green, 0, 9);
        card.Name = "ActionFeedback";
        card.Padding = new Thickness(13, 5, 13, 5);
        card.IsHitTestVisible = false;
        card.HorizontalAlignment = HorizontalAlignment.Center;
        card.VerticalAlignment = VerticalAlignment.Top;
        card.Margin = new Thickness(0, host.ActualHeight > 440 ? 86 : 36, 0, 0);
        Panel.SetZIndex(card, 120);
        host.Children.Add(card);
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.6) };
        timer.Tick += (_, _) => { timer.Stop(); host.Children.Remove(card); };
        timer.Start();
    }

    internal void UndoLast()
    {
        if (dragging != null) return;
        string name = Db.UndoName, key = Db.UndoKey;
        if (name == "新建待办")
        {
            var task = Db.Items.FirstOrDefault(t => "t" + t.Id == key);
            if (task != null && (task.Notes.Count > 0 || task.Seconds > 0 || Db.ReadDraft(Store.DraftKey(task.Id, null, 0)) != null)
                && !Ask(IsVisible ? this : (Window)widget, "这项新待办已经有记录。撤销新建会将它和关联记录一起移入回收站，继续吗？")) return;
        }
        string message = "暂无可撤销的操作";
        if (Db.Undo())
        {
            if (name == "编辑待办" && page == 0 && Db.Items.FirstOrDefault(t => "t" + t.Id == key) is Todo restored)
                selected = restored.Day;
            Draw(); widget?.Draw();
            message = name == "新建待办" ? "已撤销新建，待办已移入回收站" : "已撤销" + name;
        }
        Feedback(stage, message);
        Feedback(widget?.Stage, message);
    }

    // Replacing a clicked row can leave the active window with no WPF keyboard
    // target. Only handle messages for that window, never a dialog or another app.
    void UnfocusedKey(ref MSG msg, ref bool handled)
    {
        if (handled || msg.message != 0x100 || dragging != null || ComponentDispatcher.IsThreadModal) return;
        var key = KeyInterop.KeyFromVirtualKey(msg.wParam.ToInt32());
        bool hide = key == Key.H && Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift);
        if (!hide && (key != Key.Z || Keyboard.Modifiers != ModifierKeys.Control)) return;
        var window = HwndSource.FromHwnd(msg.hwnd)?.RootVisual as Window;
        if (window == null || (window != this && window != widget) ||
            !window.IsActive || !window.IsEnabled || window.IsKeyboardFocusWithin) return;
        handled = true;
        if ((msg.lParam.ToInt64() & (1L << 30)) != 0) return;
        if (hide) TogglePrivacy(); else UndoLast();
    }

    internal void QuickKeys(object sender, KeyEventArgs e)
    {
        if (dragging != null) return;
        if (Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift) && e.Key == Key.H)
        {
            e.Handled = true;
            if (!e.IsRepeat) TogglePrivacy();
        }
        else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.Z &&
            (sender == this || sender == widget) && !(Keyboard.FocusedElement is TextBoxBase))
        {
            e.Handled = true;
            if (!e.IsRepeat) UndoLast();
        }
    }

    internal void TogglePrivacy()
    {
        Opt.PrivateNotes = !Opt.PrivateNotes;
        if (Opt.PrivateNotes)
        {
            keyword = "";
            // Never fade out a page or a captured theme frame containing private text.
            if (stage.Tag is Border old) { stage.Children.Remove(old); old.Background = null; stage.Tag = null; }
        }
        foreach (var curtain in curtains.ToArray()) curtain();
        Draw(); widget?.Draw();
        Feedback(stage, Opt.PrivateNotes ? "心笺图文已隐藏，待办仍可见    ·    Ctrl+Shift+H 恢复" : "已恢复显示心笺");
        SaveOptions();
    }

    Border PrivacyCover()
    {
        var show = Btn("显示心笺", TogglePrivacy, Green, White);
        show.HorizontalAlignment = HorizontalAlignment.Center;
        var message = FullText("已隐藏心笺文字和图片，待办仍可见。按 Ctrl+Shift+H 也能恢复显示。", 13, Muted);
        message.TextAlignment = TextAlignment.Center;
        var heading = Txt("隐私模式已开启", 17, Ink, true);
        heading.HorizontalAlignment = HorizontalAlignment.Center;
        var body = Col(heading, message.Space(4, 12), show);
        body.MaxWidth = 340;
        body.VerticalAlignment = VerticalAlignment.Center;
        var card = Box(body, Jade, 16);
        card.Focusable = true;
        return card;
    }

    // Retain unsaved text and caret positions behind a non-interactive cover.
    void ProtectedDialog(Window dialog, Action undoNote = null, Border section = null)
    {
        var body = (FrameworkElement)(section == null ? dialog.Content : section.Child);
        if (section == null) dialog.Content = null;
        else section.Child = null;
        var cover = PrivacyCover();
        var host = new Grid();
        host.Children.Add(body); host.Children.Add(cover);
        if (section == null) dialog.Content = host;
        else section.Child = host;
        void Paint()
        {
            body.Visibility = Opt.PrivateNotes ? Visibility.Collapsed : Visibility.Visible;
            cover.Visibility = Opt.PrivateNotes ? Visibility.Visible : Visibility.Collapsed;
            if (Opt.PrivateNotes) cover.Focus();
        }
        if (undoNote != null)
            dialog.PreviewKeyDown += (_, e) =>
            {
                if (e.Key != Key.Z || Keyboard.Modifiers != ModifierKeys.Control || Db.UndoName != "删除心笺") return;
                e.Handled = true;
                if (!e.IsRepeat && !Opt.PrivateNotes) undoNote();
            };
        curtains.Add(Paint);
        Paint();
        try { dialog.ShowDialog(); }
        finally { curtains.Remove(Paint); }
    }

    void CarryDialog(Todo[] overdue, bool small)
    {
        var owner = small ? (Window)widget : this;
        var w = Dialog(owner, "顺延未完成待办", 510, 540);
        var rows = Col();
        var count = Txt("", 14, Green);
        var choices = new Dictionary<long, CheckBox>();
        var now = DateTime.Today;
        var status = FullText("仅移动选中的待办，保留心笺和提醒时间。同一组重复待办在目标日只保留一项，其余留在原日。", 13, Muted);
        void Update() => count.Text = $"已选 {choices.Values.Count(c => c.IsChecked == true)} 项";
        foreach (var task in overdue)
        {
            var title = FullText(task.Title);
            var check = new CheckBox
            {
                IsChecked = task.Day == now.AddDays(-1),
                Content = Docked(title, (Dock.Left, Txt(task.Day.ToString("MM.dd"), 13, Muted).Space(7))),
                HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Center
            };
            check.Click += (_, _) => Update();
            choices.Add(task.Id, check);
            rows.Children.Add(Box(check, Jade, 10).Space(0, 3));
        }
        void Select(bool all)
        {
            foreach (var choice in choices.Values) choice.IsChecked = all;
            Update();
        }
        void MoveTo(DateTime day)
        {
            var ids = choices.Where(pair => pair.Value.IsChecked == true).Select(pair => pair.Key).ToArray();
            if (ids.Length == 0) { status.Text = "请先勾选要顺延的待办。"; return; }
            if (now != DateTime.Today) { status.Text = "日期已变化，请重新打开顺延。"; return; }
            int moved = Db.Carry(ids, now, day);
            if (moved > 0) { w.Close(); RefreshData(); }
            if (moved != ids.Length)
                MessageBox.Show(moved == 0 ? w : owner, $"已顺延 {moved} 项。另有 {ids.Length - moved} 项因重复或已不符合条件留在原日。", "拾记");
        }
        Update();
        var head = Docked(count, (Dock.Right, Row(Btn("全选", () => Select(true)), Btn("清空", () => Select(false)))));
        var buttons = new UniformGrid { Rows = 1 };
        buttons.Children.Add(Btn("移到今天", () => MoveTo(now), Green, White).Space(3));
        buttons.Children.Add(Btn("移到明天", () => MoveTo(now.AddDays(1)), Tint).Space(3));
        w.Content = Docked(Scroll(rows), (Dock.Top, head), (Dock.Bottom, Col(status.Space(3, 12), buttons))).Space(20, 16);
        w.ShowDialog();
    }
}
