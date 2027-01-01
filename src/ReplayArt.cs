using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;

// Logical pixels. Hit testing and painting share the same bounds at every DPI.
static class ReplayArt
{
    public const int Width=808, Height=604;
    public const int Play=4, Peak=5, Now=6, Range=7, Seek=10;
    public static readonly int[] Spans={30,60,180};
    static readonly Rectangle[] buttons={
        new Rectangle(24,74,181,90), new Rectangle(217,74,181,90),
        new Rectangle(410,74,181,90), new Rectangle(603,74,181,90),
        new Rectangle(509,19,44,36), new Rectangle(561,19,108,36),new Rectangle(677,19,107,36),
        new Rectangle(570,192,60,28),new Rectangle(630,192,66,28),new Rectangle(696,192,68,28)
    };
    public static readonly Rectangle Plot=new Rectangle(78,239,678,117);
    static readonly Rectangle seekArea=Rectangle.FromLTRB(63,228,772,389);
    static readonly Color bg=Rgb(0x10141d),panel=Rgb(0x191f2b),border=Rgb(0x2a3344),
        hover=Rgb(0x253043),title=Rgb(0xf3f6fc),muted=Rgb(0xa6b3c9),quiet=Rgb(0x8593ab),
        cyan=Rgb(0x66d8ff),green=Rgb(0x64e4b7);
    static readonly Color[] accents={cyan,Rgb(0xc3a3ff),Rgb(0x8cafff),green};
    static readonly string[] labels={"ЦП","Видеокарта","ОЗУ","Диски"};
    static readonly Kind[] kinds={Kind.Cpu,Kind.Gpu,Kind.Ram,Kind.Disk};
    static readonly string[] descriptions={"Доля общего времени ЦП","Самый загруженный движок",
        "Частная рабочая память","Чтение и запись суммарно"};
    static Color Rgb(int rgb) {return Color.FromArgb(unchecked((int)0xff000000)|rgb);}
    public static int Hit(Point p) {
        for(int i=0;i<buttons.Length;i++) if(buttons[i].Contains(p)) return i;
        return seekArea.Contains(p) ? Seek : -1;
    }
    static void Box(Graphics g,Rectangle bounds,float radius,Color fill,Color stroke) {
        using(var path=Artwork.Round(bounds.X,bounds.Y,bounds.Width,bounds.Height,radius))
        using(var b=new SolidBrush(fill)) {
            g.FillPath(b,path);
            if(stroke.A>0) using(var p=new Pen(stroke,1)) g.DrawPath(p,path);
        }
    }
    static void Label(Graphics g,string text,int size,Color color,int x,int y,int width,
        StringAlignment align=StringAlignment.Near,bool strong=true) {
        using(var font=new Font(strong ? "Segoe UI Semibold" : "Segoe UI",size,GraphicsUnit.Pixel))
        using(var b=new SolidBrush(color))
        using(var f=new StringFormat(StringFormat.GenericTypographic)) {
            f.Alignment=align;
            f.LineAlignment=StringAlignment.Center;
            f.FormatFlags=StringFormatFlags.NoWrap;
            f.Trimming=StringTrimming.EllipsisCharacter;
            g.DrawString(text,font,b,new RectangleF(x,y-size,width,size*2),f);
        }
    }
    static void Dot(Graphics g,Color color,float x,float y,float r) {
        using(var b=new SolidBrush(color)) g.FillEllipse(b,x-r,y-r,2*r,2*r);
    }
    static string Percent(double value) {
        return double.IsNaN(value) ? "—" : value.ToString("0")+"%";
    }
    static void Header(Graphics g,Playback view,int hot) {
        using(var p=new Pen(cyan,2.6f)) {
            p.LineJoin=LineJoin.Round; p.StartCap=p.EndCap=LineCap.Round;
            g.DrawLines(p,new[]{new Point(25,38),new Point(32,38),new Point(37,25),
                new Point(43,49),new Point(48,33),new Point(51,38),new Point(57,38)});
        }
        Label(g,"Повтор нагрузки",23,title,70,36,215);
        Color state=view.Live ? green : view.Playing ? cyan : Rgb(0xffc67c);
        Dot(g,state,302,37,3.5f);
        Label(g,view.Live ? "В эфире" : view.Playing ? "Повтор" : "Пауза",14,state,314,36,80);
        for(int i=Play;i<=Now;i++) {
            bool liveButton=i==Now && !view.Live;
            Color fill=liveButton ? (hot==i ? title : cyan) : hot==i ? hover : panel;
            Box(g,buttons[i],9,fill,liveButton ? fill : border);
        }
        using(var b=new SolidBrush(title)) {
            if(view.Playing) {g.FillRectangle(b,525,30,4,14);g.FillRectangle(b,533,30,4,14);}
            else g.FillPolygon(b,new[]{new Point(526,29),new Point(538,37),new Point(526,45)});
        }
        using(var p=new Pen(title,1.7f)) {
            p.LineJoin=LineJoin.Round;
            g.DrawLines(p,new[]{new Point(576,42),new Point(584,31),new Point(592,42)});
        }
        Label(g,"К пику",15,title,598,36,68);
        Label(g,"Сейчас",15,view.Live ? muted : bg,677,36,107,StringAlignment.Center);
    }
    static float X(Playback view,Rectangle rect,double time) {
        return rect.Left+rect.Width*(float)((time-view.Start)/(view.End-view.Start));
    }
    static float Y(Rectangle rect,double value) {return rect.Bottom-rect.Height*(float)(value/100);}
    static void Graph(Graphics g,Playback view,int ch,Rectangle rect,bool large) {
        var data=view.Frames;
        if(data.Count==0) return;
        Color accent=accents[ch];
        var points=new List<PointF>();
        using(var pen=new Pen(accent,large ? 2.2f : 1.45f))
        using(var wash=new LinearGradientBrush(rect,Color.FromArgb(large ? 95 : 65,accent),
                                                   Color.FromArgb(4,accent),90f)) {
            pen.LineJoin=LineJoin.Round;
            for(int i=view.BeginIndex;i<=data.Count;i++) {
                if(i<data.Count && !double.IsNaN(data[i].Load[ch])) {
                    points.Add(new PointF(X(view,rect,data[i].Time),Y(rect,data[i].Load[ch])));
                    continue;
                }
                // A missing reading is a gap, never a drop to zero.
                if(points.Count==1) Dot(g,accent,points[0].X,points[0].Y,2);
                if(points.Count>1) {
                    var path=points.ToArray();
                    points.Add(new PointF(path[path.Length-1].X,rect.Bottom));
                    points.Add(new PointF(path[0].X,rect.Bottom));
                    g.FillPolygon(wash,points.ToArray());
                    g.DrawLines(pen,path);
                }
                points.Clear();
            }
        }
        int index=view.Selection;
        float x=X(view,rect,data[index].Time);
        if(large) using(var pen=new Pen(Color.FromArgb(175,title),1)) g.DrawLine(pen,x,rect.Top,x,rect.Bottom);
        double value=data[index].Load[ch];
        if(!double.IsNaN(value)) {
            float y=Y(rect,value);
            if(large) {Dot(g,Color.FromArgb(60,accent),x,y,11);Dot(g,title,x,y,6);}
            Dot(g,accent,x,y,large ? 4 : 2.7f);
        }
    }
    static void Cards(Graphics g,Playback view,int hot,ReplayFrame current) {
        for(int i=0;i<4;i++) {
            var box=buttons[i];
            Color accent=accents[i];
            bool chosen=view.Channel==i;
            Box(g,box,12,hot==i ? hover : panel,chosen ? accent : border);
            if(chosen) Box(g,box,12,Color.FromArgb(17,accent),Color.Empty);
            Artwork.Symbol(g,kinds[i],accent,box.Left+15,box.Top+15,1.6f);
            Label(g,labels[i],15,chosen ? title : muted,box.Left+40,box.Top+22,135);
            Label(g,current==null ? "—" : Percent(current.Load[i]),26,title,box.Left+14,box.Top+58,77);
            Graph(g,view,i,new Rectangle(box.Left+91,box.Top+44,75,27),false);
        }
    }
    static void Inspect(Graphics g,Playback view,int mouseX) {
        double fraction=(mouseX-Plot.Left)/(double)Plot.Width;
        var index=view.IndexAt(fraction);
        if(index<0) return;
        var frame=view.Frames[index];
        int x=(int)Math.Round(X(view,Plot,frame.Time));
        double value=frame.Load[view.Channel];
        using(var line=new Pen(muted) {DashStyle=DashStyle.Dot}) g.DrawLine(line,x,Plot.Top,x,Plot.Bottom);
        if(!double.IsNaN(value)) Dot(g,title,x,Y(Plot,value),3.5f);
        int left=x<Plot.Right-151 ? x+10 : x-150;
        Box(g,new Rectangle(left,Plot.Top+5,140,31),7,bg,border);
        Label(g,frame.Stamp.ToString("HH:mm:ss"),14,title,left+10,Plot.Top+20,77);
        Label(g,Percent(value),14,accents[view.Channel],left+78,Plot.Top+20,51,StringAlignment.Far);
    }
    static void Chart(Graphics g,Playback view,int hot,ReplayFrame current,int mouseX) {
        Box(g,new Rectangle(24,178,760,220),12,panel,border);
        var data=view.Frames;
        int ch=view.Channel,peak=view.Peak(ch);
        Label(g,current==null ? "—" : current.Stamp.ToString("HH:mm:ss"),18,title,43,205,91);
        Label(g,"Пик  "+(peak<0 ? "—" : Percent(data[peak].Load[ch])),14,accents[ch],150,206,106);
        if(peak>=0) Label(g,"в "+data[peak].Stamp.ToString("HH:mm:ss"),14,muted,246,206,170,StringAlignment.Near,false);
        Box(g,new Rectangle(567,189,200,34),9,bg,Color.Empty);
        for(int i=0;i<3;i++) {
            var box=buttons[Range+i];
            bool chosen=view.Span==Spans[i];
            if(chosen || hot==Range+i) Box(g,box,7,chosen ? border : panel,Color.Empty);
            Label(g,i==0 ? "30 с" : Spans[i]/60+" мин",13,chosen ? title : muted,box.Left,205,box.Width,StringAlignment.Center);
        }
        using(var p=new Pen(border)) {
            for(int i=0;i<=4;i++) {
                float y=Y(Plot,i*25);
                g.DrawLine(p,Plot.Left,y,Plot.Right,y);
                Label(g,i*25+"%",12,quiet,31,(int)y-1,36,StringAlignment.Far,false);
                if(data.Count>0) {
                    var stamp=data[view.EndIndex].Stamp.AddSeconds((view.Start-view.End)*(1-i/4.0));
                    int x=Plot.Left+Plot.Width*i/4;
                    if(i==0) x+=15;
                    if(i==4) x-=15;
                    Label(g,stamp.ToString("HH:mm:ss"),12,muted,x-40,376,80,StringAlignment.Center,false);
                }
            }
        }
        if(peak>=0) {
            Graph(g,view,ch,Plot,true);
            if(hot==Seek && mouseX>=0) Inspect(g,view,mouseX);
        }
        else Label(g,data.Count==0 ? "Ждём первое измерение" : "Нет показаний за этот период",
                   15,muted,Plot.Left,282,Plot.Width,StringAlignment.Center);
    }
    static string Amount(int channel,double value) {
        if(channel==2) return value>=1024 ? (value/1024).ToString("0.0")+" ГБ" : value.ToString("0")+" МБ";
        if(value>0 && value<0.1) return "<0,1%";
        return value.ToString("0.#")+"%";
    }
    static void Leaders(Graphics g,Playback view,ReplayFrame current) {
        int ch=view.Channel;
        bool disk=ch==(int)Metric.Disk;
        Box(g,new Rectangle(24,412,760,148),12,panel,border);
        Label(g,disk ? "Накопители" : "Приложения",17,title,43,435,225);
        string info=descriptions[ch];
        if(ch==(int)Metric.Gpu && current!=null && current.Adapter>=0) info+="  ·  ГП "+(current.Adapter+1);
        Label(g,info,13,muted,260,435,504,StringAlignment.Far,false);
        var rows=current==null ? null : current.Leaders[ch];
        if(rows==null || rows.Length==0) {
            string message=current!=null && current.Anonymous && !disk ?
                "В режиме для стрима Pulse не собирает имена процессов" :
                disk ? "Нет данных о дисках" : "Нет данных о приложениях в этот момент";
            Label(g,message,15,muted,35,497,738,StringAlignment.Center,false);
            return;
        }
        double scale=ch==(int)Metric.Ram ? rows[0].Amount : 100;
        for(int i=0;i<rows.Length;i++) {
            var item=rows[i];
            int y=469+32*i;
            Label(g,(i+1).ToString("00"),12,quiet,44,y,30);
            Label(g,item.Name,15,title,76,y,disk ? 110 : 283);
            if(disk) Label(g,item.Detail ?? "",14,muted,182,y,175);
            Box(g,new Rectangle(371,y-2,299,5),2.5f,border,Color.Empty);
            int w=(int)Math.Round(299*Math.Min(1,item.Amount/scale));
            if(w>0) Box(g,new Rectangle(371,y-2,Math.Max(5,w),5),2.5f,Color.FromArgb(255-i*54,accents[ch]),Color.Empty);
            Label(g,Amount(ch,item.Amount),15,title,677,y,87,StringAlignment.Far);
        }
    }
    public static void Draw(Graphics g,Playback view,int hot,int mouseX=-1) {
        g.SmoothingMode=SmoothingMode.AntiAlias;
        g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
        g.Clear(bg);
        ReplayFrame current=view.Selection<0 ? null : view.Frames[view.Selection];
        Header(g,view,hot);
        Cards(g,view,hot,current);
        Chart(g,view,hot,current,mouseX);
        Leaders(g,view,current);
        Label(g,"←  →   По шагам        Пробел   "+(view.Playing ? "Пауза" : "Воспроизвести")+"        End   Сейчас",13,muted,25,581,560,StringAlignment.Near,false);
        using(var p=new Pen(quiet,1.4f)) {
            g.DrawArc(p,640,574,8,10,180,180);
            using(var path=Artwork.Round(638,579,12,9,2)) g.DrawPath(p,path);
        }
        Label(g,"Только в памяти",13,muted,658,581,130,StringAlignment.Near,false);
    }
}
