using System;
using System.Drawing;
using System.Windows.Forms;

namespace LyricsMeter
{
    internal sealed class UpdateNotice : Form
    {
        private readonly Label _status;
        private readonly Button _update,_later;
        private readonly Timer _close=new Timer { Interval=12000 };
        internal event EventHandler UpdateRequested;
        internal UpdateNotice(string version)
        {
            AutoScaleMode=AutoScaleMode.Dpi;AutoScaleDimensions=new SizeF(96,96);
            FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;StartPosition=FormStartPosition.Manual;TopMost=true;
            BackColor=Color.FromArgb(30,33,39);ForeColor=Color.FromArgb(247,248,250);Font=new Font(ThemePalette.UiFamily,9);
            ClientSize=new Size(300,118);Padding=new Padding(16);
            var title=new Label { Text="Update available",Bounds=new Rectangle(16,13,245,23),Font=new Font(ThemePalette.UiFamily,11,FontStyle.Bold),ForeColor=ForeColor };
            _status=new Label { Text="LyricsMeter "+version,Bounds=new Rectangle(16,38,265,20),ForeColor=Color.FromArgb(199,207,216) };
            _update=new Button { Text="Update",Bounds=new Rectangle(204,76,79,27),FlatStyle=FlatStyle.Flat,BackColor=Color.FromArgb(228,236,246),ForeColor=Color.FromArgb(28,34,42) };
            _later=new Button { Text="Later",Bounds=new Rectangle(118,76,76,27),FlatStyle=FlatStyle.Flat,ForeColor=Color.FromArgb(222,227,233) };
            _later.FlatAppearance.BorderSize=0;_update.FlatAppearance.BorderSize=0;
            Controls.AddRange(new Control[]{title,_status,_update,_later});
            _later.Click+=(s,e)=>Close();_update.Click+=(s,e)=>{_close.Stop();if(UpdateRequested!=null)UpdateRequested(this,EventArgs.Empty);};
            _close.Tick+=(s,e)=>Close();Shown+=(s,e)=>_close.Start();KeyPreview=true;KeyDown+=(s,e)=>{if(e.KeyCode==Keys.Escape)Close();};
            UpdateRegion();
        }
        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            UpdateRegion();
        }
        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            UpdateRegion();
        }
        private void UpdateRegion()
        {
            if (ClientSize.Width < 1 || ClientSize.Height < 1) return;
            var old = Region;
            float radius = IsHandleCreated ? 12f * this.DeviceScale() : 12f;
            using (var shape = LiquidGlass.RoundedRect(ClientRectangle, radius))
                Region = new Region(shape);
            if (old != null) old.Dispose();
        }
        protected override bool ShowWithoutActivation { get { return true; } }
        internal void DownloadProgress(int percent)
        {if(IsDisposed)return;_close.Stop();_status.Text="Downloading update "+percent+"%";_update.Enabled=false;_later.Text="Cancel";}
        internal void Retry(string text)
        {if(IsDisposed)return;_status.Text=text;_update.Enabled=true;_later.Text="Later";}
        protected override void Dispose(bool disposing){if(disposing)_close.Dispose();base.Dispose(disposing);}
    }
}
