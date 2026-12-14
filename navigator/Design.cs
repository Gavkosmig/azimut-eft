using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace TarkovMinimap
{
    internal static class Design
    {
        public static readonly Color Amber=Color.FromArgb(255,177,79);
        public static readonly Color Mist=Color.FromArgb(141,217,212);
        public static readonly Color Line=Color.FromArgb(54,65,72);
        public static readonly Color Hover=Color.FromArgb(49,62,70);
        public static readonly Color Selection=Color.FromArgb(67,53,36);
        public static readonly Font Body=new Font("Segoe UI",13,FontStyle.Regular,GraphicsUnit.Pixel);
        public static readonly Font Strong=new Font("Segoe UI Semibold",13,FontStyle.Regular,GraphicsUnit.Pixel);
        public static readonly Font Head=new Font("Segoe UI Semibold",19,FontStyle.Regular,GraphicsUnit.Pixel);
        public static readonly Font Small=new Font("Segoe UI Semibold",11,FontStyle.Regular,GraphicsUnit.Pixel);
        public static readonly Font Mono=new Font("Consolas",12,FontStyle.Regular,GraphicsUnit.Pixel);

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr handle,int attribute,ref int value,int size);
        [DllImport("uxtheme.dll",CharSet=CharSet.Unicode)]
        private static extern int SetWindowTheme(IntPtr handle,string appName,string idList);

        public static void DarkScrollbars(Control control)
        {
            control.HandleCreated+=delegate {SetWindowTheme(control.Handle,"DarkMode_Explorer",null);};
        }

        public static void Window(Form form)
        {
            form.Font=Body;
            form.BackColor=FieldTheme.Ink;
            form.ForeColor=FieldTheme.Sand;
            form.Icon=Icon.ExtractAssociatedIcon(typeof(Design).Assembly.Location);
            form.HandleCreated+=delegate {
                int dark=1, color=ColorTranslator.ToWin32(FieldTheme.Ink);
                DwmSetWindowAttribute(form.Handle,20,ref dark,4);
                DwmSetWindowAttribute(form.Handle,35,ref color,4);
            };
        }

        public static GraphicsPath Round(Rectangle r,int radius)
        {
            var path=new GraphicsPath();
            int d=Math.Min(radius*2,Math.Min(r.Width,r.Height));
            path.AddArc(r.Left,r.Top,d,d,180,90);
            path.AddArc(r.Right-d,r.Top,d,d,270,90);
            path.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);
            path.AddArc(r.Left,r.Bottom-d,d,d,90,90);
            path.CloseFigure();
            return path;
        }

        public static void Box(Graphics g,Rectangle r,Color fill,int radius)
        {
            using(var path=Round(r,radius))
            using(var brush=new SolidBrush(fill)) g.FillPath(brush,path);
        }

        public static void Compass(Graphics g,float x,float y,float size)
        {
            var state=g.Save();
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.TranslateTransform(x,y);
            g.ScaleTransform(size/32,size/32);
            using(var ring=new Pen(Amber,1.6f))
            using(var gold=new SolidBrush(Amber))
            {
                g.DrawArc(ring,2,2,28,28,-42,226);
                g.DrawArc(ring,2,2,28,28,199,78);
                g.FillPolygon(gold,new[]{new Point(23,4),new Point(19,21),new Point(15,16),new Point(8,15)});
                g.FillPolygon(Brushes.WhiteSmoke,new[]{new Point(9,28),new Point(13,17),new Point(17,21)});
            }
            g.Restore(state);
        }

        public static PointF[] Star(float x,float y,float radius)
        {
            var points=new PointF[10];
            for(int i=0;i<points.Length;i++)
            {
                double angle=i*Math.PI/5-Math.PI/2;
                double r=i%2==0?radius:radius*.47;
                points[i]=new PointF(x+(float)(r*Math.Cos(angle)),y+(float)(r*Math.Sin(angle)));
            }
            return points;
        }

        public static void Glyph(Graphics g,string icon,int x,int y,Color color)
        {
            var state=g.Save();
            g.TranslateTransform(x,y);
            using(var pen=new Pen(color,1.6f))
            {
                pen.LineJoin=LineJoin.Round;
                pen.StartCap=pen.EndCap=LineCap.Round;
                switch(icon)
                {
                    case "star":g.DrawPolygon(pen,Star(9,9,8));break;
                    case "key":
                        g.DrawEllipse(pen,9,1,8,8);
                        g.DrawLine(pen,10,8,2,16);
                        g.DrawLine(pen,3,15,5,17);
                        g.DrawLine(pen,6,12,8,14);
                        break;
                    case "layers":
                        for(int row=0;row<3;row++)
                        {
                            int cy=3+row*6, knob=row==1?12:6;
                            g.DrawLine(pen,1,cy,knob-2,cy);
                            g.DrawEllipse(pen,knob-2,cy-2,4,4);
                            g.DrawLine(pen,knob+2,cy,17,cy);
                        }
                        break;
                    case "pin":
                        g.DrawArc(pen,3,1,12,12,142,256);
                        g.DrawLines(pen,new[]{new Point(4,11),new Point(9,17),new Point(14,11)});
                        g.DrawEllipse(pen,7,5,4,4);
                        break;
                    case "check":
                        g.DrawLines(pen,new[]{new Point(2,9),new Point(7,14),new Point(16,4)});
                        break;
                    case "clear":
                        g.DrawLine(pen,4,4,14,14);
                        g.DrawLine(pen,14,4,4,14);
                        break;
                    case "square":
                        g.DrawRectangle(pen,2,2,14,14);
                        break;
                    case "circle":
                        g.DrawEllipse(pen,2,2,14,14);
                        break;
                    case "tactical":
                        g.DrawRectangle(pen,2,2,14,14);
                        g.DrawLine(pen,9,2,9,16);
                        g.DrawLine(pen,2,9,16,9);
                        break;
                    case "gear":
                        g.DrawEllipse(pen,3,3,12,12);
                        g.DrawEllipse(pen,7,7,4,4);
                        for(int i=0;i<8;i++){
                            double a=i*Math.PI/4;
                            float dx=(float)Math.Cos(a),dy=(float)Math.Sin(a);
                            g.DrawLine(pen,9+6*dx,9+6*dy,9+8*dx,9+8*dy);
                        }
                        break;
                    case "down": g.DrawLines(pen,new[]{new Point(5,7),new Point(9,11),new Point(13,7)}); break;
                    case "hide": g.DrawLine(pen,3,10,15,10); break;
                    case "floors":
                        g.DrawPolygon(pen,new[]{new Point(1,6),new Point(9,2),new Point(17,6),new Point(9,10)});
                        g.DrawLines(pen,new[]{new Point(1,11),new Point(9,15),new Point(17,11)});
                        break;
                    case "quests":
                        g.DrawRectangle(pen,3,3,12,14);
                        g.DrawLine(pen,7,1,11,1);
                        g.DrawLines(pen,new[]{new Point(6,10),new Point(8,12),new Point(12,8)});
                        break;
                    case "squad":
                        g.DrawEllipse(pen,3,2,6,6);
                        g.DrawArc(pen,1,10,10,10,180,180);
                        g.DrawArc(pen,9,3,5,5,-65,156);
                        g.DrawArc(pen,9,10,8,9,-79,79);
                        break;
                    case "focus":
                        g.DrawEllipse(pen,3,3,12,12);
                        g.DrawLine(pen,9,0,9,5); g.DrawLine(pen,9,13,9,18);
                        g.DrawLine(pen,0,9,5,9); g.DrawLine(pen,13,9,18,9);
                        break;
                    case "folder":
                        g.DrawPolygon(pen,new[]{new Point(1,4),new Point(7,4),new Point(9,6),new Point(17,6),new Point(17,15),new Point(1,15)});
                        break;
                    case "replay":
                        g.DrawArc(pen,2,2,14,14,210,300);
                        g.DrawLines(pen,new[]{new Point(2,1),new Point(2,6),new Point(6,6)});
                        g.DrawLine(pen,9,6,9,10); g.DrawLine(pen,9,10,12,11);
                        break;
                    case "search":
                        g.DrawEllipse(pen,2,2,10,10); g.DrawLine(pen,11,11,16,16);
                        break;
                }
            }
            g.Restore(state);
        }
    }

    internal sealed class InputBadge : Control
    {
        private string shortcut,caption;
        private int keyWidth;
        public InputBadge()
        {
            DoubleBuffered=true;
            TabStop=false;
            Font=Design.Strong;
            BackColor=FieldTheme.Ink;
        }
        public void Arrange(int right,int side,string binding)
        {
            shortcut=(binding??"Трей").Replace(" ","");
            caption=side<330 || (side<385 && shortcut.Length>4)?"Игра":"Сквозные клики";
            keyWidth=TextRenderer.MeasureText(shortcut,Design.Mono).Width+9;
            if(keyWidth>side-149) caption="";
            int width=TextRenderer.MeasureText(caption,Font).Width+6+keyWidth;
            Text=AccessibleName=caption+" · "+shortcut;
            SetBounds(right-width,9,width,32);
            Invalidate();
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g=e.Graphics;
            g.SmoothingMode=SmoothingMode.AntiAlias;
            var key=new Rectangle(Width-keyWidth,5,keyWidth-1,22);
            using(var shape=Design.Round(key,5))
            using(var fill=new SolidBrush(Color.FromArgb(24,50,53)))
            using(var line=new Pen(Color.FromArgb(69,117,117)))
            {
                g.FillPath(fill,shape);
                g.DrawPath(line,shape);
            }
            var flags=TextFormatFlags.VerticalCenter|TextFormatFlags.HorizontalCenter|TextFormatFlags.SingleLine;
            TextRenderer.DrawText(g,caption,Font,new Rectangle(0,0,key.X-6,Height),Design.Mist,flags);
            TextRenderer.DrawText(g,shortcut,Design.Mono,key,FieldTheme.Sand,flags);
        }
    }

    internal sealed class FieldButton : Button
    {
        public string Glyph;
        public bool Dropdown;
        private bool hot,pressed;
        private readonly Timer fade=new Timer {Interval=16};
        private int highlight;
        public FieldButton()
        {
            FlatStyle=FlatStyle.Flat;
            FlatAppearance.BorderSize=0;
            Cursor=Cursors.Hand;
            BackColor=FieldTheme.Surface;
            ForeColor=FieldTheme.Sand;
            Font=Design.Strong;
            DoubleBuffered=true;
            UseVisualStyleBackColor=false;
            fade.Tick+=delegate {
                highlight=Math.Max(0,Math.Min(100,highlight+(hot?20:-15)));
                if(highlight==0 || highlight==100) fade.Stop();
                Invalidate();
            };
        }
        protected override void OnMouseEnter(EventArgs e) {hot=true;fade.Start();base.OnMouseEnter(e);}
        protected override void OnMouseLeave(EventArgs e) {hot=false;pressed=false;fade.Start();base.OnMouseLeave(e);}
        protected override void Dispose(bool disposing)
        {
            if(disposing) fade.Dispose();
            base.Dispose(disposing);
        }
        protected override void OnMouseDown(MouseEventArgs e) {pressed=true; Invalidate(); base.OnMouseDown(e);}
        protected override void OnMouseUp(MouseEventArgs e) {pressed=false; Invalidate(); base.OnMouseUp(e);}
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g=e.Graphics;
            g.SmoothingMode=SmoothingMode.AntiAlias;
            Color panelColor=Parent==null?FieldTheme.Ink:Parent.BackColor;
            g.Clear(panelColor);
            bool primary=BackColor==Design.Amber && Enabled;
            Color fill=Enabled?BackColor:Color.FromArgb(38,45,50);
            if(pressed) fill=primary?Color.FromArgb(219,146,54):Design.Line;
            var rect=new Rectangle(0,0,Width-1,Height-1);
            if(rect.Width<2 || rect.Height<2) return;
            using(var path=Design.Round(rect,7))
            using(var grad=new LinearGradientBrush(rect,ControlPaint.Light(fill,.045f),fill,90f))
            using(var edge=new Pen(Color.FromArgb(pressed?85:18+highlight,primary?Color.White:Design.Mist)))
            {
                if(BackColor!=panelColor || pressed) g.FillPath(grad,path);
                if(highlight>0 && Enabled)
                    using(var glow=new SolidBrush(Color.FromArgb(highlight/3,Color.White))) g.FillPath(glow,path);
                if(BackColor!=panelColor || highlight>0) g.DrawPath(edge,path);
            }
            Color text=Enabled?(primary?FieldTheme.Ink:ForeColor):Color.FromArgb(130,140,148);
            bool glyph=!String.IsNullOrEmpty(Glyph);
            int width=TextRenderer.MeasureText(Text,Font,Size.Empty,TextFormatFlags.NoPadding).Width;
            int gap=glyph && Text.Length>0?7:0;
            int iconWidth=glyph?18+gap:0;
            int arrowWidth=Dropdown?20:0;
            int left=Dropdown?8:Math.Max(3,(Width-width-iconWidth)/2);
            if(glyph) Design.Glyph(g,Glyph,left,(Height-18)/2,primary?text:Enabled?Design.Amber:text);
            var line=new Rectangle(left+iconWidth,0,Math.Max(0,Width-left-iconWidth-arrowWidth-2),Height);
            TextRenderer.DrawText(g,Text,Font,line,text,TextFormatFlags.NoPadding|TextFormatFlags.VerticalCenter|
                TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix|TextFormatFlags.EndEllipsis);
            if(Dropdown) Design.Glyph(g,"down",Math.Min(Width-19,left+width+5),(Height-18)/2,Design.Amber);
            if(Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g,Rectangle.Inflate(ClientRectangle,-3,-3),text,fill);
        }
    }

    internal sealed class SizeSlider : Control
    {
        private readonly int min,max;
        private int value;
        public event Action<int> Changed;
        public SizeSlider(int min,int max,int initial)
        {
            this.min=min; this.max=max; value=initial;
            DoubleBuffered=true; Cursor=Cursors.Hand; AccessibleName="Размер миникарты";
            AccessibleRole=AccessibleRole.Slider; TabStop=true;
        }
        private void Set(int next)
        {
            int v=Math.Max(min,Math.Min(max,next));
            if(v==value) return;
            value=v;
            if(Changed!=null) Changed(value);
            Invalidate();
        }
        private void Drag(int x) {Set(min+(int)Math.Round((x-9.0)*(max-min)/(Width-18)));}
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if(e.Button==MouseButtons.Left) {Focus(); Capture=true; Drag(e.X);}
            base.OnMouseDown(e);
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            if(Capture && e.Button==MouseButtons.Left) Drag(e.X);
            base.OnMouseMove(e);
        }
        protected override bool IsInputKey(Keys key)
        {
            return key==Keys.Left || key==Keys.Right || base.IsInputKey(key);
        }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if(e.KeyCode==Keys.Left) Set(value-10);
            if(e.KeyCode==Keys.Right) Set(value+10);
            base.OnKeyDown(e);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g=e.Graphics;
            g.SmoothingMode=SmoothingMode.AntiAlias;
            int x=9+(Width-18)*(value-min)/(max-min), y=Height/2;
            Design.Box(g,new Rectangle(5,y-2,Width-10,4),Design.Line,2);
            Design.Box(g,new Rectangle(5,y-2,x-5,4),Design.Amber,2);
            using(var dot=new SolidBrush(Design.Amber)) g.FillEllipse(dot,x-7,y-7,14,14);
            if(Focused && ShowFocusCues) g.DrawEllipse(Pens.White,x-8,y-8,16,16);
        }
    }

    internal sealed class FieldSwitch : CheckBox
    {
        public FieldSwitch() {AutoSize=false; Cursor=Cursors.Hand; Font=Design.Body; DoubleBuffered=true;}
        protected override void OnPaint(PaintEventArgs e)
        {
            var g=e.Graphics; g.SmoothingMode=SmoothingMode.AntiAlias; g.Clear(BackColor);
            int y=(Height-20)/2;
            Design.Box(g,new Rectangle(Width-38,y,38,20),Checked?Design.Amber:Design.Line,10);
            g.FillEllipse(Checked?Brushes.Black:Brushes.WhiteSmoke,Width-(Checked?17:35),y+3,14,14);
            TextRenderer.DrawText(g,Text,Font,new Rectangle(0,0,Width-44,Height),ForeColor,TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine);
            if(Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g,ClientRectangle);
        }
    }
}
