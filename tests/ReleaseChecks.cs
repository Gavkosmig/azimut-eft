using System;
using System.IO;
using System.Drawing;
using System.Text;
using System.Linq;
using System.Collections.Generic;
using System.Reflection;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using TarkovMinimap;

internal static class ReleaseChecks
{
    static void Check(bool success,string detail)
    {
        if(!success) throw new Exception(detail);
        Console.WriteLine("PASS "+detail);
    }

    static ReleaseInfo Example(string tag,string digest,string file)
    {
        var json="{\"tag_name\":\""+tag+"\",\"assets\":[{\"name\":\""+file+"\",\"size\":500,\"digest\":\""+digest+"\"}]}";
        using(var s=new MemoryStream(Encoding.UTF8.GetBytes(json))) return ReleaseInfo.Read(s);
    }

    static T Field<T>(object instance,string name)
    {
        return (T)instance.GetType().GetField(name,BindingFlags.Instance|BindingFlags.NonPublic).GetValue(instance);
    }
    static void Preview(Form window,string name)
    {
        window.FormBorderStyle=FormBorderStyle.None;
        window.StartPosition=FormStartPosition.Manual;
        window.Location=new Point(-16000,-16000);window.ShowInTaskbar=false;
        window.Show();Application.DoEvents();
        using(var bmp=new Bitmap(window.Width,window.Height))
        {
            window.DrawToBitmap(bmp,new Rectangle(Point.Empty,window.Size));
            bmp.Save(name+".png");
        }
    }

