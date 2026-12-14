using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Threading.Tasks;

namespace TarkovMinimap
{
    internal sealed class Quote
    {
        public int Value,Average;
        public DateTime Scan;
        public Quote(int price,int average,string when)
        {
            Value=price;Average=average;
            DateTime.TryParse(when,CultureInfo.InvariantCulture,DateTimeStyles.RoundtripKind,out Scan);
        }
        public string Time {get{return Scan==DateTime.MinValue?"Время неизвестно":Scan.ToLocalTime().ToString("dd.MM.yyyy HH:mm");}}
    }

    internal sealed class Market
    {
        [DataContract] private sealed class Response
        {
            [DataMember] public Data data {get;set;}
        }
        [DataContract] private sealed class Data
        {
            [DataMember] public Dictionary<string,Entry> items {get;set;}
        }
        [DataContract] private sealed class Entry
        {
            [DataMember] public int? lastLowPrice {get;set;}
            [DataMember] public int? avg24hPrice {get;set;}
            [DataMember] public string lastScan {get;set;}
            [DataMember] public string[] types {get;set;}
        }

        public sealed class Project
        {
            public string Id,Title,Level;
            public bool Quest;
            public readonly List<Requirement> Parts=new List<Requirement>();
            public string Label {get{return Title+"  ·  ур. "+Level;}}
        }
        public sealed class Requirement
        {
            public Project Owner;
            public string Id,Description;
            public int Count;
            public bool Raid;
            public List<LootIndex.Item> Options;
        }
        public sealed class Need
        {
            public LootIndex.Item Item;
            public bool Raid;
            public int Count,Have;
            public string Key {get{return Item.Id+(Raid?"-raid":"-any");}}
            public int Left {get{return Math.Max(0,Count-Have);}}
            public readonly List<string> Sources=new List<string>();
        }

        public readonly LootIndex Index;
        public readonly List<Project> Projects=new List<Project>();
        public readonly HashSet<string> Selected=new HashSet<string>();
        public readonly HashSet<string> Stars=new HashSet<string>();
        public readonly List<LootIndex.Item> Pins=new List<LootIndex.Item>();
        private readonly Dictionary<string,int> have=new Dictionary<string,int>();
        private readonly Dictionary<string,string> alternatives=new Dictionary<string,string>();
        private readonly string profile,cache;
        public bool Busy,ShowStars=true;
        public string Status="Встроенные цены";
        public DateTime NextRefresh;
        public event Action Changed;
        public static string Rubles(double value){return value.ToString("N0",CultureInfo.GetCultureInfo("ru-RU"))+" ₽";}

        public Market(List<MapData> maps,string folder)
        {
            Index=new LootIndex(maps);
            profile=Path.Combine(folder,"economy.txt");cache=Path.Combine(folder,"prices.tsv");
            var groups=new Dictionary<string,Project>();
            using(var reader=new StreamReader(MapData.Resource("economy.tsv")))
            {
                string line;
                while((line=reader.ReadLine())!=null)
                {
                    var f=line.Split('\t');
                    if(f[0]=="I")
                    {
                        LootIndex.Item item;
                        if(!Index.Catalog.TryGetValue(f[1],out item))
                        {
                            item=new LootIndex.Item {Id=f[1],Name=f[2],Short=f[3],Terms=LootIndex.Normalize(f[2])+" "+LootIndex.Normalize(f[3])};
                            Index.Catalog.Add(f[1],item);
                        }
                        item.Terms+=" "+LootIndex.Normalize(f[4]);
                        item.Width=int.Parse(f[5]);item.Height=int.Parse(f[6]);
                        item.Price=new Quote(int.Parse(f[7]),int.Parse(f[9]),f[8]);
                        continue;
                    }
                    Project p;
                    if(!groups.TryGetValue(f[1],out p))
                    {
                        p=new Project {Quest=f[0]=="Q",Id=f[1],Title=f[2],Level=f[3]};
                        groups.Add(p.Id,p);Projects.Add(p);
                    }
                    p.Parts.Add(new Requirement {Owner=p,Id=f[4],Count=int.Parse(f[5]),Raid=f[6]=="1",
                        Options=f[7].Split(',').Select(id=>Index.Catalog[id]).ToList(),Description=f[8]});
                }
            }
            Load();
        }

