using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;

static class Artwork
{
    static readonly Color[] accents = {
        Color.FromArgb(98,214,255), Color.FromArgb(148,164,255), Color.FromArgb(200,158,255),
        Color.FromArgb(92,225,182), Color.FromArgb(255,199,119)
    };
    internal static GraphicsPath Round(float x,float y,float width,float height,float r)
    {
        var path = new GraphicsPath();
        float d=r*2;
        path.AddArc(x,y,d,d,180,90); path.AddArc(x+width-d,y,d,d,270,90);
        path.AddArc(x+width-d,y+height-d,d,d,0,90); path.AddArc(x,y+height-d,d,d,90,90);
        path.CloseFigure(); return path;
    }
    internal static void Symbol(Graphics g,Kind kind,Color color,float x,float y,float weight)
    {
        var state=g.Save();
        g.TranslateTransform(x,y);
        using(var p=new Pen(color,weight))
        using(var b=new SolidBrush(color)) {
            p.StartCap=p.EndCap=LineCap.Round;
            p.LineJoin=LineJoin.Round;
            switch(kind) {
                case Kind.Cpu:
                    using(var rect=Round(2.5f,2.5f,11,11,2)) g.DrawPath(p,rect);
                    g.DrawRectangle(p,5.8f,5.8f,4.4f,4.4f);
                    for(int i=5;i<=11;i+=3) {
                        g.DrawLine(p,i,.5f,i,2); g.DrawLine(p,i,14,i,15.5f);
                        g.DrawLine(p,.5f,i,2,i); g.DrawLine(p,14,i,15.5f,i);
                    }
                    break;
                case Kind.Ram:
                    using(var rect=Round(.5f,3.5f,15,8.5f,1.5f)) g.DrawPath(p,rect);
                    for(int i=3;i<=13;i+=3) g.DrawLine(p,i,6,i,8.8f);
                    g.DrawLine(p,2,14.4f,6,14.4f); g.DrawLine(p,9,14.4f,14,14.4f);
                    break;
                case Kind.Gpu:
                    using(var rect=Round(.5f,2.5f,15,10.5f,1.7f)) g.DrawPath(p,rect);
                    g.DrawEllipse(p,3,5,5.5f,5.5f);
                    g.DrawLine(p,11,6,13,6); g.DrawLine(p,11,9,13,9);
                    g.DrawLine(p,3,15.2f,9,15.2f);
                    break;
                case Kind.Disk:
                    using(var rect=Round(.7f,8,14.6f,6,1.8f)) g.DrawPath(p,rect);
                    g.DrawLines(p,new PointF[]{new PointF(.9f,9),new PointF(3.2f,2.5f),new PointF(12.8f,2.5f),new PointF(15.1f,9)});
                    g.FillEllipse(b,10.6f,10,2,2);
                    break;
                case Kind.Net:
                    for(int r=4;r<=12;r+=4) g.DrawArc(p,8-r,14-r,2*r,2*r,231,78);
                    g.FillEllipse(b,6.6f,12.4f,2.8f,2.8f);
                    break;
            }
        }
        g.Restore(state);
    }
    static void Text(Graphics g,string s,Font font,Color color,float x,float y,float width,bool right,bool shadow)
    {
        if(string.IsNullOrEmpty(s)) return;
        using(var f=(StringFormat)StringFormat.GenericTypographic.Clone())
        using(var brush=new SolidBrush(color)) {
            f.Alignment=right?StringAlignment.Far:StringAlignment.Near;
            f.LineAlignment=StringAlignment.Center;
            f.FormatFlags|=StringFormatFlags.NoWrap;
            f.Trimming=StringTrimming.EllipsisCharacter;
            var box=new RectangleF(x,y-11,width,22);
            if(shadow) using(var ink=new SolidBrush(Color.FromArgb(208,0,0,0))) {
                box.Offset(0,-1);
                g.DrawString(s,font,ink,box,f);
                box.Offset(0,2);
                g.DrawString(s,font,ink,box,f);
                box.Offset(0,-1);
                box.Offset(1,0); g.DrawString(s,font,ink,box,f); box.Offset(-2,0);
                g.DrawString(s,font,ink,box,f); box.Offset(1,0);
            }
            g.DrawString(s,font,brush,box,f);
        }
    }
    public static Size Measure(List<Row> rows,ViewMode mode) {
        int height=14;
        foreach(var row in rows) height+=RowHeight(row,mode);
        return new Size(mode==ViewMode.Compact ? 222 : 294,height);
    }
    static int RowHeight(Row row,ViewMode mode) {
        if(mode==ViewMode.Compact) return 23;
        if(row.Type==Kind.Net) return 24;
        return mode==ViewMode.History ? 46 : 30;
    }
    static void Bar(Graphics g,float left,float right,int y,Row row,Color accent,bool shadow,bool small)
    {
        float weight=small ? 3f : 2f;
        using(var edge=new Pen(Color.FromArgb(110,0,0,0),weight+1.5f))
        using(var track=new Pen(Color.FromArgb(80,224,234,255),weight))
        using(var fill=new Pen(accent,weight)) {
            edge.StartCap=edge.EndCap=LineCap.Round;
            track.StartCap=track.EndCap=fill.StartCap=fill.EndCap=LineCap.Round;
            if(shadow) g.DrawLine(edge,left,y,right,y);
            g.DrawLine(track,left,y,right,y);
            if(row.Load>0) g.DrawLine(fill,left,y,left+(right-left)*(float)(row.Load/100),y);
        }
    }
    static void Graph(Graphics g,int y,Row row,Color accent,bool shadow,LoadHistory history)
    {
        var area=new RectangleF(35,y+11,247,18);
        var points=history.Points(row,area);
        using(var baseline=new Pen(Color.FromArgb(65,218,234,251),1))
            g.DrawLine(baseline,area.Left,area.Bottom,area.Right,area.Bottom);
        if(points.Length==0) return;
        var last=points[points.Length-1];
        if(points.Length>1) {
            using(var path=new GraphicsPath())
            using(var fill=new LinearGradientBrush(area,Color.FromArgb(106,accent),Color.FromArgb(13,accent),90f))
            using(var line=new Pen(accent,1.6f))
            using(var edge=new Pen(Color.FromArgb(135,0,0,0),3.3f)) {
                path.AddLines(points);
                path.AddLine(last.X,area.Bottom,points[0].X,area.Bottom);
                path.CloseFigure();
                g.FillPath(fill,path);
                line.LineJoin=edge.LineJoin=LineJoin.Round;
                if(shadow) g.DrawLines(edge,points);
                g.DrawLines(line,points);
            }
        }
        using(var marker=new SolidBrush(accent))
            g.FillEllipse(marker,last.X-2.2f,last.Y-2.2f,4.4f,4.4f);
    }
    public static Bitmap Render(List<Row> rows,float scale,int opacity,DisplayOptions display,LoadHistory history)
    {
        var size=Measure(rows,display.Mode);
        int W=size.Width,H=size.Height;
        bool compact=display.Mode==ViewMode.Compact;
        var bmp=new Bitmap((int)Math.Ceiling(W*scale),(int)Math.Ceiling(H*scale),PixelFormat.Format32bppPArgb);
        using(var g=Graphics.FromImage(bmp))
        using(var label=new Font("Segoe UI",13f,FontStyle.Bold,GraphicsUnit.Pixel))
        using(var number=new Font("Segoe UI",14f,FontStyle.Bold,GraphicsUnit.Pixel))
        using(var detail=new Font("Segoe UI",13f,FontStyle.Bold,GraphicsUnit.Pixel)) {
            g.ScaleTransform(scale,scale);
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
            if(opacity>0) {
                using(var shape=Round(.5f,.5f,W-1,H-1,14))
                using(var tint=new SolidBrush(Color.FromArgb(opacity*255/100,13,18,26)))
                using(var stroke=new Pen(Color.FromArgb(opacity*2/3,222,238,255),1)) {
                    g.FillPath(tint,shape); g.DrawPath(stroke,shape);
                }
            }
            Color muted=Color.FromArgb(234,241,252);
            bool shadow=opacity<50;
            int y=compact ? 18 : 19;
            foreach(var r in rows) {
                Color accent=accents[(int)r.Type];
                bool net=r.Type==Kind.Net;
                if(shadow) Symbol(g,r.Type,Color.FromArgb(165,0,0,0),10,y-8,3f);
                Symbol(g,r.Type,accent,10,y-8,1.55f);
                if(!compact || !net)
                    Text(g,r.Caption(display.PrivateMode),label,Color.White,34,y,net ? 54 : 89,false,shadow);
                if(compact && net) {
                    Text(g,r.Detail,detail,muted,31,y,89,false,shadow);
                    Text(g,r.Value,detail,muted,121,y,91,true,shadow);
                } else if(compact) {
                    Bar(g,128,165,y,r,accent,shadow,true);
                    Text(g,r.Value,number,Color.White,167,y,45,true,shadow);
                } else if(net) {
                    Text(g,r.Detail,detail,muted,87,y,95,true,shadow);
                    Text(g,r.Value,detail,muted,186,y,98,true,shadow);
                } else {
                    Text(g,r.Info(display.PrivateMode),detail,muted,123,y,112,true,shadow);
                    Text(g,r.Value,number,Color.White,236,y,48,true,shadow);
                    if(display.Mode==ViewMode.History) Graph(g,y,r,accent,shadow,history);
                    else Bar(g,35,283,y+12,r,accent,shadow,false);
                }
                y+=RowHeight(r,display.Mode);
            }
        }
        return bmp;
    }
}
