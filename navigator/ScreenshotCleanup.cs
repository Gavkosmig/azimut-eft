using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace TarkovMinimap
{
    internal static class ScreenshotCleanup
    {
        private static bool IsShot(FileInfo file)
        {
            return file.Exists && (file.Attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint))==0
                && Fix.Read(file.Name,file.LastWriteTimeUtc)!=null;
        }

        internal static List<FileInfo> Scan(string path)
        {
            var folder=new DirectoryInfo(path);
            if(!folder.Exists) throw new DirectoryNotFoundException("Проверьте папку снимков в настройках.");
            if((folder.Attributes & FileAttributes.ReparsePoint)!=0 || folder.FullName.StartsWith(@"\\") ||
                new DriveInfo(folder.Root.FullName).DriveType!=DriveType.Fixed)
                throw new IOException("Для очистки выберите обычную папку на локальном диске.");
            return folder.EnumerateFiles("*.png",SearchOption.TopDirectoryOnly).Where(IsShot).ToList();
        }

        internal static bool Unchanged(FileInfo original)
        {
            var current=new FileInfo(original.FullName);
            return IsShot(current) && current.Length==original.Length &&
                current.LastWriteTimeUtc==original.LastWriteTimeUtc && current.CreationTimeUtc==original.CreationTimeUtc;
        }

        public static void Confirm(Form owner,string path)
        {
            const string title="Азимут   /   Очистка снимков";
            try
            {
                var files=Scan(path);
                if(files.Count==0)
                {
                    MessageBox.Show(owner,"Снимков EFT с координатами не найдено.\n\n"+path,title);
                    return;
                }
                string text="Убрать все снимки EFT с координатами ("+files.Count+") из папки?\n\n"+path+
                    "\n\nСнимки отправятся в корзину Windows. Если проверка корзины не пройдёт, они переместятся в подпапку «Корзина Азимута»."+
                    "\n\nДругие изображения и подпапки останутся на месте. Снимки станут недоступны в «Чёрном ящике».";
                if(MessageBox.Show(owner,text,title,MessageBoxButtons.YesNo,MessageBoxIcon.Warning,
                    MessageBoxDefaultButton.Button2)!=DialogResult.Yes) return;
                string archive;
                int moved=Remove(owner.Handle,files,out archive);
                if(archive!=null)
                {
                    if(MessageBox.Show(owner,"Корзина Windows не прошла проверку. Перенесено в локальную корзину: "+
                        moved+" из "+files.Count+". Место на диске не освобождено.\n\n"+archive+
                        "\n\nОткрыть папку?",title,MessageBoxButtons.YesNo,MessageBoxIcon.Information)==DialogResult.Yes)
                        Process.Start("explorer.exe","\""+archive+"\"");
                    return;
                }
                MessageBox.Show(owner,"Перемещено в корзину: "+moved+" из "+files.Count+"."+
                    (moved==files.Count?"":"\nЧасть снимков пропущена. Проверьте папку."),title);
            }
            catch(Exception e)
            {
                MessageBox.Show(owner,"Очистка не завершена. "+e.Message,title,MessageBoxButtons.OK,MessageBoxIcon.Warning);
            }
        }

        internal static int Remove(IntPtr owner,List<FileInfo> files,out string archive)
        {
            archive=null;
            if(files.Count==0) return 0;
            string path=files[0].DirectoryName;
            bool recycle=CanRecycle(owner,path);
            var names=files.Where(Unchanged).Select(f=>f.FullName).ToList();
            if(names.Count==0) return 0;
            if(recycle)
            {
                Recycle(owner,names);
                return names.Count(name=>!File.Exists(name));
            }
            var root=Directory.CreateDirectory(Path.Combine(path,"Корзина Азимута"));
            if((root.Attributes & FileAttributes.ReparsePoint)!=0) throw new IOException("Локальная корзина является ссылкой.");
            archive=Directory.CreateDirectory(Path.Combine(root.FullName,DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss-fff"))).FullName;
            int moved=0;
            foreach(var name in names)
            {
                try {File.Move(name,Path.Combine(archive,Path.GetFileName(name)));moved++;}
                catch(IOException) {}
                catch(UnauthorizedAccessException) {}
            }
            return moved;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct BinInfo { public int Size; public long Bytes,Items; }
        [DllImport("shell32.dll",CharSet=CharSet.Unicode)]
        private static extern int SHQueryRecycleBin(string root,ref BinInfo info);

        // Shell success alone can mean permanent deletion when recycling is
        // disabled. Test this volume with an expendable file before the batch.
        private static bool CanRecycle(IntPtr owner,string path)
        {
            string root=Path.GetPathRoot(path);
            var bin=new BinInfo {Size=Marshal.SizeOf(typeof(BinInfo))};
            if(SHQueryRecycleBin(root,ref bin)!=0) return false;
            long before=bin.Items;
            string probe=Path.Combine(path,"Azimut-"+Guid.NewGuid().ToString("N")+".tmp");
            try
            {
                using(var stream=new FileStream(probe,FileMode.CreateNew,FileAccess.Write)) stream.WriteByte(1);
                Recycle(owner,new[]{probe});
                return !File.Exists(probe) && SHQueryRecycleBin(root,ref bin)==0 && bin.Items>before;
            }
            catch(COMException) {return false;}
            catch(IOException) {return false;}
            catch(UnauthorizedAccessException) {return false;}
        }

        private static void Recycle(IntPtr owner,IEnumerable<string> names)
        {
            var operation=(IFileOperation)Activator.CreateInstance(Type.GetTypeFromCLSID(
                new Guid("3AD05575-8857-4850-9277-11B85BDB8E09"),true));
            try
            {
                const uint AllowUndo=0x40,RecycleOnDelete=0x80000,WarnPermanent=0x4000;
                operation.SetOwnerWindow(owner);
                operation.SetOperationFlags(AllowUndo|RecycleOnDelete|WarnPermanent);
                foreach(string name in names)
                {
                    Guid iid=new Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE");
                    IntPtr item;
                    SHCreateItemFromParsingName(name,IntPtr.Zero,ref iid,out item);
                    try {operation.DeleteItem(item,IntPtr.Zero);}
                    finally {Marshal.Release(item);}
                }
                operation.PerformOperations();
            }
            finally {Marshal.ReleaseComObject(operation);}
        }

        [DllImport("shell32.dll",CharSet=CharSet.Unicode,ExactSpelling=true,PreserveSig=false)]
        private static extern void SHCreateItemFromParsingName(string path,IntPtr bind,ref Guid iid,out IntPtr item);

        [ComImport,Guid("947AAB5F-0A5C-4C13-B4D6-4BF7836FC9F8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IFileOperation
        {
            // Unused entries preserve the native vtable order.
            void Advise(); void Unadvise();
            void SetOperationFlags(uint flags);
            void SetProgressMessage(); void SetProgressDialog(); void SetProperties();
            void SetOwnerWindow(IntPtr owner);
            void ApplyPropertiesToItem(); void ApplyPropertiesToItems();
            void RenameItem(); void RenameItems(); void MoveItem(); void MoveItems();
            void CopyItem(); void CopyItems();
            void DeleteItem(IntPtr item,IntPtr sink);
            void DeleteItems(); void NewItem();
            void PerformOperations();
        }
    }
}
