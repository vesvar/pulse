using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

sealed class ReplayWindow : Form
{
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd,int attribute,ref int value,int size);
    readonly Playback view;
    readonly Timer timer=new Timer {Interval=50};
    readonly Stopwatch watch=new Stopwatch();
    int hot=-1,mouseX=-1;
    bool dragging;

    public ReplayWindow(ReplayBuffer data,Icon icon) {
        view=new Playback(data);
        Text="Pulse  ·  Повтор нагрузки  ·  Vesvar";
        Icon=icon;
        DoubleBuffered=true;
        AutoScaleMode=AutoScaleMode.None;
        FormBorderStyle=FormBorderStyle.FixedSingle;
        MaximizeBox=false;
        StartPosition=FormStartPosition.CenterScreen;
        BackColor=Color.FromArgb(16,20,29);
        var area=Screen.FromPoint(Cursor.Position).WorkingArea;
        float dpi;
        using(var g=CreateGraphics()) dpi=g.DpiX/96f;
        float scale=Math.Min(dpi,Math.Min((area.Width-32f)/ReplayArt.Width,(area.Height-80f)/ReplayArt.Height));
        ClientSize=new Size((int)(ReplayArt.Width*scale),(int)(ReplayArt.Height*scale));
        timer.Tick+=delegate {
            int before=view.Selection;
            view.Advance(watch.Elapsed.TotalSeconds);
            watch.Restart();
            if(!view.Playing || before!=view.Selection) UpdateView();
        };
    }
    protected override void OnHandleCreated(EventArgs e) {
        base.OnHandleCreated(e);
        int dark=1;
        DwmSetWindowAttribute(Handle,20,ref dark,sizeof(int));
    }
    void UpdateView() {
        if(view.Playing && !timer.Enabled) watch.Restart();
        timer.Enabled=view.Playing;
        Invalidate();
    }
    public void ReadingsChanged() {
        view.Synchronize();
        if(view.Live) UpdateView();
    }
    protected override void OnPaint(PaintEventArgs e) {
        if(ClientSize.Width<1 || ClientSize.Height<1) return;
        e.Graphics.ScaleTransform(ClientSize.Width/(float)ReplayArt.Width,ClientSize.Height/(float)ReplayArt.Height);
        ReplayArt.Draw(e.Graphics,view,hot,mouseX);
    }
    Point Map(MouseEventArgs e) {
        return new Point(e.X*ReplayArt.Width/Math.Max(1,ClientSize.Width),e.Y*ReplayArt.Height/Math.Max(1,ClientSize.Height));
    }
    void Seek(int x) {
        mouseX=x;
        view.Seek((x-ReplayArt.Plot.Left)/(double)ReplayArt.Plot.Width);
        UpdateView();
    }
    protected override void OnMouseDown(MouseEventArgs e) {
        base.OnMouseDown(e);
        if(e.Button!=MouseButtons.Left) return;
        var pos=Map(e);
        int action=ReplayArt.Hit(pos);
        if(action<0) return;
        if(action<4) view.Channel=action;
        else if(action==ReplayArt.Play) view.TogglePlay();
        else if(action==ReplayArt.Peak) view.Jump(view.Peak(view.Channel));
        else if(action==ReplayArt.Now) view.Now();
        else if(action==ReplayArt.Seek) {
            dragging=true; Capture=true;
            Seek(pos.X); return;
        } else view.ChangeSpan(ReplayArt.Spans[action-ReplayArt.Range]);
        UpdateView();
    }
    protected override void OnMouseMove(MouseEventArgs e) {
        base.OnMouseMove(e);
        var pos=Map(e);
        if(dragging) {Seek(pos.X); return;}
        int next=ReplayArt.Hit(pos);
        if(next==hot && (next!=ReplayArt.Seek || mouseX==pos.X)) return;
        mouseX=pos.X;
        hot=next;
        Cursor=hot==ReplayArt.Seek ? Cursors.SizeWE : hot<0 ? Cursors.Default : Cursors.Hand;
        Invalidate();
    }
    protected override void OnMouseUp(MouseEventArgs e) {
        dragging=false;
        base.OnMouseUp(e);
    }
    protected override void OnMouseCaptureChanged(EventArgs e) {
        if(!Capture) dragging=false;
        base.OnMouseCaptureChanged(e);
    }
    protected override void OnMouseLeave(EventArgs e) {
        hot=-1; Cursor=Cursors.Default; Invalidate();
        base.OnMouseLeave(e);
    }
    protected override bool ProcessCmdKey(ref Message msg,Keys key) {
        switch(key) {
            case Keys.Escape: Close(); return true;
            case Keys.Space: view.TogglePlay(); break;
            case Keys.Left: view.Step(-1); break;
            case Keys.Right: view.Step(1); break;
            case Keys.End: view.Now(); break;
            case Keys.Home: view.Jump(view.Peak(view.Channel)); break;
            case Keys.D1: case Keys.D2: case Keys.D3: case Keys.D4: view.Channel=key-Keys.D1; break;
            default: return base.ProcessCmdKey(ref msg,key);
        }
        UpdateView();
        return true;
    }
    protected override void Dispose(bool disposing) {
        if(disposing) timer.Dispose();
        base.Dispose(disposing);
    }
}
