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
        using(var nav=new Navigator())
        {
            Preview(nav,"overlay");
            EconomyChecks(nav);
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
        var target=Path.Combine(AppFiles.Root,"trial.tmp");
        string expected=Updates.Hash(Path.Combine(AppFiles.Root,"Azimut.exe"));
        var previous=Path.Combine(AppFiles.Root,"Data","controls.txt");
        string config=File.ReadAllText(previous);
        File.WriteAllText(target,"prior app");
        Updates.ReplacePortable(zip,target,AppFiles.Version.ToString(3));
        Check(Updates.Hash(target)==expected && File.ReadAllText(target+".previous")=="prior app" &&
            File.ReadAllText(previous)==config,"update, backup and profile preservation");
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
