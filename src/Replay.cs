using System;
using System.Collections.Generic;
using System.Linq;

enum Metric { Cpu, Gpu, Ram, Disk }

sealed class Contributor
{
    public readonly string Name;
    public readonly double Amount;
    public readonly string Detail;
    public Contributor(string name,double amount,string detail=null) {
        Name=name; Amount=amount; Detail=detail;
    }
    public static Contributor[] Rank(Dictionary<string,double> totals) {
        return totals.Where(p=>p.Value>0 && !double.IsInfinity(p.Value))
            .OrderByDescending(p=>p.Value).ThenBy(p=>p.Key,StringComparer.OrdinalIgnoreCase)
            .Take(3).Select(p=>new Contributor(p.Key,p.Value)).ToArray();
    }
}

// One PDH collection supplies process IDs, CPU, private resident memory and GPU engines.
// Discard rates if a numbered process instance changed its PID between samples.
sealed class ProcessStats
{
    struct EngineUse {
        public int Adapter, Engine, Pid;
        public double Load;
    }
    Dictionary<string,int> previous=new Dictionary<string,int>();
    Dictionary<string,int> current=new Dictionary<string,int>();
    readonly Dictionary<int,string> names=new Dictionary<int,string>();
    readonly List<EngineUse> engines=new List<EngineUse>();
    readonly Dictionary<string,double> cpu=new Dictionary<string,double>(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string,double> ram=new Dictionary<string,double>(StringComparer.OrdinalIgnoreCase);
    public void Begin() {
        var old=previous; previous=current; current=old;
        current.Clear(); names.Clear(); cpu.Clear(); ram.Clear(); engines.Clear();
    }
    public void Clear() { Begin(); previous.Clear(); }
    public static string GroupName(string raw) {
        int suffix=raw.LastIndexOf('#'),n;
        if(suffix>0 && int.TryParse(raw.Substring(suffix+1),out n)) raw=raw.Substring(0,suffix);
        if(raw.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)) raw=raw.Substring(0,raw.Length-4);
        return raw.Length>80 ? raw.Substring(0,80) : raw;
    }
    public void AddId(string instance,double id) {
        if(!(id>0) || id>int.MaxValue || instance=="_Total") return;
        current[instance]=(int)id;
        names[(int)id]=GroupName(instance);
    }
    static void Add(Dictionary<string,double> totals,string name,double amount) {
        if(!(amount>0) || double.IsInfinity(amount) || string.IsNullOrWhiteSpace(name)) return;
        double prior;
        totals.TryGetValue(name,out prior);
        totals[name]=prior+amount;
    }
    public void AddCpu(string instance,double value) {
        int pid,before;
        if(current.TryGetValue(instance,out pid) && previous.TryGetValue(instance,out before) && pid==before)
            Add(cpu,names[pid],value/Environment.ProcessorCount);
    }
    public void AddRam(string instance,double bytes) {
        int pid;
        if(current.TryGetValue(instance,out pid)) Add(ram,names[pid],bytes/1048576.0);
    }
    public void AddGpu(int adapter,int engine,int pid,double value) {
        if(value>0 && pid>0) engines.Add(new EngineUse{Adapter=adapter,Engine=engine,Pid=pid,Load=value});
    }
    public Contributor[] Cpu() {return Contributor.Rank(cpu);}
    public Contributor[] Ram() {return Contributor.Rank(ram);}
    public Contributor[] Gpu(int adapter,int engine) {
        var totals=new Dictionary<string,double>(StringComparer.OrdinalIgnoreCase);
        foreach(var e in engines) {
            string name;
            if(e.Adapter==adapter && e.Engine==engine && names.TryGetValue(e.Pid,out name))
                Add(totals,name,e.Load);
        }
        return Contributor.Rank(totals);
    }
}

sealed class ReplayFrame
{
    public readonly double Time;
    public readonly DateTime Stamp;
    public readonly double[] Load;
    public readonly Contributor[][] Leaders;
    public readonly bool Anonymous;
    public readonly int Adapter;
    public ReplayFrame(double time,DateTime stamp,double[] load,Contributor[][] leaders,bool anonymous,int adapter=-1) {
        Time=time; Stamp=stamp; Load=load; Leaders=leaders; Anonymous=anonymous; Adapter=adapter;
    }
    public static ReplayFrame Capture(double time,DateTime stamp,List<Row> rows,ProcessStats processes,List<Gpu> cards) {
        double[] load={double.NaN,double.NaN,double.NaN,double.NaN};
        int adapter=-1;
        var disks=new List<Contributor>();
        foreach(var row in rows) {
            if(double.IsNaN(row.Load)) continue;
            if(row.Type==Kind.Cpu) load[0]=row.Load;
            if(row.Type==Kind.Gpu && (adapter<0 || row.Load>load[1])) {
                adapter=row.Index; load[1]=row.Load;
            }
            if(row.Type==Kind.Ram) load[2]=row.Load;
            if(row.Type==Kind.Disk) {
                disks.Add(new Contributor(row.Caption(true),row.Load,row.Detail));
                if(double.IsNaN(load[3]) || row.Load>load[3]) load[3]=row.Load;
            }
        }
        var leaders=new Contributor[4][];
        for(int i=0;i<3;i++) leaders[i]=new Contributor[0];
        if(processes!=null) {
            leaders[0]=processes.Cpu();
            leaders[2]=processes.Ram();
            if(adapter>=0 && adapter<cards.Count && cards[adapter].Engines.Count>0) {
                int engine=cards[adapter].Engines.OrderByDescending(e=>e.Value).First().Key;
                leaders[1]=processes.Gpu(adapter,engine);
            }
        }
        leaders[3]=disks.OrderByDescending(d=>d.Amount).Take(3).ToArray();
        return new ReplayFrame(time,stamp,load,leaders,processes==null,adapter);
    }
}

sealed class ReplayBuffer
{
    public const int Seconds=180;
    readonly List<ReplayFrame> frames=new List<ReplayFrame>(370);
    public int Count { get {return frames.Count;} }
    public ReplayFrame this[int i] {get {return frames[i];}}
    public double End {get {return Count==0 ? 0 : frames[Count-1].Time;}}
    public int Generation {get; private set;}
    public void Clear() {frames.Clear(); Generation++;}
    public ReplayBuffer Snapshot() {
        var copy=new ReplayBuffer();
        copy.frames.AddRange(frames);
        return copy;
    }
    public void Add(ReplayFrame frame) {
        if(Count>0 && (frame.Time<=End || frame.Time-End>8 || frames[Count-1].Anonymous!=frame.Anonymous)) Clear();
        while(Count>0 && (frame.Time-frames[0].Time>Seconds || Count>=370)) frames.RemoveAt(0);
        frames.Add(frame);
    }
    public int Nearest(double time,int first) {
        if(Count==0) return -1;
        int lo=first,hi=Count-1;
        while(lo<hi) {
            int mid=(lo+hi)/2;
            if(frames[mid].Time<time) lo=mid+1; else hi=mid;
        }
        return lo>first && (time-frames[lo-1].Time)<(frames[lo].Time-time) ? lo-1 : lo;
    }
    public int Peak(int metric,int first,int last) {
        if(first<0 || Count==0) return -1;
        int best=-1;
        for(int i=first;i<=last && i<Count;i++) {
            double value=frames[i].Load[metric];
            if(!double.IsNaN(value) && (best<0 || value>=frames[best].Load[metric])) best=i;
        }
        return best;
    }
}
