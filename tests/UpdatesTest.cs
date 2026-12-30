using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;

internal static class BuildInfo {
    public const string Version="1.0.0";
    public const string Repository="example/Pulse";
}

internal static class UpdatesTest
{
    static int checks;
    static void Assert(bool result,string name) {
        if(!result) throw new Exception("FAIL: "+name);
        checks++; Console.WriteLine("OK  "+name);
    }
    static void Reject(Action action,string name) {
        try { action(); } catch(InvalidDataException) {Assert(true,name);return;}
        throw new Exception("Accepted invalid input: "+name);
    }
    static Updates.Candidate Parse(string raw) {
        return Updates.Parse(Encoding.UTF8.GetBytes(raw));
    }
    static void Main(string[] args) {
        byte[] file=File.ReadAllBytes(args[0]);
        string sha;
        using(var hash=SHA256.Create()) sha=BitConverter.ToString(hash.ComputeHash(file)).Replace("-","").ToLowerInvariant();
        string json=@"{""tag_name"":""v1.2.1"",""prerelease"":false,""draft"":false,""assets"":[{""id"":1234567890,""name"":""Pulse.exe"",""state"":""uploaded"",""size"":"+file.Length+@", ""digest"":""sha256:"+sha+@"""}]}";
        var next=Parse(json);
        Assert(next!=null && next.Id==1234567890 && next.Version.ToString()=="1.2.1","stable release");
        Assert(!string.IsNullOrWhiteSpace(next.Notes),"fallback for empty notes");
        Assert(Parse(json.Replace("{\"tag_name\"","{\"body\":\"- **Faster**\\n- Fixed\",\"tag_name\"")).Notes
            =="•  Faster"+Environment.NewLine+"•  Fixed","display release notes");
        Assert(Parse(json.Replace("v1.2.1","v1.0.0"))==null,"skip current version");
        Assert(Parse(json.Replace("v1.2.1","v0.9.9"))==null,"no downgrade");
        Assert(Parse(json.Replace("\"prerelease\":false","\"prerelease\":true"))==null,"skip preview");
        Assert(Parse(json.Replace("\"draft\":false","\"draft\":true"))==null,"skip draft");
        Reject(()=>Parse(json.Replace("v1.2.1","v1.2.1-rc1")),"unsupported tag");
        Reject(()=>Parse(json.Replace("Pulse.exe","Other.exe")),"wrong filename");
        Reject(()=>Parse(json.Replace(sha,"bad")),"missing SHA-256");
        Assert(!Updates.Storage(new Uri("http://release-assets.githubusercontent.com/file")),"reject HTTP");
        Assert(!Updates.Storage(new Uri("https://release-assets.githubusercontent.com.example.org/test")),"reject unexpected host");
        Assert(Updates.Storage(new Uri("https://release-assets.githubusercontent.com/file")),"allow GitHub storage");
        Reject(()=>Updates.Verify(next,new byte[3]),"wrong size");
        var bad=(byte[])file.Clone(); bad[100]^=1;
        Reject(()=>Updates.Verify(next,bad),"modified bytes");
        string self=Assembly.GetExecutingAssembly().Location;
        byte[] original=File.ReadAllBytes(self);
        string config=Path.ChangeExtension(self,".ini");
        File.WriteAllText(config,"Refresh=500");
        var wrong=Parse(json.Replace("v1.2.1","v2.1.0"));
        Reject(()=>Updates.Install(wrong,file,self,p=>{}),"PE version mismatch");
        bool rollback=false;
        try { Updates.Install(next,file,self,p=>{throw new InvalidOperationException("test");}); }
        catch(InvalidOperationException) { rollback=true; }
        Assert(rollback && original.SequenceEqual(File.ReadAllBytes(self)),"launch error rolls back running EXE");
        bool restarted=false;
        Updates.Install(next,file,self,p=>restarted=File.ReadAllBytes(p).SequenceEqual(file));
        Assert(restarted && File.ReadAllBytes(self+".1.0.0.bak").SequenceEqual(original),"replace running EXE and retain backup");
        Assert(File.ReadAllText(config)=="Refresh=500","preserve settings");
        Console.WriteLine(checks+" checks passed.");
    }
}