        private void Load()
        {
            try
            {
                if(File.Exists(profile))
                foreach(string line in File.ReadLines(profile))
                {
                    string[] f=line.Split('\t');
                    if(f.Length<2) continue;
                    int count;
                    if(f[0]=="S" && Index.Catalog.ContainsKey(f[1])) Stars.Add(f[1]);
                    if(f[0]=="P") Selected.Add(f[1]);
                    if(f[0]=="V") ShowStars=f[1]!="0";
                    if(f.Length==3 && f[0]=="N" && int.TryParse(f[2],out count) && count>=0) have[f[1]]=count;
                    if(f.Length==3 && f[0]=="A") alternatives[f[1]]=f[2];
                }
                RebuildPins();
                if(!File.Exists(cache)) return;
                foreach(string line in File.ReadLines(cache))
                {
                    var f=line.Split('\t');
                    LootIndex.Item item;int price,avg;
                    if(f.Length==4 && Index.Catalog.TryGetValue(f[0],out item) && int.TryParse(f[1],out price) && int.TryParse(f[2],out avg))
                        item.Price=new Quote(price,avg,f[3]);
                }
                var stamp=File.GetLastWriteTimeUtc(cache);
                Status="Кэш · "+stamp.ToLocalTime().ToString("dd.MM HH:mm");
                NextRefresh=stamp.AddMinutes(30);
            }
            catch(IOException){} catch(UnauthorizedAccessException){}
        }
        private void RebuildPins()
        {
            Pins.Clear();Pins.AddRange(Stars.Select(id=>Index.Catalog[id]).Where(item=>item.Spots.Count>0));
        }

        private static void Store(string path,IEnumerable<string> lines)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            try
            {
                File.WriteAllLines(temp,lines);
                if(File.Exists(path)) File.Replace(temp,path,null);
                else File.Move(temp,path);
            }
            finally {if(File.Exists(temp)) File.Delete(temp);}
        }

        public void Save()
        {
            var lines=new List<string>{"V\t"+(ShowStars?"1":"0")};
            lines.AddRange(Stars.Select(id=>"S\t"+id));
            lines.AddRange(Selected.Select(id=>"P\t"+id));
            lines.AddRange(have.Select(x=>"N\t"+x.Key+"\t"+x.Value));
            lines.AddRange(alternatives.Select(x=>"A\t"+x.Key+"\t"+x.Value));
            try {Store(profile,lines);}
            catch(IOException){Status="Не удалось записать профиль";}
            catch(UnauthorizedAccessException){Status="Папка недоступна для записи";}
            Raise();
        }
        private void Raise(){if(Changed!=null) Changed();}
        public void Star(LootIndex.Item item)
        {
            if(!Stars.Remove(item.Id)) Stars.Add(item.Id);
            RebuildPins();Save();
        }
        public void Toggle(Project project)
        {
            if(!Selected.Remove(project.Id)) Selected.Add(project.Id);
            Save();
        }
        public void Collect(Need need,int amount)
        {
            have[need.Key]=Math.Max(0,Math.Min(need.Count,amount));Save();
        }
        public void Choose(Requirement r,LootIndex.Item item)
        {
            if(!r.Options.Contains(item)) return;
            alternatives[r.Id]=item.Id;Save();
        }
        public LootIndex.Item Choice(Requirement r)
        {
            string id;
            if(alternatives.TryGetValue(r.Id,out id)) return r.Options.Find(o=>o.Id==id)??r.Options[0];
            return r.Options[0];
        }
        public List<Need> Shopping()
        {
            var result=new List<Need>();
            foreach(var p in Projects.Where(p=>Selected.Contains(p.Id)))
            foreach(var r in p.Parts)
            {
                var item=Choice(r);
                var need=result.Find(n=>n.Item==item && n.Raid==r.Raid);
                if(need==null)
                {
                    need=new Need {Item=item,Raid=r.Raid};
                    have.TryGetValue(need.Key,out need.Have);
                    result.Add(need);
                }
                need.Count+=r.Count;
                need.Sources.Add(p.Label+" × "+r.Count);
            }
            return result.OrderBy(n=>n.Left==0).ThenByDescending(n=>n.Raid).ThenBy(n=>n.Item.Name).ToList();
        }

