using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace TarkovMinimap
{
    internal sealed class RaidPlan
    {
        internal sealed class Stop
        {
            public string Title,Detail,Mark,Equipment;
            public readonly List<Supply> Required=new List<Supply>();
            public bool Packed;
            public List<PointF> Choices;
            public PointF At;
            public bool Exit,Room;
            public double Leg;
        }
        internal sealed class Supply
        {
            public string Name,Kind,Id;
            public int Qty;
            public readonly List<string> Sources=new List<string>();
            public string Action
            {
                get
                {
                    switch(Kind)
                    {
                        case "gear": return "Надеть для устранений";
                        case "plant": return "Заложить";
                        case "marker": return "Установить маркер";
                        case "key": return "Ключ";
                        default: return "Взять с собой";
                    }
                }
            }
        }
        internal static readonly List<string[]> Doors=new List<string[]>();
        private static readonly List<string[]> requirements=new List<string[]>();
        private static readonly Dictionary<string,string> nearby=new Dictionary<string,string>();
        static RaidPlan()
        {
            using(var reader=new StreamReader(MapData.Resource("briefing.txt")))
            {
                string line;
                while((line=reader.ReadLine())!=null)
                {
                    string[] f=line.Split('|');
                    if(f[0]=="D") Doors.Add(f);
                    else if(f[0]=="P") requirements.Add(f);
                    else if(f[0]=="L")
                    {
                        var id=f[1]+"|"+f[2]+"|"+f[3];
                        string data=(f[4]==""?"":"Рядом: "+f[4])+(f[5]==""?"":"\nВозможный лут: "+f[5]);
                        nearby[id]=data.Trim();
                    }
                }
            }
        }

        private readonly TrailMap map;
        private readonly RaidNotes notes;
        private readonly HashSet<string> selected=new HashSet<string>(),visited=new HashSet<string>();
        private readonly Dictionary<string,string> details=new Dictionary<string,string>();
        public readonly List<Stop> Stops=new List<Stop>();
        public readonly List<Stop> Pending=new List<Stop>();
        public readonly List<Supply> Supplies=new List<Supply>();
        public readonly List<Stop> Unplaced=new List<Stop>();
        public readonly List<ExtractLayer.Entry> Exits=new List<ExtractLayer.Entry>();
        public string ChosenExit;
        public string Warning;
        public bool Enabled=true;
        public PointF? Origin;
        public double Length;
        private string location;
        public RaidPlan(TrailMap source,RaidNotes marks){map=source; notes=marks;}
        public string Selection {get{return String.Join("\t",selected);}}
        public void Restore(string value)
        {
            selected.Clear();
            selected.UnionWith(value.Split(new[]{'\t'},StringSplitOptions.RemoveEmptyEntries));
        }
        public void Reset(){visited.Clear();ChosenExit=null;}
        private string RoomId(string name){return map.Map.Key+"|"+name;}
        public bool Includes(string name){return selected.Contains(RoomId(name));}
        public void ToggleRoom(string name)
        {
            if(!selected.Remove(RoomId(name))) selected.Add(RoomId(name));
            visited.Remove(RoomId(name));
        }
        public void Complete(Stop stop)
        {
            if(stop.Room) visited.Add(RoomId(stop.Mark));
            else if(stop.Mark!=null) notes.Toggle(stop.Mark);
        }
        public string Describe(string key)
        {
            string value;
            return details.TryGetValue(key,out value)?value:"";
        }
        public static double Distance(PointF a,PointF b)
        {
            double x=a.X-b.X,y=a.Y-b.Y;
            return Math.Sqrt(x*x+y*y);
        }
        private static string Code(string text){return Convert.ToBase64String(Encoding.UTF8.GetBytes(text));}
        private Supply AddSupply(string kind,string name,int qty,string source)
        {
            var entry=Supplies.Find(s=>s.Name==name && s.Kind==kind);
            if(entry==null){entry=new Supply {Name=name,Kind=kind};Supplies.Add(entry);}
            entry.Qty=kind=="gear" || kind=="key"?1:entry.Qty+qty;
            if(!entry.Sources.Contains(source)) entry.Sources.Add(source);
            entry.Id=kind=="key"?"k:"+location+":"+name:"p:"+location+":"+Code(
                (kind=="gear"?"gear|":"")+name+"|"+entry.Qty+"|"+String.Join("/",entry.Sources));
            return entry;
        }

        public void Build()
        {
            if(map.Map==null) return;
            if(location!=map.Map.Key){Reset();location=map.Map.Key;}
            Origin=map.LastFix!=null && !map.Outside ? new PointF((float)map.LastFix.X,(float)map.LastFix.Z):map.Extracts.Start;
            Stops.Clear();Pending.Clear();Supplies.Clear();Unplaced.Clear();Exits.Clear();details.Clear();
            Length=0;Warning="";
            var pool=new List<Stop>();
            var exitGoals=new List<Stop>();
            var active=map.Quests.Active;
            var local=new HashSet<string>();
            var stopsByObjective=new Dictionary<string,Stop>();
            var anywhere=new HashSet<string>(requirements.Where(r=>r[3]=="*" && active.Contains(r[1])).Select(r=>r[1]+":"+r[2]));
            foreach(var q in map.Quests.Catalog)
            {
                if(!active.Contains(q.Id)) continue;
                for(int i=0;i<q.Objectives.Count;i++)
                {
                    var o=q.Objectives[i];
                    string id=q.Id+":"+i;
                    if(notes.Checked(id)) continue;
                    List<PointF> points;
                    o.Points.TryGetValue(location,out points);
                    if(points==null && Array.IndexOf(o.Maps,location)<0 && !anywhere.Contains(id)) continue;
                    if(o.Kind!="exit") local.Add(q.Id);
                    var stop=new Stop {Title=q.Name,Detail=o.Text,Choices=points,Mark=id};
                    stopsByObjective.Add(id,stop);
                    if(points==null || points.Count==0){Unplaced.Add(stop);continue;}
                    if(o.Kind=="exit") exitGoals.Add(stop); else pool.Add(stop);
                }
            }
            var needed=new Dictionary<string,List<string>>();
            foreach(var row in requirements)
            {
                if(row[3]!=location && row[3]!="*") continue;
                var quest=map.Quests.Catalog.Find(q=>q.Id==row[1]);
                if(quest==null) continue;
                if(row[4]=="key")
                {
                    if(!needed.ContainsKey(row[6])) needed[row[6]]=new List<string>();
                    needed[row[6]].Add(quest.Name);
                }
                if(!active.Contains(row[1])) continue;
                if(row[2]=="-1" ? !local.Contains(row[1]) : notes.Checked(row[1]+":"+row[2])) continue;
                var supply=AddSupply(row[4],row[6],Int32.Parse(row[5]),quest.Name);
                Stop stop;
                if(stopsByObjective.TryGetValue(row[1]+":"+row[2],out stop))
                {
                    stop.Required.Add(supply);
                    string label=supply.Action+"  ·  "+(row[5]=="1"?"":row[5]+"× ")+supply.Name;
                    stop.Equipment=stop.Equipment==null?label:stop.Equipment+"\n"+label;
                }
            }
            // The final checklist ID includes the combined quantity across objectives.
            foreach(var stop in stopsByObjective.Values)
                stop.Packed=stop.Required.Count>0 && stop.Required.All(item=>notes.Checked(item.Id));
            foreach(var key in map.RoomKeys)
            {
                var names=new List<string>();
                var info=new List<string>();
                foreach(var pair in needed)
                    if(pair.Key==key.Name || (pair.Key.Contains("Kiba Arms") && key.Name.Contains("Kiba Arms"))) names.AddRange(pair.Value);
                if(names.Count>0) info.Add("Задания · "+String.Join(", ",names.Distinct()));
                var close=pool.Where(s=>!s.Room && s.Choices.Any(p=>key.Doors.Any(d=>Distance(p,d)<=10)))
                    .Select(s=>s.Title).Except(names).Distinct().ToArray();
                if(close.Length>0) info.Add("Цели в радиусе 10 м · "+String.Join(", ",close));
                foreach(var d in key.Doors)
                {
                    string data;
                    var id=location+"|"+d.X.ToString("0.##",CultureInfo.InvariantCulture)+"|"+d.Y.ToString("0.##",CultureInfo.InvariantCulture);
                    if(nearby.TryGetValue(id,out data)){info.Add(data);break;}
                }
                details[key.Name]=info.Count==0?"":"\n"+String.Join("\n",info);
                if(!Includes(key.Name) || visited.Contains(RoomId(key.Name))) continue;
                AddSupply("key",key.Name,1,"Комната в маршруте");
                pool.Add(new Stop {Title=key.Room=="Запертое помещение"?"Лут":key.Room,Detail=key.Name,Mark=key.Name,Room=true,Choices=key.Doors});
            }
            string[] order={"gear","plant","marker","key","item"};
            Supplies.Sort((a,b)=>{
                int diff=Array.IndexOf(order,a.Kind)-Array.IndexOf(order,b.Kind);
                return diff==0?String.Compare(a.Name,b.Name,StringComparison.CurrentCulture):diff;
            });
            Exits.AddRange(map.Extracts.Available(map.Map));
            if(!Exits.Any(e=>e.Name==ChosenExit)) ChosenExit=null;
            if(!Origin.HasValue)
            {
                Pending.AddRange(pool);Pending.AddRange(exitGoals);
                Warning="Укажите спавн или сделайте снимок для расчёта.";return;
            }
            PointF cursor=Origin.Value;
            // Alternative spawns of a quest item constitute one stop, never a chain of all alternatives.
            while(pool.Count>0)
            {
                Stop best=null;double min=Double.MaxValue;
                foreach(var s in pool)
                foreach(var point in s.Choices)
                {
                    double cost=Distance(cursor,point);
                    if(cost<min){min=cost;best=s;best.At=point;}
                }
                if(best==null) break;
                Stops.Add(best);pool.Remove(best);cursor=best.At;
            }
            var candidates=Exits.AsEnumerable();
            if(ChosenExit!=null) candidates=candidates.Where(e=>e.Name==ChosenExit);
            var final=candidates.OrderBy(e=>exitGoals.Any(g=>Matches(e,g))?0:1)
                .ThenBy(e=>e.Condition.Length==0 && !e.Name.Contains("Сигнал")?0:1)
                .ThenBy(e=>Distance(cursor,new PointF((float)e.X,(float)e.Z))).FirstOrDefault();
            if(final!=null)
            {
                var matched=exitGoals.Where(g=>Matches(final,g)).ToList();
                var extra=matched.Count>0?String.Join(", ",matched.Select(g=>g.Title))+" · ":"";
                Stops.Add(new Stop {Title=final.Name,Exit=true,At=new PointF((float)final.X,(float)final.Z),
                    Detail=extra+"Возможный выход"+(final.Condition==""?"":" · "+final.Condition)});
            }
            else Warning=map.Extracts.Mode==2?"Выходы скрыты.":"Нет подходящего выхода. Проверьте спавн.";
            if(exitGoals.Any(g=>final==null || !Matches(final,g))) Warning+=" Не все выходы по заданиям доступны за один рейд.";
            ImproveOrder();
            cursor=Origin.Value;
            foreach(var s in Stops){s.Leg=Distance(cursor,s.At);Length+=s.Leg;cursor=s.At;}
        }
        private static bool Matches(ExtractLayer.Entry e,Stop s)
        {
            return s.Choices.Any(p=>Distance(p,new PointF((float)e.X,(float)e.Z))<12);
        }
        // Shorten crossing legs with bounded 2-opt, leaving the extraction point last.
        private void ImproveOrder()
        {
            int count=Stops.Count;
            if(count<2 || count>140) return;
            int last=Stops[count-1].Exit?count-2:count-1;
            for(int pass=0;pass<4;pass++)
            {
                bool changed=false;
                for(int i=0;i<last;i++)
                for(int j=i+1;j<=last;j++)
                {
                    PointF a=i==0?Origin.Value:Stops[i-1].At,b=Stops[i].At,c=Stops[j].At;
                    double gain=Distance(a,b)-Distance(a,c);
                    if(j+1<count) gain+=Distance(c,Stops[j+1].At)-Distance(b,Stops[j+1].At);
                    if(gain>.1){Stops.Reverse(i,j-i+1);changed=true;}
                }
                if(!changed) break;
            }
        }
    }
}
