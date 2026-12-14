using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;

namespace TarkovMinimap
{
    internal sealed class MapData
    {
        public string Key, Name;
        public double Left, Top, Width, Height;
        private double cos, sin;

        private PointF Rotate(double x, double z)
        {
            return new PointF((float)(x * cos - z * sin), (float)(-x * sin - z * cos));
        }

        public PointF Position(double x, double z)
        {
            PointF p = Rotate(x, z);
            return new PointF((float)((p.X - Left) / Width), (float)((p.Y - Top) / Height));
        }

        public static Stream Resource(string name)
        {
            return Assembly.GetExecutingAssembly().GetManifestResourceStream(name);
        }

        public Bitmap LoadImage()
        {
            using (Stream stream = Resource(Key + ".png"))
            using (Image original = Image.FromStream(stream))
                return new Bitmap(original);
        }

        public override string ToString() { return Name; }

        public static List<MapData> Load()
        {
            var maps = new List<MapData>();
            using (var reader = new StreamReader(Resource("catalog.txt")))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    string[] fields = line.Split('|');
                    double angle = Number(fields[1]) * Math.PI / 180;
                    var map = new MapData { Key = fields[0], Name = fields[6],
                        cos = Math.Cos(angle), sin = Math.Sin(angle) };
                    PointF a = map.Rotate(Number(fields[2]), Number(fields[3]));
                    PointF b = map.Rotate(Number(fields[4]), Number(fields[5]));
                    map.Left = Math.Min(a.X, b.X);
                    map.Top = Math.Min(a.Y, b.Y);
                    map.Width = Math.Abs(a.X - b.X);
                    map.Height = Math.Abs(a.Y - b.Y);
                    maps.Add(map);
                }
            }
            maps.Sort((a,b) => String.Compare(a.Name, b.Name, StringComparison.CurrentCulture));
            return maps;
        }

        private static double Number(string s) { return double.Parse(s, CultureInfo.InvariantCulture); }
    }

    internal sealed class Fix
    {
        public double X, Y, Z;
        public double? Heading;
        public string Filename;
        public string SourcePath;
        public DateTime TimeUtc;
        private const string N = @"[+-]?\d+(?:\.\d+)?";
        private static readonly Regex Coordinates = new Regex(
            @"^\d{4}-\d{2}-\d{2}(?:\[\d{2}-\d{2}(?:-\d{2})?\]|_\d{2}-\d{2}-\d{2})_?\s*" +
            "(?<x>" + N + @"),\s*(?<y>" + N + @"),\s*(?<z>" + N + ")" +
            @"(?:_?\s*(?<qx>" + N + @"),\s*(?<qy>" + N + @"),\s*(?<qz>" + N + @"),\s*(?<qw>" + N + ")" +
            @"(?:_" + N + @")?)?_?\s*(?:\(\d+\))?\.png$",
            RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

        public static Fix Read(string name, DateTime timeUtc)
        {
            Match match = Coordinates.Match(name);
            double x, y, z;
            if (!match.Success ||
                !double.TryParse(match.Groups["x"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out x) ||
                !double.TryParse(match.Groups["y"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out y) ||
                !double.TryParse(match.Groups["z"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out z))
                return null;
            var fix = new Fix { X = x, Y = y, Z = z, TimeUtc = timeUtc, Filename = name };
            if (match.Groups["qw"].Success)
            {
                double qx, qy, qz, qw;
                if (ReadComponent(match, "qx", out qx) && ReadComponent(match, "qy", out qy) &&
                    ReadComponent(match, "qz", out qz) && ReadComponent(match, "qw", out qw))
                {
                    // Horizontal projection of Unity's local forward vector (+Z).
                    double dx = 2 * (qx*qz + qw*qy);
                    double dz = qw*qw + qz*qz - qx*qx - qy*qy;
                    if (dx*dx + dz*dz > 1e-8) fix.Heading = Math.Atan2(dx, dz);
                }
            }
            return fix;
        }

        private static bool ReadComponent(Match match, string group, out double value)
        {
            return double.TryParse(match.Groups[group].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out value)
                && Math.Abs(value) <= 1.001;
        }
    }
}
