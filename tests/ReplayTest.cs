using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;

static class ReplayTest {
    static int checks;
    static readonly DateTime clock=new DateTime(2026,1,1,14,30,0);
    static void Check(bool success,string name) {
        if(!success) throw new Exception("FAIL  "+name);
        Console.WriteLine("OK  "+name); checks++;
    }

    // The preview contains invented data only. It never calls Windows performance counters.
    static ReplayFrame Demo(double t) {
        double wave=Math.Sin(t*.54)*4+Math.Cos(t*1.72)*3+Math.Sin(t*4.2)*2;
        double cpu=18+wave+Math.Sin(t*.084)*6+Math.Pow(Math.Sin(t*.34),12)*10;
        if(t>25 && t<55) cpu+=30+wave;
        if(t>68 && t<88) cpu+=20;
        if(t>104 && t<148) cpu+=40+wave*.8;
        if(t>118 && t<132) cpu+=14;
        cpu=t==126 ? 97 : Math.Min(cpu,91);
        double gpu=28+wave*1.3+(t>88 && t<155 ? 41 : 0);
        double ram=41+Math.Floor(t/10)+(t>=110 && t<=150 ? 12 : 0);
        double disk=8+Math.Abs(wave)+(t%29<4 ? 45 : 0);
        var apps=new[]{new Contributor("Aurora Render",cpu*.643),new Contributor("Orbit Studio",cpu*.235),
                       new Contributor("Pixel Lab",cpu*.085)};
        var empty=new Contributor[0];
        return new ReplayFrame(t,clock.AddSeconds(t),new[]{cpu,gpu,ram,disk},
            new[]{apps,empty,empty,empty},false);
    }
    static void Paint(Playback view,string destination) {
        using(var b=new Bitmap(ReplayArt.Width,ReplayArt.Height))
        using(var g=Graphics.FromImage(b)) {
            ReplayArt.Draw(g,view,-1);
            Check(b.GetPixel(300,88)!=b.GetPixel(0,0),"render "+view.Channel);
            if(destination!=null) b.Save(destination,ImageFormat.Png);
        }
    }
    public static void Run(string[] args) {
        var stats=new ProcessStats();
        stats.Begin();
        stats.AddId("Sample",1); stats.AddId("Sample#1",2); stats.AddId("Other",3);
        stats.AddCpu("Sample",1);
        Check(stats.Cpu().Length==0,"skip CPU with no previous ID");
        stats.Begin();
        stats.AddId("Sample",1); stats.AddId("Sample#1",2); stats.AddId("Other",4);
        stats.AddCpu("Sample",Environment.ProcessorCount*20);
        stats.AddCpu("Sample#1",Environment.ProcessorCount*10);
        stats.AddCpu("Other",Environment.ProcessorCount*50);
        stats.AddRam("Other",2048*1024);
        stats.AddGpu(1,0,1,14); stats.AddGpu(1,0,2,17);
        stats.AddGpu(0,0,1,40); stats.AddGpu(1,1,1,5);
        Check(stats.Cpu().Single().Amount==30 && stats.Cpu()[0].Name=="Sample","group processes, ignore reassigned instance");
        Check(stats.Ram().Single().Amount==2,"private working set");
        var cards=new List<Gpu>{new Gpu(),new Gpu()};
        cards[0].Engines[0]=40; cards[1].Engines[1]=5; cards[1].Engines[0]=75;
        var rows=new List<Row>{
            new Row(Kind.Gpu,"Adapter","",40,index:0),new Row(Kind.Gpu,"Adapter","",75,index:1),
            new Row(Kind.Disk,"Test volume A","1",11,index:0),new Row(Kind.Disk,"Test volume B","2",30,index:1)
        };
        var frame=ReplayFrame.Capture(181,clock,rows,stats,cards);
        Check(frame.Load[1]==75 && frame.Leaders[1].Single().Amount==31,"busiest engine on busiest GPU");
        Check(frame.Load[3]==30 && frame.Leaders[3][0].Detail=="2" && frame.Leaders[3][0].Name=="Диск 2","disk ranking without drive labels");
        var anonymous=ReplayFrame.Capture(182,clock,rows,null,cards);
        Check(anonymous.Anonymous && anonymous.Leaders.Take(3).All(a=>a.Length==0),"anonymous samples");
        stats.Clear();
        Check(stats.Cpu().Length==0 && stats.Ram().Length==0 && stats.Gpu(1,0).Length==0,"discard process state");
        var buffer=new ReplayBuffer();
        var view=new Playback(buffer);
        view.Seek(0); view.TogglePlay(); view.Step(1);
        Check(view.Selection==-1 && view.Peak(0)==-1 && view.Live,"empty timeline");
        Paint(view,null);
        for(int i=0;i<=360;i++) buffer.Add(Demo(i*.5));
        Check(buffer.Count==361 && view.End==180 && view.Start==0,"180 seconds at 500 ms");
        view.Jump(view.Peak(0));
        Check(view.Selection==252 && !view.Live,"jump to peak");
        Paint(view,args.Length==1 ? Path.Combine(args[0],"Replay.png") : null);
        view.Step(-1);
        Check(view.Selection==251,"step backward");
        view.Seek(.5);
        Check(view.Selection==180,"seek");
        view.ChangeSpan(30);
        Check(view.Start==150 && view.Selection==300 && view.Peak(0)>=300,"zoom and clamp selection");
        view.Seek(5);
        Check(view.Selection==360,"clamp drag");
        view.TogglePlay(); view.Advance(3);
        Check(view.Playing && view.Selection==306,"real-time playback");
        view.TogglePlay();
        buffer.Add(frame); view.Synchronize();
        Check(!view.Playing && view.End==180 && buffer[0].Time==1,"pause preserves visible timeline while live buffer rolls");
        view.TogglePlay(); view.Advance(28);
        Check(view.Live && view.End==181,"resume live");
        view.Step(-1); buffer.Add(anonymous); view.Synchronize();
        Check(buffer.Count==1 && view.Live && view.Frames[0].Anonymous && view.Peak(0)==-1,"privacy clears frozen and live histories");
        for(int ch=0;ch<4;ch++) {view.Channel=ch; Paint(view,null);}
        buffer.Add(Demo(183)); buffer.Add(Demo(188)); buffer.Add(Demo(191));
        view.Step(-1); buffer.Add(Demo(201)); view.Synchronize();
        Check(buffer.Count==1 && view.Live,"reset after sleep");
        buffer.Add(Demo(178));
        Check(buffer.Count==1,"reset if time moves backward");
        Check(ReplayArt.Hit(new Point(700,210))==ReplayArt.Range+2 && ReplayArt.Hit(new Point(99,262))==ReplayArt.Seek,"control hit test");
        Console.WriteLine(checks+" replay checks passed.");
    }
}
