using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using System.Reflection;
using System.Linq;
using Microsoft.Win32;

[assembly: AssemblyTitle("Pulse")]
[assembly: AssemblyDescription("Прозрачный монитор производительности")]
[assembly: AssemblyCompany("Vesvar")]
[assembly: AssemblyProduct("Pulse")]
[assembly: AssemblyCopyright("© 2026 Vesvar")]
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

sealed class Overlay : Form
{
    [StructLayout(LayoutKind.Sequential, Pack=1)]
    struct Blend { public byte op,flags,alpha,format; }
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h,IntPtr after,int x,int y,int w,int hgt,uint flags);
    [DllImport("user32.dll")] static extern bool UpdateLayeredWindow(IntPtr wnd,IntPtr dest,ref Point pos,ref Size size,IntPtr dc,ref Point source,uint key,ref Blend blend,uint flags);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc,IntPtr obj);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr screen,int mode,out uint x,out uint y);
    [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(Point pt,int flags);

    public Overlay() {
        Text="Pulse · Монитор производительности";
        FormBorderStyle=FormBorderStyle.None;
        ShowInTaskbar=false;
        StartPosition=FormStartPosition.Manual;
        AutoScaleMode=AutoScaleMode.None;
        TopMost=true;
        Size=new Size(1,1);
    }
    protected override bool ShowWithoutActivation { get {return true;} }
    protected override CreateParams CreateParams {
        get {
            var cp=base.CreateParams;
            // WS_EX_LAYERED | WS_EX_TRANSPARENT | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW
            cp.ExStyle|=0x80000|0x20|0x08000000|0x80;
            return cp;
        }
    }
    protected override void WndProc(ref Message m)
    {
        if(m.Msg==0x84) {m.Result=new IntPtr(-1);return;} // HTTRANSPARENT
        if(m.Msg==0x21) {m.Result=new IntPtr(3);return;}  // MA_NOACTIVATE
        base.WndProc(ref m);
    }
    protected override void OnPaintBackground(PaintEventArgs e) {}
    public void Present(List<Row> rows,int corner,int opacity,int zoom,string device,DisplayOptions display,LoadHistory history)
    {
        Screen screen=Array.Find(Screen.AllScreens,s=>s.DeviceName==device) ?? Screen.PrimaryScreen;
        Rectangle area=screen.WorkingArea;
        uint dx,dy;
        var monitor=MonitorFromPoint(new Point(area.Left+1,area.Top+1),2);
        float dpi=GetDpiForMonitor(monitor,0,out dx,out dy)==0 ? dx/96f : 1f;
        int pad=(int)Math.Round(dpi*16);
        var layout=Artwork.Measure(rows,display.Mode);
        float scale=Math.Min(dpi*zoom/100f,Math.Min((area.Width-2*pad)/(float)layout.Width,(area.Height-2*pad)/(float)layout.Height));
        using(var b=Artwork.Render(rows,Math.Max(0.25f,scale),opacity,display,history)) {
            var pos=new Point((corner&1)!=0 ? area.Left+pad : area.Right-pad-b.Width,
                              (corner&2)!=0 ? area.Top+pad : area.Bottom-pad-b.Height);
            var zero=new Point();
            var size=b.Size;
            var blend=new Blend{alpha=255,format=1};
            IntPtr dc=CreateCompatibleDC(IntPtr.Zero);
            IntPtr hb=b.GetHbitmap(Color.FromArgb(0));
            IntPtr old=SelectObject(dc,hb);
            try {
                UpdateLayeredWindow(Handle,IntPtr.Zero,ref pos,ref size,dc,ref zero,0,ref blend,2);
                if (!Visible) Show();
                SetWindowPos(Handle,new IntPtr(-1),0,0,0,0,0x13);
            } finally {
                SelectObject(dc,old); DeleteObject(hb); DeleteDC(dc);
            }
        }
    }
}

sealed partial class Pulse : ApplicationContext
{
    [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr context);
    readonly Overlay window=new Overlay();
    readonly NotifyIcon tray=new NotifyIcon();
    readonly ContextMenuStrip menu=new ContextMenuStrip();
    readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer();
    readonly Icon icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
    readonly string config=Path.ChangeExtension(Application.ExecutablePath,".ini");
    readonly string[] corners={"Справа внизу","Слева внизу","Справа вверху","Слева вверху"};
    readonly DisplayOptions display=new DisplayOptions();
    readonly LoadHistory history=new LoadHistory();
    readonly ReplayBuffer replay=new ReplayBuffer();
    ReplayWindow replayWindow;
    readonly System.Diagnostics.Stopwatch clock=System.Diagnostics.Stopwatch.StartNew();
    int corner=0, opacity=0, zoom=100, interval=1000;
    string monitor="";
    bool hidden;
    Sensors sensors;
    List<Row> rows;

