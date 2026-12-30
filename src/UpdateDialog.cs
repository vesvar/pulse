using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

internal sealed class UpdateDialog : Form
{
    static readonly Color Canvas=Color.FromArgb(21,26,34);
    static readonly Color Surface=Color.FromArgb(32,40,52);
    static readonly Color Muted=Color.FromArgb(181,195,211);
    static readonly Color Cyan=Color.FromArgb(104,224,251);
    readonly Label status;
    readonly Button install, later;
    readonly Updates.Candidate release;
    bool working;

    Label Caption(string text,int x,int y,int width,int height,float size,Color color,bool bold) {
        var label=new Label {Text=text, Location=new Point(x,y), Size=new Size(width,height),
            ForeColor=color, UseMnemonic=false, TextAlign=ContentAlignment.MiddleLeft,
            Font=new Font(bold?"Segoe UI Semibold":"Segoe UI",size,GraphicsUnit.Pixel)};
        Controls.Add(label); return label;
    }
    Button ActionButton(string text,int left,int width,bool primary) {
        var button=new Button { Text=text, Location=new Point(left,369), Size=new Size(width,40),
            BackColor=primary ? Cyan : Surface, ForeColor=primary ? Canvas : Color.White,
            Font=new Font("Segoe UI Semibold",14,GraphicsUnit.Pixel),
            FlatStyle=FlatStyle.Flat, Cursor=Cursors.Hand, UseVisualStyleBackColor=false };
        button.FlatAppearance.BorderSize=0;
        Controls.Add(button); return button;
    }
    public UpdateDialog(Updates.Candidate version) {
        release=version;
        SuspendLayout();
        AutoScaleDimensions=new SizeF(96,96);
        AutoScaleMode=AutoScaleMode.Dpi;
        ClientSize=new Size(500,435);
        Text="Обновление Pulse";
        Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        FormBorderStyle=FormBorderStyle.FixedDialog;
        StartPosition=FormStartPosition.CenterScreen;
        MaximizeBox=MinimizeBox=false;
        BackColor=Canvas;
        ForeColor=Color.White;
        Font=new Font("Segoe UI",14,GraphicsUnit.Pixel);
        Controls.Add(new PictureBox {Image=Icon.ToBitmap(),SizeMode=PictureBoxSizeMode.Zoom,
            Bounds=new Rectangle(25,21,24,24)});
        Caption("Pulse   /   Vesvar",56,18,400,29,14,Cyan,true);
        Caption("Доступна новая версия",23,53,457,41,27,Color.White,true);
        Caption("Pulse "+BuildInfo.Version+"   →   "+version.Version+"     ·     "+
            Math.Ceiling(version.Size/1024.0)+" КБ",25,95,445,23,14,Muted,false);
        Caption("Что изменилось",25,132,440,27,16,Color.White,true);
        var notes=new TextBox { Bounds=new Rectangle(27,167,447,126), Multiline=true,ReadOnly=true,
            BorderStyle=BorderStyle.None,ForeColor=Color.FromArgb(224,233,243),BackColor=Canvas,
            WordWrap=true,Text=version.Notes,TabStop=false };
        Controls.Add(notes);
        status=Caption("Pulse перезапустится и сохранит ваши настройки.\nGitHub  ·  "+BuildInfo.Repository,
            25,303,449,51,13,Muted,false);
        install=ActionButton("Обновить",321,153,true);
        later=ActionButton("Позже",207,104,false);
        CancelButton=later;
        later.DialogResult=DialogResult.Cancel;
        install.Click+=Install;
        FormClosing+=delegate(object sender,FormClosingEventArgs e) {
            if(working && e.CloseReason==CloseReason.UserClosing) e.Cancel=true;
        };
        Shown+=delegate {
            var measured=TextRenderer.MeasureText(notes.Text,notes.Font,new Size(notes.ClientSize.Width-10,int.MaxValue),
                TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.TextBoxControl);
            if(measured.Height>=notes.ClientSize.Height-3) notes.ScrollBars=ScrollBars.Vertical;
            later.Focus();
        };
        ResumeLayout(true);
    }
    async void Install(object sender,EventArgs e) {
        if(working) return;
        working=true;
        later.Enabled=install.Enabled=false;
        status.ForeColor=Cyan;
        status.Text="Загружаем Pulse "+release.Version+"…";
        try {
            var bytes=await Updates.Download(release);
            if(IsDisposed) return;
            status.Text="Проверяем файл и перезапускаем Pulse…";
            status.Refresh();
            Updates.Install(release,bytes,Application.ExecutablePath,delegate(string path) {
                using(var started=Process.Start(new ProcessStartInfo(path,"--after-update") {
                    UseShellExecute=false, WorkingDirectory=Path.GetDirectoryName(path)
                })) if(started==null) throw new IOException("Не удалось перезапустить Pulse.");
            });
            working=false;
            DialogResult=DialogResult.OK;
        } catch(Exception error) {
            working=false;
            if(IsDisposed) return;
            later.Enabled=install.Enabled=true;
            install.Text="Повторить";
            status.ForeColor=Color.FromArgb(255,172,140);
            status.Text=error is InvalidDataException ? error.Message :
                error is UnauthorizedAccessException ? "Нет доступа к папке Pulse. Переместите программу в доступную для записи папку." :
                "Не удалось установить обновление. Проверьте подключение и доступ к папке Pulse.";
        }
    }
}
