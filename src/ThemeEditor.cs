using System;
using System.Drawing;
using System.Windows.Forms;

namespace LyricsMeter
{
    internal sealed class ThemeEditor : Form
    {
        private CustomTheme _value;
        private readonly bool _systemLight;
        private bool _loading, _ready, _networkSelected;
        private readonly ComboBox _preset = Choice(ThemePalette.Names,8);
        private readonly ComboBox _layout = Choice(new[] { "Sidecar", "Stacked", "Editorial", "Console", "Poster", "Deck", "Classic" },7);
        private readonly ComboBox _material = Choice(new[] { "Solid", "Liquid glass", "Frosted" },3);
        private readonly ComboBox _appearance = Choice(new[] { "System", "Light", "Dark" },3);
        private readonly ComboBox _font = Choice(new[] { "Preset", "Editorial", "Monospace", "System" },4);
        private readonly NumericUpDown _radius = new NumericUpDown { Minimum=0,Maximum=32 };
        private readonly NumericUpDown _opacity = new NumericUpDown { Minimum=18,Maximum=100 };
        private readonly Button _down = new Button { Text="Download",FlatStyle=FlatStyle.Flat };
        private readonly Button _up = new Button { Text="Upload",FlatStyle=FlatStyle.Flat };
        private readonly CheckBox _compact = new CheckBox { Text="Compact",AutoSize=true };
        private readonly CheckBox _art = new CheckBox { Text="Artwork",AutoSize=true };
        private readonly CheckBox _lyrics = new CheckBox { Text="Lyrics",AutoSize=true };
        private readonly CheckBox _graph = new CheckBox { Text="Graph",AutoSize=true };
        private readonly Panel _previewArea = new Panel { Dock=DockStyle.Fill };
        private readonly MusicPopup _player = new MusicPopup();
        private readonly FlyoutForm _network = new FlyoutForm();
        private readonly double[] _historyDown = new double[36], _historyUp = new double[36];

