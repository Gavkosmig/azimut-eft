using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace TarkovMinimap
{
    internal sealed class TrailMap : FieldMap
    {
        private readonly CameraMotion camera;
        public TrailMap() {camera=new CameraMotion(this);}
        public int Style;
        public RaidPlan Plan;
        public LootIndex.Item SearchItem;
        public Market Market;
        private readonly Dictionary<Point,List<LootIndex.Item>> favoriteHits=new Dictionary<Point,List<LootIndex.Item>>();
        private readonly List<PointF> lootHits=new List<PointF>();
        public bool Overview;
        public Action<string> Inspect;
        public event Action<PointF> StartPicked;
        private readonly List<KeyValuePair<PointF,string>> numbers=new List<KeyValuePair<PointF,string>>();

        public void Mirror(TrailMap source)
        {
            if(Map!=source.Map) {SelectMap(source.Map); Follow(); Zoom=1; Overview=true; Extracts.Picking=false;}
            Plan=source.Plan;SearchItem=source.SearchItem;Market=source.Market;
            SetFloor(source.Floor);
            LastFix=source.LastFix;
            Partners.Clear(); Partners.AddRange(source.Partners);
            trail.Clear();trail.AddRange(source.trail);
            ShowLoot=source.ShowLoot; ShowQuests=source.ShowQuests;
            Extracts.CopyState(source.Extracts);
            Quests.Active.Clear();Quests.Active.UnionWith(source.Quests.Active);
            Invalidate();
        }
        public event Action ZoomChanged;
        private Bitmap terrain;
        protected override void OnPaintBackground(PaintEventArgs e)
        {
            if(Width<10 || Height<10) return;
            if(terrain==null || terrain.Size!=ClientSize)
            {
                if(terrain!=null) terrain.Dispose();
                terrain=new Bitmap(Width,Height);
                using(var g=Graphics.FromImage(terrain))
                using(var grid=new Pen(Color.FromArgb(31,42,50)))
                using(var line=new Pen(Color.FromArgb(37,50,57),1))
                {
                    g.Clear(Color.FromArgb(21,29,35));
                    g.SmoothingMode=SmoothingMode.AntiAlias;
                    for(int i=0;i<Width;i+=32)
                    {
                        g.DrawLine(grid,i,0,i,Height);
                        g.DrawLine(grid,0,i,Width,i);
                    }
                    for(int i=-14;i<30;i++)
                    {
                        var curve=new List<PointF>();
                        for(int x=-5;x<=Width+6;x+=5)
                        {
                            double t=x*0.025;
                            float y=(float)(i*24+13*Math.Cos(t*.64+i*.37)+9*Math.Sin(t*1.75+i*.3)-x*.33);
                            curve.Add(new PointF(x,y));
                        }
                        g.DrawCurve(line,curve.ToArray());
                    }
                }
            }
            e.Graphics.DrawImageUnscaled(terrain,0,0);
        }
        public FloorPlan Floor { get; private set; }
        private Bitmap floorImage;

        public void SetFloor(FloorPlan floor)
        {
            if(Floor==floor) return;
            Bitmap next=floor==null ? null : floor.LoadImage();
            if(floorImage!=null) floorImage.Dispose();
            floorImage=next;
            Floor=floor;
            Invalidate();
        }

        protected override void DrawInterior(Graphics g, RectangleF artwork)
        {
            if(Floor==null || Extracts.Picking) return;
            var r=Floor.Area;
            using(var shade=new SolidBrush(Color.FromArgb(145,15,16,14)))
                g.FillRectangle(shade,artwork);
            g.DrawImage(floorImage,new RectangleF(artwork.X+artwork.Width*r.X,artwork.Y+artwork.Height*r.Y,
                artwork.Width*r.Width,artwork.Height*r.Height));
        }
        protected override bool CentreScale { get { return Style==1; } }

        protected override RectangleF MapBounds()
        {
            return camera.Sample(TargetBounds(),Map,ClientSize,dragging || Extracts.Picking);
        }

        private RectangleF TargetBounds()
        {
            if(Extracts.Picking)
            {
                double overviewScale=Style==1 ? (Width-16)/Math.Sqrt(Map.Width*Map.Width+Map.Height*Map.Height) :
                    Math.Min((Width-12)/Map.Width,(Height-12)/Map.Height);
                float fitWidth=(float)(Map.Width*overviewScale),fitHeight=(float)(Map.Height*overviewScale);
                return new RectangleF((Width-fitWidth)/2,(Height-fitHeight)/2,fitWidth,fitHeight);
            }
            if(manualCentre.HasValue)
            {
                var c=manualCentre.Value;
                float width=manualWidthRatio*Width*Zoom, height=(float)(width*Map.Height/Map.Width);
                return new RectangleF(Width/2f-c.X*width,Height/2f-c.Y*height,width,height);
            }
            if(Overview)
            {
                float fit=(float)Math.Min((Width-42)/Map.Width,(Height-42)/Map.Height);
                float mw=(float)Map.Width*fit,mh=(float)Map.Height*fit;
                return new RectangleF((Width-mw)/2,(Height-mh)/2,mw,mh);
            }
            var points=new List<PointF>();
            if(LastFix!=null && !Outside) points.Add(Map.Position(LastFix.X,LastFix.Z));
            foreach(var peer in Partners)
            {
                PointF p=Map.Position(peer.Position.X,peer.Position.Z);
                if(p.X>=0 && p.X<=1 && p.Y>=0 && p.Y<=1) points.Add(p);
            }
            if(points.Count==0)
            {
                if(Floor==null) return base.MapBounds();
                var r=Floor.Area;
                double fit=.84*Math.Min(Width/(Map.Width*r.Width),Height/(Map.Height*r.Height))*Zoom;
                float fw=(float)(Map.Width*fit),fh=(float)(Map.Height*fit);
                return new RectangleF(Width/2f-fw*(r.X+r.Width/2),Height/2f-fh*(r.Y+r.Height/2),fw,fh);
            }
            float left=points[0].X,right=left,top=points[0].Y,bottom=top;
            foreach(PointF p in points)
            {
                left=Math.Min(left,p.X); right=Math.Max(right,p.X);
                top=Math.Min(top,p.Y); bottom=Math.Max(bottom,p.Y);
            }
            PointF centre=new PointF((left+right)/2,(top+bottom)/2);
            float scale=(float)Math.Max(Width/Map.Width,Height/Map.Height)*Zoom;
            double dx=(right-left)*Map.Width, dy=(bottom-top)*Map.Height;
            double span=Style==1 ? Math.Sqrt(dx*dx+dy*dy) : Math.Max(dx,dy);
            if(span>0) scale=(float)Math.Min(scale,(Math.Min(Width,Height)-82)/span);
            float w=(float)Map.Width*scale,h=(float)Map.Height*scale;
            return new RectangleF(Width/2f-w*centre.X,Height/2f-h*centre.Y,w,h);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g=e.Graphics;
            var frame=new Rectangle(2,2,Width-5,Height-5);
            var state=g.Save();
            using(var path=new GraphicsPath())
            {
                if(Style==1) path.AddEllipse(frame);
                else using(var outline=Design.Round(frame,10)) path.AddPath(outline,false);
                g.SetClip(path,CombineMode.Intersect);
                base.OnPaint(e);
                g.Restore(state);
                g.SmoothingMode=SmoothingMode.AntiAlias;
                using(var shadow=new Pen(FieldTheme.Ink,3))
                using(var line=new Pen(Style==2 ? FieldTheme.Brass : Design.Line,1.0f))
                {g.DrawPath(shadow,path); g.DrawPath(line,path);}
            }
            if(Style==2)
            {
                using(var accent=new Pen(Design.Amber,2))
                for(int angle=0;angle<360;angle+=90)
                {
                    var corner=g.Save();
                    g.TranslateTransform(Width/2f,Height/2f);
                    g.RotateTransform(angle);
                    g.TranslateTransform(-Width/2f,-Height/2f);
                    g.DrawArc(accent,3,3,18,18,180,90);
                    g.DrawLine(accent,3,12,3,22);
                    g.DrawLine(accent,12,3,22,3);
                    g.Restore(corner);
                }
            }
            if(Style==1)
            {
                for(int i=0;i<60;i++)
                {
                    double angle=i*Math.PI/30;
                    float dx=(float)Math.Cos(angle),dy=(float)Math.Sin(angle);
                    float r=Width/2f-4,inner=r-(i%5==0?8:3);
                    g.DrawLine(i%5==0?Pens.Ivory:Pens.DarkGray,Width/2f+dx*r,Height/2f+dy*r,
                        Width/2f+dx*inner,Height/2f+dy*inner);
                }
            }
        }

        private void DrawGrid(Graphics g, RectangleF bounds)
        {
            float pixels=bounds.Width/(float)Map.Width;
            float metres=10;
            while(metres*pixels<37) metres*=2;
            float step=metres*pixels;
            using(var wash=new SolidBrush(Color.FromArgb(18,36,82,99)))
            using(var grid=new Pen(Color.FromArgb(95,165,215,218)))
            {
                g.FillRectangle(wash,ClientRectangle);
                for(float x=bounds.X%step;x<Width;x+=step) g.DrawLine(grid,x,0,x,Height);
                for(float y=bounds.Y%step;y<Height;y+=step) g.DrawLine(grid,0,y,Width,y);
                if(LastFix==null || Outside) return;
                grid.DashStyle=DashStyle.Dash;
                for(int i=1;i<=2;i++)
                {
                    float radius=step*i;
                    PointF player=ScreenPoint(Map.Position(LastFix.X,LastFix.Z),bounds);
                    g.DrawEllipse(grid,player.X-radius,player.Y-radius,2*radius,2*radius);
                }
            }
        }
        private readonly List<PointF> trail = new List<PointF>();
        private PointF? manualCentre;
        private float manualWidthRatio;
        private int wheelRemainder;
        private Point dragStart;
        private RectangleF dragBounds;
        private bool dragging;
        private readonly LootLayer loot=new LootLayer();
        public List<LootLayer.RoomKey> RoomKeys { get { return loot.KeysFor(Map.Key); } }
        public readonly QuestLayer Quests=new QuestLayer();
        public readonly ExtractLayer Extracts=new ExtractLayer();
        private readonly ToolTip lootTip=new ToolTip { AutoPopDelay=20000 };
        private string hover;
        public bool ShowLoot=true;
        public bool ShowQuests=true;
        private List<PointF> targets;
        private bool targetingKey;
        public void ClearTargets() { targets=null; Invalidate(); }
        public void Follow() { targets=null; manualCentre=null; wheelRemainder=0; Invalidate(); }

        public void FocusQuest(Quest quest)
        {
            var locations=new List<PointF>();
            foreach(var objective in quest.Objectives)
            {
                List<PointF> points;
                if(objective.Points.TryGetValue(Map.Key,out points)) locations.AddRange(points);
            }
            FocusPoints(locations,false);
        }

        public void FocusPoints(List<PointF> locations,bool key,bool search=false)
        {
            if(Extracts.Picking || locations==null || locations.Count==0) return;
            float left=1,top=1,right=0,bottom=0;
            foreach(var world in locations)
            {
                PointF p=Map.Position(world.X,world.Y);
                left=Math.Min(left,p.X); right=Math.Max(right,p.X);
                top=Math.Min(top,p.Y); bottom=Math.Max(bottom,p.Y);
            }
            if(right<left || bottom<top) return;
            targets=search?null:locations;
            targetingKey=key;
            double overview=Math.Min(Width/Map.Width,Height/Map.Height);
            double dx=(right-left)*Map.Width,dy=(bottom-top)*Map.Height;
            double span=Style==1 ? Math.Sqrt(dx*dx+dy*dy) : Math.Max(dx,dy);
            double fit=Math.Min(overview*8,(Math.Min(Width,Height)-48)/Math.Max(1,span));
            Zoom=1;
            while(Zoom<8 && Zoom*2*overview<=fit) Zoom*=2;
            if(ZoomChanged!=null) ZoomChanged();
            manualWidthRatio=(float)(Map.Width*fit/(Width*Zoom));
            manualCentre=new PointF((left+right)/2,(top+bottom)/2);
            ClearHover(); Invalidate();
        }

        public void ScrollZoom(Point cursor,int delta)
        {
            if(Map==null || dragging || !ClientRectangle.Contains(cursor)) return;
            wheelRemainder+=delta;
            int unit=SystemInformation.MouseWheelScrollDelta;
            int steps=wheelRemainder/unit;
            wheelRemainder%=unit;
            if(steps==0) return;
            int next=steps>0 ? Math.Min(16,Zoom*(steps==1?2:4)) :
                Math.Max(1,Zoom/(steps==-1?2:4));
            if(next==Zoom) return;
            RectangleF before=TargetBounds();
            float ratio=(float)next/Zoom;
            float x=(cursor.X-before.Left+(Width/2f-cursor.X)/ratio)/before.Width;
            float y=(cursor.Y-before.Top+(Height/2f-cursor.Y)/ratio)/before.Height;
            manualCentre=new PointF(Math.Max(0,Math.Min(1,x)),Math.Max(0,Math.Min(1,y)));
            manualWidthRatio=before.Width/Width/Zoom;
            Zoom=next;
            if(ZoomChanged!=null) ZoomChanged();
            ClearHover();
            Invalidate();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            ScrollZoom(e.Location,e.Delta);
            var handled=e as HandledMouseEventArgs;
            if(handled!=null) handled.Handled=true;
            base.OnMouseWheel(e);
        }
        public readonly List<Squad.Peer> Partners=new List<Squad.Peer>();
        private static readonly Color[] Colors={Color.SkyBlue,Color.LightGreen,Color.Plum,Color.LightSalmon,Color.Turquoise};

        private void Player(Graphics g, RectangleF bounds, Fix fix, Color color, bool peer)
        {
            if (fix == null) return;
            PointF unit = Map.Position(fix.X,fix.Z);
            if (unit.X<0 || unit.X>1 || unit.Y<0 || unit.Y>1) return;
            PointF p = ScreenPoint(unit,bounds);
            using (var brush=new SolidBrush(color))
            using (var pen=new Pen(color,2))
            {
                if (fix.Heading.HasValue)
                {
                    double h=fix.Heading.Value;
                    PointF ahead=ScreenPoint(Map.Position(fix.X+10*Math.Sin(h),fix.Z+10*Math.Cos(h)),bounds);
                    float angle=(float)(Math.Atan2(ahead.Y-p.Y,ahead.X-p.X)*180/Math.PI);
                    using (var glow=new SolidBrush(Color.FromArgb(95,color)))
                        g.FillPie(glow,p.X-30,p.Y-30,60,60,angle-20,40);
                    g.DrawArc(pen,p.X-30,p.Y-30,60,60,angle-20,40);
                }
                if (peer) {g.FillEllipse(brush,p.X-6,p.Y-6,12,12);g.DrawEllipse(Pens.Black,p.X-6,p.Y-6,12,12);}
            }
        }
        public event Action Changed;
        public int TrailCount { get { return trail.Count; } }
        public void ResetRoute()
        {
            LastFix = null;
            Extracts.Reset();
            trail.Clear();
            Follow(); ClearHover();
            RefreshRoute();
        }

        public void Record(Fix fix)
        {
            LastFix = fix;
            if (!Outside)
            {
                PointF p = Map.Position(fix.X, fix.Z);
                Extracts.SetStart(Map,p,false);
                if (trail.Count == 0 || trail[trail.Count - 1] != p)
                {
                    trail.Add(p);
                    if (trail.Count > 64) trail.RemoveAt(0);
                }
            }
            RefreshRoute();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if(e.Button==MouseButtons.Right) { Extracts.Picking=false; Overview=false; Follow(); ClearHover(); RefreshRoute(); return; }
            if(e.Button!=MouseButtons.Left || Map==null) return;
            if(Extracts.Picking)
            {
                RectangleF b=MapBounds();
                if(b.Contains(e.Location))
                {
                    var point=new PointF((e.X-b.Left)/b.Width,(e.Y-b.Top)/b.Height);
                    Extracts.SetStart(Map,point,true);
                    if(StartPicked!=null) StartPicked(point);
                    RefreshRoute();
                }
                return;
            }
            dragStart=e.Location;
            dragBounds=MapBounds();
            dragging=true;
            Capture=true;
            ClearHover();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if(Map==null) return;
            if(dragging && Capture)
            {
                int dx=e.X-dragStart.X,dy=e.Y-dragStart.Y;
                if(dx==0 && dy==0 && !manualCentre.HasValue) return;
                manualWidthRatio=dragBounds.Width/Width/Zoom;
                float x=(Width/2f-dragBounds.Left-dx)/dragBounds.Width;
                float y=(Height/2f-dragBounds.Top-dy)/dragBounds.Height;
                manualCentre=new PointF(Math.Max(0,Math.Min(1,x)),Math.Max(0,Math.Min(1,y)));
                Invalidate();
                return;
            }
            string text=Extracts.Hit(e.Location);
            if(SearchItem!=null && !Extracts.Picking && lootHits.Exists(p=>Math.Abs(e.X-p.X)<=9 && Math.Abs(e.Y-p.Y)<=9))
                text=SearchItem.Name+" · "+SearchItem.PriceLine;
            if(Market!=null && Market.ShowStars && !Extracts.Picking)
            {
                var cell=new Point(e.X/16,e.Y/16);
                List<LootIndex.Item> found;
                if(favoriteHits.TryGetValue(cell,out found))
                foreach(var item in found)
                    if(item!=SearchItem) text=(text==null?"":text+"\n")+"★ "+item.Name+" · "+item.PriceLine;
            }
            string questText=ShowQuests?Quests.Hit(e.Location):null;
            if(questText!=null) text=text==null ? questText : questText+"\n"+text;
            string lootText=ShowLoot ? loot.Hit(e.Location) : null;
            if(lootText!=null) text=text==null ? lootText : text+"\n"+lootText;
            foreach(var number in numbers)
                if(Math.Abs(number.Key.X-e.X)<12 && Math.Abs(number.Key.Y-e.Y)<12)
                    text=number.Value+(text==null?"":"\n"+text);
            if(text==hover) return;
            ClearHover();
            hover=text;
            if(Inspect!=null) Inspect(text);
            else if(text!=null) lootTip.Show(text,this,e.X+12,e.Y+14,20000);
        }

        public void ReleaseMouse()
        {
            Capture=false;
            dragging=false;
            wheelRemainder=0;
            ClearHover();
        }

        private void ClearHover() { hover=null; lootTip.Hide(this); if(Inspect!=null) Inspect(null); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); ClearHover(); }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if(e.Button==MouseButtons.Left) { dragging=false; Capture=false; }
        }
        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if(!Capture) dragging=false;
        }
        protected override void Dispose(bool disposing)
        {
            if(disposing) {camera.Dispose();if(terrain!=null) terrain.Dispose(); lootTip.Dispose(); if(floorImage!=null) floorImage.Dispose();}
            base.Dispose(disposing);
        }
        private void RefreshRoute()
        {
            Invalidate();
            if (Changed != null) Changed();
        }

        private static PointF ScreenPoint(PointF p, RectangleF bounds)
        {
            return new PointF(bounds.Left + bounds.Width * p.X, bounds.Top + bounds.Height * p.Y);
        }

        protected override void DrawMapDetails(Graphics g, RectangleF bounds)
        {
            if(Style==2) DrawGrid(g,bounds);
            if(ShowLoot) loot.Draw(g,Map,bounds,ClientRectangle,Style==1,targetingKey?targets:null,Plan);
            Extracts.Draw(g,Map,bounds,ClientRectangle);
            using (var shadow=new Pen(Color.FromArgb(145,FieldTheme.Ink),4))
            using (var pen = new Pen(FieldTheme.Trail, 2))
            using (var dots = new SolidBrush(pen.Color))
            {
                PointF previous = PointF.Empty;
                for (int i = 0; i < trail.Count; i++)
                {
                    PointF p = ScreenPoint(trail[i], bounds);
                    if (i > 0)
                    {
                        g.DrawLine(shadow,previous,p);
                        g.DrawLine(pen,previous,p);
                    }
                    g.FillEllipse(dots,p.X-2.5f,p.Y-2.5f,5,5);
                    previous = p;
                }
            }
            if(ShowQuests) Quests.Draw(g,Map,bounds,ClientRectangle,Style==1,Extracts.Picking);
            DrawPlan(g,bounds);
            DrawFavorites(g,bounds);
            DrawSearch(g,bounds);
            if(targets!=null && !Extracts.Picking && (targetingKey?ShowLoot:ShowQuests))
            {
                using(var outline=new Pen(FieldTheme.Ink,4))
                using(var ring=new Pen(targetingKey?Design.Amber:Design.Mist,2))
                foreach(var world in targets)
                {
                    PointF p=ScreenPoint(Map.Position(world.X,world.Y),bounds);
                    g.DrawEllipse(outline,p.X-13,p.Y-13,26,26);
                    g.DrawEllipse(ring,p.X-13,p.Y-13,26,26);
                }
            }
            Player(g,bounds,LastFix,Design.Amber,false);
            foreach(var peer in Partners)
            {
                Fix fix=peer.Position;
                PointF point=Map.Position(fix.X,fix.Z);
                if(point.X<0 || point.X>1 || point.Y<0 || point.Y>1) continue;
                Player(g,bounds,fix,Colors[(peer.Number-1)%Colors.Length],true);
                PointF p=ScreenPoint(point,bounds);
                string number=peer.Number.ToString();
                SizeF size=g.MeasureString(number,Font);
                g.FillRectangle(Brushes.Black,p.X+6,p.Y-13,size.Width,size.Height);
                g.DrawString(number,Font,Brushes.WhiteSmoke,p.X+6,p.Y-13);
            }
        }

        private void DrawFavorites(Graphics g,RectangleF bounds)
        {
            favoriteHits.Clear();
            if(Market==null || !Market.ShowStars || Extracts.Picking || Market.Pins.Count==0) return;
            using(var border=new Pen(FieldTheme.Ink,3))
            using(var gold=new SolidBrush(Design.Amber))
            foreach(var item in Market.Pins)
            {
                List<Fix> spots;
                if(!item.Spots.TryGetValue(Map.Key,out spots)) continue;
                foreach(var spot in spots)
                {
                    var point=Point.Round(ScreenPoint(Map.Position(spot.X,spot.Z),bounds));
                    if(!ClientRectangle.Contains(point)) continue;
                    var cell=new Point(point.X/16,point.Y/16);
                    List<LootIndex.Item> group;
                    if(!favoriteHits.TryGetValue(cell,out group))
                    {
                        group=new List<LootIndex.Item>();
                        favoriteHits.Add(cell,group);
                        var star=Design.Star(point.X,point.Y,7);
                        g.DrawPolygon(border,star);g.FillPolygon(gold,star);
                    }
                    if(!group.Contains(item)) group.Add(item);
                }
            }
        }

        private void DrawSearch(Graphics g,RectangleF bounds)
        {
            lootHits.Clear();
            List<Fix> spots;
            if(SearchItem==null || Extracts.Picking || !SearchItem.Spots.TryGetValue(Map.Key,out spots)) return;
            using(var border=new Pen(FieldTheme.Ink,4))
            using(var edge=new Pen(Color.FromArgb(230,177,255),2))
            using(var dots=new SolidBrush(Color.FromArgb(208,122,255)))
            foreach(var spot in spots)
            {
                var p=ScreenPoint(Map.Position(spot.X,spot.Z),bounds);
                if(!ClientRectangle.Contains(Point.Round(p))) continue;
                if(lootHits.Exists(h=>Math.Abs(p.X-h.X)<9 && Math.Abs(p.Y-h.Y)<9)) continue;
                lootHits.Add(p);
                g.DrawEllipse(border,p.X-7,p.Y-7,14,14);
                g.DrawEllipse(edge,p.X-7,p.Y-7,14,14);
                g.FillEllipse(dots,p.X-3,p.Y-3,6,6);
            }
        }

        private void DrawPlan(Graphics g,RectangleF bounds)
        {
            numbers.Clear();
            if(Plan==null || !Plan.Enabled || !Plan.Origin.HasValue || Extracts.Picking) return;
            PointF world=Plan.Origin.Value;
            PointF previous=ScreenPoint(Map.Position(world.X,world.Y),bounds);
            using(var shadow=new Pen(Color.FromArgb(155,FieldTheme.Ink),4))
            using(var route=new Pen(Design.Amber,2){DashPattern=new float[]{4,3}})
            using(var edge=new Pen(FieldTheme.Ink,2))
            {
                if((LastFix==null || Outside) && Plan.Stops.Count>0)
                {
                    g.FillEllipse(Brushes.WhiteSmoke,previous.X-6,previous.Y-6,12,12);
                    g.DrawEllipse(edge,previous.X-6,previous.Y-6,12,12);
                }
                for(int i=0;i<Plan.Stops.Count;i++)
                {
                    var stop=Plan.Stops[i];
                    PointF p=ScreenPoint(Map.Position(stop.At.X,stop.At.Y),bounds);
                    g.DrawLine(shadow,previous,p);g.DrawLine(route,previous,p);
                    previous=p;
                    if(!ClientRectangle.Contains(Point.Round(p))) continue;
                    float x=p.X+14,y=p.Y-14;
                    if(x>Width-13) x=p.X-14;
                    if(y<12) y=p.Y+14;
                    for(int j=0;j<5 && numbers.Exists(n=>Math.Abs(n.Key.X-x)<22 && Math.Abs(n.Key.Y-y)<21);j++)
                        y+=p.Y>Height/2?-22:22;
                    string index=(i+1).ToString();
                    var r=new Rectangle((int)x-11,(int)y-11,22,22);
                    using(var fill=new SolidBrush(stop.Exit?Design.Mist:Design.Amber))
                    {
                        g.DrawLine(edge,p.X,p.Y,x,y);
                        g.FillEllipse(fill,r); g.DrawEllipse(edge,r);
                        TextRenderer.DrawText(g,index,Design.Small,r,FieldTheme.Ink,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPadding);
                    }
                    numbers.Add(new KeyValuePair<PointF,string>(new PointF(x,y),index+" · "+stop.Title+"\n"+stop.Detail));
                }
            }
        }
    }
}
