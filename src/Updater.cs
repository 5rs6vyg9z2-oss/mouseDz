using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace MouseDz {
[DataContract] sealed class ReleaseAsset {
    [DataMember(Name="name")] public string Name {get;set;}
    [DataMember(Name="browser_download_url")] public string Url {get;set;}
    [DataMember(Name="digest")] public string Digest {get;set;}
    [DataMember(Name="size")] public long Size {get;set;}
}
[DataContract] sealed class ReleaseInfo {
    [DataMember(Name="tag_name")] public string Tag {get;set;}
    [DataMember(Name="draft")] public bool Draft {get;set;}
    [DataMember(Name="assets")] public ReleaseAsset[] Assets {get;set;}
}
[DataContract] sealed class UpdatePlan {
    [DataMember] public string Target, Digest, Version;
    [DataMember] public int Parent;
}
sealed class UpdatePackage {
    public string PlanPath, HelperPath, Version;
}
static class Updater {
    public const string CurrentVersion="0.3.15";
    public const string Repository="5rs6vyg9z2-oss/mouseDz";
    const int MaxAsset=15*1024*1024;
    static int checking;
    static string readyFile;
    static string Cache {get{return Path.Combine(Identity.Folder,"updates");}}

    sealed class RateLimited : IOException {
        public readonly DateTime RetryAt;
        public RateLimited(DateTime retryAt) : base("O GitHub limitou as consultas. Uma nova tentativa foi agendada.") {
            RetryAt = retryAt;
        }
    }

    internal static DateTime RetryAt(WebHeaderCollection headers, DateTime now) {
        long seconds;
        DateTime date;
        string wait = headers["Retry-After"];
        if (long.TryParse(wait, out seconds)) return now.AddSeconds(Math.Min(86400, Math.Max(1, seconds)));
        if (DateTime.TryParse(wait, System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.AdjustToUniversal, out date))
            return date > now ? date : now.AddSeconds(1);
        if (headers["X-RateLimit-Remaining"] == "0" && long.TryParse(headers["X-RateLimit-Reset"], out seconds)) {
            try {
                date = DateTimeOffset.FromUnixTimeSeconds(seconds).UtcDateTime.AddSeconds(1);
                return date > now ? date : now.AddSeconds(1);
            } catch (ArgumentOutOfRangeException) {}
        }
        return now.AddMinutes(1);
    }

    static void Report(Action<string> status, string message) {
        try {
            Directory.CreateDirectory(Identity.Folder);
            string line = message.Replace('\r', ' ').Replace('\n', ' ');
            File.WriteAllText(Path.Combine(Identity.Folder, "update-status.txt"),
                DateTime.UtcNow.ToString("o") + " · " + CurrentVersion + " · " + line.Substring(0, Math.Min(360, line.Length)));
        } catch (IOException) {} catch (UnauthorizedAccessException) {}
        status(message);
    }
    public static Version ParseVersion(string value) {
        Version v;string raw=(value??"").TrimStart('v');string[] parts=raw.Split('.');
        if(parts.Length!=3)return null;
        foreach(string part in parts){if(part.Length==0)return null;foreach(char c in part)if(c<'0'||c>'9')return null;}
        return Version.TryParse(raw,out v)?v:null;
    }
    public static bool ValidAsset(ReleaseAsset a) {
        if(a==null || a.Name!="mouseDz.exe" || a.Size<1024 || a.Size>MaxAsset || string.IsNullOrEmpty(a.Url) || string.IsNullOrEmpty(a.Digest))return false;
        Uri uri;if(!Uri.TryCreate(a.Url,UriKind.Absolute,out uri) || uri.Scheme!="https" || uri.Host!="github.com" || !uri.IsDefaultPort || !uri.AbsolutePath.StartsWith("/"+Repository+"/releases/download/",StringComparison.Ordinal) || !uri.AbsolutePath.EndsWith("/mouseDz.exe",StringComparison.Ordinal) || uri.Query!="" || uri.Fragment!="" || uri.UserInfo!="")return false;
        return a.Digest.StartsWith("sha256:",StringComparison.Ordinal) && Identity.Valid(a.Digest.Substring(7).ToUpperInvariant());
    }
    internal static Uri ResolveRedirect(Uri current, string location) {
        Uri next;
        if (current == null || String.IsNullOrWhiteSpace(location) ||
            !Uri.TryCreate(current, location, out next) ||
            next.Scheme != Uri.UriSchemeHttps || !next.IsDefaultPort ||
            !String.IsNullOrEmpty(next.UserInfo))
            throw new IOException("Redirecionamento inseguro.");
        return next;
    }
    static byte[] Download(string url, int limit) {
        ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
        Uri current;
        if (!Uri.TryCreate(url, UriKind.Absolute, out current) ||
            current.Scheme != Uri.UriSchemeHttps || !current.IsDefaultPort ||
            !String.IsNullOrEmpty(current.UserInfo))
            throw new IOException("URL de download invalida.");
        for (int redirects = 0; redirects <= 5; redirects++) {
            var request = (HttpWebRequest)WebRequest.Create(current);
            request.UserAgent = "mouseDz/" + CurrentVersion;
            request.Timeout = 15000;
            request.ReadWriteTimeout = 15000;
            request.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            request.AllowAutoRedirect = false;
            request.CachePolicy = new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.Reload);
            HttpWebResponse opened;
            try { opened = (HttpWebResponse)request.GetResponse(); }
            catch (WebException error) {
                var failed = error.Response as HttpWebResponse;
                if (failed != null) {
                    using (failed) {
                        int status = (int)failed.StatusCode;
                        if (current.Host == "api.github.com" && (status == 403 || status == 429))
                            throw new RateLimited(RetryAt(failed.Headers, DateTime.UtcNow));
                    }
                }
                throw;
            }
            using (var response = opened) {
                int status = (int)response.StatusCode;
                if (status >= 300 && status < 400) {
                    if (redirects == 5) throw new IOException("Redirecionamentos demais.");
                    current = ResolveRedirect(current, response.Headers[HttpResponseHeader.Location]);
                    continue;
                }
                if (response.ContentLength > limit) throw new IOException("Arquivo maior que o limite permitido.");
                using (var input = response.GetResponseStream())
                using (var output = new MemoryStream()) {
                    byte[] buffer = new byte[8192];
                    int read;
                    while ((read = input.Read(buffer, 0, buffer.Length)) > 0) {
                        if (output.Length + read > limit) throw new IOException("Download excedeu o limite.");
                        output.Write(buffer, 0, read);
                    }
                    return output.ToArray();
                }
            }
        }
        throw new IOException("Redirecionamentos demais.");
    }
    static string Digest(byte[] data){using(var sha=SHA256.Create())return "sha256:"+BitConverter.ToString(sha.ComputeHash(data)).Replace("-","").ToLowerInvariant();}
    static T ReadJson<T>(byte[] data){using(var stream=new MemoryStream(data))return (T)new DataContractJsonSerializer(typeof(T)).ReadObject(stream);}
    static byte[] WriteJson<T>(T value){using(var stream=new MemoryStream()){new DataContractJsonSerializer(typeof(T)).WriteObject(stream,value);return stream.ToArray();}}
    public static ReleaseAsset FindRelease(ReleaseInfo[] releases,out Version latest) {
        ReleaseAsset asset=null;latest=ParseVersion(CurrentVersion);
        if(releases!=null)foreach(var release in releases){if(release==null)continue;var version=ParseVersion(release.Tag);if(release.Draft || version==null || version<=latest || release.Assets==null)continue;foreach(var candidate in release.Assets)if(ValidAsset(candidate)){latest=version;asset=candidate;break;}}
        return asset;
    }
    public static void Check(Action<string> status, Action<UpdatePackage> ready, Action<bool, DateTime?> retry) {
        if(Interlocked.Exchange(ref checking,1)!=0)return;
        new Thread(()=>{
            try{
                status("Buscando atualizações...");
                var releases=ReadJson<ReleaseInfo[]>(Download("https://api.github.com/repos/"+Repository+"/releases?per_page=10",2*1024*1024));
                Version latest;ReleaseAsset asset=FindRelease(releases,out latest);
                if(asset==null){Report(status,"Nenhuma nova versão C# encontrada.");retry(false,null);return;}
                string attempt=Path.Combine(Identity.Folder,"update-attempt.txt");
                if(File.Exists(attempt) && new FileInfo(attempt).Length<128 && File.ReadAllText(attempt)==latest.ToString() && DateTime.UtcNow-File.GetLastWriteTimeUtc(attempt)<TimeSpan.FromHours(24)){status("A última tentativa de atualização não concluiu. Tente novamente amanhã ou baixe a versão no GitHub.");return;}
                Report(status,"Baixando mouseDz "+latest+" do GitHub...");byte[] data=Download(asset.Url,MaxAsset);
                if(data.LongLength!=asset.Size || Digest(data)!=asset.Digest.ToLowerInvariant())throw new IOException("O arquivo não passou na verificação de integridade.");
                if(data[0]!='M'||data[1]!='Z')throw new IOException("Executável inválido.");
                string stage=Path.Combine(Cache,Guid.NewGuid().ToString("N"));Directory.CreateDirectory(stage);
                string helper=Path.Combine(stage,"mouseDz.Update.exe");File.WriteAllBytes(helper,data);
                var plan=new UpdatePlan{Target=Application.ExecutablePath,Parent=Process.GetCurrentProcess().Id,Digest=asset.Digest.ToLowerInvariant(),Version=latest.ToString()};
                string path=Path.Combine(stage,"plan.dpapi");File.WriteAllBytes(path,ProtectedData.Protect(WriteJson(plan),null,DataProtectionScope.CurrentUser));
                Report(status,"Pacote "+latest+" verificado. Aguardando instalação.");
                ready(new UpdatePackage{PlanPath=path,HelperPath=helper,Version=latest.ToString()});
            }catch(RateLimited e){Report(status,e.Message);retry(true,e.RetryAt);}
            catch(Exception e){Report(status,"Não foi possível verificar/baixar a atualização: "+e.Message);retry(true,null);}
            finally{Interlocked.Exchange(ref checking,0);}
        }){IsBackground=true}.Start();
    }
    public static bool InsideCache(string path) {
        try{return Path.GetFullPath(path).StartsWith(Path.GetFullPath(Cache)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase);}catch{return false;}
    }
    public static void Install(UpdatePackage package) {
        if(!InsideCache(package.PlanPath)||!InsideCache(package.HelperPath))throw new IOException("Pasta de atualização inválida.");
        Directory.CreateDirectory(Identity.Folder);File.WriteAllText(Path.Combine(Identity.Folder,"update-attempt.txt"),package.Version);
        Process.Start(new ProcessStartInfo(package.HelperPath,"--apply-update \""+package.PlanPath+"\""){UseShellExecute=false,CreateNoWindow=true});
    }
    public static bool HandleArguments(string[] args) {
        if(args.Length==2 && args[0]=="--apply-update"){Apply(args[1]);return true;}
        if(args.Length==2 && args[0]=="--updated" && InsideCache(args[1]) && Path.GetFileName(args[1])=="ready.txt")readyFile=args[1];
        return false;
    }
    public static void MarkReady(){if(readyFile!=null)try{File.WriteAllText(readyFile,CurrentVersion);}catch(IOException){}catch(UnauthorizedAccessException){}}
    static void Apply(string path) {
        string stage=null,backup=null;UpdatePlan plan=null;bool copied=false;Process child=null;
        try{
            if(!InsideCache(path)||Path.GetFileName(path)!="plan.dpapi" || new FileInfo(path).Length>8192)throw new IOException("Plano inválido.");
            stage=Path.GetDirectoryName(Path.GetFullPath(path));
            if(!string.Equals(Path.GetDirectoryName(Application.ExecutablePath),stage,StringComparison.OrdinalIgnoreCase))throw new IOException("Executável de atualização fora da pasta prevista.");
            plan=ReadJson<UpdatePlan>(ProtectedData.Unprotect(File.ReadAllBytes(path),null,DataProtectionScope.CurrentUser));
            if(ParseVersion(plan.Version)==null || plan.Version!=CurrentVersion || !Path.IsPathRooted(plan.Target) || Path.GetExtension(plan.Target).ToLowerInvariant()!=".exe" || InsideCache(plan.Target))throw new IOException("Destino ou versão inválida.");
            if(Digest(File.ReadAllBytes(Application.ExecutablePath))!=plan.Digest)throw new IOException("O executável foi alterado após o download.");
            Process parent=null;try{parent=Process.GetProcessById(plan.Parent);}catch(ArgumentException){}
            if(parent!=null){using(parent){if(!string.Equals(parent.MainModule.FileName,plan.Target,StringComparison.OrdinalIgnoreCase))throw new IOException("Processo de origem inesperado.");if(!parent.WaitForExit(20000))throw new IOException("O mouseDz ainda está sendo encerrado.");}}
            backup=Path.Combine(stage,"previous.exe");File.Copy(plan.Target,backup,false);File.Copy(Application.ExecutablePath,plan.Target,true);copied=true;
            string marker=Path.Combine(stage,"ready.txt");
            child=Process.Start(new ProcessStartInfo(plan.Target,"--updated \""+marker+"\""){WorkingDirectory=Path.GetDirectoryName(plan.Target),UseShellExecute=true});
            for(int i=0;i<300;i++){if(File.Exists(marker)&&File.ReadAllText(marker)==CurrentVersion){File.WriteAllText(Path.Combine(Identity.Folder,"update-result.txt"),"Atualizado para "+CurrentVersion);return;}if(child!=null&&child.HasExited)break;Thread.Sleep(100);}
            throw new IOException("A nova versão não confirmou que abriu.");
        }catch(Exception e){
            try{
                File.WriteAllText(Path.Combine(Identity.Folder,"update-result.txt"),"Falha: "+e.Message);
                if(copied && plan!=null && backup!=null){
                    if(child!=null&&!child.HasExited){child.CloseMainWindow();if(!child.WaitForExit(5000))return;}
                    File.Copy(backup,plan.Target,true);Process.Start(new ProcessStartInfo(plan.Target){WorkingDirectory=Path.GetDirectoryName(plan.Target),UseShellExecute=true});
                }
            }catch{}
        }
    }
}
}
