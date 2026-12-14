using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace TarkovMinimap
{
    internal static class FieldTheme
    {
        public static readonly Color Ink = Color.FromArgb(17,22,27);
        public static readonly Color Surface = Color.FromArgb(31,39,46);
        public static readonly Color Sand = Color.FromArgb(241,243,244);
        public static readonly Color Quiet = Color.FromArgb(167,183,193);
        public static readonly Color Brass = Color.FromArgb(80,96,106);
        public static readonly Color Trail = Color.FromArgb(98,215,202);
    }

    internal class FieldMap : MapView
    {
        public FieldMap() { BackColor = FieldTheme.Ink; }

        protected override Bitmap LoadMapImage(MapData map)
        {
            using (Bitmap source = map.LoadImage())
            using (var attributes = new ImageAttributes())
            {
                // Keep the terrain muted so the navigation overlays stand out.
                attributes.SetColorMatrix(new ColorMatrix(new float[][] {
                    new float[]{.58f,.16f,.15f,0,0}, new float[]{.26f,.64f,.34f,0,0},
                    new float[]{.045f,.09f,.47f,0,0}, new float[]{0,0,0,1,0},
                    new float[]{.006f,.025f,.038f,0,1} }));
                var sheet = new Bitmap(source.Width,source.Height,PixelFormat.Format32bppPArgb);
                using (Graphics g = Graphics.FromImage(sheet))
                    g.DrawImage(source,new Rectangle(0,0,sheet.Width,sheet.Height),0,0,
                        source.Width,source.Height,GraphicsUnit.Pixel,attributes);
                return sheet;
            }
        }
    }

    internal sealed class FieldMenu : ToolStripProfessionalRenderer
    {
        internal FieldMenu() : base(new Colors()) { RoundedEdges=false; }
        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor=e.Item.Enabled ? FieldTheme.Sand : FieldTheme.Quiet;
            base.OnRenderItemText(e);
        }
        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            e.ArrowColor=FieldTheme.Sand; base.OnRenderArrow(e);
        }
        private sealed class Colors : ProfessionalColorTable
        {
            public override Color ToolStripDropDownBackground { get { return FieldTheme.Ink; } }
            public override Color MenuItemSelected { get { return FieldTheme.Surface; } }
            public override Color MenuItemBorder { get { return FieldTheme.Brass; } }
            public override Color MenuBorder { get { return FieldTheme.Brass; } }
            public override Color ImageMarginGradientBegin { get { return FieldTheme.Surface; } }
            public override Color ImageMarginGradientMiddle { get { return FieldTheme.Surface; } }
            public override Color ImageMarginGradientEnd { get { return FieldTheme.Surface; } }
            public override Color CheckBackground { get { return FieldTheme.Brass; } }
            public override Color SeparatorDark { get { return FieldTheme.Surface; } }
            public override Color SeparatorLight { get { return FieldTheme.Ink; } }
        }
    }
}
