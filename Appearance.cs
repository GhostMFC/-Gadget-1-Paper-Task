using System;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Forms = System.Windows.Forms;

namespace PaperTaskWidget
{
    public partial class Note
    {
        private static readonly string[] ColorsOfPaper =
        {
            "#FFFAED", "#F8F9FB", "#E1F2EB", "#E4EEFB", "#FBE8E4", "#252F35"
        };
        private static readonly string[] PaletteNames = { "暖笺", "月白", "薄荷", "雾蓝", "桃花", "墨色" };
        private bool updatingStyle;
        private Matrix fromScreen = Matrix.Identity;

        private static double Limit(double number, double low, double high)
        {
            return Math.Max(low, Math.Min(high, number));
        }

        private void RestorePosition()
        {
            var source = PresentationSource.FromVisual(this);
            if (source != null) fromScreen = source.CompositionTarget.TransformFromDevice;
            Width = Math.Max(MinWidth, settings.width ?? 312);
            Height = Math.Max(MinHeight, settings.height ?? 422);
            Rect work = SystemParameters.WorkArea;
            Left = settings.left ?? Math.Round(work.Right - Width - 32);
            Top = settings.top ?? Math.Round(work.Top + 36);
            ClampToScreen();
        }

        private void ClampToScreen()
        {
            var toScreen = fromScreen;
            toScreen.Invert();
            Point center = toScreen.Transform(new Point(Left + Width / 2, Top + Height / 2));
            var monitor = Forms.Screen.FromPoint(new System.Drawing.Point((int)center.X, (int)center.Y));
            var box = monitor.WorkingArea;
            Rect area = new Rect(fromScreen.Transform(new Point(box.Left, box.Top)), fromScreen.Transform(new Point(box.Right, box.Bottom)));
            Width = Math.Min(Width, area.Width);
            Height = Math.Min(Height, area.Height);
            Left = Limit(Left, area.Left, area.Right - Width);
            Top = Limit(Top, area.Top, area.Bottom - Height);
        }

        private void RememberBounds()
        {
            if (!ready || WindowState != WindowState.Normal) return;
            settings.left = (int)Math.Round(Left);
            settings.top = (int)Math.Round(Top);
            settings.width = (int)Math.Round(Width);
            settings.height = (int)Math.Round(Height);
            dirtySettings = true;
            ScheduleSave();
        }

        private void PresetWidth(object sender, RoutedEventArgs e)
        {
            Commands.IsOpen = false;
            ApplyWidth(int.Parse((string)((Button)sender).Content));
        }

        private void ApplyWidth(int centimeters)
        {
            double right = Left + Width;
            Width = Math.Round(centimeters * 96 / 2.54);
            Left = right - Width;
            ClampToScreen();
        }

        private void OnPointerDown(object sender, MouseButtonEventArgs e)
        {
            if (Keyboard.Modifiers == ModifierKeys.Control && !Options.IsOpen && !Commands.IsOpen)
                DragHeader(sender, e);
        }

        private void DragHeader(object sender, MouseButtonEventArgs e)
        {
            if (e.LeftButton != MouseButtonState.Pressed) return;
            e.Handled = true;
            DragMove();
            ClampToScreen();
        }

        private Point GetCursor()
        {
            return fromScreen.Transform(PointToScreen(Mouse.GetPosition(this)));
        }

        private void StartResize(object sender, DragStartedEventArgs e)
        {
            resizeOrigin = GetCursor();
            resizeBounds = new Rect(Left, Top, Width, Height);
        }

        private void EndResize(object sender, DragCompletedEventArgs e)
        {
            ClampToScreen();
            RememberBounds();
        }

        private void ResizeNote(object sender, DragDeltaEventArgs e)
        {
            Rect next = ResizeBounds((string)((Thumb)sender).Tag, GetCursor() - resizeOrigin);
            Width = next.Width;
            Height = next.Height;
            Left = next.Left;
            Top = next.Top;
        }

