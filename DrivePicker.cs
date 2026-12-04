using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace DiskCleaner
{
    internal sealed class DrivePicker : Form
    {
        private readonly CheckedListBox drives = new CheckedListBox();

        public DrivePicker(IEnumerable<char> available, IEnumerable<char> selected)
        {
            Text = "选择扫描磁盘";
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            AutoScaleDimensions = new SizeF(96f, 96f);
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = new Font("Microsoft YaHei UI", 9.5f);
            ClientSize = new Size(432, 389);
            BackColor = Color.White;

            var selectedLetters = new HashSet<char>(selected.Select(Char.ToUpperInvariant));
            foreach (char letter in available.Select(Char.ToUpperInvariant).Where(letter => letter >= 'A' && letter <= 'Z').Distinct().OrderBy(letter => letter))
                drives.Items.Add(letter + ":", selectedLetters.Contains(letter));

            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new Padding(18)
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Controls.Add(layout);

            var hint = new Label
            {
                Text = drives.Items.Count == 0 ? "当前没有可用的本地磁盘。" : "勾选要扫描的磁盘。",
                AutoSize = true, Margin = new Padding(0, 0, 0, 12)
            };
            layout.Controls.Add(hint, 0, 0);
            drives.Dock = DockStyle.Fill;
            drives.Margin = Padding.Empty;
            drives.CheckOnClick = true;
            drives.IntegralHeight = false;
            drives.AccessibleName = "可扫描的本地磁盘";
            layout.Controls.Add(drives, 0, 1);

            var actions = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 1, AutoSize = true,
                Margin = new Padding(0, 12, 0, 0)
            };
            actions.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            actions.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            actions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            actions.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            var all = MainWindow.Btn("全选", 78, false);
            var none = MainWindow.Btn("全不选", 86, false);
            var cancel = MainWindow.Btn("取消", 82, false);
            var apply = MainWindow.Btn("应用", 82, true);
            cancel.Anchor = AnchorStyles.Right;
            cancel.DialogResult = DialogResult.Cancel;
            apply.Margin = new Padding(0, 1, 0, 0);
            apply.DialogResult = DialogResult.OK;
            all.Enabled = none.Enabled = drives.Items.Count > 0;
            all.Click += delegate { SetAll(true); };
            none.Click += delegate { SetAll(false); };
            actions.Controls.Add(all, 0, 0);
            actions.Controls.Add(none, 1, 0);
            actions.Controls.Add(cancel, 2, 0);
            actions.Controls.Add(apply, 3, 0);
            layout.Controls.Add(actions, 0, 2);

            AcceptButton = apply;
            CancelButton = cancel;
            if (drives.Items.Count > 0)
            {
                drives.SelectedIndex = drives.CheckedIndices.Count > 0 ? drives.CheckedIndices[0] : 0;
                ActiveControl = drives;
            }
        }

        public HashSet<char> SelectedDrives
        {
            get { return new HashSet<char>(drives.CheckedItems.Cast<string>().Select(item => item[0])); }
        }

        private void SetAll(bool isChecked)
        {
            drives.BeginUpdate();
            try
            {
                for (int i = 0; i < drives.Items.Count; i++) drives.SetItemChecked(i, isChecked);
            }
            finally { drives.EndUpdate(); }
        }
    }
}
