using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;

namespace TarkovMinimap
{
    internal sealed class Quest
    {
        public string Id, Name, Trader;
        public int Level, Experience;
        public readonly List<QuestObjective> Objectives = new List<QuestObjective>();
        public override string ToString() { return Name; }
    }

    internal sealed class QuestObjective
    {
        public string Kind, Text;
        public string[] Maps;
        public readonly Dictionary<string,List<PointF>> Points = new Dictionary<string,List<PointF>>();
    }

    internal sealed class QuestLayer
    {
        public readonly List<Quest> Catalog = new List<Quest>();
        public readonly HashSet<string> Active = new HashSet<string>();
        public readonly HashSet<string> Completed = new HashSet<string>();
        private readonly List<KeyValuePair<PointF,string>> visible = new List<KeyValuePair<PointF,string>>();

        public QuestLayer()
        {
            Quest quest = null;
            QuestObjective objective = null;
            using (var reader = new StreamReader(MapData.Resource("quests.txt")))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    string[] f = line.Split('\t');
                    switch (f[0])
                    {
                        case "Q":
                            quest = new Quest { Id=f[1], Name=f[2], Trader=f[3], Level=int.Parse(f[4]), Experience=int.Parse(f[5]) };
                            Catalog.Add(quest);
                            break;
                        case "O":
                            objective = new QuestObjective { Kind=f[1], Text=f[2],
                                Maps=f[3].Split(new[]{','},StringSplitOptions.RemoveEmptyEntries) };
                            quest.Objectives.Add(objective);
                            break;
                        case "P":
                            List<PointF> points;
                            if (!objective.Points.TryGetValue(f[1],out points))
                                objective.Points.Add(f[1],points=new List<PointF>());
                            points.Add(new PointF(float.Parse(f[2],CultureInfo.InvariantCulture),
                                float.Parse(f[3],CultureInfo.InvariantCulture)));
                            break;
                    }
                }
            }
            var comparer=StringComparer.Create(CultureInfo.GetCultureInfo("ru-RU"),true);
            Catalog.Sort((a,b)=>comparer.Compare(a.Name,b.Name));
        }

        public void Draw(Graphics g, MapData map, RectangleF bounds, Rectangle client, bool round, bool picking)
        {
            visible.Clear();
            if (picking || Active.Count==0) return;
            using (var pickup = new SolidBrush(Color.FromArgb(247,184,99)))
            using (var action = new SolidBrush(Design.Mist))
            using (var edge = new Pen(FieldTheme.Ink,2))
            foreach (Quest quest in Catalog)
            {
                if (!Active.Contains(quest.Id)) continue;
                foreach (QuestObjective obj in quest.Objectives)
                {
                    List<PointF> points;
                    if (!obj.Points.TryGetValue(map.Key,out points)) continue;
                    string tip=quest.Name+"\n"+obj.Text;
                    foreach (PointF world in points)
                    {
                        PointF unit=map.Position(world.X,world.Y);
                        float x=bounds.Left+unit.X*bounds.Width, y=bounds.Top+unit.Y*bounds.Height;
                        if (!client.Contains((int)x,(int)y)) continue;
                        float dx=x-client.Width/2f, dy=y-client.Height/2f, radius=client.Width/2f-3;
                        if (round && dx*dx+dy*dy>radius*radius) continue;
                        visible.Add(new KeyValuePair<PointF,string>(new PointF(x,y),tip));
                        if (obj.Kind=="pickup")
                        {
                            PointF[] diamond={new PointF(x,y-7),new PointF(x+7,y),new PointF(x,y+7),new PointF(x-7,y)};
                            g.FillPolygon(pickup,diamond);
                            g.DrawPolygon(edge,diamond);
                        }
                        else
                        {
                            g.FillEllipse(action,x-6,y-6,12,12);
                            g.DrawEllipse(edge,x-6,y-6,12,12);
                            g.FillEllipse(Brushes.Black,x-2,y-2,4,4);
                        }
                    }
                }
            }
        }

        public string Hit(Point cursor)
        {
            var matches=new List<string>();
            foreach (var mark in visible)
                if (Math.Abs(mark.Key.X-cursor.X)<=8 && Math.Abs(mark.Key.Y-cursor.Y)<=8 && !matches.Contains(mark.Value))
                    matches.Add(mark.Value);
            return matches.Count==0 ? null : string.Join("\n\n",matches.ToArray());
        }
    }

    internal sealed class QuestBanner : Control
    {
        private readonly List<MapData> maps;
        private Bitmap image;
        private MapData location;
        private PointF centre;
        private bool hasPoint;
        private Quest quest;
        private readonly Font headline=new Font("Segoe UI Semibold",24,FontStyle.Regular,GraphicsUnit.Pixel);

        public QuestBanner(List<MapData> locations)
        {
            maps=locations; DoubleBuffered=true; Dock=DockStyle.Fill;
            BackColor=FieldTheme.Surface;
        }
        public void ShowQuest(Quest entry,MapData current)
        {
            quest=entry;
            hasPoint=false;
            MapData next=current;
            centre=new PointF(.5f,.5f);
            if(quest!=null)
            {
                QuestObjective local=quest.Objectives.Find(o=>o.Points.ContainsKey(current.Key));
                if(local==null)
                {
                    foreach(var obj in quest.Objectives)
                    {
                        var other=maps.Find(m=>obj.Points.ContainsKey(m.Key));
                        if(other==null) continue;
                        next=other; local=obj; break;
                    }
                }
                if(local!=null)
                {
                    var point=local.Points[next.Key][0];
                    centre=next.Position(point.X,point.Y);
                    hasPoint=true;
                }
            }
            if(location!=next)
            {
                using(var source=next.LoadImage())
                {
                    if(image!=null) image.Dispose();
                    image=new Bitmap(source,Math.Max(1,source.Width/3),Math.Max(1,source.Height/3));
                }
                location=next;
            }
            AccessibleName=entry==null?"Нет заданий":entry.Name;
            Invalidate();
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g=e.Graphics;
            if(Width<3 || Height<3) return;
            g.SmoothingMode=SmoothingMode.AntiAlias;
            using(var clip=Design.Round(ClientRectangle,10)) g.SetClip(clip);
            if(image!=null && quest!=null)
            {
                float scale=Math.Max(Width/(float)image.Width,Height/(float)image.Height)*1.65f;
                float w=image.Width*scale,h=image.Height*scale;
                float left=Width*.82f-centre.X*w;
                float top=Height*.5f-centre.Y*h;
                g.DrawImage(image,left,top,w,h);
            }
            using(var gradient=new LinearGradientBrush(ClientRectangle,FieldTheme.Ink,Color.FromArgb(105,FieldTheme.Ink),0f))
            {
                gradient.Blend=new Blend {Positions=new[]{0f,.48f,1f},Factors=new[]{0f,.14f,1f}};
                gradient.WrapMode=WrapMode.TileFlipX;
                g.FillRectangle(gradient,ClientRectangle);
            }
            var flags=TextFormatFlags.NoPrefix|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis;
            bool showPin=hasPoint && Width>=390 && TextRenderer.MeasureText(quest.Name,headline,
                new Size((int)(Width*.65),Height-68),TextFormatFlags.WordBreak).Height<=Height-68;
            if(showPin)
            {
                int x=(int)(Width*.82f),y=Height/2;
                using(var halo=new SolidBrush(Color.FromArgb(36,Design.Amber)))
                using(var ring=new Pen(Color.FromArgb(160,Design.Amber)))
                using(var dot=new SolidBrush(Design.Amber))
                {
                    g.FillEllipse(halo,x-25,y-25,50,50);
                    g.DrawEllipse(ring,x-25,y-25,50,50);
                    g.DrawEllipse(ring,x-12,y-12,24,24);
                    g.FillEllipse(Brushes.Black,x-7,y-7,14,14);
                    g.FillEllipse(dot,x-5,y-5,10,10);
                }
                TextRenderer.DrawText(g,location.Name,Design.Small,new Rectangle(x-75,y+29,150,19),
                    FieldTheme.Sand,flags|TextFormatFlags.HorizontalCenter);
            }
            if(quest!=null)
            {
                TextRenderer.DrawText(g,quest.Trader.ToUpperInvariant(),Design.Strong,new Rectangle(15,10,Width-28,20),Design.Amber,flags);
                string details="Уровень "+quest.Level+"      /      "+quest.Experience.ToString("N0",CultureInfo.GetCultureInfo("ru-RU"))+" опыта";
                TextRenderer.DrawText(g,details,Design.Body,new Rectangle(15,Height-34,Width-28,22),FieldTheme.Sand,flags);
            }
            var rect=new Rectangle(14,32,showPin?(int)(Width*.65):Width-28,Height-68);
            string name=quest==null?"Задания не найдены":quest.Name;
            Font face=TextRenderer.MeasureText(name,headline,rect.Size,TextFormatFlags.WordBreak).Height>rect.Height ? Design.Head:headline;
            TextRenderer.DrawText(g,name,face,rect,FieldTheme.Sand,flags|TextFormatFlags.WordBreak);
        }
        protected override void Dispose(bool disposing)
        {
            if(disposing) {if(image!=null) image.Dispose(); headline.Dispose();}
            base.Dispose(disposing);
        }
    }

    internal sealed class QuestWindow : Form
    {
        private readonly TrailMap map;
        private readonly Action save;
        private readonly Dictionary<string,string> mapNames=new Dictionary<string,string> {
            {"the-lab","Лаборатория"},{"the-labyrinth","Лабиринт"},{"icebreaker","Ледокол"},
            {"the-lab-dark","Тёмная лаборатория"},{"infected-lab","Заражённая лаборатория"},
            {"infected-factory","Заражённый завод"},{"ground-zero-tutorial","Учебный Эпицентр"}
        };
        private readonly Dictionary<Quest,string> locationsByQuest=new Dictionary<Quest,string>();
        private static readonly Color Page=FieldTheme.Ink, Card=FieldTheme.Surface,
            Selected=Design.Selection, Gold=Design.Amber, Paper=FieldTheme.Sand, Muted=FieldTheme.Quiet;
        private readonly Font caption=new Font("Segoe UI",9,FontStyle.Bold);
        private readonly Font rowFont=new Font("Segoe UI",10,FontStyle.Bold);
        private readonly Font heading=new Font("Segoe UI Semibold",16);
        private readonly TextBox search=new TextBox();
        private readonly FieldButton trader=new FieldButton {Dropdown=true};
        private readonly FieldButton localOnly=new FieldButton {Glyph="pin",Dock=DockStyle.Fill};
        private bool filterByMap;
        private readonly ContextMenuStrip merchants=new ContextMenuStrip {Renderer=new FieldMenu()};
        private readonly QuestBanner banner;
        private string merchant;
        private readonly ListBox list=new ListBox();
        private readonly RichTextBox objectives=new RichTextBox();
        private readonly FieldButton all=new FieldButton(),tracked=new FieldButton(),track=new FieldButton(),locate=new FieldButton();
        private readonly FieldButton resetFilters=new FieldButton();
        private readonly Label mapStatus=new Label();
        private readonly FieldButton completed=new FieldButton(),finish=new FieldButton();
        private enum PageFilter { Open, Tracked, Completed }
        private PageFilter filter;
        private bool rebuilding,picking;
        public event Action Locating;
        public event Action<bool> TrackingChanged;

        public void SyncPicking()
        {
            if(picking!=map.Extracts.Picking) RefreshDetails();
        }

        public QuestWindow(TrailMap map,List<MapData> locations,Action save)
        {
            this.map=map; this.save=save;
            foreach(var location in locations) mapNames[location.Key]=location.Name;
            var traders=new SortedSet<string>(StringComparer.Create(CultureInfo.GetCultureInfo("ru-RU"),true));
            foreach(var quest in map.Quests.Catalog)
            {
                traders.Add(quest.Trader);
                var names=new List<string>();
                foreach(var obj in quest.Objectives)
                    foreach(var key in obj.Maps)
                    {
                        string name=MapName(key);
                        if(!names.Contains(name)) names.Add(name);
                    }
                locationsByQuest.Add(quest,string.Join(", ",names.ToArray()));
            }

            Text="Азимут   /   Задания"; Design.Window(this);
            Design.DarkScrollbars(list);
            Design.DarkScrollbars(objectives);
            banner=new QuestBanner(locations);
            StartPosition=FormStartPosition.CenterScreen; ShowInTaskbar=false; MinimizeBox=false;
            var area=Screen.FromControl(map).WorkingArea;
            MinimumSize=new Size(Math.Min(740,area.Width),Math.Min(530,area.Height));
            Size=new Size(Math.Min(986,area.Width),Math.Min(666,area.Height));

            var body=Grid(2); body.Padding=new Padding(16);
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,42));
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,58));
            body.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            Controls.Add(body);

            var catalog=Grid(1); catalog.Margin=new Padding(0,0,8,0);
            Rows(catalog,46,41,44,42,0);
            body.Controls.Add(catalog,0,0);
            catalog.Controls.Add(Label("Журнал заданий",heading,Paper),0,0);
            var tabs=Grid(3);
            foreach(int width in new[]{32,28,40}) tabs.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,width));
            catalog.Controls.Add(tabs,0,1);
            SetupButton(all,"Каталог",delegate {filter=PageFilter.Open; RefreshList();}); tabs.Controls.Add(all,0,0);
            SetupButton(tracked,"В плане",delegate {filter=PageFilter.Tracked; RefreshList();}); tabs.Controls.Add(tracked,1,0);
            SetupButton(completed,"Выполнено",delegate {filter=PageFilter.Completed; RefreshList();}); tabs.Controls.Add(completed,2,0);
            foreach(Control button in tabs.Controls) button.Font=Design.Small;

            var finder=new Panel {Dock=DockStyle.Fill,BackColor=Card,Margin=new Padding(3,5,3,4)};
            finder.Paint+=delegate(object sender,PaintEventArgs e) {
                e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
                Design.Glyph(e.Graphics,"search",10,8,search.Focused?Gold:Muted);
                if(search.Focused)
                    using(var line=new Pen(Gold,2)) e.Graphics.DrawLine(line,0,finder.Height-1,finder.Width,finder.Height-1);
            };
            search.AccessibleName="Поиск по названию задания";
            search.BorderStyle=BorderStyle.None; search.BackColor=Card; search.ForeColor=Paper;
            search.SetBounds(36,8,Math.Max(10,finder.Width-78),22);
            var clear=new FieldButton {Glyph="clear",AccessibleName="Очистить поиск",Visible=false};
            clear.SetBounds(finder.Width-33,2,30,30);
            clear.Anchor=AnchorStyles.Top|AnchorStyles.Right;
            clear.Click+=delegate {search.Clear();search.Focus();};
            finder.Controls.Add(clear);
            var placeholder=Label("Найти задание    ·    Ctrl+F",Design.Body,Muted);
            placeholder.Dock=DockStyle.None;
            placeholder.SetBounds(39,2,finder.Width-44,30);
            placeholder.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;
            placeholder.Cursor=Cursors.IBeam;
            placeholder.Click+=delegate {search.Focus();};
            finder.Controls.Add(placeholder);
            Action updateSearch=delegate {
                placeholder.Visible=search.TextLength==0;
                clear.Visible=search.TextLength>0;
                finder.Invalidate();
            };
            search.GotFocus+=delegate {updateSearch();};
            search.LostFocus+=delegate {updateSearch();};
            finder.Click+=delegate {search.Focus();};
            search.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;
            finder.Controls.Add(search); catalog.Controls.Add(finder,0,2);
            placeholder.BringToFront();
            trader.Dock=DockStyle.Fill; trader.AccessibleName="Фильтр по торговцу"; trader.Text="Все торговцы";
            merchants.Items.Add("Все торговцы",null,delegate {merchant=null;trader.Text="Все торговцы";RefreshList();});
            foreach(string name in traders)
            {
                string value=name;
                merchants.Items.Add(value,null,delegate {merchant=value;trader.Text=value;RefreshList();});
            }
            trader.Click+=delegate {merchants.Show(trader,new Point(0,trader.Height));};
            var filters=Grid(2);
            filters.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,49));
            filters.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,51));
            filters.Controls.Add(trader,0,0);
            localOnly.AccessibleName="Только задания текущей локации";
            localOnly.Click+=delegate {filterByMap=!filterByMap; RefreshList();};
            filters.Controls.Add(localOnly,1,0);
            catalog.Controls.Add(filters,0,3);
            list.DrawMode=DrawMode.OwnerDrawFixed; list.ItemHeight=57; list.IntegralHeight=false;
            list.AccessibleName="Список заданий"; list.BorderStyle=BorderStyle.None; list.BackColor=Card; list.ForeColor=Paper;
            list.Dock=DockStyle.Fill; catalog.Controls.Add(list,0,4);
            list.DrawItem+=DrawQuest;

            var file=Grid(1); file.BackColor=Card; file.Padding=new Padding(14);
            Rows(file,146,45,0,38,47); body.Controls.Add(file,1,0);
            file.Controls.Add(banner,0,0);
            var goalHeader=Grid(2); Rows(goalHeader,0);
            goalHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            goalHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,160));
            goalHeader.Controls.Add(Label("ЦЕЛИ ЗАДАНИЯ",caption,Gold),0,0);
            SetupButton(finish,"Завершить",ToggleCompleted);
            finish.ForeColor=Design.Mist;
            goalHeader.Controls.Add(finish,1,0);
            file.Controls.Add(goalHeader,0,1);
            objectives.Dock=DockStyle.Fill; objectives.ReadOnly=true; objectives.BorderStyle=BorderStyle.None;
            objectives.BackColor=Card; objectives.ForeColor=Paper; objectives.DetectUrls=false;
            objectives.ScrollBars=RichTextBoxScrollBars.Vertical; objectives.AccessibleName="Цели и места выполнения";
            file.Controls.Add(objectives,0,2);
            StyleLabel(mapStatus,Font,Muted); mapStatus.AutoEllipsis=true; file.Controls.Add(mapStatus,0,3);
            var actions=Grid(2); Rows(actions,0);
            actions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50)); actions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));
            file.Controls.Add(actions,0,4);
            var primary=new Panel {Dock=DockStyle.Fill,Margin=new Padding(3)};
            actions.Controls.Add(primary,0,0);
            SetupButton(track,"Отслеживать",ToggleTracking);
            primary.Controls.Add(track);
            SetupButton(resetFilters,"Сбросить фильтры",delegate {
                filter=PageFilter.Open; filterByMap=false;
                merchant=null;
                trader.Text="Все торговцы";
                if(search.TextLength==0) RefreshList(); else search.Clear();
                search.Focus();
            });
            resetFilters.BackColor=Gold;
            primary.Controls.Add(resetFilters);
            SetupButton(locate,"Показать на карте",delegate {
                var q=list.SelectedItem as Quest;
                if(q!=null && locate.Enabled && !map.Extracts.Picking)
                {
                    if(!map.ShowQuests) {map.ShowQuests=true; save();}
                    if(Locating!=null) Locating();
                    map.FocusQuest(q);
                    Close();
                }
            }); actions.Controls.Add(locate,1,0);

            search.TextChanged+=delegate {updateSearch(); RefreshList();};
            KeyPreview=true;
            KeyDown+=delegate(object sender,KeyEventArgs e) {
                if(e.Control && e.KeyCode==Keys.F) {search.Focus();search.SelectAll();e.SuppressKeyPress=true;}
                if(e.KeyCode==Keys.Escape)
                {
                    if(search.TextLength>0) search.Clear();
                    else Close();
                    e.SuppressKeyPress=true;
                }
            };
            list.SelectedIndexChanged+=delegate {if(!rebuilding) RefreshDetails();};
            list.KeyDown+=delegate(object s,KeyEventArgs e) {if(e.KeyCode==Keys.Space){ToggleTracking();e.SuppressKeyPress=true;}};
            RefreshList();
        }

        private static TableLayoutPanel Grid(int columns)
        {
            return new TableLayoutPanel {Dock=DockStyle.Fill,ColumnCount=columns,Margin=Padding.Empty};
        }
        private static void Rows(TableLayoutPanel grid,params int[] heights)
        {
            grid.RowCount=heights.Length;
            foreach(int height in heights)
                grid.RowStyles.Add(height<0 ? new RowStyle(SizeType.AutoSize) :
                    height==0 ? new RowStyle(SizeType.Percent,100) : new RowStyle(SizeType.Absolute,height));
        }
        private static void StyleLabel(Label label,Font font,Color color)
        {
            label.Font=font; label.ForeColor=color; label.Dock=DockStyle.Fill; label.TextAlign=ContentAlignment.MiddleLeft;
        }
        private static Label Label(string text,Font font,Color color)
        {
            var label=new Label {Text=text}; StyleLabel(label,font,color); return label;
        }
        private static void SetupButton(Button button,string text,Action click)
        {
            button.Text=text; button.Dock=DockStyle.Fill; button.FlatStyle=FlatStyle.Flat; button.BackColor=Page;
            button.ForeColor=Paper; button.FlatAppearance.BorderSize=0; button.Cursor=Cursors.Hand;
            button.Click+=delegate {click();};
        }
        private string MapName(string key)
        {
            string name; return mapNames.TryGetValue(key,out name) ? name : key;
        }
        private static string NormalizeSearch(string value) { return value.Replace('ё','е').Replace('Ё','Е'); }

        private void DrawQuest(object sender,DrawItemEventArgs e)
        {
            if(e.Index<0 || e.Index>=list.Items.Count) return;
            var q=(Quest)list.Items[e.Index]; var r=e.Bounds;
            bool selected=(e.State&DrawItemState.Selected)!=0, active=map.Quests.Active.Contains(q.Id);
            using(var bg=new SolidBrush(selected?Selected:Card)) e.Graphics.FillRectangle(bg,r);
            if(selected) using(var accent=new SolidBrush(Gold)) e.Graphics.FillRectangle(accent,r.X,r.Y,3,r.Height);
            var flags=TextFormatFlags.EndEllipsis|TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix|TextFormatFlags.VerticalCenter;
            var line=new Rectangle(r.X+12,r.Y+6,r.Width-30,23);
            TextRenderer.DrawText(e.Graphics,q.Name,rowFont,line,Paper,flags);
            line.Y+=23; line.Height=19;
            string locations=locationsByQuest[q];
            TextRenderer.DrawText(e.Graphics,q.Trader+(locations.Length>0?"  ·  "+locations:""),Font,line,Muted,flags);
            if(active) using(var dot=new SolidBrush(Gold)) e.Graphics.FillEllipse(dot,r.Right-14,r.Y+12,6,6);
            using(var border=new Pen(Page)) e.Graphics.DrawLine(border,r.Left,r.Bottom-1,r.Right,r.Bottom-1);
            if((e.State&DrawItemState.Focus)!=0) e.DrawFocusRectangle();
        }

        public void LocationChangedOnMap() { RefreshList(); }

        private void RefreshList()
        {
            var previous=list.SelectedItem; string term=NormalizeSearch(search.Text.Trim());
            int matches=0,trackedMatches=0,doneMatches=0;
            int index=list.SelectedIndex;
            rebuilding=true; list.BeginUpdate(); list.Items.Clear();
            foreach(var q in map.Quests.Catalog)
            {
                if(filterByMap && !q.Objectives.Exists(o=>Array.IndexOf(o.Maps,map.Map.Key)>=0 || o.Points.ContainsKey(map.Map.Key))) continue;
                if(merchant!=null && q.Trader!=merchant) continue;
                if(NormalizeSearch(q.Name).IndexOf(term,StringComparison.OrdinalIgnoreCase)<0) continue;
                if(map.Quests.Completed.Contains(q.Id))
                {
                    doneMatches++;
                    if(filter==PageFilter.Completed) list.Items.Add(q);
                    continue;
                }
                matches++;
                bool active=map.Quests.Active.Contains(q.Id);
                if(active) trackedMatches++;
                if(filter==PageFilter.Open || (filter==PageFilter.Tracked && active)) list.Items.Add(q);
            }
            if(list.Items.Count>0) list.SelectedIndex=previous!=null && list.Items.Contains(previous)?list.Items.IndexOf(previous):
                Math.Max(0,Math.Min(index,list.Items.Count-1));
            list.EndUpdate(); rebuilding=false;
            localOnly.Text=map.Map.Name;
            localOnly.BackColor=filterByMap?Design.Selection:Card;
            localOnly.ForeColor=filterByMap?Gold:Paper;
            localOnly.Glyph=filterByMap?"check":"pin";
            StyleTab(all,PageFilter.Open,"Каталог",matches);
            StyleTab(tracked,PageFilter.Tracked,"В плане",trackedMatches);
            StyleTab(completed,PageFilter.Completed,"Выполнено",doneMatches);
            RefreshDetails();
        }

        private void StyleTab(FieldButton button,PageFilter value,string title,int count)
        {
            button.Text=title+"  "+count;
            button.BackColor=filter==value?Design.Selection:Card;
            button.ForeColor=filter==value?Gold:Muted;
        }

        private void ToggleCompleted()
        {
            var q=list.SelectedItem as Quest; if(q==null) return;
            bool restored=map.Quests.Completed.Remove(q.Id);
            if(restored) map.Quests.Active.Add(q.Id);
            else
            {
                map.Quests.Active.Remove(q.Id);
                map.Quests.Completed.Add(q.Id);
            }
            if(TrackingChanged!=null) TrackingChanged(restored);
            save(); map.Invalidate(); RefreshList();
        }

        private void ToggleTracking()
        {
            var q=list.SelectedItem as Quest; if(q==null || map.Quests.Completed.Contains(q.Id)) return;
            bool added=!map.Quests.Active.Remove(q.Id);
            if(added) map.Quests.Active.Add(q.Id);
            if(TrackingChanged!=null) TrackingChanged(added);
            save(); map.Invalidate(); RefreshList();
        }

        private void Append(string text,Font font,Color color)
        {
            objectives.SelectionFont=font; objectives.SelectionColor=color; objectives.AppendText(text);
        }
        public void RefreshDetails()
        {
            var q=list.SelectedItem as Quest;
            bool active=q!=null && map.Quests.Active.Contains(q.Id);
            banner.ShowQuest(q,map.Map);
            objectives.Clear(); bool local=false;
            if(q==null)
                Append(filter==PageFilter.Completed && map.Quests.Completed.Count==0?"Нажмите «Завершить» в карточке задания. Здесь его можно будет вернуть в план.":
                    filter==PageFilter.Tracked && map.Quests.Active.Count==0?"Выберите задание во вкладке «Каталог» и нажмите «Отслеживать».":"Измените запрос или сбросьте фильтры.",Font,Muted);
            else foreach(var obj in q.Objectives)
            {
                bool marked=obj.Points.Count>0;
                Color color=marked?(obj.Kind=="pickup"?Color.FromArgb(247,184,99):Design.Mist):Muted;
                var names=new List<string>(); foreach(string key in obj.Maps) names.Add(MapName(key));
                if(objectives.TextLength>0) Append("\n\n",Font,Muted);
                string kind=!marked?"Без метки":obj.Kind=="pickup"?"◆  Забрать предмет":obj.Kind=="exit"?"●  Выход":"●  Место действия";
                Append(kind+(names.Count>0?"   ·   "+string.Join(", ",names.ToArray()):"")+"\n",caption,color);
                Append(obj.Text,Design.Body,Paper);
                local|=obj.Points.ContainsKey(map.Map.Key);
            }
            objectives.Select(0,0); objectives.ScrollToCaret();
            mapStatus.Text=q==null?"":local?(active?"Метки на карте · "+map.Map.Name:"Включите отслеживание, чтобы увидеть метки."):"На карте «"+map.Map.Name+"» нет меток задания.";
            if(active && local && !map.ShowQuests) mapStatus.Text="Кнопка «Показать на карте» включит слой заданий.";
            bool done=q!=null && map.Quests.Completed.Contains(q.Id);
            finish.Visible=q!=null;
            finish.Text=done?"Вернуть в план":"Завершить";
            finish.Glyph=done?null:"check";
            if(done) mapStatus.Text="Выполнено · исключено из плана рейда";
            track.Visible=track.Enabled=q!=null && !done;
            locate.Visible=!done;
            resetFilters.Visible=q==null;
            track.Text=active?"Снять отслеживание":"Отслеживать";
            picking=map.Extracts.Picking;
            if(active && local && picking) mapStatus.Text="Сначала выберите спавн или отмените выбор правой кнопкой мыши.";
            locate.Enabled=active && local && !picking;
            track.BackColor=active?Page:Design.Amber;
            locate.BackColor=locate.Enabled?Design.Amber:Page;
            locate.Glyph=locate.Width>186?"focus":null;
        }
        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if(disposing) {merchants.Dispose(); caption.Dispose(); rowFont.Dispose(); heading.Dispose();}
        }
    }
}
