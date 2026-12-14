using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;

namespace TarkovMinimap
{
    internal sealed class ExtractLayer
    {
        internal sealed class Entry
        {
            internal string Map,Side,Name,Condition;
            internal string[] Groups;
            internal double X,Z;
        }
        private readonly List<Entry> starts=new List<Entry>(), exits=new List<Entry>();
        private readonly List<KeyValuePair<PointF,string>> drawn=new List<KeyValuePair<PointF,string>>();
        public int Mode; // 0 PMC, 1 scav reference, 2 hidden
        public string Group { get; private set; }
        public bool Sampled { get; private set; }
        public bool Picking;
        public bool ShowStarts=true;
        private Entry ownStart;
        public PointF? Start {get{return ownStart==null?(PointF?)null:new PointF((float)ownStart.X,(float)ownStart.Z);}}

        public void CopyState(ExtractLayer other)
        {
            Sampled=other.Sampled; Group=other.Group; Mode=other.Mode; ShowStarts=other.ShowStarts;
            ownStart=other.ownStart==null?null:starts.Find(s=>s.Map==other.ownStart.Map && s.X==other.ownStart.X && s.Z==other.ownStart.Z);
        }

        public IEnumerable<Entry> Available(MapData map)
        {
            foreach(var e in exits)
            {
                if(Mode==2 || e.Map!=map.Key) continue;
                if(Mode==0 && (e.Side=="scav" || Group==null || Array.IndexOf(e.Groups,Group)<0)) continue;
                if(Mode==1 && e.Side=="pmc") continue;
                PointF p=map.Position(e.X,e.Z);
                if(p.X>=0 && p.X<=1 && p.Y>=0 && p.Y<=1) yield return e;
            }
        }

        private sealed class StartMark
        {
            internal PointF Pixel;
            internal int Count;
            internal bool Own;
        }

        public ExtractLayer()
        {
            using(var reader=new StreamReader(MapData.Resource("exits.txt")))
            {
                string line;
                while((line=reader.ReadLine())!=null)
                {
                    var f=line.Split('|');
                    var e=new Entry {Map=f[1],X=double.Parse(f[2],CultureInfo.InvariantCulture),
                        Z=double.Parse(f[3],CultureInfo.InvariantCulture)};
                    if(f[0]=="S"){e.Name=f[4]; starts.Add(e);}
                    else {e.Side=f[4];e.Groups=f[5].Split(',');e.Name=f[6];e.Condition=f[7];exits.Add(e);}
                }
            }
        }

        public void Reset() { Sampled=false;Group=null;ownStart=null;Picking=false;drawn.Clear(); }

        public void SetStart(MapData map,PointF location,bool manual)
        {
            if(Sampled && !manual) return;
            Sampled=true;
            double best=manual ? double.MaxValue : 50*50;
            Group=null;
            ownStart=null;
            foreach(var s in starts)
            {
                if(s.Map!=map.Key) continue;
                PointF p=map.Position(s.X,s.Z);
                double dx=(p.X-location.X)*map.Width,dz=(p.Y-location.Y)*map.Height;
                double d=dx*dx+dz*dz;
                if(d<=best){best=d;Group=s.Name;ownStart=s;}
            }
            Picking=false;
        }

        public void Draw(Graphics g,MapData map,RectangleF bounds,Rectangle view)
        {
            drawn.Clear();
            if(ShowStarts || Picking) DrawStarts(g,map,bounds,view);
            if(Mode==2) return;
            using(var pole=new Pen(Color.WhiteSmoke,2))
            using(var flag=new SolidBrush(Color.FromArgb(77,212,157)))
            foreach(var e in Available(map))
            {
                PointF uv=map.Position(e.X,e.Z);
                var p=new PointF(bounds.Left+uv.X*bounds.Width,bounds.Top+uv.Y*bounds.Height);
                if(!view.Contains(Point.Round(p))) continue;
                float x=p.X,y=p.Y;
                g.FillRectangle(Brushes.Black,x-5,y-8,14,16);
                g.DrawLine(pole,x-2,y-6,x-2,y+6);
                g.FillPolygon(flag,new PointF[]{new PointF(x-1,y-6),new PointF(x+7,y-4),new PointF(x-1,y)});
                string note=Mode==0 ? "Возможный выход ЧВК" : "Возможный выход Дикого";
                drawn.Add(new KeyValuePair<PointF,string>(p,note+" · "+e.Name+
                    (e.Condition.Length==0 ? "" : "\n"+e.Condition)));
            }
        }

        private void DrawStarts(Graphics g,MapData map,RectangleF bounds,Rectangle view)
        {
            var marks=new List<StartMark>();
            foreach(var start in starts)
            {
                if(start.Map!=map.Key) continue;
                PointF uv=map.Position(start.X,start.Z);
                var pixel=new PointF(bounds.Left+uv.X*bounds.Width,bounds.Top+uv.Y*bounds.Height);
                if(!view.Contains(Point.Round(pixel))) continue;
                StartMark mark=null;
                foreach(var candidate in marks)
                {
                    float dx=pixel.X-candidate.Pixel.X,dy=pixel.Y-candidate.Pixel.Y;
                    if(dx*dx+dy*dy<=144){mark=candidate;break;}
                }
                if(mark==null){mark=new StartMark {Pixel=pixel};marks.Add(mark);}
                mark.Count++;
                if(start==ownStart && Mode!=1){mark.Own=true;mark.Pixel=pixel;}
            }
            using(var copper=new Pen(Color.FromArgb(240,135,109),1.5f))
            using(var sand=new Pen(Color.Gold,2))
            foreach(var m in marks)
            {
                float x=m.Pixel.X,y=m.Pixel.Y;
                float size=Picking || bounds.Width/map.Width>=.9 ? 5 : 3.5f;
                PointF[] triangle={new PointF(x,y-size),new PointF(x+size,y+size-1),new PointF(x-size,y+size-1)};
                g.FillPolygon(Brushes.Black,triangle);
                g.DrawPolygon(m.Own?sand:copper,triangle);
                string label=m.Own?"Твой предполагаемый старт ЧВК":"Возможный старт ЧВК";
                if(m.Count>1) label+=" · точек рядом: "+m.Count;
                drawn.Add(new KeyValuePair<PointF,string>(m.Pixel,label));
            }
        }

        public string Hit(Point p)
        {
            var names=new List<string>();
            foreach(var marker in drawn)
                if(Math.Abs(marker.Key.X-p.X)<=9 && Math.Abs(marker.Key.Y-p.Y)<=9) names.Add(marker.Value);
            return names.Count==0 ? null : String.Join("\n",names);
        }
    }
}
