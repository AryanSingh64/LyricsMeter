using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace LyricsMeter
{
    public partial class MainForm
    {
        private readonly UpdateClient _updateClient=new UpdateClient();
        private readonly UpdateState _updateState=UpdateState.Load();
        private readonly System.Windows.Forms.Timer _updateChecks=new System.Windows.Forms.Timer { Interval=15000 };
        private readonly CancellationTokenSource _updateLifetime=new CancellationTokenSource();
        private ToolStripMenuItem _updatesMenu,_checkUpdates,_installUpdate;
        private AppUpdate _availableUpdate;
        private UpdateNotice _updateNotice;
        private CancellationTokenSource _noticeLifetime;
        private Icon _badgedIcon;
        private bool _checkingUpdate,_downloadUpdate,_pendingNotice,_updatesDisposed;
        private DateTime _nextNoticeAttempt;
        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [StructLayout(LayoutKind.Sequential)] private struct UpdateRect { internal int Left,Top,Right,Bottom; }
        [DllImport("user32.dll",EntryPoint="GetWindowRect")] private static extern bool ReadUpdateRect(IntPtr window,out UpdateRect rect);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] private static extern int GetClassName(IntPtr window,StringBuilder name,int max);
        [DllImport("user32.dll")] private static extern bool DestroyIcon(IntPtr icon);

        private void BuildUpdatesMenu()
        {
            _updatesMenu=new ToolStripMenuItem("Updates");
            _installUpdate=new ToolStripMenuItem("Update available",null,(s,e)=>ShowUpdateNotice(true)) { Visible=false };
            _checkUpdates=new ToolStripMenuItem("Check for updates",null,(s,e)=>CheckUpdates(true));
            var automatic=new ToolStripMenuItem("Check automatically") { CheckOnClick=true,Checked=_updateState.Automatic };
            automatic.CheckedChanged+=(s,e)=>{
                _updateState.Automatic=automatic.Checked;_updateState.Save();
                if(automatic.Checked){_updateChecks.Interval=15000;_updateChecks.Start();}
                else{_updateChecks.Stop();_pendingNotice=false;}
            };
            _updatesMenu.DropDownItems.Add(_installUpdate);_updatesMenu.DropDownItems.Add(_checkUpdates);_updatesMenu.DropDownItems.Add(automatic);
            _contextMenu.Items.Add(_updatesMenu);
        }
        private void InitializeUpdates()
        {
            SetAvailableUpdate(UpdateClient.Parse(_updateState.Pending,UpdateClient.Current));
            _updateChecks.Tick+=(s,e)=>{
                _updateChecks.Interval=6*60*60*1000;
                if(_updateState.Due(DateTime.UtcNow))CheckUpdates(false);
            };
            if(_updateState.Automatic)_updateChecks.Start();
        }
        private async void CheckUpdates(bool manual, bool suppressNotice = false)
        {
            if(_checkingUpdate||IsDisposed||Disposing)return;
            _checkingUpdate=true;_checkUpdates.Enabled=false;_updateState.LastCheck=DateTime.UtcNow;
            try
            {
                var update=await _updateClient.CheckAsync(UpdateClient.Current,_updateLifetime.Token);
                if(IsDisposed||Disposing)return;
                SetAvailableUpdate(update);_updateState.Pending=UpdateClient.Cache(update);_updateState.Save();
                if(manual)
                {
                    if(update!=null)ShowUpdateNotice(true);
                    else MessageBox.Show("You're up to date.","LyricsMeter",MessageBoxButtons.OK,MessageBoxIcon.Information);
                }
                else if(!suppressNotice) TryShowUpdateNotice();
            }
            catch(OperationCanceledException){if(manual&&!IsDisposed&&!Disposing)MessageBox.Show("Couldn't check for updates. Try again later.","LyricsMeter");}
            catch(Exception ex)
            {
                if(!(ex is System.Net.Http.HttpRequestException)&&!(ex is IOException)&&!(ex is System.Runtime.Serialization.SerializationException))
                    System.Diagnostics.Trace.WriteLine(ex);
                if(manual&&!IsDisposed&&!Disposing)MessageBox.Show("Couldn't check for updates. Try again later.","LyricsMeter");
            }
            finally
            {
                _checkingUpdate=false;_updateState.Save();
                if(!IsDisposed&&!Disposing)_checkUpdates.Enabled=true;
            }
        }
        private void SetAvailableUpdate(AppUpdate update)
        {
            _availableUpdate=update;_pendingNotice=_updateState.Automatic&&_updateState.ShouldNotify(update);
            _installUpdate.Visible=update!=null;if(update!=null)_installUpdate.Text="Update to "+update.DisplayVersion;
            var previousImage=_updatesMenu.Image;_updatesMenu.Image=update==null?null:UpdateDot();if(previousImage!=null)previousImage.Dispose();
            Icon previous=_badgedIcon;_badgedIcon=update==null?null:BadgedIcon(_appIcon??SystemIcons.Application);
            _trayAccess.Icon=_badgedIcon??_appIcon??SystemIcons.Application;
            _trayAccess.Text=update==null?DISPLAY_NAME:"LyricsMeter - update available";if(previous!=null)previous.Dispose();
            SyncSettingsPopup();
            RenderLayered();
        }
        private static Bitmap UpdateDot()
        {var b=new Bitmap(16,16);using(var g=Graphics.FromImage(b)){g.SmoothingMode=SmoothingMode.AntiAlias;using(var p=new SolidBrush(Color.FromArgb(241,84,89)))g.FillEllipse(p,5,5,7,7);}return b;}
        private static Icon BadgedIcon(Icon source)
        {
            using(var b=new Bitmap(32,32))using(var g=Graphics.FromImage(b))
            {
                g.DrawIcon(source,new Rectangle(0,0,32,32));g.SmoothingMode=SmoothingMode.AntiAlias;
                using(var p=new SolidBrush(Color.FromArgb(241,84,89)))g.FillEllipse(p,23,1,8,8);
                IntPtr handle=b.GetHicon();try{return (Icon)Icon.FromHandle(handle).Clone();}finally{DestroyIcon(handle);}
            }
        }
        private void DrawUpdateIndicator(Graphics g,int width)
        {
            if(_availableUpdate==null)return;g.SmoothingMode=SmoothingMode.AntiAlias;
            using(var brush=new SolidBrush(Color.FromArgb(241,84,89)))g.FillEllipse(brush,width-8*_dpiScale,3*_dpiScale,5*_dpiScale,5*_dpiScale);
        }
        private bool FullscreenForeground()
        {
            IntPtr foreground=GetForegroundWindow();if(foreground==IntPtr.Zero)return false;
            var name=new StringBuilder(64);GetClassName(foreground,name,name.Capacity);
            if(name.ToString()=="Progman"||name.ToString()=="WorkerW"||name.ToString()=="Shell_TrayWnd")return false;
            UpdateRect r;if(!ReadUpdateRect(foreground,out r))return false;
            var rectangle=Rectangle.FromLTRB(r.Left,r.Top,r.Right,r.Bottom);
            return rectangle.Contains(Screen.FromRectangle(rectangle).Bounds);
        }
        private void TryShowUpdateNotice()
        {
            if(!_pendingNotice||IsDisposed||Disposing||_contextMenu.Visible||DateTime.UtcNow<_nextNoticeAttempt||FullscreenForeground())return;
            ShowUpdateNotice(false);
        }
        private void ShowUpdateNotice(bool manual)
        {
            if(_availableUpdate==null||IsDisposed||Disposing)return;
            if(_updateNotice!=null&&!_updateNotice.IsDisposed){if(manual)_updateNotice.BringToFront();return;}
            var update=_availableUpdate;var notice=new UpdateNotice(update.DisplayVersion);_updateNotice=notice;
            if(_noticeLifetime!=null)_noticeLifetime.Dispose();
            var lifetime=CancellationTokenSource.CreateLinkedTokenSource(_updateLifetime.Token);_noticeLifetime=lifetime;
            notice.UpdateRequested+=(s,e)=>InstallUpdate(update,notice,lifetime.Token);
            notice.FormClosed+=(s,e)=>{lifetime.Cancel();if(ReferenceEquals(_updateNotice,notice))_updateNotice=null;};
            notice.CreateControl();
            Rectangle anchor=_display.IsHandleCreated?WidgetBounds:Screen.PrimaryScreen.WorkingArea;
            var work=Screen.FromRectangle(anchor).WorkingArea;
            notice.Location=new Point(Math.Max(work.Left,Math.Min(anchor.Right-notice.Width,work.Right-notice.Width)),Math.Max(work.Top,Math.Min(anchor.Top-notice.Height-12,work.Bottom-notice.Height-12)));
            try
            {
                if (notice.Owner != this) notice.Owner = this;
                if (!notice.Visible) notice.Show();
                _pendingNotice=false;_updateState.NotifiedTag=update.Tag;_updateState.Save();
            }
            catch(System.ComponentModel.Win32Exception){notice.Dispose();_updateNotice=null;_nextNoticeAttempt=DateTime.UtcNow.AddMinutes(1);}
        }
        private async void InstallUpdate(AppUpdate update,UpdateNotice notice,CancellationToken token)
        {
            if(_downloadUpdate)return;
            if(!update.CanInstall){try{Process.Start(new ProcessStartInfo(update.Page){UseShellExecute=true});notice.Close();}catch(System.ComponentModel.Win32Exception){notice.Retry("Couldn't open the release page.");}return;}
            _downloadUpdate=true;notice.DownloadProgress(0);
            try
            {
                string directory=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"LyricsMeter","Updates");
                var progress=new Progress<int>(p=>{if(!notice.IsDisposed)notice.DownloadProgress(p);});
                string installer=await _updateClient.DownloadAsync(update,directory,progress,token);
                token.ThrowIfCancellationRequested();SavePreferences();
                Process.Start(new ProcessStartInfo(installer){UseShellExecute=true});Application.Exit();
            }
            catch(OperationCanceledException){}
            catch(Exception ex)
            {
                Trace.WriteLine(ex);if(!notice.IsDisposed)notice.Retry("Couldn't update. Try again later.");
            }
            finally{_downloadUpdate=false;}
        }
        private void DisposeUpdates()
        {
            if(_updatesDisposed)return;_updatesDisposed=true;
            _updateChecks.Stop();_updateChecks.Dispose();_updateLifetime.Cancel();
            if(_noticeLifetime!=null)_noticeLifetime.Cancel();
            if(_updateNotice!=null){_updateNotice.Close();_updateNotice.Dispose();}
            if(_noticeLifetime!=null)_noticeLifetime.Dispose();_updateClient.Dispose();_updateLifetime.Dispose();
            if(_badgedIcon!=null)_badgedIcon.Dispose();
            if(_updatesMenu!=null&&_updatesMenu.Image!=null){_updatesMenu.Image.Dispose();_updatesMenu.Image=null;}
        }
    }
}
