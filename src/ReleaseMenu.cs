using System;
using System.Diagnostics;
using System.IO;
using System.Windows.Forms;
using System.Threading.Tasks;

sealed partial class Pulse
{
    readonly Timer updateTimer=new Timer();
    bool notifyUpdates=true, busy, closing, checkingAtLaunch;
    Version notified;
    string status;
    Updates.Candidate available;

    void ScheduleCheck() {
        checkingAtLaunch=Updates.Configured && notifyUpdates;
        updateTimer.Interval=5*60*1000;
        updateTimer.Tick+=delegate { CheckRelease(false); };
        updateTimer.Enabled=checkingAtLaunch;
        if(checkingAtLaunch) Application.Idle+=FirstCheck;
    }
    void FirstCheck(object sender,EventArgs e) {
        Application.Idle-=FirstCheck;
        CheckRelease(false);
    }
    void OpenLink(string url) {
        try { Process.Start(new ProcessStartInfo(url){ UseShellExecute=true }); }
        catch(Exception) { MessageBox.Show("Откройте в браузере\n"+url,"Pulse"); }
    }
    void AddReleaseMenu() {
        string action=available==null ? "Проверить обновления…" : "Обновить до "+available.Version+"…";
        var check=Group(busy ? status : action);
        check.Enabled=!busy;
        check.Click+=delegate { CheckRelease(true); };
        if(Updates.Configured) {
            var auto=Group("Автопроверка обновлений");
            auto.Checked=notifyUpdates;
            auto.Click+=delegate {
                notifyUpdates=!notifyUpdates;
                updateTimer.Enabled=notifyUpdates;
                Save();
                if(notifyUpdates) CheckRelease(false);
            };
            Group("Выпуски на GitHub").Click+=delegate { OpenLink(Updates.Project+"/releases"); };
            Group("Исходный код").Click+=delegate { OpenLink(Updates.Project); };
        }
        Group("О Pulse "+BuildInfo.Version).Click+=delegate {
            string source=Updates.Configured ? Updates.Project : "Локальная сборка без канала обновлений";
            MessageBox.Show("Pulse "+BuildInfo.Version+"\nМонитор производительности Windows\n\n"+
                "Разработано компанией Vesvar\n\n"+
                "Открытый исходный код · Лицензия MIT\n"+source,"О программе Pulse",
                MessageBoxButtons.OK,MessageBoxIcon.Information);
        };
        Group("Лицензия MIT").Click+=delegate {
            using(var stream=typeof(Pulse).Assembly.GetManifestResourceStream("LICENSE"))
            using(var reader=new StreamReader(stream))
                MessageBox.Show(reader.ReadToEnd(),"Pulse · MIT");
        };
    }

    async void CheckRelease(bool manual) {
        if(busy || closing) return;
        if(!Updates.Configured) {
            if(manual) MessageBox.Show("Эта сборка пока не привязана к GitHub.\n"+
                "Для получения обновлений скачайте Pulse.exe из первого публичного выпуска проекта.",
                "Pulse "+BuildInfo.Version);
            return;
        }
        busy=true;
        status="Проверка обновлений…";
        try {
            var check=Updates.Check();
            if(checkingAtLaunch && await Task.WhenAny(check,Task.Delay(2500))!=check && !closing) {
                // A slow or offline connection must not keep the widget hidden.
                checkingAtLaunch=false;
                Repaint();
            }
            var release=await check;
            if(closing || (!manual && !notifyUpdates)) return;
            available=release;
            if(release==null) {
                if(manual) MessageBox.Show("Установлена актуальная версия Pulse "+BuildInfo.Version+".","Pulse");
                return;
            }
            if(!manual && !checkingAtLaunch) {
                if(notified!=release.Version) {
                    notified=release.Version;
                    tray.ShowBalloonTip(9000,"Доступна новая версия Pulse "+release.Version,
                        "Нажмите, чтобы посмотреть изменения и обновить Pulse.",ToolTipIcon.Info);
                }
                return;
            }
            notified=release.Version;
            status="Доступна версия "+release.Version;
            using(var dialog=new UpdateDialog(release)) {
                if(dialog.ShowDialog()==DialogResult.OK) {
                    closing=true;
                    ExitThread();
                }
            }
        } catch(Exception error) {
            if(manual && !closing) {
                string reason=error is IOException || error is InvalidDataException
                    ? error.Message : "Проверьте доступ к GitHub и повторите попытку.";
                MessageBox.Show("Не удалось проверить обновления.\n"+reason,"Pulse",
                    MessageBoxButtons.OK,MessageBoxIcon.Warning);
            }
        } finally {
            busy=false;
            if(checkingAtLaunch && !closing) {
                checkingAtLaunch=false;
                Repaint();
            }
        }
    }
}
