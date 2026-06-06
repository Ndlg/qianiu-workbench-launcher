using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using System.Web.Script.Serialization;

namespace QianNiuWorkbenchLauncher
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            string listFile = ArgValue(args, "--list-file");
            if (!string.IsNullOrWhiteSpace(listFile))
            {
                List<QianNiuAccount> accounts = QianNiuScanner.Scan();
                WriteJsonFile(listFile, new Dictionary<string, object>
                {
                    { "ok", true },
                    { "count", accounts.Count },
                    { "accounts", accounts.ToArray() }
                });
                return;
            }

            string openFile = ArgValue(args, "--open-file");
            if (!string.IsNullOrWhiteSpace(openFile))
            {
                List<string> accounts = SplitAccounts(ArgValue(args, "--accounts"));
                if (accounts.Count == 0)
                {
                    foreach (QianNiuAccount account in QianNiuScanner.Scan())
                        accounts.Add(account.Account);
                }
                OpenResult result = QianNiuScanner.OpenAccounts(accounts);
                WriteJsonFile(openFile, new Dictionary<string, object>
                {
                    { "ok", true },
                    { "requested_count", accounts.Count },
                    { "opened_count", result.OpenedCount }
                });
                return;
            }

            string refundFile = ArgValue(args, "--refund-file");
            if (!string.IsNullOrWhiteSpace(refundFile))
            {
                List<string> accounts = SplitAccounts(ArgValue(args, "--accounts"));
                if (accounts.Count == 0)
                {
                    foreach (QianNiuAccount account in QianNiuScanner.Scan())
                        accounts.Add(account.Account);
                }
                OpenResult result = QianNiuScanner.OpenRefundManagers(accounts);
                WriteJsonFile(refundFile, new Dictionary<string, object>
                {
                    { "ok", true },
                    { "requested_count", accounts.Count },
                    { "opened_count", result.OpenedCount }
                });
                return;
            }

            Application.Run(new MainForm());
        }

        private static string ArgValue(string[] args, string name)
        {
            for (int i = 0; i < args.Length; i++)
            {
                if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                    return args[i + 1];
                string prefix = name + "=";
                if (args[i].StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    return args[i].Substring(prefix.Length).Trim('"');
            }
            return "";
        }

        private static List<string> SplitAccounts(string text)
        {
            List<string> result = new List<string>();
            if (string.IsNullOrWhiteSpace(text))
                return result;
            foreach (string part in text.Split(new char[] { ',', ';', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string item = part.Trim();
                if (item.Length > 0)
                    result.Add(item);
            }
            return result;
        }

        private static void WriteJsonFile(string path, object value)
        {
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                Directory.CreateDirectory(dir);
            JavaScriptSerializer serializer = new JavaScriptSerializer();
            serializer.MaxJsonLength = int.MaxValue;
            File.WriteAllText(path, serializer.Serialize(value), new UTF8Encoding(false));
        }
    }

    public sealed class MainForm : Form
    {
        private readonly BindingList<QianNiuAccount> _accounts = new BindingList<QianNiuAccount>();
        private readonly DataGridView _grid;
        private readonly Button _refreshButton;
        private readonly Button _openButton;
        private readonly Button _refundButton;
        private readonly ToolStripStatusLabel _status;

        public MainForm()
        {
            Text = "千牛工作台批量打开";
            Width = 840;
            Height = 520;
            MinimumSize = new Size(720, 420);
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Microsoft YaHei UI", 9F);

            TableLayoutPanel root = new TableLayoutPanel();
            root.Dock = DockStyle.Fill;
            root.RowCount = 2;
            root.ColumnCount = 1;
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 58F));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            Controls.Add(root);

            FlowLayoutPanel toolbar = new FlowLayoutPanel();
            toolbar.Dock = DockStyle.Fill;
            toolbar.FlowDirection = FlowDirection.LeftToRight;
            toolbar.WrapContents = false;
            toolbar.Padding = new Padding(10, 10, 10, 6);
            root.Controls.Add(toolbar, 0, 0);

            _refreshButton = MakeButton("刷新账号", delegate { RefreshAccounts(); });
            toolbar.Controls.Add(_refreshButton);

            toolbar.Controls.Add(MakeButton("全选", delegate { SetAllSelected(true); }));
            toolbar.Controls.Add(MakeButton("清空", delegate { SetAllSelected(false); }));
            toolbar.Controls.Add(MakeButton("反选", delegate { InvertSelected(); }));

            _openButton = MakeButton("打开选中", delegate { OpenSelected(); });
            toolbar.Controls.Add(_openButton);

            _refundButton = MakeButton("打开退款管理", delegate { OpenRefundSelected(); });
            toolbar.Controls.Add(_refundButton);

            _grid = new DataGridView();
            _grid.Dock = DockStyle.Fill;
            _grid.AutoGenerateColumns = false;
            _grid.AllowUserToAddRows = false;
            _grid.AllowUserToDeleteRows = false;
            _grid.MultiSelect = true;
            _grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            _grid.RowHeadersVisible = false;
            _grid.BackgroundColor = SystemColors.Window;
            _grid.BorderStyle = BorderStyle.Fixed3D;
            _grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            _grid.RowTemplate.Height = 30;
            _grid.CurrentCellDirtyStateChanged += OnGridDirtyStateChanged;
            _grid.CellValueChanged += delegate { UpdateSelectionStatus(); };
            _grid.CellClick += OnGridCellClick;
            _grid.KeyDown += OnGridKeyDown;
            BuildColumns(_grid);
            _grid.DataSource = _accounts;
            root.Controls.Add(_grid, 0, 1);

            StatusStrip strip = new StatusStrip();
            _status = new ToolStripStatusLabel();
            strip.Items.Add(_status);
            Controls.Add(strip);
            strip.BringToFront();

            Shown += delegate { RefreshAccounts(); };
        }

        private static Button MakeButton(string text, EventHandler onClick)
        {
            Button button = new Button();
            button.Text = text;
            button.AutoSize = true;
            button.Height = 32;
            button.Margin = new Padding(3);
            button.Click += onClick;
            return button;
        }

        private static void BuildColumns(DataGridView grid)
        {
            DataGridViewCheckBoxColumn selected = new DataGridViewCheckBoxColumn();
            selected.DataPropertyName = "Selected";
            selected.HeaderText = "选择";
            selected.MinimumWidth = 64;
            selected.Width = 64;
            selected.FillWeight = 28;
            selected.AutoSizeMode = DataGridViewAutoSizeColumnMode.None;
            selected.Resizable = DataGridViewTriState.False;
            selected.ReadOnly = true;
            selected.TrueValue = true;
            selected.FalseValue = false;
            selected.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
            selected.HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleCenter;
            grid.Columns.Add(selected);

            AddTextColumn(grid, "Account", "千牛账号", 190, 120);
            AddTextColumn(grid, "Title", "当前窗口", 230, 140);
            AddTextColumn(grid, "ProcessId", "PID", 76, 40);
            AddTextColumn(grid, "TrayText", "托盘账号", 160, 90);
            AddTextColumn(grid, "ExecutablePath", "程序路径", 300, 170);
        }

        private static void AddTextColumn(DataGridView grid, string property, string header, int minWidth, int fillWeight)
        {
            DataGridViewTextBoxColumn column = new DataGridViewTextBoxColumn();
            column.DataPropertyName = property;
            column.HeaderText = header;
            column.MinimumWidth = minWidth;
            column.FillWeight = fillWeight;
            column.ReadOnly = true;
            grid.Columns.Add(column);
        }

        private void RefreshAccounts()
        {
            RunAsync("正在识别本机已登录千牛账号...", delegate
            {
                List<QianNiuAccount> accounts = QianNiuScanner.Scan();
                BeginInvoke(new Action(delegate
                {
                    _accounts.Clear();
                    foreach (QianNiuAccount account in accounts)
                    {
                        account.Selected = false;
                        _accounts.Add(account);
                    }
                    SetStatus("识别到 " + accounts.Count + " 个已登录千牛账号，请勾选要打开的账号。");
                }));
            });
        }

        private void OpenSelected()
        {
            _grid.EndEdit();
            List<string> accounts = new List<string>();
            foreach (QianNiuAccount account in _accounts)
            {
                if (account.Selected && !string.IsNullOrWhiteSpace(account.Account))
                    accounts.Add(account.Account);
            }
            if (accounts.Count == 0)
            {
                MessageBox.Show("请先勾选要打开的千牛账号。", "千牛工作台", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            List<string> copy = new List<string>(accounts);
            RunAsync("正在打开千牛工作台...", delegate
            {
                OpenResult result = QianNiuScanner.OpenAccounts(copy);
                BeginInvoke(new Action(delegate
                {
                    SetStatus("打开完成: 请求 " + copy.Count + " 个，实际打开 " + result.OpenedCount + " 个。");
                    RefreshAccounts();
                }));
            });
        }

        private void OpenRefundSelected()
        {
            _grid.EndEdit();
            List<string> accounts = new List<string>();
            foreach (QianNiuAccount account in _accounts)
            {
                if (account.Selected && !string.IsNullOrWhiteSpace(account.Account))
                    accounts.Add(account.Account);
            }
            if (accounts.Count == 0)
            {
                MessageBox.Show("请先勾选要打开退款管理的千牛账号。", "千牛工作台", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            List<string> copy = new List<string>(accounts);
            RunAsync("正在打开千牛退款管理...", delegate
            {
                OpenResult result = QianNiuScanner.OpenRefundManagers(copy);
                BeginInvoke(new Action(delegate
                {
                    SetStatus("退款管理打开完成: 请求 " + copy.Count + " 个，实际打开 " + result.OpenedCount + " 个。");
                    RefreshAccounts();
                }));
            });
        }

        private void SetAllSelected(bool selected)
        {
            foreach (QianNiuAccount account in _accounts)
                account.Selected = selected;
            _accounts.ResetBindings();
            UpdateSelectionStatus();
        }

        private void InvertSelected()
        {
            foreach (QianNiuAccount account in _accounts)
                account.Selected = !account.Selected;
            _accounts.ResetBindings();
            UpdateSelectionStatus();
        }

        private void OnGridDirtyStateChanged(object sender, EventArgs e)
        {
            if (_grid.IsCurrentCellDirty)
                _grid.CommitEdit(DataGridViewDataErrorContexts.Commit);
        }

        private void OnGridCellClick(object sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0 || e.RowIndex >= _grid.Rows.Count)
                return;
            ToggleRow(e.RowIndex);
        }

        private void OnGridKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode != Keys.Space)
                return;
            foreach (DataGridViewRow row in _grid.SelectedRows)
                ToggleRow(row.Index);
            e.Handled = true;
        }

        private void ToggleRow(int rowIndex)
        {
            QianNiuAccount account = _grid.Rows[rowIndex].DataBoundItem as QianNiuAccount;
            if (account == null)
                return;
            account.Selected = !account.Selected;
            _accounts.ResetItem(rowIndex);
            UpdateSelectionStatus();
        }

        private void UpdateSelectionStatus()
        {
            int selected = 0;
            foreach (QianNiuAccount account in _accounts)
            {
                if (account.Selected)
                    selected++;
            }
            SetStatus("已选择 " + selected + " / " + _accounts.Count + " 个账号。");
        }

        private void RunAsync(string message, Action action)
        {
            SetBusy(true, message);
            Thread thread = new Thread(new ThreadStart(delegate
            {
                try
                {
                    action();
                }
                catch (Exception ex)
                {
                    BeginInvoke(new Action(delegate
                    {
                        MessageBox.Show(ex.Message, "千牛工作台", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        SetStatus("操作失败: " + ex.Message);
                    }));
                }
                finally
                {
                    BeginInvoke(new Action(delegate { SetBusy(false, _status.Text); }));
                }
            }));
            thread.IsBackground = true;
            thread.Start();
        }

        private void SetBusy(bool busy, string message)
        {
            _refreshButton.Enabled = !busy;
            _openButton.Enabled = !busy;
            _refundButton.Enabled = !busy;
            SetStatus(message);
        }

        private void SetStatus(string message)
        {
            _status.Text = message;
        }
    }

    public sealed class QianNiuAccount
    {
        public QianNiuAccount()
        {
            Selected = false;
            Account = "";
            Title = "";
            ExecutablePath = "";
            TrayText = "";
        }

        public bool Selected { get; set; }
        public string Account { get; set; }
        public string Title { get; set; }
        public int ProcessId { get; set; }
        public int WindowCount { get; set; }
        public string ExecutablePath { get; set; }
        public string TrayText { get; set; }

        [ScriptIgnore]
        public long MainHwnd { get; set; }

        [ScriptIgnore]
        public TrayButton TrayButton { get; set; }
    }

    public sealed class OpenResult
    {
        public int OpenedCount { get; set; }
    }

    public sealed class TopWindow
    {
        public long Hwnd;
        public int ProcessId;
        public string Title;
        public bool Visible;
        public bool Iconic;
    }

    public static class QianNiuScanner
    {
        private const string QianNiuCn = "千牛";
        private const string WorkbenchCn = "工作台";
        private const string ReceptionCn = "接待中心";
        private const string NotifyCn = "右下角通知";
        private const string RefundManagementUri = "aliim:invokeprotocol?action=openWebsite&param=%7B%22tab_id%22%3A2288%2C%22url%22%3A%22https%3A%2F%2Fqn.taobao.com%2Fhome.html%2Ftrade-platform%2Frefund-list%22%7D";

        public static List<QianNiuAccount> Scan()
        {
            List<TopWindow> windows = Win32.GetTopWindows();
            Dictionary<int, ProcessInfo> processInfo = LoadProcessInfo();
            List<TrayButton> trayButtons = TrayButtonReader.Enumerate();
            List<QianNiuAccount> accounts = new List<QianNiuAccount>();

            foreach (Process process in Process.GetProcessesByName("AliWorkbench"))
            {
                try
                {
                    ProcessInfo info;
                    processInfo.TryGetValue(process.Id, out info);
                    string path = FirstNonEmpty(info == null ? "" : info.ExecutablePath, SafePath(process));
                    string commandLine = info == null ? "" : info.CommandLine;
                    string combined = process.ProcessName + "\n" + path + "\n" + commandLine;

                    if (Contains(combined, "Ali1688Workbench"))
                        continue;
                    if (!Contains(combined, "AliWorkbench") && !Contains(combined, QianNiuCn))
                        continue;

                    List<TopWindow> procWindows = windows.FindAll(delegate(TopWindow item) { return item.ProcessId == process.Id; });
                    string title = PickAccountTitle(procWindows);
                    string accountName = AccountNameFromTitle(title);
                    if (string.IsNullOrWhiteSpace(accountName))
                        continue;

                    TopWindow best = SelectBestWindow(procWindows, accountName);
                    TrayButton tray = FindTrayButton(trayButtons, accountName);
                    accounts.Add(new QianNiuAccount
                    {
                        Selected = false,
                        Account = accountName,
                        ProcessId = process.Id,
                        ExecutablePath = path,
                        Title = best == null ? title : best.Title,
                        MainHwnd = best == null ? 0 : best.Hwnd,
                        WindowCount = procWindows.Count,
                        TrayText = tray == null ? "" : tray.Text,
                        TrayButton = tray
                    });
                }
                finally
                {
                    process.Dispose();
                }
            }

            accounts.Sort(delegate(QianNiuAccount a, QianNiuAccount b)
            {
                int c = string.Compare(a.Account, b.Account, StringComparison.OrdinalIgnoreCase);
                return c != 0 ? c : a.ProcessId.CompareTo(b.ProcessId);
            });
            return accounts;
        }

        public static OpenResult OpenAccounts(List<string> accountNames)
        {
            OpenResult result = new OpenResult();
            List<QianNiuAccount> accounts = Scan();
            foreach (string requested in accountNames)
            {
                QianNiuAccount item = FindAccount(accounts, requested);
                if (item == null)
                    continue;
                if (OpenAccount(item))
                    result.OpenedCount++;
            }
            return result;
        }

        public static OpenResult OpenRefundManagers(List<string> accountNames)
        {
            OpenResult result = new OpenResult();
            List<QianNiuAccount> accounts = Scan();
            bool requireAccountSelector = accounts.Count > 1;
            foreach (string requested in accountNames)
            {
                QianNiuAccount item = FindAccount(accounts, requested);
                if (item == null)
                    continue;
                if (OpenRefundManager(item, requireAccountSelector))
                    result.OpenedCount++;
            }
            return result;
        }

        private static bool OpenAccount(QianNiuAccount item)
        {
            bool usedTray = false;
            if (item.TrayButton != null)
            {
                TrayButtonReader.Invoke(item.TrayButton);
                usedTray = true;
                Thread.Sleep(1000);
            }
            else
            {
                string prefix = AccountPrefix(item.Account);
                TrayButton tray = FindTrayButton(TrayButtonReader.Enumerate(), prefix);
                if (tray != null)
                {
                    TrayButtonReader.Invoke(tray);
                    usedTray = true;
                    Thread.Sleep(1000);
                }
            }

            List<TopWindow> windows = Win32.GetTopWindows().FindAll(delegate(TopWindow w) { return w.ProcessId == item.ProcessId; });
            TopWindow verified = SelectVerifiedWindow(windows, item.Account);
            if (verified != null)
            {
                Win32.FocusWindow(new IntPtr(verified.Hwnd));
                HideGenericWorkbenchWindows(item.ProcessId, verified.Hwnd);
                HideTransientQianNiuWindows(item.ProcessId);
                return true;
            }

            if (!usedTray && item.MainHwnd != 0 && IsRealWorkbenchTitle(item.Title, item.Account))
            {
                Win32.FocusWindow(new IntPtr(item.MainHwnd));
                HideGenericWorkbenchWindows(item.ProcessId, item.MainHwnd);
                HideTransientQianNiuWindows(item.ProcessId);
                return true;
            }

            if (usedTray)
                HideGenericWorkbenchWindows(item.ProcessId, 0);
            HideTransientQianNiuWindows(item.ProcessId);
            return false;
        }

        private static bool OpenRefundManager(QianNiuAccount item, bool requireAccountSelector)
        {
            if (!PrepareAccountForProtocol(item))
                return false;

            if (!OpenRefundManagementProtocol(item.Account, requireAccountSelector))
                return false;

            Thread.Sleep(2200);
            HideTransientQianNiuWindows(item.ProcessId);
            return true;
        }

        private static bool PrepareAccountForProtocol(QianNiuAccount item)
        {
            if (OpenAccount(item))
                return true;

            HideTransientQianNiuWindows(item.ProcessId);
            return item.ProcessId != 0;
        }

        private static bool OpenRefundManagementProtocol(string accountName, bool requireAccountSelector)
        {
            if (WwCmdProtocolLauncher.Open(RefundManagementUri, accountName, requireAccountSelector))
                return true;

            if (requireAccountSelector)
                return false;

            ProcessStartInfo startInfo = new ProcessStartInfo(RefundManagementUri);
            startInfo.UseShellExecute = true;
            Process.Start(startInfo);
            return true;
        }

        private static TopWindow WaitForLargeWorkbenchWindow(QianNiuAccount item, int timeoutMs)
        {
            Stopwatch watch = Stopwatch.StartNew();
            while (watch.ElapsedMilliseconds < timeoutMs)
            {
                List<TopWindow> windows = Win32.GetTopWindows().FindAll(delegate(TopWindow w) { return w.ProcessId == item.ProcessId; });
                TopWindow verified = SelectVerifiedWindow(windows, item.Account);
                if (IsLargeVisibleWindow(verified))
                    return verified;

                TopWindow best = SelectBestWindow(windows, item.Account);
                if (IsLargeVisibleWindow(best))
                    return best;

                foreach (TopWindow window in windows)
                {
                    if (IsLargeVisibleWindow(window) && Contains(window.Title, WorkbenchCn))
                        return window;
                }
                Thread.Sleep(300);
            }
            return null;
        }

        private static bool IsLargeVisibleWindow(TopWindow window)
        {
            if (window == null || !window.Visible)
                return false;
            Rectangle bounds;
            if (!Win32.GetWindowBounds(new IntPtr(window.Hwnd), out bounds))
                return false;
            return bounds.Width >= 600 && bounds.Height >= 400;
        }

        private static QianNiuAccount FindAccount(List<QianNiuAccount> accounts, string requested)
        {
            foreach (QianNiuAccount account in accounts)
            {
                if (string.Equals(account.Account, requested, StringComparison.OrdinalIgnoreCase))
                    return account;
            }
            string prefix = AccountPrefix(requested);
            foreach (QianNiuAccount account in accounts)
            {
                if (string.Equals(AccountPrefix(account.Account), prefix, StringComparison.OrdinalIgnoreCase))
                    return account;
            }
            return null;
        }

        private static Dictionary<int, ProcessInfo> LoadProcessInfo()
        {
            Dictionary<int, ProcessInfo> map = new Dictionary<int, ProcessInfo>();
            try
            {
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher("SELECT ProcessId, ExecutablePath, CommandLine FROM Win32_Process"))
                {
                    foreach (ManagementObject row in searcher.Get())
                    {
                        using (row)
                        {
                            int pid = Convert.ToInt32(row["ProcessId"]);
                            map[pid] = new ProcessInfo
                            {
                                ExecutablePath = Convert.ToString(row["ExecutablePath"]) ?? "",
                                CommandLine = Convert.ToString(row["CommandLine"]) ?? ""
                            };
                        }
                    }
                }
            }
            catch
            {
            }
            return map;
        }

        private static string SafePath(Process process)
        {
            try { return process.MainModule.FileName; }
            catch { return ""; }
        }

        private static string PickAccountTitle(List<TopWindow> windows)
        {
            foreach (TopWindow window in windows)
            {
                if (Contains(window.Title, ReceptionCn))
                    return window.Title;
            }
            foreach (TopWindow window in windows)
            {
                if (Contains(window.Title, NotifyCn))
                    return window.Title;
            }
            return "";
        }

        private static string AccountNameFromTitle(string title)
        {
            if (string.IsNullOrWhiteSpace(title))
                return "";
            foreach (string marker in new string[] { ReceptionCn, NotifyCn })
            {
                int index = title.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
                if (index >= 0)
                    return title.Substring(0, index).Trim().TrimEnd('-', ':', '：', ' ');
            }
            return "";
        }

        private static TopWindow SelectBestWindow(List<TopWindow> windows, string accountName)
        {
            TopWindow found = FirstMatching(windows, accountName, ReceptionCn);
            if (found != null)
                return found;
            found = FirstMatching(windows, accountName, QianNiuCn + WorkbenchCn);
            if (found != null)
                return found;
            foreach (TopWindow window in windows)
            {
                if (Contains(window.Title, ReceptionCn))
                    return window;
            }
            foreach (TopWindow window in windows)
            {
                if (Contains(window.Title, QianNiuCn + WorkbenchCn))
                    return window;
            }
            foreach (TopWindow window in windows)
            {
                if (window.Visible && !string.IsNullOrWhiteSpace(window.Title) && !IsTransientQianNiuWindow(window))
                    return window;
            }
            return null;
        }

        private static TopWindow FirstMatching(List<TopWindow> windows, string account, string marker)
        {
            TopWindow best = null;
            foreach (TopWindow window in windows)
            {
                if (!Contains(window.Title, account) || !Contains(window.Title, marker))
                    continue;
                if (best == null || (window.Visible && !best.Visible) || (!window.Iconic && best.Iconic))
                    best = window;
            }
            return best;
        }

        private static TopWindow SelectVerifiedWindow(List<TopWindow> windows, string accountName)
        {
            foreach (TopWindow window in windows)
            {
                if (window.Visible && IsRealWorkbenchTitle(window.Title, accountName))
                    return window;
            }
            return null;
        }

        private static bool IsRealWorkbenchTitle(string title, string accountName)
        {
            if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(accountName))
                return false;
            if (string.Equals(title, QianNiuCn + WorkbenchCn, StringComparison.OrdinalIgnoreCase))
                return false;
            return Contains(title, accountName) &&
                   (Contains(title, ReceptionCn) || Contains(title, QianNiuCn + WorkbenchCn));
        }

        private static TrayButton FindTrayButton(List<TrayButton> buttons, string accountName)
        {
            if (string.IsNullOrWhiteSpace(accountName))
                return null;
            string prefix = AccountPrefix(accountName);
            foreach (TrayButton button in buttons)
            {
                if (Contains(button.Text, accountName))
                    return button;
            }
            if (!string.IsNullOrWhiteSpace(prefix) && !string.Equals(prefix, accountName, StringComparison.OrdinalIgnoreCase))
            {
                foreach (TrayButton button in buttons)
                {
                    if (Contains(button.Text, prefix))
                        return button;
                }
            }
            return null;
        }

        private static string AccountPrefix(string accountName)
        {
            if (accountName == null)
                return "";
            int index = accountName.IndexOf(':');
            return index > 0 ? accountName.Substring(0, index) : accountName;
        }

        private static void HideGenericWorkbenchWindows(int processId, long exceptHwnd)
        {
            foreach (TopWindow window in Win32.GetTopWindows())
            {
                if (window.ProcessId == processId &&
                    window.Visible &&
                    window.Hwnd != exceptHwnd &&
                    string.Equals(window.Title, QianNiuCn + WorkbenchCn, StringComparison.OrdinalIgnoreCase))
                {
                    Win32.ShowWindow(new IntPtr(window.Hwnd), 0);
                }
            }
        }

        private static void HideTransientQianNiuWindows(int processId)
        {
            foreach (TopWindow window in Win32.GetTopWindows())
            {
                if (window.ProcessId == processId && window.Visible && IsTransientQianNiuWindow(window))
                    Win32.ShowWindow(new IntPtr(window.Hwnd), 0);
            }
        }

        private static bool IsTransientQianNiuWindow(TopWindow window)
        {
            return Contains(window.Title, NotifyCn);
        }

        private static bool Contains(string value, string needle)
        {
            return value != null && needle != null && value.IndexOf(needle, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static string FirstNonEmpty(params string[] values)
        {
            foreach (string value in values)
            {
                if (!string.IsNullOrWhiteSpace(value))
                    return value;
            }
            return "";
        }

        private sealed class ProcessInfo
        {
            public string ExecutablePath;
            public string CommandLine;
        }
    }

    public static class WwCmdProtocolLauncher
    {
        private const string AccountSelectorTitle = "\u8bf7\u9009\u62e9\u5df2\u767b\u5f55\u7684\u5e10\u53f7";
        private const string OkButtonText = "\u786e \u5b9a";
        private const int LB_GETCOUNT = 0x018B;
        private const int LB_GETTEXTLEN = 0x018A;
        private const int LB_GETTEXT = 0x0189;
        private const int LB_SETCURSEL = 0x0186;
        private const int LB_GETCURSEL = 0x0188;
        private const int BM_CLICK = 0x00F5;

        public static bool Open(string uri, string accountName, bool requireAccountSelector)
        {
            string wwcmd = ResolveWwCmdPath();
            if (string.IsNullOrWhiteSpace(wwcmd) || !File.Exists(wwcmd))
                return false;

            if (requireAccountSelector)
                ClearRememberedSelection();

            Process process = null;
            try
            {
                process = Process.Start(new ProcessStartInfo
                {
                    FileName = wwcmd,
                    Arguments = uri,
                    UseShellExecute = false
                });
                if (process == null)
                    return false;

                SelectorResult selectorResult = WaitForAndSelectAccount(process, accountName, requireAccountSelector ? 10000 : 4500);
                if (selectorResult == SelectorResult.Selected)
                {
                    WaitForExitQuietly(process, 8000);
                    return true;
                }

                if (selectorResult == SelectorResult.NoSelector)
                    return !requireAccountSelector;

                return false;
            }
            catch
            {
                return false;
            }
            finally
            {
                if (process != null)
                    process.Dispose();
            }
        }

        private static void ClearRememberedSelection()
        {
            try
            {
                using (Microsoft.Win32.RegistryKey key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\AliIMX\Selects", true))
                {
                    if (key != null)
                        key.DeleteValue("remember", false);
                }
            }
            catch
            {
            }
        }

        private static SelectorResult WaitForAndSelectAccount(Process process, string accountName, int timeoutMs)
        {
            Stopwatch watch = Stopwatch.StartNew();
            while (watch.ElapsedMilliseconds < timeoutMs)
            {
                SelectorWindow selector = FindSelectorWindow(process.Id);
                if (selector != null)
                    return SelectAccount(selector, accountName) ? SelectorResult.Selected : SelectorResult.AccountNotFound;

                try
                {
                    if (process.HasExited)
                        return SelectorResult.NoSelector;
                }
                catch
                {
                    return SelectorResult.NoSelector;
                }

                Thread.Sleep(200);
            }

            return SelectorResult.TimedOut;
        }

        private static SelectorWindow FindSelectorWindow(int processId)
        {
            SelectorWindow found = null;
            EnumWindows(delegate(IntPtr hwnd, IntPtr lParam)
            {
                if (found != null)
                    return true;

                uint pid;
                GetWindowThreadProcessId(hwnd, out pid);
                if ((int)pid != processId)
                    return true;

                if (!string.Equals(GetWindowTextValue(hwnd), AccountSelectorTitle, StringComparison.Ordinal))
                    return true;

                SelectorWindow selector = new SelectorWindow { DialogHwnd = hwnd };
                EnumChildWindows(hwnd, delegate(IntPtr child, IntPtr childParam)
                {
                    string cls = GetClassNameValue(child);
                    if (string.Equals(cls, "ListBox", StringComparison.OrdinalIgnoreCase))
                    {
                        selector.ListBoxHwnd = child;
                    }
                    else if (string.Equals(cls, "Button", StringComparison.OrdinalIgnoreCase) &&
                             string.Equals(NormalizeButtonText(GetWindowTextValue(child)), NormalizeButtonText(OkButtonText), StringComparison.Ordinal))
                    {
                        selector.OkButtonHwnd = child;
                    }
                    return true;
                }, IntPtr.Zero);

                if (selector.ListBoxHwnd != IntPtr.Zero && selector.OkButtonHwnd != IntPtr.Zero)
                    found = selector;
                return true;
            }, IntPtr.Zero);
            return found;
        }

        private static bool SelectAccount(SelectorWindow selector, string accountName)
        {
            int count = SendMessage(selector.ListBoxHwnd, LB_GETCOUNT, IntPtr.Zero, IntPtr.Zero).ToInt32();
            if (count <= 0)
                return false;

            string prefix = AccountPrefix(accountName);
            for (int i = 0; i < count; i++)
            {
                string text = GetListBoxItemText(selector.ListBoxHwnd, i);
                if (!IsAccountMatch(text, accountName, prefix))
                    continue;

                SendMessage(selector.ListBoxHwnd, LB_SETCURSEL, (IntPtr)i, IntPtr.Zero);
                Thread.Sleep(120);
                int selected = SendMessage(selector.ListBoxHwnd, LB_GETCURSEL, IntPtr.Zero, IntPtr.Zero).ToInt32();
                if (selected != i)
                    return false;

                SendMessage(selector.OkButtonHwnd, BM_CLICK, IntPtr.Zero, IntPtr.Zero);
                return true;
            }
            return false;
        }

        private static string GetListBoxItemText(IntPtr listBox, int index)
        {
            int length = SendMessage(listBox, LB_GETTEXTLEN, (IntPtr)index, IntPtr.Zero).ToInt32();
            if (length < 0)
                return "";

            StringBuilder builder = new StringBuilder(Math.Max(length + 32, 256));
            SendMessage(listBox, LB_GETTEXT, (IntPtr)index, builder);
            return builder.ToString();
        }

        private static bool IsAccountMatch(string listText, string accountName, string prefix)
        {
            if (string.IsNullOrWhiteSpace(listText))
                return false;
            if (!string.IsNullOrWhiteSpace(accountName) &&
                listText.IndexOf(accountName, StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
            return !string.IsNullOrWhiteSpace(prefix) &&
                   listText.IndexOf(prefix, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static string AccountPrefix(string accountName)
        {
            if (accountName == null)
                return "";
            int index = accountName.IndexOf(':');
            return index > 0 ? accountName.Substring(0, index) : accountName;
        }

        private static void WaitForExitQuietly(Process process, int timeoutMs)
        {
            try
            {
                process.WaitForExit(timeoutMs);
            }
            catch
            {
            }
        }

        private static string ResolveWwCmdPath()
        {
            string path = WwCmdPathFromRegistry(Microsoft.Win32.Registry.CurrentUser, @"Software\Classes\aliim\shell\open\command");
            if (!string.IsNullOrWhiteSpace(path))
                return path;

            path = WwCmdPathFromRegistry(Microsoft.Win32.Registry.ClassesRoot, @"aliim\shell\open\command");
            if (!string.IsNullOrWhiteSpace(path))
                return path;

            return WwCmdPathFromInstallDirectory();
        }

        private static string WwCmdPathFromRegistry(Microsoft.Win32.RegistryKey root, string subKey)
        {
            try
            {
                using (Microsoft.Win32.RegistryKey key = root.OpenSubKey(subKey))
                {
                    if (key == null)
                        return "";

                    string command = Convert.ToString(key.GetValue("")) ?? "";
                    string path = ParseExecutablePath(command);
                    return File.Exists(path) ? path : "";
                }
            }
            catch
            {
                return "";
            }
        }

        private static string ParseExecutablePath(string command)
        {
            if (string.IsNullOrWhiteSpace(command))
                return "";

            command = Environment.ExpandEnvironmentVariables(command.Trim());
            if (command.StartsWith("\"", StringComparison.Ordinal))
            {
                int end = command.IndexOf('"', 1);
                return end > 1 ? command.Substring(1, end - 1) : "";
            }

            int space = command.IndexOf(' ');
            return space > 0 ? command.Substring(0, space) : command;
        }

        private static string WwCmdPathFromInstallDirectory()
        {
            string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "AliWorkbench");
            if (!Directory.Exists(root))
                return "";

            string best = "";
            DateTime bestWriteTime = DateTime.MinValue;
            try
            {
                foreach (string file in Directory.GetFiles(root, "wwcmd.exe", SearchOption.AllDirectories))
                {
                    DateTime writeTime = File.GetLastWriteTime(file);
                    if (string.IsNullOrWhiteSpace(best) || writeTime > bestWriteTime)
                    {
                        best = file;
                        bestWriteTime = writeTime;
                    }
                }
            }
            catch
            {
            }
            return best;
        }

        private static string GetWindowTextValue(IntPtr hwnd)
        {
            int length = GetWindowTextLength(hwnd);
            StringBuilder builder = new StringBuilder(Math.Max(length + 1, 256));
            GetWindowText(hwnd, builder, builder.Capacity);
            return builder.ToString();
        }

        private static string GetClassNameValue(IntPtr hwnd)
        {
            StringBuilder builder = new StringBuilder(256);
            GetClassName(hwnd, builder, builder.Capacity);
            return builder.ToString();
        }

        private static string NormalizeButtonText(string value)
        {
            return (value ?? "").Replace(" ", "");
        }

        private enum SelectorResult
        {
            NoSelector,
            Selected,
            AccountNotFound,
            TimedOut
        }

        private sealed class SelectorWindow
        {
            public IntPtr DialogHwnd;
            public IntPtr ListBoxHwnd;
            public IntPtr OkButtonHwnd;
        }

        public delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

        [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc proc, IntPtr lParam);
        [DllImport("user32.dll")] private static extern bool EnumChildWindows(IntPtr parent, EnumWindowsProc proc, IntPtr lParam);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr hwnd, StringBuilder text, int maxCount);
        [DllImport("user32.dll")] private static extern int GetWindowTextLength(IntPtr hwnd);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hwnd, StringBuilder text, int maxCount);
        [DllImport("user32.dll", EntryPoint = "SendMessageW")] private static extern IntPtr SendMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll", EntryPoint = "SendMessageW", CharSet = CharSet.Unicode)] private static extern IntPtr SendMessage(IntPtr hwnd, int msg, IntPtr wParam, StringBuilder lParam);
    }

    public sealed class TrayButton
    {
        public string Area;
        public long ToolbarHwnd;
        public int Index;
        public int Id;
        public string Text;
        public int X;
        public int Y;
        public int W;
        public int H;
        public long OwnerHwnd;
        public int NotifyId;
        public int CallbackMessage;
    }

    public static class TrayButtonReader
    {
        private const int WM_USER = 0x0400;
        private const int TB_BUTTONCOUNT = WM_USER + 24;
        private const int TB_GETBUTTON = WM_USER + 23;
        private const int TB_GETBUTTONTEXTW = WM_USER + 75;
        private const int TB_GETITEMRECT = WM_USER + 29;
        private const int WM_MOUSEMOVE = 0x0200;
        private const int WM_LBUTTONDOWN = 0x0201;
        private const int WM_LBUTTONUP = 0x0202;
        private const int NIN_SELECT = WM_USER;
        private const int MK_LBUTTON = 0x0001;
        private const uint PROCESS_VM_OPERATION = 0x0008;
        private const uint PROCESS_VM_READ = 0x0010;
        private const uint PROCESS_VM_WRITE = 0x0020;
        private const uint PROCESS_QUERY_INFORMATION = 0x0400;
        private const uint MEM_COMMIT = 0x1000;
        private const uint MEM_RELEASE = 0x8000;
        private const uint PAGE_READWRITE = 0x04;

        public static List<TrayButton> Enumerate()
        {
            List<TrayButton> result = new List<TrayButton>();
            foreach (ToolbarRef toolbar in FindToolbars())
                ReadToolbar(toolbar, result);
            return result;
        }

        public static bool Invoke(TrayButton button)
        {
            if (button == null)
                return false;
            int centerX = button.X + button.W / 2;
            int centerY = button.Y + button.H / 2;
            if (button.OwnerHwnd != 0 && button.CallbackMessage != 0)
                return InvokeNotifyIconCallbackNoCursor(button.OwnerHwnd, button.NotifyId, button.CallbackMessage, centerX, centerY);
            return InvokeToolbarButtonNoCursor(button.ToolbarHwnd, centerX, centerY);
        }

        private static List<ToolbarRef> FindToolbars()
        {
            List<ToolbarRef> list = new List<ToolbarRef>();
            IntPtr shell = FindWindow("Shell_TrayWnd", null);
            IntPtr tray = FindWindowEx(shell, IntPtr.Zero, "TrayNotifyWnd", null);
            IntPtr pager = FindWindowEx(tray, IntPtr.Zero, "SysPager", null);
            AddToolbar(list, "notify_pager", FindWindowEx(pager, IntPtr.Zero, "ToolbarWindow32", null));
            AddToolbar(list, "notify", FindWindowEx(tray, IntPtr.Zero, "ToolbarWindow32", null));
            IntPtr overflow = FindWindow("NotifyIconOverflowWindow", null);
            AddToolbar(list, "notify_overflow", FindWindowEx(overflow, IntPtr.Zero, "ToolbarWindow32", null));
            return list;
        }

        private static void AddToolbar(List<ToolbarRef> list, string area, IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero)
                return;
            foreach (ToolbarRef item in list)
            {
                if (item.Hwnd == hwnd)
                    return;
            }
            list.Add(new ToolbarRef { Area = area, Hwnd = hwnd });
        }

        private static void ReadToolbar(ToolbarRef toolbar, List<TrayButton> result)
        {
            uint pid;
            GetWindowThreadProcessId(toolbar.Hwnd, out pid);
            IntPtr process = OpenProcess(PROCESS_VM_OPERATION | PROCESS_VM_READ | PROCESS_VM_WRITE | PROCESS_QUERY_INFORMATION, false, pid);
            if (process == IntPtr.Zero)
                return;

            IntPtr remoteButton = VirtualAllocEx(process, IntPtr.Zero, (UIntPtr)128, MEM_COMMIT, PAGE_READWRITE);
            IntPtr remoteText = VirtualAllocEx(process, IntPtr.Zero, (UIntPtr)2048, MEM_COMMIT, PAGE_READWRITE);
            IntPtr remoteRect = VirtualAllocEx(process, IntPtr.Zero, (UIntPtr)64, MEM_COMMIT, PAGE_READWRITE);
            try
            {
                int count = SendMessage(toolbar.Hwnd, TB_BUTTONCOUNT, IntPtr.Zero, IntPtr.Zero).ToInt32();
                for (int i = 0; i < count; i++)
                {
                    SendMessage(toolbar.Hwnd, TB_GETBUTTON, (IntPtr)i, remoteButton);
                    byte[] buttonBytes = new byte[64];
                    IntPtr read;
                    ReadProcessMemory(process, remoteButton, buttonBytes, buttonBytes.Length, out read);

                    int id;
                    IntPtr data;
                    if (IntPtr.Size == 8)
                    {
                        TBBUTTON64 button = BytesToStruct<TBBUTTON64>(buttonBytes);
                        id = button.idCommand;
                        data = button.dwData;
                    }
                    else
                    {
                        TBBUTTON32 button = BytesToStruct<TBBUTTON32>(buttonBytes);
                        id = button.idCommand;
                        data = button.dwData;
                    }

                    SendMessage(toolbar.Hwnd, TB_GETBUTTONTEXTW, (IntPtr)id, remoteText);
                    string text = ReadText(process, remoteText, 1024);
                    SendMessage(toolbar.Hwnd, TB_GETITEMRECT, (IntPtr)i, remoteRect);
                    byte[] rectBytes = new byte[16];
                    ReadProcessMemory(process, remoteRect, rectBytes, rectBytes.Length, out read);
                    RECT rect = BytesToStruct<RECT>(rectBytes);
                    POINT point = new POINT { X = rect.Left, Y = rect.Top };
                    ClientToScreen(toolbar.Hwnd, ref point);

                    long ownerHwnd = 0;
                    int notifyId = 0;
                    int callbackMessage = 0;
                    if (data != IntPtr.Zero)
                    {
                        byte[] trayData = new byte[32];
                        ReadProcessMemory(process, data, trayData, trayData.Length, out read);
                        if (IntPtr.Size == 8)
                        {
                            ownerHwnd = BitConverter.ToInt64(trayData, 0);
                            notifyId = BitConverter.ToInt32(trayData, 8);
                            callbackMessage = BitConverter.ToInt32(trayData, 12);
                        }
                        else
                        {
                            ownerHwnd = BitConverter.ToInt32(trayData, 0);
                            notifyId = BitConverter.ToInt32(trayData, 4);
                            callbackMessage = BitConverter.ToInt32(trayData, 8);
                        }
                    }

                    result.Add(new TrayButton
                    {
                        Area = toolbar.Area,
                        ToolbarHwnd = toolbar.Hwnd.ToInt64(),
                        Index = i,
                        Id = id,
                        Text = text,
                        X = point.X,
                        Y = point.Y,
                        W = rect.Right - rect.Left,
                        H = rect.Bottom - rect.Top,
                        OwnerHwnd = ownerHwnd,
                        NotifyId = notifyId,
                        CallbackMessage = callbackMessage
                    });
                }
            }
            finally
            {
                if (remoteButton != IntPtr.Zero) VirtualFreeEx(process, remoteButton, UIntPtr.Zero, MEM_RELEASE);
                if (remoteText != IntPtr.Zero) VirtualFreeEx(process, remoteText, UIntPtr.Zero, MEM_RELEASE);
                if (remoteRect != IntPtr.Zero) VirtualFreeEx(process, remoteRect, UIntPtr.Zero, MEM_RELEASE);
                CloseHandle(process);
            }
        }

        private static string ReadText(IntPtr process, IntPtr remote, int chars)
        {
            byte[] buffer = new byte[chars * 2];
            IntPtr read;
            if (!ReadProcessMemory(process, remote, buffer, buffer.Length, out read))
                return "";
            string value = Encoding.Unicode.GetString(buffer);
            int nul = value.IndexOf('\0');
            return nul >= 0 ? value.Substring(0, nul) : value;
        }

        private static T BytesToStruct<T>(byte[] bytes)
        {
            GCHandle handle = GCHandle.Alloc(bytes, GCHandleType.Pinned);
            try { return (T)Marshal.PtrToStructure(handle.AddrOfPinnedObject(), typeof(T)); }
            finally { handle.Free(); }
        }

        private static bool InvokeToolbarButtonNoCursor(long toolbarHwnd, int screenX, int screenY)
        {
            IntPtr toolbar = new IntPtr(toolbarHwnd);
            POINT point = new POINT { X = screenX, Y = screenY };
            if (!ScreenToClient(toolbar, ref point))
                return false;
            int lp = ((point.Y & 0xffff) << 16) | (point.X & 0xffff);
            PostMessage(toolbar, WM_MOUSEMOVE, IntPtr.Zero, new IntPtr(lp));
            Thread.Sleep(60);
            PostMessage(toolbar, WM_LBUTTONDOWN, new IntPtr(MK_LBUTTON), new IntPtr(lp));
            Thread.Sleep(80);
            PostMessage(toolbar, WM_LBUTTONUP, IntPtr.Zero, new IntPtr(lp));
            return true;
        }

        private static bool InvokeNotifyIconCallbackNoCursor(long ownerHwnd, int notifyId, int callbackMessage, int screenX, int screenY)
        {
            if (ownerHwnd == 0 || callbackMessage == 0)
                return false;
            IntPtr hwnd = new IntPtr(ownerHwnd);
            IntPtr oldWParam = new IntPtr(notifyId);
            PostMessage(hwnd, callbackMessage, oldWParam, new IntPtr(WM_MOUSEMOVE));
            Thread.Sleep(40);
            PostMessage(hwnd, callbackMessage, oldWParam, new IntPtr(WM_LBUTTONDOWN));
            Thread.Sleep(70);
            PostMessage(hwnd, callbackMessage, oldWParam, new IntPtr(WM_LBUTTONUP));
            Thread.Sleep(120);
            PostMessage(hwnd, callbackMessage, oldWParam, new IntPtr(NIN_SELECT));
            IntPtr v4WParam = MakeLParam(screenX, screenY);
            IntPtr v4LParam = MakeLParam(NIN_SELECT, notifyId);
            Thread.Sleep(120);
            PostMessage(hwnd, callbackMessage, v4WParam, v4LParam);
            return true;
        }

        private static IntPtr MakeLParam(int lo, int hi)
        {
            int value = (lo & 0xffff) | ((hi & 0xffff) << 16);
            return new IntPtr(value);
        }

        private sealed class ToolbarRef
        {
            public string Area;
            public IntPtr Hwnd;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT { public int Left; public int Top; public int Right; public int Bottom; }
        [StructLayout(LayoutKind.Sequential)]
        private struct POINT { public int X; public int Y; }
        [StructLayout(LayoutKind.Sequential)]
        private struct TBBUTTON64
        {
            public int iBitmap;
            public int idCommand;
            public byte fsState;
            public byte fsStyle;
            public byte b0;
            public byte b1;
            public byte b2;
            public byte b3;
            public byte b4;
            public byte b5;
            public IntPtr dwData;
            public IntPtr iString;
        }
        [StructLayout(LayoutKind.Sequential)]
        private struct TBBUTTON32
        {
            public int iBitmap;
            public int idCommand;
            public byte fsState;
            public byte fsStyle;
            public byte b0;
            public byte b1;
            public IntPtr dwData;
            public IntPtr iString;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindow(string cls, string name);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr childAfter, string cls, string name);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
        [DllImport("user32.dll", EntryPoint = "SendMessageW")] private static extern IntPtr SendMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")] private static extern bool ClientToScreen(IntPtr hwnd, ref POINT point);
        [DllImport("user32.dll")] private static extern bool ScreenToClient(IntPtr hwnd, ref POINT point);
        [DllImport("kernel32.dll")] private static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
        [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
        [DllImport("kernel32.dll")] private static extern IntPtr VirtualAllocEx(IntPtr handle, IntPtr address, UIntPtr size, uint type, uint protect);
        [DllImport("kernel32.dll")] private static extern bool VirtualFreeEx(IntPtr handle, IntPtr address, UIntPtr size, uint type);
        [DllImport("kernel32.dll")] private static extern bool ReadProcessMemory(IntPtr handle, IntPtr address, byte[] buffer, int size, out IntPtr read);
    }

    public static class Win32
    {
        public static List<TopWindow> GetTopWindows()
        {
            List<TopWindow> result = new List<TopWindow>();
            EnumWindows(delegate(IntPtr hwnd, IntPtr lParam)
            {
                int length = GetWindowTextLength(hwnd);
                StringBuilder builder = new StringBuilder(Math.Max(length + 1, 256));
                GetWindowText(hwnd, builder, builder.Capacity);
                uint pid;
                GetWindowThreadProcessId(hwnd, out pid);
                result.Add(new TopWindow
                {
                    Hwnd = hwnd.ToInt64(),
                    ProcessId = (int)pid,
                    Title = builder.ToString(),
                    Visible = IsWindowVisible(hwnd),
                    Iconic = IsIconic(hwnd)
                });
                return true;
            }, IntPtr.Zero);
            return result;
        }

        public static bool GetWindowBounds(IntPtr hwnd, out Rectangle bounds)
        {
            RECT rect;
            if (!GetWindowRect(hwnd, out rect))
            {
                bounds = Rectangle.Empty;
                return false;
            }
            bounds = Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom);
            return true;
        }

        public static void FocusWindow(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero)
                return;
            IntPtr topMost = new IntPtr(-1);
            IntPtr noTopMost = new IntPtr(-2);
            const uint SWP_NOMOVE = 0x0002;
            const uint SWP_NOSIZE = 0x0001;
            const uint SWP_SHOWWINDOW = 0x0040;
            ShowWindowAsync(hwnd, 9);
            ShowWindow(hwnd, 9);
            Thread.Sleep(150);
            BringWindowToTop(hwnd);
            SetWindowPos(hwnd, topMost, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_SHOWWINDOW);
            Thread.Sleep(80);
            try
            {
                IntPtr foreground = GetForegroundWindow();
                uint foregroundPid;
                uint foregroundThread = GetWindowThreadProcessId(foreground, out foregroundPid);
                uint targetPid;
                uint targetThread = GetWindowThreadProcessId(hwnd, out targetPid);
                uint currentThread = GetCurrentThreadId();
                AttachThreadInput(currentThread, targetThread, true);
                if (foregroundThread != 0)
                    AttachThreadInput(foregroundThread, targetThread, true);
                SetForegroundWindow(hwnd);
                BringWindowToTop(hwnd);
                if (foregroundThread != 0)
                    AttachThreadInput(foregroundThread, targetThread, false);
                AttachThreadInput(currentThread, targetThread, false);
            }
            catch
            {
                SetForegroundWindow(hwnd);
            }
            SetForegroundWindow(hwnd);
            SetWindowPos(hwnd, noTopMost, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_SHOWWINDOW);
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT { public int Left; public int Top; public int Right; public int Bottom; }

        public delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

        [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc proc, IntPtr lParam);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hwnd);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr hwnd, StringBuilder text, int maxCount);
        [DllImport("user32.dll")] private static extern int GetWindowTextLength(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);
        [DllImport("user32.dll")] private static extern bool ShowWindowAsync(IntPtr hwnd, int cmd);
        [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hwnd, int cmd);
        [DllImport("user32.dll")] private static extern bool BringWindowToTop(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr insertAfter, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
        [DllImport("user32.dll")] private static extern bool AttachThreadInput(uint attach, uint attachTo, bool attachInput);
    }
}
