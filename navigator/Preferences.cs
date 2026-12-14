using System;
using System.Drawing;
using System.Windows.Forms;

namespace TarkovMinimap
{
    internal sealed partial class Navigator
    {
        private void BindShortcuts()
        {
            string conflict=shortcuts.Bind(Handle,shortcuts.Requested,shortcuts.UseDefaults,false);
            if(conflict!=null) tray.ShowBalloonTip(5000,"Азимут · горячие клавиши",conflict,ToolTipIcon.Warning);
            RefreshShortcuts();
        }
        private void RefreshShortcuts()
        {
            for(int i=0;i<3;i++)
                ((ToolStripMenuItem)trayMenu.Items[i]).ShortcutKeyDisplayString=
                    shortcuts.Active[i]==Keys.None?null:Shortcuts.Format(shortcuts.Active[i]);
            mouseShortcut=shortcuts.Active[1]==Keys.None?null:Shortcuts.Format(shortcuts.Active[1]);
            hints.SetToolTip(title,"Перетащи окно за компас · "+Shortcuts.Format(shortcuts.Active[0]));
            LayoutOverlay(true);
        }
        private void EditShortcuts(Form owner)
        {
            var handle=Handle;
            using(var dialog=new ShortcutDialog(shortcuts,handle))
            {
                shortcuts.Release();
                try
                {
                    if(dialog.ShowDialog(owner)==DialogResult.OK){RefreshShortcuts();return;}
                }
                finally
                {
                    if(dialog.DialogResult!=DialogResult.OK) BindShortcuts();
                }
            }
        }

        private void CheckAutomatically()
        {
            if(shortcuts.AutoUpdate && DateTime.UtcNow>=updates.NextCheck) updates.Check();
        }

        private Form CreateUpdates()
        {
            var dialog=new Form {Text="Азимут   /   Обновления",StartPosition=FormStartPosition.CenterParent,
                FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,
                AutoScaleMode=AutoScaleMode.None,ShowInTaskbar=false,ClientSize=new Size(438,304)};
            Design.Window(dialog);
            SettingLabel(dialog,"Азимут   "+AppFiles.Version.ToString(3),20,17,234,Design.Head,FieldTheme.Sand);
            var edition=SettingLabel(dialog,AppFiles.Edition,238,17,180,Design.Strong,Design.Mist);
            edition.TextAlign=ContentAlignment.MiddleRight;
            var automatic=new FieldSwitch {Text="Автоматические обновления",Checked=shortcuts.AutoUpdate};
            automatic.SetBounds(20,62,398,33);dialog.Controls.Add(automatic);
            var note=SettingLabel(dialog,"Проверка GitHub при запуске и раз в сутки. Новая версия установится при выходе из приложения.",20,101,398,Design.Body,FieldTheme.Quiet);
            note.Height=48;
            var status=SettingLabel(dialog,"",20,160,397,Design.Strong,Design.Mist);
            status.Height=55;
            var action=ButtonAt(dialog,"Проверить",20,244,208,delegate {
                if(!updates.Ready) updates.Check();
                else {updates.Restart=true; dialog.Close();}
            });
            action.BackColor=Design.Amber;
            var back=ButtonAt(dialog,"Закрыть",238,244,180,dialog.Close);
            dialog.CancelButton=back;
            Action refresh=delegate {
                status.Text=updates.Status;
                action.Enabled=!updates.Busy;
                action.Text=updates.Ready?"Перезапустить сейчас":updates.Busy?"Проверяю…":"Проверить сейчас";
            };
            automatic.CheckedChanged+=delegate {
                if(shortcuts.AutoUpdate==automatic.Checked) return;
                shortcuts.AutoUpdate=automatic.Checked;
                if(!shortcuts.Save())
                {
                    shortcuts.AutoUpdate=!shortcuts.AutoUpdate;
                    automatic.Checked=shortcuts.AutoUpdate;
                    status.Text="Не удалось записать настройки.";return;
                }
                CheckAutomatically();
            };
            updates.Changed+=refresh;
            dialog.Disposed+=delegate {updates.Changed-=refresh;};
            refresh();
            return dialog;
        }

        private void ShowUpdates(Form owner)
        {
            using(var dialog=CreateUpdates()) dialog.ShowDialog(owner);
            if(!updates.Restart) return;
            if(owner!=this) owner.Close();
            BeginInvoke(new Action(Close));
        }
    }
}
