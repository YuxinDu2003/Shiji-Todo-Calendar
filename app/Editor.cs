using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using static Shiji.Ui;

namespace Shiji;

partial class Home
{
    // Some clipboard DIBs have an unused (zero) alpha byte despite containing RGB data.
    static BitmapSource VisiblePixels(BitmapSource source)
    {
        if (source == null) throw new InvalidDataException("没有读到图片数据，请尝试从文件插入。");
        if (source.Format != PixelFormats.Bgra32 && source.Format != PixelFormats.Pbgra32) return source;
        int w = source.PixelWidth, h = source.PixelHeight;
        var pixels = new byte[checked(w * h * 4)];
        source.CopyPixels(pixels, w * 4, 0);
        bool rgb = false;
        for (int i = 0; i < pixels.Length; i += 4)
        {
            if (pixels[i + 3] != 0) return source;
            rgb |= (pixels[i] | pixels[i + 1] | pixels[i + 2]) != 0;
        }
        if (!rgb) throw new InvalidDataException("图片完全透明且没有可用颜色，请从原文件重新插入。");
        var fixedImage = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr32, null, pixels, w * 4);
        fixedImage.Freeze();
        return fixedImage;
    }

    static BitmapSource ReadImage(string path, int width = 0)
    {
        using var input = File.OpenRead(path);
        return Decode(input, width);
    }

    static BitmapSource Decode(Stream input, int width = 0)
    {
        var bitmap = new BitmapImage();
        bitmap.BeginInit();
        bitmap.CacheOption = BitmapCacheOption.OnLoad;
        bitmap.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
        bitmap.StreamSource = input;
        bitmap.EndInit();
        bitmap.Freeze();
        var src = VisiblePixels(bitmap);
        if (width == 0 || src.PixelWidth <= width) return src;
        double scale = (double)width / src.PixelWidth;
        var resized = new TransformedBitmap(src, new ScaleTransform(scale, scale));
        // Detach thumbnails from the full-size decoder before retaining them in the timeline.
        var copy = new WriteableBitmap(resized);
        copy.Freeze();
        return copy;
    }

    FrameworkElement Photo(Window owner, string key, bool editing, int width = 0, Action resized = null)
    {
        try
        {
            var src = ReadImage(Db.Picture(key), editing ? 640 : 940);
            double ratio = Math.Min(1, Math.Min((editing ? 320d : 470d) / src.PixelWidth,
                (editing ? 210d : 330d) / src.PixelHeight));
            var image = new Image
            {
                Source = src,
                Width = Math.Max(1, src.PixelWidth * ratio),
                Height = Math.Max(1, src.PixelHeight * ratio),
                Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Left,
                Cursor = Cursors.Hand,
                ToolTip = editing ? "点击查看大图，光标放在图片后按退格删除" : "点击查看大图"
            };
            void Resize(int pixels)
            {
                image.Width = pixels;
                image.Height = pixels * (double)src.PixelHeight / src.PixelWidth;
                image.Tag = pixels;
            }
            if (width > 0) Resize(width);
            if (editing)
            {
                var menu = new ContextMenu();
                foreach (int pixels in new[] { 120, 220, 320, 440, 520 })
                {
                    var option = new MenuItem { Header = pixels + " 像素" };
                    option.Click += (_, _) => { Resize(pixels); resized?.Invoke(); };
                    menu.Items.Add(option);
                }
                image.ContextMenu = menu;
            }
            image.MouseLeftButtonUp += (_, e) => { e.Handled = true; ViewImage(owner, key); };
            var frame = Box(image, "#DEE6E1", 4, 6).Space(2, 6);
            frame.HorizontalAlignment = HorizontalAlignment.Left;
            frame.Tag = key;
            return frame;
        }
        catch (Exception ex)
        {
            var missing = Txt("图片无法显示 · " + ex.Message, 13, "#8B5037");
            missing.TextWrapping = TextWrapping.Wrap;
            missing.Tag = key;
            missing.ToolTip = Db.Picture(key);
            return missing;
        }
    }

    static Memo Snapshot(FlowDocument doc)
    {
        var body = new StringBuilder();
        var styles = new List<string>();
        var images = new List<string>();
        var positions = new List<int>();
        bool first = true;
        for (var p = doc.ContentStart; p != null; p = p.GetNextContextPosition(LogicalDirection.Forward))
        {
            var kind = p.GetPointerContext(LogicalDirection.Forward);
            if (kind == TextPointerContext.Text)
            {
                string chunk = p.GetTextInRun(LogicalDirection.Forward);
                var run = p.Parent as Run;
                if (run != null)
                {
                    int flags = (run.FontWeight == FontWeights.Bold ? 1 : 0) | (Equals(run.Background, Highlight) ? 2 : 0);
                    int size = (int)run.FontSize;
                    if (flags != 0 || size != 16) styles.Add($"{body.Length},{chunk.Length},{size},{flags}");
                }
                body.Append(chunk);
            }
            if (kind != TextPointerContext.ElementStart) continue;
            switch (p.GetAdjacentElement(LogicalDirection.Forward))
            {
                case Paragraph _:
                    if (!first) body.Append('\n');
                    first = false;
                    break;
                case LineBreak _: body.Append('\n'); break;
                case InlineUIContainer image:
                    if (!(image.Child is FrameworkElement element && element.Tag is string name))
                        throw new InvalidDataException("有图片无法保存，请删除后用插图按钮重新添加。");
                    if (element is Border frame && frame.Child is Image img && img.Tag is int width) styles.Add($"{images.Count},-1,{width},0");
                    images.Add(name);
                    positions.Add(body.Length);
                    break;
            }
        }
        return new Memo { Style = string.Join(";", styles), Body = body.ToString(), Images = images.ToArray(), Positions = positions.ToArray() };
    }

    void Compose(Window owner, Todo task, Memo n, DateTime? day = null)
    {
        var w = Dialog(owner, n == null ? "写心笺" : "编辑心笺", 720, 645);
        string key = Store.DraftKey(task?.Id ?? 0, day, n?.Id ?? 0);
        Memo existing = Db.ReadDraft(key);
        Memo initial = existing ?? n;
        var para = new Paragraph { Margin = new Thickness(0) };
        var doc = new FlowDocument(para) { PagePadding = new Thickness(14), FontSize = 16, FontFamily = Sans, Foreground = B(Ink) };
        bool dirty = false;
        if (initial != null)
        {
            var formatting = new Formatting(initial.Style);
            int offset = 0, photo = 0;
            foreach (var part in initial.Parts())
            {
                var lines = part.text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
                for (int i = 0; i < lines.Length; i++)
                {
                    if (i > 0) { para = new Paragraph { Margin = new Thickness(0) }; doc.Blocks.Add(para); }
                    if (i > 0) offset++;
                    foreach (var run in formatting.Text(lines[i], offset)) para.Inlines.Add(run);
                    offset += lines[i].Length;
                }
                if (part.image != null) para.Inlines.Add(new InlineUIContainer(Photo(w, part.image, true, formatting.Width(photo++), () => dirty = true)));
            }
        }
        var input = new RichTextBox(doc)
        {
            Background = B("#F4F6F0"),
            Foreground = B(Ink), CaretBrush = B(Ink),
            BorderBrush = B(Line),
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            IsDocumentEnabled = true,
            AllowDrop = false,
            AcceptsReturn = true,
            IsUndoEnabled = true
        };
        var status = Txt(existing == null ? "Ctrl + V 粘贴" : "已恢复草稿", 12, Muted);
        var autosave = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };

        bool discard = false;
        void Flush()
        {
            if (!dirty) return;
            var draft = Snapshot(doc);
            Db.Draft(key, draft);
            dirty = false;
            status.Text = "草稿已保存  " + DateTime.Now.ToString("HH:mm");
        }
        input.TextChanged += (_, _) => { dirty = true; status.Text = "正在编辑…"; };
        autosave.Tick += (_, _) =>
        {
            try { Flush(); }
            catch (Exception ex) { status.Text = "草稿保存失败"; status.ToolTip = ex.Message; }
        };
        autosave.Start();
        var created = new List<string>();
        Memo saved = null;
        void Insert(BitmapSource source)
        {
            string key = Guid.NewGuid().ToString("N") + ".png";
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(VisiblePixels(source)));
            created.Add(key);
            using (var stream = File.Create(Db.Picture(key))) encoder.Save(stream);
            var child = Photo(w, key, true, 0, () => dirty = true);
            if (child is TextBlock err) throw new IOException(err.Text);
            input.BeginChange();
            try
            {
                input.Selection.Text = "";
                var container = new InlineUIContainer(child, input.CaretPosition);
                input.CaretPosition = container.ElementEnd.GetInsertionPosition(LogicalDirection.Forward);
            }
            finally { input.EndChange(); }
            input.Focus();
        }
        void Choose()
        {
            var open = new OpenFileDialog { Filter = "图片|*.jpg;*.jpeg;*.png;*.bmp;*.gif;*.tif;*.tiff", Multiselect = true };
            if (open.ShowDialog(w) == true) foreach (string path in open.FileNames) Insert(ReadImage(path));
        }
        void Paste(IDataObject data)
        {
            if (data == null) return;
            if (data.GetData(DataFormats.FileDrop) is string[] files)
            {
                foreach (string path in files) Insert(ReadImage(path));
                return;
            }
            if (data.GetData("PNG") is Stream png)
            {
                if (png.CanSeek) png.Position = 0;
                Insert(Decode(png));
            }
            else if (data.GetDataPresent(DataFormats.Bitmap)) Insert(Clipboard.GetImage());
            else if (data.GetData(DataFormats.UnicodeText) is string text) input.Selection.Text = text;
        }
        DataObject.AddPastingHandler(input, (_, e) => { e.CancelCommand(); Paste(e.DataObject); });
        void Save()
        {
            var value = Snapshot(doc);
            if (string.IsNullOrWhiteSpace(value.Body) && value.Images.Length == 0) { input.Focus(); return; }
            Db.SaveNote(n?.Id ?? 0, task?.Id ?? 0, value.Body, value.Images, value.Positions, day, value.Style);
            saved = value;
            w.Close();
            ReturnToNotes(owner, task, day);
        }
        w.PreviewKeyDown += (_, e) =>
        {
            if (Opt.PrivateNotes || Keyboard.Modifiers != ModifierKeys.Control) return;
            if (e.Key == Key.V) { e.Handled = true; Paste(Clipboard.GetDataObject()); }
            if (e.Key == Key.Enter) { e.Handled = true; Save(); }
        };
        w.Closing += (_, e) =>
        {
            if (saved != null || discard) return;
            try { Flush(); }
            catch (Exception ex) { e.Cancel = true; Error(ex); }
        };
        w.Closed += (_, _) =>
        {
            autosave.Stop();
            var keep = saved ?? (discard ? null : Db.ReadDraft(key));
            foreach (var f in created.Where(f => keep == null || !keep.Images.Contains(f))) File.Delete(Db.Picture(f));
        };
        var abandon = Btn("放弃草稿", () =>
        {
            if (!Ask(w, "丢弃这次编辑的草稿？已发表的心笺会保留。")) return;
            Db.Draft(key, null); discard = true; w.Close();
        }, Clear, Muted, 12);
        var tools = Docked(status, (Dock.Right, abandon),
            (Dock.Left, Btn("＋ 插入图片", Choose, Tint).Space(6)), (Dock.Right, Btn("记下此刻", Save, Green, White)));
        w.Content = Docked(input, (Dock.Top, Col(Txt(task?.Title ?? (day.Value.ToString("yyyy 年 M 月 d 日") + "  ·  当日心笺"), 18, Green, true).Space(0, 10), FormatBar(input).Space(0, 6))), (Dock.Bottom, tools.Space(0, 10))).Space(20, 14);
        w.Loaded += (_, _) => { input.Focus(); input.CaretPosition = doc.ContentEnd.GetInsertionPosition(LogicalDirection.Backward); };
        ProtectedDialog(w);
    }
}
