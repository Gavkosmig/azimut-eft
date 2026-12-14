using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace TarkovMinimap
{
    internal class MapView : Control
    {
        public MapData Map { get; private set; }
        public Fix LastFix;
        public int Zoom = 1;
        private Bitmap image;
        public bool Outside
        {
            get
            {
                if (LastFix == null || Map == null) return false;
                PointF p = Map.Position(LastFix.X, LastFix.Z);
                return p.X < 0 || p.Y < 0 || p.X > 1 || p.Y > 1;
            }
        }

        public MapView()
        {
            DoubleBuffered = true;
            BackColor = Color.FromArgb(23, 33, 37);
        }

        public void SelectMap(MapData map)
        {
            Bitmap next = LoadMapImage(map);
            if (image != null) image.Dispose();
            image = next;
            Map = map;
            LastFix = null;
            Invalidate();
        }

        protected virtual Bitmap LoadMapImage(MapData map) { return map.LoadImage(); }

        protected virtual RectangleF MapBounds()
        {
            PointF centre = LastFix != null && !Outside ? Map.Position(LastFix.X, LastFix.Z) : new PointF(.5f,.5f);
            float scale = (float)Math.Min((Width - 12) / Map.Width, (Height - 12) / Map.Height) * Zoom;
            float w = (float)Map.Width * scale, h = (float)Map.Height * scale;
            return new RectangleF(Origin(Width, w, centre.X), Origin(Height, h, centre.Y), w, h);
        }

        protected virtual void DrawMapDetails(Graphics graphics, RectangleF bounds) { }
        protected virtual void DrawInterior(Graphics graphics, RectangleF artwork) { }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (image == null) return;
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBilinear;
            bool hasMarker = LastFix != null && !Outside;
            PointF p = hasMarker ? Map.Position(LastFix.X, LastFix.Z) : new PointF(.5f,.5f);
            RectangleF bounds = MapBounds();
            float w = bounds.Width, h = bounds.Height;
            float left = bounds.Left, top = bounds.Top;
            float scale = w / (float)Map.Width;
            float fit = Math.Min(w / image.Width, h / image.Height);
            float iw = image.Width * fit, ih = image.Height * fit;
            var artwork = new RectangleF(left + (w-iw)/2, top + (h-ih)/2, iw, ih);
            g.DrawImage(image, artwork);
            DrawInterior(g, artwork);
            DrawMapDetails(g, bounds);
            if (hasMarker)
            {
                float x = left + w*p.X, y = top + h*p.Y;
                using (var halo = new SolidBrush(Color.FromArgb(65, Design.Amber)))
                using (var edge = new Pen(FieldTheme.Ink, 3) {LineJoin=LineJoin.Round})
                using (var fill = new SolidBrush(Design.Amber))
                {
                    g.FillEllipse(halo, x-14, y-14, 28, 28);
                    if(LastFix.Heading.HasValue)
                    {
                        double hAngle=LastFix.Heading.Value;
                        PointF ahead=Map.Position(LastFix.X+10*Math.Sin(hAngle),LastFix.Z+10*Math.Cos(hAngle));
                        float angle=(float)(Math.Atan2((ahead.Y-p.Y)*h,(ahead.X-p.X)*w)*180/Math.PI);
                        var markerState=g.Save();
                        g.TranslateTransform(x,y);
                        g.RotateTransform(angle);
                        var arrow=new[]{new Point(12,0),new Point(-8,8),new Point(-4,0),new Point(-8,-8)};
                        g.DrawPolygon(edge,arrow);
                        g.FillPolygon(fill,arrow);
                        g.FillPolygon(Brushes.Cornsilk,new[]{arrow[0],arrow[2],arrow[3]});
                        g.Restore(markerState);
                    }
                    else
                    {
                        g.FillEllipse(fill, x-6, y-6, 12, 12);
                        g.DrawEllipse(edge, x-6, y-6, 12, 12);
                    }
                }
            }
            float metres = .01f;
            foreach (float candidate in new float[]{.02f,.05f,.1f,.2f,.5f,1,2,5,10,20,50,100,200,500})
                if (candidate * scale <= 76) metres = candidate;
            float bar = metres * scale;
            string distance=metres<1?Math.Round(metres*100)+" см":metres+" м";
            int boxWidth=(int)Math.Max(61,bar+16);
            GraphicsState state = g.Save();
            if(CentreScale) g.TranslateTransform((Width-boxWidth)/2-10,Width<300?-12:-6);
            using (var dark = new SolidBrush(Color.FromArgb(210, 15, 23, 26)))
            {
                Design.Box(g,new Rectangle(10,Height-36,boxWidth,26),dark.Color,5);
                g.DrawString(distance, Design.Mono, Brushes.WhiteSmoke, 16, Height-35);
                g.DrawLine(Pens.WhiteSmoke, 17, Height-16, 17+bar, Height-16);
                g.DrawLine(Pens.WhiteSmoke,17,Height-19,17,Height-15);
                g.DrawLine(Pens.WhiteSmoke,17+bar,Height-19,17+bar,Height-15);
            }
            g.Restore(state);
        }

        protected virtual bool CentreScale { get { return false; } }

        private static float Origin(float window, float length, float fraction)
        {
            if (length <= window) return (window-length)/2;
            return Math.Max(window-length, Math.Min(0, window/2 - length*fraction));
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && image != null) image.Dispose();
            base.Dispose(disposing);
        }
    }
}
