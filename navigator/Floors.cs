using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;

namespace TarkovMinimap
{
    internal sealed class FloorPlan : IDisposable
    {
        private sealed class Zone
        {
            public string MapKey, Layer;
            public double MinY, MaxY, MinX, MaxX, MinZ, MaxZ;
            public bool HasBounds;
        }

        private static readonly List<Zone> Zones = LoadZones();
        public string MapKey,Layer,Name;
        public RectangleF Area;
        private Size canvas;
        private Bitmap footprint;

        public static List<FloorPlan> Load()
        {
            var result=new List<FloorPlan>();
            var names=new Dictionary<string,string> {
                {"First_Floor","1-й этаж"},{"Second_Floor","2-й этаж"},{"Third_Floor","3-й этаж"},
                {"Fourth_Floor","4-й этаж"},{"Fifth_Floor","5-й этаж"},{"Underground_Level","Подземный уровень"},
                {"Basement","Тоннели"},{"Bunkers","Бункеры"}
            };
            using(var reader=new StreamReader(MapData.Resource("floors.txt")))
            {
                string line;
                while((line=reader.ReadLine())!=null)
                {
                    var f=line.Split('|');
                    int w=int.Parse(f[2]),h=int.Parse(f[3]);
                    string name=names[f[1]];
                    if(f[0]=="interchange") name=f[1]=="First_Floor" ? "ТЦ · нижний торговый этаж" : "ТЦ · верхний торговый этаж";
                    result.Add(new FloorPlan {MapKey=f[0], Layer=f[1],Name=name,
                        canvas=new Size(w,h),
                        Area=new RectangleF(int.Parse(f[4])/(float)w,int.Parse(f[5])/(float)h,
                            int.Parse(f[6])/(float)w,int.Parse(f[7])/(float)h)});
                }
            }
            string[] order={"Basement","Bunkers","Underground_Level","First_Floor","Second_Floor",
                "Third_Floor","Fourth_Floor","Fifth_Floor"};
            result.Sort((a,b)=>Array.IndexOf(order,a.Layer).CompareTo(Array.IndexOf(order,b.Layer)));
            return result;
        }

        public static FloorPlan Detect(List<FloorPlan> floors, MapData map, Fix fix)
        {
            if (map == null || fix == null) return null;
            PointF uv = map.Position(fix.X, fix.Z);
            if (uv.X < 0 || uv.Y < 0 || uv.X > 1 || uv.Y > 1) return null;
            foreach (Zone z in Zones)
            {
                if (z.MapKey != map.Key) continue;
                if (fix.Y < z.MinY || fix.Y >= z.MaxY) continue;
                if (z.HasBounds && (fix.X < z.MinX || fix.X > z.MaxX || fix.Z < z.MinZ || fix.Z > z.MaxZ)) continue;
                FloorPlan floor = floors.Find(f => f.MapKey == z.MapKey && f.Layer == z.Layer);
                if (floor != null && floor.Covers(map,uv)) return floor;
            }
            return null;
        }

        private bool Covers(MapData map,PointF position)
        {
            // The renderer centres the artwork within the world bounds at its original aspect ratio.
            double scale=Math.Min(map.Width/canvas.Width,map.Height/canvas.Height);
            var uv=new PointF((float)(0.5+(position.X-0.5)*map.Width/(scale*canvas.Width)),
                (float)(0.5+(position.Y-0.5)*map.Height/(scale*canvas.Height)));
            if (!Area.Contains(uv)) return false;
            if (footprint==null)
            {
                using (var stream=MapData.Resource(MapKey+"~"+Layer+".png"))
                using (var source=new Bitmap(stream))
                {
                    footprint=new Bitmap((source.Width+3)/4,(source.Height+3)/4);
                    using (Graphics g=Graphics.FromImage(footprint))
                    {
                        g.InterpolationMode=InterpolationMode.HighQualityBilinear;
                        g.PixelOffsetMode=PixelOffsetMode.Half;
                        g.DrawImage(source,new Rectangle(0,0,footprint.Width,footprint.Height),
                            0,0,source.Width,source.Height,GraphicsUnit.Pixel);
                    }
                }
            }
            int x=Math.Min(footprint.Width-1,(int)((uv.X-Area.Left)*footprint.Width/Area.Width));
            int y=Math.Min(footprint.Height-1,(int)((uv.Y-Area.Top)*footprint.Height/Area.Height));
            return footprint.GetPixel(x,y).A>=16;
        }

        public void Dispose()
        {
            if (footprint!=null) { footprint.Dispose(); footprint=null; }
        }

        private static List<Zone> LoadZones()
        {
            var result = new List<Zone>();
            using (Stream stream = MapData.Resource("zones.txt"))
            {
                if (stream == null) return result;
                using (var reader = new StreamReader(stream))
                {
                    string line;
                    while ((line = reader.ReadLine()) != null)
                    {
                        if (line.Length == 0 || line[0] == '#') continue;
                        string[] f = line.Split('|');
                        var zone = new Zone {
                            MapKey = f[0], Layer = f[1],
                            MinY = Number(f[2]), MaxY = Number(f[3])
                        };
                        if (f.Length >= 8)
                        {
                            zone.HasBounds = true;
                            double x1 = Number(f[4]), x2 = Number(f[5]);
                            double z1 = Number(f[6]), z2 = Number(f[7]);
                            zone.MinX = Math.Min(x1, x2); zone.MaxX = Math.Max(x1, x2);
                            zone.MinZ = Math.Min(z1, z2); zone.MaxZ = Math.Max(z1, z2);
                        }
                        result.Add(zone);
                    }
                }
            }
            return result;
        }

        private static double Number(string s) { return double.Parse(s, CultureInfo.InvariantCulture); }

        public Bitmap LoadImage()
        {
            using(var stream=MapData.Resource(MapKey+"~"+Layer+".png"))
            using(var source=new Bitmap(stream)) return new Bitmap(source);
        }
    }
}
