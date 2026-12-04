using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using WinTimer = System.Windows.Forms.Timer;

namespace DiskCleaner
{
    internal sealed class MainWindow : Form
    {
        private static readonly Color Background = Color.FromArgb(246, 248, 252);
        private static readonly Color Paper = Color.White;
        internal static readonly Color Ink = Color.FromArgb(15, 23, 42);
        internal static readonly Color Muted = Color.FromArgb(100, 116, 139);
        private static readonly Color Line = Color.FromArgb(226, 232, 240);
        private static readonly Color Accent = Color.FromArgb(79, 70, 229);
        private static readonly Color AccentDeep = Color.FromArgb(67, 56, 202);
        private static readonly Color AccentPale = Color.FromArgb(238, 242, 255);
        private static readonly Color Cyan = Color.FromArgb(6, 182, 212);
        private static readonly Font TitleFont = new Font("Microsoft YaHei UI", 20f, FontStyle.Bold);
        private static readonly Font MetricFont = new Font("Microsoft YaHei UI", 15f, FontStyle.Bold);
        private static readonly Font UiFont = new Font("Microsoft YaHei UI", 9.5f);
        internal static readonly Font PreviewTitleFont = new Font("Microsoft YaHei UI", 11f, FontStyle.Bold);
        private const long LargeFileThreshold = 100L * 1024 * 1024;
        private static readonly string[] AgeRangeItems = {
            "90 天以上（推荐）", "最近 30 天", "最近 90 天", "全部（至少 1 天）"
        };
        private static readonly CategoryArea[] CenterAreas = {
            new CategoryArea("微信图片", "聊天图片与符合命名规则的 DAT 附件", Color.FromArgb(236, 253, 245)),
            new CategoryArea("微信视频", "聊天和视频目录中的旧视频", Color.FromArgb(238, 242, 255)),
            new CategoryArea("微信表情", "表情缓存与自定义表情", Color.FromArgb(255, 247, 237)),
            new CategoryArea("微信文件", "文档、压缩包、语音等附件", Color.FromArgb(240, 249, 255)),
            new CategoryArea("安装包", "下载目录中的安装程序", Color.FromArgb(255, 251, 235)),
            new CategoryArea("下载大文件", "至少 100 MiB 的压缩包、镜像或视频", Color.FromArgb(239, 246, 255)),
            new CategoryArea("临时文件", "Temp、崩溃转储和日志中超过 7 天的文件", Color.FromArgb(248, 250, 252)),
            new CategoryArea("浏览器缓存", "Chrome、Edge、Firefox 缓存目录中的旧文件", Color.FromArgb(237, 246, 249)),
            new CategoryArea("聊天文件", "QQ、钉钉、企业微信接收目录中的旧文件", Color.FromArgb(241, 245, 252)),
            new CategoryArea("下载内容", "下载目录中的旧图片、视频、文档和压缩包", Color.FromArgb(245, 248, 242)),
            new CategoryArea("截图/录屏", "截图和录屏目录中的旧文件", Color.FromArgb(250, 244, 248)),
            new CategoryArea("大文件 Top 20", "候选中至少 100 MiB 的文件，按大小查看", Color.FromArgb(239, 246, 255), CenterAreaKind.LargeFiles),
            new CategoryArea("重复文件", "按内容哈希分析，只读分析，不自动勾选", Color.FromArgb(247, 244, 250), CenterAreaKind.Duplicates),
            new CategoryArea("回收站", "查看回收站占用和上次清理结果", Color.FromArgb(242, 247, 244), CenterAreaKind.RecycleBin),
            new CategoryArea("清理计划", "设置定期提醒并记录上次清理", Color.FromArgb(247, 246, 240), CenterAreaKind.Plan)
        };

        private readonly AppSettings settings;
        private readonly bool persistSettings;
        private readonly List<ScanFolder> extraFolders = new List<ScanFolder>();
        private readonly List<Candidate> candidates = new List<Candidate>();
        private List<InstalledApp> installedApps = new List<InstalledApp>();
        private readonly CheckBox broadScan = Check("同时查找盘内的下载和微信目录");
        private readonly CheckBox onlySelected = Check("只看已勾选");
        private SortedDictionary<char, long?> drives = new SortedDictionary<char, long?>();
        private HashSet<char> selectedDrives = new HashSet<char>();
        private readonly Func<SortedDictionary<char, long?>> enumerateDrives;
        private bool allDrives = true;
        private readonly ComboBox fileAgeRange = new ComboBox();
        private readonly ComboBox homeAgeRange = new ComboBox();
        private readonly Label ageHint = LabelText("默认只看 90 天以上，较安全", Muted);
        private int ageFilter;
        private bool syncingAge;
        private readonly ComboBox categories = new ComboBox();
        private readonly ComboBox appFilter = new ComboBox();
        private readonly TextBox search = new TextBox();
        private readonly EmptyGrid fileGrid = new EmptyGrid();
        private readonly EmptyGrid appGrid = new EmptyGrid();
        private readonly Panel pageHost = new Panel();
        private readonly Panel filePage = new Panel();
        private readonly Panel appPage = new Panel();
        private readonly Panel centerPage = new Panel();
        private readonly Button fileTab = Btn("文件清理", 92, false);
        private readonly Button centerTab = Btn("首页", 92, false);
        private readonly Button appTab = Btn("软件检查", 92, false);
        private readonly Button drivePickerButton = Btn("选择磁盘", 92, false);
        private readonly Button folderButton = Btn("扫描目录", 108, false);
        private readonly Button scanButton = Btn("开始扫描", 108, true);
        private readonly Button stopButton = Btn("停止", 74, false);
        private readonly Button resetFilter = Btn("重置筛选", 88, false);
        private readonly Button allButton = Btn("勾选当前列表", 116, false);
        private readonly Button noneButton = Btn("取消全部勾选", 116, false);
        private readonly Button openFile = Btn("打开所在位置", 126, false);
        private readonly Button recycle = Btn("移入回收站", 138, true);
        private readonly Button openSettings = Btn("打开 Windows 卸载设置", 201, true);
        private readonly Label fileStatus = LabelText("正在准备启动扫描…", Muted);
        private readonly Label softwareInfo = LabelText("选中一行可查看安装位置。", Muted);
        private readonly Label softwareStatus = LabelText("正在读取 Windows 软件登记信息…", Muted);
        private readonly Label selectedMetric = LabelText("0 B", Accent);
        private readonly Label selectedCount = LabelText("已勾选 0 个文件", Muted);
        private readonly Label selectionSummary = LabelText("已勾选 0 个文件 · 合计 0 B", Accent);
        private readonly Label centerFound = LabelText("还没有扫描结果", Muted);
        private readonly Label centerSelected = LabelText("已勾选 0 个文件 · 合计 0 B", Accent);
        private readonly Button safePick = Btn("安全推荐", 96, false);
        private readonly FlowLayoutPanel centerCards = new FlowLayoutPanel();
        private readonly Dictionary<string, CategoryCard> centerCardMap =
            new Dictionary<string, CategoryCard>(StringComparer.Ordinal);
        private bool centerBuilt;
        private bool activeLargeOnly;
        private bool activeDuplicateOnly;
        private readonly HashSet<string> duplicatePaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private long duplicateExtraBytes;
        private bool duplicateAnalyzed;
        private bool duplicateRunning;
        private CancellationTokenSource duplicateOperation;
        private RecycleBinInfo recycleInfo;
        private readonly Label driveMetric = LabelText("正在检测…", Ink);
        private readonly Label freeMetric = LabelText("正在检测…", Ink);
        private readonly ToolTip toolTip = new ToolTip();
        private readonly ProgressBar fileProgress = new ProgressBar();
        private readonly WinTimer searchTimer = new WinTimer { Interval = 220 };
        private readonly WinTimer settingsTimer = new WinTimer { Interval = 600 };
        private readonly WinTimer planTimer = new WinTimer { Interval = 60000 };
        private readonly NotifyIcon trayIcon;
        private readonly ContextMenuStrip trayMenu;
        private readonly bool startInTray;
        private bool exitRequested;
        private FilePreviewPanel filePreview;
        private SplitContainer fileSplit;
        private ContextMenuStrip fileMenu;
        private ToolStripMenuItem openMenu;
        private ToolStripMenuItem copyMenu;
        private ToolStripMenuItem markMenu;
        private ToolStripMenuItem unmarkMenu;
        private int filePaneWidth;
        private int sortColumn = 2;
        private bool sortAscending;
        private bool refreshingSort;
        private bool applyingSettings;
        private CancellationTokenSource operation;
        private FileScanner scanner;
        private bool rebuildingGrid;
        private bool runningCleanup;
        private bool scanSettingsChanged;
        private bool closeAfterOperation;
        private bool loadingInventory;
        private bool refreshingDrives;
        private bool? compactLayout;

        public MainWindow(bool scanOnStart = true, Func<SortedDictionary<char, long?>> enumerateDrives = null,
            AppSettings appSettings = null, bool startInTray = false)
        {
            settings = appSettings ?? AppSettings.Load();
            persistSettings = settings.Persist;
            this.enumerateDrives = enumerateDrives ?? ReadDrives;
            this.startInTray = startInTray;
            Text = AppInfo.FullName + " v" + AppInfo.Version;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); }
            catch (ArgumentException) { }
            if (Icon == null) Icon = SystemIcons.Application;
            if (persistSettings) settings.AutoStart = StartupRegistration.IsEnabled();
            if (settings.PlanDays > 0 && !settings.PlanNextUtc.HasValue)
                settings.PlanNextUtc = DateTime.UtcNow.AddDays(settings.PlanDays);
            trayMenu = BuildTrayMenu();
            trayIcon = new NotifyIcon
            {
                Icon = Icon,
                Text = AppInfo.FullName,
                Visible = true,
                ContextMenuStrip = trayMenu
            };
            trayIcon.DoubleClick += delegate { ShowFromTray(); };
            trayIcon.BalloonTipClicked += delegate { ShowFromTray(); };
            BackColor = Background;
            ForeColor = Ink;
            Font = UiFont;
            AutoScaleDimensions = new SizeF(96f, 96f);
            AutoScaleMode = AutoScaleMode.Dpi;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(1340, 820);
            MinimumSize = new Size(1000, 685);
            WindowState = FormWindowState.Maximized;
            KeyPreview = true;

            var shell = Stack(1, 4);
            shell.Padding = new Padding(22, 14, 22, 18);
            shell.RowStyles.Add(new RowStyle(SizeType.Absolute, 65));
            shell.RowStyles.Add(new RowStyle(SizeType.Absolute, 86));
            shell.RowStyles.Add(new RowStyle(SizeType.Absolute, 49));
            shell.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            shell.Controls.Add(BuildHeader(), 0, 0);
            shell.Controls.Add(BuildMetrics(), 0, 1);
            shell.Controls.Add(BuildTabs(), 0, 2);
            pageHost.Dock = DockStyle.Fill;
            pageHost.Margin = Padding.Empty;
            shell.Controls.Add(pageHost, 0, 3);
            Controls.Add(shell);

