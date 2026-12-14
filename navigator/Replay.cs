using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace TarkovMinimap
{
    internal sealed class ReplayTrack
    {
        public readonly Fix[] Frames;
        public readonly double[] Times;
        public readonly double[] Metres;
        public double Duration { get { return Times.Length == 0 ? 0 : Times[Times.Length-1]; } }

        public ReplayTrack(IEnumerable<Fix> frames)
        {
            Frames = frames.OrderBy(f => f.TimeUtc).ThenBy(f => f.Filename, StringComparer.OrdinalIgnoreCase).ToArray();
            Times = new double[Frames.Length];
            Metres = new double[Frames.Length];
            for (int i = 1; i < Frames.Length; i++)
            {
                Times[i] = (Frames[i].TimeUtc - Frames[0].TimeUtc).TotalSeconds;
                double dx = Frames[i].X - Frames[i-1].X, dz = Frames[i].Z - Frames[i-1].Z;
                Metres[i] = Metres[i-1] + Math.Sqrt(dx*dx + dz*dz);
            }
        }

        public int At(double time)
        {
            int lo = 0, hi = Times.Length;
            while (lo < hi)
            {
                int mid = lo + (hi-lo)/2;
                if (Times[mid] <= time) lo = mid+1;
                else hi = mid;
            }
            return Math.Max(0, lo-1);
        }

        public Fix Sample(int i, double time)
        {
            Fix a = Frames[i];
            if (time <= Times[i] || i+1 == Frames.Length) return a;
            Fix b = Frames[i+1];
            double t = (time-Times[i]) / (Times[i+1]-Times[i]);
            double? heading = null;
            if (a.Heading.HasValue && b.Heading.HasValue)
            {
                double delta = b.Heading.Value - a.Heading.Value;
                heading = a.Heading.Value + t * Math.Atan2(Math.Sin(delta), Math.Cos(delta));
            }
            return new Fix { X = a.X + t*(b.X-a.X), Y = a.Y + t*(b.Y-a.Y), Z = a.Z + t*(b.Z-a.Z), Heading = heading,
                TimeUtc = Frames[0].TimeUtc.AddSeconds(time) };
        }
    }

    internal sealed class ReplayMap : FieldMap
    {
        public ReplayTrack Track;
        public int Index;
        private static readonly Color Signal = FieldTheme.Trail;
        private PointF Pixel(double x, double z, RectangleF bounds)
        {
            PointF unit = Map.Position(x, z);
            return new PointF(bounds.Left + unit.X*bounds.Width, bounds.Top + unit.Y*bounds.Height);
        }

        protected override void DrawMapDetails(Graphics g, RectangleF bounds)
        {
            if (Track == null || LastFix == null) return;
            var marker = Pixel(LastFix.X, LastFix.Z, bounds);
            using (var traced = new Pen(Signal, 2.4f))
            using (var future = new Pen(Color.FromArgb(170, 225, 233, 234), 1.2f))
            using (var dot = new SolidBrush(Signal))
            {
                future.DashStyle = DashStyle.Dot;
                PointF prev = PointF.Empty;
                for (int i = 0; i < Track.Frames.Length; i++)
                {
                    Fix f = Track.Frames[i];
                    PointF p = Pixel(f.X, f.Z, bounds);
                    if (i > 0) g.DrawLine(i <= Index ? traced : future, prev, p);
                    g.FillEllipse(i <= Index ? dot : Brushes.WhiteSmoke, p.X-2, p.Y-2, 4, 4);
                    if (i == Index) g.DrawLine(traced, p, marker);
                    prev = p;
                }
            }
            if (!LastFix.Heading.HasValue || Outside) return;
            double heading = LastFix.Heading.Value;
            PointF ahead = Pixel(LastFix.X + Math.Sin(heading)*10, LastFix.Z + Math.Cos(heading)*10, bounds);
            float degrees = (float)(Math.Atan2(ahead.Y-marker.Y, ahead.X-marker.X)*180/Math.PI);
            var sector = new RectangleF(marker.X-40, marker.Y-40, 80, 80);
            using (var glow = new SolidBrush(Color.FromArgb(110, 255, 211, 83)))
            using (var rim = new Pen(Color.Khaki, 2))
            {
                g.FillPie(glow, sector.X, sector.Y, sector.Width, sector.Height, degrees-22, 44);
                g.DrawArc(rim, sector, degrees-22, 44);
            }
        }
    }

    internal sealed class ReplayWindow : Form
    {
        private readonly ReplayMap view = new ReplayMap();
        private readonly TrackBar scrub = new TrackBar();
        private readonly Button play, speed, previous, next, camera, zoom;
        private readonly PictureBox photo = new PictureBox { SizeMode = PictureBoxSizeMode.Zoom,
            BackColor = Color.FromArgb(12, 19, 21), Visible = false };
        private readonly Label photoMessage = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter };
        private bool showingPhoto;
        private string loadedPath;
        private readonly Label status, details;
        private readonly Timer timer = new Timer { Interval = 40 };
        private readonly Stopwatch clock = new Stopwatch();
        private readonly string folder;
        private double position, anchor;
        private int rate = 8;
        private bool movingSlider;

        public ReplayWindow(string key, string folder, IEnumerable<Fix> frames)
        {
            this.folder = folder;
            Text = "Азимут   /   Повтор рейда";
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            AutoScaleMode = AutoScaleMode.None;
            ClientSize = new Size(642, 512);
            Design.Window(this);
            BackColor = FieldTheme.Ink;
            ForeColor = FieldTheme.Sand;
            PutLabel("Чёрный ящик", 13, 6, 205, 38, 20, FieldTheme.Sand);
            var locations=MapData.Load();
            var initial=locations.Find(m=>m.Key==key) ?? locations[0];
            var maps=new FieldButton {Dropdown=true,Text=initial.Name,AccessibleName="Локация повтора"};
            maps.SetBounds(273,10,166,34);
            var choices=new ContextMenuStrip {Renderer=new FieldMenu(),Font=Design.Body};
            foreach (MapData m in locations)
            {
                MapData selected=m;
                choices.Items.Add(m.Name,null,delegate {
                    if(view.Map==selected) return;
                    SwitchMap(selected);
                    maps.Text=selected.Name;
                });
            }
            maps.Click+=delegate {choices.Show(maps,new Point(0,maps.Height));};
            maps.Disposed+=delegate {choices.Dispose();};
            Controls.Add(maps);
            ButtonAt("Открыть снимки…", 450, 10, 180, Import);
            view.SetBounds(12, 56, 618, 302);
            Controls.Add(view);
            photo.Bounds = view.Bounds;
            photo.Controls.Add(photoMessage);
            Controls.Add(photo);
            status = PutLabel("", 14, 362, 618, 26, 15, Design.Mist);
            details = PutLabel("", 14, 388, 618, 22, 12, FieldTheme.Quiet);
            scrub.Maximum = 10000;
            scrub.TickStyle = TickStyle.None;
            scrub.AccessibleName = "Время в повторе";
            scrub.AutoSize = false;
            scrub.SetBounds(10, 417, 622, 28);
            scrub.ValueChanged += delegate {
                if (movingSlider) return;
                Pause();
                Seek(view.Track.Duration * scrub.Value / scrub.Maximum);
            };
            Controls.Add(scrub);
            previous = ButtonAt("‹  Кадр", 12, 459, 85, delegate { Step(-1); });
            play = ButtonAt("Пуск", 105, 459, 126, TogglePlay);
            play.BackColor=Design.Amber;
            next = ButtonAt("Кадр  ›", 239, 459, 85, delegate { Step(1); });
            camera = ButtonAt("Камера", 337, 459, 108, ToggleCamera);
            zoom = ButtonAt("Карта 1×", 455, 459, 81, ChangeZoom);
            zoom.AccessibleName = "Масштаб карты";
            speed = ButtonAt("Темп 8×", 548, 459, 82, ChangeSpeed);
            speed.AccessibleName = "Скорость повтора";
            timer.Tick += delegate { TickPlayback(); };
            view.SelectMap(initial);
            LoadTrack(frames);
        }

        private Label PutLabel(string text, int x, int y, int w, int h, float px, Color c)
        {
            var label = new Label { Text = text, ForeColor = c, TextAlign = ContentAlignment.MiddleLeft,
                Font = new Font("Segoe UI", px, px > 13 ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel) };
            label.SetBounds(x,y,w,h);
            Controls.Add(label);
            return label;
        }

        private Button ButtonAt(string text, int x, int y, int w, Action action)
        {
            var button = new FieldButton { Text = text, FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand,
                BackColor = FieldTheme.Surface, ForeColor = FieldTheme.Sand };
            button.FlatAppearance.BorderSize = 0;
            button.SetBounds(x,y,w,34);
            button.Click += delegate { action(); };
            Controls.Add(button);
            return button;
        }

        private void SwitchMap(MapData map)
        {
            view.SelectMap(map);
            Seek(position);
        }

        private void LoadTrack(IEnumerable<Fix> frames)
        {
            Pause();
            view.Track = new ReplayTrack(frames);
            play.Enabled = speed.Enabled = scrub.Enabled = view.Track.Duration > 0;
            camera.Enabled = view.Track.Frames.Length > 0;
            loadedPath = null;
            Seek(0);
        }

        private void Import()
        {
            Pause();
            using (var dialog = new OpenFileDialog { Multiselect = true, Filter = "Снимки EFT (*.png)|*.png",
                Title = "Выбери снимки одного рейда", InitialDirectory = Directory.Exists(folder) ? folder : "" })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                var frames = ReadFiles(dialog.FileNames);
                if (frames.Count > 0) LoadTrack(frames);
                if (frames.Count != dialog.FileNames.Length)
                    MessageBox.Show(this, String.Format("Прочитано снимков с координатами: {0} из {1}.",
                        frames.Count, dialog.FileNames.Length), "Чёрный ящик");
            }
        }

        internal static List<Fix> ReadFiles(string[] paths)
        {
            var frames = new List<Fix>();
            foreach (string path in paths)
            {
                try
                {
                    var file = new FileInfo(path);
                    if (!file.Exists) continue;
                    Fix f = Fix.Read(file.Name, file.LastWriteTimeUtc);
                    if (f != null) { f.SourcePath = file.FullName; frames.Add(f); }
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            return frames;
        }

        private void ChangeZoom()
        {
            view.Zoom = view.Zoom == 8 ? 1 : view.Zoom * 2;
            zoom.Text = "Карта " + view.Zoom + "×";
            view.Invalidate();
        }

        private void ToggleCamera()
        {
            showingPhoto = !showingPhoto;
            photo.Visible = showingPhoto;
            view.Visible = !showingPhoto;
            camera.Text = showingPhoto ? "Карта" : "Камера";
            zoom.Enabled = !showingPhoto;
            loadedPath = null;
            Seek(position, view.Index);
        }

        private void UpdatePhoto()
        {
            string path = view.Track.Frames[view.Index].SourcePath;
            if (path != null && path == loadedPath) return;
            loadedPath = path;
            Image old = photo.Image;
            photo.Image = null;
            if (old != null) old.Dispose();
            photoMessage.Text = "Исходный снимок недоступен";
            photoMessage.Visible = true;
            if (String.IsNullOrEmpty(path)) return;
            try
            {
                using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (Image image = Image.FromStream(stream))
                {
                    double scale = Math.Min((double)photo.Width/image.Width, (double)photo.Height/image.Height);
                    photo.Image = new Bitmap(image, Math.Max(1,(int)(image.Width*scale)), Math.Max(1,(int)(image.Height*scale)));
                }
                photoMessage.Visible = false;
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (ArgumentException) { }
            catch (OutOfMemoryException) { } // GDI+ also reports invalid image data this way.
        }

        private void Pause()
        {
            timer.Stop();
            clock.Reset();
            play.Text = "Пуск";
        }

        private void TogglePlay()
        {
            if (clock.IsRunning) { TickPlayback(); Pause(); return; }
            if (view.Track.Duration <= 0) return;
            if (position >= view.Track.Duration) Seek(0);
            anchor = position;
            clock.Restart();
            timer.Start();
            play.Text = "Пауза";
        }

        private void TickPlayback()
        {
            Seek(anchor + clock.Elapsed.TotalSeconds * rate);
            if (position >= view.Track.Duration) Pause();
        }

        private void ChangeSpeed()
        {
            if (clock.IsRunning)
            {
                TickPlayback();
                anchor = position;
                if (clock.IsRunning) clock.Restart();
            }
            rate = rate == 1 ? 8 : rate == 8 ? 32 : 1;
            speed.Text = "Темп " + rate + "×";
        }

        private void Step(int direction)
        {
            Pause();
            int index = view.Index;
            if (direction > 0 || position == view.Track.Times[index]) index += direction;
            index = Math.Max(0, Math.Min(view.Track.Frames.Length-1, index));
            Seek(view.Track.Times[index], index);
        }

        private static string Elapsed(double seconds)
        {
            TimeSpan t = TimeSpan.FromSeconds(seconds);
            return String.Format("{0:00}:{1:00}", (int)t.TotalMinutes, t.Seconds);
        }

        private void Seek(double time, int exact = -1)
        {
            ReplayTrack track = view.Track;
            position = Math.Max(0, Math.Min(time, track.Duration));
            movingSlider = true;
            scrub.Value = track.Duration > 0 ? (int)Math.Round(scrub.Maximum * position/track.Duration) : 0;
            movingSlider = false;
            if (track.Frames.Length == 0)
            {
                view.LastFix = null;
                previous.Enabled = next.Enabled = false;
                status.Text = "Пока нет снимков рейда";
                details.Text = "Открой PNG одного рейда или вернись сюда после снимка с Mouse4.";
            }
            else
            {
                int i = exact >= 0 ? exact : track.At(position);
                view.Index = i;
                view.LastFix = track.Sample(i, position);
                previous.Enabled = position > track.Times[i] || i > 0;
                next.Enabled = i+1 < track.Frames.Length;
                bool between = position > track.Times[i];
                status.Text = String.Format("{0} / {1}     ·     {2}     ·     {3:HH:mm:ss}",
                    Elapsed(position), Elapsed(track.Duration), between ? "Между снимками" :
                    String.Format("Снимок {0} из {1}", i+1, track.Frames.Length), view.LastFix.TimeUtc.ToLocalTime());
                details.Text = view.Outside ? "Координаты вне карты. Выбери локацию этого рейда." :
                    String.Format("По прямым между снимками: {0:0} м     ·     {1}", track.Metres[track.Metres.Length-1],
                    between ? "Положение приблизительное" : "Положение при съёмке");
                if (showingPhoto)
                {
                    UpdatePhoto();
                    details.Text = String.Format("Камера   ·   Снимок {0} из {1}   ·   Снят в {2:HH:mm:ss}",
                        i+1, track.Frames.Length, track.Frames[i].TimeUtc.ToLocalTime());
                }
            }
            view.Invalidate();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                timer.Dispose();
                if (photo.Image != null) { photo.Image.Dispose(); photo.Image = null; }
            }
            base.Dispose(disposing);
        }
    }
}
