using System;
using System.IO;
using System.Drawing;
using System.Text;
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
}
