using System;
using System.IO;
using System.Windows.Forms;

namespace TarkovMinimap
{
    internal sealed class ScreenshotFeed : IDisposable
    {
        private readonly Control owner;
        private readonly Action<Fix> receive;
        private FileSystemWatcher watcher;
        private DateTime since;
        private DateTime latest;
        private string lastPath;
        public string Folder { get; private set; }
        public string Problem { get; private set; }

        public ScreenshotFeed(Control owner, Action<Fix> receive)
        {
            this.owner = owner;
            this.receive = receive;
        }

        public void Reset(string folder)
        {
            Dispose();
            Folder = folder;
            since = latest = DateTime.UtcNow;
            lastPath = null;
            Check();
        }

        public void Check()
        {
            if (!Directory.Exists(Folder))
            {
                Dispose();
                Problem = "Жду папку снимков EFT. Можно выбрать её вручную.";
                return;
            }
            if (watcher != null) return;
            try
            {
                watcher = new FileSystemWatcher(Folder, "*.png");
                watcher.NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite;
                watcher.SynchronizingObject = owner;
                watcher.Created += NewFile;
                watcher.Changed += NewFile;
                watcher.Renamed += NewFile;
                watcher.Error += delegate(object sender, ErrorEventArgs args) {
                    if (sender == watcher) Dispose();
                };
                watcher.EnableRaisingEvents = true;
                // Recover the first shot even when EFT has just created the folder.
                foreach (string path in Directory.EnumerateFiles(Folder, "*.png")) Accept(path);
                Problem = null;
            }
            catch (IOException) { Retry(); }
            catch (UnauthorizedAccessException) { Retry(); }
        }

        private void NewFile(object sender, FileSystemEventArgs args)
        {
            if (sender == watcher) Accept(args.FullPath);
        }

        private void Accept(string path)
        {
            try
            {
                DateTime time = File.GetLastWriteTimeUtc(path);
                if (time < since || time < latest || (time == latest && path == lastPath)) return;
                Fix fix = Fix.Read(Path.GetFileName(path), time);
                if (fix == null) return;
                fix.SourcePath = path;
                latest = time;
                lastPath = path;
                receive(fix);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        private void Retry()
        {
            Dispose();
            Problem = "Не удалось прочитать папку. Проверьте путь к снимкам.";
        }

        public void Dispose()
        {
            if (watcher != null) watcher.Dispose();
            watcher = null;
        }
    }
}
