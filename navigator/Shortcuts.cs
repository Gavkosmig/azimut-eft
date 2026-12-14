using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Drawing;

namespace TarkovMinimap
{
    internal sealed class Shortcuts
    {
        public static readonly string[] Names={"Свернуть или вернуть карту","Сквозные клики","Открыть план рейда",
            "Журнал заданий","Камера к отряду","Маршрут на карте","Показать или скрыть лут"};
        public static readonly Keys[] Defaults={Keys.F9,Keys.F8,Keys.None,Keys.None,Keys.None,Keys.None,Keys.None};
        public Keys[] Requested=(Keys[])Defaults.Clone();
        public readonly Keys[] Active=new Keys[Names.Length];
        public bool AutoUpdate=true;
        public bool UseDefaults=true;
        private IntPtr handle;
        private readonly string file;

        [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr handle,int id,uint mods,int vk);
        [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr handle,int id);

        public Shortcuts(string profile)
        {
            file=Path.Combine(profile,"controls.txt");
            try
            {
                if(!File.Exists(file)) return;
                var text=File.ReadAllLines(file);
                if(text.Length>0) AutoUpdate=text[0]!="0";
                if(text.Length<Names.Length+2) return;
                var keys=new Keys[Names.Length];
                for(int i=0;i<keys.Length;i++)
                {
                    int value;
                    if(!int.TryParse(text[i+2],out value) || !Allowed((Keys)value)) return;
                    keys[i]=(Keys)value;
                }
                Requested=keys;UseDefaults=text[1]=="1";
            }
            catch(IOException) {}
            catch(UnauthorizedAccessException) {}
        }

