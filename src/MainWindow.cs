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
            selection = new Label(), ruleDetails = new Label();
        private readonly ProgressBar meter = new ProgressBar(), work = new ProgressBar();
        private readonly TabControl tabs = new TabControl();
        private readonly TabPage cleanupTab = new TabPage(), largeTab = new TabPage(), systemTab = new TabPage();
        private readonly ListView groups = new ListView(), large = new ListView();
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
            shell.RowStyles.Add(new RowStyle(SizeType.Absolute, 114));
            shell.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            shell.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
            shell.Controls.Add(BuildHeader(), 0, 0);

            tabs.Dock = DockStyle.Fill;
            tabs.Margin = new Padding(16, 12, 16, 0);
            tabs.TabPages.AddRange(new[] { cleanupTab, largeTab, systemTab });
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
            scan.Click += async (_, e) => await Scan();
            clean.Click += async (_, e) => await Clean();
            recommended.Click += (_, e) => SetRecommended();
            details.Click += (_, e) => ShowDetails();
            groups.DoubleClick += (_, e) => ShowDetails();
            groups.ItemChecked += (_, e) => { if (!rebuilding) UpdateButtons(); };
            groups.SelectedIndexChanged += (_, e) => { if (!rebuilding) UpdateButtons(); };
            cancel.Click += (_, e) => Stop();
            findLarge.Click += async (_, e) => await FindLarge();
            openFolder.Click += (_, e) => OpenLargeFolder();
            large.DoubleClick += (_, e) => OpenLargeFolder();
            large.SelectedIndexChanged += (_, e) => UpdateButtons();
            saveLarge.Click += (_, e) => SaveText("ClearC-large-files.txt", LargeLines);
            recycleQuery.Click += async (_, e) => await QueryRecycle();
            recycleEmpty.Click += (_, e) => EmptyRecycle();
            storage.Click += (_, e) => Launch(() => Program.OpenSettings("ms-settings:storagesense"));
            apps.Click += (_, e) => Launch(() => Program.OpenSettings("ms-settings:appsfeatures"));
            diskCleanup.Click += async (_, e) => await DiskCleanup();
            dismAnalyze.Click += (_, e) => AnalyzeComponents();
            dismClean.Click += async (_, e) => await CleanComponents();

            systemOnC = Native.OnDrive(Native.WindowsDirectory());
            statusText = () => T("先扫描，再选择要清理的项目。", "Scan first, then choose what to clean.");
            Translate();
            Shown += (_, e) => RefreshSpace();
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
            panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 43));
            panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 27));
            panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            var brand = new Label { Text = "ClearC", Font = new Font("Segoe UI", 25, FontStyle.Bold) };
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
            var body = Grid(1, 3);
            body.Padding = new Padding(13);
            body.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            body.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            body.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
            body.Controls.Add(Bar(findLarge, openFolder, saveLarge), 0, 0);
            FormatList(large, 116, 575);
            body.Controls.Add(large, 0, 1);
            FormatLabel(largeSummary, Muted);
            body.Controls.Add(largeSummary, 0, 2);
            largeTab.Controls.Add(body);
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
            cleanupTab.Text = T("清理", "Cleanup");
            largeTab.Text = T("大文件", "Large files");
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
            findLarge.Text = T("查找大文件", "Find large files");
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
                return;
            }
            freeSpace.Text = string.Format(T("可用 {0}", "{0} free"), Bytes((long)free));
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
                        row.Checked = group.Files.Count > 0 && (checks != null && i < checks.Length ? checks[i] : group.Rule.Recommended);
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
                item.Checked = group.Rule.Recommended && group.Files.Count > 0;
            }
            rebuilding = false;
            UpdateButtons();
        }

        private void UpdateButtons()
        {
            bool idle = active == null;
            var chosen = CheckedGroups();
            ScanGroup group = SelectedGroup();
            scan.Enabled = findLarge.Enabled = recycleQuery.Enabled = recycleEmpty.Enabled = storage.Enabled = apps.Enabled =
                diskCleanup.Enabled = language.Enabled = idle;
            dismAnalyze.Enabled = dismClean.Enabled = idle && systemOnC;
            recommended.Enabled = idle && snapshot != null;
            details.Enabled = idle && group != null;
            clean.Enabled = idle && chosen.Length > 0;
            openFolder.Enabled = idle && large.SelectedItems.Count == 1;
            saveLarge.Enabled = idle && largeResult != null;
            groups.Enabled = large.Enabled = idle;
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

        private async Task Scan()
        {
            snapshot = null;
            RenderGroups();
            SetStatus(() => T("正在查找清理目录…", "Locating cleanup folders…"));
            var progress = new Progress<Rule>(rule =>
            {
                if (active != null && !active.IsCancellationRequested)
                    SetStatus(() => string.Format(T("正在扫描：{0}", "Scanning: {0}"), NameOf(rule)));
            });
            await Run(token => ScanEngine.Scan(Rules.Load(), token, ((IProgress<Rule>)progress).Report), result =>
            {
                snapshot = result;
                RenderGroups();
                int skips = result.Sum(group => group.Skipped);
                SetStatus(() => string.Format(T("扫描完成。共跳过 {0:N0} 个文件或目录。", "Scan complete. Skipped {0:N0} files or folders."), skips));
            });
        }

        private async Task Clean()
        {
            ScanGroup[] chosen = CheckedGroups();
            if (chosen.Length == 0) return;
            int count = chosen.Sum(group => group.Files.Count);
            long bytes = chosen.Sum(group => group.Bytes);
            string list = string.Join(Environment.NewLine, chosen.Select(group => "• " + NameOf(group.Rule)));
            if (!Confirm(string.Format(T("永久删除所选分类中已扫描的 {0:N0} 个文件（预计 {1}）？\n\n{2}",
                "Permanently delete {0:N0} scanned files in the selected categories (estimated {1})?\n\n{2}"), count, Bytes(bytes), list))) return;

            ulong total, before;
            bool haveSpace = Native.Space(out total, out before);
            SetStatus(() => T("正在核对并清理所选文件…", "Verifying and cleaning selected files…"));
            var progress = new Progress<int>(done =>
            {
                if (active != null && !active.IsCancellationRequested)
                    SetStatus(() => string.Format(T("已处理 {0:N0} / {1:N0} 个文件…", "Processed {0:N0} / {1:N0} files…"), done, count));
            });
            await Run(token => ScanEngine.Clean(chosen, token, ((IProgress<int>)progress).Report), result =>
            {
                snapshot = null;
                RenderGroups();
                string summary = string.Format(T("已删除 {0:N0} 项（文件大小 {1}）。跳过或失败 {2:N0} 项。",
                    "Deleted {0:N0} items ({1} of file data). Skipped or failed: {2:N0}."),
                    result.Deleted, Bytes(result.Bytes), result.Blocked + result.Changed);
                if (result.Cancelled) summary = T("清理已停止。", "Cleanup stopped. ") + summary;
                ulong currentTotal, after;
                if (haveSpace && Native.Space(out currentTotal, out after))
                {
                    long delta = (long)after - (long)before;
                    summary += Environment.NewLine + string.Format(T("清理期间 C 盘可用空间变化 {0}。",
                        "C: free-space change during cleanup: {0}."), (delta >= 0 ? "+" : "") + Bytes(delta));
                }
                SetStatus(() => summary.Replace(Environment.NewLine, " "));
                ShowText(T("清理结果", "Cleanup results"), CleanupLines(summary, result), "ClearC-cleanup.txt");
            });
        }

        private System.Collections.Generic.IEnumerable<string> CleanupLines(string summary, CleanupResult result)
        {
            yield return summary;
            yield return string.Format(T("文件已变化 {0:N0} 项 · 占用、权限或其它失败 {1:N0} 项。",
                "Changed: {0:N0} · In use, permissions or other failures: {1:N0}."), result.Changed, result.Blocked);
            yield return T("再次清理前，请重新扫描。", "Scan again before another cleanup.");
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
            if (group.Limited) yield return T("本次只保留前 25,000 个候选文件。", "Only the first 25,000 candidates were retained.");
            yield return "";
            foreach (RuleRoot root in group.Rule.Roots) yield return root.Path;
            yield return "";
            foreach (FileCandidate file in group.Files)
                yield return Bytes(file.Stamp.Size) + "\t" + file.Path;
        }

        private async Task FindLarge()
        {
            largeResult = null;
            large.Items.Clear();
            RenderLargeSummary();
            SetStatus(() => T("正在遍历 C 盘，可随时停止…", "Walking C: drive. You can stop at any time…"));
            await Run(ScanEngine.FindLarge, result =>
            {
                largeResult = result;
                large.BeginUpdate();
                try
                {
                    foreach (LargeFile file in result.Files)
                        large.Items.Add(new ListViewItem(new[] { Bytes(file.Size), file.Path }) { Tag = file.Path });
                }
                finally { large.EndUpdate(); }
                RenderLargeSummary();
                SetStatus(() => T("大文件扫描完成。", "Large-file scan complete."));
            });
        }

        private void RenderLargeSummary()
        {
            largeSummary.Text = largeResult == null
                ? T("列出 100 MiB 及以上的文件，最多显示 100 项。", "Lists up to 100 files of 100 MiB or more.")
                : string.Format(T("显示 {0:N0} 项。跳过 {1:N0} 个文件或目录。可打开文件夹查看。",
                    "Showing {0:N0} items. Skipped {1:N0} files or folders. Open folders to review."), largeResult.Files.Count, largeResult.Skipped);
        }

        private System.Collections.Generic.IEnumerable<string> LargeLines()
        {
            yield return largeSummary.Text;
            foreach (LargeFile file in largeResult.Files) yield return Bytes(file.Size) + "\t" + file.Path;
        }

        private void OpenLargeFolder()
        {
            if (active != null || large.SelectedItems.Count != 1) return;
            var path = (string)large.SelectedItems[0].Tag;
            Launch(() => { using (Program.StartWindows("explorer.exe", "/select,\"" + path + "\"")) { } });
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
            RefreshSpace();
        }

        private async Task DiskCleanup()
        {
            SetStatus(() => T("请在 Windows 磁盘清理窗口中选择项目。", "Choose items in the Windows Disk Cleanup window."));
            await Run(_ =>
            {
                using (var process = Program.StartWindows("cleanmgr.exe", "/d C:"))
                {
                    if (process != null) process.WaitForExit();
                    return true;
                }
            }, _ => { InvalidateScan(); SetStatus(() => T("已刷新 C 盘容量。", "C: capacity refreshed.")); }, false);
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
