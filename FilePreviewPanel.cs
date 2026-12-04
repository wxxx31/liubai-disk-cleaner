using System;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace DiskCleaner
{
    internal sealed class FilePreviewPanel : Panel
    {
        private static readonly Color Surface = Color.FromArgb(248, 250, 252);
        private static readonly int[] NormalHeights = { 31, -1, 25, 18, 36, 18, 46, 24, 31, 37 };
        private static readonly int[] CompactHeights = { 26, -1, 20, 17, 24, 17, 25, 20, 19, 35 };
        private readonly TextBox fileName = ReadOnlyText("完整文件名", true);
        private readonly TextBox fullPath = ReadOnlyText("完整路径", true);
        private readonly Label caption = MainWindow.LabelText("", MainWindow.Muted);
        private readonly Label metadata = MainWindow.LabelText("", MainWindow.Muted);
        private readonly Label reason = MainWindow.LabelText("", MainWindow.Muted);
        private readonly Label canvasMessage = MainWindow.LabelText("", MainWindow.Muted);
        private readonly PictureBox picture = new PictureBox { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom, TabStop = false };
        private readonly Timer debounce = new Timer { Interval = 115 };
        private readonly ToolTip details = new ToolTip();
        private readonly Button copyPath = MainWindow.Btn("复制路径", 92, false);
        private readonly TableLayoutPanel layout;
        private Candidate current;
        private bool mediaActive;
        private int revision;
        private Task<Bitmap> inFlight;

        public FilePreviewPanel(Button openLocation)
        {
            Dock = DockStyle.Fill;
            AccessibleName = "文件预览";
            BackColor = Surface;
            Padding = new Padding(12, 6, 12, 7);
            layout = MainWindow.Stack(1, NormalHeights.Length);
            foreach (int height in NormalHeights)
                layout.RowStyles.Add(height < 0 ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.Absolute, height));
            Controls.Add(layout);

            var title = MainWindow.LabelText("文件预览", MainWindow.Ink);
            title.Font = MainWindow.PreviewTitleFont;
            layout.Controls.Add(title, 0, 0);
            var canvas = new Panel { BackColor = Color.FromArgb(238, 242, 247), Dock = DockStyle.Fill, Margin = Padding.Empty,
                MinimumSize = new Size(0, 26) };
            canvas.Controls.Add(picture);
            LayoutText(canvasMessage, ContentAlignment.MiddleCenter);
            canvasMessage.Padding = new Padding(8, 0, 8, 0);
            canvas.Controls.Add(canvasMessage);
            canvasMessage.BringToFront();
            layout.Controls.Add(canvas, 0, 1);

            LayoutText(caption, ContentAlignment.MiddleLeft);
            layout.Controls.Add(caption, 0, 2);
            layout.Controls.Add(MainWindow.LabelText("文件名", MainWindow.Ink), 0, 3);
            layout.Controls.Add(fileName, 0, 4);
            layout.Controls.Add(MainWindow.LabelText("完整路径", MainWindow.Ink), 0, 5);
            layout.Controls.Add(fullPath, 0, 6);
            LayoutText(metadata, ContentAlignment.MiddleLeft);
            LayoutText(reason, ContentAlignment.TopLeft);
            layout.Controls.Add(metadata, 0, 7);
            layout.Controls.Add(reason, 0, 8);
            var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, Margin = Padding.Empty, WrapContents = false };
            actions.Controls.Add(openLocation);
            copyPath.Enabled = false;
            copyPath.Click += delegate { CopyCurrentPath(); };
            details.SetToolTip(copyPath, "把完整路径复制到剪贴板，方便核对或记录。");
            actions.Controls.Add(copyPath);
            layout.Controls.Add(actions, 0, 9);
            debounce.Tick += LoadThumbnail;
            ShowFile(null, true);
        }

        private void CopyCurrentPath()
        {
            if (current == null) return;
            try
            {
                Clipboard.SetText(current.Path);
                caption.Text = "已复制完整路径";
            }
            catch (Exception error)
            {
                MessageBox.Show(this, "复制路径失败。\r\n" + error.Message, AppInfo.FullName, MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            }
        }

        public void SetCompact(bool compact, float scale)
        {
            int[] heights = compact ? CompactHeights : NormalHeights;
            layout.SuspendLayout();
            for (int i = 0; i < heights.Length; i++)
                if (heights[i] > 0) layout.RowStyles[i].Height = heights[i] * scale;
            layout.ResumeLayout(true);
        }

        private static void LayoutText(Label label, ContentAlignment alignment)
        {
            label.AutoSize = false;
            label.Dock = DockStyle.Fill;
            label.TextAlign = alignment;
            label.AutoEllipsis = true;
        }

        private static TextBox ReadOnlyText(string name, bool wrap)
        {
            var box = new TextBox { AccessibleName = name, BorderStyle = BorderStyle.FixedSingle, BackColor = Color.White,
                ForeColor = MainWindow.Ink, Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 4), ReadOnly = true,
                Multiline = wrap, WordWrap = wrap, ScrollBars = wrap ? ScrollBars.Vertical : ScrollBars.None };
            box.KeyDown += delegate(object sender, KeyEventArgs args)
            {
                if (!args.Control || args.KeyCode != Keys.A) return;
                box.SelectAll();
                args.SuppressKeyPress = true;
            };
            return box;
        }

        public void ShowFile(Candidate item, bool allowMedia)
        {
            if (Object.ReferenceEquals(current, item) && mediaActive == allowMedia) return;
            current = item;
            mediaActive = allowMedia;
            revision++;
            debounce.Stop();
            ReplaceImage(null);
            fileName.Text = item == null ? "" : Path.GetFileName(item.Path);
            fullPath.Text = item == null ? "" : item.Path;
            reason.Text = item == null ? "" : item.Reason;
            int age = item == null ? 0 : Math.Max(0, (int)(DateTime.UtcNow - item.ModifiedUtc).TotalDays);
            string ageText = age == 0 ? "今天" : age == 1 ? "1 天前" : age + " 天前";
            metadata.Text = item == null ? "" : String.Format("{0}   ·   {1}   ·   {2:yyyy-MM-dd}（{3}）",
                item.Category, MainWindow.SizeText(item.Bytes), item.ModifiedUtc.ToLocalTime(), ageText);
            details.SetToolTip(fileName, fileName.Text);
            details.SetToolTip(fullPath, fullPath.Text);
            details.SetToolTip(reason, reason.Text);
            details.SetToolTip(metadata, metadata.Text);
            copyPath.Enabled = item != null;
            caption.Text = "";
            if (item == null) { canvasMessage.Text = "单击列表中的文件查看预览"; return; }
            if (!CanPreview(item)) { canvasMessage.Text = "此文件显示名称和路径"; return; }
            bool document = DocumentPreview.IsDocument(item.Path);
            caption.Text = document ? (DocumentPreview.IsPdf(item.Path) ? "PDF 首页" : "Word 首页") :
                MediaPreview.IsVideo(item.Path) ? "视频封面" : "图片预览";
            canvasMessage.Text = allowMedia ? (document ? "正在生成首页预览…" : "正在读取预览…") : "操作完成后显示预览";
            if (allowMedia) debounce.Start();
        }

        public Task PendingRead { get { return (Task)inFlight ?? Task.FromResult(0); } }

        private static bool CanPreview(Candidate item)
        {
            return item != null && MediaPreview.IsMedia(item.Path, IsWeChatImage(item));
        }

        private static bool IsWeChatImage(Candidate item)
        {
            return item.Category == "微信图片" || item.Category == "微信表情";
        }

        private async void LoadThumbnail(object sender, EventArgs args)
        {
            debounce.Stop();
            Candidate item = current;
            if (inFlight != null || !mediaActive || !CanPreview(item)) return;
            int request = revision;
            Bitmap result = null;
            try
            {
                inFlight = MainWindow.RunSta(() => MediaPreview.Load(item.Path, IsWeChatImage(item)));
                result = await inFlight;
            }
            catch (Exception) { }
            finally { inFlight = null; }

            if (IsDisposed || Disposing || request != revision)
            {
                if (result != null) result.Dispose();
                if (!IsDisposed && !Disposing && mediaActive && CanPreview(current)) debounce.Start();
                return;
            }

            ReplaceImage(result);
            if (result == null)
                canvasMessage.Text = "无法生成预览，可通过“打开所在位置”查看";
            else
            {
                string kind = DocumentPreview.IsPdf(item.Path) ? "PDF 首页" :
                    DocumentPreview.IsWord(item.Path) ? "Word 首页" :
                    MediaPreview.IsVideo(item.Path) ? "视频封面" : "图片预览";
                Size? original = result.Tag as Size?;
                Size shown = original.HasValue ? original.Value : result.Size;
                caption.Text = String.Format("{0} · {1} × {2}", kind, shown.Width, shown.Height);
            }
        }

        private void ReplaceImage(Bitmap next)
        {
            Image previous = picture.Image;
            picture.Image = next;
            picture.Visible = next != null;
            canvasMessage.Visible = next == null;
            if (previous != null) previous.Dispose();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                debounce.Dispose();
                details.Dispose();
                Image image = picture.Image;
                picture.Image = null;
                if (image != null) image.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
