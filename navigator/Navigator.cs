using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace TarkovMinimap
{
    internal sealed partial class Navigator : Form
    {
        private static readonly Color Ink = FieldTheme.Ink;
        private static readonly Color Surface = FieldTheme.Surface;

        private static readonly Color Quiet = FieldTheme.Quiet;
        private readonly Panel panel = new Panel();
        private readonly TrailMap map = new TrailMap();
        private readonly RaidNotes notes;
        private readonly RaidPlan plan;
        private RaidBoard board;
        private readonly List<MapData> locations = MapData.Load();
        private readonly FieldButton reopen, placeButton, floorButton, questButton, options, collapse, team, follow;
        private readonly Label zoomReadout;
        private readonly InputBadge inputBadge=new InputBadge();
        private readonly FieldButton layers;
        private readonly ContextMenuStrip layerMenu=new ContextMenuStrip { Renderer=new FieldMenu(), Font=Design.Body };
        private QuestWindow quests;
        private readonly List<FloorPlan> floors=FloorPlan.Load();
        private readonly Label locationStatus, title;
        private readonly ContextMenuStrip menu = new ContextMenuStrip();
        private readonly ToolTip hints = new ToolTip();
        private readonly string[] styles = {"Квадрат", "Круг", "Тактическая"};
        private readonly ScreenshotFeed feed;
        private readonly List<Fix> raid = new List<Fix>();
        private readonly HashSet<string> recorded = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private ReplayWindow replay;
        private readonly Timer timer = new Timer { Interval = 1000 };
        private readonly string settingsFile=Path.Combine(AppFiles.Profile,"settings.txt");
        private readonly Shortcuts shortcuts=new Shortcuts(AppFiles.Profile);
        private readonly Updates updates=new Updates();
        private string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            "Escape from Tarkov", "Screenshots");
        private string mapKey = "customs";
        private enum MouseMode { Off, InGame, Always }
        private MouseMode mouseMode=MouseMode.InGame;
        private readonly string[] mouseModes={"Выкл.","В игре","Всегда"};
        private readonly Timer focusTimer=new Timer { Interval=120 };
        private uint foregroundPid;
        private bool gameActive,clickThrough;
        private string mouseShortcut;
        private const int MaxTransparency=85;
        private int transparency;
        private const int WS_EX_LAYERED=0x80000, WS_EX_TRANSPARENT=0x20, WS_EX_NOACTIVATE=0x8000000;
        private bool expanded = true, started, autoFloor = true;
        private const int MinSide=200, MaxSide=600;
        private int preferredSide=364;
        private readonly Squad squad = new Squad();
        private string peerStatus;
        private bool positioned;
        private readonly NotifyIcon tray = new NotifyIcon();
        private readonly ContextMenuStrip trayMenu = new ContextMenuStrip();
        private readonly Icon compass;
        [DllImport("user32.dll")] private static extern bool ReleaseCapture();
        [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr h,int msg,IntPtr w,IntPtr l);

        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window,out uint pid);
        [DllImport("user32.dll")] private static extern bool SetLayeredWindowAttributes(IntPtr window,uint key,byte alpha,uint flags);

        protected override CreateParams CreateParams
        {
            get
            {
                var parameters=base.CreateParams;
                // Keep layered hit testing available even at full opacity.
                parameters.ExStyle|=WS_EX_LAYERED;
                if(clickThrough) parameters.ExStyle|=WS_EX_TRANSPARENT|WS_EX_NOACTIVATE;
                return parameters;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            ApplyTransparency();
        }

        private void ApplyTransparency()
        {
            const uint LWA_ALPHA=2;
            byte alpha=(byte)Math.Round(255*(100-transparency)/100.0);
            SetLayeredWindowAttributes(Handle,0,alpha,LWA_ALPHA);
        }

        private bool GameIsActive()
        {
            uint pid;
            GetWindowThreadProcessId(GetForegroundWindow(),out pid);
            if(pid==0) return false;
            if(pid==foregroundPid) return gameActive;
            try
            {
                using(var process=System.Diagnostics.Process.GetProcessById((int)pid))
                    gameActive=String.Equals(process.ProcessName,"EscapeFromTarkov",StringComparison.OrdinalIgnoreCase);
                foregroundPid=pid;
                return gameActive;
            }
            catch(ArgumentException) { return false; }
            catch(InvalidOperationException) { return false; }
            catch(System.ComponentModel.Win32Exception) { return false; }
        }

        private void UpdateMouseMode()
        {
            if(quests!=null && !quests.IsDisposed) quests.SyncPicking();
            bool pass=!map.Extracts.Picking &&
                (mouseMode==MouseMode.Always || (mouseMode==MouseMode.InGame && GameIsActive()));
            if(pass==clickThrough) return;
            clickThrough=pass;
            if(pass)
            {
                menu.Close();
                layerMenu.Close();
                map.ReleaseMouse();
            }
            hints.Active=!pass;
            UpdateStyles();
            ApplyTransparency();
            LayoutOverlay(true);
        }

        private void SetMouseMode(MouseMode mode)
        {
            mouseMode=mode;
            focusTimer.Enabled=started && mode==MouseMode.InGame;
            UpdateMouseMode();
            SaveSettings();
        }

        internal Navigator()
        {
            Text = "Азимут · Навигатор";
            compass=Icon.ExtractAssociatedIcon(typeof(Navigator).Assembly.Location);
            Icon=compass;
            ShowInTaskbar=false;
            tray.Icon=compass;
            tray.Text=Text;
            trayMenu.Renderer=new FieldMenu();
            var visibility=trayMenu.Items.Add("Скрыть карту",null,delegate {
                if(Visible) Hide(); else RestoreMap();
            });
            var mouseMenu=new ToolStripMenuItem("Сквозные клики");
            for(int i=0;i<mouseModes.Length;i++)
            {
                var mode=(MouseMode)i;
                mouseMenu.DropDownItems.Add(mouseModes[i],null,delegate {SetMouseMode(mode);});
            }
            mouseMenu.DropDown.Renderer=trayMenu.Renderer;
            trayMenu.Items.Add(mouseMenu);
            trayMenu.Items.Add("План рейда · второй монитор",null,delegate {ShowBoard();});
            trayMenu.Items.Add("Лут и экономика",null,delegate {ShowBoard();board.OpenEconomy();});
            trayMenu.Items.Add("Настройки…",null,delegate {RestoreMap();ShowSettings();});
            trayMenu.Items.Add("Горячие клавиши…",null,delegate {EditShortcuts(this);});
            trayMenu.Items.Add("Обновления…",null,delegate {ShowUpdates(this);});
            trayMenu.Items.Add(new ToolStripSeparator());
            trayMenu.Items.Add("Выйти",null,delegate {Close();});
            trayMenu.Opening+=delegate(object sender,System.ComponentModel.CancelEventArgs e) {
                e.Cancel=!Enabled;
                visibility.Text=Visible ? "Скрыть карту" : "Показать карту";
                foreach(ToolStripMenuItem item in mouseMenu.DropDownItems)
                    item.Checked=item.Text==mouseModes[(int)mouseMode];
            };
            tray.ContextMenuStrip=trayMenu;
            tray.MouseClick+=delegate(object sender,MouseEventArgs e) {
                if(e.Button==MouseButtons.Left && Enabled) RestoreMap();
            };
            FormBorderStyle = FormBorderStyle.None;
            AutoScaleMode = AutoScaleMode.None;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            BackColor = Ink;
            ForeColor = FieldTheme.Sand;
            Font = Design.Body;
            menu.Renderer = new FieldMenu();
            notes=new RaidNotes(map,locations,hints);
            map.Market=new Market(locations,AppFiles.Profile);
            map.Market.Changed+=delegate {if(!map.IsDisposed) map.Invalidate();};
            map.Plan=plan=new RaidPlan(map,notes);
            notes.OpenBoard+=ShowBoard;
            notes.ResizeRequested+=Arrange;
            notes.OpenJournal+=ShowQuests;
            notes.Changed+=delegate {
                SaveSettings();
                if(quests!=null && !quests.IsDisposed) quests.RefreshDetails();
            };
            panel.Controls.Add(notes);
            LoadSettings();
            feed = new ScreenshotFeed(this, Record);

            panel.Location=Point.Empty;
            Controls.Add(panel);
            title = LabelAt("",5,2,42,46,15,FontStyle.Bold,FieldTheme.Sand);
            title.Paint+=delegate(object sender,PaintEventArgs e) {Design.Compass(e.Graphics,6,8,30);};
            panel.Paint+=delegate(object sender,PaintEventArgs e) {
                using(var edge=new Pen(Design.Line)) e.Graphics.DrawRectangle(edge,0,0,panel.Width-1,panel.Height-1);
                bool ready=map.LastFix!=null && !map.Outside && feed.Problem==null;
                e.Graphics.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                using(var dot=new SolidBrush(ready?Design.Mist:Design.Amber))
                    e.Graphics.FillEllipse(dot,15,map.Bottom+13,7,7);
            };
            title.Cursor=Cursors.SizeAll;
            title.MouseDown += delegate(object sender,MouseEventArgs e) {
                if(e.Button!=MouseButtons.Left) return;
                ReleaseCapture(); SendMessage(Handle,0xA1,(IntPtr)2,IntPtr.Zero);
            };
            placeButton=ButtonAt(panel,"Локация",46,5,160,ShowLocations);
            placeButton.Font=Design.Head;
            placeButton.Height=40;
            placeButton.Dropdown=true;
            placeButton.BackColor=Ink;
            placeButton.AccessibleName="Сменить локацию";
            options=ButtonAt(panel,"",0,8,34,ShowSettings);
            options.Glyph="gear";
            options.AccessibleName="Настройки миникарты";
            hints.SetToolTip(options,options.AccessibleName);
            layers=ButtonAt(panel,"",0,8,34,ShowLayers);
            layers.Glyph="layers";
            layers.AccessibleName="Слои карты";
            hints.SetToolTip(layers,"Слои карты · лут, спавны, выходы и задания");
            inputBadge.Visible=false;
            panel.Controls.Add(inputBadge);
            collapse=ButtonAt(panel,"",0,8,34,Hide);
            collapse.Glyph="hide";
            collapse.AccessibleName="Скрыть в трей";
            hints.SetToolTip(collapse,collapse.AccessibleName);
            reopen=ButtonAt(this,"Азимут",0,0,126,Flip);
            reopen.Height=30;
            map.Cursor=Cursors.Hand;
            panel.Controls.Add(map);
            locationStatus=LabelAt("",30,0,200,32,12,FontStyle.Regular,Quiet);
            locationStatus.Font=Design.Body;
            zoomReadout=LabelAt("",0,0,42,32,13,FontStyle.Regular,Design.Mist);
            zoomReadout.Font=Design.Mono;
            zoomReadout.TextAlign=ContentAlignment.MiddleRight;
            map.ZoomChanged+=delegate { UpdateReadout(); };
            floorButton=ButtonAt(panel,"Этаж",0,0,80,ShowFloors);
            floorButton.Glyph="floors";
            floorButton.AccessibleName="Выбрать этаж карты";
            questButton=ButtonAt(panel,"Задания",0,0,100,ShowQuests);
            questButton.Glyph="quests";
            questButton.BackColor=Design.Amber;
            team=ButtonAt(panel,"Отряд",0,0,90,delegate {squad.Configure(this);SyncPeer();});
            team.Glyph="squad";
            team.AccessibleName="Настроить отряд";
            follow=ButtonAt(panel,"",0,0,36,map.Follow);
            follow.Glyph="focus";
            follow.AccessibleName="Вернуть камеру к отряду";
            hints.SetToolTip(follow,follow.AccessibleName+" · ПКМ");
            map.Changed+=delegate { if(started) UpdateMouseMode(); UpdateStatus(); RefreshPlan(); };
            SelectMap(locations.Find(m=>m.Key==mapKey) ?? locations[0]);
            Arrange();
            focusTimer.Tick+=delegate {UpdateMouseMode();};
            Shown += delegate {
                started = true;
                tray.Visible=true;
                BindShortcuts();
                ApplyTransparency();
                UpdateMouseMode();
                focusTimer.Enabled=mouseMode==MouseMode.InGame;
                feed.Reset(folder);
                UpdateStatus();
                timer.Start();
                updates.Notify=delegate {
                    if(!IsDisposed) tray.ShowBalloonTip(5000,"Азимут · обновление",updates.Status,ToolTipIcon.Info);
                };
                CheckAutomatically();
            };
            timer.Tick += delegate { feed.Check(); SyncPeer(); UpdateStatus(); CheckAutomatically(); };
        }

        private Label LabelAt(string text, int x, int y, int w, int h, float pixels, FontStyle style, Color color)
        {
            var label = new Label { Text = text, Font = new Font(style==FontStyle.Bold ? "Bahnschrift" : "Consolas", pixels, style, GraphicsUnit.Pixel),
                ForeColor = color, TextAlign = ContentAlignment.MiddleLeft };
            label.SetBounds(x, y, w, h);
            panel.Controls.Add(label);
            return label;
        }

        private static FieldButton ButtonAt(Control parent, string text, int x, int y, int w, Action action)
        {
            var button = new FieldButton {Text=text};
            button.SetBounds(x,y,w,35);
            button.Click += delegate { action(); };
            parent.Controls.Add(button);
            return button;
        }

        private void LoadSettings()
        {
            try
            {
                string original = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "TarkovNavigator", "settings.txt");
                string path = AppFiles.Portable || File.Exists(settingsFile) ? settingsFile : original;
                if (!File.Exists(path)) return;
                string[] lines = File.ReadAllLines(path);
                if (lines.Length > 2 && Array.IndexOf(styles,lines[2])>=0) map.Style=Array.IndexOf(styles,lines[2]);
                int side;
                if(path==settingsFile && lines.Length>3 && int.TryParse(lines[3],out side))
                    preferredSide=Math.Max(MinSide,Math.Min(MaxSide,side));
                if(lines.Length>4) map.ShowLoot=lines[4]!="0";
                if(lines.Length>5) map.Extracts.ShowStarts=lines[5]!="0";
                if(lines.Length>6) map.Quests.Active.UnionWith(lines[6].Split(new[]{','},StringSplitOptions.RemoveEmptyEntries));
                if(lines.Length>7) autoFloor=lines[7]!="0";
                int mode;
                if(lines.Length>8 && int.TryParse(lines[8],out mode) && mode>=0 && mode<=2) map.Extracts.Mode=mode;
                int percent;
                if(path==settingsFile && lines.Length>9 && int.TryParse(lines[9],out percent))
                    transparency=Math.Max(0,Math.Min(MaxTransparency,percent));
                if(path==settingsFile && lines.Length>10 && int.TryParse(lines[10],out mode) && mode>=0 && mode<mouseModes.Length)
                    mouseMode=(MouseMode)mode;
                if(path==settingsFile && lines.Length>11) map.ShowQuests=lines[11]!="0";
                notes.Restore(lines.Length>12?lines[12]:"Tasks",lines.Length>13?lines[13]:"");
                if(path==settingsFile && lines.Length>14) plan.Enabled=lines[14]!="0";
                if(path==settingsFile && lines.Length>15) plan.Restore(lines[15]);
                if(path==settingsFile && lines.Length>16)
                {
                    map.Quests.Completed.UnionWith(lines[16].Split(new[]{','},StringSplitOptions.RemoveEmptyEntries));
                    map.Quests.Active.ExceptWith(map.Quests.Completed);
                }
                if (lines.Length > 0) mapKey = lines[0];
                if (lines.Length > 1 && Path.IsPathRooted(lines[1])) folder = lines[1];
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (ArgumentException) { }
        }

        private void SaveSettings()
        {
            RefreshPlan();
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(settingsFile));
                File.WriteAllLines(settingsFile, new string[] {
                    map.Map.Key, folder, styles[map.Style], preferredSide.ToString(),
                    map.ShowLoot?"1":"0",map.Extracts.ShowStarts?"1":"0",string.Join(",",map.Quests.Active),
                    autoFloor?"1":"0",map.Extracts.Mode.ToString(),transparency.ToString(),((int)mouseMode).ToString(),
                    map.ShowQuests?"1":"0",notes.State,notes.Marks,plan.Enabled?"1":"0",plan.Selection,
                    string.Join(",",map.Quests.Completed)
                });
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        private void ChooseFolder(IWin32Window owner)
        {
            using (var dialog = new FolderBrowserDialog { Description = "Папка снимков EFT",
                ShowNewFolderButton = false, SelectedPath = Directory.Exists(folder) ? folder : "" })
            {
                if (dialog.ShowDialog(owner) != DialogResult.OK || dialog.SelectedPath == folder) return;
                folder = dialog.SelectedPath;
                NewRaid();
                SaveSettings();
            }
        }

        private void SelectMap(MapData entry)
        {
            map.SelectMap(entry); placeButton.Text=entry.Name;
            floorButton.Visible=floors.Exists(f=>f.MapKey==entry.Key);
            ApplyFloor(null);
            NewRaid();
            notes.Reload(false);
            if(quests!=null && !quests.IsDisposed) quests.LocationChangedOnMap();
            if (started) { Arrange(); SaveSettings(); }
        }

        private void RefreshPlan()
        {
            plan.Build();
            map.Invalidate();
            if(board!=null && !board.IsDisposed) board.RefreshPlan();
        }

        private void ShowBoard()
        {
            if(board==null || board.IsDisposed)
            {
                board=new RaidBoard(map,notes,locations,floors,SelectMap,ShowQuests,delegate {
                    UpdateMouseMode();
                    SaveSettings();
                    UpdateStatus();
                    if(quests!=null && !quests.IsDisposed) quests.RefreshDetails();
                });
                board.Show();
            }
            else
            {
                if(board.WindowState==FormWindowState.Minimized) board.WindowState=FormWindowState.Normal;
                board.Activate();
            }
        }

        private void ShowQuests()
        {
            if(quests==null || quests.IsDisposed)
            {
                quests=new QuestWindow(map,locations,SaveSettings);
                quests.TrackingChanged+=delegate(bool added) {
                    notes.Reload(added);
                    map.ClearTargets();
                    Arrange();
                };
                quests.Locating+=delegate { if(!expanded || !Visible) RestoreMap(); };
                quests.Show(this);
            }
            else {quests.RefreshDetails(); quests.Activate();}
        }

        private void ShowLayers()
        {
            while(layerMenu.Items.Count>0) layerMenu.Items[0].Dispose();
            AddLayer("Лут и ключи",map.ShowLoot,delegate {map.ShowLoot=!map.ShowLoot;});
            AddLayer("Избранные предметы",map.Market.ShowStars,delegate {map.Market.ShowStars=!map.Market.ShowStars;map.Market.Save();});
            AddLayer("Спавны ЧВК",map.Extracts.ShowStarts,delegate {map.Extracts.ShowStarts=!map.Extracts.ShowStarts;});
            AddLayer("Цели заданий",map.ShowQuests,delegate {map.ShowQuests=!map.ShowQuests;});
            AddLayer("Маршрут",plan.Enabled,delegate {plan.Enabled=!plan.Enabled;});
            layerMenu.Items.Add(new ToolStripSeparator());
            string[] names={"Выходы ЧВК","Выходы Дикого","Скрыть выходы"};
            for(int i=0;i<names.Length;i++)
            {
                int mode=i;
                AddLayer(names[i],map.Extracts.Mode==mode,delegate {
                    map.Extracts.Mode=mode;
                    map.Extracts.Picking=false;
                    UpdateMouseMode();
                });
            }
            layerMenu.Show(layers,new Point(layers.Width,layers.Height),ToolStripDropDownDirection.BelowLeft);
        }

        private void AddLayer(string name,bool active,Action change)
        {
            var item=new ToolStripMenuItem(name) {Checked=active,Padding=new Padding(4,5,10,5)};
            item.Click+=delegate {
                change();
                map.Invalidate();
                if(quests!=null && !quests.IsDisposed) quests.RefreshDetails();
                UpdateStatus();
                SaveSettings();
            };
            layerMenu.Items.Add(item);
        }

        private void ShowFloors()
        {
            while(menu.Items.Count>0) menu.Items[0].Dispose();
            var auto=new ToolStripMenuItem("Автовыбор этажа",null,delegate {
                autoFloor=!autoFloor;
                if(autoFloor) SyncFloor(map.LastFix);
                SetFloorLabel(map.Floor);
                SaveSettings();
            });
            auto.Checked=autoFloor;
            menu.Items.Add(auto);
            menu.Items.Add(new ToolStripSeparator());
            string baseName=map.Map.Key=="interchange" ? "Земля и парковка" : "Общий план";
            AddFloorChoice(null,baseName);
            foreach(var f in floors)
                if(f.MapKey==map.Map.Key) AddFloorChoice(f,f.Name);
            menu.Show(floorButton,new Point(0,floorButton.Height));
        }

        private void AddFloorChoice(FloorPlan floor,string name)
        {
            var item=new ToolStripMenuItem(name,null,delegate {
                autoFloor=false;
                ApplyFloor(floor);
                SaveSettings();
            });
            item.Checked=map.Floor==floor;
            menu.Items.Add(item);
        }

        private void ApplyFloor(FloorPlan floor)
        {
            map.SetFloor(floor);
            SetFloorLabel(floor);
            if(board!=null && !board.IsDisposed) board.SyncPosition();
        }

        private void SetFloorLabel(FloorPlan floor)
        {
            string baseName=map.Map.Key=="interchange" ? "Земля и парковка" : "Общий план";
            string name=floor==null ? baseName : floor.Name;
            floorButton.Text=floor==null ? "Этаж" :
                floor.Name.StartsWith("ТЦ") ? (floor.Layer=="First_Floor" ? "ТЦ 1" : "ТЦ 2") :
                char.IsDigit(floor.Name[0]) ? "Этаж "+floor.Name[0]+"" : "Подз.";
            if(map.Width<310)
            {
                floorButton.Text=floor==null?"":floor.Layer=="First_Floor"?"1":floor.Layer=="Second_Floor"?"2":
                    char.IsDigit(name[0])?name.Substring(0,1):"−1";
                floorButton.Glyph=floor==null?"floors":null;
            }
            hints.SetToolTip(floorButton,name+(autoFloor?" · автоматически":" · вручную"));
            UpdateReadout();
        }

        private void UpdateReadout()
        {
            if(zoomReadout==null) return;
            bool floorVisible=clickThrough && map.Floor!=null;
            string floor=floorVisible?floorButton.Text:"";
            if(floorVisible && map.Width<310) floor="Эт."+floor;
            string label=(floorVisible?floor+" · ":"")+map.Zoom+"×";
            int width=Math.Max(32,TextRenderer.MeasureText(label,Design.Mono).Width+4);
            zoomReadout.SetBounds(map.Right-width-5,map.Bottom,width,32);
            locationStatus.SetBounds(29,map.Bottom,zoomReadout.Left-30,32);
            zoomReadout.Text=label;
        }

        private void SyncFloor(Fix fix)
        {
            if(!autoFloor || fix==null || map.Outside) return;
            ApplyFloor(FloorPlan.Detect(floors,map.Map,fix));
        }

        private void NewRaid()
        {
            plan.Reset();
            map.Partners.Clear();
            raid.Clear();
            recorded.Clear();
            ApplyFloor(null);
            map.ResetRoute();
            if (started) feed.Reset(folder);
            UpdateStatus();
        }

        private void SyncPeer()
        {
            squad.Tick(map.Map.Key,map.LastFix);
            map.Partners.Clear();
            foreach(var peer in squad.Peers)
                if(peer.Online && peer.MapKey==map.Map.Key && peer.Position!=null)
                    map.Partners.Add(peer);
            peerStatus=squad.Connected+" из "+squad.Count+" на связи";
            map.Invalidate();
            if(board!=null && !board.IsDisposed && (squad.Count>0 || board.HasPeers)) board.SyncPosition();
        }

        private void Record(Fix fix)
        {
            if (recorded.Add(fix.Filename)) raid.Add(fix);
            map.Record(fix);
            SyncFloor(fix);
            if (Visible && !expanded) Flip();
        }

        private void OpenReplay()
        {
            if (replay == null || replay.IsDisposed)
            {
                replay = new ReplayWindow(map.Map.Key, folder, raid);
                replay.Show(this);
            }
            else replay.Activate();
        }

        private void ShowLocations()
        {
            while(menu.Items.Count>0) menu.Items[0].Dispose();
            foreach(MapData m in locations)
            {
                var item=new ToolStripMenuItem(m.Name,null,delegate {if(map.Map!=m) SelectMap(m);});
                item.Checked=m==map.Map; menu.Items.Add(item);
            }
            menu.Show(placeButton,new Point(0,placeButton.Height));
        }

        private void ShowSettings()
        {
            bool replayRequested=false, exitRequested=false;
            using(var dialog=CreateSettings(delegate { replayRequested=true; },delegate { exitRequested=true; }))
            {
                var area=Screen.FromControl(this).WorkingArea;
                int left=Left-dialog.Width-12;
                if(left<area.Left) left=Right+12;
                if(left+dialog.Width<=area.Right && left>=area.Left)
                {
                    dialog.StartPosition=FormStartPosition.Manual;
                    dialog.Location=new Point(left,Math.Max(area.Top,Math.Min(Top,area.Bottom-dialog.Height)));
                }
                dialog.ShowDialog(this);
            }
            SaveSettings();
            if(replayRequested) OpenReplay();
            if(exitRequested) Close();
        }

        private static Label SettingLabel(Form dialog,string text,int x,int y,int width,Font font,Color color)
        {
            var label=new Label {Text=text,Font=font,ForeColor=color,TextAlign=ContentAlignment.MiddleLeft};
            label.SetBounds(x,y,width,27);
            dialog.Controls.Add(label);
            return label;
        }

        private Form CreateSettings(Action replayAction,Action exitAction)
        {
            var dialog=new Form {Text="Азимут   /   Настройки",StartPosition=FormStartPosition.CenterParent,
                FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,
                AutoScaleMode=AutoScaleMode.None,AutoScroll=true,ClientSize=new Size(410,645)};
            Design.Window(dialog);
            SettingLabel(dialog,"Миникарта",20,15,215,Design.Head,FieldTheme.Sand);
            var sizeText=SettingLabel(dialog,"",230,16,160,Design.Mono,Design.Mist);
            sizeText.TextAlign=ContentAlignment.MiddleRight;
            var slider=new SizeSlider(MinSide,MaxSide,preferredSide);
            slider.SetBounds(18,47,374,26);
            dialog.Controls.Add(slider);
            Action updateSize=delegate {sizeText.Text=preferredSide+" × "+preferredSide+" px";};
            updateSize();
            slider.Changed+=delegate(int size) {preferredSide=size;updateSize();Arrange();};
            AddChoices(dialog,84,styles,map.Style,delegate(int index) {
                map.Style=index; Arrange(); map.Invalidate();
            },new[]{"square","circle","tactical"});
            SettingLabel(dialog,"Прозрачность",20,127,225,Design.Strong,FieldTheme.Sand);
            var percent=SettingLabel(dialog,transparency+" %",270,127,120,Design.Mono,Design.Mist);
            percent.TextAlign=ContentAlignment.MiddleRight;
            var fade=new SizeSlider(0,MaxTransparency,transparency) {AccessibleName="Прозрачность миникарты"};
            fade.SetBounds(18,153,374,26);
            fade.Changed+=delegate(int value) {
                transparency=value;
                percent.Text=value+" %";
                ApplyTransparency();
            };
            dialog.Controls.Add(fade);
            SettingLabel(dialog,"Сквозные клики",20,181,190,Design.Strong,FieldTheme.Sand);
            var shortcut=SettingLabel(dialog,mouseShortcut??"Через меню в трее",210,181,180,Design.Mono,Design.Mist);
            shortcut.TextAlign=ContentAlignment.MiddleRight;
            AddChoices(dialog,211,mouseModes,(int)mouseMode,delegate(int index) {SetMouseMode((MouseMode)index);});
            SettingLabel(dialog,"СЛОИ КАРТЫ",20,254,104,Design.Small,Design.Amber);
            var loot=new FieldSwitch { Text="Лут и необходимые ключи",Checked=map.ShowLoot };
            loot.SetBounds(19,282,370,32);
            loot.CheckedChanged+=delegate {map.ShowLoot=loot.Checked;map.Invalidate();};
            var starts=new FieldSwitch { Text="Места появления ЧВК",Checked=map.Extracts.ShowStarts };
            starts.SetBounds(19,317,370,32);
            starts.CheckedChanged+=delegate {map.Extracts.ShowStarts=starts.Checked;map.Invalidate();};
            dialog.Controls.AddRange(new Control[]{loot,starts});
            var exits=ButtonAt(dialog,"",20,357,210,delegate {});
            exits.Dropdown=true;
            var pick=ButtonAt(dialog,"Указать спавн",239,357,151,delegate {
                map.Extracts.Picking=true;
                UpdateMouseMode();
                map.Invalidate(); UpdateStatus(); dialog.Close();
            });
            string[] modes={"Выходы ЧВК","Выходы Дикого","Скрыть выходы"};
            Action refreshExits=delegate {
                exits.Text=modes[map.Extracts.Mode];
                pick.Enabled=map.Extracts.Mode==0 && map.Map.Key!="terminal";
            };
            refreshExits();
            var choices=new ContextMenuStrip {Renderer=new FieldMenu(),Font=Design.Body};
            dialog.Disposed+=delegate {choices.Dispose();};
            for(int i=0;i<modes.Length;i++)
            {
                int mode=i;
                choices.Items.Add(modes[i],null,delegate {
                    map.Extracts.Mode=mode;map.Extracts.Picking=false;UpdateMouseMode();refreshExits();map.Invalidate();UpdateStatus();
                });
            }
            exits.Click+=delegate {choices.Show(exits,new Point(0,exits.Height));};
            SettingLabel(dialog,"РЕЙД И ЗАПИСИ",20,407,117,Design.Small,Design.Amber);
            ButtonAt(dialog,"Отряд",20,440,106,delegate {squad.Configure(dialog);SyncPeer();}).Glyph="squad";
            ButtonAt(dialog,"Новый рейд",134,440,116,delegate {NewRaid();dialog.Close();});
            ButtonAt(dialog,"Чёрный ящик",258,440,132,delegate {replayAction();dialog.Close();});
            ButtonAt(dialog,"Папка снимков",20,485,179,delegate {ChooseFolder(dialog);}).Glyph="folder";
            ButtonAt(dialog,"Удалить снимки…",209,485,181,delegate {ScreenshotCleanup.Confirm(dialog,folder);}).ForeColor=Color.FromArgb(244,157,129);
            dialog.Paint+=delegate(object sender,PaintEventArgs e) {
                using(var rule=new Pen(Design.Line))
                {
                    e.Graphics.DrawLine(rule,124,268,390,268);
                    e.Graphics.DrawLine(rule,137,421,390,421);
                    e.Graphics.DrawLine(rule,20,575,390,575);
                }
            };
            ButtonAt(dialog,"Горячие клавиши",20,530,179,delegate {
                EditShortcuts(dialog);shortcut.Text=mouseShortcut??"Через меню в трее";
            });
            ButtonAt(dialog,"Обновления",209,530,181,delegate {ShowUpdates(dialog);});
            var quit=ButtonAt(dialog,"Выйти из Азимута",20,590,179,delegate {exitAction();dialog.Close();});
            quit.ForeColor=FieldTheme.Quiet;
            var done=ButtonAt(dialog,"Готово",209,590,181,dialog.Close);
            done.BackColor=Design.Amber;
            dialog.CancelButton=done;
            dialog.AcceptButton=done;
            return dialog;
        }

        private static void AddChoices(Form dialog,int y,string[] labels,int selected,Action<int> change,string[] icons=null)
        {
            var buttons=new FieldButton[labels.Length];
            for(int i=0;i<labels.Length;i++)
            {
                int index=i;
                buttons[i]=ButtonAt(dialog,labels[i],20+126*i,y,118,delegate {
                    buttons[selected].BackColor=Surface;
                    buttons[selected].ForeColor=FieldTheme.Sand;
                    selected=index;
                    buttons[selected].BackColor=Design.Selection;
                    buttons[selected].ForeColor=Design.Amber;
                    change(index);
                });
                if(icons!=null) buttons[i].Glyph=icons[i];
            }
            buttons[selected].BackColor=Design.Selection;
            buttons[selected].ForeColor=Design.Amber;
        }

        private void UpdateStatus()
        {
            Fix fix=map.LastFix;
            string line=feed.Problem ?? (fix==null ? "Ожидание снимка  ·  Mouse4" : map.Outside ? "Снимок вне локации" :
                String.Format("X  {0:0}     Z  {1:0}      ·      {2:HH:mm:ss}",fix.X,fix.Z,fix.TimeUtc.ToLocalTime()));
            if(map.Extracts.Picking) line="Укажи спавн на карте · ПКМ — отмена";
            else if(fix!=null && !map.Outside && feed.Problem==null && map.Extracts.Mode==0 && map.Map.Key!="terminal" && map.Extracts.Sampled && map.Extracts.Group==null)
                line=String.Format("X {0:0}   Z {1:0}    ·    Укажи спавн",fix.X,fix.Z);
            if(squad.Count>0 && map.Width>=385) line+="   ·   Отряд "+squad.Connected;
            string fullStatus=line;
            if(map.Width<260)
            {
                if(map.Extracts.Picking) line="Укажи спавн · ПКМ";
                else if(feed.Problem!=null) line="Папка снимков EFT";
                else if(fix==null) line="Снимок · Mouse4";
                else if(!map.Outside) line=String.Format("X {0:0}    Z {1:0}",fix.X,fix.Z);
            }
            locationStatus.AutoEllipsis=true;
            if(locationStatus.Text!=line)
            {
                locationStatus.Text=line;
                panel.Invalidate(new Rectangle(10,map.Bottom,16,32));
            }
            UpdateReadout();
            hints.SetToolTip(team,peerStatus??"Настроить отряд");
            hints.SetToolTip(locationStatus,fullStatus+"\n"+peerStatus);
        }
        private void Flip() { expanded = !expanded; Arrange(); }

        private void RestoreMap()
        {
            expanded=true;
            Arrange();
            Show();
            Activate();
        }

        private void Arrange() { LayoutOverlay(false); }

        private void LayoutOverlay(bool preservePosition)
        {
            Rectangle area = started ? Screen.FromControl(this).WorkingArea : Screen.FromPoint(Cursor.Position).WorkingArea;
            int extra=notes.IsOpen?Math.Min(225,Math.Max(130,area.Height-132-preferredSide)):35;
            if(notes.State=="Keys" && notes.KeyCount==0) extra=96;
            int side=Math.Min(preferredSide,Math.Min(area.Width-20,area.Height-132-extra));
            int notesHeight=clickThrough && !notes.IsOpen?0:extra;
            int fullWidth=side+20,fullHeight=side+(clickThrough?85:130)+notesHeight;
            panel.Size=new Size(fullWidth,fullHeight);
            map.SetBounds(10,50,side,side);
            bool hasFloors=floors.Exists(f=>f.MapKey==map.Map.Key);
            floorButton.Visible=hasFloors && !clickThrough;
            team.Visible=questButton.Visible=follow.Visible=!clickThrough;
            collapse.Visible=options.Visible=layers.Visible=!clickThrough;
            inputBadge.Visible=clickThrough;
            inputBadge.Arrange(fullWidth-10,side,mouseShortcut);
            int yButtons=map.Bottom+34;
            bool compact=side<310;
            follow.Location=new Point(fullWidth-46,yButtons);
            team.Text=compact?"":"Отряд";
            team.Width=compact?36:Math.Max(85,(side-48)/3);
            team.Location=new Point(follow.Left-team.Width-6,yButtons);
            floorButton.Width=compact?36:Math.Max(84,(side-48)/3);
            floorButton.Location=new Point(10,yButtons);
            floorButton.Glyph=compact?null:"floors";
            int start=hasFloors ? floorButton.Right+6 : 10;
            questButton.SetBounds(start,yButtons,team.Left-start-6,35);
            questButton.Glyph=questButton.Width<95?null:"quests";
            notes.Arrange(clickThrough?map.Bottom+32:yButtons+40,side,notesHeight,clickThrough);
            int width=side<250?27:34;
            collapse.SetBounds(fullWidth-10-width,8,width,34);
            options.SetBounds(collapse.Left-4-width,8,width,34);
            layers.SetBounds(options.Left-4-width,8,width,34);
            placeButton.Width=(clickThrough?inputBadge.Left:layers.Left)-placeButton.Left-4;
            bool smallTitle=placeButton.Width<145;
            placeButton.Font=smallTitle?Design.Strong:Design.Head;
            placeButton.Text=smallTitle && map.Map.Key=="streets-of-tarkov"?"Улицы":map.Map.Name;
            placeButton.Dropdown=!clickThrough && side>=265;
            hints.SetToolTip(placeButton,map.Map.Name+" · сменить локацию");
            SetFloorLabel(map.Floor);
            UpdateStatus();
            int w = expanded ? fullWidth : 126;
            panel.Visible = expanded;
            reopen.Visible = !expanded;
            reopen.Text = shortcuts.Active[0]==Keys.None ? "Азимут" : "Азимут   "+Shortcuts.Format(shortcuts.Active[0]);
            int collapsedWidth=Math.Max(126,TextRenderer.MeasureText(reopen.Text,Design.Strong).Width+22);
            reopen.Width=collapsedWidth;
            if(!expanded) w=collapsedWidth;
            int height=expanded ? fullHeight : 30;
            int x=positioned ? Math.Max(area.Left,Math.Min(Left,area.Right-w)) : area.Right-w-12;
            int y=positioned ? Math.Max(area.Top,Math.Min(Top,area.Bottom-height)) : area.Top+12;
            if(preservePosition && positioned) Size=new Size(w,height);
            else SetBounds(x,y,w,height);
            Region old=Region;
            if(expanded && map.Style==1)
            {
                using(var outline=new System.Drawing.Drawing2D.GraphicsPath())
                {
                    outline.AddEllipse(map.Bounds);
                    var shape=new Region(outline);
                    shape.Union(new Rectangle(0,0,w,50));
                    shape.Union(new Rectangle(0,map.Bottom,w,fullHeight-map.Bottom));
                    Region=shape;
                }
            }
            else
            {
                using(var outline=Design.Round(new Rectangle(0,0,w,height),expanded?14:7))
                    Region=new Region(outline);
            }
            if(old!=null) old.Dispose();
            positioned=true;
        }

        protected override void WndProc(ref Message m)
        {
            if(m.Msg==0x020A && expanded && !clickThrough)
            {
                int xy=unchecked((int)m.LParam.ToInt64());
                Point at=map.PointToClient(new Point((short)xy,(short)(xy>>16)));
                if(map.ClientRectangle.Contains(at))
                {
                    map.ScrollZoom(at,(short)(m.WParam.ToInt64()>>16));
                    return;
                }
            }
            if (m.Msg == 0x21 && !expanded) { m.Result = (IntPtr)3; return; }
            if(m.Msg==0x312 && m.WParam==(IntPtr)2)
            {
                if(Enabled)
                {
                    if(map.Extracts.Picking)
                    {
                        map.Extracts.Picking=false;
                        map.Invalidate();
                        UpdateMouseMode();
                        UpdateStatus();
                    }
                    else
                    {
                        UpdateMouseMode();
                        if(clickThrough) SetMouseMode(MouseMode.Off);
                        else SetMouseMode(GameIsActive() ? MouseMode.InGame : MouseMode.Always);
                    }
                }
                return;
            }
            if (m.Msg == 0x312 && m.WParam == (IntPtr)1) {
                if(Enabled) { if(Visible) Flip(); else RestoreMap(); }
                return;
            }
            if(m.Msg==0x312 && Enabled)
            {
                switch(m.WParam.ToInt32())
                {
                    case 3: ShowBoard();return;
                    case 4: ShowQuests();return;
                    case 5: map.Follow();return;
                    case 6: plan.Enabled=!plan.Enabled;SaveSettings();return;
                    case 7: map.ShowLoot=!map.ShowLoot;SaveSettings();return;
                }
            }
            base.WndProc(ref m);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            if(board!=null && !board.IsDisposed) board.Close();
            shortcuts.Release();
            updates.Notify=null;
            focusTimer.Dispose();
            tray.Visible=false;
            tray.Dispose();
            trayMenu.Dispose();
            Icon=null;
            compass.Dispose();
            timer.Dispose();
            hints.Dispose(); menu.Dispose(); layerMenu.Dispose(); squad.Dispose();
            feed.Dispose();
            foreach(var floor in floors) floor.Dispose();
            base.OnFormClosed(e);
        }

        [STAThread]
        private static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            System.Net.ServicePointManager.SecurityProtocol|=System.Net.SecurityProtocolType.Tls12;
            bool first=true;
            using(var instance=AppFiles.Installed?new System.Threading.Mutex(false,@"Local\Gavkosmig.Azimut.Installed",out first):null)
            {
                if(!first){MessageBox.Show("Азимут уже работает. Откройте его через значок в трее.","Азимут");return;}
                using(var window=new Navigator())
                {
                    Application.Run(window);
                    window.updates.Finish();
                }
            }
        }
    }
}
