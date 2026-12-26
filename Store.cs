using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace PaperTaskWidget
{
    internal sealed class SettingsState
    {
        // Keep the original settings.json field names for existing installations.
        public int? left { get; set; }
        public int? top { get; set; }
        public int? width { get; set; }
        public int? height { get; set; }
        public bool show_numbers { get; set; }
        public string paper_color { get; set; }
        public int transparency { get; set; }
        public int font_size { get; set; }
        public string font_style { get; set; }
        public bool landscape { get; set; }
        public bool animations { get; set; }

        public SettingsState()
        {
            show_numbers = true;
            paper_color = "#FFFAED";
            font_size = 18;
            font_style = "hand";
            landscape = true;
            animations = true;
        }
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
        private readonly string pendingSave;

        private sealed class ListSnapshot
        {
            public List<string> tasks { get; set; }
            public string date { get; set; }
            public List<TaskItem> completed { get; set; }
        }

        public Store(string baseDirectory)
        {
            DataDir = Path.Combine(baseDirectory, "paper_task_data");
            ArchiveDir = Path.Combine(DataDir, "archive");
            CurrentTasksFile = Path.Combine(DataDir, "current_tasks.txt");
            CompletedJsonFile = Path.Combine(DataDir, "completed_today.json");
            CompletedTextFile = Path.Combine(DataDir, "completed_today.txt");
            SettingsFile = Path.Combine(DataDir, "settings.json");
            pendingSave = Path.Combine(DataDir, "save.pending.json");
            EnsureFolders();
            if (File.Exists(pendingSave))
            {
                var snapshot = serializer.Deserialize<ListSnapshot>(File.ReadAllText(pendingSave, Encoding.UTF8));
                ApplySnapshot(snapshot);
            }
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

        public void SaveLists(List<string> tasks, string date, List<TaskItem> completed)
        {
            // Recover both sides of a completion or restore after an interrupted write.
            var snapshot = new ListSnapshot { tasks = tasks, date = date, completed = completed };
            WriteJsonAtomic(pendingSave, snapshot);
            ApplySnapshot(snapshot);
        }

        private void ApplySnapshot(ListSnapshot snapshot)
        {
            SaveCompleted(snapshot.date, snapshot.completed);
            WriteTextAtomic(CurrentTasksFile, string.Join(Environment.NewLine, snapshot.tasks));
            File.Delete(pendingSave);
        }

        public SettingsState LoadSettings()
        {
            if (File.Exists(SettingsFile))
            {
                string raw = File.ReadAllText(SettingsFile, Encoding.UTF8);
                try
                {
                    var settings = serializer.Deserialize<SettingsState>(raw);
                    if (settings != null)
                    {
                        return settings;
                    }
                }
                catch (ArgumentException) { MoveBroken(SettingsFile); }
                catch (InvalidOperationException) { MoveBroken(SettingsFile); }
                catch (FormatException) { MoveBroken(SettingsFile); }
            }
            return new SettingsState();
        }

        public void SaveSettings(SettingsState settings)
        {
            WriteJsonAtomic(SettingsFile, settings);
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

            var raw = File.ReadAllText(CompletedJsonFile, Encoding.UTF8);
            try
            {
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
            DateTime date;
            if (!DateTime.TryParseExact(completedDate, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.None, out date) || completedDate == TodayText())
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
            lines.Add("完成日期: " + completedDate);
            lines.Add("");

            if (completed == null || completed.Count == 0)
            {
                lines.Add("(今天还没有完成任务)");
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
            string tempPath = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(tempPath, text ?? "", Encoding.UTF8);
                if (File.Exists(path))
                {
                    File.Replace(tempPath, path, null);
                }
                else
                {
                    File.Move(tempPath, path);
                }
            }
            finally
            {
                if (File.Exists(tempPath)) File.Delete(tempPath);
            }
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

}
