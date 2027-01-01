using System;

// Both cursor and series refer to elapsed seconds. Local wall clock is for labels only.
sealed class Playback
{
    readonly ReplayBuffer source;
    ReplayBuffer data;
    int generation;
    public ReplayBuffer Frames {get {return data;}}
    public int Span=180;
    public int Channel;
    public bool Live {get {return data==source;}}
    public bool Playing {get; private set;}
    double cursor;
    public Playback(ReplayBuffer buffer) {source=buffer; Now();}
    public double End {get {return data.End;}}
    public double Start {get {return Math.Max(End-Span,Math.Min(End-5,data.Count==0 ? 0 : data[0].Time));}}
    public int BeginIndex {
        get {
            int i=data.Nearest(Start,0);
            return i>=0 && data[i].Time<Start ? i+1 : i;
        }
    }
    public int EndIndex {get {return data.Count-1;}}
    public int Selection {
        get {
            if(data.Count==0) return -1;
            return Live ? data.Count-1 : Math.Min(EndIndex,data.Nearest(Math.Max(Start,cursor),BeginIndex));
        }
    }
    public int Peak(int channel) {
        return data.Peak(channel,BeginIndex,EndIndex);
    }
    public void Now() {data=source; generation=source.Generation; Playing=false;}
    public void Synchronize() {
        if(generation!=source.Generation) Now();
    }
    public void Jump(int index) {
        if(data.Count==0 || index<0) return;
        if(Live) data=source.Snapshot();
        cursor=data[Math.Max(BeginIndex,Math.Min(index,EndIndex))].Time;
        Playing=false;
    }
    public int IndexAt(double fraction) {
        return data.Nearest(Start+(End-Start)*Math.Max(0,Math.Min(1,fraction)),BeginIndex);
    }
    public void Seek(double fraction) {Jump(IndexAt(fraction));}
    public void Step(int by) { if(data.Count>0) Jump(Math.Max(0,Selection+by)); }
    public void ChangeSpan(int seconds) {
        Span=seconds;
        if(!Live) cursor=Math.Max(cursor,Start);
    }
    public void TogglePlay() {
        if(data.Count<2) return;
        if(Playing) {Playing=false; return;}
        if(Live || Selection==EndIndex) Jump(BeginIndex);
        cursor=data[Selection].Time;
        Playing=true;
    }
    public void Advance(double elapsed) {
        Synchronize();
        if(!Playing) return;
        cursor+=Math.Max(0,elapsed);
        if(cursor>=End) Now();
    }
}
