using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace TarkovMinimap
{
    internal sealed class BoardRow
    {
        public string Title,Detail,Meta,Badge,Equipment;
        public bool Checked,Star,Selected;
        public Color EquipmentColor=Design.Mist;
        public Action Open,Toggle;
        public int Top,Height,Heading;
        public Color Accent=Design.Mist;
    }

    internal sealed class BoardList : ScrollableControl
    {
        private List<BoardRow> rows=new List<BoardRow>();
        private int current=-1;
        private const TextFormatFlags Wrap=TextFormatFlags.NoPadding|TextFormatFlags.WordBreak|TextFormatFlags.NoPrefix;
        public BoardList()
        {
            DoubleBuffered=true;
            AutoScroll=true;
            TabStop=true;
            AccessibleName="Список плана рейда";
            Design.DarkScrollbars(this);
            BackColor=FieldTheme.Ink;
        }
        public void SetItems(List<BoardRow> items,bool reset)
        {
            int offset=reset?0:-AutoScrollPosition.Y;
            rows=items;
            if(reset || current>=rows.Count) current=-1;
            Measure();
            AutoScrollPosition=new Point(0,offset);
        }
        private void Measure()
        {
            if(Width<130) return;
            int y=0;
            foreach(var row in rows)
            {
                var size=new Size(Width-SystemInformation.VerticalScrollBarWidth-88,16000);
                row.Top=y;
                row.Heading=TextRenderer.MeasureText(row.Title,Design.Strong,size,Wrap).Height;
                int desc=String.IsNullOrEmpty(row.Detail)?0:TextRenderer.MeasureText(row.Detail,Design.Body,size,Wrap).Height+5;
                int equipment=String.IsNullOrEmpty(row.Equipment)?0:TextRenderer.MeasureText(row.Equipment,Design.Body,size,Wrap).Height+6;
                row.Height=22+row.Heading+desc+equipment+(row.Meta==null?0:20);
                y+=row.Height+6;
            }
            AutoScrollMinSize=new Size(0,y);
            Invalidate();
        }
        protected override void OnSizeChanged(EventArgs e){base.OnSizeChanged(e);Measure();}
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g=e.Graphics;
            g.SmoothingMode=SmoothingMode.AntiAlias;
            int w=ClientSize.Width-3;
            if(w<120) return;
            for(int i=0;i<rows.Count;i++)
            {
                var row=rows[i];
                int top=row.Top+AutoScrollPosition.Y;
                if(top+row.Height<0 || top>Height) continue;
                Design.Box(g,new Rectangle(0,top,w,row.Height),row.Selected?Design.Selection:i==current?Design.Hover:FieldTheme.Surface,7);
                Color tint=row.Checked?Design.Mist:row.Accent;
                if(row.Badge=="key") Design.Glyph(g,"key",12,top+12,tint);
                else if(row.Badge!=null)
                {
                    var circle=new Rectangle(8,top+8,29,29);
                    using(var b=new SolidBrush(Color.FromArgb(32,tint))) g.FillEllipse(b,circle);
                    TextRenderer.DrawText(g,row.Badge,Design.Strong,circle,tint,TextFormatFlags.NoPadding|TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
                }
                else using(var b=new SolidBrush(tint)) g.FillEllipse(b,18,top+17,8,8);
                int y=top+10;
                if(row.Meta!=null)
                {
                    TextRenderer.DrawText(g,row.Meta,Design.Small,new Rectangle(45,y,w-84,19),tint,Wrap);
                    y+=20;
                }
                TextRenderer.DrawText(g,row.Title,Design.Strong,new Rectangle(45,y,w-84,row.Heading+3),row.Checked && !row.Star?FieldTheme.Quiet:FieldTheme.Sand,Wrap);
                y+=row.Heading+5;
                if(!String.IsNullOrEmpty(row.Detail))
                {
                    TextRenderer.DrawText(g,row.Detail,Design.Body,new Rectangle(45,y,w-84,top+row.Height-y),FieldTheme.Quiet,Wrap);
                    if(row.Equipment!=null) y+=TextRenderer.MeasureText(row.Detail,Design.Body,new Size(w-84,16000),Wrap).Height+6;
                }
                if(row.Equipment!=null)
                    TextRenderer.DrawText(g,row.Equipment,Design.Body,new Rectangle(45,y,w-84,top+row.Height-y),row.EquipmentColor,Wrap);
                if(row.Star)
                {
                    if(row.Checked)
                    {
                        using(var fill=new SolidBrush(Design.Amber)) g.FillPolygon(fill,Design.Star(w-22,top+22,10));
                    }
                    else Design.Glyph(g,"star",w-31,top+13,FieldTheme.Quiet);
                }
                else if(row.Toggle!=null)
                {
                    using(var border=new Pen(row.Checked?Design.Mist:FieldTheme.Quiet))
                    using(var path=Design.Round(new Rectangle(w-31,top+13,17,17),4)) g.DrawPath(border,path);
                    if(row.Checked) Design.Glyph(g,"check",w-31,top+12,Design.Mist);
                }
                else if(row.Open!=null) Design.Glyph(g,"focus",w-31,top+12,tint);
            }
        }
        private int Hit(int y){y-=AutoScrollPosition.Y;return rows.FindIndex(r=>r.Top<=y && y<r.Top+r.Height);}
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int next=Hit(e.Y);
            if(next!=current){current=next;Invalidate();}
            Cursor=next>=0 && (rows[next].Open!=null || rows[next].Toggle!=null)?Cursors.Hand:Cursors.Default;
        }
        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if(!Focused){current=-1;Invalidate();}
        }
        private void ActivateRow(bool mark)
        {
            if(current<0 || current>=rows.Count) return;
            var r=rows[current];
            var action=mark && r.Toggle!=null?r.Toggle:r.Open??r.Toggle;
            if(action!=null) action();
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if(e.Button!=MouseButtons.Left) return;
            Focus();current=Hit(e.Y);ActivateRow(e.X>=ClientSize.Width-43);
        }
        protected override bool IsInputKey(Keys key)
        {
            return key==Keys.Up || key==Keys.Down || key==Keys.Enter || base.IsInputKey(key);
        }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if(rows.Count==0) return;
            if(e.KeyCode==Keys.Up || e.KeyCode==Keys.Down)
            {
                current=Math.Max(0,Math.Min(rows.Count-1,current+(e.KeyCode==Keys.Up?-1:1)));
                var item=rows[current];
                if(item.Top<-AutoScrollPosition.Y || item.Top+item.Height>Height-AutoScrollPosition.Y)
                    AutoScrollPosition=new Point(0,item.Top);
                Invalidate();
            }
            else if(e.KeyCode==Keys.Enter || e.KeyCode==Keys.Space) ActivateRow(e.KeyCode==Keys.Space);
            else return;
            e.SuppressKeyPress=true;
        }
    }
}
