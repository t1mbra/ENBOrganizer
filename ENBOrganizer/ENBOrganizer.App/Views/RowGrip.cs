using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using ENBOrganizer.App.ViewModels;

namespace ENBOrganizer.App.Views
{
    public sealed class RowGrip : Button
    {
        ItemsControl list;
        int from, to;
        double start;
        bool active;
        FrameworkElement Row(int i) { return (FrameworkElement)list.ItemContainerGenerator.ContainerFromIndex(i); }

        public RowGrip()
        {
            Cursor = Cursors.Hand;
            ToolTip = "Drag to reorder · Alt + Up / Down";
            System.Windows.Automation.AutomationProperties.SetName(this, "Reorder item");
            var dots = new System.Windows.Controls.Primitives.UniformGrid { Rows=3, Columns=2 };
            for (int i=0;i<6;i++) dots.Children.Add(new System.Windows.Shapes.Ellipse { Width=3, Height=3, Margin=new Thickness(1.6), Fill=Brushes.LightSteelBlue });
            Content = dots;
        }

        void Prepare()
        {
            DependencyObject owner = this;
            while (owner != null && !(owner is ItemsControl)) owner = VisualTreeHelper.GetParent(owner);
            list = (ItemsControl)owner;
            from = to = list.Items.IndexOf(DataContext);
        }

        protected override void OnPreviewMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            Prepare();
            if (from < 0) return;
            Focus();
            start = e.GetPosition(list).Y;
            active = CaptureMouse();
            Cursor = Cursors.SizeAll;
            e.Handled = true;
        }

        void Offset(int index, double y)
        {
            var row = Row(index);
            if (row == null) return;
            var shift = row.RenderTransform as TranslateTransform;
            if (shift == null || shift.IsFrozen) row.RenderTransform = shift = new TranslateTransform();
            double previous = shift.Y;
            shift.BeginAnimation(TranslateTransform.YProperty,null);
            shift.Y = y;
            if (index != from && SystemParameters.ClientAreaAnimation)
                shift.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(previous,y,TimeSpan.FromMilliseconds(125)) {
                    FillBehavior = FillBehavior.Stop, EasingFunction = new QuadraticEase { EasingMode=EasingMode.EaseOut } });
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (!active || Row(from)==null) return;
            double y = e.GetPosition(list).Y;
            if (Math.Abs(y-start) < SystemParameters.MinimumVerticalDragDistance && to==from) return;
            var row = Row(from);
            Panel.SetZIndex(row,2);
            row.Opacity = .87;
            Offset(from,y-start);
            int next=from;
            while (next+1<list.Items.Count && y > Top(next+1)+Row(next+1).ActualHeight/2) next++;
            while (next>0 && y < Top(next-1)+Row(next-1).ActualHeight/2) next--;
            if (next != to)
            {
                for (int i=Math.Min(from,Math.Min(next,to)); i<=Math.Max(from,Math.Max(next,to)); i++)
                    if (i!=from) Offset(i, i>from && i<=next ? -row.ActualHeight : i<from && i>=next ? row.ActualHeight : 0);
                to=next;
            }
        }

        double Top(int i)
        {
            var r=Row(i);
            return r.TranslatePoint(new Point(),list).Y - r.RenderTransform.Value.OffsetY;
        }

        protected override void OnLostMouseCapture(MouseEventArgs e)
        {
            if (!active) return;
            active=false;
            Cursor=Cursors.Hand;
            for (int i=Math.Min(from,to);i<=Math.Max(from,to);i++)
            {
                var r=Row(i);
                if (r==null) continue;
                r.RenderTransform=Transform.Identity;
                r.Opacity=1;
                Panel.SetZIndex(r,0);
            }
        }

        void Commit()
        {
            try { ((IReorderable)list.DataContext).MoveRow(from,to); }
            catch (Exception ex) { NoticeBar.Show("Could not save order. " + ex.Message, NoticeKind.Error); }
        }

        protected override void OnPreviewMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            if (!active) return;
            ReleaseMouseCapture();
            Commit();
            e.Handled=true;
        }

        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
            if (active && e.Key==Key.Escape) { ReleaseMouseCapture(); e.Handled=true; return; }
            if (Keyboard.Modifiers!=ModifierKeys.Alt || (e.SystemKey!=Key.Up && e.SystemKey!=Key.Down)) return;
            Prepare();
            to += e.SystemKey==Key.Up ? -1 : 1;
            Commit();
            e.Handled=true;
        }
    }
}