        private Rect ResizeBounds(string edge, Vector delta)
        {
            double left = resizeBounds.Left;
            double top = resizeBounds.Top;
            double right = resizeBounds.Right;
            double bottom = resizeBounds.Bottom;
            if (edge.Contains("L")) left = Math.Min(right - MinWidth, left + delta.X);
            if (edge.Contains("R")) right = Math.Max(left + MinWidth, right + delta.X);
            if (edge.Contains("T")) top = Math.Min(bottom - MinHeight, top + delta.Y);
            if (edge.Contains("B")) bottom = Math.Max(top + MinHeight, bottom + delta.Y);
            return new Rect(new Point(left, top), new Point(right, bottom));
        }

        private void UpdateLayoutSize()
        {
            if (Inside == null || ActualWidth < 1 || ActualHeight < 1) return;
            double width = ActualWidth - 2;
            double height = ActualHeight - 2;
            Inside.Clip = new RectangleGeometry(new Rect(0, 0, width, height), 16, 16);
            Dimensions.Text = Math.Round(ActualWidth) + " × " + Math.Round(ActualHeight);
            bool narrow = width < 276;
            bool shortWindow = height < 300;
            bool showArt = settings.landscape && settings.transparency < 100 && !shortWindow;
            HeaderHeight.Height = new GridLength(shortWindow ? 41 : showArt ? Limit(Math.Min(width / 3.15, height * .25), 77, 144) : 71);
            Landscape.Visibility = showArt ? Visibility.Visible : Visibility.Collapsed;
            Landscape.Width = Math.Min(width, HeaderHeight.Height.Value * 3.15);
            Heading.Margin = new Thickness(narrow ? 14 : 20, shortWindow ? 8 : narrow ? 9 : 14, 0, 0);
            TitleText.FontSize = shortWindow ? 20 : narrow ? 21 : 27;
            DateText.Visibility = shortWindow ? Visibility.Collapsed : Visibility.Visible;
            DateText.FontSize = narrow ? 11 : 12;
            Navigation.Margin = new Thickness(narrow ? 6 : 14, shortWindow ? 0 : 4, narrow ? 5 : 13, 0);
            Navigation.Height = shortWindow ? 34 : 41;
            Foot.Margin = new Thickness(narrow ? 10 : 15, shortWindow ? 4 : 8, 15, shortWindow ? 9 : 15);
            Draft.MaxHeight = Math.Max(34, Math.Min(79, height * .2));
            EmptyMark.Visibility = shortWindow ? Visibility.Collapsed : Visibility.Visible;
            UpdateCounts();
            if (ready) Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded,
                new Action(delegate { UpdateIndicator(false); }));
        }

        private void OpenMenu(object sender, RoutedEventArgs e)
        {
            ShowCommands(false);
        }

        private void ShowCommands(bool atMouse)
        {
            Options.IsOpen = false;
            Commands.Placement = atMouse ? PlacementMode.MousePoint : PlacementMode.Bottom;
            Commands.HorizontalOffset = atMouse ? -9 : -147;
            Commands.IsOpen = true;
        }

        private void OpenStyle(object sender, RoutedEventArgs e)
        {
            Commands.IsOpen = false;
            Options.IsOpen = true;
        }

        private void CloseStyle(object sender, RoutedEventArgs e)
        {
            Options.IsOpen = false;
        }

