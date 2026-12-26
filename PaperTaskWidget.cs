using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

[assembly: AssemblyTitle("纸上任务")]
[assembly: AssemblyProduct("PaperTaskWidget")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyInformationalVersion("1.0.0")]

namespace PaperTaskWidget
{
    internal static class Program
    {
        private static string InstanceName(string folder)
        {
            // Separate portable copies have independent stores and tray icons.
            uint value = 2166136261;
            foreach (char c in Path.GetFullPath(folder).ToUpperInvariant())
            {
                value = unchecked((value ^ c) * 16777619);
            }
            return @"Local\PaperTaskWidget." + value.ToString("X8");
        }

        [STAThread]
        private static void Main()
        {
            string folder = AppDomain.CurrentDomain.BaseDirectory;
            string name = InstanceName(folder);
            try
            {
                bool first;
                using (var wake = new EventWaitHandle(false, EventResetMode.AutoReset, name, out first))
                {
                    if (!first)
                    {
                        wake.Set();
                        return;
                    }
                    // The old WinForms build does not use a single-instance event.
                    if (OlderCopyRunning())
                    {
                        MessageBox.Show("旧版便签还在运行。请右键托盘中的便签图标，选择「退出」，再打开新版。", "纸上任务");
                        return;
                    }
                    StartupTrace.Clear();
                    StartupTrace.Write("Start");
                    string errorPath = Path.Combine(folder, "paper_task_data", "startup_error.txt");
                    if (File.Exists(errorPath)) File.Delete(errorPath);
                    Forms.Application.EnableVisualStyles();
                    var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
                    var note = new Note(new Store(folder));
                    var listener = ThreadPool.RegisterWaitForSingleObject(wake, delegate
                    {
                        app.Dispatcher.BeginInvoke(new Action(note.ShowNote));
                    }, null, Timeout.Infinite, false);
                    try
                    {
                        StartupTrace.Write("Ready");
                        app.Run(note);
                    }
                    finally
                    {
                        listener.Unregister(null);
                        note.DisposeTray();
                    }
                }
            }
            catch (Exception error)
            {
                try
                {
                    string dir = Path.Combine(folder, "paper_task_data");
                    Directory.CreateDirectory(dir);
                    File.WriteAllText(Path.Combine(dir, "startup_error.txt"), error.ToString(), Encoding.UTF8);
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                MessageBox.Show(error.GetBaseException().Message, "纸上任务", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private static bool OlderCopyRunning()
        {
            using (var current = Process.GetCurrentProcess())
            {
                string path = current.MainModule.FileName;
                foreach (var other in Process.GetProcessesByName(current.ProcessName))
                {
                    using (other)
                    {
                        if (other.Id == current.Id) continue;
                        try
                        {
                            if (string.Equals(other.MainModule.FileName, path, StringComparison.OrdinalIgnoreCase))
                                return true;
                        }
                        catch (Win32Exception) { }
                        catch (InvalidOperationException) { }
                    }
                }
                return false;
            }
        }
    }

    public partial class Note : Window
    {
        private readonly Store store;
        private SettingsState settings;
        private readonly DispatcherTimer saveTimer = new DispatcherTimer();
        private readonly DispatcherTimer dayTimer = new DispatcherTimer();
        private readonly DispatcherTimer noticeTimer = new DispatcherTimer();
        private Forms.NotifyIcon tray;
        private bool ready;
        private bool exiting;
        private bool saving;
        private bool dirtySettings;
        private Point resizeOrigin;
        private Rect resizeBounds;

        internal Note(Store store)
        {
            this.store = store;
            settings = store.LoadSettings();
            InitializeComponent();
            InitializeStyle();
            InitializeLists();
            InitializeTimers();
            SourceInitialized += delegate
            {
                RestorePosition();
                InitializeTray();
                ready = true;
                RefreshDate();
            };
            Loaded += delegate
            {
                UpdateLayoutSize();
                if (viewer == null) ConnectViewer();
                UpdateIndicator(false);
                if (pending.Count == 0) Draft.Focus();
            };
            SizeChanged += delegate { UpdateLayoutSize(); RememberBounds(); };
            LocationChanged += delegate { RememberBounds(); };
            Deactivated += delegate { if (ready) Save(); };
            PreviewMouseRightButtonUp += delegate(object sender, System.Windows.Input.MouseButtonEventArgs e)
            {
                if (Options.IsOpen || Commands.IsOpen || e.OriginalSource is System.Windows.Controls.MenuItem) return;
                var edit = ParentOf<System.Windows.Controls.TextBox>(e.OriginalSource as DependencyObject);
                if (edit != null && edit.SelectionLength > 0) return;
                e.Handled = true;
                ShowCommands(true);
            };
            Closing += OnClosing;
            Closed += delegate { DisposeTray(); };
            if (Application.Current != null) Application.Current.SessionEnding += delegate { exiting = true; Save(); };
        }

        private void InitializeTimers()
        {
            saveTimer.Interval = TimeSpan.FromMilliseconds(350);
            saveTimer.Tick += delegate { saveTimer.Stop(); Save(); };
            dayTimer.Interval = TimeSpan.FromSeconds(15);
            dayTimer.Tick += delegate { RefreshDate(); };
            dayTimer.Start();
            noticeTimer.Interval = TimeSpan.FromSeconds(2.1);
            noticeTimer.Tick += delegate { Notice.Visibility = Visibility.Collapsed; noticeTimer.Stop(); };
        }

        private void ScheduleSave()
        {
            if (!ready) return;
            saveTimer.Stop();
            saveTimer.Start();
        }

        private bool Save()
        {
            if (saving) return false;
            saving = true;
            try
            {
                saveTimer.Stop();
                RollOver();
                if (dirtyTasks) SaveLists();
                if (dirtySettings)
                {
                    store.SaveSettings(settings);
                    dirtySettings = false;
                }
                return true;
            }
            catch (IOException error) { ReportSaveError(error); }
            catch (UnauthorizedAccessException error) { ReportSaveError(error); }
            finally { saving = false; }
            return false;
        }

        private void ReportSaveError(Exception error)
        {
            StartupTrace.Write(error.ToString());
            Notify("保存失败，请检查数据目录权限与可用空间。");
        }

        private void SaveNow(object sender, RoutedEventArgs e)
        {
            Commands.IsOpen = false;
            CommitDraft(false);
            dirtyTasks = true;
            if (Save()) Notify("已保存");
        }

        private void Notify(string message)
        {
            NoticeText.Text = message;
            Notice.Visibility = Visibility.Visible;
            noticeTimer.Stop();
            noticeTimer.Start();
        }

        private void RefreshDate()
        {
            DateText.Text = DateTime.Now.ToString("M月d日   dddd", System.Globalization.CultureInfo.GetCultureInfo("zh-CN"));
            if (completedDate != Store.TodayText() || dirtyTasks || dirtySettings) Save();
        }

        private void OpenFile(string path)
        {
            Commands.IsOpen = false;
            if (!Save()) return;
            try { store.OpenPath(path); }
            catch (Win32Exception error) { Notify(error.Message); }
            catch (IOException error) { Notify(error.Message); }
            catch (UnauthorizedAccessException error) { Notify(error.Message); }
        }

        private void OpenLog(object sender, EventArgs e)
        {
            dirtyTasks = true;
            OpenFile(store.CompletedTextFile);
        }

        private void OpenArchive(object sender, EventArgs e)
        {
            OpenFile(store.ArchiveDir);
        }

        private void InitializeTray()
        {
            if (tray != null) return;
            var menu = new Forms.ContextMenuStrip();
            menu.Items.Add("显示便签", null, delegate { ShowNote(); });
            menu.Items.Add("隐藏到托盘", null, HideNote);
            menu.Items.Add("外观与设置", null, delegate { ShowNote(); OpenStyle(null, null); });
            menu.Items.Add("今日已完成", null, delegate { ShowNote(); SelectList(true); });
            menu.Items.Add("历史归档", null, OpenArchive);
            var sizes = new Forms.ToolStripMenuItem("窗口宽度");
            foreach (int cm in new[] { 6, 8, 10, 12 })
            {
                int width = cm;
                sizes.DropDownItems.Add(width + " cm", null, delegate { ApplyWidth(width); });
            }
            menu.Items.Add(sizes);
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add("退出", null, ExitNote);
            tray = new Forms.NotifyIcon
            {
                Text = "纸上任务",
                Icon = System.Drawing.Icon.ExtractAssociatedIcon(Forms.Application.ExecutablePath),
                ContextMenuStrip = menu,
                Visible = true
            };
            tray.MouseDoubleClick += delegate(object sender, Forms.MouseEventArgs e)
            {
                if (e.Button != Forms.MouseButtons.Left) return;
                if (IsVisible) HideNote(null, null);
                else ShowNote();
            };
        }

        internal void DisposeTray()
        {
            if (tray == null) return;
            tray.Visible = false;
            tray.ContextMenuStrip.Dispose();
            if (tray.Icon != null) tray.Icon.Dispose();
            tray.Dispose();
            tray = null;
        }

        internal void ShowNote()
        {
            if (exiting) return;
            if (!IsVisible) Show();
            if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
            ClampToScreen();
            RefreshDate();
            Activate();
        }

        private void HideNote(object sender, EventArgs e)
        {
            Commands.IsOpen = Options.IsOpen = false;
            CommitDraft(false);
            if (Save()) Hide();
        }

        private void ExitNote(object sender, EventArgs e)
        {
            Commands.IsOpen = Options.IsOpen = false;
            exiting = true;
            Close();
        }

        private void OnClosing(object sender, CancelEventArgs e)
        {
            if (!exiting)
            {
                e.Cancel = true;
                HideNote(null, null);
                return;
            }
            CommitDraft(false);
            if (!Save())
            {
                e.Cancel = true;
                exiting = false;
                Dispatcher.BeginInvoke(new Action(ShowNote));
                return;
            }
            ready = false;
            StopScrolling();
            dayTimer.Stop();
            saveTimer.Stop();
            noticeTimer.Stop();
            barTimer.Stop();
        }
    }
}
