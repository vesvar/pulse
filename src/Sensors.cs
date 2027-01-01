using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using Microsoft.Win32;

enum Kind { Cpu, Ram, Gpu, Disk, Net }
sealed class Row
{
    public readonly Kind Type;
    public readonly string Name, Detail, Value, Key;
    public readonly int Index;
    public readonly double Load;
    public Row(Kind type, string name, string detail, double load, string value = null, int index = 0)
    {
        Type=type; Name=name; Detail=detail;
        Index=index;
        Key=type==Kind.Disk || type==Kind.Gpu ? type+"_"+index : type.ToString();
        Load=Math.Max(0,Math.Min(100,load));
        Value=value ?? (double.IsNaN(Load) ? "—" : Load.ToString("0")+"%");
    }
    public string Caption(bool privateMode) {
        if(!privateMode) return Name;
        if(Type==Kind.Gpu) return "ГП "+(Index+1);
        if(Type==Kind.Disk) return "Диск "+(Index+1);
        if(Type==Kind.Net) return "Сеть";
        return Name;
    }
    public string Info(bool privateMode) {
        return privateMode && Type==Kind.Ram ? "" : Detail;
    }
    public override string ToString() { return Name+"   "+Detail+"   "+Value; }
}

sealed class Sensors : IDisposable
{
    [StructLayout(LayoutKind.Sequential)] struct Memory
    {
        public uint size, load;
        public ulong total, free, page, pageFree, virt, virtFree, extended;
    }
    [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref Memory m);
    [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
    long prevIdle, prevTotal;
    readonly Counters pdh=new Counters();
    ProcessStats processes;
    public void TrackProcesses(bool enabled) {
        if(enabled==(processes!=null)) return;
        pdh.ProcessCounters(enabled);
        if(processes!=null) processes.Clear();
        processes=enabled ? new ProcessStats() : null;
    }
    public ReplayFrame Frame(List<Row> rows,double time) {
        return ReplayFrame.Capture(time,DateTime.Now,rows,processes,cards);
    }
    readonly List<Gpu> cards=Gpu.Find();
    readonly Dictionary<string,Gpu> byId = new Dictionary<string,Gpu>(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string,long[]> netBytes = new Dictionary<string,long[]>();
    readonly Stopwatch watch=Stopwatch.StartNew();
    double prevTime;
    readonly double baseMHz;
    const double GiB=1073741824.0;

    public Sensors()
    {
        foreach (var card in cards) byId[card.Id]=card;
        baseMHz=Convert.ToDouble(Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0","~MHz",0));
        CpuLoad();
        Network();
        pdh.Collect();
    }
    double CpuLoad()
    {
        long idle,kernel,user;
        if(!GetSystemTimes(out idle,out kernel,out user)) return double.NaN;
        long total=kernel+user, delta=total-prevTotal;
        double load=delta>0 ? 100.0*(1.0-(idle-prevIdle)/(double)delta) : double.NaN;
        prevTotal=total; prevIdle=idle;
        return load;
    }
    static string GHz(double frequency) { return frequency.ToString("0.00")+" ГГц"; }

    void AddEngine(string key,double value)
    {
        // Sum process activity per physical engine, then take the busiest engine.
        if (double.IsNaN(value)) return;
        int pos=key.IndexOf("_luid_",StringComparison.Ordinal);
        if(pos<0 || key.Length<pos+27) return;
        Gpu gpu;
        if (!byId.TryGetValue(key.Substring(pos+6,21),out gpu)) return;
        int index=key.IndexOf("_eng_",pos+27,StringComparison.Ordinal);
        if(index<0) return;
        int engine=0;
        for(int i=index+5;i<key.Length && key[i]>='0' && key[i]<='9';i++) engine=engine*10+key[i]-'0';
        double sum;
        gpu.Engines.TryGetValue(engine,out sum);
        gpu.Engines[engine]=sum+value;
        if(processes!=null && value>0 && key.StartsWith("pid_",StringComparison.Ordinal) && pos>4) {
            int pid;
            if(int.TryParse(key.Substring(4,pos-4),out pid))
                processes.AddGpu(cards.IndexOf(gpu),engine,pid,value);
        }
    }
    static string Rate(double perSec)
    {
        if (double.IsNaN(perSec)) return "—";
        double mb=perSec/1048576.0;
        return mb>=1024 ? (mb/1024).ToString("0.00")+" ГБ/с" :
               mb>=1 ? mb.ToString(mb>=100?"0":"0.0")+" МБ/с" :
               perSec>=1024 ? (perSec/1024).ToString("0")+" КБ/с" :
               perSec>=1 ? perSec.ToString("0")+" Б/с" : "0 КБ/с";
    }
    Row Network()
    {
        double now=watch.Elapsed.TotalSeconds, dt=now-prevTime;
        prevTime=now;
        long down=0,up=0;
        bool wifi=false,lan=false,valid=false;
        var active=new HashSet<string>();
        try {
            foreach(var nic in NetworkInterface.GetAllNetworkInterfaces()) {
                if(nic.OperationalStatus!=OperationalStatus.Up) continue;
                bool wireless=nic.NetworkInterfaceType==NetworkInterfaceType.Wireless80211;
                if(!wireless && nic.NetworkInterfaceType!=NetworkInterfaceType.Ethernet &&
                    nic.NetworkInterfaceType!=NetworkInterfaceType.GigabitEthernet) continue;
                try {
                    var s=nic.GetIPStatistics();
                    long[] old;
                    if(netBytes.TryGetValue(nic.Id,out old)) {
                        down+=Math.Max(0,s.BytesReceived-old[0]);
                        up+=Math.Max(0,s.BytesSent-old[1]); valid=true;
                    }
                    active.Add(nic.Id);
                    netBytes[nic.Id]=new long[]{s.BytesReceived,s.BytesSent};
                    wifi|=wireless; lan|=!wireless;
                } catch(NetworkInformationException) {}
            }
            foreach(string k in netBytes.Keys.ToArray()) if(!active.Contains(k)) netBytes.Remove(k);
        } catch(NetworkInformationException) {}
        string label=wifi && !lan ? "Wi-Fi" : lan && !wifi ? "LAN" : "Сеть";
        if (!wifi && !lan) return new Row(Kind.Net,label,"",double.NaN,"Нет связи");
        return new Row(Kind.Net,label,"↓ "+Rate(valid && dt>0 ? down/dt : double.NaN),double.NaN,"↑ "+Rate(valid && dt>0 ? up/dt : double.NaN));
    }
    public List<Row> Sample()
    {
        var rows=new List<Row>();
        bool ok=pdh.Collect();
        if(processes!=null) {
            processes.Begin();
            if(ok) {
                pdh.Each(pdh.ids,processes.AddId);
                pdh.Each(pdh.cpuByProcess,processes.AddCpu);
                pdh.Each(pdh.ramByProcess,processes.AddRam);
            }
        }
        double mhz=ok ? pdh.Single(pdh.mhz) : double.NaN;
        double perf=ok ? pdh.Single(pdh.perf) : double.NaN;
        if(perf>0 && baseMHz>0) mhz=baseMHz*perf/100.0;
        rows.Add(new Row(Kind.Cpu,"ЦП",mhz>0 ? GHz(mhz/1000) : "",CpuLoad()));
        Memory m=new Memory {size=(uint)Marshal.SizeOf(typeof(Memory))};
        if(GlobalMemoryStatusEx(ref m) && m.total>0) {
            double used=m.total-m.free;
            rows.Add(new Row(Kind.Ram,"ОЗУ",string.Format("{0:0.0} / {1:0.0} ГБ",used/GiB,m.total/GiB),100.0*used/m.total));
        }
        foreach(var g in cards) g.Engines.Clear();
        if(ok) pdh.Each(pdh.engines,AddEngine);
        for(int i=0;i<cards.Count;i++) {
            var g=cards[i];
            g.Update();
            string info=g.Clock>0 ? GHz(g.Clock) : "";
            if(g.Temp>0) info+=(info.Length>0?"  ·  ":"")+g.Temp+"°C";
            rows.Add(new Row(Kind.Gpu,g.Name,info,g.Engines.Count>0 ? g.Engines.Values.Max() : double.NaN,index:i));
        }
        var diskLoad=new SortedDictionary<string,double>();
        var diskRate=new Dictionary<string,double>();
        if (ok) {
            pdh.Each(pdh.idle,(k,v)=>{ if(k.Length>0 && char.IsDigit(k[0])) diskLoad[k]=100-v; });
            pdh.Each(pdh.bytes,(k,v)=>diskRate[k]=v);
        }
        foreach(var disk in diskLoad) {
            string key=disk.Key;
            int space=key.IndexOf(' ');
            int index;
            if(!int.TryParse(space<0 ? key : key.Substring(0,space),out index)) continue;
            string volumes=space<0 ? key : key.Substring(space+1).Trim();
            double rate;
            rows.Add(new Row(Kind.Disk,"Диск "+volumes,diskRate.TryGetValue(key,out rate) ? Rate(rate) : "",disk.Value,index:index));
        }
        rows.Add(Network());
        return rows;
    }
    public void Dispose() { foreach(var g in cards) g.Dispose(); pdh.Dispose(); }
}