        private void OnShortcut(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                Commands.IsOpen = Options.IsOpen = false;
                Keyboard.ClearFocus();
                e.Handled = true;
            }
            if (Keyboard.Modifiers != ModifierKeys.Control) return;
            switch (e.Key)
            {
                case Key.S: SaveNow(sender, e); break;
                case Key.N: SelectList(false); Draft.Focus(); break;
                case Key.OemComma: OpenStyle(sender, e); break;
                default: return;
            }
            e.Handled = true;
        }

        private void InitializeStyle()
        {
            for (int i = 0; i <= ColorsOfPaper.Length; i++)
            {
                bool custom = i == ColorsOfPaper.Length;
                string label = custom ? "自定义颜色" : PaletteNames[i];
                var button = new Button
                {
                    Style = (Style)FindResource("Action"),
                    ToolTip = label, Padding = new Thickness(2),
                    Tag = custom ? "" : ColorsOfPaper[i]
                };
                AutomationProperties.SetName(button, label);
                button.Click += ChooseColor;
                Swatches.Children.Add(button);
            }
            SyncStyle();
        }

        private void SyncStyle()
        {
            updatingStyle = true;
            if (!Regex.IsMatch(settings.paper_color ?? "", "^#[0-9a-fA-F]{6}$")) settings.paper_color = ColorsOfPaper[0];
            settings.font_size = (int)Limit(settings.font_size, 13, 30);
            settings.transparency = (int)Limit(settings.transparency, 0, 100);
            if (settings.font_style != "hand" && settings.font_style != "serif") settings.font_style = "sans";
            Numbers.IsChecked = settings.show_numbers;
            Art.IsChecked = settings.landscape;
            Motion.IsChecked = settings.animations;
            Transparency.Value = settings.transparency;
            Resources["IndexVisibility"] = settings.show_numbers ? Visibility.Visible : Visibility.Collapsed;
            ApplyInk();
            ApplyType();
            UpdateLayoutSize();
            updatingStyle = false;
        }

        private static Color Hex(string hex)
        {
            return (Color)ColorConverter.ConvertFromString(hex);
        }

        private static Brush Paint(Color color, double opacity)
        {
            var brush = new SolidColorBrush(color) { Opacity = opacity };
            brush.Freeze();
            return brush;
        }

        private void ApplyInk()
        {
            Color paper = Hex(settings.paper_color);
            bool dark = paper.R * .299 + paper.G * .587 + paper.B * .114 < 143;
            Color ink = Hex(dark ? "#FAFAF6" : "#203630");
            Color accent = Hex(dark ? "#90DFC4" : "#166959");
            if (settings.paper_color == ColorsOfPaper[3]) accent = Hex("#325E96");
            if (settings.paper_color == ColorsOfPaper[4]) accent = Hex("#984B49");
            Resources["Panel"] = Paint(Hex(dark ? "#263531" : "#FFFEFA"), 1);
            Resources["Ink"] = Paint(ink, 1);
            Resources["Secondary"] = Paint(ink, .72);
            Resources["Dim"] = Paint(ink, .26);
            Resources["Accent"] = Paint(accent, 1);
            Resources["OnAccent"] = Paint(Hex(dark ? "#153D35" : "#FFFFFF"), 1);
            Resources["Hover"] = Paint(accent, .09);
            Resources["Pressed"] = Paint(accent, .16);
            Resources["Outline"] = Paint(ink, dark ? .22 : .16);
            foreach (Button button in Swatches.Children)
            {
                string color = (string)button.Tag;
                bool custom = color.Length == 0;
                bool selected = custom ? !ColorsOfPaper.Contains(settings.paper_color) : color == settings.paper_color;
                var round = new Border
                {
                    CornerRadius = new CornerRadius(14), Padding = new Thickness(2),
                    BorderThickness = new Thickness(1.5), Width = 28, Height = 28,
                    BorderBrush = selected ? (Brush)Resources["Accent"] : Brushes.Transparent
                };
                var interior = new Border
                {
                    CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1),
                    BorderBrush = (Brush)Resources["Outline"], Background = Paint(Hex(custom ? settings.paper_color : color), 1)
                };
                if (custom) interior.Child = new TextBlock
                {
                    Text = "+", FontSize = 15, Foreground = (Brush)Resources["Ink"],
                    VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center
                };
                round.Child = interior;
                button.Content = round;
            }
            ApplyPaper();
        }

        private void ApplyPaper()
        {
            double opacity = 1 - settings.transparency / 100.0;
            OpacityText.Text = settings.transparency + "%";
            // One alpha level keeps the empty parts of a layered window interactive.
            Color paper = Hex(settings.paper_color);
            Resources["Paper"] = Paint(paper, Math.Max(1.0 / 255.0, opacity));
            var ink = ((SolidColorBrush)Resources["Ink"]).Color;
            Color accent = ((SolidColorBrush)Resources["Accent"]).Color;
            Resources["Rule"] = Paint(ink, .115 * opacity);
            Resources["InputSurface"] = Paint(accent, .065 * opacity);
            Resources["InputEdge"] = Paint(accent, .22 * opacity);
            Surface.BorderBrush = Paint(ink, .18 * opacity);
            Landscape.Opacity = opacity;
        }

        private void ApplyType()
        {
            string family = "Segoe UI, Microsoft YaHei UI";
            if (settings.font_style == "hand") family = "STKaiti, KaiTi, Microsoft YaHei UI";
            if (settings.font_style == "serif") family = "Georgia, SimSun, Microsoft YaHei UI";
            Resources["WritingFont"] = new FontFamily(family);
            Resources["WritingSize"] = (double)settings.font_size;
            SizeText.Text = settings.font_size.ToString();
            Smaller.IsEnabled = settings.font_size > 13;
            Larger.IsEnabled = settings.font_size < 30;
            foreach (Button button in new[] { Hand, Sans, Serif })
            {
                bool selected = (string)button.Tag == settings.font_style;
                button.Background = selected ? (Brush)Resources["Accent"] : Brushes.Transparent;
                button.Foreground = (Brush)Resources[selected ? "OnAccent" : "Ink"];
            }
        }

        private void StyleChanged()
        {
            dirtySettings = true;
            ScheduleSave();
        }

        private void AdjustTransparency(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (updatingStyle || !ready) return;
            settings.transparency = (int)Transparency.Value;
            ApplyPaper();
            if (e.OldValue == 100 || e.NewValue == 100) UpdateLayoutSize();
            StyleChanged();
        }

        private void ChooseColor(object sender, RoutedEventArgs e)
        {
            string color = (string)((Button)sender).Tag;
            if (color == "")
            {
                Options.IsOpen = false;
                using (var picker = new Forms.ColorDialog())
                {
                    picker.FullOpen = true;
                    picker.Color = System.Drawing.ColorTranslator.FromHtml(settings.paper_color);
                    if (picker.ShowDialog() == Forms.DialogResult.OK)
                        color = string.Format("#{0:X2}{1:X2}{2:X2}", picker.Color.R, picker.Color.G, picker.Color.B);
                }
                Options.IsOpen = true;
                if (color == "") return;
            }
            settings.paper_color = color;
            ApplyInk();
            ApplyType();
            StyleChanged();
        }

        private void ChangeFont(object sender, RoutedEventArgs e)
        {
            settings.font_style = (string)((Button)sender).Tag;
            ApplyType();
            StyleChanged();
        }

        private void ChangeSize(object sender, RoutedEventArgs e)
        {
            settings.font_size = (int)Limit(settings.font_size + (sender == Larger ? 1 : -1), 13, 30);
            ApplyType();
            StyleChanged();
        }

        private void ChangeOption(object sender, RoutedEventArgs e)
        {
            settings.show_numbers = Numbers.IsChecked == true;
            settings.landscape = Art.IsChecked == true;
            settings.animations = Motion.IsChecked == true;
            Resources["IndexVisibility"] = settings.show_numbers ? Visibility.Visible : Visibility.Collapsed;
            UpdateLayoutSize();
            if (!Animations) StopMotion();
            StyleChanged();
        }

        private void ResetLook(object sender, RoutedEventArgs e)
        {
            settings = new SettingsState();
            RememberBounds();
            SyncStyle();
            StyleChanged();
        }
    }
}
