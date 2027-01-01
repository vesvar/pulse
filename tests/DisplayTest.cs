using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;

class DisplayTest {
    static int checks;
    static void Check(bool success,string name) {
        if(!success) throw new Exception("FAIL  "+name);
        Console.WriteLine("OK  "+name); checks++;
    }

    // Only synthetic input is used for tests and public documentation.
    static List<Row> Demo(int t) {
        double wave=Math.Sin(t*0.43)+Math.Cos(t*0.9)*0.45;
        return new List<Row>{
            new Row(Kind.Cpu,"ЦП","3,60 ГГц",32+15*wave+(t%17==0?38:0)),
            new Row(Kind.Ram,"ОЗУ","16,0 / 32,0 ГБ",50+5*Math.Sin(t*Math.PI/20)),
            new Row(Kind.Gpu,"ГП 1","1,20 ГГц  ·  48°C",17+8*wave,index:0),
            new Row(Kind.Gpu,"ГП 2","2,10 ГГц  ·  62°C",61-15*wave+(t%7)*2,index:1),
            new Row(Kind.Disk,"Диск 1","96 МБ/с",t%12<4?47+18*wave:7+3*wave,index:0),
            new Row(Kind.Disk,"Диск 2","12 МБ/с",t%19<4?30+15*wave:3+2*wave,index:1),
            new Row(Kind.Net,"Сеть","↓ 25 МБ/с",double.NaN,"↑ 4 МБ/с")
        };
    }

    static void Main(string[] args) {
        var rows=Demo(60);
        var display=new DisplayOptions();
        Check(display.Mode==ViewMode.Classic && rows.All(display.IsVisible),"legacy defaults");
        Check(display.Toggle(rows,rows[2]) && !display.IsVisible(rows[2]) && display.IsVisible(rows[3]),"per GPU selection");
        Check(display.Toggle(rows,rows[4]) && display.IsVisible(rows[5]),"independent disk selection");
        display.Mode=ViewMode.History;
        display.PrivateMode=true;
        var saved=new DisplayOptions();
        foreach(string setting in display.Write()) {
            string[] p=setting.Split('=');
            saved.Read(p[0],p[1]);
        }
        Check(saved.PrivateMode && saved.Mode==ViewMode.History && saved.Write().SequenceEqual(display.Write()),"settings round trip");
        foreach(var r in rows.Where(display.IsVisible).Take(4).ToList()) display.Toggle(rows,r);
        Check(rows.Count(display.IsVisible)==1 && !display.Toggle(rows,rows.Single(display.IsVisible)),"protect last row");
        display.ShowAll();
        Check(rows.All(display.IsVisible),"show all");
        Check(new Row(Kind.Gpu,"Test model","",38,index:1).Caption(true)=="ГП 2" &&
              new Row(Kind.Disk,"Test volume","",50,index:6).Caption(true)=="Диск 7" &&
              rows[1].Info(true)=="" && new Row(Kind.Net,"LAN","",0).Caption(true)=="Сеть","stream privacy");
        Check(rows[1].Info(false)==rows[1].Detail,"stream mode reversible");
        var history=new LoadHistory();
        var area=new RectangleF(0,0,60,100);
        for(int i=0;i<=130;i++) history.Record(Demo(i),i/2.0);
        var points=history.Points(rows[0],area);
        Check(points.Length==121 && points.First().X==0 && points.Last().X==60,"60 seconds at 500 ms");
        history.Record(rows,70);
        points=history.Points(rows[0],area);
        Check(points.First().X==0 && points[points.Length-2].X==55,"time scale survives interval change");
        Check(Math.Abs(points.Last().Y-(100-rows[0].Load))<0.01,"percentage scale");
        history.Record(rows,140);
        Check(history.Points(rows[0],area).Length==1,"discard stale graph after pause");
        history.Record(new List<Row>{new Row(Kind.Cpu,"ЦП","",double.NaN)},141);
        Check(history.Points(rows[0],area).Length==0 && history.Points(rows[2],area).Length==0,"missing sensors");
        history.Clear();
        for(int i=0;i<=60;i++) history.Record(Demo(i),i);
        display.PrivateMode=false;
        foreach(ViewMode m in Enum.GetValues(typeof(ViewMode))) {
            display.Mode=m;
            var size=Artwork.Measure(rows,m);
            using(var image=Artwork.Render(rows,1f,0,display,history))
                Check(image.Size==size && image.GetPixel(2,2).A==0,"transparent layout "+m);
            using(var image=Artwork.Render(rows,1.3f,94,display,history)) {
                Check(image.GetPixel(image.Width/2,4).A>200,"scaled layout "+m);
                if(args.Length==1) image.Save(Path.Combine(args[0],m+".png"),ImageFormat.Png);
            }
            using(var single=Artwork.Render(new List<Row>{rows[0]},0.8f,0,display,history))
                Check(single.Height>0 && single.Width>0,"single row "+m);
        }
        Console.WriteLine(checks+" display checks passed.");
        ReplayTest.Run(args);
    }
}
