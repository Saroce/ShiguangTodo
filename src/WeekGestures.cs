using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Shiguang {
partial class App {
    static int WeekSnap(double y,bool endpoint=false){
        int minutes=(int)Math.Round(y/(WeekMinute*Quarter),MidpointRounding.AwayFromZero)*Quarter;
        return Math.Max(0,Math.Min(endpoint?1440:1440-Quarter,minutes));
    }
    static void WeekSelection(double anchor,double current,out int start,out int duration){
        int a=WeekSnap(anchor,true),b=WeekSnap(current,true);
        start=Math.Min(1440-Quarter,Math.Min(a,b));
        duration=Math.Max(Quarter,Math.Abs(a-b));
    }
    static bool CanStretch(Entry e){
        return e.Status==0&&e.Running==0&&e.Start>=0&&e.Logged==0;
    }
    static int StretchDuration(Entry e,double deltaY){
        // Work in relative time to keep a pre-existing non-quarter start intact.
        return Math.Max(Quarter,WeekSnap(Math.Max(Quarter,e.Estimate)*WeekMinute+deltaY,true));
    }
    sealed class WeekGestures {
        readonly App app;
        readonly Grid grid;
        readonly DateTime monday;
        readonly Border preview,tail,badge;
        readonly TextBlock label;
        readonly TranslateTransform position=new TranslateTransform();
        int column,start,duration;
        double anchor,grab;
        Entry resizing,dragged;
        bool moved;
        DateTime nextScroll;

        public WeekGestures(App owner,Grid timeline,DateTime first){
            app=owner;grid=timeline;monday=first;
            preview=Box(null,Tint(Accent,"35"),4,0,app.Blue);
            tail=Box(null,Tint(Accent,"35"),4,0,app.Blue);
            label=app.T("",12,"#FFFFFF",true);
            badge=Box(new Viewbox{Child=label,StretchDirection=StretchDirection.DownOnly},Accent,5,3);
            badge.Height=24;badge.RenderTransform=position;
            foreach(var layer in new[]{preview,tail,badge}){
                layer.VerticalAlignment=VerticalAlignment.Top;
                layer.IsHitTestVisible=false;
                layer.Visibility=Visibility.Collapsed;
                Panel.SetZIndex(layer,10);
                Add(grid,layer);
            }
            grid.PreviewDragEnter+=(s,a)=>OnDrag(a,false);
            grid.PreviewDragOver+=(s,a)=>OnDrag(a,false);
            grid.PreviewDrop+=(s,a)=>OnDrag(a,true);
            grid.DragLeave+=(s,a)=>Hide();
            grid.Focusable=true;
            grid.MouseMove+=OnMove;
            grid.MouseLeftButtonUp+=OnRelease;
            grid.LostMouseCapture+=(s,a)=>{if(a.OriginalSource==grid){grid.ClearValue(FrameworkElement.CursorProperty);Hide();}};
            grid.PreviewKeyDown+=(s,a)=>{
                if(a.Key==Key.Escape&&grid.IsMouseCaptured){
                    grid.ReleaseMouseCapture();a.Handled=true;
                }
            };
        }
        public void Show(int col,int at,int length,double pointer){
            int end=at+length;
            if(col>=1&&col<=7){
                Grid.SetColumn(preview,col);
                preview.Margin=Top(at*WeekMinute);
                preview.Height=Math.Max(2,(Math.Min(1440,end)-at)*WeekMinute);
                preview.Visibility=Visibility.Visible;
            }else preview.Visibility=Visibility.Collapsed;
            if(end>1440&&col<7){
                Grid.SetColumn(tail,col+1);
                tail.Margin=Top(0);
                tail.Height=Math.Max(2,(end-1440)*WeekMinute);
                tail.Visibility=Visibility.Visible;
            }else tail.Visibility=Visibility.Collapsed;
            // Keep the label beside the pointer even for tasks spanning midnight.
            label.Text=HM(at)+(length==0?"":end>1440?" – 次日 "+HM(end-1440):" – "+HM(end));
            Grid.SetColumn(badge,Math.Max(1,col+(end>1440&&column==col+1?1:0)));
            double top=app.weekScroll==null?0:app.weekScroll.VerticalOffset;
            double y=pointer-top<32?pointer+8:pointer-31;
            double bottom=app.weekScroll==null?WeekHourHeight*24:top+app.weekScroll.ViewportHeight;
            position.Y=Math.Max(top,Math.Min(bottom-24,y));
            badge.Visibility=Visibility.Visible;
        }
        public void Hide(){
            preview.Visibility=tail.Visibility=badge.Visibility=Visibility.Collapsed;
        }
        void ScrollAtEdge(double y){
            var scroll=app.weekScroll;
            if(scroll==null||DateTime.UtcNow<nextScroll)return;
            double pos=y-scroll.VerticalOffset;
            int dir=pos<16?-1:pos>scroll.ViewportHeight-16?1:0;
            if(dir==0)return;
            scroll.ScrollToVerticalOffset(scroll.VerticalOffset+dir*WeekMinute*Quarter);
            nextScroll=DateTime.UtcNow.AddMilliseconds(60);
        }
        public void AddCell(Border cell,int col){
            cell.AllowDrop=true;
            cell.MouseLeftButtonDown+=(s,a)=>{
                a.Handled=true;
                var y=a.GetPosition(grid).Y;
                if(a.ClickCount==2)app.Edit(null,monday.AddDays(col-1),app.filter,WeekSnap(y));
                else Begin(col,y,null);
            };
            int hover=-1;
            cell.MouseMove+=(s,a)=>{
                int minute=WeekSnap(a.GetPosition(grid).Y);
                if(minute==hover)return;
                hover=minute;
                cell.ToolTip="双击添加 "+HM(minute)+" 的任务，拖动可按 15 分钟框选时段";
            };
        }
        public void AddCard(Grid lanes,WeekSlot slot,Button card,int col){
            card.AllowDrop=true;
            if(slot.Actual)return;
            var task=slot.Task;
            card.PreviewMouseLeftButtonDown+=(s,a)=>{
                dragged=task;
                grab=a.GetPosition(card).Y;
            };
            card.QueryContinueDrag+=(s,a)=>{if(a.EscapePressed)Hide();};
            if(slot.Continues||!CanStretch(task))return;
            var mark=Box(null,app.data.Cat(task.Cat).Color,1);
            mark.Height=2;mark.MaxWidth=18;mark.VerticalAlignment=VerticalAlignment.Center;
            var grip=Box(mark);
            grip.AllowDrop=true;
            grip.Height=slot.Height<23?4:6;grip.VerticalAlignment=VerticalAlignment.Top;
            grip.Margin=Top(slot.Y+slot.Height-grip.Height);
            grip.Opacity=.35;grip.Cursor=Cursors.SizeNS;
            grip.ToolTip="拖动底边调整预计时长 · 每格 15 分钟";
            grip.MouseEnter+=delegate{grip.Opacity=1;};
            grip.MouseLeave+=delegate{grip.Opacity=.35;};
            grip.MouseLeftButtonDown+=(s,a)=>{
                a.Handled=true;
                Begin(col,a.GetPosition(grid).Y,task);
            };
            grip.MouseRightButtonUp+=delegate{app.StatusMenu(card,task);};
            Add(lanes,grip,slot.Lane);
        }
        void Begin(int col,double y,Entry task){
            column=col;anchor=y;resizing=task;moved=false;
            grid.Focus();
            if(grid.CaptureMouse())grid.Cursor=task==null?Cursors.Cross:Cursors.SizeNS;
        }
        void OnMove(object sender,MouseEventArgs a){
            if(!grid.IsMouseCaptured)return;
            if(a.LeftButton!=MouseButtonState.Pressed){grid.ReleaseMouseCapture();return;}
            double y=a.GetPosition(grid).Y;
            if(!moved&&Math.Abs(y-anchor)<SystemParameters.MinimumVerticalDragDistance)return;
            moved=true;
            if(resizing==null){
                WeekSelection(anchor,y,out start,out duration);
                Show(column,start,duration,y);
            }else{
                duration=StretchDuration(resizing,y-anchor);
                int col=(Book.Date(resizing.Day)-monday).Days+1;
                Show(col,resizing.Start,duration,y);
            }
            ScrollAtEdge(y);
            a.Handled=true;
        }
        void OnRelease(object sender,MouseButtonEventArgs a){
            if(!grid.IsMouseCaptured)return;
            a.Handled=true;
            grid.ReleaseMouseCapture();
            if(!moved)return;
            if(resizing==null)app.Edit(null,monday.AddDays(column-1),app.filter,start,duration);
            else if(CanStretch(resizing)&&duration!=resizing.Estimate&&app.data.Items.Contains(resizing)){
                app.BeginChange(resizing);
                resizing.Estimate=duration;
                resizing.Customized=true;
                resizing.Record("调整预计用时为 "+duration+" 分钟");
                app.Changed();
            }
        }
        void OnDrag(DragEventArgs a,bool commit){
            if(!a.Data.GetDataPresent("ShiguangTask"))return;
            a.Handled=true;
            a.Effects=DragDropEffects.None;
            var id=a.Data.GetData("ShiguangTask") as string;
            var task=dragged!=null&&dragged.Id==id?dragged:app.data.Items.FirstOrDefault(t=>t.Id==id);
            var p=a.GetPosition(grid);
            int col=1;
            while(col<8&&p.X>=grid.ColumnDefinitions[col].Offset+grid.ColumnDefinitions[col].ActualWidth)col++;
            if(task==null||col>7||p.X<grid.ColumnDefinitions[1].Offset||p.Y<0||p.Y>=grid.Height){
                Hide();return;
            }
            int at=WeekSnap(p.Y-(task==dragged?grab:0));
            a.Effects=DragDropEffects.Move;
            if(!commit){
                column=col;Show(col,at,task.Estimate,p.Y);ScrollAtEdge(p.Y);return;
            }
            Hide();
            DateTime day=monday.AddDays(col-1);
            if(!app.data.Items.Contains(task)||(task.Day==Book.Key(day)&&task.Start==at))return;
            app.BeginChange(task);
            app.Reschedule(task,day,at);
            app.Changed();
        }
    }
}
}
