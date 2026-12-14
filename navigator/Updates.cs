using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Reflection;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace TarkovMinimap
{
    internal static class AppFiles
    {
        public static readonly string Root=AppDomain.CurrentDomain.BaseDirectory;
        public static readonly bool Portable=File.Exists(Path.Combine(Root,"portable.flag"));
        public static readonly bool Installed=!Portable && File.Exists(Path.Combine(Root,"installed.flag"));
        public static readonly string Profile=Portable?Path.Combine(Root,"Data"):
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"TarkovAzimut");
        public static readonly Version Version=typeof(AppFiles).Assembly.GetName().Version;
        public static string Edition { get {return Portable?"Portable":Installed?"Установленная":"Локальная сборка";} }
    }

    [DataContract]
    internal sealed class ReleaseAsset
    {
        [DataMember] public string name {get;set;}
        [DataMember] public string digest {get;set;}
        [DataMember] public long size {get;set;}
    }

    [DataContract]
    internal sealed class ReleaseInfo
    {
        [DataMember] public string tag_name {get;set;}
        [DataMember] public bool draft {get;set;}
        [DataMember] public bool prerelease {get;set;}
        [DataMember] public ReleaseAsset[] assets {get;set;}

        public static ReleaseInfo Read(Stream stream)
        {
            return (ReleaseInfo)new DataContractJsonSerializer(typeof(ReleaseInfo)).ReadObject(stream);
        }
        public ReleaseAsset FindUpdate(Version current,bool installed)
        {
            if(draft || prerelease || tag_name==null || !Regex.IsMatch(tag_name,@"\Av[0-9]+\.[0-9]+\.[0-9]+\z")) return null;
            Version next;
            if(!Version.TryParse(tag_name.Substring(1)+".0",out next) || next<=current) return null;
            string wanted=installed?"Azimut-Setup.exe":"Azimut-Portable.zip";
            if(assets!=null)
                foreach(var asset in assets)
                    if(asset.name==wanted && asset.size>0 && asset.size<=100*1024*1024 &&
                        asset.digest!=null && Regex.IsMatch(asset.digest,@"\Asha256:[0-9a-fA-F]{64}\z")) return asset;
            throw new InvalidDataException("Нет подходящей сборки с контрольной суммой.");
        }
    }

    internal sealed class Updates
    {
        private const string Api="https://api.github.com/repos/Gavkosmig/azimut-eft/releases/latest";
        private const string Download="https://github.com/Gavkosmig/azimut-eft/releases/download/";
        public string Status="Проверка ещё не выполнялась.";
        public event Action Changed;
        public bool Busy,Restart;
        public bool Ready { get {return pending!=null;} }
        private string pending,digest,tag;
        public DateTime NextCheck=DateTime.UtcNow;
        public Action Notify;

        private static HttpWebResponse Open(string url)
        {
            var uri=new Uri(url);
            for(int i=0;i<5;i++)
            {
                if(uri.Scheme!=Uri.UriSchemeHttps || !uri.IsDefaultPort ||
                    (uri.Host!="api.github.com" && uri.Host!="github.com" &&
                     uri.Host!="release-assets.githubusercontent.com" && uri.Host!="objects.githubusercontent.com"))
                    throw new InvalidDataException("Недопустимый адрес обновления.");
                var request=(HttpWebRequest)WebRequest.Create(uri);
                request.UserAgent="Azimut-EFT/"+AppFiles.Version.ToString(3);
                request.AllowAutoRedirect=false;
                request.Timeout=20000;request.ReadWriteTimeout=30000;
                var response=(HttpWebResponse)request.GetResponse();
                if(response.StatusCode==HttpStatusCode.OK) return response;
                using(response)
                {
                    if((int)response.StatusCode<300 || (int)response.StatusCode>399) break;
                    uri=new Uri(uri,response.Headers["Location"]);
                }
            }
            throw new InvalidDataException("GitHub не вернул файл.");
        }

        internal static string Hash(string file)
        {
            using(var sha=SHA256.Create())
            using(var input=File.OpenRead(file))
                return "sha256:"+BitConverter.ToString(sha.ComputeHash(input)).Replace("-","").ToLowerInvariant();
        }
        internal static void Verify(string file,string expected)
        {
            if(!String.Equals(Hash(file),expected,StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Контрольная сумма SHA-256 не совпадает.");
        }

        internal static ReleaseInfo Latest()
        {
            using(var response=Open(Api))
            using(var stream=response.GetResponseStream()) return ReleaseInfo.Read(stream);
        }

        private string Fetch()
        {
            var release=Latest();
            var asset=release.FindUpdate(AppFiles.Version,AppFiles.Installed);
            if(asset==null) return null;
            string file=Path.Combine(Path.GetTempPath(),"Azimut-"+Guid.NewGuid().ToString("N")+Path.GetExtension(asset.name));
            try
            {
                using(var response=Open(Download+release.tag_name+"/"+asset.name))
                using(var stream=response.GetResponseStream())
                using(var output=new FileStream(file,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                {
                    var buffer=new byte[65536];
                    int count;
                    while((count=stream.Read(buffer,0,buffer.Length))>0)
                    {
                        if(output.Length+count>asset.size) throw new InvalidDataException("Неверный размер файла.");
                        output.Write(buffer,0,count);
                    }
                    if(output.Length!=asset.size) throw new InvalidDataException("Неполная загрузка.");
                }
                Verify(file,asset.digest);
                digest=asset.digest;tag=release.tag_name;
                return file;
            }
            catch {TryDelete(file);throw;}
        }

        public async void Check()
        {
            if(Busy || Ready) return;
            NextCheck=DateTime.UtcNow.AddDays(1);
            Busy=true;Status="Проверяю GitHub и загружаю доступную версию…";
            if(Changed!=null) Changed();
            try
            {
                pending=await Task.Run(new Func<string>(Fetch));
                Status=Ready?"Загружена "+tag+". Установится при выходе из Азимута.":"Установлена последняя стабильная версия.";
            }
            catch(InvalidDataException ex){Status=ex.Message;}
            catch(WebException){Status="GitHub недоступен. Проверьте подключение и повторите позже.";}
            catch(Exception){Status="Не удалось проверить или загрузить обновление.";}
            finally {Busy=false;if(Changed!=null) Changed();}
            if(Ready && Notify!=null) Notify();
        }

        private static void TryDelete(string file)
        {
            try {File.Delete(file);} catch(IOException){} catch(UnauthorizedAccessException){}
        }
        internal static void ReplacePortable(string zip,string target,string version)
        {
            string stage=target+"."+Guid.NewGuid().ToString("N")+".tmp";
            try
            {
                using(var file=File.OpenRead(zip))
                using(var archive=new ZipArchive(file,ZipArchiveMode.Read))
                {
                    var entry=archive.GetEntry("Azimut.exe");
                    if(entry==null || entry.Length<1 || entry.Length>100*1024*1024) throw new InvalidDataException();
                    using(var input=entry.Open())
                    using(var output=new FileStream(stage,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                        input.CopyTo(output);
                }
                var assembly=AssemblyName.GetAssemblyName(stage);
                if(assembly.Name!="Azimut" || assembly.Version.ToString(3)!=version) throw new InvalidDataException();
                File.Replace(stage,target,target+".previous",true);
            }
            finally {TryDelete(stage);}
        }

        // Called only after the overlay, tray and secondary windows have closed.
        public void Finish()
        {
            if(!Ready) return;
            try
            {
                using(var held=File.Open(pending,FileMode.Open,FileAccess.Read,FileShare.Read))
                {
                    Verify(pending,digest);
                    if(AppFiles.Installed)
                    {
                        string dir=AppFiles.Root.TrimEnd(Path.DirectorySeparatorChar);
                        string args="/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /NOCLOSEAPPLICATIONS /DIR=\""+dir+"\"";
                        if(Restart) args+=" /AZREOPEN=1";
                        Process.Start(new ProcessStartInfo(pending,args){UseShellExecute=false});
                        pending=null;
                        return;
                    }
                    ReplacePortable(pending,Application.ExecutablePath,tag.Substring(1));
                }
                if(Restart) Process.Start(Application.ExecutablePath);
            }
            catch(Exception ex)
            {
                MessageBox.Show("Не удалось применить обновление. Скачайте выпуск с GitHub.\n"+ex.Message,
                    "Азимут",MessageBoxButtons.OK,MessageBoxIcon.Warning);
            }
            finally {if(pending!=null) TryDelete(pending);}
        }
    }
}
