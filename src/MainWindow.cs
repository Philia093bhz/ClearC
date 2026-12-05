using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ClearC
{
    internal sealed class MainWindow : Form
    {
        private static readonly Color Navy = Color.FromArgb(20, 40, 64);
        private static readonly Color Ink = Color.FromArgb(22, 43, 63);
        private static readonly Color Muted = Color.FromArgb(78, 98, 119);
        private static readonly Color Canvas = Color.FromArgb(240, 245, 250);
        private static readonly Color Accent = Color.FromArgb(0, 101, 105);

        private readonly Label freeSpace = new Label(), capacity = new Label(), status = new Label(),
            selection = new Label(), ruleDetails = new Label(), homeSummary = new Label(), homeResult = new Label();
        private readonly ProgressBar meter = new ProgressBar(), work = new ProgressBar();
        private readonly TabControl tabs = new TabControl();
        private readonly TabPage homeTab = new TabPage(), rescueTab = new TabPage();
        private readonly Button homeRescue = MakeButton(), rescueScan = MakeButton(true), rescueSystem = MakeButton(),
            rescueStorage = MakeButton(), rescueFolders = MakeButton(), rescueAction = MakeButton();
        private readonly Label rescueHeading = new Label(), rescueInfo = new Label(), rescueDetail = new Label();
        private readonly ListView rescueList = new ListView();
        private RescueItem[] rescueItems;
        private readonly TabPage cleanupTab = new TabPage(), largeTab = new TabPage(), systemTab = new TabPage();
        private readonly ListView groups = new ListView(), large = new ListView(),
            folders = new ListView(), duplicates = new ListView();
        private readonly TabControl spaceTabs = new TabControl();
        private readonly TabPage folderPage = new TabPage(), filePage = new TabPage(), duplicatePage = new TabPage();
        private readonly Button drillDown = MakeButton(), parentFolder = MakeButton(), findDuplicates = MakeButton(true),
            duplicateDetails = MakeButton(), saveDuplicates = MakeButton();
        private readonly Label duplicateSummary = new Label();
        private readonly Button quick = MakeButton(true), deep = MakeButton(), cleanupReport = MakeButton(),
            advanced = MakeButton();
        private readonly Label quickTitle = new Label(), quickInfo = new Label(),
            deepTitle = new Label(), deepInfo = new Label();
        private readonly Button language = MakeButton(), scan = MakeButton(true), clean = MakeButton(true),
            recommended = MakeButton(), details = MakeButton(), cancel = MakeButton(),
            findLarge = MakeButton(true), openFolder = MakeButton(), saveLarge = MakeButton();
        private readonly Label largeSummary = new Label(), systemGuard = new Label();
        private readonly Button recycleQuery = MakeButton(), recycleEmpty = MakeButton(), storage = MakeButton(),
            apps = MakeButton(), diskCleanup = MakeButton(), dismAnalyze = MakeButton(), dismClean = MakeButton();
        private readonly Label[] maintenanceNotes = { new Label(), new Label(), new Label(), new Label() };
        private readonly ToolTip hints = new ToolTip();
        private bool zh = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "zh";
        private bool rebuilding, systemOnC;
        private ScanGroup[] snapshot;
        private LargeResult largeResult;
        private DuplicateResult duplicateResult;
        private CleanupResult lastCleanup;
        private long? lastSpaceChange;
        private CancellationTokenSource active;
        private bool canCancel;
        private Func<string> statusText;

        internal MainWindow()
        {
            Font = new Font("Segoe UI", 9.5f);
            BackColor = SystemInformation.HighContrast ? SystemColors.Window : Canvas;
            ForeColor = SystemInformation.HighContrast ? SystemColors.WindowText : Ink;
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96, 96);
            StartPosition = FormStartPosition.CenterScreen;
            MinimumSize = new Size(730, 560);
            ClientSize = new Size(880, 650);

            var shell = Grid(1, 3);
            shell.RowStyles.Add(new RowStyle(SizeType.Absolute, 132));
            shell.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            shell.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
            shell.Controls.Add(BuildHeader(), 0, 0);

            tabs.Dock = DockStyle.Fill;
            tabs.Margin = new Padding(16, 12, 16, 0);
            tabs.TabPages.AddRange(new[] { homeTab, rescueTab, cleanupTab, largeTab, systemTab });
            BuildHome();
            BuildRescue();
            BuildCleanup();
            BuildLarge();
            BuildSystem();
            shell.Controls.Add(tabs, 0, 1);

            var footer = Grid(3, 1);
            footer.Padding = new Padding(17, 0, 16, 0);
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 85));
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            FormatLabel(status, Muted);
            footer.Controls.Add(status, 0, 0);
            work.Dock = DockStyle.Fill;
            work.Margin = new Padding(6, 15, 6, 15);
            work.Style = ProgressBarStyle.Marquee;
            footer.Controls.Add(work, 1, 0);
            footer.Controls.Add(cancel, 2, 0);
            shell.Controls.Add(footer, 0, 2);
            Controls.Add(shell);

            language.Click += (_, e) => { zh = !zh; Translate(); };
            homeRescue.Click += (_, e) => tabs.SelectedTab = rescueTab;
            rescueScan.Click += async (_, e) => await ScanRescue();
            rescueStorage.Click += (_, e) => Launch(() => Program.OpenSettings("ms-settings:storagesense"));
            rescueSystem.Click += async (_, e) => await DiskCleanup(true);
            rescueFolders.Click += async (_, e) =>
            {
                tabs.SelectedTab = largeTab;
                spaceTabs.SelectedTab = folderPage;
                await FindLarge(Native.Drive);
            };
            rescueAction.Click += async (_, e) => await RunRescueAction();
            rescueList.SelectedIndexChanged += (_, e) => RefreshRescueSelection();
            quick.Click += async (_, e) => await AutoClean(CleanupLevel.Quick);
            deep.Click += async (_, e) => await AutoClean(CleanupLevel.Deep);
            advanced.Click += (_, e) => tabs.SelectedTab = cleanupTab;
            cleanupReport.Click += (_, e) => ShowCleanupReport();
            scan.Click += async (_, e) => await Scan();
            clean.Click += async (_, e) => await Clean();
            recommended.Click += (_, e) => SetRecommended();
            details.Click += (_, e) => ShowDetails();
            groups.DoubleClick += (_, e) => ShowDetails();
            groups.ItemChecked += (_, e) => { if (!rebuilding) UpdateButtons(); };
            groups.SelectedIndexChanged += (_, e) => { if (!rebuilding) UpdateButtons(); };
            cancel.Click += (_, e) => Stop();
            findLarge.Click += async (_, e) => await FindLarge(Native.Drive);
            drillDown.Click += async (_, e) => await DrillDown();
            folders.DoubleClick += async (_, e) => await DrillDown();
            parentFolder.Click += async (_, e) =>
            {
                if (largeResult != null && largeResult.Root.Length > Native.Drive.Length)
                    await FindLarge(Path.GetDirectoryName(largeResult.Root));
            };
            openFolder.Click += (_, e) => OpenLargeFolder();
            large.DoubleClick += (_, e) => OpenLargeFolder();
            large.SelectedIndexChanged += (_, e) => UpdateButtons();
            folders.SelectedIndexChanged += (_, e) => UpdateButtons();
            duplicates.SelectedIndexChanged += (_, e) => UpdateButtons();
            spaceTabs.SelectedIndexChanged += (_, e) => UpdateButtons();
            findDuplicates.Click += async (_, e) => await FindDuplicates();
            duplicateDetails.Click += (_, e) => ShowDuplicates();
            duplicates.DoubleClick += (_, e) => ShowDuplicates();
            saveLarge.Click += (_, e) => SaveText("ClearC-space.txt", LargeLines);
            saveDuplicates.Click += (_, e) => SaveText("ClearC-duplicates.txt", DuplicateLines);
            recycleQuery.Click += async (_, e) => await QueryRecycle();
            recycleEmpty.Click += (_, e) => EmptyRecycle();
            storage.Click += (_, e) => Launch(() => Program.OpenSettings("ms-settings:storagesense"));
            apps.Click += (_, e) => Launch(() => Program.OpenSettings("ms-settings:appsfeatures"));
            diskCleanup.Click += async (_, e) => await DiskCleanup(false);
            dismAnalyze.Click += (_, e) => AnalyzeComponents();
            dismClean.Click += async (_, e) => await CleanComponents();

            systemOnC = Native.OnDrive(Native.WindowsDirectory());
            statusText = () => T("就绪", "Ready");
            Translate();
            Shown += (_, e) =>
            {
                ulong total, free;
                if (Native.Space(out total, out free) && total > 0 && SpaceRescue.IsLow(free))
                    tabs.SelectedTab = rescueTab;
                RefreshSpace();
            };
            Activated += (_, e) => RefreshSpace();
            FormClosing += (_, e) =>
            {
                if (active == null) return;
                e.Cancel = true;
                if (canCancel) Stop();
            };
        }

        private string T(string chinese, string english) { return zh ? chinese : english; }
        private string NameOf(Rule rule) { return T(rule.Zh, rule.En); }
        private string Explain(Rule rule) { return T(rule.ZhDetails, rule.EnDetails); }

        private static TableLayoutPanel Grid(int cols, int rows)
        {
            return new TableLayoutPanel { Dock = DockStyle.Fill, Margin = Padding.Empty, ColumnCount = cols, RowCount = rows };
        }

        private static Button MakeButton(bool primary = false)
        {
            var button = new Button
            {
                AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Padding = new Padding(10, 3, 10, 3), Margin = new Padding(0, 4, 8, 4),
                MinimumSize = new Size(64, 31), Anchor = AnchorStyles.Left
            };
            if (primary && !SystemInformation.HighContrast)
            {
                button.BackColor = Accent;
                button.ForeColor = Color.White;
                button.FlatStyle = FlatStyle.Flat;
                button.FlatAppearance.BorderSize = 0;
            }
            return button;
        }

        private static void FormatLabel(Label label, Color color)
        {
            label.Dock = DockStyle.Fill;
            label.AutoEllipsis = true;
            label.TextAlign = ContentAlignment.MiddleLeft;
            label.ForeColor = SystemInformation.HighContrast ? SystemColors.ControlText : color;
        }

        private Control BuildHeader()
        {
            var panel = Grid(3, 3);
            panel.Padding = new Padding(23, 10, 16, 10);
            panel.BackColor = SystemInformation.HighContrast ? SystemColors.Control : Navy;
            panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 57));
            panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 43));
            panel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 62));
            panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 27));
            panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            var brand = new Label { Text = "ClearC", Font = new Font("Segoe UI", 22, FontStyle.Bold) };
            var path = new Label { Text = @"C:\" };
            FormatLabel(brand, Color.White);
            FormatLabel(path, Color.FromArgb(200, 222, 239));
            FormatLabel(freeSpace, Color.White);
            FormatLabel(capacity, Color.FromArgb(200, 222, 239));
            freeSpace.Font = new Font("Segoe UI", 17, FontStyle.Bold);
            meter.Dock = DockStyle.Fill;
            meter.Margin = new Padding(3, 5, 12, 5);
            panel.Controls.Add(brand, 0, 0);
            panel.Controls.Add(path, 0, 1);
            panel.Controls.Add(freeSpace, 1, 0);
            panel.Controls.Add(capacity, 1, 1);
            panel.Controls.Add(meter, 1, 2);
            language.BackColor = SystemColors.Control;
            language.ForeColor = SystemColors.ControlText;
            language.UseVisualStyleBackColor = false;
            panel.Controls.Add(language, 2, 0);
            return panel;
        }

        private static FlowLayoutPanel Bar(params Control[] controls)
        {
            var bar = new FlowLayoutPanel { Dock = DockStyle.Fill, Margin = Padding.Empty, WrapContents = true, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink };
            bar.Controls.AddRange(controls);
            return bar;
        }

        private static void FormatList(ListView list, params int[] widths)
        {
            list.Dock = DockStyle.Fill;
            list.FullRowSelect = true;
            list.MultiSelect = false;
            list.HideSelection = false;
            list.View = View.Details;
            list.HeaderStyle = ColumnHeaderStyle.Nonclickable;
            foreach (int width in widths) list.Columns.Add("", width);
        }

        private void BuildHome()
        {
            var body = Grid(2, 5);
            body.Padding = new Padding(16);
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            body.RowStyles.Add(new RowStyle(SizeType.Absolute, 45));
            body.RowStyles.Add(new RowStyle(SizeType.Absolute, 181));
            body.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
            body.RowStyles.Add(new RowStyle(SizeType.Absolute, 56));
            body.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            FormatLabel(homeSummary, Ink);
            homeSummary.Font = new Font("Segoe UI", 15, FontStyle.Bold);
            body.Controls.Add(homeSummary, 0, 0);
            body.SetColumnSpan(homeSummary, 2);
            body.Controls.Add(HomeCard(quickTitle, quickInfo, quick), 0, 1);
            body.Controls.Add(HomeCard(deepTitle, deepInfo, deep), 1, 1);
            var tools = Bar(homeRescue, advanced, cleanupReport);
            body.Controls.Add(tools, 0, 2);
            body.SetColumnSpan(tools, 2);
            FormatLabel(homeResult, Muted);
            body.Controls.Add(homeResult, 0, 3);
            body.SetColumnSpan(homeResult, 2);
            homeTab.Controls.Add(body);
        }

        private void BuildRescue()
        {
            var body = Grid(1, 6);
            body.Padding = new Padding(13);
            body.RowStyles.Add(new RowStyle(SizeType.Absolute, 41));
            body.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            body.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
            body.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            body.RowStyles.Add(new RowStyle(SizeType.Absolute, 43));
            body.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            FormatLabel(rescueHeading, Ink);
            rescueHeading.Font = new Font("Segoe UI", 15, FontStyle.Bold);
            FormatLabel(rescueInfo, Muted);
            FormatLabel(rescueDetail, Muted);
            FormatList(rescueList, 245, 130, 210);
            body.Controls.Add(rescueHeading, 0, 0);
            body.Controls.Add(Bar(rescueSystem, rescueStorage, rescueFolders, rescueScan), 0, 1);
            body.Controls.Add(rescueInfo, 0, 2);
            body.Controls.Add(rescueList, 0, 3);
            body.Controls.Add(rescueDetail, 0, 4);
            body.Controls.Add(Bar(rescueAction), 0, 5);
            rescueTab.Controls.Add(body);
        }

        private string RescueName(RescueTarget target)
        {
            switch (target)
            {
                case RescueTarget.RecycleBin: return T("C 盘回收站", "C: Recycle Bin");
                case RescueTarget.PreviousWindows: return T("旧版 Windows 安装", "Previous Windows installation");
                case RescueTarget.UpdateDownloads: return T("Windows 更新下载", "Windows Update downloads");
                case RescueTarget.ErrorReports: return T("Windows 错误报告", "Windows Error Reporting");
                case RescueTarget.Installer: return T("Windows Installer 缓存", "Windows Installer cache");
                case RescueTarget.Hibernation: return T("休眠文件", "Hibernation file");
                case RescueTarget.Paging: return T("分页文件", "Page file");
                default: return T("交换文件", "Swap file");
            }
        }

        private string RescueGuidance(RescueTarget target)
        {
            switch (target)
            {
                case RescueTarget.RecycleBin:
                    return T("由 Windows 显示清空确认。请先核对回收站里还需要的文件。", "Windows confirms before emptying the bin. Review what you still need first.");
                case RescueTarget.PreviousWindows:
                    return T("由 Windows 清理旧安装。删除后将失去返回上一个 Windows 版本的选项。", "Use Windows to remove the old installation. This removes the option to go back to the previous Windows version.");
                case RescueTarget.UpdateDownloads:
                    return T("目录体积只用于诊断。可回收的更新、组件和传递优化项以 Windows 清理界面为准。", "The directory size is diagnostic. Windows cleanup determines which updates, components and delivery files can be removed.");
                case RescueTarget.ErrorReports:
                    return T("使用 Windows 清理可处理系统识别出的错误报告。需要排查蓝屏或崩溃时可保留。", "Windows cleanup can remove eligible error reports. Keep them when diagnosing crashes.");
                case RescueTarget.Installer:
                    return T("安装程序会用这个缓存修复、更新和卸载应用，应由 Windows 和应用安装程序维护。", "Installers use this cache to repair, update and uninstall apps. Leave it under Windows and installer management.");
                case RescueTarget.Hibernation:
                    return T("由 Windows 管理。改变休眠配置会影响休眠和快速启动。", "Managed by Windows. Changing the hibernation configuration affects hibernation and Fast Startup.");
                default:
                    return T("由 Windows 管理，供虚拟内存和系统功能使用。", "Managed by Windows for virtual memory and system functions.");
            }
        }

        private void RenderRescue()
        {
            var previous = rescueList.SelectedItems.Count == 1 ? (RescueItem)rescueList.SelectedItems[0].Tag : null;
            rescueList.BeginUpdate();
            try
            {
                rescueList.Items.Clear();
                if (rescueItems == null) return;
                foreach (RescueItem item in rescueItems)
                {
                    string size = item.State == RescueState.Measured || item.State == RescueState.Partial ? Bytes(item.Bytes) : "—";
                    string state;
                    switch (item.State)
                    {
                        case RescueState.Measured: state = T("已读取", "Measured"); break;
                        case RescueState.Partial: state = string.Format(T("部分可读，跳过 {0:N0} 项", "Partial, {0:N0} skipped"), item.Skips); break;
                        case RescueState.Missing: state = T("未发现", "Not found"); break;
                        default: state = T("无法读取或验证", "Unavailable"); break;
                    }
                    var row = new ListViewItem(new[] { RescueName(item.Target), size, state }) { Tag = item };
                    rescueList.Items.Add(row);
                    if (previous != null && previous.Target == item.Target) row.Selected = true;
                }
            }
            finally { rescueList.EndUpdate(); RefreshRescueSelection(); }
        }

        private RescueItem SelectedRescue()
        {
            return rescueList.SelectedItems.Count == 1 ? (RescueItem)rescueList.SelectedItems[0].Tag : null;
        }

        private void RefreshRescueSelection()
        {
            RescueItem item = SelectedRescue();
            bool recycle = item != null && item.Target == RescueTarget.RecycleBin;
            bool windows = item != null && (item.Target == RescueTarget.PreviousWindows
                || item.Target == RescueTarget.UpdateDownloads || item.Target == RescueTarget.ErrorReports);
            rescueAction.Enabled = active == null && (windows || recycle && (item.State != RescueState.Measured || item.Bytes > 0));
            rescueAction.Text = recycle ? T("清空 C 盘回收站", "Empty C: Recycle Bin")
                : T("打开所选项的清理入口", "Open cleanup for selected item");
            rescueDetail.Text = item == null
                ? T("系统清理选项及可回收空间由 Windows 计算。目录体积可能包含系统需要的文件。", "Windows determines eligible system cleanup. Directory sizes include files the system may still need.")
                : RescueGuidance(item.Target);
            hints.SetToolTip(rescueDetail, item == null ? rescueDetail.Text : item.Path + Environment.NewLine + rescueDetail.Text);
        }

        private async Task RunRescueAction()
        {
            RescueItem item = SelectedRescue();
            if (item == null || !rescueAction.Enabled) return;
            if (item.Target == RescueTarget.RecycleBin) EmptyRecycle();
            else await DiskCleanup(true);
        }

        private async Task ScanRescue()
        {
            SetStatus(() => T("正在读取主要的系统占用…", "Inspecting major Windows storage locations…"));
            IProgress<RescueTarget> progress = new Progress<RescueTarget>(target =>
            {
                if (active != null && !active.IsCancellationRequested)
                    SetStatus(() => string.Format(T("正在统计：{0}", "Inspecting: {0}"), RescueName(target)));
            });
            await Run(token => SpaceRescue.Inspect(token, progress.Report), result =>
            {
                rescueItems = result;
                RenderRescue();
                SetStatus(() => T("系统占用统计完成。", "Windows storage inspection complete."));
            });
        }

        private static Control HomeCard(Label title, Label description, Button action)
        {
            var card = Grid(1, 3);
            card.Margin = new Padding(0, 0, 9, 9);
            card.Padding = new Padding(12, 5, 12, 6);
            card.BackColor = SystemInformation.HighContrast ? SystemColors.Control : Canvas;
            card.RowStyles.Add(new RowStyle(SizeType.Absolute, 41));
            card.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            card.RowStyles.Add(new RowStyle(SizeType.Absolute, 43));
            FormatLabel(title, Ink);
            title.Font = new Font("Segoe UI", 12, FontStyle.Bold);
            FormatLabel(description, Muted);
            description.TextAlign = ContentAlignment.TopLeft;
            card.Controls.Add(title, 0, 0);
            card.Controls.Add(description, 0, 1);
            card.Controls.Add(action, 0, 2);
            return card;
        }

        private void BuildCleanup()
        {
            var body = Grid(1, 4);
            body.Padding = new Padding(13);
            body.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            body.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            body.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
            body.RowStyles.Add(new RowStyle(SizeType.Absolute, 31));
            body.Controls.Add(Bar(scan, recommended, details, clean), 0, 0);
            FormatList(groups, 286, 140, 113, 136);
            groups.CheckBoxes = true;
            body.Controls.Add(groups, 0, 1);
            FormatLabel(ruleDetails, Muted);
            FormatLabel(selection, Ink);
            body.Controls.Add(ruleDetails, 0, 2);
            body.Controls.Add(selection, 0, 3);
            cleanupTab.Controls.Add(body);
        }

        private void BuildLarge()
        {
            var body = Grid(1, 4);
            body.Padding = new Padding(13);
            body.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            body.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            body.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            body.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
            body.Controls.Add(Bar(findLarge, drillDown, parentFolder, openFolder, saveLarge), 0, 0);

            spaceTabs.Dock = DockStyle.Fill;
            FormatList(folders, 310, 110, 160);
            folders.OwnerDraw = true;
            folders.DrawColumnHeader += (_, e) => e.DrawDefault = true;
            folders.DrawSubItem += DrawFolderShare;
            FormatList(large, 116, 575);
            FormatList(duplicates, 75, 110, 135, 348);
            folderPage.Controls.Add(folders);
            filePage.Controls.Add(large);
            duplicatePage.Controls.Add(duplicates);
            spaceTabs.TabPages.AddRange(new[] { folderPage, filePage, duplicatePage });
            body.Controls.Add(spaceTabs, 0, 1);
            duplicateToolbar = Bar(findDuplicates, duplicateDetails, saveDuplicates);
            body.Controls.Add(duplicateToolbar, 0, 2);

            var summaries = new Panel { Dock = DockStyle.Fill };
            FormatLabel(largeSummary, Muted);
            FormatLabel(duplicateSummary, Muted);
            summaries.Controls.Add(largeSummary);
            summaries.Controls.Add(duplicateSummary);
            body.Controls.Add(summaries, 0, 3);
            largeTab.Controls.Add(body);
        }

        private FlowLayoutPanel duplicateToolbar;

        private void DrawFolderShare(object sender, DrawListViewSubItemEventArgs e)
        {
            if (e.ColumnIndex != 2 || SystemInformation.HighContrast)
            {
                e.DrawDefault = true;
                return;
            }
            e.DrawBackground();
            var entry = (LargeFile)e.Item.Tag;
            double share = largeResult == null || largeResult.TotalBytes == 0 ? 0.0
                : (double)entry.Size / largeResult.TotalBytes;
            int span = Math.Max(0, e.Bounds.Width - 62);
            var track = new Rectangle(e.Bounds.Left + 6, e.Bounds.Top + (e.Bounds.Height - 8) / 2, span, 8);
            using (var background = new SolidBrush(Color.FromArgb(212, 228, 236)))
            using (var bar = new SolidBrush(Accent))
            {
                e.Graphics.FillRectangle(background, track);
                track.Width = (int)(track.Width * share);
                e.Graphics.FillRectangle(bar, track);
            }
            var text = new Rectangle(e.Bounds.Right - 50, e.Bounds.Top, 46, e.Bounds.Height);
            TextRenderer.DrawText(e.Graphics, e.SubItem.Text, folders.Font, text, Ink,
                TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }

        private void BuildSystem()
        {
            var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(13) };
            var body = Grid(1, 9);
            body.Dock = DockStyle.Top;
            body.AutoSize = true;
            body.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            body.Controls.Add(Bar(recycleQuery, recycleEmpty), 0, 0);
            body.Controls.Add(Bar(storage, apps), 0, 2);
            body.Controls.Add(Bar(diskCleanup), 0, 4);
            body.Controls.Add(Bar(dismAnalyze, dismClean), 0, 6);
            for (int i = 0; i < maintenanceNotes.Length; i++)
            {
                body.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                body.RowStyles.Add(new RowStyle(SizeType.Absolute, 39));
                FormatLabel(maintenanceNotes[i], Muted);
                maintenanceNotes[i].Height = 39;
                body.Controls.Add(maintenanceNotes[i], 0, i * 2 + 1);
            }
            body.RowStyles.Add(new RowStyle(SizeType.Absolute, 35));
            FormatLabel(systemGuard, Muted);
            systemGuard.Height = 35;
            body.Controls.Add(systemGuard, 0, 8);
            scroll.Controls.Add(body);
            systemTab.Controls.Add(scroll);
        }

        private void Translate()
        {
            Text = T("ClearC · C 盘清理", "ClearC · C: drive cleanup");
            language.Text = T("English", "简体中文");
            homeTab.Text = T("首页", "Home");
            rescueTab.Text = T("空间救急", "Space rescue");
            homeRescue.Text = T("空间救急", "Space rescue");
            rescueSystem.Text = T("清理系统文件", "Clean system files");
            rescueStorage.Text = T("Windows 存储设置", "Windows Storage");
            rescueFolders.Text = T("查找最大目录", "Find largest folders");
            rescueScan.Text = T("检查系统占用", "Inspect system storage");
            rescueInfo.Text = T("先查 Windows 清理项目；若可回收空间不多，打开大目录视图定位占用。", "Check Windows cleanup first. Use the folder view to locate large storage consumers.");
            rescueList.Columns[0].Text = T("项目", "Item");
            rescueList.Columns[1].Text = T("已读取体积", "Measured size");
            rescueList.Columns[2].Text = T("状态", "Status");
            RenderRescue();
            cleanupTab.Text = T("高级清理", "Advanced cleanup");
            homeSummary.Text = T("清理 C 盘", "Clean your C: drive");
            quickTitle.Text = T("日常清理", "Routine cleanup");
            deepTitle.Text = T("深度清理", "Deep cleanup");
            quickInfo.Text = T("自动扫描并永久删除符合保留规则的用户临时文件和浏览器缓存。点击即开始。",
                "Scans and permanently removes aged user temporary files and browser caches in one step.");
            deepInfo.Text = T("在日常清理基础上加入应用缓存、缩略图、着色器和开发工具下载缓存。扫描后确认一次。",
                "Adds app, thumbnail, shader and developer download caches. Review one summary before cleanup.");
            quick.Text = T("一键清理", "Clean now");
            deep.Text = T("扫描深度清理", "Scan for deep cleanup");
            advanced.Text = T("打开高级清理", "Open advanced cleanup");
            cleanupReport.Text = T("查看上次清理报告", "View last cleanup report");
            homeResult.Text = lastCleanup == null ? "" : CleanupSummary(lastCleanup, lastSpaceChange);
            largeTab.Text = T("空间分析", "Space analyzer");
            folderPage.Text = T("目录体积", "Folders");
            filePage.Text = T("大文件", "Large files");
            duplicatePage.Text = T("重复文件", "Duplicates");
            systemTab.Text = T("系统工具", "Windows tools");
            scan.Text = T("扫描 C 盘", "Scan C:");
            recommended.Text = T("选中推荐项", "Select recommended");
            details.Text = T("预览文件", "Preview files");
            clean.Text = T("清理所选", "Clean selected");
            cancel.Text = T("停止", "Stop");
            groups.Columns[0].Text = T("清理项目", "Category");
            groups.Columns[1].Text = T("文件数", "Files");
            groups.Columns[2].Text = T("预计大小", "Estimated size");
            groups.Columns[3].Text = T("扫描跳过", "Scan skips");
            large.Columns[0].Text = T("大小", "Size");
            large.Columns[1].Text = T("文件路径", "File path");
            folders.Columns[0].Text = T("文件夹", "Folder");
            folders.Columns[1].Text = T("逻辑大小", "Logical size");
            folders.Columns[2].Text = T("已扫描空间占比", "Share of scanned data");
            duplicates.Columns[0].Text = T("份数", "Copies");
            duplicates.Columns[1].Text = T("单份大小", "Each");
            duplicates.Columns[2].Text = T("重复体积", "Extra bytes");
            duplicates.Columns[3].Text = T("第一个文件", "First file");
            findLarge.Text = T("扫描 C 盘空间", "Analyze C:");
            drillDown.Text = T("分析选中目录", "Analyze folder");
            parentFolder.Text = T("上一级", "Parent folder");
            findDuplicates.Text = T("选择目录并查重", "Choose folder and find duplicates");
            duplicateDetails.Text = T("查看重复组", "View group");
            saveDuplicates.Text = T("导出重复清单", "Export duplicate list");
            openFolder.Text = T("打开所在文件夹", "Open containing folder");
            saveLarge.Text = T("导出清单", "Export list");
            recycleQuery.Text = T("查看 C 盘回收站", "Check C: Recycle Bin");
            recycleEmpty.Text = T("清空 C 盘回收站", "Empty C: Recycle Bin");
            storage.Text = T("存储设置", "Storage settings");
            apps.Text = T("已安装的应用", "Installed apps");
            diskCleanup.Text = T("Windows 磁盘清理", "Windows Disk Cleanup");
            dismAnalyze.Text = T("分析组件存储", "Analyze component store");
            dismClean.Text = T("清理旧组件", "Clean superseded components");
            maintenanceNotes[0].Text = T("由 Windows 显示清空确认，操作仅针对 C 盘回收站。", "Windows asks for confirmation before emptying the C: Recycle Bin.");
            maintenanceNotes[1].Text = T("在 Windows 设置中查看占用情况、临时文件和可卸载应用。", "Review storage use, temporary files and removable apps in Windows Settings.");
            maintenanceNotes[2].Text = T("在磁盘清理中点击「清理系统文件」，查看更新、传递优化和旧安装等可用选项。", "Choose Clean up system files in Disk Cleanup for update, Delivery Optimization and prior installation options.");
            maintenanceNotes[3].Text = T("通过 DISM 维护当前系统组件。需要管理员授权，可能需要数分钟。", "Service the running Windows component store via DISM. Administrator approval is required.");
            systemGuard.Text = systemOnC ? "" : T("当前 Windows 不在 C 盘，DISM 入口已停用。", "DISM actions are unavailable because Windows is on another drive.");
            status.Text = statusText();
            RenderLargeSummary();
            RenderDuplicateSummary();
            var selected = groups.SelectedIndices.Count == 0 ? -1 : groups.SelectedIndices[0];
            var checkedRows = groups.Items.Cast<ListViewItem>().Select(item => item.Checked).ToArray();
            RenderGroups(checkedRows, selected);
            RefreshSpace();
        }

        private static string Bytes(long bytes)
        {
            double amount = bytes;
            string[] units = { "B", "KiB", "MiB", "GiB", "TiB", "PiB" };
            int unit = 0;
            while (Math.Abs(amount) >= 1024 && unit < units.Length - 1) { amount /= 1024; unit++; }
            return amount.ToString(unit == 0 ? "N0" : "0.##", CultureInfo.CurrentCulture) + " " + units[unit];
        }

        private void RefreshSpace()
        {
            ulong total, free;
            if (!Native.Space(out total, out free) || total == 0)
            {
                freeSpace.Text = T("C 盘不可用", "C: unavailable");
                capacity.Text = "";
                meter.Value = 0;
                rescueHeading.Text = T("C 盘当前不可用", "C: is unavailable");
                return;
            }
            freeSpace.Text = string.Format(T("可用 {0}", "{0} free"), Bytes((long)free));
            rescueHeading.Text = string.Format(SpaceRescue.IsLow(free)
                ? T("C 盘空间不足 · 剩余 {0}", "Low disk space · {0} free")
                : T("C 盘剩余 {0}", "C: has {0} free"), Bytes((long)free));
            capacity.Text = string.Format(T("总容量 {0}", "{0} total"), Bytes((long)total));
            meter.Value = (int)Math.Max(0, Math.Min(100, 100 - 100.0 * free / total));
            meter.AccessibleName = T("C 盘已用容量", "C: space used");
        }

        private void SetStatus(Func<string> format)
        {
            statusText = format;
            status.Text = format();
            hints.SetToolTip(status, status.Text);
        }

        private void RenderGroups(bool[] checks = null, int selected = -1)
        {
            rebuilding = true;
            groups.BeginUpdate();
            try
            {
                groups.Items.Clear();
                if (snapshot != null)
                {
                    for (int i = 0; i < snapshot.Length; i++)
                    {
                        ScanGroup group = snapshot[i];
                        var row = new ListViewItem(new[] { NameOf(group.Rule),
                            group.Files.Count.ToString("N0") + (group.Limited ? "+" : ""),
                            Bytes(group.Bytes), group.Skipped.ToString("N0") });
                        row.Tag = group;
                        row.Checked = group.Files.Count > 0 && (checks != null && i < checks.Length ? checks[i] : group.Rule.Level == CleanupLevel.Quick);
                        groups.Items.Add(row);
                    }
                    if (groups.Items.Count > 0) groups.Items[Math.Max(0, Math.Min(selected, groups.Items.Count - 1))].Selected = true;
                }
            }
            finally { groups.EndUpdate(); rebuilding = false; }
            UpdateButtons();
        }

        private ScanGroup SelectedGroup()
        {
            return groups.SelectedItems.Count == 1 ? (ScanGroup)groups.SelectedItems[0].Tag : null;
        }

        private ScanGroup[] CheckedGroups()
        {
            return groups.CheckedItems.Cast<ListViewItem>().Select(item => (ScanGroup)item.Tag)
                .Where(group => group.Files.Count > 0).ToArray();
        }

        private void SetRecommended()
        {
            rebuilding = true;
            foreach (ListViewItem item in groups.Items)
            {
                var group = (ScanGroup)item.Tag;
                item.Checked = group.Rule.Level == CleanupLevel.Quick && group.Files.Count > 0;
            }
            rebuilding = false;
            UpdateButtons();
        }

        private void UpdateButtons()
        {
            bool idle = active == null;
            var chosen = CheckedGroups();
            ScanGroup group = SelectedGroup();
            quick.Enabled = deep.Enabled = advanced.Enabled = idle;
            homeRescue.Enabled = rescueSystem.Enabled = rescueScan.Enabled = rescueStorage.Enabled = rescueFolders.Enabled = rescueList.Enabled = idle;
            RefreshRescueSelection();
            cleanupReport.Enabled = idle && lastCleanup != null;
            scan.Enabled = findLarge.Enabled = recycleQuery.Enabled = recycleEmpty.Enabled = storage.Enabled = apps.Enabled =
                diskCleanup.Enabled = language.Enabled = idle;
            dismAnalyze.Enabled = dismClean.Enabled = idle && systemOnC;
            recommended.Enabled = idle && snapshot != null;
            details.Enabled = idle && group != null;
            clean.Enabled = idle && chosen.Length > 0;
            bool showingDuplicates = spaceTabs.SelectedTab == duplicatePage;
            bool showingFolders = spaceTabs.SelectedTab == folderPage;
            findLarge.Visible = saveLarge.Visible = !showingDuplicates;
            openFolder.Visible = spaceTabs.SelectedTab == filePage;
            drillDown.Visible = showingFolders;
            parentFolder.Visible = !showingDuplicates;
            duplicateToolbar.Visible = duplicateSummary.Visible = showingDuplicates;
            largeSummary.Visible = !showingDuplicates;
            drillDown.Enabled = idle && showingFolders && folders.SelectedItems.Count == 1
                && largeResult != null && ((LargeFile)folders.SelectedItems[0].Tag).Path != largeResult.Root;
            parentFolder.Enabled = idle && largeResult != null && largeResult.Root.Length > Native.Drive.Length;
            openFolder.Enabled = idle && large.SelectedItems.Count == 1;
            saveLarge.Enabled = idle && largeResult != null;
            findDuplicates.Enabled = idle;
            duplicateDetails.Enabled = idle && duplicates.SelectedItems.Count == 1;
            saveDuplicates.Enabled = idle && duplicateResult != null;
            groups.Enabled = large.Enabled = folders.Enabled = duplicates.Enabled = idle;
            cancel.Visible = work.Visible = !idle;
            cancel.Enabled = !idle && canCancel && !active.IsCancellationRequested;
            ruleDetails.Text = group == null
                ? T("扫描只检查预设的 C 盘临时文件和缓存目录。", "Scanning checks predefined temporary and cache paths on C:.")
                : Explain(group.Rule) + (group.Limited
                    ? T(" 达到本次扫描上限，清理后可再次扫描。", " The scan limit was reached. Rescan after cleanup.") : "");
            hints.SetToolTip(ruleDetails, ruleDetails.Text);
            selection.Text = string.Format(T("已选 {0:N0} 个文件 · 预计 {1}", "{0:N0} files selected · {1} estimated"),
                chosen.Sum(item => item.Files.Count), Bytes(chosen.Sum(item => item.Bytes)));
        }

        private async Task Run<TValue>(Func<CancellationToken, TValue> action, Action<TValue> complete, bool stoppable = true)
        {
            if (active != null) return;
            using (var operation = new CancellationTokenSource())
            {
                active = operation;
                canCancel = stoppable;
                UpdateButtons();
                try { complete(await Task.Run(() => action(operation.Token))); }
                catch (OperationCanceledException) { SetStatus(() => T("操作已停止。", "Operation stopped.")); }
                catch (Win32Exception error) when (error.NativeErrorCode == 1223)
                { SetStatus(() => T("已取消管理员授权。", "Administrator approval was cancelled.")); }
                catch (Exception error) { ShowError(error); }
                finally
                {
                    active = null;
                    UpdateButtons();
                    RefreshSpace();
                }
            }
        }

        private void Stop()
        {
            if (active == null || !canCancel) return;
            active.Cancel();
            SetStatus(() => T("正在停止…", "Stopping…"));
            UpdateButtons();
        }

        private IProgress<Rule> ScanProgress()
        {
            SetStatus(() => T("正在查找清理目录…", "Locating cleanup folders…"));
            return new Progress<Rule>(rule =>
            {
                if (active != null && !active.IsCancellationRequested)
                    SetStatus(() => string.Format(T("正在扫描：{0}", "Scanning: {0}"), NameOf(rule)));
            });
        }

        private async Task Scan()
        {
            InvalidateScan();
            var progress = ScanProgress();
            await Run(token => ScanEngine.Scan(Rules.Load(), token, progress.Report), result =>
            {
                snapshot = result;
                RenderGroups();
                int skips = result.Sum(group => group.Skipped);
                SetStatus(() => string.Format(T("扫描完成。共跳过 {0:N0} 个文件或目录。", "Scan complete. Skipped {0:N0} files or folders."), skips));
            });
        }

        private async Task AutoClean(CleanupLevel level)
        {
            InvalidateScan();
            var progress = ScanProgress();
            ScanGroup[] chosen = null;
            await Run(token => ScanEngine.Scan(Rules.ForLevel(Rules.Load(), level), token, progress.Report),
                result => chosen = result);
            if (chosen == null) return;

            if (!chosen.Any(group => group.Files.Count > 0))
            {
                int skips = chosen.Sum(group => group.Skipped);
                SetStatus(() => string.Format(T("没有可清理的文件。扫描跳过 {0:N0} 项。", "No eligible files found. Scan skips: {0:N0}."), skips));
                homeResult.Text = status.Text;
                return;
            }
            if (level == CleanupLevel.Deep && !ConfirmCleanup(chosen))
            {
                SetStatus(() => T("已取消深度清理。", "Deep cleanup cancelled."));
                return;
            }
            await ExecuteCleanup(chosen, false);
        }

        private bool ConfirmCleanup(ScanGroup[] chosen)
        {
            var scheduled = chosen.Where(group => group.Files.Count > 0).ToArray();
            int count = scheduled.Sum(group => group.Files.Count);
            long bytes = scheduled.Sum(group => group.Bytes);
            string list = string.Join(Environment.NewLine, scheduled.Select(group =>
                "• " + NameOf(group.Rule) + " · " + Bytes(group.Bytes)));
            return Confirm(string.Format(T("永久清理 {0:N0} 个已扫描文件（预计 {1}）？\n\n{2}",
                "Permanently clean {0:N0} scanned files (estimated {1})?\n\n{2}"), count, Bytes(bytes), list));
        }

        private async Task Clean()
        {
            ScanGroup[] chosen = CheckedGroups();
            if (chosen.Length > 0 && ConfirmCleanup(chosen)) await ExecuteCleanup(chosen, true);
        }

        private async Task ExecuteCleanup(ScanGroup[] chosen, bool openReport)
        {
            int count = chosen.Sum(group => group.Files.Count);
            ulong total, before;
            bool haveSpace = Native.Space(out total, out before);
            SetStatus(() => T("正在核对并清理文件…", "Verifying and cleaning files…"));
            var progress = new Progress<int>(done =>
            {
                if (active != null && !active.IsCancellationRequested)
                    SetStatus(() => string.Format(T("已处理 {0:N0} / {1:N0} 个文件…", "Processed {0:N0} / {1:N0} files…"), done, count));
            });
            await Run(token => ScanEngine.Clean(chosen, token, ((IProgress<int>)progress).Report), result =>
            {
                InvalidateScan();
                lastCleanup = result;
                ulong currentTotal, after;
                lastSpaceChange = haveSpace && Native.Space(out currentTotal, out after)
                    ? (long?)((long)after - (long)before) : null;
                homeResult.Text = CleanupSummary(result, lastSpaceChange);
                SetStatus(() => CleanupSummary(result, lastSpaceChange).Replace(Environment.NewLine, " "));
                if (openReport) ShowCleanupReport();
            });
        }

        private string CleanupSummary(CleanupResult result, long? delta)
        {
            string summary = string.Format(T("已删除 {0:N0} 项（文件大小 {1}）。跳过或失败 {2:N0} 项。",
                "Deleted {0:N0} items ({1} of file data). Skipped or failed: {2:N0}."),
                result.Deleted, Bytes(result.Bytes), result.Blocked + result.Changed);
            if (result.Cancelled) summary = T("清理已停止。", "Cleanup stopped. ") + summary;
            if (delta.HasValue)
                summary += Environment.NewLine + string.Format(T("清理期间 C 盘可用空间变化 {0}。",
                    "C: free-space change during cleanup: {0}."), (delta.Value >= 0 ? "+" : "") + Bytes(delta.Value));
            return summary;
        }

        private void ShowCleanupReport()
        {
            if (lastCleanup == null) return;
            ShowText(T("清理结果", "Cleanup results"),
                CleanupLines(CleanupSummary(lastCleanup, lastSpaceChange), lastCleanup), "ClearC-cleanup.txt");
        }

        private System.Collections.Generic.IEnumerable<string> CleanupLines(string summary, CleanupResult result)
        {
            yield return summary;
            yield return string.Format(T("文件已变化 {0:N0} 项 · 占用、权限或其它失败 {1:N0} 项。",
                "Changed: {0:N0} · In use, permissions or other failures: {1:N0}."), result.Changed, result.Blocked);
            yield return "";
            foreach (CleanupCategoryResult category in result.Categories)
            {
                yield return string.Format(T("{0} · 删除 {1:N0} 项（{2}）· 删除时跳过 {3:N0} 项 · 扫描跳过 {4:N0} 项",
                    "{0} · Deleted {1:N0} ({2}) · Cleanup skips {3:N0} · Scan skips {4:N0}"),
                    NameOf(category.Rule), category.Deleted, Bytes(category.Bytes), category.Skipped, category.ScanSkips)
                    + (category.Limited ? T(" · 达到扫描上限", " · Scan limit reached") : "");
            }
            if (result.Issues.Count < result.Blocked + result.Changed)
                yield return T("以下显示前 1,000 条跳过记录。", "Showing the first 1,000 skips.");
            yield return "";
            foreach (var issue in result.Issues)
                yield return (issue.Value == Native.Removal.Changed ? T("已变化", "Changed") : T("无法删除", "Blocked"))
                    + "\t" + issue.Key;
        }

        private void ShowDetails()
        {
            ScanGroup group = SelectedGroup();
            if (active != null || group == null) return;
            ShowText(NameOf(group.Rule), GroupLines(group), "ClearC-preview.txt");
        }

        private System.Collections.Generic.IEnumerable<string> GroupLines(ScanGroup group)
        {
            yield return Explain(group.Rule);
            yield return string.Format(T("共 {0:N0} 个文件 · {1} · 跳过 {2:N0} 项",
                "{0:N0} files · {1} · {2:N0} skips"), group.Files.Count, Bytes(group.Bytes), group.Skipped);
            if (group.Recent > 0)
                yield return string.Format(T("仍在保留期：{0:N0} 项。", "Within the retention period: {0:N0}."), group.Recent);
            foreach (var skip in group.Skips.OrderByDescending(entry => entry.Value))
                yield return string.Format("{0} · {1:N0}", SkipLabel(skip.Key), skip.Value);
            if (group.Limited) yield return T("本次只保留前 25,000 个候选文件。", "Only the first 25,000 candidates were retained.");
            yield return "";
            foreach (RuleRoot root in group.Rule.Roots) yield return root.Path;
            yield return "";
            foreach (FileCandidate file in group.Files)
                yield return Bytes(file.Stamp.Size) + "\t" + file.Path;
        }

        private string SkipLabel(ScanSkip reason)
        {
            switch (reason)
            {
                case ScanSkip.Access: return T("权限或文件占用", "Access or file in use");
                case ScanSkip.Unavailable: return T("链接、离线或不可遍历目录", "Link, offline or directory skipped");
                case ScanSkip.Protected: return T("受保护或多硬链接", "Protected or multiple hard links");
                default: return T("无法验证路径或文件", "Unverified path or file");
            }
        }

        private async Task DrillDown()
        {
            if (active != null || folders.SelectedItems.Count != 1 || largeResult == null) return;
            var folder = (LargeFile)folders.SelectedItems[0].Tag;
            if (folder.Path != largeResult.Root) await FindLarge(folder.Path);
        }

        private async Task FindLarge(string directory)
        {
            SetStatus(() => string.Format(T("正在统计 {0}，可随时停止…", "Analyzing {0}. You can stop at any time…"), directory));
            await Run(token => ScanEngine.FindLarge(directory, token), result =>
            {
                largeResult = result;
                folders.BeginUpdate();
                large.BeginUpdate();
                try
                {
                    large.Items.Clear();
                    folders.Items.Clear();
                    foreach (LargeFile file in result.Files)
                        large.Items.Add(new ListViewItem(new[] { Bytes(file.Size), file.Path }) { Tag = file.Path });
                    foreach (LargeFile folder in result.Folders)
                        AddFolderRow(folder, folder.Path);
                    if (result.RootBytes > 0)
                        AddFolderRow(new LargeFile(result.Root, result.RootBytes), DisplayRootFiles());
                }
                finally { folders.EndUpdate(); large.EndUpdate(); }
                RenderLargeSummary();
                SetStatus(() => T("空间分析完成。", "Space analysis complete."));
            });
        }

        private string DisplayRootFiles()
        {
            return largeResult.Root + T("（当前目录内的文件）", " (files in this folder)");
        }

        private void AddFolderRow(LargeFile folder, string displayName)
        {
            string share = largeResult.TotalBytes > 0
                ? ((double)folder.Size / largeResult.TotalBytes).ToString("P1", CultureInfo.CurrentCulture) : "0%";
            folders.Items.Add(new ListViewItem(new[] { displayName, Bytes(folder.Size), share }) { Tag = folder });
        }

        private void RenderLargeSummary()
        {
            largeSummary.Text = largeResult == null
                ? T("按目录统计 C 盘占用并列出前 100 个至少 100 MiB 的文件。", "Analyze C: by folder and list the 100 largest files of at least 100 MiB.")
                : string.Format(T("{0} · 逻辑大小 {1} · 跳过 {2:N0} 项 · 双击目录可深入查看",
                    "{0} · {1} logical size · {2:N0} skips · Double-click a folder to drill down"),
                    largeResult.Root, Bytes(largeResult.TotalBytes), largeResult.Skipped);
            if (largeResult != null && folders.Items.Count > largeResult.Folders.Count)
                folders.Items[folders.Items.Count - 1].Text = DisplayRootFiles();
        }

        private System.Collections.Generic.IEnumerable<string> LargeLines()
        {
            yield return largeSummary.Text;
            yield return T("目录大小（最多 100 项）", "Folder sizes (up to 100 entries)");
            foreach (LargeFile folder in largeResult.Folders) yield return Bytes(folder.Size) + "\t" + folder.Path;
            yield return Bytes(largeResult.RootBytes) + "\t" + DisplayRootFiles();
            yield return "";
            yield return T("大文件", "Large files");
            foreach (LargeFile file in largeResult.Files) yield return Bytes(file.Size) + "\t" + file.Path;
        }

        private void OpenLargeFolder()
        {
            if (active != null || large.SelectedItems.Count != 1) return;
            var path = (string)large.SelectedItems[0].Tag;
            Launch(() => { using (Program.StartWindows("explorer.exe", "/select,\"" + path + "\"")) { } });
        }

        private async Task FindDuplicates()
        {
            string directory;
            using (var picker = new FolderBrowserDialog
            {
                Description = T("选择 C 盘上的查重目录", "Choose a folder on C: to check"),
                ShowNewFolderButton = false,
                SelectedPath = largeResult == null ? Native.Drive : largeResult.Root
            })
            {
                if (picker.ShowDialog(this) != DialogResult.OK) return;
                directory = picker.SelectedPath;
            }
            if (!Native.OnDrive(directory))
            {
                SetStatus(() => T("请选择 C 盘上的目录。", "Select a folder on C:."));
                return;
            }
            SetStatus(() => T("正在按大小筛选候选文件…", "Finding files with matching sizes…"));
            var progress = new Progress<Tuple<int, int>>(step =>
            {
                if (active != null && !active.IsCancellationRequested)
                    SetStatus(() => string.Format(T("正在校验内容：{0:N0} / {1:N0}", "Hashing file contents: {0:N0} / {1:N0}"), step.Item1, step.Item2));
            });
            await Run(token => ScanEngine.FindDuplicates(directory, token, (done, total) =>
                ((IProgress<Tuple<int, int>>)progress).Report(Tuple.Create(done, total))), result =>
            {
                duplicateResult = result;
                duplicates.BeginUpdate();
                try
                {
                    duplicates.Items.Clear();
                    foreach (DuplicateGroup group in result.Groups.Take(1000))
                        duplicates.Items.Add(new ListViewItem(new[] { group.Paths.Count.ToString("N0"),
                            Bytes(group.Size), Bytes(group.ExtraBytes), group.Paths[0] }) { Tag = group });
                }
                finally { duplicates.EndUpdate(); }
                RenderDuplicateSummary();
                SetStatus(() => T("重复文件扫描完成。", "Duplicate scan complete."));
            });
        }

        private void RenderDuplicateSummary()
        {
            duplicateSummary.Text = duplicateResult == null
                ? T("比较至少 1 MiB 的文件内容，只查看或导出结果。", "Compare the contents of files of at least 1 MiB. Review or export the results.")
                : string.Format(T("{0} · {1:N0} 组 · 重复体积 {2} · 跳过 {3:N0} 项", "{0} · {1:N0} groups · {2} extra bytes · {3:N0} skips"),
                    duplicateResult.Root, duplicateResult.Groups.Count,
                    Bytes(duplicateResult.Groups.Sum(group => group.ExtraBytes)), duplicateResult.Skipped)
                    + (duplicateResult.Limited ? T(" · 达到 100,000 文件上限", " · 100,000-file limit reached") : "")
                    + (duplicateResult.Groups.Count > 1000 ? T(" · 列表显示前 1,000 组", " · List shows the first 1,000 groups") : "");
        }

        private System.Collections.Generic.IEnumerable<string> GroupLines(DuplicateGroup group)
        {
            yield return string.Format(T("{0:N0} 份 · 单份 {1}", "{0:N0} copies · {1} each"), group.Paths.Count, Bytes(group.Size));
            foreach (string path in group.Paths) yield return path;
            yield return "";
        }

        private System.Collections.Generic.IEnumerable<string> DuplicateLines()
        {
            yield return duplicateSummary.Text;
            foreach (DuplicateGroup group in duplicateResult.Groups)
                foreach (string line in GroupLines(group))
                    yield return line;
        }

        private void ShowDuplicates()
        {
            if (active != null || duplicates.SelectedItems.Count != 1) return;
            ShowText(T("重复文件组", "Duplicate group"),
                GroupLines((DuplicateGroup)duplicates.SelectedItems[0].Tag), "ClearC-duplicate-group.txt");
        }

        private async Task QueryRecycle()
        {
            SetStatus(() => T("正在查询 C 盘回收站…", "Checking the C: Recycle Bin…"));
            await Run(_ =>
            {
                Native.RecycleInfo info;
                if (!Native.Recycle(out info)) throw new IOException(T("Windows 无法读取回收站统计。", "Windows could not read the Recycle Bin."));
                return info;
            }, info =>
            {
                SetStatus(() => string.Format(T("C 盘回收站：{0:N0} 项，占用约 {1}。", "C: Recycle Bin: {0:N0} items, approximately {1}."), info.Count, Bytes(info.Bytes)));
                MessageBox.Show(this, status.Text, Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
            }, false);
        }

        private void EmptyRecycle()
        {
            if (active != null) return;
            Native.RecycleInfo previous;
            if (Native.Recycle(out previous) && previous.Count == 0)
            {
                SetStatus(() => T("C 盘回收站为空。", "The C: Recycle Bin is empty."));
                return;
            }

            int code = Native.EmptyRecycle(Handle);
            Native.RecycleInfo after;
            if (Native.Recycle(out after))
                SetStatus(() => string.Format(T("C 盘回收站现有 {0:N0} 项。", "C: Recycle Bin now contains {0:N0} items."), after.Count));
            else
                SetStatus(() => string.Format(T("回收站操作返回 0x{0:X8}。", "Recycle Bin action returned 0x{0:X8}."), code));
            if (rescueItems != null && Native.Recycle(out after))
            {
                rescueItems = rescueItems.Select(item => item.Target == RescueTarget.RecycleBin
                    ? new RescueItem(RescueTarget.RecycleBin, null, RescueState.Measured, after.Bytes) : item).ToArray();
                RenderRescue();
            }
            RefreshSpace();
        }

        private async Task DiskCleanup(bool systemFiles)
        {
            ulong total, before;
            bool known = Native.Space(out total, out before);
            SetStatus(() => T("请在 Windows 磁盘清理窗口中选择项目。", "Choose items in the Windows Disk Cleanup window."));
            await Run(_ =>
            {
                using (var process = Program.StartWindows("cleanmgr.exe", "/d C:", systemFiles))
                {
                    if (process != null) process.WaitForExit();
                    return true;
                }
            }, _ =>
            {
                InvalidateScan();
                rescueItems = null;
                RenderRescue();
                ulong currentTotal, after;
                if (known && Native.Space(out currentTotal, out after))
                {
                    long delta = (long)after - (long)before;
                    SetStatus(() => string.Format(T("磁盘清理期间可用空间变化 {0}。", "Free-space change during Disk Cleanup: {0}."),
                        (delta >= 0 ? "+" : "") + Bytes(delta)));
                }
                else SetStatus(() => T("已刷新 C 盘容量。", "C: capacity refreshed."));
            }, false);
        }

        private void AnalyzeComponents()
        {
            Launch(() =>
            {
                // Use the real System32 name inside the elevated shell, including on WOW64.
                string dism = Path.Combine(Native.WindowsDirectory(), "System32", "dism.exe");
                if (dism.IndexOfAny(new[] { '%', '!', '"' }) >= 0)
                    throw new IOException(T("Windows 路径无法用于 DISM 控制台。", "The Windows path cannot be used in the DISM console."));
                string arguments = "/d /s /k \"\"" + dism + "\" /English /Online /Cleanup-Image /AnalyzeComponentStore\"";
                using (Program.StartWindows("cmd.exe", arguments, true)) { }
                SetStatus(() => T("请在 DISM 窗口查看组件分析结果。", "Review the component analysis in the DISM window."));
            });
        }

        private async Task CleanComponents()
        {
            if (!Confirm(T("让 Windows DISM 清理已被替换的旧组件？操作可能需要数分钟。",
                "Let Windows DISM remove superseded components? This can take several minutes."))) return;
            SetStatus(() => T("DISM 正在运行，请等待系统维护结束…", "DISM is running. Wait for servicing to complete…"));
            await Run(_ =>
            {
                using (var process = Program.StartWindows("dism.exe", "/Online /Cleanup-Image /StartComponentCleanup", true))
                {
                    if (process == null) throw new IOException("DISM did not return a process handle.");
                    process.WaitForExit();
                    return process.ExitCode;
                }
            }, code =>
            {
                InvalidateScan();
                SetStatus(() => code == 0 ? T("DISM 组件清理完成。", "DISM component cleanup completed.")
                    : code == 3010 ? T("DISM 已完成，等待 Windows 重启。", "DISM finished. Windows restart required.")
                    : string.Format(T("DISM 退出代码：{0}。可查看 Windows Logs\\DISM\\dism.log。",
                        "DISM exit code: {0}. See Windows Logs\\DISM\\dism.log."), code));
            }, false);
        }

        private void InvalidateScan()
        {
            snapshot = null;
            RenderGroups();
        }

        private bool Confirm(string message)
        {
            return MessageBox.Show(this, message, Text, MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
        }

        private void Launch(Action action)
        {
            try { action(); }
            catch (Win32Exception error) when (error.NativeErrorCode == 1223)
            { SetStatus(() => T("已取消管理员授权。", "Administrator approval was cancelled.")); }
            catch (Exception error) { ShowError(error); }
        }

        private void ShowError(Exception error)
        {
            SetStatus(() => T("操作失败。", "Operation failed."));
            MessageBox.Show(this, status.Text + Environment.NewLine + error.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }

        private void ShowText(string title, System.Collections.Generic.IEnumerable<string> lines, string filename)
        {
            using (var dialog = new Form { Text = title, Font = Font, ShowIcon = false,
                StartPosition = FormStartPosition.CenterParent, Size = new Size(780, 490), MinimumSize = new Size(500, 320) })
            {
                const int displayLimit = 500;
                string[] preview = lines.Take(displayLimit + 1).ToArray();
                var content = new TextBox
                {
                    Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, WordWrap = false,
                    ScrollBars = ScrollBars.Both, BackColor = SystemColors.Window,
                    Text = string.Join(Environment.NewLine, preview.Take(displayLimit)) +
                        (preview.Length > displayLimit ? Environment.NewLine +
                        T("… 导出可查看完整清单。", "… Export for the complete list.") : "")
                };
                var save = MakeButton();
                save.Text = T("导出文本", "Export text");
                save.Click += (_, e) => SaveText(filename, () => lines, dialog);
                var close = MakeButton();
                close.Text = T("关闭", "Close");
                close.DialogResult = DialogResult.Cancel;
                var panel = Grid(1, 2);
                panel.Padding = new Padding(10);
                panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
                panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                panel.Controls.Add(content, 0, 0);
                panel.Controls.Add(Bar(save, close), 0, 1);
                dialog.Controls.Add(panel);
                dialog.CancelButton = close;
                dialog.ShowDialog(this);
            }
        }

        private void SaveText(string filename, Func<System.Collections.Generic.IEnumerable<string>> lines, IWin32Window owner = null)
        {
            using (var save = new SaveFileDialog { FileName = filename, DefaultExt = "txt",
                Filter = T("文本文件 (*.txt)|*.txt", "Text files (*.txt)|*.txt"), RestoreDirectory = true })
            {
                if (save.ShowDialog(owner ?? this) != DialogResult.OK) return;
                Launch(() => File.WriteAllLines(save.FileName, lines(), new UTF8Encoding(true)));
            }
        }
    }
}
