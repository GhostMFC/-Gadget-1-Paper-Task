using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace PaperTaskWidget
{
    public partial class Note
    {
        private ScrollViewer viewer;
        private ScrollBar bar;
        private readonly DispatcherTimer barTimer = new DispatcherTimer();
        private readonly Stopwatch scrollClock = new Stopwatch();
        private double scrollTarget;
        private bool scrolling;
        private bool overBar;
        private int lastEdges = -1;
        private double maskHeight;
        private bool Animations { get { return settings.animations && SystemParameters.ClientAreaAnimation; } }

        private void ConnectViewer()
        {
            viewer = (ScrollViewer)Tasks.Template.FindName("PART_ScrollViewer", Tasks);
            viewer.ApplyTemplate();
            bar = (ScrollBar)viewer.Template.FindName("PART_VerticalScrollBar", viewer);
            barTimer.Interval = TimeSpan.FromMilliseconds(780);
            barTimer.Tick += delegate
            {
                if (bar.IsMouseCaptureWithin || overBar) return;
                barTimer.Stop();
                Fade(bar, 0, 220);
            };
            bar.PreviewMouseDown += delegate { StopScrolling(); };
            viewer.ManipulationStarting += delegate { StopScrolling(); };
            UpdateEdges();
        }

        private void ShowBar()
        {
            if (bar == null || viewer.ScrollableHeight <= 0) return;
            if (!barTimer.IsEnabled) Fade(bar, 1, 85);
            barTimer.Stop();
            barTimer.Start();
        }

        private void HoverList(object sender, MouseEventArgs e)
        {
            overBar = e.GetPosition(Tasks).X >= Tasks.ActualWidth - 21;
            if (overBar) ShowBar();
        }

        private void LeaveList(object sender, MouseEventArgs e)
        {
            overBar = false;
        }

        private void Scrolled(object sender, ScrollChangedEventArgs e)
        {
            if (viewer == null || e.OriginalSource != viewer) return;
            UpdateEdges();
            if (Math.Abs(e.VerticalChange) > .1) ShowBar();
        }

        private void UpdateEdges()
        {
            if (viewer.ScrollableHeight < .5)
            {
                lastEdges = -1;
                viewer.OpacityMask = null;
                return;
            }
            int edges = (viewer.VerticalOffset > 1 ? 1 : 0) |
                        (viewer.VerticalOffset < viewer.ScrollableHeight - 1 ? 2 : 0);
            if (lastEdges == edges && maskHeight == viewer.ActualHeight) return;
            lastEdges = edges;
            maskHeight = viewer.ActualHeight;
            // Only soften a clipped edge. Fully visible first and last rows stay crisp.
            var mask = new LinearGradientBrush { StartPoint = new Point(.5, 0), EndPoint = new Point(.5, 1) };
            double fade = Math.Min(.16, 13 / Math.Max(1, viewer.ActualHeight));
            mask.GradientStops.Add(new GradientStop((edges & 1) != 0 ? Colors.Transparent : Colors.Black, 0));
            mask.GradientStops.Add(new GradientStop(Colors.Black, fade));
            mask.GradientStops.Add(new GradientStop(Colors.Black, 1 - fade));
            mask.GradientStops.Add(new GradientStop((edges & 2) != 0 ? Colors.Transparent : Colors.Black, 1));
            mask.Freeze();
            viewer.OpacityMask = mask;
        }

        private void Wheel(object sender, MouseWheelEventArgs e)
        {
            if (viewer == null || viewer.ScrollableHeight < .5) return;
            e.Handled = true;
            double distance = SystemParameters.WheelScrollLines < 0
                ? viewer.ViewportHeight : Math.Min(viewer.ViewportHeight, SystemParameters.WheelScrollLines * 29);
            if (!scrolling) scrollTarget = viewer.VerticalOffset;
            scrollTarget = Limit(scrollTarget - e.Delta / 120.0 * distance, 0, viewer.ScrollableHeight);
            ShowBar();
            if (!Animations)
            {
                viewer.ScrollToVerticalOffset(scrollTarget);
                return;
            }
            if (scrolling) return;
            scrolling = true;
            scrollClock.Restart();
            CompositionTarget.Rendering += AdvanceScroll;
        }

        private void AdvanceScroll(object sender, EventArgs e)
        {
            double elapsed = scrollClock.Elapsed.TotalSeconds;
            if (elapsed < .004) return;
            scrollClock.Restart();
            scrollTarget = Math.Min(viewer.ScrollableHeight, scrollTarget);
            double remaining = scrollTarget - viewer.VerticalOffset;
            if (!IsVisible || Math.Abs(remaining) < 1.2 || viewer.IsMouseCaptureWithin || !Animations)
            {
                if (!viewer.IsMouseCaptureWithin) viewer.ScrollToVerticalOffset(scrollTarget);
                StopScrolling();
                return;
            }
            double step = remaining * (1 - Math.Exp(-elapsed * 23));
            if (Math.Abs(step) < 1) step = Math.Sign(remaining);
            viewer.ScrollToVerticalOffset(viewer.VerticalOffset + step);
        }

        private void StopScrolling()
        {
            CompositionTarget.Rendering -= AdvanceScroll;
            scrollClock.Stop();
            scrolling = false;
        }

        private void StopMotion()
        {
            StopScrolling();
            Sparks.Children.Clear();
            Tasks.BeginAnimation(OpacityProperty, null);
            Tasks.RenderTransform = Transform.Identity;
            TabPosition.BeginAnimation(TranslateTransform.XProperty, null);
            if (bar != null) bar.BeginAnimation(OpacityProperty, null);
            var panel = ChildOf<VirtualizingStackPanel>(Tasks);
            if (panel == null) return;
            foreach (FrameworkElement container in panel.Children)
            {
                container.RenderTransform = Transform.Identity;
                container.BeginAnimation(OpacityProperty, null);
                var line = ChildOf<Grid>(container);
                if (line == null) continue;
                line.RenderTransform = Transform.Identity;
                line.BeginAnimation(OpacityProperty, null);
            }
        }

        private void EnterLine(object sender, MouseEventArgs e)
        {
            var line = (Grid)sender;
            var spot = (Border)line.FindName("Spot");
            var tint = ((SolidColorBrush)Resources["Accent"]).Color;
            var radial = new RadialGradientBrush(Color.FromArgb(34, tint.R, tint.G, tint.B),
                                                 Color.FromArgb(9, tint.R, tint.G, tint.B));
            radial.RadiusX = .66;
            radial.RadiusY = 2.2;
            spot.Background = radial;
            Illuminate(sender, e);
            Fade(spot, 1, 135);
        }

        private void Illuminate(object sender, MouseEventArgs e)
        {
            var line = (Grid)sender;
            var spot = (Border)line.FindName("Spot");
            var gradient = spot.Background as RadialGradientBrush;
            if (gradient == null || !Animations) return;
            var p = e.GetPosition(line);
            gradient.Center = gradient.GradientOrigin = new Point(p.X / Math.Max(1, line.ActualWidth), .5);
        }

        private void ExitLine(object sender, MouseEventArgs e)
        {
            Fade((Border)((Grid)sender).FindName("Spot"), 0, 160);
        }

        private void LineLoaded(object sender, RoutedEventArgs e)
        {
            var row = (Grid)sender;
            if (Animations && IsLoaded && !scrolling) Reveal(row, 5);
        }

        private void Fade(UIElement element, double to, int ms)
        {
            double current = element.Opacity;
            element.BeginAnimation(OpacityProperty, null);
            element.Opacity = to;
            if (Animations && Math.Abs(current - to) > .001)
                element.BeginAnimation(OpacityProperty, Ease(current, to, ms));
        }

        private static DoubleAnimation Ease(double from, double to, int ms)
        {
            return new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(ms))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
                FillBehavior = FillBehavior.Stop
            };
        }

        private void Reveal(FrameworkElement element, double offset)
        {
            if (!Animations) return;
            var shift = new TranslateTransform();
            element.RenderTransform = shift;
            shift.BeginAnimation(TranslateTransform.YProperty, Ease(offset, 0, 230));
            element.BeginAnimation(OpacityProperty, Ease(.45, 1, 195));
        }

        private void SlideNeighbors(int index)
        {
            if (!Animations) return;
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(delegate
            {
                for (int i = index; i < Math.Min(Tasks.Items.Count, index + 18); i++)
                {
                    var container = Tasks.ItemContainerGenerator.ContainerFromIndex(i) as ListBoxItem;
                    if (container == null) break;
                    var shift = new TranslateTransform();
                    container.RenderTransform = shift;
                    shift.BeginAnimation(TranslateTransform.YProperty, Ease(14, 0, 180));
                }
            }));
        }

        private void UpdateIndicator(bool animate)
        {
            var tab = showingDone ? FinishedTab : PendingTab;
            if (tab.ActualWidth <= 0 || !IsLoaded) return;
            double left = tab.TranslatePoint(new Point(6, 0), Navigation).X;
            double width = Math.Max(10, tab.ActualWidth - 12);
            double start = TabPosition.X;
            if (!animate && TabPosition.HasAnimatedProperties &&
                Math.Abs((double)TabPosition.GetAnimationBaseValue(TranslateTransform.XProperty) - left) < .1 &&
                Math.Abs(Indicator.Width - width) < .1) return;
            TabPosition.X = left;
            Indicator.Width = width;
            if (animate && Animations)
                TabPosition.BeginAnimation(TranslateTransform.XProperty, Ease(start, left, 220));
            else TabPosition.BeginAnimation(TranslateTransform.XProperty, null);
        }

        private void Spark(Point center)
        {
            var burst = new Canvas { IsHitTestVisible = false };
            Canvas.SetLeft(burst, center.X);
            Canvas.SetTop(burst, center.Y);
            Sparks.Children.Add(burst);
            for (int i = 0; i < 9; i++)
            {
                double angle = 2 * Math.PI * i / 9 - .25;
                double x = Math.Cos(angle);
                double y = Math.Sin(angle);
                var dash = new Line
                {
                    Stroke = i % 3 == 0 ? Brushes.Coral : (Brush)Resources["Accent"],
                    StrokeThickness = 2, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round
                };
                burst.Children.Add(dash);
                double length = i % 2 == 0 ? 24 : 19;
                dash.BeginAnimation(Line.X1Property, Ease(4*x, (length-2)*x, 350));
                dash.BeginAnimation(Line.Y1Property, Ease(4*y, (length-2)*y, 350));
                dash.BeginAnimation(Line.X2Property, Ease(9*x, length*x, 350));
                dash.BeginAnimation(Line.Y2Property, Ease(9*y, length*y, 350));
            }
            var fade = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(220)) { BeginTime = TimeSpan.FromMilliseconds(115) };
            fade.Completed += delegate { Sparks.Children.Remove(burst); };
            burst.BeginAnimation(OpacityProperty, fade);
        }
    }
}
