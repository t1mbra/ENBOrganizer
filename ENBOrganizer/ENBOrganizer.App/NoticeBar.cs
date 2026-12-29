using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace ENBOrganizer.App
{
    public enum NoticeKind { Info, Warning, Error }

    public sealed class NoticeBar : Border
    {
        private readonly Queue<Tuple<string,NoticeKind,Action,string>> pending = new Queue<Tuple<string,NoticeKind,Action,string>>();
        private readonly Button undo=new Button { Content="Undo", Foreground=Brushes.White,
            Background=new SolidColorBrush(Color.FromArgb(42,255,255,255)), Padding=new Thickness(10,4,10,4),
            VerticalAlignment=VerticalAlignment.Center, BorderThickness=new Thickness(0) };
        private readonly Button details=new Button { Content="Details", FontSize=12, Background=Brushes.Transparent,
            BorderThickness=new Thickness(0), HorizontalAlignment=HorizontalAlignment.Left, Padding=new Thickness(0,4,8,2),
            MinHeight=24, Height=26 };
        private Action action;
        private readonly DispatcherTimer timer = new DispatcherTimer();
        private readonly TextBlock symbol = new TextBlock { FontFamily=new FontFamily("Segoe MDL2 Assets"), FontSize=19, Margin=new Thickness(4,6,12,0) };
        private readonly TextBlock label = new TextBlock { FontWeight=FontWeights.SemiBold, FontSize=14 };
        private readonly TextBlock body = new TextBlock { TextWrapping=TextWrapping.Wrap, Foreground=Brushes.White, FontSize=14, Margin=new Thickness(0,3,6,0) };
        private readonly ScrollViewer scroll = new ScrollViewer { MaxHeight=124, VerticalScrollBarVisibility=ScrollBarVisibility.Auto, HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled };

        public NoticeBar()
        {
            Visibility=Visibility.Collapsed;
            HorizontalAlignment=HorizontalAlignment.Right;
            VerticalAlignment=VerticalAlignment.Bottom;
            MaxWidth=440;
            CornerRadius=new CornerRadius(10);
            BorderThickness=new Thickness(3,1,1,1);
            Padding=new Thickness(12,10,8,12);
            var panel=new DockPanel();
            var close=new Button {
                Content="\uE711", FontFamily=new FontFamily("Segoe MDL2 Assets"),
                ToolTip="Dismiss", Width=32, Height=32, Padding=new Thickness(0),
                VerticalAlignment=VerticalAlignment.Top, Foreground=Brushes.White,
                Background=Brushes.Transparent, BorderThickness=new Thickness(0)
            };
            AutomationProperties.SetName(close,"Dismiss notification");
            close.Click+=(s,e)=>Dismiss();
            DockPanel.SetDock(close,Dock.Right);
            panel.Children.Add(close);
            DockPanel.SetDock(undo,Dock.Right);
            panel.Children.Add(undo);
            undo.Click+=(s,e)=>{
                var callback=action;
                Dismiss();
                try { callback?.Invoke(); }
                catch(Exception ex) { Show(ex.Message,NoticeKind.Error); }
            };
            panel.Children.Add(symbol);
            var content=new StackPanel { Margin=new Thickness(0,2,6,0) };
            content.Children.Add(label);
            details.Click+=(s,e)=> {
                bool opening=scroll.Visibility!=Visibility.Visible;
                scroll.Visibility=opening ? Visibility.Visible : Visibility.Collapsed;
                details.Content=opening ? "Hide details" : "Details";
                if (opening) timer.Stop(); else timer.Start();
            };
            label.TextWrapping=TextWrapping.Wrap;
            content.Children.Add(details);
            scroll.Content=body;
            content.Children.Add(scroll);
            panel.Children.Add(content);
            Child=panel;
            timer.Tick+=(s,e)=>{ if (!IsMouseOver && !IsKeyboardFocusWithin && Window.GetWindow(this)?.IsActive==true) Dismiss(); };
            MouseLeave+=(s,e)=>{ if(timer.IsEnabled) { timer.Stop(); timer.Start(); } };
            Unloaded+=(s,e)=>timer.Stop();
            PreviewKeyDown+=(s,e)=>{ if(e.Key==Key.Escape) { Dismiss(); e.Handled=true; } };
        }

        public static void Show(string text, NoticeKind kind=NoticeKind.Info, Window owner=null, Action onUndo=null, string detail=null)
        {
            var app=Application.Current;
            if (app==null || String.IsNullOrWhiteSpace(text)) return;
            app.Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(()=>{
                var target=owner ?? app.MainWindow;
                var bar=target?.FindName("Notifications") as NoticeBar;
                if (bar==null) return;
                if (detail==null && (text.Length>76 || text.Contains("\n") || text.Contains(@":\"))) {
                    detail=text;
                    var first=text.Split('\n')[0].Trim();
                    text=first.StartsWith("ENB Organizer ") ? first :
                        kind==NoticeKind.Error ? "Action failed" : kind==NoticeKind.Warning ? "Check this item" : "More information";
                }
                bar.pending.Enqueue(Tuple.Create(text,kind,onUndo,detail));
                if (bar.Visibility==Visibility.Collapsed) bar.Next();
            }));
        }

        public void Dismiss()
        {
            timer.Stop();
            action=null;
            BeginAnimation(OpacityProperty,null);
            Visibility=Visibility.Collapsed;
            if (pending.Count>0) Next();
        }

        private void Next()
        {
            var entry=pending.Dequeue();
            action=entry.Item3;
            undo.Visibility=action==null?Visibility.Collapsed:Visibility.Visible;
            bool error=entry.Item2==NoticeKind.Error, warning=entry.Item2==NoticeKind.Warning;
            var accent=new SolidColorBrush(error ? Color.FromRgb(255,132,139) :
                warning ? Color.FromRgb(255,216,99) : Color.FromRgb(117,229,169));
            Background=new SolidColorBrush(error ? Color.FromRgb(56,29,39) :
                warning ? Color.FromRgb(51,44,24) : Color.FromRgb(19,46,40));
            BorderBrush=label.Foreground=symbol.Foreground=accent;
            symbol.Text=error ? "\uEA39" : warning ? "\uE7BA" : "\uE946";
            label.Text=entry.Item1;
            body.Text=entry.Item4 ?? "";
            details.Foreground=accent;
            details.Content="Details";
            details.Visibility=String.IsNullOrWhiteSpace(entry.Item4)?Visibility.Collapsed:Visibility.Visible;
            scroll.Visibility=Visibility.Collapsed;
            AutomationProperties.SetName(this,entry.Item2+": "+label.Text);
            scroll.ScrollToTop();
            Visibility=Visibility.Visible;
            if (SystemParameters.ClientAreaAnimation)
                BeginAnimation(OpacityProperty,new DoubleAnimation(.65,1,TimeSpan.FromMilliseconds(140)));
            timer.Interval=TimeSpan.FromSeconds(Math.Min(30,(action!=null?18:error?12:warning?9:6)+entry.Item1.Length/35));
            timer.Start();
        }
    }
}
