using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using static Shiji.Ui;

namespace Shiji;

partial class Home
{
    // A local launch gate only. Keep it separate from portable journal backups.
    static readonly string lockPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "startup.lock");
    static byte[] Derive(string text, byte[] salt)
    {
        using var kdf = new Rfc2898DeriveBytes(text, salt, 210000, HashAlgorithmName.SHA256);
        return kdf.GetBytes(32);
    }
    static PasswordBox Secret(int padding) => new()
    {
        Padding = new Thickness(padding), Background = B("#FCFDFB"),
        Foreground = B(Ink), CaretBrush = B(Ink), BorderBrush = B(Line)
    };
    static bool CheckGate(Window parent = null)
    {
        if (!File.Exists(lockPath)) return true;
        var stored = File.ReadAllLines(lockPath);
        var salt = Convert.FromBase64String(stored[0]);
        var expected = Convert.FromBase64String(stored[1]);
        var w = Dialog(parent, "拾记 · 启动口令", 435, 265);
        if (parent == null) { w.WindowStartupLocation = WindowStartupLocation.CenterScreen; w.ShowInTaskbar = true; }
        var field = Secret(10);
        var hint = Txt("输入启动口令", 16, Green);
        var open = Btn("确定", () =>
        {
            var hash = Derive(field.Password, salt);
            int diff = hash.Length ^ expected.Length;
            for (int i = 0; i < Math.Min(hash.Length, expected.Length); i++) diff |= hash[i] ^ expected[i];
            if (diff == 0) w.DialogResult = true;
            else { hint.Text = "口令不匹配"; field.Clear(); field.Focus(); }
        }, Green, White);
        open.IsDefault = true;
        w.Content = Col(hint, field.Space(0, 16), open).Space(25, 28);
        w.Loaded += (_, _) => field.Focus();
        return w.ShowDialog() == true;
    }
    void ChangeGate()
    {
        if (File.Exists(lockPath))
        {
            if (CheckGate(this) && Ask(this, "关闭启动口令？")) File.Delete(lockPath);
        }
        else
        {
            var w = Dialog(this, "设置启动口令", 480, 340);
            var pass = Secret(8);
            var again = Secret(8);
            var save = Btn("启用", () =>
            {
                if (pass.Password.Length < 6 || pass.Password != again.Password)
                { MessageBox.Show(w, "请两次输入相同口令，至少 6 个字符。"); return; }
                var salt = new byte[16];
                using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(salt);
                File.WriteAllLines(lockPath + ".tmp", new[] { Convert.ToBase64String(salt), Convert.ToBase64String(Derive(pass.Password, salt)) });
                File.Move(lockPath + ".tmp", lockPath);
                w.Close();
            }, Green, White);
            w.Content = Col(Txt("仅启动时询问，记录、图片和备份未加密。", 14, Muted),
                Txt("口令", 14).Space(0, 8), pass, Txt("再次输入", 14).Space(0, 8), again, save.Space(0, 16)).Space(24, 20);
            w.ShowDialog();
        }
        Draw();
    }

    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint key);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr hwnd, int id);
    const int QuickKey = 0x534a;
    IntPtr handle;
    bool registered;
    void SetupKey()
    {
        handle = new WindowInteropHelper(this).Handle;
        HwndSource.FromHwnd(handle).AddHook(QuickMessage);
        if (Opt.Quick) SetQuick(true);
    }
    IntPtr QuickMessage(IntPtr hwnd, int msg, IntPtr id, IntPtr args, ref bool handled)
    {
        if (msg == 0x312 && id.ToInt32() == QuickKey)
        {
            handled = true;
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (IsEnabled && !System.Windows.Interop.ComponentDispatcher.IsThreadModal) EditTask(null, DateTime.Today, true);
            }));
        }
        return IntPtr.Zero;
    }
    void SetQuick(bool enable)
    {
        if (enable != registered)
        {
            if (!enable) UnregisterHotKey(handle, QuickKey);
            else if (!RegisterHotKey(handle, QuickKey, 0x4003, 0x4e))
            {
                MessageBox.Show(this, "Ctrl + Alt + N 不可用，可能已被其他软件占用。", "拾记");
                enable = false;
            }
        }
        Opt.Quick = registered = enable;
        SaveOptions();
    }
    void LoadCover()
    {
        art = Landscape();
        if (File.Exists(Db.Cover))
        {
            try { art = ReadImage(Db.Cover, 1900); } catch (Exception e) { Error(e); }
        }
    }
    void SetCover(bool reset)
    {
        if (reset) { if (File.Exists(Db.Cover)) File.Delete(Db.Cover); }
        else
        {
            var open = new OpenFileDialog { Filter = "背景图片|*.jpg;*.jpeg;*.png;*.bmp" };
            if (open.ShowDialog(this) != true) return;
            var jpg = new JpegBitmapEncoder { QualityLevel = 88 };
            jpg.Frames.Add(BitmapFrame.Create(ReadImage(open.FileName, 1900)));
            using (var stream = File.Create(Db.Cover + ".tmp")) jpg.Save(stream);
            if (File.Exists(Db.Cover)) File.Replace(Db.Cover + ".tmp", Db.Cover, null);
            else File.Move(Db.Cover + ".tmp", Db.Cover);
        }
        LoadCover(); ApplyTheme();
    }
}
