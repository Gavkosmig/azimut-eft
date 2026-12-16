using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace TarkovMinimap
{
    internal sealed partial class RaidBoard : Form
    {
        private readonly TrailMap source,view=new TrailMap();
        private readonly RaidPlan plan;
        private readonly RaidNotes notes;
        private readonly Action save;
        private readonly List<MapData> locations;
        private readonly List<FloorPlan> floors;
        private readonly Action<MapData> select;
        private readonly ContextMenuStrip menu=new ContextMenuStrip {Renderer=new FieldMenu(),Font=Design.Body};
        private readonly FieldButton place,spawn,overview,follow,monitor,journal,route,exit,economy;
        private readonly FieldButton packing,missing,rooms,toRoute;
        private readonly Panel progress=new Panel {BackColor=Design.Line};
        private readonly Panel filled=new Panel {BackColor=Design.Mist};
        private bool missingOnly;
        private EconomyWindow ledger;
        private readonly FieldButton[] tabs=new FieldButton[5];
        private readonly Label status=Caption(Design.Mono,Design.Mist),summary=Caption(Design.Head,FieldTheme.Sand),
            sub=Caption(Design.Body,FieldTheme.Quiet),hint=Caption(Design.Body,FieldTheme.Quiet);
        private readonly BoardList list=new BoardList();
        private readonly RichTextBox inspect=new RichTextBox {BorderStyle=BorderStyle.None,ReadOnly=true,
            DetectUrls=false,BackColor=FieldTheme.Surface,ForeColor=FieldTheme.Sand,Font=Design.Body,ScrollBars=RichTextBoxScrollBars.Vertical};
        private int tab;
        private string mapKey;
        private int sidebar;
        private bool ready;
        public bool HasPeers {get{return view.Partners.Count>0;}}

        public RaidBoard(TrailMap source,RaidNotes notes,List<MapData> locations,List<FloorPlan> floors,Action<MapData> select,Action journalAction,Action save)
        {
            this.floors=floors;
            this.source=source;this.notes=notes;plan=source.Plan;this.save=save;this.locations=locations;this.select=select;
            Text="Азимут   /   План рейда";
            AutoScaleMode=AutoScaleMode.None;
            Design.Window(this);
            DoubleBuffered=true;
            KeyPreview=true;
            StartPosition=FormStartPosition.Manual;
            var main=Screen.FromControl(source);
            var target=Screen.AllScreens.FirstOrDefault(s=>s.DeviceName!=main.DeviceName);
            var area=(target??main).WorkingArea;
            MinimumSize=new Size(Math.Min(862,area.Width),Math.Min(580,area.Height));
            int available=source.PointToScreen(Point.Empty).X-area.Left-32;
            int w=Math.Min(1310,area.Width);
            if(target==null && available>=MinimumSize.Width) w=Math.Min(w,available);
            int h=Math.Min(848,area.Height);
            Bounds=new Rectangle(area.Left+(target==null && available>=MinimumSize.Width?8:(area.Width-w)/2),area.Top+(area.Height-h)/2,w,h);
            if(target!=null) WindowState=FormWindowState.Maximized;
            place=Button("",null,Locations);place.Dropdown=true;
            spawn=Button("Спавн","pin",PickSpawn);
            overview=Button("Вся карта","square",delegate {view.Overview=true;view.Zoom=1;view.Follow();});
            follow=Button("За мной","focus",delegate {view.Overview=false;view.Zoom=2;view.Follow();});
            monitor=Button("На экран","tactical",Screens);monitor.Dropdown=true;
            journal=Button("Задания","quests",journalAction); journal.BackColor=Design.Amber;
            economy=Button("Лут и цены","star",OpenEconomy);
            economy.ForeColor=Design.Mist;
            index=source.Market.Index;
            source.Market.Changed+=EconomyChanged;
            route=Button("",null,delegate {plan.Enabled=!plan.Enabled;save();});
            exit=Button("",null,ExitMenu);exit.Dropdown=true;
            packing=Button("",null,delegate {OpenTab(1);});
            packing.ForeColor=Design.Mist;
            missing=Button("",null,delegate {missingOnly=!missingOnly;Fill(true);});
            rooms=Button("+ Комната",null,delegate {OpenTab(2);});
            toRoute=Button("К маршруту","pin",delegate {OpenTab(0);});
            toRoute.BackColor=Design.Amber;
            progress.Controls.Add(filled);
            progress.SizeChanged+=delegate {UpdateProgress();};
            Controls.Add(progress);
            string[] names={"Маршрут","Сборы","Легенда","Подбор карты","Поиск лута"};
            for(int i=0;i<tabs.Length;i++)
            {
                int n=i;
                tabs[i]=Button(names[i],i==3?"pin":i==4?"search":null,delegate {OpenTab(n);});
            }
            SetupSearch();
            Controls.AddRange(new Control[]{view,status,summary,sub,hint,list,inspect});
            Design.DarkScrollbars(inspect);
            view.Cursor=Cursors.Hand;
            view.Inspect=delegate(string text) {if(text!=null) ShowInfo(text);};
            view.StartPicked+=delegate(PointF point) {
                source.Extracts.SetStart(source.Map,point,true);
                plan.ChosenExit=null;
                spawn.Text="Спавн";
                save();
            };
            view.Changed+=delegate {
                spawn.Text="Спавн"; ShowInfo(null);
            };
            Resize+=delegate {LayoutBoard();};
            ready=true;
            LayoutBoard();
            RefreshPlan();
        }

        private static Label Caption(Font font,Color color)
        {
            return new Label {Font=font,ForeColor=color,TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true,UseMnemonic=false};
        }
        private FieldButton Button(string text,string glyph,Action click)
        {
            var button=new FieldButton {Text=text,Glyph=glyph};
            button.Click+=delegate {click();};Controls.Add(button);return button;
        }
        private void LayoutBoard()
        {
            if(!ready || WindowState==FormWindowState.Minimized) return;
            int w=ClientSize.Width,h=ClientSize.Height;
            sidebar=w-Math.Min(454,Math.Max(340,w/3))-16;
            place.SetBounds(62,15,Math.Min(195,Math.Max(100,w-688)),36);
            spawn.SetBounds(place.Right+8,15,104,36);
            overview.SetBounds(spawn.Right+8,15,111,36);
            follow.SetBounds(overview.Right+8,15,102,36);
            monitor.SetBounds(w-272,15,132,36);
            journal.SetBounds(w-132,15,116,36);
            int left=sidebar-32;
            view.SetBounds(16,68,left,Math.Max(190,h-214));
            status.SetBounds(18,view.Bottom+4,left-141,30);
            economy.SetBounds(view.Right-134,view.Bottom+5,134,30);
            inspect.SetBounds(18,status.Bottom+6,left-4,88);
            int width=w-sidebar-16;
            for(int i=0;i<3;i++) tabs[i].SetBounds(sidebar+i*(width+6)/3,68,(width-12)/3,36);
            int half=(width-6)/2;
            tabs[3].SetBounds(sidebar,110,half,34);
            tabs[4].SetBounds(sidebar+half+6,110,width-half-6,34);
            summary.SetBounds(sidebar+2,151,width-(tab<=1?132:4),32);
            packing.SetBounds(w-140,151,124,32);
            missing.Bounds=packing.Bounds;
            progress.SetBounds(sidebar+2,222,width-4,4);
            finder.SetBounds(sidebar,151,width,34);
            sub.SetBounds(sidebar+2,184,width-4,tab==1?34:43);
            list.SetBounds(sidebar,232,width,h-347);
            hint.SetBounds(sidebar+2,list.Bottom+4,width-4,52);
            route.SetBounds(sidebar,h-53,Math.Min(150,width/2-6),37);
            exit.SetBounds(route.Right+8,h-53,w-16-route.Right-8,37);
            rooms.Bounds=route.Bounds;
            toRoute.Bounds=exit.Bounds;
            nextSpot.SetBounds(route.Left,route.Top,route.Width,route.Height);
            allSpots.SetBounds(exit.Left,exit.Top,exit.Width,exit.Height);
            Invalidate();
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if(!ready) return;
            Design.Compass(e.Graphics,17,15,36);
            using(var p=new Pen(Design.Line)) e.Graphics.DrawLine(p,16,60,Width-16,60);
        }
        private void ShowInfo(string text)
        {
            string value=text??(view.Extracts.Picking?"Выберите треугольник спавна на большой карте. ПКМ отменяет выбор.":
                "Наведите на замок, цель или выход для подробностей.\nКолесо — масштаб, зажмите ЛКМ для перемещения. ПКМ вернёт камеру к отряду.");
            if(inspect.Text!=value) inspect.Text=value;
        }
        private void PickSpawn()
        {
            view.Extracts.Picking=!view.Extracts.Picking;
            spawn.Text=view.Extracts.Picking?"Отмена":"Спавн";
            view.Invalidate(); ShowInfo(null);
        }
        private void ResetMenu()
        {
            while(menu.Items.Count>0) menu.Items[0].Dispose();
        }
        private void Option(string title,bool enabled,Action action)
        {
            var option=new ToolStripMenuItem(title){Checked=enabled,Padding=new Padding(5,5,10,5)};
            option.Click+=delegate {action();};
            menu.Items.Add(option);
        }
        private void Locations()
        {
            ResetMenu();
            foreach(var m in locations)
                Option(m.Name,m==source.Map,delegate {UseLocation(m);});
            menu.Show(place,new Point(0,place.Height));
        }
        private void Screens()
        {
            ResetMenu();
            int n=0;
            foreach(var display in Screen.AllScreens)
            {
                var screen=display;
                Option("Экран "+(++n)+"   "+screen.Bounds.Width+" × "+screen.Bounds.Height,
                    Screen.FromControl(this).DeviceName==screen.DeviceName,delegate {
                        WindowState=FormWindowState.Normal;
                        var r=screen.WorkingArea;
                        Bounds=new Rectangle(r.X+4,r.Y+4,Math.Min(1200,r.Width-8),Math.Min(800,r.Height-8));
                        WindowState=FormWindowState.Maximized;
                    });
            }
            menu.Show(monitor,new Point(0,monitor.Height));
        }
        private void ExitMenu()
        {
            ResetMenu();
            Option("Выход автоматически",plan.ChosenExit==null,delegate {plan.ChosenExit=null;save();});
            foreach(var ex in plan.Exits)
            {
                string name=ex.Name;
                Option(name+(ex.Condition==""?"":" · "+ex.Condition),name==plan.ChosenExit,delegate {plan.ChosenExit=name;save();});
            }
            menu.Items.Add(new ToolStripSeparator());
            string[] modes={"Выходы ЧВК","Выходы Дикого","Скрыть выходы"};
            for(int i=0;i<modes.Length;i++)
            {
                int mode=i;
                Option(modes[i],source.Extracts.Mode==i,delegate {source.Extracts.Mode=mode;plan.ChosenExit=null;save();});
            }
            menu.Show(exit,new Point(exit.Width,0),ToolStripDropDownDirection.AboveLeft);
        }
        public void SyncPosition()
        {
            view.Mirror(source);
            string pos=source.LastFix==null?(plan.Origin.HasValue?"Старт по спавну":"Нет снимка"):source.Outside?"Снимок вне карты":String.Format("X {0:0}  Z {1:0}   {2:HH:mm:ss}",source.LastFix.X,source.LastFix.Z,source.LastFix.TimeUtc.ToLocalTime());
            status.Text=pos+"   /   "+(source.Floor==null?"Общий план":source.Floor.Name)+"   /   Отряд "+(view.Partners.Count+1);
        }
        public void RefreshPlan()
        {
            bool change=mapKey!=source.Map.Key;
            mapKey=source.Map.Key;
            place.Text=source.Map.Name;
            if(change) {spawn.Text="Спавн";spotIndex=-1;}
            SyncPosition();
            ShowInfo(null);
            Fill(change);
        }
        private void Focus(List<PointF> points,bool room)
        {
            if(view.Extracts.Picking) PickSpawn();
            if(room && !source.ShowLoot){source.ShowLoot=true;save();}
            if(!room && !source.ShowQuests){source.ShowQuests=true;save();}
            view.FocusPoints(points,room);
        }
        private void UpdateProgress()
        {
            int total=plan.Supplies.Count,readyCount=plan.Supplies.Count(s=>notes.Checked(s.Id));
            filled.SetBounds(0,0,total==0?0:progress.Width*readyCount/total,progress.Height);
            packing.Text=total==0?"К сборам":"Сборы  "+readyCount+" / "+total;
            if(tab!=1) return;
            summary.Text=total==0?"Сборы":readyCount==total?"Всё собрано":"Собрано  "+readyCount+" / "+total;
            sub.Text=total==0?"Добавьте задание или комнату в план.":
                readyCount==total?"Список готов. Проверьте маршрут и выход.":"Осталось позиций: "+(total-readyCount)+"   ·   "+source.Map.Name;
            missing.Text=missingOnly?"Показать всё":"Что осталось";
            missing.BackColor=missingOnly?Design.Selection:FieldTheme.Surface;
            missing.ForeColor=missingOnly?Design.Amber:FieldTheme.Sand;
        }

        private static BoardRow ObjectiveRow(RaidPlan.Stop stop)
        {
            var row=new BoardRow {Title=stop.Title,Detail=stop.Detail};
            if(stop.Equipment==null) return row;
            row.EquipmentColor=stop.Packed?Design.Mist:Design.Amber;
            if(stop.Required.Count==1 && stop.Detail.Contains(stop.Required[0].Name))
                row.Equipment=stop.Packed?"Собрано":"Нужно взять с собой";
            else row.Equipment=(stop.Packed?"Собрано  ·  ":"")+stop.Equipment;
            return row;
        }

        private void Fill(bool reset)
        {
            for(int i=0;i<tabs.Length;i++)
            {
                tabs[i].BackColor=tab==i?Design.Selection:FieldTheme.Surface;
                tabs[i].ForeColor=tab==i?Design.Amber:FieldTheme.Quiet;
            }
            route.Text=plan.Enabled?"Скрыть линию":"Показать линию";
            route.BackColor=plan.Enabled?Design.Selection:FieldTheme.Surface;
            route.ForeColor=plan.Enabled?Design.Amber:FieldTheme.Quiet;
            exit.Text=plan.ChosenExit??(source.Extracts.Mode==2?"Выходы скрыты":"Выход · авто");
            var rows=new List<BoardRow>();
            tabs[4].Text=source.SearchItem==null?"Поиск лута":"Лут · "+source.SearchItem.Count(source.Map.Key);
            summary.Visible=tab!=4;
            finder.Visible=tab==4;
            nextSpot.Visible=allSpots.Visible=tab==4 && source.SearchItem!=null;
            route.Visible=exit.Visible=tab!=1 && (tab!=4 || source.SearchItem==null);
            packing.Visible=tab==0;
            rooms.Visible=toRoute.Visible=tab==1;
            progress.Visible=missing.Visible=tab==1 && plan.Supplies.Count>0;
            summary.Width=list.Width-(tab<=1?132:4);
            sub.Height=tab==1?34:43;
            UpdateProgress();
            if(tab==3) FillRanking(rows);
            if(tab==4) FillSearch(rows);
            if(tab==0)
            {
                summary.Text=plan.Origin.HasValue?String.Format("{0} м  ·  точек {1}",Math.Round(plan.Length),plan.Stops.Count):"Точка старта";
                sub.Text=plan.Warning.Length>0?plan.Warning:"По прямой, без учёта стен. Проверьте выход в игре.";
                hint.Text="Нажмите на точку, чтобы найти её на карте. Галочка завершает цель и обновляет маршрут.";
                int number=0;
                foreach(var stop in plan.Stops)
                {
                    var s=stop;
                    var row=ObjectiveRow(s);
                    row.Badge=(++number).ToString();
                    string distance=number>1 && s.Leg<0.5?"здесь же":Math.Round(s.Leg)+" м";
                    row.Meta=(s.Exit?"ВЫХОД":number==1?"ДАЛЕЕ":s.Room?"КОМНАТА":"ЦЕЛЬ")+"   ·   "+distance+
                        (s.Choices!=null && s.Choices.Count>1?"   ·   вариантов "+s.Choices.Count:"");
                    row.Accent=s.Exit?Design.Mist:Design.Amber;
                    row.Open=delegate {Focus(new List<PointF>{s.At},s.Room);};
                    if(!s.Exit) row.Toggle=delegate {plan.Complete(s); if(s.Room) save();};
                    rows.Add(row);
                }
                if(!plan.Origin.HasValue)
                {
                    rows.Add(new BoardRow {Title="Указать спавн",Badge="+",
                        Detail="Выберите старт на большой карте или сделайте снимок в игре.",Open=PickSpawn});
                    foreach(var pending in plan.Pending)
                    {
                        var point=pending;
                        var row=ObjectiveRow(point);
                        row.Meta="В ПЛАНЕ";
                        row.Open=delegate {Focus(point.Choices,point.Room);};
                        rows.Add(row);
                    }
                }
                if(!plan.Stops.Any(s=>!s.Exit) && plan.Pending.Count==0)
                {
                    rows.Add(new BoardRow {Title="Выбрать задания",Badge="+",Detail="В журнале нажмите «Отслеживать».",Open=journal.PerformClick});
                    rows.Add(new BoardRow {Title="Добавить комнату",Badge="+",Detail="Выберите дверь в легенде. Ключ появится в сборах.",Open=delegate {OpenTab(2);}});
                }
                foreach(var objective in plan.Unplaced)
                {
                    var goal=objective;
                    var row=ObjectiveRow(goal);
                    row.Meta="БЕЗ ТОЧНОЙ МЕТКИ";
                    row.Toggle=delegate {plan.Complete(goal);};
                    row.Open=delegate {if(goal.Equipment==null) journal.PerformClick();else OpenTab(1);};
                    row.Accent=FieldTheme.Quiet;
                    rows.Add(row);
                }
            }
            if(tab==1)
            {
                hint.Text="Нажмите на вещь, чтобы отметить её. Условия заданий стоит сверить в игре.";
                foreach(var item in plan.Supplies)
                {
                    var supply=item;
                    bool taken=notes.Checked(supply.Id);
                    if(missingOnly && taken) continue;
                    string kind=supply.Action.ToUpperInvariant();
                    if(supply.Name.Contains(" / ")) kind+="  ·  НА ВЫБОР";
                    Action toggle=delegate {notes.Toggle(supply.Id);};
                    rows.Add(new BoardRow {Badge=supply.Kind=="key"?"key":supply.Qty+"×",Title=supply.Name,Meta=kind,Detail=String.Join(", ",supply.Sources),
                        Toggle=toggle,Open=toggle,Checked=taken,Accent=supply.Kind=="plant"?Design.Amber:supply.Kind=="gear"?Design.Mist:Color.FromArgb(174,194,228)});
                }
                if(plan.Supplies.Count==0) rows.Add(new BoardRow {Title="Выбрать задания",Badge="+",Detail="Включите отслеживание в журнале. Известные требования для этой карты появятся здесь.",Open=journal.PerformClick});
                else if(rows.Count==0) rows.Add(new BoardRow {Title="Все позиции отмечены",Detail="Показать собранные вещи",Open=missing.PerformClick});
            }
            if(tab==2)
            {
                var keys=source.RoomKeys;
                summary.Text="Комнаты и ключи  ·  "+keys.Count;
                sub.Text="Галочка справа добавляет комнату в маршрут. Нажмите на название, чтобы найти дверь.";
                hint.Text="Лут и контейнеры приведены для радиуса 7 м от двери. Они могут быть за стеной. Содержимое меняется от рейда к рейду.";
                rows.Add(new BoardRow {Title="Тайники и двери",Detail="Бирюзовая точка — тайник, замок — ключ.",Toggle=delegate {source.ShowLoot=!source.ShowLoot;save();},Checked=source.ShowLoot});
                rows.Add(new BoardRow {Title="Цели заданий",Detail="Ромб — предмет, круг — место действия.",Toggle=delegate {source.ShowQuests=!source.ShowQuests;save();},Checked=source.ShowQuests});
                rows.Add(new BoardRow {Title="Спавны ЧВК",Detail="Треугольник — старт, флаг — возможный выход.",Toggle=delegate {source.Extracts.ShowStarts=!source.Extracts.ShowStarts;save();},Checked=source.Extracts.ShowStarts});
                foreach(var key in keys)
                {
                    var room=key;
                    bool named=key.Room!="Запертое помещение";
                    rows.Add(new BoardRow {Title=named?key.Room:key.Name,Detail=((named?key.Name:"")+plan.Describe(key.Name)).Trim(),
                        Badge="key",Checked=plan.Includes(key.Name),Accent=Design.Amber,
                        Open=delegate {Focus(room.Doors,true);},Toggle=delegate {plan.ToggleRoom(room.Name);save();}});
                }
            }
            list.SetItems(rows,reset);
        }
        private void EconomyChanged()
        {
            view.Invalidate();
            if(tab==4) Fill(false);
        }

        public void OpenEconomy()
        {
            if(ledger==null || ledger.IsDisposed)
            {
                ledger=new EconomyWindow(source.Market,delegate(LootIndex.Item item) {
                    OpenTab(4);ChooseItem(item);
                });
                ledger.Show(this);
            }
            else {ledger.WindowState=FormWindowState.Normal;ledger.Activate();}
        }

        protected override void Dispose(bool disposing)
        {
            if(disposing)
            {
                source.Market.Changed-=EconomyChanged;
                if(ledger!=null && !ledger.IsDisposed) ledger.Dispose();
            }
            if(disposing && !source.IsDisposed && source.SearchItem!=null)
            {
                source.SearchItem=null;
                source.Invalidate();
            }
            if(disposing) menu.Dispose();
            base.Dispose(disposing);
        }
    }
}