        internal ThemeEditor(bool systemLight)
        {
            _systemLight=systemLight;_value=CustomTheme.Load();
            Text="Custom appearance";Font=new Font(ThemePalette.UiFamily,9);FormBorderStyle=FormBorderStyle.FixedDialog;
            MaximizeBox=MinimizeBox=false;ShowInTaskbar=false;StartPosition=FormStartPosition.CenterScreen;
            AutoScaleMode=AutoScaleMode.Dpi;ClientSize=new Size(780,562);
            var palette=ThemePalette.For(0,systemLight);BackColor=palette.CardMid;ForeColor=palette.Ink;
            var root=new TableLayoutPanel { Dock=DockStyle.Fill,Padding=new Padding(22),ColumnCount=2,RowCount=2 };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,323));root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            root.RowStyles.Add(new RowStyle(SizeType.Percent,100));root.RowStyles.Add(new RowStyle(SizeType.Absolute,44));Controls.Add(root);
            var fields=new TableLayoutPanel { Dock=DockStyle.Fill,ColumnCount=2,RowCount=11,Padding=new Padding(0,0,23,0) };
            fields.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,98));fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            for(int i=0;i<10;i++)fields.RowStyles.Add(new RowStyle(SizeType.Absolute,39));
            fields.RowStyles.Add(new RowStyle(SizeType.Percent,100));root.Controls.Add(fields,0,0);
            AddField(fields,"Start from",_preset,0);AddField(fields,"Layout",_layout,1);AddField(fields,"Surface",_material,2);
            AddField(fields,"Appearance",_appearance,3);AddField(fields,"Typography",_font,4);AddField(fields,"Corners (px)",_radius,5);AddField(fields,"Opacity (%)",_opacity,6);
            var accents=new FlowLayoutPanel { Dock=DockStyle.Fill,WrapContents=false,Padding=Padding.Empty,Margin=Padding.Empty };
            _down.Size=_up.Size=new Size(88,29);accents.Controls.AddRange(new Control[] { _down,_up });AddField(fields,"Accents",accents,7);
            var toggles=new FlowLayoutPanel { Dock=DockStyle.Fill,WrapContents=true,Padding=new Padding(0,4,0,0) };
            toggles.Controls.AddRange(new Control[] { _art,_lyrics,_graph,_compact });fields.Controls.Add(toggles,0,8);fields.SetColumnSpan(toggles,2);fields.SetRowSpan(toggles,2);
            var preview=new TableLayoutPanel { Dock=DockStyle.Fill,ColumnCount=1,RowCount=2 };
            preview.RowStyles.Add(new RowStyle(SizeType.Absolute,35));preview.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            var switcher=new FlowLayoutPanel { Dock=DockStyle.Fill };
            var playerButton=new Button { Text="Player",AutoSize=true,FlatStyle=FlatStyle.Flat };
            var networkButton=new Button { Text="Network",AutoSize=true,FlatStyle=FlatStyle.Flat };
            switcher.Controls.AddRange(new Control[] { playerButton,networkButton });preview.Controls.Add(switcher,0,0);preview.Controls.Add(_previewArea,0,1);root.Controls.Add(preview,1,0);
            playerButton.Click+=(s,e)=>{_networkSelected=false;RefreshPreview();};networkButton.Click+=(s,e)=>{_networkSelected=true;RefreshPreview();};
            var buttons=new FlowLayoutPanel { Dock=DockStyle.Fill,FlowDirection=FlowDirection.RightToLeft,WrapContents=false,Padding=new Padding(0,8,0,0) };
            var save=new Button { Text="Save",AutoSize=true };var cancel=new Button { Text="Cancel",DialogResult=DialogResult.Cancel,AutoSize=true };var reset=new Button { Text="Reset",AutoSize=true };
            buttons.Controls.AddRange(new Control[] { save,cancel,reset });root.Controls.Add(buttons,0,1);root.SetColumnSpan(buttons,2);AcceptButton=save;CancelButton=cancel;
            save.Click+=(s,e)=>{ReadFields();try{_value.Save();DialogResult=DialogResult.OK;Close();}catch(Exception ex){MessageBox.Show(this,ex.Message,"Could not save appearance",MessageBoxButtons.OK,MessageBoxIcon.Error);}};
            reset.Click+=(s,e)=>{_value=new CustomTheme();FillFields();RefreshPreview();};
            _down.Click+=(s,e)=>PickColor(true);_up.Click+=(s,e)=>PickColor(false);
            _preset.SelectedIndexChanged+=(s,e)=> {
                if(_loading)return;var t=ThemePalette.For(_preset.SelectedIndex,_systemLight);
                _value.BasePreset=_preset.SelectedIndex;_value.Layout=(int)t.Layout;_value.Material=(int)t.Material;
                _value.Radius=(int)t.Radius;_value.Opacity=t.SurfaceOpacity;_value.Down=t.Down.ToArgb();_value.Up=t.Up.ToArgb();_value.Font=0;
                _value.Appearance=t.Light?1:2;FillFields();RefreshPreview();
            };
            foreach(var c in new[] { _layout,_material,_appearance,_font })c.SelectedIndexChanged+=(s,e)=>Changed();
            _radius.ValueChanged+=(s,e)=>Changed();_opacity.ValueChanged+=(s,e)=>Changed();
            foreach(var c in new[] { _compact,_art,_lyrics,_graph })c.CheckedChanged+=(s,e)=>Changed();
            for(int i=0;i<_historyDown.Length;i++) { _historyDown[i]=(1.7+Math.Sin(i*.7)*.6+Math.Cos(i*1.7)*.4)*1024*1024;_historyUp[i]=(.35+Math.Sin(i*.9)*.14)*1024*1024; }
            FillFields();Shown+=(s,e)=>{_ready=true;RefreshPreview();Activate();};Move+=(s,e)=>PlacePreview();Resize+=(s,e)=>PlacePreview();
        }
        private static ComboBox Choice(string[] items,int count)
        { var c=new ComboBox { DropDownStyle=ComboBoxStyle.DropDownList,Dock=DockStyle.Fill };for(int i=0;i<count;i++)c.Items.Add(items[i]);return c; }
        private static void AddField(TableLayoutPanel panel,string label,Control field,int row)
        { panel.Controls.Add(new Label { Text=label,Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft },0,row);field.Dock=DockStyle.Fill;field.Margin=new Padding(0,5,0,5);panel.Controls.Add(field,1,row); }
        private void FillFields()
        {
            _loading=true;
            _preset.SelectedIndex=_value.BasePreset;_layout.SelectedIndex=_value.Layout;_material.SelectedIndex=_value.Material;_appearance.SelectedIndex=_value.Appearance;_font.SelectedIndex=_value.Font;
            _radius.Value=_value.Radius;_opacity.Value=_value.Opacity;_compact.Checked=_value.Compact;_art.Checked=_value.ShowArt;_lyrics.Checked=_value.ShowLyrics;_graph.Checked=_value.ShowGraph;
            _down.BackColor=Color.FromArgb(_value.Down);_up.BackColor=Color.FromArgb(_value.Up);
            _down.ForeColor=_down.BackColor.GetBrightness()>.55?Color.FromArgb(30,40,40):Color.White;_up.ForeColor=_up.BackColor.GetBrightness()>.55?Color.FromArgb(30,40,40):Color.White;
            _opacity.Enabled=_value.Material!=0;_loading=false;
        }
        private void ReadFields()
        { _value.BasePreset=_preset.SelectedIndex;_value.Layout=_layout.SelectedIndex;_value.Material=_material.SelectedIndex;_value.Appearance=_appearance.SelectedIndex;_value.Font=_font.SelectedIndex;_value.Radius=(int)_radius.Value;_value.Opacity=(int)_opacity.Value;_value.Compact=_compact.Checked;_value.ShowArt=_art.Checked;_value.ShowLyrics=_lyrics.Checked;_value.ShowGraph=_graph.Checked; }
        private void Changed() { if(_loading)return;ReadFields();_opacity.Enabled=_value.Material!=0;RefreshPreview(); }
        private void PickColor(bool down)
        { using(var dialog=new ColorDialog { Color=Color.FromArgb(down?_value.Down:_value.Up),FullOpen=true })if(dialog.ShowDialog(this)==DialogResult.OK){if(down)_value.Down=dialog.Color.ToArgb();else _value.Up=dialog.Color.ToArgb();FillFields();RefreshPreview();} }
        private void RefreshPreview()
        {
            if(!_ready)return;
            var theme=ThemePalette.For(8,_systemLight,_value);
            if(_networkSelected)
            {
                _player.Hide();_network.ApplyTheme(theme);_network.Render(theme,3.1e6,450000,5.26e6,1.025e6,1331439862,299892736,true,_historyDown,_historyUp,0);
                if(_network.Owner!=this)_network.Owner=this;
                if(!_network.Visible)_network.Show();
            }
            else
            {
                _network.Hide();_player.Preview(theme);
                if(_player.Owner!=this)_player.Owner=this;
                if(!_player.Visible)_player.Show();
            }
            PlacePreview();
        }
        private void PlacePreview()
        {
            if(!_ready)return;Form popup=_networkSelected?(Form)_network:_player;
            Rectangle target=_previewArea.RectangleToScreen(_previewArea.ClientRectangle);
            popup.Location=new Point(target.Left+Math.Max(0,(target.Width-popup.Width)/2),target.Top+Math.Max(0,(target.Height-popup.Height)/2));
        }
        protected override void Dispose(bool disposing)
        { if(disposing){_player.Dispose();_network.Dispose();}base.Dispose(disposing); }
    }
}
