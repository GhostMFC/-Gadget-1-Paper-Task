using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace PaperTaskWidget
{
    internal static class Texts
    {
        public static string U(params int[] codes)
        {
            var builder = new StringBuilder(codes.Length);
            foreach (int code in codes)
            {
                builder.Append((char)code);
            }
            return builder.ToString();
        }

        public static readonly string AppName = U(32440, 19978, 20219, 21153);
        public static readonly string CompletedDate = U(23436, 25104, 26085, 26399);
        public static readonly string NoCompleted = U(20170, 22825, 36824, 27809, 26377, 23436, 25104, 20219, 21153);
        public static readonly string ShowNumbers = U(26174, 31034, 24207, 21495);
        public static readonly string SaveNow = U(31435, 21363, 20445, 23384);
        public static readonly string TodayDone = U(20170, 26085, 24050, 23436, 25104);
        public static readonly string ArchiveFolder = U(21382, 21490, 25991, 20214, 22841);
        public static readonly string HideToTray = U(38544, 34255, 21040, 25176, 30424);
        public static readonly string WindowWidth = U(31383, 21475, 23485, 24230);
        public static readonly string WidthNarrow = U(31364, 32, 54, 32, 99, 109);
        public static readonly string WidthNormal = U(26631, 20934, 32, 56, 32, 99, 109);
        public static readonly string WidthWide = U(23485, 32, 49, 48, 32, 99, 109);
        public static readonly string WidthWider = U(24456, 23485, 32, 49, 50, 32, 99, 109);
        public static readonly string ShowNote = U(26174, 31034, 20415, 31614);
        public static readonly string HideNote = U(38544, 34255, 20415, 31614);
        public static readonly string Exit = U(36864, 20986);
        public static readonly string Check = "\u2713";
    }

    internal sealed class TaskItem
    {
        public string task { get; set; }
        public string source_text { get; set; }
        public string completed_at { get; set; }
    }

    internal sealed class CompletedState
    {
        public string date { get; set; }
        public string updated_at { get; set; }
        public string archived_at { get; set; }
        public List<TaskItem> completed { get; set; }
    }

    internal sealed class SettingsState
    {
        public bool ShowNumbers = true;
        public int? Left;
        public int? Top;
        public int? Width;
    }

    internal static class StartupTrace
    {
        private static readonly bool Enabled = Environment.GetEnvironmentVariable("PAPER_TASK_DEBUG") == "1";

        public static void Write(string step)
        {
            if (!Enabled)
            {
                return;
            }

            try
            {
                string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "paper_task_data");
                Directory.CreateDirectory(dir);
                File.AppendAllText(
                    Path.Combine(dir, "startup_trace.txt"),
                    DateTime.Now.ToString("HH:mm:ss.fff") + " " + step + Environment.NewLine,
                    Encoding.UTF8
                );
            }
            catch
            {
            }
        }

        public static void Clear()
        {
            try
            {
                string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "paper_task_data", "startup_trace.txt");
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch
            {
            }
        }
    }

    internal sealed class Store
    {
        private readonly JavaScriptSerializer serializer = new JavaScriptSerializer();

        public Store(string baseDirectory)
        {
            DataDir = Path.Combine(baseDirectory, "paper_task_data");
            ArchiveDir = Path.Combine(DataDir, "archive");
            CurrentTasksFile = Path.Combine(DataDir, "current_tasks.txt");
            CompletedJsonFile = Path.Combine(DataDir, "completed_today.json");
            CompletedTextFile = Path.Combine(DataDir, "completed_today.txt");
            SettingsFile = Path.Combine(DataDir, "settings.json");
            EnsureFolders();
        }

        public string DataDir { get; private set; }
        public string ArchiveDir { get; private set; }
        public string CurrentTasksFile { get; private set; }
        public string CompletedJsonFile { get; private set; }
        public string CompletedTextFile { get; private set; }
        public string SettingsFile { get; private set; }

        public void EnsureFolders()
        {
            Directory.CreateDirectory(DataDir);
            Directory.CreateDirectory(ArchiveDir);
        }

        public string[] LoadCurrentTasks()
        {
            EnsureFolders();
            if (!File.Exists(CurrentTasksFile))
            {
                return new string[0];
            }
            return File.ReadAllLines(CurrentTasksFile, Encoding.UTF8);
        }

        public void SaveCurrentTasks(IEnumerable<string> tasks)
        {
            WriteTextAtomic(CurrentTasksFile, string.Join(Environment.NewLine, tasks));
        }

        public SettingsState LoadSettings()
        {
            var settings = new SettingsState();
            if (!File.Exists(SettingsFile))
            {
                return settings;
            }

            try
            {
                var raw = File.ReadAllText(SettingsFile, Encoding.UTF8);
                var dict = serializer.Deserialize<Dictionary<string, object>>(raw);
                if (dict == null)
                {
                    return settings;
                }

                if (dict.ContainsKey("show_numbers"))
                {
                    settings.ShowNumbers = Convert.ToBoolean(dict["show_numbers"]);
                }
                if (dict.ContainsKey("left") && dict["left"] != null)
                {
                    settings.Left = Convert.ToInt32(dict["left"]);
                }
                if (dict.ContainsKey("top") && dict["top"] != null)
                {
                    settings.Top = Convert.ToInt32(dict["top"]);
                }
                if (dict.ContainsKey("width") && dict["width"] != null)
                {
                    settings.Width = Convert.ToInt32(dict["width"]);
                }
            }
            catch
            {
                MoveBroken(SettingsFile);
            }

            return settings;
        }

        public void SaveSettings(bool showNumbers, Point location, int windowWidth)
        {
            var payload = new Dictionary<string, object>
            {
                { "show_numbers", showNumbers },
                { "left", location.X },
                { "top", location.Y },
                { "width", windowWidth }
            };
            WriteJsonAtomic(SettingsFile, payload);
        }

        public CompletedState LoadCompleted()
        {
            var fallback = new CompletedState
            {
                date = TodayText(),
                completed = new List<TaskItem>()
            };

            if (!File.Exists(CompletedJsonFile))
            {
                return fallback;
            }

            try
            {
                var raw = File.ReadAllText(CompletedJsonFile, Encoding.UTF8);
                var state = serializer.Deserialize<CompletedState>(raw);
                if (state == null)
                {
                    return fallback;
                }
                if (string.IsNullOrWhiteSpace(state.date))
                {
                    state.date = TodayText();
                }
                if (state.completed == null)
                {
                    state.completed = new List<TaskItem>();
                }
                return state;
            }
            catch
            {
                MoveBroken(CompletedJsonFile);
                return fallback;
            }
        }

        public void SaveCompleted(string completedDate, List<TaskItem> completed)
        {
            var payload = new CompletedState
            {
                date = completedDate,
                updated_at = NowText(),
                completed = completed
            };
            WriteJsonAtomic(CompletedJsonFile, payload);
            WriteTextAtomic(CompletedTextFile, CompletedAsText(completedDate, completed));
        }

        public void ArchiveCompleted(string completedDate, List<TaskItem> completed)
        {
            if (string.IsNullOrWhiteSpace(completedDate) || completedDate == TodayText())
            {
                return;
            }

            var payload = new CompletedState
            {
                date = completedDate,
                archived_at = NowText(),
                completed = completed
            };
            string jsonPath = Path.Combine(ArchiveDir, completedDate + "_completed_tasks.json");
            string textPath = Path.Combine(ArchiveDir, completedDate + "_completed_tasks.txt");
            WriteJsonAtomic(jsonPath, payload);
            WriteTextAtomic(textPath, CompletedAsText(completedDate, completed));
        }

        public string CompletedAsText(string completedDate, List<TaskItem> completed)
        {
            var lines = new List<string>();
            lines.Add(Texts.CompletedDate + ": " + completedDate);
            lines.Add("");

            if (completed == null || completed.Count == 0)
            {
                lines.Add("(" + Texts.NoCompleted + ")");
            }
            else
            {
                for (int i = 0; i < completed.Count; i++)
                {
                    string time = "";
                    string completedAt = completed[i].completed_at ?? "";
                    if (completedAt.Length >= 19)
                    {
                        time = " [" + completedAt.Substring(11, 8) + "]";
                    }
                    lines.Add((i + 1).ToString() + "." + time + " " + completed[i].task);
                }
            }

            lines.Add("");
            return string.Join(Environment.NewLine, lines);
        }

        public void OpenPath(string path)
        {
            EnsureFolders();
            if (!File.Exists(path) && Path.HasExtension(path))
            {
                WriteTextAtomic(path, "");
            }
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }

        public static string TodayText()
        {
            return DateTime.Now.ToString("yyyy-MM-dd");
        }

        public static string NowText()
        {
            return DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss");
        }

        private void WriteJsonAtomic(string path, object value)
        {
            WriteTextAtomic(path, serializer.Serialize(value));
        }

        private static void WriteTextAtomic(string path, string text)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string tempPath = path + ".tmp";
            File.WriteAllText(tempPath, text ?? "", Encoding.UTF8);
            if (File.Exists(path))
            {
                File.Delete(path);
            }
            File.Move(tempPath, path);
        }

        private static void MoveBroken(string path)
        {
            try
            {
                if (File.Exists(path))
                {
                    File.Move(path, path + ".broken-" + DateTime.Now.ToString("yyyyMMddHHmmss"));
                }
            }
            catch
            {
            }
        }
    }

    internal sealed class TaskRow : UserControl
    {
        private const int DoneWidth = 36;
        private int numberWidth = 27;

        public TaskRow(Font taskFont, Color paper, Color ink, Color muted, Color hover)
        {
            BackColor = paper;
            Height = 29;
            Margin = new Padding(0, 0, 0, 1);

            NumberLabel = new Label();
            NumberLabel.BackColor = paper;
            NumberLabel.ForeColor = muted;
            NumberLabel.Font = new Font(taskFont.FontFamily, 10.5f, FontStyle.Regular);
            NumberLabel.TextAlign = ContentAlignment.MiddleRight;
            NumberLabel.AutoSize = false;
            Controls.Add(NumberLabel);

            TextBox = new TextBox();
            TextBox.BorderStyle = BorderStyle.None;
            TextBox.BackColor = paper;
            TextBox.ForeColor = ink;
            TextBox.Font = taskFont;
            TextBox.Multiline = false;
            TextBox.AcceptsReturn = false;
            TextBox.Margin = Padding.Empty;
            Controls.Add(TextBox);

            DonePanel = new Panel();
            DonePanel.BackColor = paper;
            DonePanel.Cursor = Cursors.Hand;
            Controls.Add(DonePanel);

            CheckLabel = new Label();
            CheckLabel.BackColor = paper;
            CheckLabel.ForeColor = hover;
            CheckLabel.Font = new Font(taskFont.FontFamily, 17f, FontStyle.Bold);
            CheckLabel.TextAlign = ContentAlignment.MiddleCenter;
            CheckLabel.AutoSize = false;
            DonePanel.Controls.Add(CheckLabel);
        }

        public Label NumberLabel { get; private set; }
        public TextBox TextBox { get; private set; }
        public Panel DonePanel { get; private set; }
        public Label CheckLabel { get; private set; }

        public void SetNumberWidth(int width)
        {
            numberWidth = width;
            LayoutChildren();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            LayoutChildren();
        }

        private void LayoutChildren()
        {
            if (NumberLabel == null || TextBox == null || DonePanel == null || CheckLabel == null)
            {
                return;
            }

            int rowWidth = Math.Max(120, ClientSize.Width);
            NumberLabel.Bounds = new Rectangle(0, 0, numberWidth - 6, Height);
            TextBox.Bounds = new Rectangle(numberWidth, 5, Math.Max(20, rowWidth - numberWidth - DoneWidth - 2), 22);
            DonePanel.Bounds = new Rectangle(rowWidth - DoneWidth, 0, DoneWidth, Height);
            CheckLabel.Bounds = new Rectangle(0, 0, DoneWidth, Height);
        }
    }

    internal sealed class TaskForm : Form
    {
        private readonly Store store;
        private readonly List<TaskRow> rows = new List<TaskRow>();
        private readonly List<TaskItem> completed;
        private readonly Timer saveTimer = new Timer();
        private readonly Timer dailyTimer = new Timer();
        private readonly Color paper = Color.FromArgb(244, 232, 189);
        private readonly Color paperDark = Color.FromArgb(232, 214, 159);
        private readonly Color edge = Color.FromArgb(205, 187, 130);
        private readonly Color ink = Color.FromArgb(48, 48, 44);
        private readonly Color muted = Color.FromArgb(120, 111, 80);
        private readonly Color hover = Color.FromArgb(143, 122, 50);

        private FlowLayoutPanel taskPanel;
        private Panel dragHandle;
        private ContextMenuStrip menu;
        private NotifyIcon trayIcon;
        private Font taskFont;
        private readonly List<ToolStripMenuItem> widthMenuItems = new List<ToolStripMenuItem>();
        private bool showNumbers;
        private bool isLoading;
        private bool isExiting;
        private bool dragging;
        private Point dragMouseStart;
        private Point dragWindowStart;
        private string completedDate;

        public TaskForm()
        {
            StartupTrace.Write("TaskForm ctor start");
            store = new Store(AppDomain.CurrentDomain.BaseDirectory);
            StartupTrace.Write("store ready");
            var settings = store.LoadSettings();
            StartupTrace.Write("settings loaded");
            showNumbers = settings.ShowNumbers;
            var completedState = store.LoadCompleted();
            StartupTrace.Write("completed loaded");
            completedDate = completedState.date;
            completed = completedState.completed ?? new List<TaskItem>();
            RolloverIfNeeded();
            StartupTrace.Write("rollover checked");

            BuildWindow(settings);
            StartupTrace.Write("window built");
            BuildMenu();
            StartupTrace.Write("menu built");
            BuildTray();
            StartupTrace.Write("tray built");
            LoadRows();
            StartupTrace.Write("rows loaded");
            WireTimers();
            StartupTrace.Write("timers wired");
        }

        protected override bool ShowWithoutActivation
        {
            get { return false; }
        }

        private void BuildWindow(SettingsState settings)
        {
            StartupTrace.Write("BuildWindow start");
            Text = Texts.AppName;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = false;
            StartPosition = FormStartPosition.Manual;
            BackColor = paper;
            DoubleBuffered = true;
            KeyPreview = true;

            using (Graphics graphics = CreateGraphics())
            {
                Width = settings.Width.HasValue
                    ? Clamp(settings.Width.Value, PixelsFromCm(5.0), PixelsFromCm(14.0))
                    : PixelsFromCm(6.0);
                Height = Math.Max(292, (int)Math.Round(8.0 / 2.54 * graphics.DpiY));
            }

            Rectangle workArea = Screen.PrimaryScreen.WorkingArea;
            Location = new Point(
                Math.Max(workArea.Left + 36, workArea.Right - Width - 38),
                workArea.Top + 45
            );
            if (settings.Left.HasValue && settings.Top.HasValue)
            {
                var saved = new Point(settings.Left.Value, settings.Top.Value);
                if (Screen.FromPoint(saved).WorkingArea.Contains(saved))
                {
                    Location = saved;
                }
            }
            ClampLocationToWorkArea();

            taskFont = ChooseTaskFont();

            dragHandle = new Panel();
            dragHandle.Height = 14;
            dragHandle.Dock = DockStyle.Top;
            dragHandle.BackColor = paperDark;
            dragHandle.Cursor = Cursors.SizeAll;
            dragHandle.MouseDown += StartDrag;
            dragHandle.MouseMove += MoveDrag;
            dragHandle.MouseUp += EndDrag;
            Controls.Add(dragHandle);

            taskPanel = new FlowLayoutPanel();
            taskPanel.Dock = DockStyle.Fill;
            taskPanel.FlowDirection = FlowDirection.TopDown;
            taskPanel.WrapContents = false;
            taskPanel.AutoScroll = true;
            taskPanel.BackColor = paper;
            taskPanel.Padding = new Padding(5, 7, 0, 7);
            taskPanel.SizeChanged += delegate { ResizeRows(); };
            taskPanel.MouseDown += StartCtrlDrag;
            taskPanel.MouseMove += MoveDrag;
            taskPanel.MouseUp += EndDrag;
            Controls.Add(taskPanel);

            MouseDown += StartCtrlDrag;
            MouseMove += MoveDrag;
            MouseUp += EndDrag;
            KeyDown += OnFormKeyDown;
            HandleCreated += delegate { StartupTrace.Write("HandleCreated handle=" + Handle); };
            HandleDestroyed += delegate { StartupTrace.Write("HandleDestroyed"); };
            VisibleChanged += delegate { StartupTrace.Write("VisibleChanged visible=" + Visible + " handleCreated=" + IsHandleCreated); };
            Shown += delegate { StartupTrace.Write("Shown visible=" + Visible + " handle=" + Handle); };
            StartupTrace.Write("BuildWindow end");
        }

        private void BuildMenu()
        {
            menu = new ContextMenuStrip();
            menu.BackColor = paper;

            var numbersItem = new ToolStripMenuItem(Texts.ShowNumbers);
            numbersItem.CheckOnClick = true;
            numbersItem.Checked = showNumbers;
            numbersItem.CheckedChanged += delegate
            {
                showNumbers = numbersItem.Checked;
                UpdateNumbers();
                ScheduleSave();
            };
            menu.Items.Add(numbersItem);

            menu.Items.Add(Texts.SaveNow, null, delegate { SaveAll(); });
            menu.Items.Add(Texts.TodayDone, null, delegate { SaveAll(); store.OpenPath(store.CompletedTextFile); });
            menu.Items.Add(Texts.ArchiveFolder, null, delegate { store.OpenPath(store.ArchiveDir); });
            menu.Items.Add(CreateWidthMenu());
            menu.Items.Add(Texts.HideToTray, null, delegate { HideToTray(); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(Texts.Exit, null, delegate { ExitApp(); });

            ContextMenuStrip = menu;
            taskPanel.ContextMenuStrip = menu;
            dragHandle.ContextMenuStrip = menu;
        }

        private void BuildTray()
        {
            var trayMenu = new ContextMenuStrip();
            trayMenu.Items.Add(Texts.ShowNote, null, delegate { ShowNote(); });
            trayMenu.Items.Add(Texts.HideNote, null, delegate { HideToTray(); });
            trayMenu.Items.Add(Texts.TodayDone, null, delegate { SaveAll(); store.OpenPath(store.CompletedTextFile); });
            trayMenu.Items.Add(Texts.ArchiveFolder, null, delegate { store.OpenPath(store.ArchiveDir); });
            trayMenu.Items.Add(CreateWidthMenu());
            trayMenu.Items.Add(new ToolStripSeparator());
            trayMenu.Items.Add(Texts.Exit, null, delegate { ExitApp(); });

            trayIcon = new NotifyIcon();
            trayIcon.Text = Texts.AppName;
            trayIcon.Icon = SystemIcons.Application;
            trayIcon.ContextMenuStrip = trayMenu;
            trayIcon.Visible = true;
            trayIcon.MouseDoubleClick += delegate(object sender, MouseEventArgs e)
            {
                if (e.Button != MouseButtons.Left)
                {
                    return;
                }
                if (Visible)
                {
                    HideToTray();
                }
                else
                {
                    ShowNote();
                }
            };

            UpdateWidthMenuChecks();
        }

        private ToolStripMenuItem CreateWidthMenu()
        {
            var widthMenu = new ToolStripMenuItem(Texts.WindowWidth);
            AddWidthOption(widthMenu, Texts.WidthNarrow, 6.0);
            AddWidthOption(widthMenu, Texts.WidthNormal, 8.0);
            AddWidthOption(widthMenu, Texts.WidthWide, 10.0);
            AddWidthOption(widthMenu, Texts.WidthWider, 12.0);
            return widthMenu;
        }

        private void AddWidthOption(ToolStripMenuItem parent, string label, double widthCm)
        {
            var item = new ToolStripMenuItem(label);
            item.Tag = widthCm;
            item.CheckOnClick = false;
            item.Click += delegate
            {
                SetWidthCm((double)item.Tag);
            };
            widthMenuItems.Add(item);
            parent.DropDownItems.Add(item);
        }

        private void SetWidthCm(double widthCm)
        {
            int oldRight = Right;
            Width = PixelsFromCm(widthCm);
            Left = oldRight - Width;
            ClampLocationToWorkArea();
            ResizeRows();
            UpdateWidthMenuChecks();
            Invalidate();
            SaveAll();
        }

        private void UpdateWidthMenuChecks()
        {
            double currentCm = WidthToCm(Width);
            double nearest = 6.0;
            double nearestDistance = double.MaxValue;
            double[] options = new[] { 6.0, 8.0, 10.0, 12.0 };
            foreach (double option in options)
            {
                double distance = Math.Abs(currentCm - option);
                if (distance < nearestDistance)
                {
                    nearestDistance = distance;
                    nearest = option;
                }
            }

            foreach (ToolStripMenuItem item in widthMenuItems)
            {
                item.Checked = Math.Abs((double)item.Tag - nearest) < 0.01;
            }
        }

        private void WireTimers()
        {
            saveTimer.Interval = 450;
            saveTimer.Tick += delegate
            {
                saveTimer.Stop();
                SaveAll();
            };

            dailyTimer.Interval = 60000;
            dailyTimer.Tick += delegate { SaveAll(); };
            dailyTimer.Start();
        }

        private void LoadRows()
        {
            isLoading = true;
            foreach (string line in store.LoadCurrentTasks())
            {
                if (!string.IsNullOrWhiteSpace(line))
                {
                    AddRow(line, false);
                }
            }
            EnsureBlankRow();
            UpdateNumbers();
            isLoading = false;
        }

        private Font ChooseTaskFont()
        {
            string[] candidates = new[]
            {
                "KaiTi",
                "STKaiti",
                "FangSong",
                "Microsoft YaHei UI",
                "Microsoft YaHei",
                "Segoe Print",
                "Comic Sans MS"
            };

            foreach (string candidate in candidates)
            {
                try
                {
                    using (var test = new Font(candidate, 16f))
                    {
                        if (test.Name.Equals(candidate, StringComparison.OrdinalIgnoreCase))
                        {
                            return new Font(candidate, 16f, FontStyle.Regular);
                        }
                    }
                }
                catch
                {
                }
            }

            return new Font(FontFamily.GenericSansSerif, 16f, FontStyle.Regular);
        }

        private void AddRow(string text, bool focus)
        {
            StartupTrace.Write("AddRow start");
            var row = new TaskRow(taskFont, paper, ink, muted, hover);
            row.Width = RowWidth();
            row.TextBox.Text = text ?? "";
            row.TextBox.TextChanged += delegate
            {
                if (isLoading)
                {
                    return;
                }
                if (rows.Count > 0 && ReferenceEquals(row, rows[rows.Count - 1]) && !string.IsNullOrWhiteSpace(row.TextBox.Text))
                {
                    AddRow("", false);
                }
                UpdateNumbers();
                ScheduleSave();
            };
            row.TextBox.KeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.SuppressKeyPress = true;
                    EnsureBlankRow();
                    int index = rows.IndexOf(row);
                    if (index >= 0 && index + 1 < rows.Count)
                    {
                        rows[index + 1].TextBox.Focus();
                    }
                }
            };
            row.TextBox.MouseDown += StartCtrlDrag;
            row.TextBox.MouseMove += MoveDrag;
            row.TextBox.MouseUp += EndDrag;
            row.NumberLabel.Cursor = Cursors.SizeAll;
            row.NumberLabel.MouseDown += StartDrag;
            row.NumberLabel.MouseMove += MoveDrag;
            row.NumberLabel.MouseUp += EndDrag;
            row.MouseDown += StartCtrlDrag;
            row.MouseMove += MoveDrag;
            row.MouseUp += EndDrag;
            row.ContextMenuStrip = menu;
            row.TextBox.ContextMenuStrip = menu;
            row.DonePanel.ContextMenuStrip = menu;

            row.DonePanel.MouseEnter += delegate
            {
                if (!string.IsNullOrWhiteSpace(row.TextBox.Text))
                {
                    row.CheckLabel.Text = Texts.Check;
                }
            };
            row.DonePanel.MouseLeave += delegate { row.CheckLabel.Text = ""; };
            row.DonePanel.MouseUp += delegate(object sender, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left && (ModifierKeys & Keys.Control) != Keys.Control)
                {
                    CompleteRow(row);
                }
            };
            row.CheckLabel.MouseUp += delegate(object sender, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left && (ModifierKeys & Keys.Control) != Keys.Control)
                {
                    CompleteRow(row);
                }
            };

            rows.Add(row);
            taskPanel.Controls.Add(row);
            ResizeRows();
            UpdateNumbers();

            if (focus)
            {
                row.TextBox.Focus();
                row.TextBox.SelectionStart = row.TextBox.TextLength;
            }
            StartupTrace.Write("AddRow end");
        }

        private void CompleteRow(TaskRow row)
        {
            if (row == null)
            {
                return;
            }

            string task = StripManualNumber(row.TextBox.Text);
            if (string.IsNullOrWhiteSpace(task))
            {
                return;
            }

            RolloverIfNeeded();
            completed.Add(new TaskItem
            {
                task = task,
                source_text = row.TextBox.Text.Trim(),
                completed_at = Store.NowText()
            });

            taskPanel.Controls.Remove(row);
            rows.Remove(row);
            row.Dispose();
            EnsureBlankRow();
            UpdateNumbers();
            SaveAll();
        }

        private void EnsureBlankRow()
        {
            if (rows.Count == 0 || !string.IsNullOrWhiteSpace(rows[rows.Count - 1].TextBox.Text))
            {
                AddRow("", false);
            }
        }

        private void UpdateNumbers()
        {
            int active = 1;
            int numberWidth = showNumbers ? 27 : 7;

            foreach (TaskRow row in rows)
            {
                row.SetNumberWidth(numberWidth);
                if (showNumbers && !string.IsNullOrWhiteSpace(row.TextBox.Text))
                {
                    row.NumberLabel.Text = active.ToString();
                    active++;
                }
                else
                {
                    row.NumberLabel.Text = "";
                }
            }
        }

        private void ResizeRows()
        {
            foreach (TaskRow row in rows)
            {
                row.Width = RowWidth();
            }
        }

        private int RowWidth()
        {
            int scrollAllowance = taskPanel.VerticalScroll.Visible ? SystemInformation.VerticalScrollBarWidth : 0;
            return Math.Max(150, taskPanel.ClientSize.Width - taskPanel.Padding.Left - taskPanel.Padding.Right - scrollAllowance - 2);
        }

        private void ScheduleSave()
        {
            saveTimer.Stop();
            saveTimer.Start();
        }

        private void SaveAll()
        {
            RolloverIfNeeded();
            var tasks = new List<string>();
            foreach (TaskRow row in rows)
            {
                string text = row.TextBox.Text.Trim();
                if (text.Length > 0)
                {
                    tasks.Add(text);
                }
            }
            store.SaveCurrentTasks(tasks);
            store.SaveCompleted(completedDate, completed);
            store.SaveSettings(showNumbers, Location, Width);
        }

        private int PixelsFromCm(double centimeters)
        {
            using (Graphics graphics = CreateGraphics())
            {
                return Math.Max(180, (int)Math.Round(centimeters / 2.54 * graphics.DpiX));
            }
        }

        private double WidthToCm(int pixels)
        {
            using (Graphics graphics = CreateGraphics())
            {
                return pixels * 2.54 / graphics.DpiX;
            }
        }

        private static int Clamp(int value, int min, int max)
        {
            return Math.Min(Math.Max(value, min), max);
        }

        private void ClampLocationToWorkArea()
        {
            Point center = new Point(Left + Width / 2, Top + Height / 2);
            Rectangle workArea = Screen.FromPoint(center).WorkingArea;
            int maxLeft = Math.Max(workArea.Left, workArea.Right - Width);
            int maxTop = Math.Max(workArea.Top, workArea.Bottom - Height);
            int x = Clamp(Left, workArea.Left, maxLeft);
            int y = Clamp(Top, workArea.Top, maxTop);
            Location = new Point(x, y);
        }

        private void RolloverIfNeeded()
        {
            string today = Store.TodayText();
            if (completedDate == today)
            {
                return;
            }

            store.ArchiveCompleted(completedDate, completed);
            completedDate = today;
            completed.Clear();
            store.SaveCompleted(completedDate, completed);
        }

        private static string StripManualNumber(string text)
        {
            return Regex.Replace((text ?? "").Trim(), @"^\d+\s*[.)\u3001]\s*", "").Trim();
        }

        private void StartCtrlDrag(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && (ModifierKeys & Keys.Control) == Keys.Control)
            {
                BeginDrag();
            }
        }

        private void StartDrag(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                BeginDrag();
            }
        }

        private void BeginDrag()
        {
            dragging = true;
            dragMouseStart = Cursor.Position;
            dragWindowStart = Location;
            Capture = true;
        }

        private void MoveDrag(object sender, MouseEventArgs e)
        {
            if (!dragging || e.Button != MouseButtons.Left)
            {
                return;
            }

            Point now = Cursor.Position;
            Location = new Point(dragWindowStart.X + now.X - dragMouseStart.X, dragWindowStart.Y + now.Y - dragMouseStart.Y);
        }

        private void EndDrag(object sender, MouseEventArgs e)
        {
            if (!dragging)
            {
                return;
            }

            dragging = false;
            Capture = false;
            SaveAll();
        }

        private void OnFormKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Control && e.KeyCode == Keys.S)
            {
                SaveAll();
                e.SuppressKeyPress = true;
            }
        }

        private void HideToTray()
        {
            StartupTrace.Write("HideToTray");
            SaveAll();
            Hide();
        }

        private void ShowNote()
        {
            StartupTrace.Write("ShowNote");
            Show();
            WindowState = FormWindowState.Normal;
            Activate();
        }

        private void ExitApp()
        {
            StartupTrace.Write("ExitApp");
            isExiting = true;
            SaveAll();
            Close();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (rows.Count > 0)
            {
                rows[0].TextBox.Focus();
                rows[0].TextBox.SelectionStart = rows[0].TextBox.TextLength;
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            StartupTrace.Write("OnFormClosing isExiting=" + isExiting + " reason=" + e.CloseReason);
            if (!isExiting)
            {
                e.Cancel = true;
                HideToTray();
                return;
            }

            SaveAll();
            if (trayIcon != null)
            {
                trayIcon.Visible = false;
                trayIcon.Dispose();
                trayIcon = null;
            }
            base.OnFormClosing(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (var pen = new Pen(edge))
            {
                e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
            }
            using (var pen = new Pen(Color.FromArgb(234, 219, 169)))
            {
                for (int y = 48; y < Height; y += 37)
                {
                    e.Graphics.DrawLine(pen, 8, y, Width - 8, y);
                }
            }
        }
    }

    internal static class Program
    {
        private static Timer startupShowTimer;

        [STAThread]
        private static void Main()
        {
            Application.ThreadException += delegate(object sender, System.Threading.ThreadExceptionEventArgs e)
            {
                LogStartupError(e.Exception);
            };
            AppDomain.CurrentDomain.UnhandledException += delegate(object sender, UnhandledExceptionEventArgs e)
            {
                LogStartupError(e.ExceptionObject as Exception);
            };

            try
            {
                StartupTrace.Clear();
                StartupTrace.Write("Main start");
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                ClearStartupError();
                StartupTrace.Write("Application ready");

                var form = new TaskForm();
                StartupTrace.Write("TaskForm constructed");
                form.FormClosed += delegate { Application.ExitThread(); };
                ForceShow(form);
                StartupTrace.Write("ForceShow done visible=" + form.Visible + " handle=" + form.Handle);

                startupShowTimer = new Timer();
                startupShowTimer.Interval = 300;
                int attempts = 0;
                startupShowTimer.Tick += delegate
                {
                    attempts++;
                    ForceShow(form);
                    if (attempts >= 6)
                    {
                        startupShowTimer.Stop();
                        startupShowTimer.Dispose();
                        startupShowTimer = null;
                    }
                };
                startupShowTimer.Start();
                StartupTrace.Write("timer started");

                Application.Run();
                StartupTrace.Write("Application.Run returned");
            }
            catch (Exception ex)
            {
                LogStartupError(ex);
                MessageBox.Show(ex.ToString(), Texts.AppName, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private static void LogStartupError(Exception ex)
        {
            try
            {
                string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "paper_task_data");
                Directory.CreateDirectory(dir);
                string path = Path.Combine(dir, "startup_error.txt");
                File.WriteAllText(path, (ex == null ? "Unknown startup error" : ex.ToString()), Encoding.UTF8);
            }
            catch
            {
            }
        }

        private static void ClearStartupError()
        {
            try
            {
                string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "paper_task_data", "startup_error.txt");
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch
            {
            }
        }

        private static void ForceShow(Form form)
        {
            StartupTrace.Write("ForceShow before visible=" + (form == null ? "null" : form.Visible.ToString()) + " handleCreated=" + (form == null ? "null" : form.IsHandleCreated.ToString()));
            if (form == null || form.IsDisposed)
            {
                return;
            }

            if (!form.Visible)
            {
                form.Show();
            }
            if (form.WindowState == FormWindowState.Minimized)
            {
                form.WindowState = FormWindowState.Normal;
            }

            IntPtr handle = form.Handle;
            Native.ShowWindow(handle, 5);
            Native.SetForegroundWindow(handle);
            form.Activate();
            StartupTrace.Write("ForceShow after visible=" + form.Visible + " handle=" + handle + " handleCreated=" + form.IsHandleCreated);
        }
    }

    internal static class Native
    {
        [DllImport("user32.dll")]
        public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        public static extern bool SetForegroundWindow(IntPtr hWnd);
    }
}
