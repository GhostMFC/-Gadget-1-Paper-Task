using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace PaperTaskWidget
{
    internal sealed class Entry : INotifyPropertyChanged
    {
        private string text;
        private string label;
        public TaskItem CompletedItem { get; private set; }
        public bool IsDone { get { return CompletedItem != null; } }
        public event PropertyChangedEventHandler PropertyChanged;

        public Entry(string content)
        {
            text = content;
        }

        public Entry(TaskItem item)
        {
            CompletedItem = item;
            text = item.task;
            string stamp = item.completed_at ?? "";
            label = stamp.Length >= 16 ? stamp.Substring(11, 5) : "✓";
        }

        public string Text
        {
            get { return text; }
            set
            {
                if (text == value || IsDone) return;
                text = value;
                Changed("Text");
            }
        }

        public string Label
        {
            get { return label; }
            set
            {
                if (label == value) return;
                label = value;
                Changed("Label");
            }
        }

        private void Changed(string name)
        {
            if (PropertyChanged != null) PropertyChanged(this, new PropertyChangedEventArgs(name));
        }
    }

    public partial class Note
    {
        private readonly ObservableCollection<Entry> pending = new ObservableCollection<Entry>();
        private readonly ObservableCollection<Entry> finished = new ObservableCollection<Entry>();
        private string completedDate;
        private bool showingDone;
        private bool dirtyTasks;
        private double pendingOffset;
        private double finishedOffset;

        private void InitializeLists()
        {
            CompletedState state = store.LoadCompleted();
            completedDate = state.date;
            foreach (TaskItem item in state.completed.AsEnumerable().Reverse())
            {
                if (item != null) finished.Add(new Entry(item));
            }
            foreach (string text in store.LoadCurrentTasks())
            {
                if (!string.IsNullOrWhiteSpace(text)) InsertEntry(pending.Count, text);
            }
            RollOver();
            UpdateRows(0);
            Tasks.ItemsSource = pending;
            RefreshTabs();
        }

        private List<TaskItem> CompletedItems()
        {
            return finished.Reverse().Select(row => row.CompletedItem).ToList();
        }

        private void RollOver()
        {
            string today = Store.TodayText();
            if (completedDate == today) return;
            store.ArchiveCompleted(completedDate, CompletedItems());
            store.SaveCompleted(today, new List<TaskItem>());
            completedDate = today;
            finished.Clear();
            finishedOffset = 0;
            RefreshTabs();
        }

        private void SaveLists()
        {
            // Persist a draft as a normal last line, keeping the legacy text file usable.
            var lines = pending.Select(row => row.Text.Trim()).Where(line => line.Length > 0).ToList();
            if (!string.IsNullOrWhiteSpace(Draft.Text)) lines.Add(Draft.Text.Trim());
            store.SaveLists(lines, completedDate, CompletedItems());
            dirtyTasks = false;
        }

        private Entry InsertEntry(int index, string content)
        {
            var item = new Entry(content);
            item.PropertyChanged += delegate(object sender, PropertyChangedEventArgs e)
            {
                if (e.PropertyName != "Text") return;
                dirtyTasks = true;
                ScheduleSave();
            };
            pending.Insert(index, item);
            return item;
        }

        private void UpdateRows(int fromIndex)
        {
            for (int i = fromIndex; i < pending.Count; i++)
                pending[i].Label = (i + 1).ToString("00");
            RefreshTabs();
        }

        private void UpdateCounts()
        {
            string left = pending.Count.ToString();
            string right = finished.Count.ToString();
            bool crowded = ActualWidth < 205 + (left.Length + right.Length) * 8;
            PendingCount.Text = left;
            FinishedCount.Text = right;
            PendingCount.Visibility = crowded && showingDone ? Visibility.Collapsed : Visibility.Visible;
            FinishedCount.Visibility = crowded && !showingDone ? Visibility.Collapsed : Visibility.Visible;
        }

        private void RefreshTabs()
        {
            UpdateCounts();
            PendingTab.SetResourceReference(ForegroundProperty, showingDone ? "Secondary" : "Accent");
            FinishedTab.SetResourceReference(ForegroundProperty, showingDone ? "Accent" : "Secondary");
            bool empty = (showingDone ? finished : pending).Count == 0;
            Empty.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
            EmptyText.Text = showingDone ? "今天还没有完成的任务" : "在下方写下第一件事";
            Composer.Visibility = showingDone ? Visibility.Collapsed : Visibility.Visible;
            History.Visibility = showingDone ? Visibility.Visible : Visibility.Collapsed;
            if (ready) Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(delegate { UpdateIndicator(false); }));
        }

        private void OnChangeList(object sender, RoutedEventArgs e)
        {
            SelectList(sender == FinishedTab);
        }

        private void SelectList(bool done)
        {
            if (showingDone == done) return;
            CommitDraft(false);
            RefreshDate();
            StopScrolling();
            if (viewer != null)
            {
                if (showingDone) finishedOffset = viewer.VerticalOffset;
                else pendingOffset = viewer.VerticalOffset;
            }
            showingDone = done;
            Tasks.ItemsSource = done ? finished : pending;
            RefreshTabs();
            Tasks.UpdateLayout();
            if (viewer != null) viewer.ScrollToVerticalOffset(done ? finishedOffset : pendingOffset);
            UpdateIndicator(true);
            Reveal(Tasks, 7);
        }

        private void DraftChanged(object sender, TextChangedEventArgs e)
        {
            if (Send == null) return;
            bool hasText = Draft.Text.Length > 0;
            Send.Visibility = hasText ? Visibility.Visible : Visibility.Collapsed;
            Placeholder.Visibility = hasText ? Visibility.Collapsed : Visibility.Visible;
            if (!ready) return;
            dirtyTasks = true;
            ScheduleSave();
        }

        private void DraftBlur(object sender, KeyboardFocusChangedEventArgs e)
        {
            if (ready) CommitDraft(false);
        }

        private void DraftKey(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Return) return;
            e.Handled = true;
            CommitDraft(true);
        }

        private void AddClick(object sender, RoutedEventArgs e)
        {
            CommitDraft(true);
            Draft.Focus();
        }

        private void CommitDraft(bool scroll)
        {
            string content = Draft.Text.Trim();
            if (content.Length == 0) return;
            Entry row = InsertEntry(pending.Count, content);
            Draft.Clear();
            UpdateRows(pending.Count - 1);
            dirtyTasks = true;
            ScheduleSave();
            if (scroll) ShowAdded(row);
        }

        private void ShowAdded(Entry row)
        {
            StopScrolling();
            Tasks.ScrollIntoView(row);
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(delegate
            {
                var container = Tasks.ItemContainerGenerator.ContainerFromItem(row) as ListBoxItem;
                if (container != null) Reveal(container, 10);
            }));
        }

        private void EditKey(object sender, KeyEventArgs e)
        {
            var editor = (TextBox)sender;
            Entry item = editor.DataContext as Entry;
            if (item == null || item.IsDone) return;
            int index = pending.IndexOf(item);
            if (index < 0) return;
            if (e.Key == Key.Return)
            {
                e.Handled = true;
                if (Keyboard.Modifiers == ModifierKeys.Control)
                {
                    Complete(item);
                    return;
                }
                FocusEditor(index + 1);
            }
            else if (e.Key == Key.Back && editor.Text.Length == 0)
            {
                e.Handled = true;
                RemoveEmpty(item);
                FocusEditor(Math.Max(0, index - 1));
            }
            else if (e.Key == Key.Up && editor.SelectionLength == 0 && editor.GetLineIndexFromCharacterIndex(editor.CaretIndex) == 0 && index > 0)
            {
                e.Handled = true;
                FocusEditor(index - 1);
            }
            else if (e.Key == Key.Down && editor.SelectionLength == 0 && editor.GetLineIndexFromCharacterIndex(editor.CaretIndex) == editor.LineCount - 1)
            {
                e.Handled = true;
                FocusEditor(index + 1);
            }
        }

        private void FocusEditor(int index)
        {
            StopScrolling();
            if (index >= pending.Count)
            {
                Draft.Focus();
                return;
            }
            Entry item = pending[index];
            Tasks.ScrollIntoView(item);
            Tasks.UpdateLayout();
            var element = Tasks.ItemContainerGenerator.ContainerFromItem(item);
            var editor = ChildOf<TextBox>(element);
            if (editor == null) return;
            editor.Focus();
            editor.CaretIndex = editor.Text.Length;
        }

        private void FinishEdit(object sender, KeyboardFocusChangedEventArgs e)
        {
            var row = ((TextBox)sender).DataContext as Entry;
            if (row == null || row.IsDone || !string.IsNullOrWhiteSpace(row.Text)) return;
            Dispatcher.BeginInvoke(new Action(delegate { RemoveEmpty(row); }));
        }

        private void RemoveEmpty(Entry row)
        {
            int index = pending.IndexOf(row);
            if (index < 0 || !string.IsNullOrWhiteSpace(row.Text)) return;
            pending.RemoveAt(index);
            UpdateRows(index);
            dirtyTasks = true;
            ScheduleSave();
        }

        private void PasteLines(object sender, DataObjectPastingEventArgs e)
        {
            string pasted = e.DataObject.GetData(DataFormats.UnicodeText) as string;
            if (pasted == null || pasted.IndexOfAny(new[] { '\r', '\n' }) < 0) return;
            e.CancelCommand();
            var editor = (TextBox)sender;
            string content = editor.Text.Remove(editor.SelectionStart, editor.SelectionLength).Insert(editor.SelectionStart, pasted);
            string[] lines = Regex.Split(content, @"\r\n|\n|\r").Where(s => !string.IsNullOrWhiteSpace(s)).ToArray();
            if (lines.Length == 0) return;
            int first = pending.Count;
            int offset = 0;
            if (editor == Draft)
            {
                Draft.Clear();
            }
            else
            {
                Entry row = (Entry)editor.DataContext;
                first = pending.IndexOf(row);
                if (first < 0) return;
                row.Text = lines[0];
                offset = 1;
            }
            for (int i = offset; i < lines.Length; i++) InsertEntry(first + i, lines[i]);
            UpdateRows(first);
            dirtyTasks = true;
            ScheduleSave();
            if (editor == Draft) ShowAdded(pending.Last());
            else FocusEditor(first + lines.Length - 1);
        }

        private void MoveTask(object sender, RoutedEventArgs e)
        {
            var button = (Button)sender;
            var item = button.DataContext as Entry;
            if (item == null) return;
            Point at = button.TranslatePoint(new Point(button.ActualWidth / 2, button.ActualHeight / 2), Sparks);
            if (item.IsDone) Restore(item);
            else Complete(item);
            if (Animations) Spark(at);
        }

        private void Complete(Entry row)
        {
            if (string.IsNullOrWhiteSpace(row.Text)) return;
            int index = pending.IndexOf(row);
            if (index < 0) return;
            if (completedDate != Store.TodayText() && !Save()) return;
            StopScrolling();
            string task = Regex.Replace(row.Text.Trim(), @"^\d+\s*[.)、]\s*", "").Trim();
            finished.Insert(0, new Entry(new TaskItem
            {
                task = task.Length > 0 ? task : row.Text.Trim(),
                source_text = row.Text.Trim(),
                completed_at = Store.NowText()
            }));
            pending.RemoveAt(index);
            finishedOffset = 0;
            UpdateRows(index);
            dirtyTasks = true;
            Save();
            SlideNeighbors(index);
        }

        private void Restore(Entry item)
        {
            if (completedDate != Store.TodayText())
            {
                RefreshDate();
                return;
            }
            int index = finished.IndexOf(item);
            if (index < 0) return;
            StopScrolling();
            string original = item.CompletedItem.source_text;
            InsertEntry(pending.Count, string.IsNullOrWhiteSpace(original) ? item.Text : original);
            finished.RemoveAt(index);
            UpdateRows(pending.Count - 1);
            dirtyTasks = true;
            if (Save()) Notify("已恢复到待办");
            SlideNeighbors(index);
        }

        private static T ChildOf<T>(DependencyObject parent) where T : DependencyObject
        {
            if (parent == null) return null;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                var node = VisualTreeHelper.GetChild(parent, i);
                var match = node as T ?? ChildOf<T>(node);
                if (match != null) return match;
            }
            return null;
        }

        private static T ParentOf<T>(DependencyObject child) where T : DependencyObject
        {
            while (child != null && !(child is T))
            {
                var content = child as FrameworkContentElement;
                child = content == null ? VisualTreeHelper.GetParent(child) : content.Parent;
            }
            return child as T;
        }
    }
}
