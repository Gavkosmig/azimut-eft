using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace TarkovMinimap
{
    internal sealed class RaidNotes : Panel
    {
        private readonly TrailMap map;
        private readonly List<MapData> maps;
        private readonly FieldButton tasks=new FieldButton {AccessibleName="Пункты отслеживаемых заданий"};
        private readonly FieldButton keys=new FieldButton {AccessibleName="Ключи от ценных комнат"};
        private readonly FieldButton board=new FieldButton {AccessibleName="План рейда и второй монитор",Text="План",ForeColor=Design.Mist};
        private readonly NoteList body=new NoteList();
        private readonly List<Note> goals=new List<Note>(),rooms=new List<Note>();
        private readonly HashSet<string> checkedIds=new HashSet<string>();
        private enum Page { Closed, Tasks, Keys }
        private Page page;
        private bool passive;
        public event Action ResizeRequested,Changed,OpenJournal,OpenBoard;
        public int KeyCount {get{return rooms.Count;}}
        public int GoalCount {get{return goals.Count;}}
        public bool IsOpen {get{return page!=Page.Closed;}}
        public string State {get{return page.ToString();}}
        public string Marks {get{return String.Join(",",checkedIds);}}
        public bool Checked(string id) {return checkedIds.Contains(id);}
        public void Toggle(string id)
        {
            if(!checkedIds.Remove(id)) checkedIds.Add(id);
            foreach(var item in goals) if(item.Id==id) item.Done=Checked(id);
            foreach(var item in rooms) if(item.Id==id) item.Done=Checked(id);
            body.Invalidate();
            UpdateTabs();
            if(Changed!=null) Changed();
        }

        public RaidNotes(TrailMap map,List<MapData> maps,ToolTip hints)
        {
            this.map=map;
            this.maps=maps;
            BackColor=FieldTheme.Ink;
            Controls.AddRange(new Control[]{tasks,keys,board,body});
            board.Click+=delegate { if(OpenBoard!=null) OpenBoard(); };
            hints.SetToolTip(board,"Маршрут, подготовка и легенда · второй монитор");
            tasks.Click+=delegate {
                if(goals.Count==0) {if(OpenJournal!=null) OpenJournal();return;}
                Choose(Page.Tasks);
            };
            keys.Click+=delegate {Choose(Page.Keys);};
            body.ActivateNote=Activate;
            hints.SetToolTip(tasks,"Цели заданий · повторный клик сворачивает список");
            hints.SetToolTip(keys,"Ключи этой локации · повторный клик сворачивает список");
            hints.SetToolTip(body,"Квадрат — отметить, прицел — показать на карте");
        }

        public void Restore(string state,string marks)
        {
            page=state=="Keys"?Page.Keys:state=="Closed"?Page.Closed:Page.Tasks;
            checkedIds.Clear();
            checkedIds.UnionWith(marks.Split(new[]{','},StringSplitOptions.RemoveEmptyEntries));
        }

        private void Choose(Page next)
        {
            page=page==next?Page.Closed:next;
            Fill();
            if(ResizeRequested!=null) ResizeRequested();
            if(Changed!=null) Changed();
        }

        private bool Local(QuestObjective o)
        {
            return o.Points.ContainsKey(map.Map.Key) || Array.IndexOf(o.Maps,map.Map.Key)>=0;
        }

        public void Reload(bool added)
        {
            rooms.Clear();
            foreach(var key in map.RoomKeys)
            {
                string room=key.Room=="Запертое помещение"?"":key.Room;
                rooms.Add(new Note {Id="k:"+map.Map.Key+":"+key.Name,Title=room,Text=key.Name,Points=key.Doors});
            }
            goals.Clear();
            // Keep each quest together, including handovers and objectives without map markers.
            foreach(bool here in new[]{true,false})
            foreach(var quest in map.Quests.Catalog)
            {
                if(!map.Quests.Active.Contains(quest.Id) || quest.Objectives.Exists(Local)!=here) continue;
                for(int i=0;i<quest.Objectives.Count;i++)
                {
                    var objective=quest.Objectives[i];
                    List<PointF> points;
                    objective.Points.TryGetValue(map.Map.Key,out points);
                    string prefix="";
                    if(!Local(objective) && objective.Maps.Length>0)
                    {
                        var locations=new List<string>();
                        foreach(string key in objective.Maps)
                        {
                            var other=maps.Find(m=>m.Key==key);
                            if(other!=null) locations.Add(other.Name);
                        }
                        if(locations.Count>0) prefix=String.Join(", ",locations)+" · ";
                    }
                    goals.Add(new Note {Id=quest.Id+":"+i,Title=i==0?quest.Name:"",
                        Text=prefix+objective.Text,Points=points});
                }
            }
            if(added) page=Page.Tasks;
            if(goals.Count==0 && page==Page.Tasks) page=Page.Closed;
            Fill();
        }

        private void Fill()
        {
            var items=page==Page.Keys?rooms:goals;
            foreach(var item in items) item.Done=checkedIds.Contains(item.Id);
            body.ShowNotes(items,page==Page.Keys);
            UpdateTabs();
        }

        private void Activate(Note item,bool mark)
        {
            if(passive) return;
            if(mark)
            {
                item.Done=!item.Done;
                if(item.Done) checkedIds.Add(item.Id); else checkedIds.Remove(item.Id);
                body.Invalidate();
                UpdateTabs();
            }
            else
            {
                if(item.Points==null || map.Extracts.Picking) return;
                bool room=page==Page.Keys;
                if(room) map.ShowLoot=true; else map.ShowQuests=true;
                map.FocusPoints(item.Points,room);
            }
            if(Changed!=null) Changed();
        }

        private string Count(List<Note> items)
        {
            int n=0;
            foreach(var note in items) if(checkedIds.Contains(note.Id)) n++;
            return n+"/"+items.Count;
        }
        private void UpdateTabs()
        {
            tasks.Text=goals.Count==0 || Width<245?"Цели":"Цели  "+Count(goals);
            keys.Text=rooms.Count==0 || Width<245?"Ключи":"Ключи  "+Count(rooms);
            tasks.Glyph=Width<337?null:"check";
            keys.Glyph=Width<337?null:"key";
            tasks.BackColor=page==Page.Tasks?Design.Selection:FieldTheme.Surface;
            keys.BackColor=page==Page.Keys?Design.Selection:FieldTheme.Surface;
            tasks.ForeColor=page==Page.Tasks?Design.Amber:FieldTheme.Quiet;
            keys.ForeColor=page==Page.Keys?Design.Amber:FieldTheme.Quiet;
        }
        public void Arrange(int top,int width,int height,bool through)
        {
            passive=through;
            SetBounds(10,top,width,height);
            Visible=height>0;
            if(height<=0) return;
            board.Visible=!through;
            int planWidth=through?0:Math.Min(92,width/4)+6;
            board.SetBounds(width-planWidth+6,0,Math.Max(1,planWidth-6),30);
            int half=(width-planWidth-6)/2;
            tasks.SetBounds(0,0,half,30);
            keys.SetBounds(half+6,0,width-planWidth-half-6,30);
            body.Visible=IsOpen;
            body.SetBounds(0,35,width,Math.Max(1,height-35));
            UpdateTabs();
        }

        private sealed class Note
        {
            public string Id,Title,Text;
            public List<PointF> Points;
            public int Top,Height,Heading;
            public bool Done;
        }

        private sealed class NoteList : ScrollableControl
        {
            private List<Note> items=new List<Note>();
            private int current=-1,hover=-1;
            private bool keys;
            private const TextFormatFlags Format=TextFormatFlags.WordBreak|TextFormatFlags.NoPrefix|
                TextFormatFlags.NoPadding|TextFormatFlags.TextBoxControl;
            public Action<Note,bool> ActivateNote;

            public NoteList()
            {
                AutoScroll=true;
                DoubleBuffered=true;
                TabStop=true;
                BackColor=FieldTheme.Surface;
                Design.DarkScrollbars(this);
            }
            public void ShowNotes(List<Note> source,bool isKeys)
            {
                items=source;
                keys=isKeys;
                AccessibleName=keys?"Ключи локации":"Пункты заданий";
                current=hover=-1;
                AutoScrollPosition=Point.Empty;
                Measure();
            }
            protected override void OnSizeChanged(EventArgs e)
            {
                base.OnSizeChanged(e);
                Measure();
            }
            private void Measure()
            {
                if(Width<100) return;
                int y=0,w=Width-SystemInformation.VerticalScrollBarWidth;
                foreach(var item in items)
                {
                    item.Top=y;
                    item.Heading=item.Title.Length==0?0:TextRenderer.MeasureText(item.Title,Design.Strong,
                        new Size(w-22,10000),Format).Height+10;
                    item.Height=item.Heading+Math.Max(32,TextRenderer.MeasureText(item.Text,Design.Body,
                        new Size(w-62,10000),Format).Height+12);
                    y+=item.Height;
                }
                AutoScrollMinSize=new Size(0,y);
                Invalidate();
            }
            private int Hit(int y)
            {
                y-=AutoScrollPosition.Y;
                return items.FindIndex(item=>y>=item.Top && y<item.Top+item.Height);
            }
            protected override void OnMouseMove(MouseEventArgs e)
            {
                base.OnMouseMove(e);
                int next=Hit(e.Y);
                Cursor=next>=0?Cursors.Hand:Cursors.Default;
                if(hover!=next) {hover=next;Invalidate();}
            }
            protected override void OnMouseLeave(EventArgs e)
            {
                base.OnMouseLeave(e);
                hover=-1;Invalidate();
            }
            protected override void OnMouseDown(MouseEventArgs e)
            {
                base.OnMouseDown(e);
                if(e.Button!=MouseButtons.Left) return;
                Focus();
                current=Hit(e.Y);
                if(current<0) return;
                var item=items[current];
                ActivateNote(item,e.X<32 || item.Points==null);
                Invalidate();
            }
            protected override bool IsInputKey(Keys key)
            {
                return key==Keys.Down || key==Keys.Up || key==Keys.Enter || base.IsInputKey(key);
            }
            protected override void OnKeyDown(KeyEventArgs e)
            {
                base.OnKeyDown(e);
                if(items.Count==0) return;
                if(e.KeyCode==Keys.Down || e.KeyCode==Keys.Up)
                {
                    current=Math.Max(0,Math.Min(items.Count-1,current+(e.KeyCode==Keys.Up?-1:1)));
                    var item=items[current];
                    int top=-AutoScrollPosition.Y;
                    if(item.Top<top || item.Top+item.Height>top+Height)
                        AutoScrollPosition=new Point(0,item.Top);
                    Invalidate();
                }
                else if(current>=0 && (e.KeyCode==Keys.Space || e.KeyCode==Keys.Enter))
                    ActivateNote(items[current],e.KeyCode==Keys.Space);
                else return;
                e.SuppressKeyPress=true;
            }
            protected override void OnPaint(PaintEventArgs e)
            {
                base.OnPaint(e);
                var g=e.Graphics;
                g.SmoothingMode=SmoothingMode.AntiAlias;
                int w=ClientSize.Width;
                if(items.Count==0)
                    TextRenderer.DrawText(g,"Для этой локации в базе пока нет ключей.",Design.Body,
                        Rectangle.Inflate(ClientRectangle,-12,-8),FieldTheme.Quiet,Format);
                for(int i=0;i<items.Count;i++)
                {
                    var item=items[i];
                    int y=item.Top+AutoScrollPosition.Y;
                    if(y+item.Height<=0 || y>=Height) continue;
                    if(i==hover || (Focused && i==current))
                        using(var hot=new SolidBrush(Design.Hover)) g.FillRectangle(hot,0,y,w,item.Height);
                    if(item.Heading>0)
                        TextRenderer.DrawText(g,item.Title,Design.Strong,new Rectangle(11,y+7,w-22,item.Heading-7),Design.Amber,Format);
                    y+=item.Heading;
                    int h=item.Height-item.Heading;
                    using(var border=new Pen(item.Done?Design.Mist:FieldTheme.Quiet))
                    using(var path=Design.Round(new Rectangle(11,y+9,13,13),3)) g.DrawPath(border,path);
                    if(item.Done) Design.Glyph(g,"check",9,y+6,Design.Mist);
                    TextRenderer.DrawText(g,item.Text,Design.Body,new Rectangle(33,y+6,w-62,h-6),
                        item.Done?FieldTheme.Quiet:FieldTheme.Sand,Format);
                    if(item.Points!=null) Design.Glyph(g,"focus",w-25,y+7,keys?Design.Amber:Design.Mist);
                    using(var line=new Pen(Design.Line)) g.DrawLine(line,9,y+h-1,w-9,y+h-1);
                }
            }
        }
    }
}
