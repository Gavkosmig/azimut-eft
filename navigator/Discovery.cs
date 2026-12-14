using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace TarkovMinimap
{
    internal sealed class LocationRanking
    {
        public MapData Map;
        public readonly List<string> Names=new List<string>();
        public int Objectives,Marked,Required,Exclusive;
        public static List<LocationRanking> Rank(List<MapData> maps,QuestLayer quests,RaidNotes notes)
        {
            var scores=maps.Select(m=>new LocationRanking {Map=m}).ToList();
            foreach(var q in quests.Catalog)
            {
                if(!quests.Active.Contains(q.Id)) continue;
                var matched=new HashSet<LocationRanking>();
                for(int i=0;i<q.Objectives.Count;i++)
                {
                    if(notes.Checked(q.Id+":"+i)) continue;
                    var obj=q.Objectives[i];
                    foreach(var score in scores)
                    {
                        string key=score.Map.Key;
                        bool marked=obj.Points.ContainsKey(key);
                        if(!marked && Array.IndexOf(obj.Maps,key)<0) continue;
                        if(matched.Add(score)) score.Names.Add(q.Name);
                        score.Objectives++;
                        if(marked) score.Marked++;
                        if(!obj.Text.StartsWith("(Необязательно)",StringComparison.OrdinalIgnoreCase)) score.Required++;
                        if(obj.Maps.Length<=1 && obj.Points.Count<=1) score.Exclusive++;
                    }
                }
            }
            return scores.Where(s=>s.Names.Count>0).OrderByDescending(s=>s.Names.Count)
                .ThenByDescending(s=>s.Required).ThenByDescending(s=>s.Marked)
                .ThenByDescending(s=>s.Exclusive).ThenBy(s=>s.Map.Name).ToList();
        }
    }

    internal sealed class LootIndex
    {
        internal sealed class Item
        {
            public string Id,Name,Short,Terms;
            public int Width,Height;
            public Quote Price;
            public double SlotValue {get{return Price.Value>0?(double)Price.Value/(Width*Height):0;}}
            public string PriceLine
            {
                get
                {
                    if(Price.Value<0) return "Не продаётся на барахолке";
                    if(Price.Value==0) return "Цена неизвестна";
                    string stale=Price.Scan<DateTime.UtcNow.AddHours(-24)?"  ·  >24 ч":"";
                    return Market.Rubles(Price.Value)+"  ·  "+Market.Rubles(SlotValue)+" / яч."+stale;
                }
            }
            public readonly Dictionary<string,List<Fix>> Spots=new Dictionary<string,List<Fix>>();
            public int Count(string key){List<Fix> p;return Spots.TryGetValue(key,out p)?p.Count:0;}
        }

        private readonly List<Item> items=new List<Item>();
        public IEnumerable<Item> Find(string query,string current)
        {
            string term=Normalize(query);
            return items.Where(i=>i.Terms.Contains(term) && i.Spots.Count>0)
                .OrderByDescending(i=>term.Length>0 && (Normalize(i.Short)==term || Normalize(i.Name)==term))
                .ThenByDescending(i=>term.Length>0 && Normalize(i.Name).StartsWith(term))
                .ThenByDescending(i=>i.Count(current)).ThenBy(i=>i.Name);
        }
        public static string Normalize(string term)
        {
            var result=new StringBuilder();
            foreach(char c in term.ToLowerInvariant().Replace('ё','е')) if(Char.IsLetterOrDigit(c)) result.Append(c);
            return result.ToString();
        }

        public readonly Dictionary<string,Item> Catalog=new Dictionary<string,Item>();
        public LootIndex(List<MapData> maps)
        {
            var catalog=maps.ToDictionary(m=>m.Key);
            using(var reader=new StreamReader(MapData.Resource("loose.tsv")))
            {
                string line;
                while((line=reader.ReadLine())!=null)
                {
                    var f=line.Split('\t');
                    if(f[0]=="I")
                    {
                        string alias=f[3]=="GPU"?"видюха graphicscard":f[3]=="LEDX"?"ледекс ледикс ледх":
                            f[3]=="0.2BTC"?"биток bitcoin":f[3]=="Тетриз"?"тетрис tetriz":"";
                        var entry=new Item {Id=f[4],Name=f[2],Short=f[3],Terms=Normalize(f[2])+" "+Normalize(f[3])+" "+Normalize(alias)};
                        items.Add(entry);Catalog.Add(entry.Id,entry);
                        continue;
                    }
                    MapData map;
                    if(!catalog.TryGetValue(f[0],out map)) continue;
                    var world=new Fix {X=double.Parse(f[1],CultureInfo.InvariantCulture),Y=double.Parse(f[2],CultureInfo.InvariantCulture),
                        Z=double.Parse(f[3],CultureInfo.InvariantCulture)};
                    PointF unit=map.Position(world.X,world.Z);
                    if(unit.X<0 || unit.X>1 || unit.Y<0 || unit.Y>1) continue;
                    foreach(string id in f[4].Split(','))
                    {
                        var item=items[int.Parse(id)];
                        List<Fix> spots;
                        if(!item.Spots.TryGetValue(map.Key,out spots)) item.Spots.Add(map.Key,spots=new List<Fix>());
                        if(!spots.Exists(p=>p.X==world.X && p.Y==world.Y && p.Z==world.Z)) spots.Add(world);
                    }
                }
            }
        }
    }
}
