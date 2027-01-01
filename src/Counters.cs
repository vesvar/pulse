using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

internal sealed unsafe class Counters : IDisposable
{
    [DllImport("pdh.dll", CharSet=CharSet.Unicode)] static extern uint PdhOpenQueryW(string source, IntPtr user, out IntPtr q);
    [DllImport("pdh.dll", CharSet=CharSet.Unicode)] static extern uint PdhAddEnglishCounterW(IntPtr q, string path, IntPtr user, out IntPtr c);
    [DllImport("pdh.dll")] static extern uint PdhCollectQueryData(IntPtr q);
    [DllImport("pdh.dll")] static extern uint PdhCloseQuery(IntPtr q);
    [DllImport("pdh.dll")] static extern uint PdhRemoveCounter(IntPtr c);
    [DllImport("pdh.dll")] static extern uint PdhGetFormattedCounterArrayW(IntPtr c,uint format,ref uint bytes,out uint count,IntPtr data);
    [DllImport("pdh.dll")] static extern uint PdhGetFormattedCounterValue(IntPtr c,uint format, IntPtr type, out Value result);
    struct Value { public uint status; public double number; }
    [StructLayout(LayoutKind.Sequential)] struct Item { public char* name; public Value value; }
    const uint Format = 0x8200; // PDH_FMT_DOUBLE | PDH_FMT_NOCAP100
    IntPtr query, buffer;
    uint capacity;
    public IntPtr perf, mhz, idle, bytes, engines;
    public IntPtr ids, cpuByProcess, ramByProcess;
    bool captureProcesses;
    public void ProcessCounters(bool enabled) {
        if(query==IntPtr.Zero || captureProcesses==enabled) return;
        captureProcesses=enabled;
        if(enabled) {
            ids=Add(@"\Process(*)\ID Process");
            cpuByProcess=Add(@"\Process(*)\% Processor Time");
            ramByProcess=Add(@"\Process(*)\Working Set - Private");
        } else {
            foreach(var c in new[]{ids,cpuByProcess,ramByProcess})
                if(c!=IntPtr.Zero) PdhRemoveCounter(c);
            ids=cpuByProcess=ramByProcess=IntPtr.Zero;
        }
    }
    public Counters() {
        if (PdhOpenQueryW(null,IntPtr.Zero,out query)!=0) return;
        perf = Add(@"\Processor Information(_Total)\% Processor Performance");
        mhz = Add(@"\Processor Information(_Total)\Processor Frequency");
        idle = Add(@"\PhysicalDisk(*)\% Idle Time");
        bytes = Add(@"\PhysicalDisk(*)\Disk Bytes/sec");
        engines = Add(@"\GPU Engine(*)\Utilization Percentage");
    }
    IntPtr Add(string path) {
        IntPtr c;
        return PdhAddEnglishCounterW(query,path,IntPtr.Zero,out c)==0 ? c : IntPtr.Zero;
    }
    public bool Collect() { return query!=IntPtr.Zero && PdhCollectQueryData(query)==0; }
    public double Single(IntPtr c) {
        Value v;
        return c!=IntPtr.Zero && PdhGetFormattedCounterValue(c,Format,IntPtr.Zero,out v)==0 && v.status<=1 ? v.number : double.NaN;
    }
    public void Each(IntPtr c, Action<string,double> receive) {
        if (c==IntPtr.Zero) return;
        for (int attempt=0;attempt<3;attempt++) {
            uint size=capacity,count;
            uint err=PdhGetFormattedCounterArrayW(c,Format,ref size,out count,buffer);
            if (err==0) {
                Item* arr=(Item*)buffer;
                for(int i=0;i<count;i++) {
                    var v=arr[i].value;
                    receive(new string(arr[i].name),v.status<=1 ? v.number : double.NaN);
                }
                return;
            }
            if (err!=0x800007D2 || size>64*1024*1024) return;
            capacity=Math.Max(size+4096,capacity*2);
            buffer=buffer==IntPtr.Zero ? Marshal.AllocHGlobal((int)capacity) : Marshal.ReAllocHGlobal(buffer,(IntPtr)capacity);
        }
    }
    public void Dispose() {
        if (query!=IntPtr.Zero) PdhCloseQuery(query);
        if (buffer!=IntPtr.Zero) Marshal.FreeHGlobal(buffer);
        query=buffer=IntPtr.Zero;
    }
}
