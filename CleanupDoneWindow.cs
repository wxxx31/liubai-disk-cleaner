using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;
using System.Linq;

namespace DiskCleaner
{
    internal sealed class CleanupDoneWindow : Form
    {
        private readonly IList<Candidate> moved;
        private readonly DateTime startedUtc;
        private readonly DateTime endedUtc;
        private readonly Button undo;
        private readonly Label undoState;

        public CleanupDoneWindow(IList<Candidate> moved, long bytes, DateTime startedUtc, DateTime endedUtc)
        {
            this.moved = moved;
            this.startedUtc = startedUtc;
            this.endedUtc = endedUtc;
            Text = "清理完成";
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            AutoScaleDimensions = new SizeF(96f, 96f);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(470, 332);
            BackColor = Color.White;
            Font = new Font("Microsoft YaHei UI", 9.5f);

            var title = MainWindow.LabelText(String.Format("已移入回收站 {0:N0} 个文件", moved.Count), MainWindow.Ink);
            title.Font = new Font("Microsoft YaHei UI", 18f, FontStyle.Bold);
            title.Location = new Point(20, 18);
            var amount = MainWindow.LabelText("共 " + MainWindow.SizeText(bytes) + " · 清空回收站后释放空间", MainWindow.Muted);
            amount.Location = new Point(22, 55);
            var note = MainWindow.LabelText("文件仍在 Windows 回收站中。撤销会尝试还原到原位置；若回收站已被清空，则无法恢复。", MainWindow.Muted);
            note.AutoSize = false;
            note.Bounds = new Rectangle(22, 88, 424, 42);
            undoState = MainWindow.LabelText("", MainWindow.Ink);
            undoState.AutoSize = false;
            undoState.Bounds = new Rectangle(22, 137, 424, 52);

            undo = MainWindow.Btn("撤销本次清理", 146, false);
            undo.Location = new Point(18, 260);
            undo.AccessibleName = "撤销刚才的清理并还原文件";
            undo.Click += async delegate { await UndoCleanup(); };
            var openBin = MainWindow.Btn("打开回收站", 124, false);
            openBin.Location = new Point(174, 260);
            openBin.Click += delegate
            {
                try { Process.Start(new ProcessStartInfo("explorer.exe", "shell:RecycleBinFolder") { UseShellExecute = true }); }
                catch (Exception error) { MessageBox.Show(this, error.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Information); }
            };
            var done = MainWindow.Btn("完成", 88, true);
            done.Location = new Point(364, 260);
            done.DialogResult = DialogResult.OK;

            Controls.AddRange(new Control[] { title, amount, note, undoState, undo, openBin, done });
            AcceptButton = done;
            CancelButton = done;
        }

        private async System.Threading.Tasks.Task UndoCleanup()
        {
            if (moved.Count == 0) return;
            undo.Enabled = false;
            undo.Text = "正在撤销…";
            undoState.ForeColor = MainWindow.Muted;
            undoState.Text = "正在从 Windows 回收站还原文件，请稍候…";
            try
            {
                string[] paths = moved.Select(item => item.Path).ToArray();
                RestoreReport report = await MainWindow.RunSta(delegate
                {
                    return RecycleBinRestore.Restore(paths, startedUtc.AddMinutes(-10), endedUtc.AddMinutes(10));
                });
                if (report.Error != null)
                {
                    undoState.ForeColor = Color.FromArgb(170, 80, 20);
                    undoState.Text = "无法读取回收站：" + report.Error;
                    undo.Enabled = true;
                    undo.Text = "重试撤销";
                    return;
                }

                string summary = String.Format("已还原 {0:N0} 个文件", report.Restored.Count);
                if (report.Unrecovered > 0)
                {
                    summary += String.Format("，{0:N0} 个未恢复。", report.Unrecovered);
                    var details = report.Failed.Concat(report.Missing).Take(3).ToArray();
                    if (details.Length > 0) summary += "\r\n" + String.Join("\r\n", details);
                    undoState.ForeColor = Color.FromArgb(170, 80, 20);
                    undo.Enabled = true;
                    undo.Text = "重试撤销";
                }
                else
                {
                    summary += "。重新扫描后可在列表再次看到。";
                    undoState.ForeColor = Color.FromArgb(22, 101, 52);
                    undo.Enabled = false;
                    undo.Text = "已撤销";
                }
                undoState.Text = summary;
            }
            catch (Exception error)
            {
                undoState.ForeColor = Color.FromArgb(170, 80, 20);
                undoState.Text = "撤销失败：" + error.Message;
                undo.Enabled = true;
                undo.Text = "重试撤销";
            }
        }
    }
}