    [STAThread]
    public static void Main(string[] args)
    {
        Application.EnableVisualStyles();
        Check(AppFiles.Portable && !AppFiles.Installed && AppFiles.Profile==Path.Combine(AppFiles.Root,"Data")
            && !Directory.Exists(AppFiles.Profile) && File.Exists(Path.Combine(AppFiles.Root,"test.flag")),"isolated portable profile");
        string zip=args[0],digest=Updates.Hash(zip);
        var lower=new Version("0.8.0.0");
        var asset="Azimut-Portable.zip";
        var sample=Example("v1.0.0",digest,asset);
        Check(sample.FindUpdate(lower,false).name==asset,"new stable release");
        Check(sample.FindUpdate(new Version("1.0.0.0"),false)==null,"no duplicate");
        Check(sample.FindUpdate(new Version("1.1.0.0"),false)==null,"no downgrade");
        sample.prerelease=true;
        Check(sample.FindUpdate(lower,false)==null,"ignore preview");
        Check(Example("v1.0.0",digest,"Azimut-Setup.exe").FindUpdate(lower,true)!=null,"installer chosen");
        bool caught=false;
        try{Updates.Verify(zip,"sha256:"+new string('0',64));}catch(InvalidDataException){caught=true;}
        Check(caught,"reject modified download");

        var profile=new Shortcuts(AppFiles.Profile);
        profile.AutoUpdate=false;
        profile.Requested[0]=Keys.Control|Keys.Shift|Keys.F6;
        profile.Requested[2]=Keys.Control|Keys.Alt|Keys.P;
        profile.UseDefaults=false;
        Check(profile.Save(),"saving shortcuts");
        var reload=new Shortcuts(AppFiles.Profile);
        Check(!reload.AutoUpdate && reload.Requested[0]==profile.Requested[0] && reload.Requested[2]==profile.Requested[2],"settings restart");
        Check(!Shortcuts.Allowed(Keys.A) && Shortcuts.Allowed(Keys.Control|Keys.A),"shortcut constraints");
        CleanupChecks();
        using(var nav=new Navigator())
        {
            Preview(nav,"overlay");
            EconomyChecks(nav);
            PlannerChecks(nav);
            var bindings=Field<Shortcuts>(nav,"shortcuts");
            Check(bindings.Active[0]==profile.Requested[0],"registered custom key");
            var other=new Shortcuts(AppFiles.Profile);
            using(var spare=new Form())
                Check(other.Bind(spare.Handle,reload.Requested,false,true)!=null,"occupied combination");
            var create=typeof(Navigator).GetMethod("CreateSettings",BindingFlags.Instance|BindingFlags.NonPublic);
            using(var prefs=(Form)create.Invoke(nav,new object[]{new Action(delegate{}),new Action(delegate{})}))
                Preview(prefs,"settings");
            using(var dialog=(Form)typeof(Navigator).GetMethod("CreateUpdates",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(nav,null))
                Preview(dialog,"updates");
            bindings.Release();
            using(var dialog=new ShortcutDialog(bindings,nav.Handle))
            {
                Preview(dialog,"bindings");
                var buttons=Field<FieldButton[]>(dialog,"buttons");
                buttons[0].PerformClick();
                var capture=typeof(ShortcutDialog).GetMethod("ProcessCmdKey",BindingFlags.Instance|BindingFlags.NonPublic);
                capture.Invoke(dialog,new object[]{new Message(),Keys.Control|Keys.F7});
                Check(buttons[0].Text=="Ctrl+F7","capture shortcut");
                foreach(Control c in dialog.Controls) if(c.Text=="Применить") ((Button)c).PerformClick();
                Check(new Shortcuts(AppFiles.Profile).Requested[0]==(Keys.Control|Keys.F7),"save through dialog");
            }
            nav.Close();
        }
        using(var reopened=new Navigator())
        {
            var quests=Field<TrailMap>(reopened,"map").Quests;
            Check(quests.Completed.Contains("5a27b75b86f7742e97191958") && !quests.Active.Overlaps(quests.Completed)
                && quests.Active.Contains("5c0d4c12d09282029f539173"),"completed and tracked persist separately");
        }
        var target=Path.Combine(AppFiles.Root,"trial.tmp");
        string expected=Updates.Hash(Path.Combine(AppFiles.Root,"Azimut.exe"));
        var previous=Path.Combine(AppFiles.Root,"Data","controls.txt");
        string config=File.ReadAllText(previous);
        File.WriteAllText(target,"prior app");
        Updates.ReplacePortable(zip,target,AppFiles.Version.ToString(3));
        Check(Updates.Hash(target)==expected && File.ReadAllText(target+".previous")=="prior app" &&
            File.ReadAllText(previous)==config,"update, backup and profile preservation");
    }

    static void CleanupChecks()
    {
        var folder=Directory.CreateDirectory(Path.Combine(AppFiles.Root,"shots-"+Guid.NewGuid().ToString("N")));
        var sub=folder.CreateSubdirectory("nested");
        var shot="2026-12-17[12-05-01]_1.4, -5, 6.png";
        var first=Path.Combine(folder.FullName,shot);
        var second=Path.Combine(folder.FullName,"2026-12-17_12-20-45_1, 2, 3.PNG");
        var ignored=new[]{Path.Combine(folder.FullName,"picture.png"),Path.Combine(sub.FullName,shot),first+".bak"};
        foreach(var file in ignored.Concat(new[]{first,second})) File.WriteAllText(file,"fixture");
        var batch=ScreenshotCleanup.Scan(folder.FullName);
        Check(batch.Count==2 && batch.All(ScreenshotCleanup.Unchanged),"only EFT screenshots directly inside chosen folder");
        File.AppendAllText(second,"changed");
        var newer=Path.Combine(folder.FullName,"2026-12-17[12-05]_9, 8, 7.png");
        File.WriteAllText(newer,"new");
        Check(batch.Where(ScreenshotCleanup.Unchanged).Single().FullName==first,"skip changed and newly arrived files");
        if(Environment.GetEnvironmentVariable("AZIMUT_TEST_RECYCLE")=="1")
        {
            string archive;
            Check(ScreenshotCleanup.Remove(IntPtr.Zero,batch,out archive)==1 && !File.Exists(first) && File.Exists(second) &&
                File.Exists(newer) && ignored.All(File.Exists),"remove synthetic fixture only");
            Check(archive==null || File.ReadAllText(Path.Combine(archive,shot))=="fixture",
                archive==null?"Windows recycle bin confirmed":"recoverable local fallback");
        }
    }

    static void PlannerChecks(Navigator nav)
    {
        const string fishing="5a27b75b86f7742e97191958",peace="5c0d4c12d09282029f539173",street="65734c186dc1e402c80dc19e";
        var m=Field<TrailMap>(nav,"map");
        var notes=Field<RaidNotes>(nav,"notes");
        var locations=Field<List<MapData>>(nav,"locations");
        var plan=m.Plan;
        var flags=BindingFlags.Instance|BindingFlags.NonPublic;
        Action save=delegate {typeof(Navigator).GetMethod("SaveSettings",flags).Invoke(nav,null);};
        Action<MapData> select=map=>typeof(Navigator).GetMethod("SelectMap",flags).Invoke(nav,new object[]{map});
        m.Quests.Active.Add("63966fe7ea74a47c2d3fc0e6");
        select(locations.Find(l=>l.Key=="woods"));
        Check(plan.Supplies.Single(s=>s.Kind=="plant").Qty==2,"two stash objectives combine quantities despite extra spaces");
        m.Quests.Active.Clear();
        m.Quests.Active.UnionWith(new[]{street,peace,fishing});
        select(locations.Find(l=>l.Key=="streets-of-tarkov"));
        var pieces=plan.Supplies.Where(s=>s.Sources.Contains("Стиляги")).ToList();
        Check(pieces.Count==4 && pieces.Count(p=>p.Kind=="gear")==2 && pieces.Select(p=>p.Id).Distinct().Count()==4,
            "both required slots, independent wear and stash checks for identical items");
        select(locations.Find(l=>l.Key=="shoreline"));
        Check(plan.Supplies.Count(s=>s.Kind=="gear")==2 && plan.Supplies.Count(s=>s.Kind=="plant")==2 &&
            plan.Pending.Any(s=>s.Equipment!=null && s.Equipment.Contains("Заложить")) &&
            plan.Unplaced.Any(s=>s.Equipment!=null && s.Equipment.Contains("Шлем UNTAR")),"map-specific equipment and pending targets");
        m.Extracts.SetStart(m.Map,m.Map.Position(-330,380),true);
        save();
        using(var board=new RaidBoard(m,notes,locations,Field<List<FloorPlan>>(nav,"floors"),select,delegate{},save))
        {
            typeof(Navigator).GetField("board",flags).SetValue(nav,board);
            board.WindowState=FormWindowState.Normal;
            board.Size=new Size(1030,760);
            Preview(board,"route");
            Check(plan.Stops.Any(s=>s.Equipment!=null && s.Equipment.Contains("Заложить")),"equipment on routed stops");
            Field<FieldButton>(board,"packing").PerformClick();
            var list=Field<BoardList>(board,"list");
            var rows=Field<List<BoardRow>>(list,"rows");
            rows[0].Open();
            rows[2].Open();
            Preview(board,"packing");
            Check(plan.Stops.Count(s=>s.Packed)==1 && !plan.Unplaced.Any(s=>s.Packed),"route tracks checklist for exact objective");
            Field<FieldButton>(board,"missing").PerformClick();
            Check(Field<List<BoardRow>>(list,"rows").Count==rows.Count-2,"remaining supplies toggle");
            Field<FieldButton>(board,"toRoute").PerformClick();
            Check(Field<int>(board,"tab")==0,"back to route");
            Preview(board,"route-packed");
            var stop=plan.Stops.First(s=>s.Equipment!=null && s.Mark==fishing+":1");
            plan.Complete(stop);
            Check(plan.Supplies.Count(s=>s.Kind=="plant")==1 && plan.Supplies.Count(s=>s.Kind=="gear")==2,"only finished objective removed");
            notes.Toggle(stop.Mark);
        }
        using(var journal=new QuestWindow(m,locations,save))
        {
            journal.TrackingChanged+=notes.Reload;
            journal.Size=journal.MinimumSize;
            Field<TextBox>(journal,"search").Text="Рыболовные снасти";
            Preview(journal,"journal");
            Check(Field<RichTextBox>(journal,"objectives").Text.Contains("Мультитул"),"journal renders quest objectives");
            var finish=Field<FieldButton>(journal,"finish");
            finish.PerformClick();
            Check(m.Quests.Completed.Contains(fishing) && !m.Quests.Active.Contains(fishing) &&
                !plan.Supplies.Any(s=>s.Kind=="plant") && !plan.Stops.Any(s=>s.Title=="Рыболовные снасти"),"finish clears route and supplies");
            Field<FieldButton>(journal,"completed").PerformClick();
            Preview(journal,"completed");
            Check(Field<ListBox>(journal,"list").Items.Count==1,"completed tab");
            finish.PerformClick();
            Check(!m.Quests.Completed.Contains(fishing) && m.Quests.Active.Contains(fishing) &&
                plan.Supplies.Count(s=>s.Kind=="plant")==2,"restore into plan");
            Field<FieldButton>(journal,"tracked").PerformClick();
            finish.PerformClick();
        }
    }

    static void EconomyChecks(Navigator nav)
    {
        var m=Field<TrailMap>(nav,"map");
        var data=m.Market;
        var gpu=data.Index.Catalog["57347ca924597744596b4e71"];
        var btc=data.Index.Catalog["59faff1d86f7746c51718c9c"];
        Check(gpu.Width*gpu.Height==2 && gpu.SlotValue>0 && gpu.SlotValue==gpu.Price.Value/2.0,"per-slot price");
        Check(btc.Price.Value<0 && btc.SlotValue==0,"no flea price for untradeable item");
        Check(data.Projects.Any(p=>p.Quest) && data.Projects.Any(p=>!p.Quest),"quest and hideout catalog");
        var either=data.Projects.SelectMany(p=>p.Parts).First(r=>r.Options.Count>1);
        data.Toggle(either.Owner);
        data.Choose(either,either.Options[1]);
        Check(data.Choice(either)==either.Options[1] && data.Shopping().Sum(n=>n.Count)==either.Owner.Parts.Sum(r=>r.Count),"only one alternative counted");
        foreach(var part in data.Projects.Where(p=>!p.Quest && p.Title.Contains("Генератор"))) data.Toggle(part);
        var first=data.Shopping()[0];
        data.Collect(first,1);
        data.NextRefresh=DateTime.UtcNow.AddDays(1);
        using(var shop=new EconomyWindow(data,delegate{}))
        {
            Preview(shop,"prices");
            var search=Field<TextBox>(shop,"search");
            search.Text="GPU";
            var rows=Field<List<BoardRow>>(Field<BoardList>(shop,"left"),"rows");
            Check(rows.Count==1 && rows[0].Title==gpu.Name,"exact market search");
            rows[0].Toggle();
            Preview(shop,"gpu");
            var tabs=Field<FieldButton[]>(shop,"tabs");
            tabs[2].PerformClick();Preview(shop,"hideout");
            tabs[3].PerformClick();Preview(shop,"future");
            tabs[4].PerformClick();Preview(shop,"shopping");
            tabs[1].PerformClick();Preview(shop,"stars");
        }
        var restored=new Market(MapData.Load(),AppFiles.Profile);
        Check(restored.Pins.Count==1 && restored.Pins[0].Id==gpu.Id &&
            restored.Shopping().First(n=>n.Key==first.Key).Have==1 && restored.Selected.SetEquals(data.Selected),"favorites and quantities after restart");
        m.Refresh();
        Preview(nav,"favorite-overlay");
        Check(m.SearchItem==null && Field<Dictionary<Point,List<LootIndex.Item>>>(m,"favoriteHits").Count>0,"pins without open planner");
        data.Star(gpu);
        data.Selected.Clear();
        foreach(var p in data.Projects.Where(p=>p.Parts.Any(r=>r.Options.Count==1 && r.Options[0]==gpu))) data.Toggle(p);
        Check(data.Shopping().Count(n=>n.Item==gpu)==2,"FIR and unrestricted requirements stay separate");
        var quotes=Path.Combine(AppFiles.Profile,"prices.tsv");
        File.WriteAllText(quotes,gpu.Id+"\t20202\t21000\t2026-12-12T12:00:00Z");
        var offline=new Market(MapData.Load(),AppFiles.Profile);
        Check(offline.Index.Catalog[gpu.Id].SlotValue==10101,"offline cached prices");
        using(var reader=new MemoryStream(Encoding.UTF8.GetBytes("{\"data\":{\"items\":{\"test\":{\"types\":[\"barter\"],\"lastLowPrice\":500}}}}")))
            Check(Market.Parse(reader)["test"].Value==500,"parse network price response");
    }
}
