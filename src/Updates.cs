using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

// The repository is a build-time setting. No address is loaded from Pulse.ini.
internal static class Updates
{
    internal static readonly string Project = "https://github.com/" + BuildInfo.Repository;
    static readonly string Api = "https://api.github.com/repos/" + BuildInfo.Repository + "/releases/";
    internal static readonly Version Current = new Version(BuildInfo.Version);
    internal static bool Configured { get {return BuildInfo.Repository.Length!=0;} }
    const int Limit = 8*1024*1024;

    [DataContract]
    sealed class Release {
        [DataMember(IsRequired=true)] public string tag_name { get; set; }
        [DataMember(IsRequired=true)] public bool draft { get; set; }
        [DataMember(IsRequired=true)] public bool prerelease { get; set; }
        [DataMember] public string body { get; set; }
        [DataMember] public Asset[] assets { get; set; }
    }
    [DataContract]
    sealed class Asset {
        [DataMember] public long id { get; set; }
        [DataMember] public string name { get; set; }
        [DataMember] public string state { get; set; }
        [DataMember] public int size { get; set; }
        [DataMember] public string digest { get; set; }
    }
    internal sealed class Candidate {
        public Version Version;
        public long Id;
        public int Size;
        public string Hash;
        public string Notes;
    }

    internal static Candidate Parse(byte[] data)
    {
        Release release;
        using(var stream=new MemoryStream(data,false))
            release=(Release)new DataContractJsonSerializer(typeof(Release)).ReadObject(stream);
        if(release==null || release.draft || release.prerelease) return null;
        Version next;
        if(!Regex.IsMatch(release.tag_name ?? "",@"\Av[0-9]{1,5}\.[0-9]{1,5}\.[0-9]{1,5}\z") ||
            !Version.TryParse(release.tag_name.Substring(1),out next) || "v"+next!=release.tag_name)
            throw new InvalidDataException("Неизвестный формат версии.");
        if(next<=Current) return null;
        foreach(var asset in release.assets ?? new Asset[0]) {
            if(asset==null || asset.name!="Pulse.exe" || asset.state!="uploaded") continue;
            if(asset.id>0 && asset.size>0 && asset.size<=Limit &&
                Regex.IsMatch(asset.digest ?? "",@"\Asha256:[0-9a-fA-F]{64}\z"))
                return new Candidate { Version=next, Id=asset.id, Size=asset.size,
                    Hash=asset.digest.Substring(7), Notes=FormatNotes(release.body) };
        }
        throw new InvalidDataException("В выпуске нет Pulse.exe с контрольной суммой SHA-256.");
    }

    // Display notes as text. Never render HTML or load embedded images.
    internal static string FormatNotes(string body) {
        if(string.IsNullOrWhiteSpace(body)) return "Описание изменений не добавлено.";
        string text=body.Replace("\r\n","\n").Replace('\r','\n').Trim();
        text=Regex.Replace(text,@"[\u0000-\u0008\u000B-\u001F\u202A-\u202E\u2066-\u2069]","");
        text=Regex.Replace(text,@"(?m)^#{1,6} +","");
        text=Regex.Replace(text,@"(?m)^[-*] +","•  ");
        text=text.Replace("**","").Replace("\u0060","");
        return text.Replace("\n",Environment.NewLine);
    }

    // Only the GitHub release asset API may redirect, and only to GitHub's HTTPS storage.
    internal static bool Storage(Uri uri) {
        return uri!=null && uri.IsAbsoluteUri && uri.Scheme=="https" && uri.IsDefaultPort && uri.UserInfo=="" &&
            (uri.Host=="release-assets.githubusercontent.com" || uri.Host=="objects.githubusercontent.com");
    }
    static async Task<byte[]> Fetch(string route,bool binary) {
        if(!Configured) throw new InvalidOperationException("Сборка не связана с GitHub.");
        using(var client=new HttpClient(new HttpClientHandler { AllowAutoRedirect=false, UseCookies=false })) {
            client.Timeout=TimeSpan.FromSeconds(25);
            client.MaxResponseContentBufferSize=binary ? Limit : 1024*1024;
            client.DefaultRequestHeaders.UserAgent.ParseAdd("Pulse/"+BuildInfo.Version);
            client.DefaultRequestHeaders.Accept.ParseAdd(binary ? "application/octet-stream" : "application/vnd.github+json");
            var url=new Uri(Api+route);
            for(int i=0;i<3;i++) {
                using(var reply=await client.GetAsync(url).ConfigureAwait(false)) {
                    if(reply.StatusCode==HttpStatusCode.OK)
                        return await reply.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
                    if(binary && reply.StatusCode==HttpStatusCode.Found && Storage(reply.Headers.Location)) {
                        url=reply.Headers.Location;
                        continue;
                    }
                    if(reply.StatusCode==HttpStatusCode.NotFound) throw new IOException("Публичный выпуск не найден.");
                    throw new IOException("GitHub вернул HTTP "+(int)reply.StatusCode+".");
                }
            }
        }
        throw new IOException("Не удалось получить файл с GitHub.");
    }
    public static async Task<Candidate> Check() {
        return Parse(await Fetch("latest",false).ConfigureAwait(false));
    }
    public static Task<byte[]> Download(Candidate release) {
        return Fetch("assets/"+release.Id.ToString(System.Globalization.CultureInfo.InvariantCulture),true);
    }
    internal static void Verify(Candidate release,byte[] file) {
        if(release.Version<=Current || file.Length!=release.Size || file.Length>Limit)
            throw new InvalidDataException("Версия или размер файла не совпадают.");
        using(var sha=SHA256.Create()) {
            string hash=BitConverter.ToString(sha.ComputeHash(file)).Replace("-","");
            if(!string.Equals(hash,release.Hash,StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Контрольная сумма файла не совпадает.");
        }
    }

    // Keep the installed version intact until both the digest and PE metadata have passed.
    // The restart callback allows a failed launch to be tested without running a remote file.
    internal static void Install(Candidate release,byte[] file,string target,Action<string> restart) {
        Verify(release,file);
        string staged=target+"."+Guid.NewGuid().ToString("N")+".tmp";
        string backup=target+"."+Current+".bak";
        if(File.Exists(backup)) backup=target+"."+Guid.NewGuid().ToString("N")+".bak";
        bool created=false;
        try {
            using(var output=new FileStream(staged,FileMode.CreateNew,FileAccess.Write,FileShare.None)) {
                created=true;
                output.Write(file,0,file.Length);
            }
            var info=FileVersionInfo.GetVersionInfo(staged);
            if(info.ProductName!="Pulse" || info.CompanyName!="Vesvar" || info.FileVersion!=release.Version+".0")
                throw new InvalidDataException("Данные приложения не соответствуют выпуску.");
            File.Move(target,backup);
            try {
                File.Move(staged,target);
                try { restart(target); }
                catch { File.Move(target,staged); throw; }
            } catch {
                if(!File.Exists(target)) File.Move(backup,target);
                throw;
            }
        } finally {
            if(created && File.Exists(staged)) File.Delete(staged);
        }
    }
}
