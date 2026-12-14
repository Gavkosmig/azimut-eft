using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;

namespace TarkovMinimap
{
    internal sealed class LootLayer
    {
        private sealed class Place
        {
            internal double X,Z;
            internal bool Locked;
            internal string Room,Key,Description;
        }

        internal sealed class RoomKey
        {
            public string Room,Name;
            public readonly List<PointF> Doors=new List<PointF>();
        }

        private sealed class Marker
        {
            internal PointF Pixel;
            internal bool Locked;
            internal readonly List<string> Lines=new List<string>();
        }

        private readonly Dictionary<string,List<Place>> maps=new Dictionary<string,List<Place>>();
        private readonly List<Marker> markers=new List<Marker>();

        public LootLayer()
        {
            using(var reader=new StreamReader(MapData.Resource("loot.txt")))
            {
                string line;
                while((line=reader.ReadLine())!=null)
                {
                    string[] f=line.Split('|');
                    // The Streets snapshot repeats a Lighthouse safe key for unrelated doors.
                    if(f[0]=="streets-of-tarkov" && f[5]=="Ключ от второго сейфа в коттедже USEC") continue;
                    List<Place> places;
                    if(!maps.TryGetValue(f[0],out places)) maps.Add(f[0],places=new List<Place>());
                    places.Add(new Place {X=double.Parse(f[1],CultureInfo.InvariantCulture),
                        Z=double.Parse(f[2],CultureInfo.InvariantCulture),Locked=f[3]=="lock",
                        Room=f[4],Key=f[5],Description=f[4]+" — "+f[5]});
                }
            }
            foreach(var door in RaidPlan.Doors)
            {
                List<Place> places;
                if(!maps.TryGetValue(door[1],out places)) maps.Add(door[1],places=new List<Place>());
                double x=double.Parse(door[2],CultureInfo.InvariantCulture),z=double.Parse(door[3],CultureInfo.InvariantCulture);
                if(places.Exists(p=>p.Locked && p.X==x && p.Z==z && (p.Key==door[4] || p.Key.Contains("Kiba Arms")))) continue;
                places.Add(new Place {X=x,Z=z,Locked=true,Room="Запертое помещение",Key=door[4],Description=door[4]});
            }
        }

        public List<RoomKey> KeysFor(string location)
        {
            var result=new List<RoomKey>();
            List<Place> places;
            if(!maps.TryGetValue(location,out places)) return result;
            foreach(var place in places)
            {
                if(!place.Locked) continue;
                var key=result.Find(k=>k.Name==place.Key);
                if(key==null)
                {
                    key=new RoomKey {Room=place.Room,Name=place.Key};
                    if(key.Name.Contains("(Меченый)")) result.Insert(0,key);
                    else result.Add(key);
                }
                key.Doors.Add(new PointF((float)place.X,(float)place.Z));
            }
            return result;
        }

        private Marker Nearest(PointF p,float radius)
        {
            Marker result=null;
            float limit=radius*radius;
            foreach(var marker in markers)
            {
                float dx=p.X-marker.Pixel.X,dy=p.Y-marker.Pixel.Y,d=dx*dx+dy*dy;
                if(d<=limit) { result=marker; limit=d; }
            }
            return result;
        }

        public string Hit(Point point)
        {
            Marker marker=Nearest(point,9);
            return marker==null ? null : String.Join(Environment.NewLine,marker.Lines);
        }

        public void Draw(Graphics g,MapData map,RectangleF bounds,Rectangle view,bool round,List<PointF> selected,RaidPlan plan)
        {
            markers.Clear();
            List<Place> places;
            if(!maps.TryGetValue(map.Key,out places)) return;
            foreach(var place in places)
            {
                PointF uv=map.Position(place.X,place.Z);
                PointF p=new PointF(bounds.X+uv.X*bounds.Width,bounds.Y+uv.Y*bounds.Height);
                if(!view.Contains(Point.Round(p))) continue;
                float dx=p.X-view.Width/2f,dy=p.Y-view.Height/2f,r=view.Width/2f-5;
                if(round && dx*dx+dy*dy>r*r) continue;
                var marker=Nearest(p,12);
                if(marker==null) { marker=new Marker {Pixel=p}; markers.Add(marker); }
                else if(selected!=null && selected.Contains(new PointF((float)place.X,(float)place.Z)))
                    marker.Pixel=p;
                marker.Locked|=place.Locked;
                string description=place.Description;
                if(place.Locked && plan!=null) description+=plan.Describe(place.Key);
                if(!marker.Lines.Contains(description)) marker.Lines.Add(description);
            }
            bool overview=bounds.Width/map.Width<0.9;
            using(var key=new Pen(Design.Amber,1.6f))
            using(var cache=new Pen(Design.Mist,1.4f))
            using(var dot=new SolidBrush(Design.Mist))
            using(var backing=new SolidBrush(Color.FromArgb(220,FieldTheme.Ink)))
            foreach(var marker in markers)
            {
                float x=marker.Pixel.X,y=marker.Pixel.Y;
                if(overview)
                {
                    g.FillEllipse(backing,x-4,y-4,8,8);
                    if(marker.Locked) g.DrawRectangle(key,x-2,y-2,4,4);
                    else g.FillEllipse(dot,x-2,y-2,4,4);
                    continue;
                }
                g.FillEllipse(backing,x-7,y-7,14,14);
                if(marker.Locked)
                {
                    g.DrawArc(key,x-2,y-4,4,5,180,180);
                    g.DrawRectangle(key,x-3,y-1,6,4);
                }
                else
                {
                    g.DrawRectangle(cache,x-4,y-2,8,5);
                    g.DrawLine(cache,x-3,y,x+3,y);
                }
            }
        }
    }
}