    void LoadOptions() {
        try {
            if(!File.Exists(config)) return;
            foreach(string line in File.ReadAllLines(config)) {
                string[] x=line.Split('=');
                if(x.Length!=2) continue;
                if(x[0]=="Screen") monitor=x[1];
                display.Read(x[0],x[1]);
                int n;
                if(!int.TryParse(x[1],out n)) continue;
                if(x[0]=="Corner" && n>=0 && n<=3) corner=n;
                if(x[0]=="Opacity" && n>=0 && n<=100) opacity=n;
                if(x[0]=="Scale" && n>=70 && n<=200) zoom=n;
                if(x[0]=="Refresh" && n>=500 && n<=5000) interval=n;
                if(x[0]=="CheckUpdates") notifyUpdates=n!=0;
            }
        } catch(IOException) {} catch(UnauthorizedAccessException) {}
    }
    void Save() {
        try {
            var settings=new[]{"Corner="+corner,"Opacity="+opacity,"Scale="+zoom,"Refresh="+interval,"Screen="+monitor,"CheckUpdates="+(notifyUpdates ? "1" : "0")};
            File.WriteAllLines(config,settings.Concat(display.Write()));
        } catch(IOException) {} catch(UnauthorizedAccessException) {}
        Repaint();
    }
    void Repaint() {
        if(hidden) window.Hide();
        else if(!checkingAtLaunch && rows!=null) {
            var active=rows.Where(display.IsVisible).ToList();
            if(active.Count==0) window.Hide();
            else window.Present(active,corner,opacity,zoom,monitor,display,history);
        }
    }
    void Toggle() {
        hidden=!hidden;
        if(hidden) {
            history.Clear();
            if(replayWindow!=null) replayWindow.Close();
        }
        ResetReplay();
        Repaint();
    }
    void ResetReplay() {
        replay.Clear();
        sensors.TrackProcesses(!hidden && !display.PrivateMode);
        if(replayWindow!=null) {
            replayWindow.ReadingsChanged();
            replayWindow.Refresh();
        }
    }
    void OpenReplay() {
        if(hidden) return;
        if(replayWindow==null) {
            replayWindow=new ReplayWindow(replay,icon);
            replayWindow.FormClosed+=delegate {replayWindow=null;};
            replayWindow.Show();
        } else {
            if(replayWindow.WindowState==FormWindowState.Minimized) replayWindow.WindowState=FormWindowState.Normal;
            replayWindow.Activate();
        }
    }
    const string RunKey=@"Software\Microsoft\Windows\CurrentVersion\Run";
    const string RunName="Pulse";
    static readonly string RunCommand="\""+Application.ExecutablePath+"\"";
    static bool IsRegistered(RegistryKey key) {
        return key!=null && string.Equals(key.GetValue(RunName) as string,RunCommand,StringComparison.OrdinalIgnoreCase);
    }
    static void ToggleStartup() {
        try {
            using(var key=Registry.CurrentUser.CreateSubKey(RunKey)) {
                if(IsRegistered(key)) key.DeleteValue(RunName,false);
                else if(key.GetValue(RunName)==null) key.SetValue(RunName,RunCommand,RegistryValueKind.String);
                else MessageBox.Show("Имя Pulse в автозагрузке уже занято другой программой.","Pulse");
            }
        } catch(Exception e) {
            MessageBox.Show("Не удалось изменить автозагрузку.\n"+e.Message,"Pulse");
        }
    }
    ToolStripMenuItem Group(string title) {
        var item=new ToolStripMenuItem(title);
        menu.Items.Add(item);
        return item;
    }
    void Choice(ToolStripMenuItem parent,string caption,bool selected,Action select) {
        var item=new ToolStripMenuItem(caption){Checked=selected};
        item.Click+=delegate {select(); Save();};
        parent.DropDownItems.Add(item);
    }
    void DisplayMenu() {
        var style=Group("Вид виджета");
        Choice(style,"Обычный",display.Mode==ViewMode.Classic,()=>display.Mode=ViewMode.Classic);
        Choice(style,"Компактный",display.Mode==ViewMode.Compact,()=>display.Mode=ViewMode.Compact);
        Choice(style,"Графики за минуту",display.Mode==ViewMode.History,()=>display.Mode=ViewMode.History);
        var options=Group("Показатели");
        options.Enabled=rows!=null;
        if(rows!=null) {
            var listed=rows;
            var boxes=new List<ToolStripMenuItem>();
            Action refresh=delegate {
                int count=listed.Count(display.IsVisible);
                for(int i=0;i<listed.Count;i++) {
                    boxes[i].Checked=display.IsVisible(listed[i]);
                    boxes[i].Enabled=!boxes[i].Checked || count>1;
                }
            };
            foreach(var row in listed) {
                string caption=row.Caption(display.PrivateMode).Replace("&","&&");
                var box=new ToolStripMenuItem(caption);
                box.Click+=delegate { if(display.Toggle(rows,row)) Save(); refresh(); };
                boxes.Add(box);
                options.DropDownItems.Add(box);
            }
            options.DropDownItems.Add(new ToolStripSeparator());
            options.DropDownItems.Add("Показать все",null,delegate { display.ShowAll(); Save(); refresh(); });
            options.DropDown.Closing+=delegate(object sender,ToolStripDropDownClosingEventArgs e) {
                if(e.CloseReason==ToolStripDropDownCloseReason.ItemClicked) e.Cancel=true;
            };
            refresh();
        }
        var privacy=Group("Режим для стрима");
        privacy.Checked=display.PrivateMode;
        privacy.Click+=delegate {display.PrivateMode=!display.PrivateMode; ResetReplay(); Save();};
    }
    void BuildMenu() {
        while(menu.Items.Count>0) menu.Items[0].Dispose();
        Group(hidden ? "Показать виджет" : "Скрыть виджет").Click+=delegate {Toggle();};
        var playback=Group("Повтор нагрузки…");
        playback.Enabled=!hidden;
        playback.Click+=delegate {OpenReplay();};
        menu.Items.Add(new ToolStripSeparator());
        DisplayMenu();
        menu.Items.Add(new ToolStripSeparator());
        var position=Group("Угол экрана");
        for(int i=0;i<4;i++) {int n=i; Choice(position,corners[n],n==corner,()=>corner=n);}
        var screens=Screen.AllScreens;
        if(screens.Length>1 || monitor!="") {
            var output=Group("Монитор");
            Choice(output,"Основной",monitor=="",()=>monitor="");
            for(int i=0;i<screens.Length;i++) {
                var s=screens[i]; string name=s.DeviceName;
                Choice(output,(i+1)+"  ·  "+s.Bounds.Width+" × "+s.Bounds.Height,monitor==name,()=>monitor=name);
            }
        }
        var background=Group("Непрозрачность фона");
        foreach(int n in new[]{0,25,45,62,80,95})
            Choice(background,n==0 ? "Без фона" : n+"%",n==opacity,()=>opacity=n);
        var size=Group("Масштаб");
        foreach(int n in new[]{80,90,100,115,130,150})
            Choice(size,n+"%",zoom==n,()=>zoom=n);
        var rate=Group("Интервал измерений");
        foreach(int n in new[]{500,1000,2000,5000})
            Choice(rate,(n/1000.0).ToString("0.#")+" с",interval==n,()=>timer.Interval=interval=n);
        menu.Items.Add(new ToolStripSeparator());
        var startup=Group("Запускать при входе в Windows");
        try {
            using(var key=Registry.CurrentUser.OpenSubKey(RunKey)) startup.Checked=IsRegistered(key);
        } catch(Exception) { startup.Enabled=false; }
        startup.Click+=delegate {ToggleStartup();};
        menu.Items.Add(new ToolStripSeparator());
        AddReleaseMenu();
        menu.Items.Add(new ToolStripSeparator());
        Group("Выход").Click+=delegate { ExitThread(); };
    }
    Pulse() {
        LoadOptions();
        menu.ShowImageMargin=false; menu.ShowCheckMargin=true;
        BuildMenu();
        menu.Opening+=delegate { BuildMenu(); };
        tray.Text="Pulse "+BuildInfo.Version+" · Vesvar · Двойной щелчок — скрыть";
        tray.Icon=icon; tray.ContextMenuStrip=menu;
        tray.BalloonTipClicked+=delegate { if(available!=null) CheckRelease(true); };
        tray.MouseDoubleClick+=delegate(object sender,MouseEventArgs e) { if(e.Button==MouseButtons.Left) Toggle(); };
        tray.MouseClick+=delegate(object sender,MouseEventArgs e) { if(e.Button==MouseButtons.Middle) OpenReplay(); };
        tray.Visible=true;
        sensors=new Sensors();
        sensors.TrackProcesses(!display.PrivateMode);
        window.FormClosed+=delegate {ExitThread();};
        timer.Interval=650;
        timer.Tick+=delegate {
            timer.Interval=interval;
            if(hidden) return;
            rows=sensors.Sample();
            double time=clock.Elapsed.TotalSeconds;
            history.Record(rows,time);
            replay.Add(sensors.Frame(rows,time));
            if(replayWindow!=null) replayWindow.ReadingsChanged();
            Repaint();
        };
        timer.Start();
        ScheduleCheck();
    }
    protected override void Dispose(bool disposing) {
        if(disposing) {
            closing=true;
            if(replayWindow!=null) replayWindow.Dispose();
            updateTimer.Dispose(); timer.Dispose(); tray.Visible=false; tray.Dispose(); menu.Dispose();
            window.Dispose(); sensors.Dispose(); icon.Dispose();
        }
        base.Dispose(disposing);
    }
    [STAThread] static void Main(string[] args) {
        using(var mutex=new Mutex(false,@"Local\Pulse.DM.501BF927-7E90-41F4-B781-C1284691A803")) {
            int wait=args.Length==1 && args[0]=="--after-update" ? 15000 : 0;
            try { if(!mutex.WaitOne(wait)) return; } catch(AbandonedMutexException) {}
            try {
                CultureInfo.CurrentCulture=CultureInfo.GetCultureInfo("ru-RU");
                SetProcessDpiAwarenessContext(new IntPtr(-4));
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                using(var app=new Pulse()) Application.Run(app);
            } finally { mutex.ReleaseMutex(); }
        }
    }
}
