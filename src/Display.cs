using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

enum ViewMode { Classic, Compact, History }

sealed class DisplayOptions
{
    public ViewMode Mode;
    public bool PrivateMode;
    readonly HashSet<string> excluded = new HashSet<string>(StringComparer.Ordinal);

    public bool IsVisible(Row row) { return !excluded.Contains(row.Key); }
    public void ShowAll() { excluded.Clear(); }
    public bool Toggle(List<Row> rows,Row row) {
        if(excluded.Remove(row.Key)) return true;
        if(!rows.Any(r=>r.Key!=row.Key && IsVisible(r))) return false;
        excluded.Add(row.Key);
        return true;
    }
    public void Read(string key,string value) {
        if(key=="View") {
            foreach(ViewMode mode in Enum.GetValues(typeof(ViewMode)))
                if(value==mode.ToString()) Mode=mode;
        }
        if(key=="PrivateMode") PrivateMode=value=="1";
        if(key=="HiddenRows") {
            excluded.Clear();
            foreach(string id in value.Split(',')) {
                if(id=="Cpu" || id=="Ram" || id=="Net" ||
                   ((id.StartsWith("Disk_",StringComparison.Ordinal) || id.StartsWith("Gpu_",StringComparison.Ordinal)) &&
                    id.Length<=12 && id.Last()!='_' && id.Skip(id.IndexOf('_')+1).All(c=>c>='0' && c<='9')))
                    excluded.Add(id);
            }
        }
    }
    public string[] Write() {
        return new[]{"View="+Mode,"PrivateMode="+(PrivateMode ? "1" : "0"),
                     "HiddenRows="+string.Join(",",excluded.OrderBy(s=>s,StringComparer.Ordinal))};
    }
}

// Use elapsed time rather than frame counts so a change of polling rate does not stretch the graph.
sealed class LoadHistory
{
    public const int Seconds=60;
    const int Capacity=128; // Upper bound at 500 ms polling, including both endpoints.
    struct Sample {
        public double Time, Value;
        public Sample(double time,double value) { Time=time; Value=value; }
    }
    readonly Dictionary<string,List<Sample>> data=new Dictionary<string,List<Sample>>();
    double now;
    public void Clear() { data.Clear(); }
    public void Record(List<Row> rows,double seconds) {
        if(seconds<now || seconds-now>7.5) Clear();
        now=seconds;
        foreach(string key in data.Keys.ToArray())
            if(!rows.Any(r=>r.Key==key)) data.Remove(key);
        foreach(var row in rows) {
            if(row.Type==Kind.Net) continue;
            if(double.IsNaN(row.Load)) { data.Remove(row.Key); continue; }
            List<Sample> samples;
            if(!data.TryGetValue(row.Key,out samples)) {
                samples=new List<Sample>(Capacity);
                data.Add(row.Key,samples);
            }
            while(samples.Count>=Capacity || (samples.Count>0 && now-samples[0].Time>Seconds))
                samples.RemoveAt(0);
            samples.Add(new Sample(now,row.Load));
        }
    }
    public PointF[] Points(Row row,RectangleF bounds) {
        List<Sample> samples;
        if(!data.TryGetValue(row.Key,out samples)) return new PointF[0];
        var result=new PointF[samples.Count];
        for(int i=0;i<samples.Count;i++) {
            Sample sample=samples[i];
            result[i]=new PointF(bounds.Right-(float)((now-sample.Time)/Seconds)*bounds.Width,
                                 bounds.Bottom-(float)(sample.Value/100.0)*bounds.Height);
        }
        return result;
    }
}
