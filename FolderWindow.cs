using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace DiskCleaner
{
    internal sealed class FolderWindow : Form
    {
        public readonly List<ScanFolder> Folders;
        private readonly ListBox list = new ListBox();
        private readonly TextBox input = new TextBox();
        private readonly ComboBox kinds = new ComboBox();
        private readonly FileScanner scanner;

        public FolderWindow(IEnumerable<ScanFolder> current, FileScanner validator)
        {
            scanner = validator;
            Folders = new List<ScanFolder>(current);
            Text = "扫描目录";
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            AutoScaleDimensions = new SizeF(96f, 96f);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(612, 350);
            MinimizeBox = false;
            MaximizeBox = false;
            ShowInTaskbar = false;
            Font = new Font("Microsoft YaHei UI", 9.5f);
            BackColor = Color.White;

            var instructions = new Label { Text = "添加本地磁盘上存放下载文件或微信数据的文件夹。", AutoSize = true,
                Location = new Point(17, 17) };
            input.SetBounds(17, 49, 476, 28);
            input.AccessibleName = "文件夹路径";
            var browse = MainWindow.Btn("浏览…", 89, false);
            browse.Location = new Point(505, 45);
            browse.Click += delegate
            {
                using (var picker = new FolderBrowserDialog { Description = "选择存放下载或微信数据的目录", ShowNewFolderButton = false })
                {
                    if (picker.ShowDialog(this) == DialogResult.OK) input.Text = picker.SelectedPath;
                }
            };

            kinds.DropDownStyle = ComboBoxStyle.DropDownList;
            kinds.Items.AddRange(new object[] { "下载／安装包目录", "微信存储目录" });
            kinds.SelectedIndex = 0;
            kinds.SetBounds(17, 87, 172, 28);
            kinds.AccessibleName = "目录类型";
            var add = MainWindow.Btn("添加目录", 99, false);
            add.Location = new Point(201, 84);
            add.Click += delegate { AddFolder(); };
            input.KeyDown += delegate(object sender, KeyEventArgs args)
            {
                if (args.KeyCode != Keys.Enter) return;
                args.SuppressKeyPress = true;
                AddFolder();
            };

            list.SetBounds(17, 131, 577, 151);
            list.IntegralHeight = false;
            list.HorizontalScrollbar = true;
            list.AccessibleName = "额外扫描目录";
            var remove = MainWindow.Btn("从列表移除", 116, false);
            remove.Location = new Point(17, 301);
            remove.Click += delegate
            {
                if (list.SelectedIndex < 0) return;
                Folders.RemoveAt(list.SelectedIndex);
                RefreshList();
            };
            list.SelectedIndexChanged += delegate { remove.Enabled = list.SelectedIndex >= 0; };
            remove.Enabled = false;
            var cancel = MainWindow.Btn("取消", 86, false);
            cancel.Location = new Point(413, 301);
            cancel.DialogResult = DialogResult.Cancel;
            var done = MainWindow.Btn("应用", 86, true);
            done.Location = new Point(508, 301);
            done.Click += delegate
            {
                if (!String.IsNullOrWhiteSpace(input.Text) && !AddFolder()) return;
                DialogResult = DialogResult.OK;
            };
            CancelButton = cancel;
            Controls.AddRange(new Control[] { instructions, input, browse, kinds, add, list, remove, cancel, done });
            RefreshList();
        }

        private bool AddFolder()
        {
            string path = input.Text.Trim().Trim('"');
            if (path.Length == 0) return false;
            try
            {
                Scope scope = kinds.SelectedIndex == 1 ? Scope.WeChat : Scope.Downloads;
                path = scanner.CheckFolder(new ScanFolder(path, scope, true));
                if (Folders.Exists(folder => String.Equals(folder.Path, path, StringComparison.OrdinalIgnoreCase)))
                    throw new ArgumentException("该目录已经在列表中。可先移除再修改目录类型。");
                Folders.Add(new ScanFolder(path, scope, true));
                input.Clear();
                RefreshList();
                list.SelectedIndex = list.Items.Count - 1;
                return true;
            }
            catch (Exception error)
            {
                MessageBox.Show(this, error.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return false;
            }
        }

        private void RefreshList()
        {
            list.Items.Clear();
            foreach (ScanFolder folder in Folders)
                list.Items.Add((folder.Kind == Scope.WeChat ? "微信   " : "下载   ") + folder.Path);
        }
    }
}