        public bool Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                var lines=new string[Names.Length+2];
                lines[0]=AutoUpdate?"1":"0";lines[1]=UseDefaults?"1":"0";
                for(int i=0;i<Requested.Length;i++) lines[i+2]=((int)Requested[i]).ToString();
                File.WriteAllLines(file,lines);
                return true;
            }
            catch(IOException) {return false;}
            catch(UnauthorizedAccessException) {return false;}
        }

        public static string Format(Keys value)
        {
            if(value==Keys.None) return "Не назначено";
            Keys code=value & Keys.KeyCode;
            return ((value&Keys.Control)!=0?"Ctrl+":"")+((value&Keys.Alt)!=0?"Alt+":"")+
                ((value&Keys.Shift)!=0?"Shift+":"")+(code>=Keys.D0 && code<=Keys.D9?((int)code-48).ToString():code.ToString());
        }

        public static bool Allowed(Keys value)
        {
            if(value==Keys.None) return true;
            Keys code=value & Keys.KeyCode;
            if((value & ~(Keys.Control|Keys.Shift|Keys.Alt|Keys.KeyCode))!=0 || value==(Keys.Alt|Keys.F4)) return false;
            if(code>=Keys.F1 && code<=Keys.F11) return true;
            return (value&(Keys.Alt|Keys.Control))!=0 &&
                ((code>=Keys.A && code<=Keys.Z) || (code>=Keys.D0 && code<=Keys.D9) ||
                (code>=Keys.NumPad0 && code<=Keys.NumPad9));
        }

        private bool TryBind(int i,Keys value)
        {
            if(value==Keys.None) return true;
            uint flags=0x4000;
            if((value&Keys.Control)!=0) flags|=2;
            if((value&Keys.Alt)!=0) flags|=1;
            if((value&Keys.Shift)!=0) flags|=4;
            if(!RegisterHotKey(handle,i+1,flags,(int)(value&Keys.KeyCode))) return false;
            Active[i]=value;return true;
        }

        public void Release()
        {
            for(int i=0;i<Active.Length;i++)
            {
                if(Active[i]!=Keys.None) UnregisterHotKey(handle,i+1);
                Active[i]=Keys.None;
            }
        }

        public string Bind(IntPtr owner,Keys[] values,bool defaults,bool strict)
        {
            Release();
            handle=owner;
            string error=null;
            for(int i=0;i<values.Length;i++)
            {
                if(TryBind(i,values[i])) continue;
                if(defaults && i==0 && (TryBind(i,Keys.F10) || TryBind(i,Keys.F11))) continue;
                if(defaults && i==1 && TryBind(i,Keys.Control|Keys.F8)) continue;
                error=Format(values[i])+" уже занята. Выберите другую комбинацию.";
                if(strict) {Release();return error;}
            }
            return error;
        }
    }

    internal sealed class ShortcutDialog : Form
    {
        private readonly FieldButton[] buttons=new FieldButton[Shortcuts.Names.Length];
        private readonly Label info=new Label {ForeColor=FieldTheme.Quiet};
        private readonly Keys[] keys;
        private bool defaults;
        private int capture=-1;
        private const string Help="Выберите действие и нажмите F1–F11 или Ctrl / Alt с буквой или цифрой. Delete убирает назначение, Esc отменяет ввод.";

        public ShortcutDialog(Shortcuts bindings,IntPtr owner)
        {
            Design.Window(this);
            Text="Азимут   /   Горячие клавиши";
            StartPosition=FormStartPosition.CenterParent;
            AutoScaleMode=AutoScaleMode.None;FormBorderStyle=FormBorderStyle.FixedDialog;
            MaximizeBox=MinimizeBox=ShowInTaskbar=false;
            ClientSize=new Size(466,474);
            keys=(Keys[])bindings.Requested.Clone();defaults=bindings.UseDefaults;
            var header=new Label {Text="Горячие клавиши",Font=Design.Head};
            header.SetBounds(21,15,400,29);Controls.Add(header);
            info.SetBounds(22,51,422,51);Controls.Add(info);
            for(int i=0;i<keys.Length;i++)
            {
                int index=i;
                int y=107+42*i;
                var label=new Label {Text=Shortcuts.Names[i],TextAlign=ContentAlignment.MiddleLeft};
                label.SetBounds(22,y,226,34);Controls.Add(label);
                buttons[i]=Add("",249,y,195,delegate {capture=index; Redraw(null);});
                buttons[i].AccessibleName=label.Text;
            }
            Add("По умолчанию",22,419,145,delegate {
                Array.Copy(Shortcuts.Defaults,keys,keys.Length);
                defaults=true;capture=-1;Redraw(null);
            });
            CancelButton=Add("Отмена",175,419,110,Close);
            Add("Применить",293,419,151,delegate {
                capture=-1;
                for(int i=0;i<keys.Length;i++)
                    if(keys[i]!=Keys.None && Array.IndexOf(keys,keys[i])!=i)
                    {Redraw("Комбинация "+Shortcuts.Format(keys[i])+" указана дважды.");return;}
                string error=bindings.Bind(owner,keys,defaults,true);
                if(error!=null){Redraw(error);return;}
                var old=bindings.Requested;bool oldDefault=bindings.UseDefaults;
                bindings.Requested=keys;bindings.UseDefaults=defaults;
                if(!bindings.Save())
                {
                    bindings.Release();bindings.Requested=old;bindings.UseDefaults=oldDefault;
                    Redraw("Не удалось сохранить настройки. Проверьте права на папку.");return;
                }
                DialogResult=DialogResult.OK;
            }).BackColor=Design.Amber;
            Redraw(null);
        }
        private FieldButton Add(string text,int x,int y,int width,Action run)
        {
            var b=new FieldButton {Text=text};
            b.SetBounds(x,y,width,35);b.Click+=delegate {run();};
            Controls.Add(b);return b;
        }
        private void Redraw(string error)
        {
            info.Text=error??Help;
            info.ForeColor=error==null?FieldTheme.Quiet:Design.Amber;
            for(int i=0;i<keys.Length;i++)
            {
                buttons[i].Text=capture==i?"Нажмите клавиши…":Shortcuts.Format(keys[i]);
                buttons[i].BackColor=capture==i?Design.Selection:FieldTheme.Surface;
                buttons[i].ForeColor=keys[i]==Keys.None && capture!=i?FieldTheme.Quiet:Design.Amber;
            }
        }
        protected override bool ProcessCmdKey(ref Message msg,Keys data)
        {
            if(capture<0) return base.ProcessCmdKey(ref msg,data);
            Keys code=data&Keys.KeyCode;
            if(code==Keys.ControlKey || code==Keys.Menu || code==Keys.ShiftKey) return true;
            if(code!=Keys.Escape)
            {
                if(code==Keys.Delete || code==Keys.Back) data=Keys.None;
                if(!Shortcuts.Allowed(data)){Redraw("Используйте F1–F11 или Ctrl / Alt с буквой или цифрой.");return true;}
                keys[capture]=data;defaults=false;
            }
            capture=-1;Redraw(null);
            return true;
        }
    }
}