        internal static Dictionary<string,Quote> Parse(Stream stream)
        {
            var settings=new DataContractJsonSerializerSettings {UseSimpleDictionaryFormat=true,MaxItemsInObjectGraph=5000000};
            var reader=new DataContractJsonSerializer(typeof(Response),settings);
            var result=(Response)reader.ReadObject(stream);
            if(result==null || result.data==null || result.data.items==null) throw new InvalidDataException();
            var prices=new Dictionary<string,Quote>();
            foreach(var pair in result.data.items)
            {
                var v=pair.Value;
                if(v==null || v.types==null) continue;
                int price=v.types.Contains("noFlea")?-1:v.lastLowPrice.GetValueOrDefault();
                prices[pair.Key]=new Quote(price,v.avg24hPrice.GetValueOrDefault(),v.lastScan);
            }
            return prices;
        }

        private static Dictionary<string,Quote> Download()
        {
            var req=(HttpWebRequest)WebRequest.Create("https://json.tarkov.dev/regular/items");
            req.UserAgent="Azimut-EFT/"+AppFiles.Version.ToString(3);
            req.AutomaticDecompression=DecompressionMethods.GZip|DecompressionMethods.Deflate;
            req.Timeout=20000;req.ReadWriteTimeout=30000;
            using(var response=req.GetResponse())
            using(var input=response.GetResponseStream())
            using(var body=new MemoryStream())
            {
                byte[] buffer=new byte[65536];int read;
                while((read=input.Read(buffer,0,buffer.Length))>0)
                {
                    if(body.Length+read>48*1024*1024) throw new InvalidDataException();
                    body.Write(buffer,0,read);
                }
                body.Position=0;
                var prices=Parse(body);
                if(prices.Count<1000 || prices.Values.Count(p=>p.Value>0)<100) throw new InvalidDataException();
                return prices;
            }
        }

        public async void Refresh(bool manual)
        {
            if(Busy || (!manual && DateTime.UtcNow<NextRefresh)) return;
            Busy=true;Status="Обновление…";Raise();
            try
            {
                var prices=await Task.Run(new Func<Dictionary<string,Quote>>(Download));
                foreach(var pair in prices)
                {
                    LootIndex.Item item;
                    if(Index.Catalog.TryGetValue(pair.Key,out item) &&
                        (pair.Value.Value<0 || pair.Value.Scan>=item.Price.Scan)) item.Price=pair.Value;
                }
                var lines=Index.Catalog.Values.Select(i=>i.Id+"\t"+i.Price.Value+"\t"+i.Price.Average+"\t"+
                    i.Price.Scan.ToString("o",CultureInfo.InvariantCulture)).ToArray();
                await Task.Run(delegate {Store(cache,lines);});
                Status="Загружено · "+DateTime.Now.ToString("dd.MM HH:mm");
                NextRefresh=DateTime.UtcNow.AddMinutes(30);
            }
            catch(Exception)
            {
                Status="Офлайн · последние данные";
                NextRefresh=DateTime.UtcNow.AddMinutes(5);
            }
            finally {Busy=false;Raise();}
        }
    }
}
