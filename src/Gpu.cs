using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

// WDDM adapter handles and performance data. No vendor DLL or external process.
internal sealed unsafe class Gpu : IDisposable
{
    [StructLayout(LayoutKind.Sequential)]
    struct Adapter { public uint handle, low, high, sources, precise; }
    struct Enumeration { public uint count; public Adapter* adapters; }
    struct Query { public uint handle, kind; public void* data; public uint size; }
    [DllImport("gdi32.dll")] static extern int D3DKMTEnumAdapters2(ref Enumeration list);
    [DllImport("gdi32.dll")] static extern int D3DKMTQueryAdapterInfo(ref Query q);
    [DllImport("gdi32.dll")] static extern int D3DKMTCloseAdapter(ref uint handle);

    uint handle;
    public string Name, Id;
    public double Clock;
    public int Temp;
    public readonly Dictionary<int,double> Engines = new Dictionary<int,double>();

    bool Read(uint kind, void* data, uint size)
    {
        Query q = new Query { handle = handle, kind = kind, data = data, size = size };
        return D3DKMTQueryAdapterInfo(ref q) == 0;
    }

    public static List<Gpu> Find()
    {
        var found = new List<Gpu>();
        Adapter* a = stackalloc Adapter[32];
        Enumeration e = new Enumeration {count=32,adapters=a};
        if (D3DKMTEnumAdapters2(ref e)!=0) return found;
        char* description = stackalloc char[4096];
        for (int i=0; i<e.count; i++) {
            var gpu = new Gpu { handle = a[i].handle };
            uint type = 0;
            if (gpu.Read(15, &type, 4) && ((type & 4)!=0 || (type & 1)==0)) {
                gpu.Dispose();
                continue;
            }
            gpu.Id = "0x" + a[i].high.ToString("X8") + "_0x" + a[i].low.ToString("X8");
            string name = gpu.Read(65,description,8192) ? new string(description,0,4096).TrimEnd('\0') : "";
            name = Regex.Replace(name, @"\(TM\)|\(R\)|\b(AMD|NVIDIA|GeForce|Laptop|GPU|Graphics|Series|Intel)\b", "",RegexOptions.IgnoreCase);
            name = Regex.Replace(name,@"\s+", " ").Trim();
            gpu.Name = name.Length > 0 ? name : "ГП " + found.Count;
            found.Add(gpu);
        }
        return found;
    }

    public void Update()
    {
        // D3DKMT_NODE_PERFDATA node 0, D3DKMT_ADAPTER_PERFDATA physical adapter 0.
        ulong* node = stackalloc ulong[7];
        ulong* card = stackalloc ulong[8];
        node[0] = card[0] = 0;
        Clock = Read(61,node,56) && node[1] < 12000000000 ? node[1] / 1e9 : 0;
        // Some drivers report MHz instead of Hz.
        if (Clock > 0 && Clock < 0.00001) Clock *= 1000000;
        Temp = Read(62,card,64) ? (int)Math.Round(((uint*)card)[14]/10.0) : 0;
        if (Temp > 150) Temp = 0;
    }
    public void Dispose() { if (handle!=0) { D3DKMTCloseAdapter(ref handle); handle=0; } }
}