            BuildFilePage();
            BuildAppPage();
            BuildCenterPage();
            ApplySettings();
            pageHost.Controls.Add(appPage);
            pageHost.Controls.Add(filePage);
            pageHost.Controls.Add(centerPage);
            Resize += delegate { FitLayout(shell); };
            FitLayout(shell);
            ShowPage(2);
            SetOperationUi(false);
            searchTimer.Tick += delegate
            {
                searchTimer.Stop();
                if (!IsDisposed) RefreshFiles();
            };
            settingsTimer.Tick += delegate
            {
                settingsTimer.Stop();
                SaveSettings();
            };
            KeyDown += delegate(object sender, KeyEventArgs args)
            {
                if (!args.Control || args.KeyCode != Keys.F) return;
                args.SuppressKeyPress = true;
                search.Focus();
                search.SelectAll();
            };
            Shown += async delegate
            {
                FitFileColumns();
                ApplySavedSplitter();
                if (startInTray) BeginInvoke(new Action(delegate { HideToTray(true); }));
                await Task.WhenAll(LoadInventory(), scanOnStart ? ScanFiles(true) : Task.FromResult(0));
                BeginInvoke(new Action(CheckPlanDue));
            };
            planTimer.Tick += delegate { planTimer.Stop(); CheckPlanDue(); planTimer.Start(); };
            planTimer.Start();
            FormClosing += delegate(object sender, FormClosingEventArgs args)
            {
                if (!exitRequested && settings.TrayOnClose && args.CloseReason == CloseReason.UserClosing &&
                    operation == null)
                {
                    SaveSettings();
                    args.Cancel = true;
                    HideToTray(true);
                    return;
                }
                settingsTimer.Stop();
                SaveSettings();
                if (duplicateOperation != null) duplicateOperation.Cancel();
                if (operation == null) return;
                closeAfterOperation = true;
                operation.Cancel();
                args.Cancel = true;
                fileStatus.Text = "正在停止，请稍候…";
            };
        }

        private ContextMenuStrip BuildTrayMenu()
        {
            var menu = new ContextMenuStrip();
            var open = new ToolStripMenuItem("打开 " + AppInfo.Brand);
            open.Click += delegate { ShowFromTray(); };
            var scan = new ToolStripMenuItem("立即扫描");
            scan.Click += async delegate
            {
                ShowFromTray();
                ShowPage(0);
                await ScanFiles(false);
            };
            var plan = new ToolStripMenuItem("清理提醒…");
            plan.Click += delegate
            {
                ShowFromTray();
                EditPlan();
            };
            var autoStart = new ToolStripMenuItem("开机自动启动") { CheckOnClick = true };
            autoStart.Click += delegate
            {
                bool ok = StartupRegistration.SetEnabled(autoStart.Checked);
                if (!ok)
                {
                    autoStart.Checked = !autoStart.Checked;
                    ShowFromTray();
                    ShowError("无法写入开机启动项，请检查当前用户权限。");
                    return;
                }
                settings.AutoStart = autoStart.Checked;
                settings.Save();
            };
            var closeToTray = new ToolStripMenuItem("关闭窗口时最小化到托盘") { CheckOnClick = true };
            closeToTray.Click += delegate
            {
                settings.TrayOnClose = closeToTray.Checked;
                settings.Save();
            };
            var exit = new ToolStripMenuItem("退出 " + AppInfo.Brand);
            exit.Click += delegate
            {
                exitRequested = true;
                Close();
            };
            menu.Items.Add(open);
            menu.Items.Add(scan);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(plan);
            menu.Items.Add(autoStart);
            menu.Items.Add(closeToTray);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(exit);
            menu.Opening += delegate
            {
                autoStart.Checked = StartupRegistration.IsEnabled();
                closeToTray.Checked = settings.TrayOnClose;
            };
            return menu;
        }

        private void ShowFromTray()
        {
            if (IsDisposed || Disposing) return;
            ShowInTaskbar = true;
            Show();
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Activate();
            BringToFront();
        }

        private void HideToTray(bool notify)
        {
            if (IsDisposed || Disposing) return;
            Hide();
            ShowInTaskbar = false;
            if (notify)
                trayIcon.ShowBalloonTip(5000, AppInfo.Brand,
                    "程序仍在后台运行。双击托盘图标可重新打开；清理计划到期时会在这里提醒。", ToolTipIcon.Info);
        }

        private void CheckPlanDue()
        {
            if (settings.PlanDays <= 0) return;
            DateTime next = settings.PlanNextUtc ?? DateTime.UtcNow.AddDays(settings.PlanDays);
            settings.PlanNextUtc = next;
            if (next > DateTime.UtcNow) return;
            settings.PlanNextUtc = DateTime.UtcNow.AddDays(settings.PlanDays);
            settings.Save();
            RefreshCenter();
            trayIcon.ShowBalloonTip(8000, "清理提醒",
                String.Format("已经 {0} 天没有检查下载、微信和聊天文件了。点击打开留白查看候选；不会自动删除。",
                    settings.PlanDays), ToolTipIcon.Info);
        }

        private void FitLayout(TableLayoutPanel shell)
        {
            float scale = CurrentAutoScaleDimensions.Height / 96f;
            bool compact = ClientSize.Height < 790 * scale;
            if (compactLayout == compact) return;
            compactLayout = compact;
            shell.SuspendLayout();
            shell.RowStyles[0].Height = (compact ? 55 : 65) * scale;
            shell.RowStyles[1].Height = (compact ? 59 : 86) * scale;
            shell.RowStyles[2].Height = (compact ? 43 : 49) * scale;
            filePreview.SetCompact(compact, scale);
            shell.ResumeLayout(true);
        }

        private Control BuildHeader()
        {
            var header = new GradientHeader { Dock = DockStyle.Fill, Margin = Padding.Empty };
            var mark = new BrandMark { Location = new Point(0, 5), Size = new Size(42, 42) };
            var title = LabelText(AppInfo.Brand, Color.White);
            title.BackColor = Color.Transparent;
            title.Font = TitleFont;
            title.Location = new Point(52, 0);
            var hint = LabelText("给磁盘留一点空白 · 微信 / 下载 / 缓存清理", Color.FromArgb(225, 233, 255));
            hint.BackColor = Color.Transparent;
            hint.Location = new Point(53, 35);
            var viewBin = Btn("打开回收站", 122, false);
            viewBin.Location = new Point(0, 10);
            viewBin.BackColor = Color.White;
            viewBin.ForeColor = Accent;
            viewBin.FlatAppearance.BorderColor = Color.White;
            viewBin.FlatAppearance.MouseOverBackColor = AccentPale;
            viewBin.FlatAppearance.MouseDownBackColor = Color.FromArgb(224, 231, 255);
            var actions = new Panel { Dock = DockStyle.Right, Width = 122, BackColor = Color.Transparent };
            actions.Controls.Add(viewBin);
            viewBin.Click += delegate
            {
                try { Process.Start(new ProcessStartInfo("explorer.exe", "shell:RecycleBinFolder") { UseShellExecute = true }); }
                catch (Exception error) { ShowError(error.Message); }
            };
            header.Controls.Add(mark);
            header.Controls.Add(title);
            header.Controls.Add(hint);
            header.Controls.Add(actions);
            return header;
        }

        private Control BuildMetrics()
        {
            var metrics = Stack(3, 1);
            var driveCard = (Panel)MetricCard(LabelText("扫描磁盘", Muted), driveMetric, Paper,
                new Padding(0, 0, 10, 7));
            driveCard.AccessibleName = "扫描磁盘选择";
            driveCard.Cursor = Cursors.Hand;
            drivePickerButton.AutoSize = true;
            drivePickerButton.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            drivePickerButton.MinimumSize = new Size(92, 30);
            drivePickerButton.Margin = Padding.Empty;
            drivePickerButton.AccessibleName = "选择扫描磁盘";
            driveCard.Controls.Add(drivePickerButton);
            EventHandler positionPicker = delegate
            {
                drivePickerButton.Location = new Point(
                    Math.Max(15, driveCard.Width - drivePickerButton.Width - 15), 13);
            };
            driveCard.Resize += positionPicker;
            drivePickerButton.SizeChanged += positionPicker;
            positionPicker(driveCard, EventArgs.Empty);
            EventHandler choose = async delegate { await EditDrives(); };
            driveCard.Click += choose;
            drivePickerButton.Click += choose;
            toolTip.SetToolTip(driveCard, "点击选择要扫描的磁盘");
            metrics.Controls.Add(driveCard, 0, 0);
            metrics.Controls.Add(MetricCard(LabelText("已选磁盘可用空间", Muted), freeMetric, Paper, new Padding(0, 0, 10, 7)), 1, 0);
            metrics.Controls.Add(MetricCard(selectedCount, selectedMetric, AccentPale, new Padding(0, 0, 0, 7)), 2, 0);
            return metrics;
        }

        private static Control MetricCard(Label caption, Label value, Color fill, Padding margin)
        {
            var card = new CardPanel { Dock = DockStyle.Fill, Margin = margin, BackColor = fill };
            value.Font = MetricFont;
            card.Controls.AddRange(new Control[] { caption, value });
            EventHandler positionText = delegate
            {
                bool compact = card.Height < value.Height + caption.Height + 31;
                caption.Location = new Point(15, compact ? 4 : 13);
                value.Location = new Point(15, caption.Bottom + 2);
            };
            card.SizeChanged += positionText;
            positionText(card, EventArgs.Empty);
            return card;
        }

        private Control BuildTabs()
        {
            var tabs = Flow();
            tabs.BackColor = Background;
            tabs.Padding = new Padding(0, 6, 0, 1);
            foreach (Button tab in new[] { centerTab, fileTab, appTab })
            {
                tab.AutoSize = true;
                tab.AutoSizeMode = AutoSizeMode.GrowAndShrink;
                tab.MinimumSize = new Size(92, 33);
                tab.Padding = new Padding(8, 0, 8, 0);
            }
            tabs.Controls.AddRange(new Control[] { centerTab, fileTab, appTab });
            fileTab.Click += delegate { ShowPage(0); };
            centerTab.Click += delegate { ShowPage(2); };
            appTab.Click += delegate { ShowPage(1); };
            return tabs;
        }

        private void ShowPage(int page)
        {
            bool files = page == 0;
            bool software = page == 1;
            bool center = page == 2;
            filePage.Visible = files;
            appPage.Visible = software;
            centerPage.Visible = center;
            (files ? filePage : software ? appPage : centerPage).BringToFront();
            StyleButton(fileTab, files);
            StyleButton(appTab, software);
            StyleButton(centerTab, center);
            UpdateFileDetails();
            if (center) RefreshRecycleInfo();
        }

        private void BuildFilePage()
        {
            var layout = PageLayout(filePage, new[] { 42, 42, -1, 54 });
            var toolbar = Flow();
            toolbar.Controls.Add(LabelForFlow("时间"));
            SetupCombo(fileAgeRange, 174, AgeRangeItems);
            fileAgeRange.AccessibleName = "文件修改时间范围";
            fileAgeRange.SelectedIndexChanged += delegate
            {
                if (!syncingAge) ApplyAgeFilter(fileAgeRange.SelectedIndex, true, true);
            };
            toolbar.Controls.Add(fileAgeRange);
            toolbar.Controls.AddRange(new Control[] { folderButton, scanButton, stopButton, resetFilter });
            toolTip.SetToolTip(fileAgeRange, "扫描会收集至少 1 天前的文件；这里只改变列表显示范围，不需要重新扫描。默认只看 90 天以上，较安全。");
            toolTip.SetToolTip(broadScan, "深入所选磁盘查找常见的下载、安装包和微信目录，可能需要较长时间。");
            toolTip.SetToolTip(resetFilter, "清除类别、搜索和勾选筛选条件，回到完整列表。");
            fileProgress.Style = ProgressBarStyle.Marquee;
            fileProgress.MarqueeAnimationSpeed = 32;
            fileProgress.Visible = false;
            fileProgress.Size = new Size(86, 13);
            fileProgress.Margin = new Padding(6, 12, 2, 0);
            toolbar.Controls.Add(fileProgress);
            layout.Controls.Add(toolbar, 0, 0);

            var filter = Flow();
            broadScan.Checked = true;
            SetupCombo(categories, 112, new[] { "全部类别" });
            categories.AccessibleName = "文件类别";
            search.Width = 158;
            search.Margin = new Padding(2, 5, 8, 0);
            search.AccessibleName = "搜索文件名或路径";
            toolTip.SetToolTip(search, "输入文件名或完整路径中的片段；多个词用空格分隔。按 Ctrl+F 可快速定位。");
            onlySelected.Margin = new Padding(8, 8, 4, 0);
            toolTip.SetToolTip(onlySelected, "只显示已经勾选、准备移入回收站的文件。");
            filter.Controls.AddRange(new Control[] { categories, LabelForFlow("搜索"), search, onlySelected,
                allButton, noneButton, broadScan });
            layout.Controls.Add(filter, 0, 1);
            SetupGrid(fileGrid, "文件扫描结果", "启动后自动扫描可用的本地磁盘，候选文件会显示在这里。");
            fileGrid.DefaultCellStyle.Padding = new Padding(6, 3, 6, 3);
            fileGrid.ColumnHeadersDefaultCellStyle.Padding = new Padding(6, 6, 6, 6);
            fileGrid.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.DisplayedCellsExceptHeaders;
            fileGrid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize;
            var check = new DataGridViewCheckBoxColumn { HeaderText = "勾选", Width = 53, ReadOnly = false,
                SortMode = DataGridViewColumnSortMode.NotSortable, Name = "Marked" };
            fileGrid.Columns.AddRange(check, Column("类别", 93, typeof(string)), Column("大小", 90, typeof(long)),
                Column("修改日期", 102, typeof(DateTime)), FillColumn("文件名", typeof(string)));
            fileGrid.Columns[3].DefaultCellStyle.Format = "yyyy-MM-dd";
            fileGrid.CellFormatting += delegate(object sender, DataGridViewCellFormattingEventArgs args)
            {
                if (args.ColumnIndex == 2 && args.Value is long)
                {
                    args.Value = SizeText((long)args.Value);
                    args.FormattingApplied = true;
                }
            };
            fileGrid.CurrentCellDirtyStateChanged += delegate
            {
                if (fileGrid.IsCurrentCellDirty && fileGrid.CurrentCell is DataGridViewCheckBoxCell)
                    fileGrid.CommitEdit(DataGridViewDataErrorContexts.Commit);
            };
            fileGrid.CellValueChanged += delegate(object sender, DataGridViewCellEventArgs args)
            {
                if (rebuildingGrid || args.RowIndex < 0 || args.ColumnIndex != 0) return;
                var row = fileGrid.Rows[args.RowIndex];
                var item = row.Tag as Candidate;
                if (item != null) item.Selected = true.Equals(row.Cells[0].Value);
                UpdateSelection();
            };
            fileGrid.CurrentCellChanged += delegate { UpdateFileDetails(); };
            fileGrid.ShowCellToolTips = true;
            fileGrid.CellToolTipTextNeeded += delegate(object sender, DataGridViewCellToolTipTextNeededEventArgs args)
            {
                if (args.RowIndex < 0) return;
                var tip = fileGrid.Rows[args.RowIndex].Tag as Candidate;
                if (tip != null) args.ToolTipText = tip.Path + "\r\n" + tip.Reason;
            };
            fileGrid.CellMouseDown += delegate(object sender, DataGridViewCellMouseEventArgs args)
            {
                if (args.Button != MouseButtons.Right || args.RowIndex < 0) return;
                fileGrid.CurrentCell = fileGrid.Rows[args.RowIndex].Cells[Math.Max(1, args.ColumnIndex)];
            };
            fileGrid.CellDoubleClick += delegate(object sender, DataGridViewCellEventArgs args)
            {
                if (args.RowIndex < 0 || args.ColumnIndex == 0) return;
                OpenFocusedLocation();
            };
            fileGrid.Sorted += delegate
            {
                if (refreshingSort || fileGrid.SortedColumn == null) return;
                sortColumn = fileGrid.SortedColumn.Index;
                sortAscending = fileGrid.SortOrder == SortOrder.Ascending;
                QueueSettingsSave();
            };
            BuildFileMenu();
            filePreview = new FilePreviewPanel(openFile);
            fileSplit = new SplitContainer {
                Dock = DockStyle.Fill, Size = new Size(1190, 420), Margin = Padding.Empty, BackColor = Line,
                SplitterWidth = 10, Panel1MinSize = 515, Panel2MinSize = 290,
                SplitterDistance = 770, AccessibleName = "调整列表和预览宽度"
            };
            fileSplit.Panel1.Controls.Add(fileGrid);
            fileSplit.Panel2.Controls.Add(filePreview);
            layout.Controls.Add(fileSplit, 0, 2);
            fileSplit.SizeChanged += delegate { FitFileSplit(); };
            fileSplit.SplitterMoved += delegate { QueueSettingsSave(); };
            fileGrid.FontChanged += delegate { if (IsHandleCreated) FitFileColumns(); };
            layout.Controls.Add(BuildDetailBar(), 0, 3);

            categories.SelectedIndexChanged += delegate
            {
                if (rebuildingGrid) return;
                activeLargeOnly = false;
                activeDuplicateOnly = false;
                RefreshFiles();
            };
            allButton.Click += delegate { SelectVisible(true); };
            noneButton.Click += delegate { SelectVisible(false); };
            resetFilter.Click += delegate { ResetFilters(); };
            search.TextChanged += delegate
            {
                if (applyingSettings || rebuildingGrid) return;
                searchTimer.Stop();
                if (search.TextLength == 0) RefreshFiles();
                else searchTimer.Start();
            };
            search.KeyDown += delegate(object sender, KeyEventArgs args)
            {
                if (args.KeyCode == Keys.Enter)
                {
                    args.SuppressKeyPress = true;
                    searchTimer.Stop();
                    RefreshFiles();
                    fileGrid.Focus();
                }
                else if (args.KeyCode == Keys.Escape)
                {
                    args.SuppressKeyPress = true;
                    if (search.TextLength > 0) search.Clear();
                    else ResetFilters();
                    fileGrid.Focus();
                }
            };
            onlySelected.CheckedChanged += delegate { if (!applyingSettings && !rebuildingGrid) RefreshFiles(); };
            broadScan.CheckedChanged += delegate { MarkScanSettingsChanged(); };
            folderButton.Click += delegate { EditFolders(); };
            scanButton.Click += async delegate { await ScanFiles(false); };
            stopButton.Click += delegate
            {
                if (operation == null) return;
                operation.Cancel();
                stopButton.Enabled = false;
                fileStatus.Text = "正在停止，请稍候…";
            };
            recycle.Click += async delegate { await RecycleFiles(); };
            openFile.Click += delegate { OpenFocusedLocation(); };
        }

        private void BuildFileMenu()
        {
            fileMenu = new ContextMenuStrip();
            openMenu = new ToolStripMenuItem("打开所在位置");
            copyMenu = new ToolStripMenuItem("复制完整路径");
            markMenu = new ToolStripMenuItem("勾选此文件");
            unmarkMenu = new ToolStripMenuItem("取消勾选");
            openMenu.Click += delegate { OpenFocusedLocation(); };
            copyMenu.Click += delegate { CopyFocusedPath(); };
            markMenu.Click += delegate { SetFocusedSelection(true); };
            unmarkMenu.Click += delegate { SetFocusedSelection(false); };
            fileMenu.Items.AddRange(new ToolStripItem[] { openMenu, copyMenu, new ToolStripSeparator(), markMenu, unmarkMenu });
            fileMenu.Opening += delegate
            {
                Candidate item = FocusedFile();
                bool ready = item != null && operation == null;
                openMenu.Enabled = ready;
                copyMenu.Enabled = ready;
                markMenu.Enabled = ready && !item.Selected;
                unmarkMenu.Enabled = ready && item.Selected;
            };
            fileGrid.ContextMenuStrip = fileMenu;
        }

        private void OpenFocusedLocation()
        {
            if (operation != null) return;
            Candidate item = FocusedFile();
            if (item == null) return;
            try
            {
                if (!File.Exists(item.Path)) throw new IOException("该文件已移动或不存在。");
                Process.Start(new ProcessStartInfo("explorer.exe", "/select,\"" + item.Path + "\"") { UseShellExecute = true });
            }
            catch (Exception error) { ShowError(error.Message); }
        }

        private void CopyFocusedPath()
        {
            Candidate item = FocusedFile();
            if (item == null) return;
            try
            {
                Clipboard.SetText(item.Path);
                fileStatus.Text = "已复制完整路径。";
            }
            catch (Exception error) { ShowError("复制路径失败。\r\n" + error.Message); }
        }

        private void SetFocusedSelection(bool selected)
        {
            Candidate item = FocusedFile();
            if (item == null) return;
            item.Selected = selected;
            DataGridViewRow row = fileGrid.CurrentRow;
            if (row != null) row.Cells[0].Value = selected;
            if (onlySelected.Checked)
            {
                RefreshFiles();
                return;
            }
            UpdateSelection();
        }

        private void ResetFilters()
        {
            rebuildingGrid = true;
            try
            {
                search.Text = "";
                categories.SelectedIndex = 0;
                onlySelected.Checked = false;
                activeLargeOnly = false;
                activeDuplicateOnly = false;
                ApplyAgeFilter(0, false, false);
            }
            finally { rebuildingGrid = false; }
            RefreshFiles();
        }

        private void ApplySavedSplitter()
        {
            if (settings.SplitterDistance <= 0 || fileSplit.Width <= 0) return;
            int maximum = fileSplit.Width - fileSplit.SplitterWidth - fileSplit.Panel2MinSize;
            if (maximum <= fileSplit.Panel1MinSize) return;
            int distance = Math.Max(fileSplit.Panel1MinSize, Math.Min(maximum, settings.SplitterDistance));
            if (distance != fileSplit.SplitterDistance) fileSplit.SplitterDistance = distance;
        }

        private void ApplySettings()
        {
            applyingSettings = true;
            try
            {
                ApplyAgeFilter(settings.AgeFilter, false, false);
                broadScan.Checked = settings.SearchDrives;
                allDrives = settings.AllDrives;
                selectedDrives = new HashSet<char>(settings.Drives);
                extraFolders.AddRange(settings.Folders);
                folderButton.Text = extraFolders.Count == 0 ? "扫描目录" : "扫描目录 · " + extraFolders.Count;
                sortColumn = settings.SortColumn >= 1 && settings.SortColumn <= 4 ? settings.SortColumn : 2;
                sortAscending = settings.SortAscending;
            }
            finally { applyingSettings = false; }
        }

        private void ApplyAgeFilter(int index, bool persist, bool refresh)
        {
            if (index < 0 || index >= AgeRangeItems.Length) index = 0;
            ageFilter = index;
            syncingAge = true;
            try
            {
                if (fileAgeRange.Items.Count > index) fileAgeRange.SelectedIndex = index;
                if (homeAgeRange.Items.Count > index) homeAgeRange.SelectedIndex = index;
            }
            finally { syncingAge = false; }
            ageHint.Text = AgeHintText(index);
            ageHint.ForeColor = index == 0 ? Muted : Color.FromArgb(170, 80, 20);
            if (persist) QueueSettingsSave();
            if (refresh)
            {
                RefreshFiles();
                RefreshCenter();
            }
        }

        private static string AgeHintText(int index)
        {
            switch (index)
            {
                case 1: return "显示最近 30 天，请谨慎勾选";
                case 2: return "显示最近 90 天";
                case 3: return "显示至少 1 天以上的全部文件";
                default: return "默认只看 90 天以上，较安全";
            }
        }

        private static string AgeShortText(int index)
        {
            switch (index)
            {
                case 1: return "最近 30 天";
                case 2: return "最近 90 天";
                case 3: return "至少 1 天以上";
                default: return "90 天以上";
            }
        }

        private bool MatchesAge(Candidate item)
        {
            double age = (DateTime.UtcNow - item.ModifiedUtc).TotalDays;
            switch (ageFilter)
            {
                case 1: return age >= 1 && age <= 30;
                case 2: return age >= 1 && age <= 90;
                case 3: return true;
                default: return age >= 90;
            }
        }

        private void QueueSettingsSave()
        {
            if (!persistSettings || applyingSettings) return;
            settingsTimer.Stop();
            settingsTimer.Start();
        }

        private void SaveSettings()
        {
            if (!persistSettings) return;
            settings.AgeFilter = ageFilter;
            settings.SearchDrives = broadScan.Checked;
            settings.AllDrives = allDrives;
            settings.Drives = new HashSet<char>(selectedDrives);
            settings.Folders = new List<ScanFolder>(extraFolders);
            settings.SortColumn = sortColumn;
            settings.SortAscending = sortAscending;
            if (fileSplit != null && fileSplit.SplitterDistance > 0)
                settings.SplitterDistance = fileSplit.SplitterDistance;
            settings.Save();
        }

        private Control BuildDetailBar()
        {
            var table = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, Margin = Padding.Empty
            };
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 286));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 146));
            fileStatus.AutoSize = false;
            fileStatus.Dock = DockStyle.Fill;
            fileStatus.TextAlign = ContentAlignment.MiddleLeft;
            fileStatus.AutoEllipsis = true;
            fileStatus.Padding = new Padding(2, 0, 9, 0);
            selectionSummary.AutoSize = false;
            selectionSummary.Dock = DockStyle.Fill;
            selectionSummary.TextAlign = ContentAlignment.MiddleRight;
            selectionSummary.AutoEllipsis = true;
            selectionSummary.Font = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Bold);
            selectionSummary.Padding = new Padding(6, 0, 9, 0);
            recycle.Anchor = AnchorStyles.Right;
            recycle.Margin = Padding.Empty;
            table.Controls.Add(fileStatus, 0, 0);
            table.Controls.Add(selectionSummary, 1, 0);
            table.Controls.Add(recycle, 2, 0);
            toolTip.SetToolTip(selectionSummary, "尚未勾选文件。");
            return table;
        }

        private void FitFileColumns()
        {
            filePaneWidth = FileGridSizing.Apply(fileGrid);
            FitFileSplit();
        }

        private void FitFileSplit()
        {
            if (filePaneWidth <= 0) return;
            int available = fileSplit.Width - fileSplit.SplitterWidth - fileSplit.Panel2MinSize;
            if (available <= 0) return;
            int minimum = Math.Min(filePaneWidth, available);
            if (fileSplit.Panel1MinSize != minimum) fileSplit.Panel1MinSize = minimum;
            if (fileSplit.SplitterDistance < minimum) fileSplit.SplitterDistance = minimum;
        }

        private void BuildCenterPage()
        {
            var layout = PageLayout(centerPage, new[] { 64, 42, 38, -1 });
            var intro = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };
            var title = LabelText("清理中心", Ink);
            title.Font = TitleFont;
            title.Location = new Point(0, 0);
            var subtitle = LabelText("按用途查看候选文件；勾选只做标记，仍需确认移入回收站。", Muted);
            subtitle.Location = new Point(1, 35);
            intro.Controls.Add(title);
            intro.Controls.Add(subtitle);
            layout.Controls.Add(intro, 0, 0);

            var summary = Flow();
            summary.Padding = new Padding(0, 3, 0, 0);
            centerFound.Font = new Font("Microsoft YaHei UI", 10f, FontStyle.Bold);
            centerFound.Margin = new Padding(0, 8, 20, 0);
            centerSelected.Font = new Font("Microsoft YaHei UI", 10f, FontStyle.Bold);
            centerSelected.Margin = new Padding(0, 8, 20, 0);
            var viewAll = Btn("查看全部文件", 112, false);
            viewAll.Click += delegate { ShowPage(0); ResetFilters(); };
            safePick.AccessibleName = "安全推荐：只选 90 天以上的临时文件和浏览器缓存";
            safePick.Click += delegate { RecommendSafeCleanup(); };
            toolTip.SetToolTip(safePick, "只勾选 90 天以上的临时文件和浏览器缓存；仍需核对后确认移入回收站。");
            summary.Controls.AddRange(new Control[] { centerFound, centerSelected, viewAll, safePick });
            layout.Controls.Add(summary, 0, 1);

            var ageRow = Flow();
            ageRow.Padding = new Padding(0, 4, 0, 0);
            var ageLabel = LabelForFlow("时间范围");
            SetupCombo(homeAgeRange, 174, AgeRangeItems);
            homeAgeRange.AccessibleName = "首页文件修改时间范围";
            homeAgeRange.SelectedIndexChanged += delegate
            {
                if (!syncingAge) ApplyAgeFilter(homeAgeRange.SelectedIndex, true, true);
            };
            ageHint.Margin = new Padding(4, 8, 0, 0);
            ageRow.Controls.AddRange(new Control[] { ageLabel, homeAgeRange, ageHint });
            toolTip.SetToolTip(homeAgeRange, "扫描会收集至少 1 天前的文件；这里只改变显示范围，不需要重新扫描。");
            layout.Controls.Add(ageRow, 0, 2);

            centerCards.Dock = DockStyle.Fill;
            centerCards.Margin = Padding.Empty;
            centerCards.Padding = new Padding(0, 4, 0, 0);
            centerCards.AutoScroll = true;
            centerCards.WrapContents = true;
            centerCards.FlowDirection = FlowDirection.LeftToRight;
            centerCards.BackColor = Paper;
            layout.Controls.Add(centerCards, 0, 3);
            centerBuilt = true;
            RefreshCenter();
        }

        private void RefreshCenter()
        {
            if (!centerBuilt) return;
            var stats = new Dictionary<string, AreaStat>(StringComparer.Ordinal);
            var largeStat = new AreaStat();
            int totalCount = 0;
            long totalBytes = 0;
            int selectedTotal = 0;
            long selectedBytesTotal = 0;
            foreach (Candidate item in candidates)
            {
                if (!MatchesAge(item)) continue;
                AreaStat stat;
                if (!stats.TryGetValue(item.Category, out stat))
                {
                    stat = new AreaStat();
                    stats[item.Category] = stat;
                }
                stat.Count++;
                stat.Bytes += item.Bytes;
                if (item.Selected)
                {
                    stat.Selected++;
                    stat.SelectedBytes += item.Bytes;
                    selectedTotal++;
                    selectedBytesTotal += item.Bytes;
                }
                if (item.Bytes >= LargeFileThreshold)
                {
                    largeStat.Count++;
                    largeStat.Bytes += item.Bytes;
                    if (item.Selected) { largeStat.Selected++; largeStat.SelectedBytes += item.Bytes; }
                }
                totalCount++;
                totalBytes += item.Bytes;
            }

            foreach (CategoryArea area in CenterAreas)
                EnsureCenterCard(area);
            foreach (string category in stats.Keys)
                if (!centerCardMap.ContainsKey(category))
                    EnsureCenterCard(new CategoryArea(category, "扫描到的其他清理类别", Paper));

            centerFound.Text = totalCount == 0 ? String.Format("当前范围：{0} · 没有候选",
                AgeShortText(ageFilter)) :
                String.Format("当前范围：{0} · {1:N0} 个候选 · {2}", AgeShortText(ageFilter),
                    totalCount, SizeText(totalBytes));
            centerSelected.Text = String.Format("已勾选 {0:N0} 个文件 · 合计 {1}", selectedTotal, SizeText(selectedBytesTotal));
            safePick.Enabled = operation == null;

            foreach (KeyValuePair<string, CategoryCard> pair in centerCardMap)
            {
                CategoryCard card = pair.Value;
                switch (card.Kind)
                {
                    case CenterAreaKind.Category:
                        AreaStat stat;
                        stats.TryGetValue(pair.Key, out stat);
                        UpdateCategoryCard(card, stat);
                        break;
                    case CenterAreaKind.LargeFiles:
                        UpdateLargeCard(card, largeStat);
                        break;
                    default:
                        UpdateSpecialCard(card);
                        break;
                }
            }
        }

        private void EnsureCenterCard(CategoryArea area)
        {
            if (centerCardMap.ContainsKey(area.Name)) return;
            var card = new CardPanel
            {
                Width = 286, Height = 166, Margin = new Padding(0, 0, 12, 12),
                BackColor = area.Tint, AccessibleName = area.Name + " 功能区"
            };
            var title = LabelText(area.Name, Ink);
            title.Font = new Font("Microsoft YaHei UI", 11f, FontStyle.Bold);
            title.Location = new Point(14, 10);
            var metric = LabelText("0 个", Accent);
            metric.Font = new Font("Microsoft YaHei UI", 10.5f, FontStyle.Bold);
            metric.Location = new Point(14, 37);
            var description = LabelText(area.Description, Muted);
            description.AutoSize = false;
            description.AutoEllipsis = true;
            description.Bounds = new Rectangle(14, 65, 258, 32);
            description.TextAlign = ContentAlignment.TopLeft;
            var selected = LabelText("未勾选", Muted);
            selected.Location = new Point(14, 102);
            var view = Btn("查看", 96, false);
            view.AutoSize = true;
            view.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            view.MinimumSize = new Size(96, 33);
            view.Margin = new Padding(0, 0, 7, 0);
            view.AccessibleName = "查看" + area.Name;
            view.Click += delegate
            {
                switch (area.Kind)
                {
                    case CenterAreaKind.LargeFiles: ViewLargeFiles(); break;
                    case CenterAreaKind.Duplicates: DuplicatePrimaryAction(); break;
                    case CenterAreaKind.RecycleBin: OpenRecycleBin(); break;
                    case CenterAreaKind.Plan: EditPlan(); break;
                    default: ViewCategory(area.Name); break;
                }
            };
            var mark = Btn("勾选本区", 128, false);
            mark.AutoSize = true;
            mark.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            mark.MinimumSize = new Size(128, 33);
            mark.Margin = Padding.Empty;
            mark.AccessibleName = "勾选" + area.Name;
            mark.Click += delegate
            {
                switch (area.Kind)
                {
                    case CenterAreaKind.LargeFiles: ToggleLargeSelection(); break;
                    case CenterAreaKind.Duplicates: DuplicateSecondaryAction(); break;
                    case CenterAreaKind.RecycleBin: RefreshRecycleInfo(); break;
                    case CenterAreaKind.Plan: RecordCleanupPlan(); break;
                    default: ToggleCategory(area.Name); break;
                }
            };
            var actions = new FlowLayoutPanel
            {
                Bounds = new Rectangle(12, 119, 262, 40), Margin = Padding.Empty,
                WrapContents = false, AutoScroll = false
            };
            actions.Controls.Add(view);
            actions.Controls.Add(mark);
            card.Controls.AddRange(new Control[] { title, metric, description, selected, actions });
            toolTip.SetToolTip(card, area.Description);
            centerCards.Controls.Add(card);
            centerCardMap[area.Name] = new CategoryCard(area.Name, area.Kind, metric, selected, view, mark);
        }

        private void UpdateCategoryCard(CategoryCard card, AreaStat stat)
        {
            int count = stat == null ? 0 : stat.Count;
            long bytes = stat == null ? 0 : stat.Bytes;
            int selected = stat == null ? 0 : stat.Selected;
            long selectedBytes = stat == null ? 0 : stat.SelectedBytes;
            card.Metric.Text = count == 0 ? "0 个" : String.Format("{0:N0} 个 · {1}", count, SizeText(bytes));
            card.Selected.Text = count == 0 ? "暂无候选" :
                selected == 0 ? "未勾选" :
                String.Format("已勾选 {0:N0} 个 · {1}", selected, SizeText(selectedBytes));
            card.Selected.ForeColor = selected == 0 ? Muted : Accent;
            card.View.Enabled = count > 0;
            card.Mark.Enabled = count > 0 && operation == null;
            card.Mark.Text = count > 0 && selected == count ? "取消本区" : "勾选本区";
            card.View.ForeColor = count > 0 ? Ink : Color.FromArgb(158, 169, 176);
            card.View.BackColor = count > 0 ? Paper : Color.FromArgb(242, 244, 245);
            card.Mark.ForeColor = count > 0 ? Ink : Color.FromArgb(158, 169, 176);
            card.Mark.BackColor = count > 0 ? Paper : Color.FromArgb(242, 244, 245);
        }

        private void UpdateLargeCard(CategoryCard card, AreaStat stat)
        {
            int count = stat == null ? 0 : stat.Count;
            int selected = stat == null ? 0 : stat.Selected;
            card.Metric.Text = count == 0 ? "0 个" : String.Format("{0:N0} 个 · {1}", count,
                SizeText(stat.Bytes));
            card.Selected.Text = count == 0 ? "暂无候选" :
                selected == 0 ? "未勾选" : String.Format("已勾选 {0:N0} 个 · {1}", selected,
                    SizeText(stat.SelectedBytes));
            card.Selected.ForeColor = selected == 0 ? Muted : Accent;
            card.View.Text = "查看";
            card.Mark.Text = count > 0 && selected == count ? "取消大文件" : "勾选大文件";
            card.View.Enabled = count > 0;
            card.Mark.Enabled = count > 0 && operation == null;
            StyleCardButton(card.View, card.View.Enabled);
            StyleCardButton(card.Mark, card.Mark.Enabled);
        }

        private void UpdateSpecialCard(CategoryCard card)
        {
            switch (card.Kind)
            {
                case CenterAreaKind.Duplicates:
                    if (duplicateRunning)
                    {
                        card.Metric.Text = "分析中…";
                        card.Selected.Text = "正在读取文件内容";
                        card.View.Text = "分析中…";
                        card.Mark.Text = "重新分析";
                        card.View.Enabled = false;
                        card.Mark.Enabled = false;
                    }
                    else if (!duplicateAnalyzed)
                    {
                        card.Metric.Text = "未分析";
                        card.Selected.Text = "只读分析，不自动勾选";
                        card.View.Text = "分析重复";
                        card.Mark.Text = "查看重复";
                        card.View.Enabled = operation == null;
                        card.Mark.Enabled = false;
                    }
                    else
                    {
                        card.Metric.Text = String.Format("{0:N0} 个 · 可释放 {1}",
                            duplicatePaths.Count, SizeText(duplicateExtraBytes));
                        card.Selected.Text = duplicatePaths.Count == 0 ? "没有重复文件" : "按内容哈希识别";
                        card.View.Text = "查看重复";
                        card.Mark.Text = "重新分析";
                        card.View.Enabled = duplicatePaths.Count > 0;
                        card.Mark.Enabled = operation == null;
                    }
                    card.View.ForeColor = card.View.Enabled ? Ink : Color.FromArgb(158, 169, 176);
                    card.Mark.ForeColor = card.Mark.Enabled ? Ink : Color.FromArgb(158, 169, 176);
                    StyleCardButton(card.View, card.View.Enabled);
                    StyleCardButton(card.Mark, card.Mark.Enabled);
                    break;
                case CenterAreaKind.RecycleBin:
                    if (recycleInfo == null)
                    {
                        card.Metric.Text = "读取中…";
                        card.Selected.Text = LastCleanupText();
                    }
                    else
                    {
                        card.Metric.Text = String.Format("{0:N0} 个 · {1}", recycleInfo.Items,
                            SizeText(recycleInfo.Bytes));
                        card.Selected.Text = LastCleanupText();
                    }
                    card.View.Text = "打开回收站";
                    card.Mark.Text = "刷新";
                    card.View.Enabled = true;
                    card.Mark.Enabled = true;
                    StyleCardButton(card.View, true);
                    StyleCardButton(card.Mark, true);
                    break;
                case CenterAreaKind.Plan:
                    if (settings.PlanDays <= 0)
                    {
                        card.Metric.Text = "未设置";
                        card.Selected.Text = LastCleanupText();
                    }
                    else
                    {
                        DateTime next = settings.PlanNextUtc ?? DateTime.UtcNow.AddDays(settings.PlanDays);
                        bool due = next <= DateTime.UtcNow;
                        card.Metric.Text = due ? "已到提醒时间" :
                            String.Format("每 {0} 天 · 下次 {1:M月d日}", settings.PlanDays, next.ToLocalTime());
                        card.Selected.Text = LastCleanupText();
                    }
                    card.View.Text = "设置提醒";
                    card.Mark.Text = "记录本次清理";
                    card.View.Enabled = true;
                    card.Mark.Enabled = true;
                    StyleCardButton(card.View, true);
                    StyleCardButton(card.Mark, true);
                    break;
            }
        }

        private string LastCleanupText()
        {
            if (!settings.LastCleanupUtc.HasValue) return "尚无清理记录";
            return String.Format("上次清理 {0:M月d日} · {1} 个 · {2}",
                settings.LastCleanupUtc.Value.ToLocalTime(), settings.LastCleanupCount,
                SizeText(settings.LastCleanupBytes));
        }

        private static void StyleCardButton(Button button, bool enabled)
        {
            button.ForeColor = enabled ? Ink : Color.FromArgb(158, 169, 176);
            button.BackColor = enabled ? Paper : Color.FromArgb(242, 244, 245);
        }

        private void ViewCategory(string category)
        {
            ShowPage(0);
            rebuildingGrid = true;
            try
            {
                search.Text = "";
                onlySelected.Checked = false;
                activeLargeOnly = false;
                activeDuplicateOnly = false;
                int index = categories.Items.IndexOf(category);
                categories.SelectedIndex = index >= 0 ? index : 0;
            }
            finally { rebuildingGrid = false; }
            RefreshFiles();
            if (fileGrid.Rows.Count > 0) fileGrid.Focus();
        }

        private void ViewLargeFiles()
        {
            ShowPage(0);
            rebuildingGrid = true;
            try
            {
                search.Text = "";
                onlySelected.Checked = false;
                categories.SelectedIndex = 0;
                activeLargeOnly = true;
                activeDuplicateOnly = false;
            }
            finally { rebuildingGrid = false; }
            RefreshFiles();
            fileStatus.Text = String.Format("正在查看至少 {0} 的候选文件。", SizeText(LargeFileThreshold));
            if (fileGrid.Rows.Count > 0) fileGrid.Focus();
        }

        private void ViewDuplicates()
        {
            if (!duplicateAnalyzed) return;
            ShowPage(0);
            rebuildingGrid = true;
            try
            {
                search.Text = "";
                onlySelected.Checked = false;
                categories.SelectedIndex = 0;
                activeLargeOnly = false;
                activeDuplicateOnly = true;
            }
            finally { rebuildingGrid = false; }
            RefreshFiles();
            fileStatus.Text = String.Format("正在查看重复文件：{0:N0} 个，可释放约 {1}。",
                duplicatePaths.Count, SizeText(duplicateExtraBytes));
            if (fileGrid.Rows.Count > 0) fileGrid.Focus();
        }

        private void ToggleLargeSelection()
        {
            if (operation != null) return;
            List<Candidate> items = candidates.Where(item =>
                item.Bytes >= LargeFileThreshold && MatchesAge(item)).ToList();
            if (items.Count == 0) return;
            bool select = items.Any(item => !item.Selected);
            foreach (Candidate item in items) item.Selected = select;
            RefreshFiles();
            UpdateSelection();
            fileStatus.Text = select ?
                String.Format("已勾选 {0:N0} 个大文件，合计 {1}。", items.Count,
                    SizeText(items.Sum(item => item.Bytes))) :
                "已取消大文件的勾选。";
        }

        private async void DuplicatePrimaryAction()
        {
            if (duplicateRunning) return;
            if (duplicateAnalyzed) ViewDuplicates();
            else await AnalyzeDuplicates();
        }

        private async void DuplicateSecondaryAction()
        {
            if (duplicateRunning || !duplicateAnalyzed) return;
            await AnalyzeDuplicates();
        }

        private async Task AnalyzeDuplicates()
        {
            if (duplicateRunning || operation != null) return;
            duplicateRunning = true;
            duplicateOperation = new CancellationTokenSource();
            RefreshCenter();
            fileStatus.Text = "正在分析重复文件…";
            var progress = new Progress<Tuple<int, int>>(value =>
            {
                if (duplicateRunning)
                    fileStatus.Text = String.Format("正在分析重复文件… {0:N0} / {1:N0}", value.Item1, value.Item2);
            });
            try
            {
                List<Candidate> snapshot = candidates.ToList();
                CancellationToken token = duplicateOperation.Token;
                DuplicateReport report = await Task.Run(() => DuplicateAnalyzer.Analyze(snapshot, token,
                    (done, total) => ((IProgress<Tuple<int, int>>)progress).Report(Tuple.Create(done, total))));
                duplicatePaths.Clear();
                foreach (string path in report.Paths) duplicatePaths.Add(path);
                duplicateExtraBytes = report.ExtraBytes;
                duplicateAnalyzed = true;
                fileStatus.Text = report.Groups == 0 ? "没有找到重复文件。" :
                    String.Format("发现 {0:N0} 组重复，涉及 {1:N0} 个文件，可释放约 {2}。", report.Groups,
                        duplicatePaths.Count, SizeText(report.ExtraBytes));
            }
            catch (OperationCanceledException) { fileStatus.Text = "重复文件分析已停止。"; }
            catch (Exception error) { ShowError("分析重复文件失败。\r\n" + error.Message); }
            finally
            {
                if (duplicateOperation != null) duplicateOperation.Dispose();
                duplicateOperation = null;
                duplicateRunning = false;
                RefreshCenter();
            }
        }

        private void RefreshRecycleInfo()
        {
            try { recycleInfo = RecycleBinStats.Read(SelectedDriveLetters()); }
            catch (Exception) { recycleInfo = null; }
            RefreshCenter();
        }

        private void OpenRecycleBin()
        {
            try
            {
                Process.Start(new ProcessStartInfo("explorer.exe", "shell:RecycleBinFolder") { UseShellExecute = true });
            }
            catch (Exception error) { ShowError(error.Message); }
        }

        private void EditPlan()
        {
            using (var dialog = new PlanWindow(settings.PlanDays))
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                settings.PlanDays = dialog.Days;
                settings.PlanNextUtc = dialog.Days > 0 ? DateTime.UtcNow.AddDays(dialog.Days) : (DateTime?)null;
                settings.Save();
                RefreshCenter();
            }
        }

        private void RecordCleanupPlan()
        {
            int count = 0;
            long bytes = 0;
            foreach (Candidate item in candidates)
                if (item.Selected) { count++; bytes += item.Bytes; }
            settings.LastCleanupUtc = DateTime.UtcNow;
            settings.LastCleanupCount = count;
            settings.LastCleanupBytes = bytes;
            if (settings.PlanDays > 0) settings.PlanNextUtc = DateTime.UtcNow.AddDays(settings.PlanDays);
            settings.Save();
            RefreshCenter();
        }

        internal static List<Candidate> BuildSafeRecommendation(IEnumerable<Candidate> source)
        {
            DateTime threshold = DateTime.UtcNow.AddDays(-90);
            return source.Where(item =>
                (item.Category == "临时文件" || item.Category == "浏览器缓存") &&
                item.ModifiedUtc <= threshold).ToList();
        }

        private void RecommendSafeCleanup()
        {
            if (operation != null) return;
            List<Candidate> safe = BuildSafeRecommendation(candidates);
            if (safe.Count == 0)
            {
                MessageBox.Show(this, "当前没有 90 天以上的临时文件或浏览器缓存。\r\n\r\n可以先扫描，或确认时间范围后再试。",
                    "安全推荐", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (candidates.Any(item => item.Selected) &&
                MessageBox.Show(this, "安全推荐会清除当前勾选，只保留 90 天以上的临时文件和浏览器缓存。继续？",
                    "安全推荐", MessageBoxButtons.OKCancel, MessageBoxIcon.Question,
                    MessageBoxDefaultButton.Button2) != DialogResult.OK) return;

            ResetFilters();
            foreach (Candidate item in candidates) item.Selected = false;
            foreach (Candidate item in safe) item.Selected = true;
            RefreshFiles();
            UpdateSelection();
            ShowPage(0);
            fileStatus.Text = String.Format("安全推荐：已勾选 90 天以上的临时文件和浏览器缓存 {0:N0} 个（{1}）。仍需核对后点击“移入回收站”。",
                safe.Count, SizeText(safe.Sum(item => item.Bytes)));
        }

        private void ToggleCategory(string category)
        {
            if (operation != null) return;
            List<Candidate> items = candidates.Where(item =>
                item.Category == category && MatchesAge(item)).ToList();
            if (items.Count == 0) return;
            bool select = items.Any(item => !item.Selected);
            foreach (Candidate item in items) item.Selected = select;
            RefreshFiles();
            UpdateSelection();
            fileStatus.Text = select ?
                String.Format("已勾选“{0}”的 {1:N0} 个文件，合计 {2}。核对后点击“移入回收站”。", category,
                    items.Count, SizeText(items.Sum(item => item.Bytes))) :
                String.Format("已取消“{0}”的勾选。", category);
        }

        private void BuildAppPage()
        {
            var layout = PageLayout(appPage, new[] { 47, -1, 50, 56 });
            var toolbar = Flow();
            SetupCombo(appFilter, 171, new[] { "全部可检查软件", "180 天前登记", "登记日期未知" });
            appFilter.AccessibleName = "按软件登记时间筛选";
            toolbar.Controls.Add(appFilter);
            var refresh = Btn("刷新", 68, false);
            refresh.Click += async delegate { await LoadInventory(); };
            toolbar.Controls.Add(refresh);
            toolbar.Controls.Add(LabelForFlow("登记日期可反映安装或维护时间。最近使用时间暂无可靠记录。"));
            layout.Controls.Add(toolbar, 0, 0);
            SetupGrid(appGrid, "软件检查结果", "正在读取 Windows 软件登记信息…");
            appGrid.Columns.AddRange(FillColumn("软件", typeof(string)), Column("发布者", 185, typeof(string)),
                Column("安装／维护登记", 137, typeof(DateTime)), Column("估算大小", 120, typeof(long)));
            appGrid.Columns[2].DefaultCellStyle.Format = "yyyy-MM-dd";
            appGrid.Columns[2].DefaultCellStyle.NullValue = "未知";
            appGrid.Columns[3].DefaultCellStyle.NullValue = "未知";
            appGrid.CellFormatting += delegate(object sender, DataGridViewCellFormattingEventArgs args)
            {
                if (args.ColumnIndex == 3 && args.Value is long)
                {
                    args.Value = SizeText((long)args.Value);
                    args.FormattingApplied = true;
                }
            };
            appGrid.CurrentCellChanged += delegate
            {
                var chosen = appGrid.CurrentRow == null ? null : appGrid.CurrentRow.Tag as InstalledApp;
                softwareInfo.Text = chosen == null ? "选中一行可查看安装位置。" :
                    "安装位置  " + (String.IsNullOrWhiteSpace(chosen.Location) ? "Windows 未登记" : chosen.Location);
                toolTip.SetToolTip(softwareInfo, softwareInfo.Text);
            };
            layout.Controls.Add(appGrid, 0, 1);
            layout.Controls.Add(DetailRow(softwareInfo, null), 0, 2);
            layout.Controls.Add(DetailRow(softwareStatus, openSettings), 0, 3);
            appFilter.SelectedIndexChanged += delegate { RefreshSoftware(); };
            openSettings.Click += delegate
            {
                try { Process.Start(new ProcessStartInfo("ms-settings:appsfeatures") { UseShellExecute = true }); }
                catch (Exception error) { ShowError("请从 Windows 设置打开“应用”。\r\n" + error.Message); }
            };
        }

        private async Task LoadInventory()
        {
            if (loadingInventory) return;
            loadingInventory = true;
            softwareStatus.Text = "正在读取 Windows 软件登记信息…";
            try
            {
                List<InstalledApp> result = await Task.Run(() => AppInventory.Read(CancellationToken.None));
                if (IsDisposed) return;
                installedApps = result;
                RefreshSoftware();
            }
            catch (Exception)
            {
                if (!IsDisposed)
                {
                    softwareStatus.Text = "读取软件登记失败，可在 Windows 设置中查看。";
                    appGrid.EmptyMessage = "暂时无法读取软件登记。";
                }
            }
            finally { loadingInventory = false; }
        }

        private void RefreshSoftware()
        {
            DateTime date = DateTime.Today.AddDays(-180);
            var view = installedApps.Where(app => appFilter.SelectedIndex == 1 ? app.InstalledOn.HasValue && app.InstalledOn.Value <= date :
                appFilter.SelectedIndex == 2 ? !app.InstalledOn.HasValue : true).OrderBy(app => app.InstalledOn ?? DateTime.MaxValue)
                .ThenBy(app => app.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
            appGrid.Rows.Clear();
            AddRows(appGrid, view.Select(app => MakeRow(appGrid, app, app.Name, app.Publisher, (object)app.InstalledOn, (object)app.EstimatedBytes)));
            appGrid.EmptyMessage = "当前筛选没有软件记录。";
            softwareStatus.Text = String.Format("显示 {0:N0} 项。如需卸载，在 Windows 设置中搜索软件名称。", view.Count);
        }

        private async Task ScanFiles(bool automatic)
        {
            if (operation != null || refreshingDrives) return;
            if (duplicateRunning)
            {
                ShowError("正在分析重复文件，请稍候再扫描。");
                return;
            }
            if (candidates.Any(item => item.Selected) && MessageBox.Show(this, "重新扫描会清除当前勾选。继续扫描？",
                Text, MessageBoxButtons.OKCancel, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.OK) return;
            var options = new ScanOptions { Days = 1, SearchDrives = broadScan.Checked };
            options.ExtraFolders.AddRange(extraFolders);
            CancellationToken token = BeginOperation(false);
            scanSettingsChanged = false;
            activeLargeOnly = false;
            activeDuplicateOnly = false;
            duplicateAnalyzed = false;
            duplicatePaths.Clear();
            duplicateExtraBytes = 0;
            recycleInfo = null;
            candidates.Clear();
            UpdateCategories();
            RefreshFiles();
            fileGrid.EmptyMessage = "正在检测可用的本地磁盘…";
            fileStatus.Text = "正在检测可用的本地磁盘…";
            if (centerPage.Visible) centerFound.Text = "正在检测可用的本地磁盘…";
            var watch = Stopwatch.StartNew();
            var progress = new Progress<Tuple<int, int>>(value =>
            {
                if (operation != null && !runningCleanup && !token.IsCancellationRequested)
                {
                    string text = String.Format("{0} · 已检查 {1:N0} 个目录 · 找到 {2:N0} 个候选 · 用时 {3}…",
                        automatic ? "自动扫描" : "正在扫描", value.Item1, value.Item2, Elapsed(watch));
                    fileStatus.Text = text;
                    if (centerPage.Visible) centerFound.Text = text;
                }
            });
            try
            {
                drives = await Task.Run(enumerateDrives, token);
                UpdateDriveSummary();
                token.ThrowIfCancellationRequested();
                options.Drives.UnionWith(SelectedDriveLetters());
                if (options.Drives.Count == 0)
                {
                    fileGrid.EmptyMessage = "点击“扫描磁盘”检查或更改选择。";
                    fileStatus.Text = "当前没有选中的可用本地磁盘。";
                    return;
                }
                fileGrid.EmptyMessage = "正在查找符合条件的文件…";
                fileStatus.Text = String.Format("{0} {1:N0} 个本地磁盘…", automatic ? "自动扫描" : "正在扫描", options.Drives.Count);
                ScanReport result = await Task.Run(() =>
                {
                    scanner = new FileScanner(options, AppInventory.ReadProtectedLocations(token));
                    return scanner.Scan(options, token,
                        (dirs, matches) => ((IProgress<Tuple<int, int>>)progress).Report(Tuple.Create(dirs, matches)));
                });
                candidates.AddRange(result.Items.OrderByDescending(item => item.Bytes));
                UpdateCategories();
                RefreshFiles();
                fileGrid.EmptyMessage = "当前时间范围内没有候选文件。可在首页切换时间范围或添加扫描目录。";
                string status = result.Canceled ? "扫描已停止，保留已找到的结果。" :
                    result.Limited ? "部分磁盘达到候选上限，可选择单个磁盘重扫。" :
                    String.Format("{0} 个磁盘扫描完成。", options.Drives.Count);
                string errors = result.Errors > 0 ? String.Format("无法读取 {0:N0} 个位置。", result.Errors) : "";
                fileStatus.Text = String.Format("{0} · 用时 {1} · 共 {2:N0} 个候选，{3}。{4}", status, Elapsed(watch),
                    candidates.Count, SizeText(candidates.Sum(item => item.Bytes)), errors);
            }
            catch (OperationCanceledException)
            {
                fileStatus.Text = String.Format("扫描已停止 · 用时 {0}。", Elapsed(watch));
                fileGrid.EmptyMessage = "可再次开始扫描。";
            }
            catch (Exception error)
            {
                fileStatus.Text = String.Format("扫描失败 · 用时 {0}。", Elapsed(watch));
                fileGrid.EmptyMessage = "可尝试使用更小的扫描范围。";
                ShowError(error.Message);
            }
            finally
            {
                EndOperation();
                if (!IsDisposed && centerPage.Visible) RefreshRecycleInfo();
            }
        }

        private void UpdateCategories()
        {
            string previous = categories.SelectedItem as string;
            rebuildingGrid = true;
            try
            {
                categories.Items.Clear();
                categories.Items.Add("全部类别");
                categories.Items.AddRange(candidates.Select(item => item.Category).Distinct().OrderBy(name => name).Cast<object>().ToArray());
                categories.SelectedIndex = previous != null && categories.Items.Contains(previous) ? categories.Items.IndexOf(previous) : 0;
            }
            finally { rebuildingGrid = false; }
        }

        private void RefreshFiles()
        {
            string category = categories.SelectedIndex > 0 ? categories.SelectedItem as string : null;
            string query = search.Text.Trim();
            bool selectedOnly = onlySelected.Checked;
            bool filtered = category != null || query.Length > 0 || selectedOnly || activeLargeOnly ||
                activeDuplicateOnly || ageFilter != 3;
            rebuildingGrid = true;
            try
            {
                fileGrid.Rows.Clear();
                AddRows(fileGrid, candidates.Where(item =>
                    MatchesAge(item) &&
                    (!activeLargeOnly || item.Bytes >= LargeFileThreshold) &&
                    (!activeDuplicateOnly || duplicatePaths.Contains(item.Path)) &&
                    (category == null || item.Category == category) &&
                    (!selectedOnly || item.Selected) && MatchesQuery(item, query)).Select(item =>
                    MakeRow(fileGrid, item, item.Selected, item.Category, item.Bytes, item.ModifiedUtc.ToLocalTime(),
                        Path.GetFileName(item.Path))));
                ApplySort();
            }
            finally { rebuildingGrid = false; }
            if (candidates.Count > 0)
                fileGrid.EmptyMessage = fileGrid.Rows.Count == 0 && filtered ?
                    String.Format("当前时间范围（{0}）没有匹配的文件。可在首页切换为“最近 30 天”或“全部（至少 1 天）”，不需要重新扫描。", AgeShortText(ageFilter)) :
                    "当前筛选没有候选文件。可添加扫描目录。";
            UpdateFileDetails();
            UpdateSelection();
        }

        private static bool MatchesQuery(Candidate item, string query)
        {
            if (query.Length == 0) return true;
            string haystack = item.Path + " " + item.Category;
            string[] terms = query.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (string term in terms)
                if (haystack.IndexOf(term, StringComparison.OrdinalIgnoreCase) < 0) return false;
            return true;
        }

        private void ApplySort()
        {
            if (sortColumn < 1 || sortColumn >= fileGrid.Columns.Count) return;
            try
            {
                refreshingSort = true;
                fileGrid.Sort(fileGrid.Columns[sortColumn],
                    sortAscending ? ListSortDirection.Ascending : ListSortDirection.Descending);
            }
            catch (InvalidOperationException) { }
            finally { refreshingSort = false; }
        }

        private static DataGridViewRow MakeRow(DataGridView grid, object tag, params object[] cells)
        {
            var row = new DataGridViewRow { Tag = tag };
            row.CreateCells(grid, cells);
            return row;
        }

        private static void AddRows(DataGridView grid, IEnumerable<DataGridViewRow> rows)
        {
            DataGridViewRow[] array = rows.ToArray();
            if (array.Length > 0) grid.Rows.AddRange(array);
            grid.Invalidate();
        }

        private void SelectVisible(bool select)
        {
            if (operation != null) return;
            rebuildingGrid = true;
            try
            {
                if (!select) foreach (Candidate item in candidates) item.Selected = false;
                foreach (DataGridViewRow row in fileGrid.Rows)
                {
                    ((Candidate)row.Tag).Selected = select;
                    row.Cells[0].Value = select;
                }
            }
            finally { rebuildingGrid = false; }
            if (onlySelected.Checked) RefreshFiles();
            else UpdateSelection();
        }

        private void UpdateSelection()
        {
            int count = 0;
            long bytes = 0;
            foreach (Candidate item in candidates)
            {
                if (!item.Selected) continue;
                count++;
                bytes += item.Bytes;
            }
            selectedCount.Text = String.Format("已勾选 {0:N0} 个文件", count);
            selectedMetric.Text = SizeText(bytes);
            selectionSummary.Text = String.Format("已勾选 {0:N0} 个文件 · 合计 {1}", count, SizeText(bytes));
            if (count == 0)
            {
                toolTip.SetToolTip(selectionSummary, "尚未勾选文件。");
            }
            else
            {
                var groups = candidates.Where(item => item.Selected)
                    .GroupBy(item => item.Category)
                    .OrderByDescending(group => group.Sum(item => item.Bytes));
                toolTip.SetToolTip(selectionSummary, String.Join("\r\n", groups.Select(group =>
                    String.Format("{0}：{1:N0} 个 · {2}", group.Key, group.Count(),
                        SizeText(group.Sum(item => item.Bytes)))).ToArray()) + "\r\n\r\n清空回收站后释放空间。");
            }
            bool ready = operation == null && !refreshingDrives;
            recycle.Enabled = ready && !scanSettingsChanged && count > 0;
            allButton.Enabled = ready && fileGrid.Rows.Count > 0;
            noneButton.Enabled = ready && count > 0;
            scanButton.Enabled = ready;
            resetFilter.Enabled = ready;
            RefreshCenter();
        }

        private void MarkScanSettingsChanged()
        {
            if (operation == null && candidates.Count > 0)
            {
                scanSettingsChanged = true;
                fileStatus.Text = "扫描设置已更改。当前为上次结果，重新扫描后可清理。";
            }
            QueueSettingsSave();
            UpdateSelection();
        }

        private Candidate FocusedFile()
        {
            return fileGrid.CurrentRow == null ? null : fileGrid.CurrentRow.Tag as Candidate;
        }

        private void UpdateFileDetails()
        {
            if (rebuildingGrid || filePreview == null) return;
            Candidate item = FocusedFile();
            bool active = operation == null;
            filePreview.ShowFile(item, active && filePage.Visible);
            openFile.Enabled = item != null && active;
        }

        private void EditFolders()
        {
            var folderScanner = new FileScanner(new ScanOptions(), installedApps.Select(app => app.Location));
            using (var dialog = new FolderWindow(extraFolders, folderScanner))
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                var previousPaths = new HashSet<string>(extraFolders.Select(folder => folder.Path), StringComparer.OrdinalIgnoreCase);
                extraFolders.Clear();
                extraFolders.AddRange(dialog.Folders);
                folderButton.Text = extraFolders.Count == 0 ? "扫描目录" : "扫描目录 · " + extraFolders.Count;
                foreach (ScanFolder folder in extraFolders)
                    if (!previousPaths.Contains(folder.Path)) selectedDrives.Add(Char.ToUpperInvariant(folder.Path[0]));
                UpdateDriveSummary();
                MarkScanSettingsChanged();
            }
        }

        private async Task RecycleFiles()
        {
            if (duplicateRunning)
            {
                ShowError("正在分析重复文件，请稍候再清理。");
                return;
            }
            List<Candidate> picked = candidates.Where(item => item.Selected).ToList();
            if (operation != null || scanSettingsChanged || scanner == null || picked.Count == 0) return;
            string lines = String.Join("\r\n", picked.Take(4).Select(item => "• " + Path.GetFileName(item.Path)));
            if (picked.Count > 4) lines += String.Format("\r\n…另有 {0:N0} 个", picked.Count - 4);
            string note = picked.Any(item => item.Category.StartsWith("微信", StringComparison.Ordinal)) ?
                "\r\n\r\n移走微信附件后，对应的旧聊天可能无法再次打开这些文件。" : "";
            string message = String.Format("将把 {0:N0} 个文件（{1}）移入 Windows 回收站。\r\n\r\n{2}{3}\r\n\r\n在回收站可恢复文件。清空回收站后，相应空间才可能释放。",
                picked.Count, SizeText(picked.Sum(item => item.Bytes)), lines, note);
            if (MessageBox.Show(this, message, "确认移入回收站", MessageBoxButtons.OKCancel, MessageBoxIcon.Question,
                MessageBoxDefaultButton.Button2) != DialogResult.OK) return;

            DateTime cleanupStartedUtc = DateTime.UtcNow;
            CancellationToken token = BeginOperation(true);
            fileStatus.Text = "正在移入回收站…";
            IntPtr handle = Handle;
            var progress = new Progress<int>(value =>
            {
                if (operation != null && runningCleanup) fileStatus.Text = String.Format("已处理 {0:N0} / {1:N0} 个文件…", value, picked.Count);
            });
            try
            {
                Task previewRead = filePreview.PendingRead;
                if (!previewRead.IsCompleted)
                    await Task.WhenAny(previewRead, Task.Delay(1500, token));
                CleanupReport result = await RunSta(delegate
                {
                    var report = new CleanupReport();
                    for (int i = 0; i < picked.Count && !token.IsCancellationRequested; i++)
                    {
                        Candidate item = picked[i];
                        try
                        {
                            scanner.VerifyForRecycle(item);
                            RecycleBin.Send(item.Path, handle);
                            report.Moved.Add(item);
                        }
                        catch (Exception error)
                        {
                            report.Errors.Add(Path.GetFileName(item.Path) + "  —  " + error.Message);
                        }
                        if (i % 10 == 0) ((IProgress<int>)progress).Report(i + 1);
                    }
                    return report;
                });
                DateTime cleanupEndedUtc = DateTime.UtcNow;
                var moved = new HashSet<Candidate>(result.Moved);
                candidates.RemoveAll(item => moved.Contains(item));
                UpdateCategories();
                RefreshFiles();
                if (candidates.Count == 0) fileGrid.EmptyMessage = "当前列表没有候选文件。";
                string pending = token.IsCancellationRequested ? "已停止，尚有未处理文件。" : "";
                long movedBytes = result.Moved.Sum(item => item.Bytes);
                if (moved.Count > 0)
                {
                    settings.LastCleanupUtc = DateTime.UtcNow;
                    settings.LastCleanupCount = moved.Count;
                    settings.LastCleanupBytes = movedBytes;
                    if (settings.PlanDays > 0) settings.PlanNextUtc = DateTime.UtcNow.AddDays(settings.PlanDays);
                    settings.Save();
                }
                recycleInfo = null;
                fileStatus.Text = String.Format("已移入回收站 {0:N0} 个（约 {1}），跳过 {2:N0} 个。{3}", moved.Count,
                    SizeText(movedBytes), result.Errors.Count, pending);
                if (centerPage.Visible) RefreshRecycleInfo();
                if (moved.Count > 0)
                {
                    using (var done = new CleanupDoneWindow(result.Moved, movedBytes, cleanupStartedUtc,
                        cleanupEndedUtc))
                        done.ShowDialog(this);
                }
                if (result.Errors.Count > 0)
                {
                    string failures = String.Join("\r\n", result.Errors.Take(7));
                    if (result.Errors.Count > 7) failures += String.Format("\r\n…另有 {0:N0} 个。", result.Errors.Count - 7);
                    ShowError("以下文件未能移入回收站。\r\n\r\n" + failures);
                }
            }
            catch (Exception error)
            {
                fileStatus.Text = "操作中断，请重新扫描。";
                ShowError(error.Message);
            }
            finally { EndOperation(); }
        }

        internal static Task<T> RunSta<T>(Func<T> work)
        {
            var completion = new TaskCompletionSource<T>();
            var thread = new Thread(() =>
            {
                try { completion.SetResult(work()); }
                catch (Exception error) { completion.SetException(error); }
            }) { IsBackground = true };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            return completion.Task;
        }

        private CancellationToken BeginOperation(bool cleanup)
        {
            operation = new CancellationTokenSource();
            runningCleanup = cleanup;
            SetOperationUi(true);
            return operation.Token;
        }

        private void EndOperation()
        {
            operation.Dispose();
            operation = null;
            runningCleanup = false;
            SetOperationUi(false);
            if (closeAfterOperation) BeginInvoke(new Action(Close));
        }

        private void SetOperationUi(bool active)
        {
            drivePickerButton.Enabled = !active && !refreshingDrives;
            broadScan.Enabled = !active;
            fileAgeRange.Enabled = !active;
            homeAgeRange.Enabled = !active;
            folderButton.Enabled = !active && !refreshingDrives;
            categories.Enabled = !active;
            search.Enabled = !active;
            onlySelected.Enabled = !active;
            resetFilter.Enabled = !active && !refreshingDrives;
            stopButton.Enabled = active;
            fileProgress.Visible = active;
            fileGrid.Columns[0].ReadOnly = active;
            UpdateFileDetails();
            UpdateSelection();
        }

        private async Task EditDrives()
        {
            if (operation != null || refreshingDrives) return;
            var before = new HashSet<char>(SelectedDriveLetters());
            refreshingDrives = true;
            SetOperationUi(false);
            drivePickerButton.Text = "检测磁盘…";
            try
            {
                SortedDictionary<char, long?> updated = await Task.Run(enumerateDrives);
                if (IsDisposed || Disposing) return;
                drives = updated;
                using (var dialog = new DrivePicker(drives.Keys, SelectedDriveLetters()))
                {
                    if (dialog.ShowDialog(this) == DialogResult.OK)
                    {
                        selectedDrives = dialog.SelectedDrives;
                        allDrives = selectedDrives.Count > 0 && selectedDrives.SetEquals(drives.Keys);
                    }
                }
            }
            catch (Exception error)
            {
                if (!IsDisposed && !Disposing) ShowError(error.Message);
            }
            finally
            {
                refreshingDrives = false;
                if (!IsDisposed && !Disposing)
                {
                    UpdateDriveSummary();
                    if (!before.SetEquals(SelectedDriveLetters())) MarkScanSettingsChanged();
                    SetOperationUi(false);
                }
            }
        }

        private static SortedDictionary<char, long?> ReadDrives()
        {
            var available = new SortedDictionary<char, long?>();
            foreach (char letter in FileScanner.GetAvailableDrives())
            {
                long? free = null;
                try { free = new DriveInfo(letter + ":\\").AvailableFreeSpace; }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                available.Add(letter, free);
            }
            return available;
        }

        private IEnumerable<char> SelectedDriveLetters()
        {
            return drives.Keys.Where(letter => allDrives || selectedDrives.Contains(letter));
        }

        private void UpdateDriveSummary()
        {
            char[] letters = SelectedDriveLetters().ToArray();
            long?[] capacities = letters.Select(letter => drives[letter]).ToArray();
            driveMetric.Text = drives.Count == 0 ? "未检测到磁盘" : String.Format("已选 {0} / {1} 个", letters.Length, drives.Count);
            freeMetric.Text = capacities.Any(bytes => bytes.HasValue) ? SizeText(capacities.Sum(bytes => bytes ?? 0)) : "—";
            drivePickerButton.Text = allDrives ? "选择磁盘" : String.Format("选择 · {0}", letters.Length);
            string names = letters.Length == 0 ? "当前未选中可用磁盘。" :
                "已选磁盘 " + String.Join("、", letters.Select(letter => letter + ":"));
            toolTip.SetToolTip(drivePickerButton, names);
            toolTip.SetToolTip(driveMetric, names);
            toolTip.SetToolTip(freeMetric, String.Join("\r\n", letters.Select(letter => letter + ":  " +
                (drives[letter].HasValue ? SizeText(drives[letter].Value) : "暂时无法读取"))));
        }

        private void ShowError(string message)
        {
            MessageBox.Show(this, message, AppInfo.FullName, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                searchTimer.Dispose();
                settingsTimer.Dispose();
                planTimer.Dispose();
                toolTip.Dispose();
                if (trayIcon != null)
                {
                    trayIcon.Visible = false;
                    trayIcon.Dispose();
                }
                if (trayMenu != null) trayMenu.Dispose();
                if (fileMenu != null) fileMenu.Dispose();
            }
            base.Dispose(disposing);
        }

        private sealed class CleanupReport
        {
            public readonly List<Candidate> Moved = new List<Candidate>();
            public readonly List<string> Errors = new List<string>();
        }

        private enum CenterAreaKind { Category, LargeFiles, Duplicates, RecycleBin, Plan }

        private sealed class CategoryArea
        {
            public readonly string Name;
            public readonly string Description;
            public readonly Color Tint;
            public readonly CenterAreaKind Kind;

            public CategoryArea(string name, string description, Color tint,
                CenterAreaKind kind = CenterAreaKind.Category)
            {
                Name = name;
                Description = description;
                Tint = tint;
                Kind = kind;
            }
        }

        private sealed class CategoryCard
        {
            public readonly string Name;
            public readonly CenterAreaKind Kind;
            public readonly Label Metric;
            public readonly Label Selected;
            public readonly Button View;
            public readonly Button Mark;

            public CategoryCard(string name, CenterAreaKind kind, Label metric, Label selected,
                Button view, Button mark)
            {
                Name = name;
                Kind = kind;
                Metric = metric;
                Selected = selected;
                View = view;
                Mark = mark;
            }
        }

        private sealed class AreaStat
        {
            public int Count;
            public long Bytes;
            public int Selected;
            public long SelectedBytes;
        }

        private sealed class EmptyGrid : DataGridView
        {
            private string message = "";
            public string EmptyMessage
            {
                get { return message; }
                set { message = value; Invalidate(); }
            }

            protected override void OnPaint(PaintEventArgs args)
            {
                base.OnPaint(args);
                if (RowCount == 0)
                {
                    var body = new Rectangle(10, ColumnHeadersHeight, Math.Max(0, Width - 20), Math.Max(0, Height - ColumnHeadersHeight));
                    TextRenderer.DrawText(args.Graphics, EmptyMessage, Font, body, Muted,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
                }
            }
        }

        private static GraphicsPath RoundedPath(RectangleF bounds, float radius)
        {
            var path = new GraphicsPath();
            float diameter = Math.Max(2f, radius * 2f);
            if (diameter > bounds.Width) diameter = bounds.Width;
            if (diameter > bounds.Height) diameter = bounds.Height;
            path.AddArc(bounds.X, bounds.Y, diameter, diameter, 180, 90);
            path.AddArc(bounds.Right - diameter, bounds.Y, diameter, diameter, 270, 90);
            path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
            path.AddArc(bounds.X, bounds.Bottom - diameter, diameter, diameter, 90, 90);
            path.CloseFigure();
            return path;
        }

        private static Region RoundedRegion(Rectangle bounds, int radius)
        {
            var path = new GraphicsPath();
            int diameter = Math.Max(2, radius * 2);
            int x = bounds.X;
            int y = bounds.Y;
            int width = Math.Max(1, bounds.Width - 1);
            int height = Math.Max(1, bounds.Height - 1);
            if (diameter > width) diameter = width;
            if (diameter > height) diameter = height;
            path.AddArc(x, y, diameter, diameter, 180, 90);
            path.AddArc(x + width - diameter, y, diameter, diameter, 270, 90);
            path.AddArc(x + width - diameter, y + height - diameter, diameter, diameter, 0, 90);
            path.AddArc(x, y + height - diameter, diameter, diameter, 90, 90);
            path.CloseFigure();
            return new Region(path);
        }

        private sealed class CardPanel : Panel
        {
            public CardPanel()
            {
                DoubleBuffered = true;
            }

            protected override void OnResize(EventArgs args)
            {
                base.OnResize(args);
                if (Width > 4 && Height > 4) Region = RoundedRegion(ClientRectangle, 14);
            }

            protected override void OnPaintBackground(PaintEventArgs args)
            {
                if (Width <= 0 || Height <= 0) return;
                args.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                using (var path = RoundedPath(ClientRectangle, 14))
                using (var brush = new SolidBrush(BackColor))
                    args.Graphics.FillPath(brush, path);
            }
        }

        private sealed class GradientHeader : Panel
        {
            public GradientHeader()
            {
                DoubleBuffered = true;
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                    ControlStyles.UserPaint, true);
            }

            protected override void OnPaintBackground(PaintEventArgs args)
            {
                Rectangle bounds = ClientRectangle;
                if (bounds.Width <= 0 || bounds.Height <= 0) return;
                args.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                using (var brush = new LinearGradientBrush(bounds, Color.FromArgb(79, 70, 229),
                    Color.FromArgb(6, 182, 212), 12f))
                {
                    brush.InterpolationColors = new ColorBlend
                    {
                        Colors = new[] { Color.FromArgb(79, 70, 229), Color.FromArgb(124, 58, 237),
                            Color.FromArgb(6, 182, 212) },
                        Positions = new[] { 0f, 0.55f, 1f }
                    };
                    args.Graphics.FillRectangle(brush, bounds);
                }
                using (var glow = new SolidBrush(Color.FromArgb(24, 255, 255, 255)))
                    args.Graphics.FillEllipse(glow, bounds.Width - 270, -110, 380, 230);
                using (var glow = new SolidBrush(Color.FromArgb(15, 255, 255, 255)))
                    args.Graphics.FillEllipse(glow, 330, 20, 160, 70);
            }
        }

        private sealed class BrandMark : Control
        {
            protected override void OnPaint(PaintEventArgs args)
            {
                Graphics graphics = args.Graphics;
                graphics.SmoothingMode = SmoothingMode.AntiAlias;
                graphics.ScaleTransform(Width / 44f, Height / 44f);
                using (var shadowPath = RoundedPath(new RectangleF(1, 2, 42, 42), 11))
                using (var shadow = new SolidBrush(Color.FromArgb(32, 15, 23, 42)))
                    graphics.FillPath(shadow, shadowPath);
                using (var tilePath = RoundedPath(new RectangleF(0, 0, 42, 42), 11))
                using (var tile = new LinearGradientBrush(new RectangleF(0, 0, 42, 42), Accent, Cyan, 42f))
                    graphics.FillPath(tile, tilePath);
                using (var borderPath = RoundedPath(new RectangleF(0.6f, 0.6f, 40.8f, 40.8f), 10.5f))
                using (var border = new Pen(Color.FromArgb(190, 255, 255, 255), 1.1f))
                    graphics.DrawPath(border, borderPath);
                using (var drivePath = RoundedPath(new RectangleF(8.5f, 15.5f, 24f, 16f), 4f))
                using (var stroke = new Pen(Color.White, 1.9f))
                {
                    graphics.DrawPath(stroke, drivePath);
                    graphics.DrawLine(stroke, 9.5f, 26.5f, 31.5f, 26.5f);
                    graphics.DrawLine(stroke, 27.5f, 28.5f, 29.8f, 28.5f);
                    graphics.DrawLine(stroke, 13.4f, 20.5f, 27.2f, 20.5f);
                }
                using (var spark = new SolidBrush(Color.White))
                    DrawSpark(graphics, 34, 9, 5.2f, spark);
            }

            private static void DrawSpark(Graphics graphics, float cx, float cy, float radius, Brush brush)
            {
                var points = new PointF[8];
                for (int i = 0; i < 8; i++)
                {
                    double angle = -Math.PI / 2 + i * Math.PI / 4;
                    float distance = i % 2 == 0 ? radius : radius * 0.28f;
                    points[i] = new PointF(cx + (float)Math.Cos(angle) * distance,
                        cy + (float)Math.Sin(angle) * distance);
                }
                graphics.FillPolygon(brush, points);
            }
        }

        internal static string SizeText(long bytes)
        {
            string[] units = { "B", "KiB", "MiB", "GiB", "TiB", "PiB" };
            double size = bytes;
            int index = 0;
            while (size >= 1024 && index < units.Length - 1) { size /= 1024; index++; }
            return String.Format("{0} {1}", size.ToString(index == 0 ? "N0" : "0.##"), units[index]);
        }

        internal static string Elapsed(Stopwatch watch)
        {
            TimeSpan time = watch.Elapsed;
            return time.TotalHours >= 1 ?
                String.Format("{0}:{1:00}:{2:00}", (int)time.TotalHours, time.Minutes, time.Seconds) :
                String.Format("{0:00}:{1:00}", time.Minutes, time.Seconds);
        }

        internal static TableLayoutPanel Stack(int columns, int rows)
        {
            var table = new TableLayoutPanel { ColumnCount = columns, RowCount = rows, Dock = DockStyle.Fill, Margin = Padding.Empty };
            for (int i = 0; i < columns; i++) table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / columns));
            return table;
        }

        private static TableLayoutPanel PageLayout(Panel page, int[] heights)
        {
            page.Dock = DockStyle.Fill;
            page.BackColor = Paper;
            var table = Stack(1, heights.Length);
            table.Padding = new Padding(12, 9, 12, 4);
            foreach (int height in heights) table.RowStyles.Add(height < 0 ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.Absolute, height));
            page.Controls.Add(table);
            return table;
        }

        private static Control DetailRow(Label text, Button action)
        {
            var table = Stack(2, 1);
            table.ColumnStyles[0] = new ColumnStyle(SizeType.Percent, 100);
            table.ColumnStyles[1] = new ColumnStyle(SizeType.Absolute, action == null ? 1 : action.Width + 8);
            text.AutoSize = false;
            text.Dock = DockStyle.Fill;
            text.Padding = new Padding(2, 0, 9, 0);
            text.TextAlign = ContentAlignment.MiddleLeft;
            text.AutoEllipsis = true;
            table.Controls.Add(text, 0, 0);
            if (action != null)
            {
                action.Anchor = AnchorStyles.Right;
                action.Margin = Padding.Empty;
                table.Controls.Add(action, 1, 0);
            }
            return table;
        }

        private static FlowLayoutPanel Flow()
        {
            return new FlowLayoutPanel { Dock = DockStyle.Fill, Margin = Padding.Empty, WrapContents = false };
        }

        internal static Label LabelText(string text, Color color)
        {
            return new Label { Text = text, AutoSize = true, ForeColor = color, Margin = Padding.Empty };
        }

        private static Label LabelForFlow(string text)
        {
            var label = LabelText(text, Muted);
            label.Margin = new Padding(4, 8, 8, 0);
            return label;
        }

        private static CheckBox Check(string name)
        {
            return new CheckBox { Text = name, AutoSize = true, ForeColor = Ink, Margin = new Padding(8, 8, 5, 0) };
        }

        internal static Button Btn(string text, int width, bool primary)
        {
            var button = new Button { Text = text, Width = width, Height = 33, Margin = new Padding(0, 1, 7, 0),
                UseVisualStyleBackColor = false, FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand };
            EventHandler round = delegate
            {
                if (button.Width > 4 && button.Height > 4)
                    button.Region = RoundedRegion(button.ClientRectangle, 8);
            };
            button.Resize += round;
            round(button, EventArgs.Empty);
            StyleButton(button, primary);
            button.GotFocus += delegate
            {
                button.FlatAppearance.BorderSize = primary ? 1 : 2;
                button.FlatAppearance.BorderColor = primary ? Paper : Accent;
                button.Invalidate();
            };
            button.LostFocus += delegate
            {
                button.FlatAppearance.BorderSize = primary ? 0 : 1;
                button.FlatAppearance.BorderColor = primary ? Accent : Line;
                button.Invalidate();
            };
            return button;
        }

        private static void StyleButton(Button button, bool primary)
        {
            button.BackColor = primary ? Accent : Paper;
            button.ForeColor = primary ? Paper : Ink;
            button.FlatAppearance.BorderSize = primary ? 0 : 1;
            button.FlatAppearance.BorderColor = primary ? Accent : Line;
            button.FlatAppearance.MouseOverBackColor = primary ? AccentDeep : AccentPale;
            button.FlatAppearance.MouseDownBackColor = primary ? Color.FromArgb(55, 48, 163) : Color.FromArgb(224, 231, 255);
        }

        private static void SetupCombo(ComboBox box, int width, string[] items)
        {
            box.DropDownStyle = ComboBoxStyle.DropDownList;
            box.Width = width;
            box.Margin = new Padding(0, 4, 8, 0);
            box.Items.AddRange(items);
            box.SelectedIndex = 0;
        }

        private static DataGridViewTextBoxColumn Column(string label, int width, Type type)
        {
            return new DataGridViewTextBoxColumn { HeaderText = label, Width = width, ValueType = type, ReadOnly = true,
                SortMode = DataGridViewColumnSortMode.Automatic };
        }

        private static DataGridViewTextBoxColumn FillColumn(string label, Type type)
        {
            var column = Column(label, 240, type);
            column.MinimumWidth = 160;
            column.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            return column;
        }

        private static void SetupGrid(EmptyGrid grid, string accessibleName, string message)
        {
            grid.AccessibleName = accessibleName;
            grid.EmptyMessage = message;
            grid.Margin = Padding.Empty;
            grid.Dock = DockStyle.Fill;
            grid.BackgroundColor = Paper;
            grid.BorderStyle = BorderStyle.None;
            grid.GridColor = Line;
            grid.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
            grid.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
            grid.ColumnHeadersHeight = 38;
            grid.RowTemplate.Height = 32;
            grid.RowHeadersVisible = false;
            grid.EnableHeadersVisualStyles = false;
            grid.AllowUserToAddRows = false;
            grid.AllowUserToDeleteRows = false;
            grid.AllowUserToResizeRows = false;
            grid.MultiSelect = false;
            grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            grid.EditMode = DataGridViewEditMode.EditOnEnter;
            grid.ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle { BackColor = Color.FromArgb(248, 250, 252),
                ForeColor = Muted, SelectionBackColor = Color.FromArgb(248, 250, 252), SelectionForeColor = Muted,
                Padding = new Padding(6, 0, 6, 0) };
            grid.DefaultCellStyle = new DataGridViewCellStyle { BackColor = Paper, ForeColor = Ink,
                SelectionBackColor = AccentPale, SelectionForeColor = Ink, Padding = new Padding(6, 0, 6, 0) };
            grid.AlternatingRowsDefaultCellStyle.BackColor = Color.FromArgb(251, 252, 254);
        }
    }
}
