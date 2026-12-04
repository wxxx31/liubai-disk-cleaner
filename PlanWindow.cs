using System;
using System.Drawing;
using System.Windows.Forms;

namespace DiskCleaner
{
    internal sealed class PlanWindow : Form
    {
        private readonly CheckBox enabled = new CheckBox();
        private readonly NumericUpDown days = new NumericUpDown();

        public PlanWindow(int currentDays)
        {
            Text = "清理提醒";
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            AutoScaleDimensions = new SizeF(96f, 96f);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(432, 224);
            BackColor = Color.White;
            Font = new Font("Microsoft YaHei UI", 9.5f);

            var intro = MainWindow.LabelText("到期后会通过 Windows 托盘气泡提醒（需留白在运行），提示你检查下载、微信和聊天文件。提醒不会自动删除文件。", MainWindow.Muted);
            intro.AutoSize = false;
            intro.Bounds = new Rectangle(18, 16, 396, 42);

            enabled.Text = "启用清理提醒";
            enabled.AutoSize = true;
            enabled.Location = new Point(18, 72);
            enabled.Checked = currentDays > 0;
            enabled.CheckedChanged += delegate { days.Enabled = enabled.Checked; };

            var every = MainWindow.LabelText("每", MainWindow.Ink);
            every.Location = new Point(18, 112);
            days.Minimum = 1;
            days.Maximum = 365;
            days.Value = currentDays > 0 ? Math.Min(365, currentDays) : 30;
            days.Width = 74;
            days.Location = new Point(48, 108);
            days.Enabled = enabled.Checked;
            var unit = MainWindow.LabelText("天提醒一次", MainWindow.Ink);
            unit.Location = new Point(130, 112);

            var cancel = MainWindow.Btn("取消", 84, false);
            cancel.Location = new Point(238, 174);
            cancel.DialogResult = DialogResult.Cancel;
            var save = MainWindow.Btn("保存", 84, true);
            save.Location = new Point(330, 174);
            save.DialogResult = DialogResult.OK;

            Controls.AddRange(new Control[] { intro, enabled, every, days, unit, cancel, save });
            AcceptButton = save;
            CancelButton = cancel;
        }

        public int Days
        {
            get { return enabled.Checked ? (int)days.Value : 0; }
        }
    }
}
