using System;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Windows.Forms;

namespace TarkovMinimap
{
    internal sealed class Squad : IDisposable
    {
        public const int Port = 42951;
        private UdpClient socket;
        internal sealed class Peer
        {
            public IPEndPoint Endpoint;
            public int Number;
            public DateTime Seen;
            public string MapKey;
            public Fix Position;
            public bool Online { get { return DateTime.UtcNow-Seen < TimeSpan.FromSeconds(6); } }
        }
        private Dictionary<IPEndPoint,Peer> roster=new Dictionary<IPEndPoint,Peer>();
        public IEnumerable<Peer> Peers { get { return roster.Values.OrderBy(p=>p.Number); } }
        public int Count { get { return roster.Count; } }
        public int Connected { get { return roster.Values.Count(p=>p.Online); } }

        internal void SetPeers(IPEndPoint[] addresses,int localPort)
        {
            if(addresses.Length==0) { Dispose(); return; }
            if(socket==null) socket=new UdpClient(localPort);
            var next=new Dictionary<IPEndPoint,Peer>();
            foreach(var address in addresses.Distinct())
            {
                Peer peer;
                if(!roster.TryGetValue(address,out peer)) peer=new Peer {Endpoint=address};
                peer.Number=next.Count+1;
                next.Add(address,peer);
            }
            roster=next;
        }
        public void Tick(string map, Fix fix)
        {
            if (socket == null) return;
            var inv = CultureInfo.InvariantCulture;
            string message = "TN1|" + map + "|";
            if (fix != null) message += String.Format(inv,"{0:R}|{1:R}|{2}|{3}",fix.X,fix.Z,
                fix.Heading.HasValue ? fix.Heading.Value.ToString("R",inv) : "",fix.TimeUtc.Ticks);
            byte[] data = Encoding.ASCII.GetBytes(message);
            foreach(var endpoint in roster.Keys)
            {
                try {socket.Send(data,data.Length,endpoint);} catch(SocketException) { }
            }
            try
            {
                for (int i=0; i<32 && socket.Available>0; i++)
                {
                    IPEndPoint sender=null;
                    byte[] bytes=socket.Receive(ref sender);
                    Peer member; if (bytes.Length>160 || !roster.TryGetValue(sender,out member)) continue;
                    string[] fields=Encoding.ASCII.GetString(bytes).Split('|');
                    if (fields[0]!="TN1" || (fields.Length!=3 && fields.Length!=6)) continue;
                    Fix peer=null;
                    if (fields.Length==6)
                    {
                        double x,z,h; long ticks;
                        if (!Number(fields[2],out x) || !Number(fields[3],out z) ||
                            !long.TryParse(fields[5],out ticks) || ticks<=0 || ticks>DateTime.MaxValue.Ticks) continue;
                        peer=new Fix { X=x,Z=z,TimeUtc=new DateTime(ticks,DateTimeKind.Utc) };
                        if (Number(fields[4],out h)) peer.Heading=h;
                    }
                    member.MapKey=fields[1]; member.Position=peer; member.Seen=DateTime.UtcNow;
                }
            }
            catch (SocketException) { /* Heartbeats retry while the peer is starting or offline. */ }
        }

        private static bool Number(string s,out double value)
        {
            return double.TryParse(s,NumberStyles.Float,CultureInfo.InvariantCulture,out value) && Math.Abs(value)<100000;
        }

        public void Dispose()
        {
            if (socket!=null) socket.Close();
            socket=null; roster.Clear();
        }

        public void Configure(IWin32Window owner)
        {
            using (var dialog=new Form {Text="Азимут   /   Отряд",ClientSize=new Size(420,362),AutoScaleMode=AutoScaleMode.None,
                FormBorderStyle=FormBorderStyle.FixedDialog,StartPosition=FormStartPosition.CenterParent,
                MaximizeBox=false,MinimizeBox=false,BackColor=FieldTheme.Ink,ForeColor=FieldTheme.Sand})
            {
                Design.Window(dialog);
                var heading=new Label {Font=Design.Head,Text="Подключение отряда",AutoSize=true,Location=new Point(17,14)};
                dialog.Controls.Add(heading);
                string ips="";
                try { ips=String.Join("  ·  ",Dns.GetHostAddresses(Dns.GetHostName()).Where(a=>a.AddressFamily==AddressFamily.InterNetwork).Select(a=>a.ToString())); }
                catch(SocketException) { }
                var local=new TextBox {BackColor=FieldTheme.Surface,ForeColor=FieldTheme.Sand,BorderStyle=BorderStyle.FixedSingle,Text=ips,ReadOnly=true}; local.SetBounds(20,79,380,24);
                var help=new Label {Text="Передай напарнику свой IPv4 из LAN или VPN",AutoSize=true,Location=new Point(17,52)};
                var label=new Label {Text="IPv4 игроков по одному в строке, в порядке номеров",AutoSize=true,Location=new Point(17,121)};
                var input=new TextBox {BackColor=FieldTheme.Surface,ForeColor=FieldTheme.Sand,BorderStyle=BorderStyle.FixedSingle,Multiline=true,ScrollBars=ScrollBars.Vertical,Text=String.Join(Environment.NewLine,Peers.Select(p=>p.Endpoint.Address.ToString()))}; input.SetBounds(20,148,380,140);
                var connect=new FieldButton {Text="Применить",BackColor=FieldTheme.Surface,FlatStyle=FlatStyle.Flat}; connect.SetBounds(214,306,186,36); connect.BackColor=Design.Amber;
                var stop=new FieldButton {Text="Отключить",Enabled=socket!=null,BackColor=FieldTheme.Surface,FlatStyle=FlatStyle.Flat}; stop.SetBounds(20,306,184,36);
                connect.Click+=delegate {
                    var addresses=new List<IPEndPoint>();
                    foreach(string line in input.Lines)
                    {
                        if(String.IsNullOrWhiteSpace(line)) continue;
                        IPAddress ip;
                        if(!IPAddress.TryParse(line.Trim(),out ip) || ip.AddressFamily!=AddressFamily.InterNetwork)
                        {label.Text="Проверь строку с адресом "+line; return;}
                        addresses.Add(new IPEndPoint(ip,Port));
                    }
                    try {SetPeers(addresses.ToArray(),Port); dialog.Close();}
                    catch(SocketException ex) { MessageBox.Show(dialog,ex.Message,"Ошибка подключения"); }
                };
                stop.Click+=delegate {Dispose();dialog.Close();};
                dialog.AcceptButton=connect;
                dialog.Controls.AddRange(new Control[]{help,local,label,input,connect,stop});
                dialog.ShowDialog(owner);
            }
        }
    }
}
