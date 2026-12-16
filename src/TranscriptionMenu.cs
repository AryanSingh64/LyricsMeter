using System;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace LyricsMeter
{
    public partial class MainForm
    {
        private CancellationTokenSource _transcription;
        private string _transcriptionLine;
        private ToolStripMenuItem _transcriptionStart, _transcriptionStatus;

        private void BuildTranscriptionMenu()
        {
            var menu = new ToolStripMenuItem("AI transcription (Beta)");
            _transcriptionStart = new ToolStripMenuItem("Start...");
            _transcriptionStatus = new ToolStripMenuItem("Off") { Enabled = false };
            _transcriptionStart.Click += (s, e) => { if (_transcription != null) StopTranscription(); else StartTranscription(); RefreshLayout(); };
            menu.DropDownItems.Add(_transcriptionStatus);
            menu.DropDownItems.Add(_transcriptionStart);
            menu.DropDownItems.Add("API settings...", null, (s, e) => EditTranscriptionSettings());
            _contextMenu.Items.Add(menu);
        }

        private void StopTranscription()
        {
            var active = _transcription;
            _transcription = null;
            if (active != null) active.Cancel();
            _transcriptionLine = null;
            if (_musicPopup != null && !_musicPopup.IsDisposed) _musicPopup.SetTranscription(null);
            if (_transcriptionStart != null) _transcriptionStart.Text = "Start...";
            if (_transcriptionStatus != null) _transcriptionStatus.Text = "Off";
        }

        private async void StartTranscription()
        {
            if (_nowPlaying == null || !_showTaskbarText)
            {
                MessageBox.Show(this, "Play media and enable taskbar lyrics first.", "AI transcription (Beta)");
                return;
            }
            TranscriptionSettings settings;
            try { settings = TranscriptionSettings.Load(); }
            catch (Exception) { MessageBox.Show(this, "Could not read the saved API settings.", "AI transcription (Beta)"); return; }
            if (!TranscriptionSettings.ValidEndpoint(settings.Endpoint) || string.IsNullOrWhiteSpace(settings.Key) || string.IsNullOrWhiteSpace(settings.Model))
            {
                EditTranscriptionSettings();
                return;
            }
            if (MessageBox.Show(this,
                "Send audio from your default Windows output device to " + new Uri(settings.Endpoint).Host + "?\n\n" +
                "This includes sounds from other apps, but not your microphone. Your provider may charge for each request.\n\n" +
                "Text arrives after each 8-second chunk plus network time. Singing may be inaccurate. Stops on a song/source change or after 15 minutes. Audio is not saved to disk.",
                "Start AI transcription (Beta)", MessageBoxButtons.OKCancel, MessageBoxIcon.Information) != DialogResult.OK) return;

            var request = new CancellationTokenSource();
            _transcription = request;
            _transcriptionStart.Text = "Stop";
            _transcriptionStatus.Text = "Listening (Beta)...";
            try
            {
                await Task.Run(() => LiveTranscription.RunAsync(settings, text => {
                    if (IsDisposed || Disposing || !IsHandleCreated || request.IsCancellationRequested) return;
                    try
                    {
                        BeginInvoke((Action)(() => {
                            if (_transcription != request || request.IsCancellationRequested) return;
                            _transcriptionLine = text.Replace('\r', ' ').Replace('\n', ' ');
                            _transcriptionStatus.Text = "Live (Beta) - uploading audio";
                            if (_musicPopup != null) _musicPopup.SetTranscription(_transcriptionLine);
                            RefreshLayout();
                        }));
                    }
                    catch (InvalidOperationException) { }
                }, request.Token));
            }
            catch (OperationCanceledException) { }
            catch (Exception error)
            {
                if (_transcription == request && !IsDisposed && !Disposing)
                    MessageBox.Show(this, error is InvalidOperationException ? error.Message :
                        "Transcription stopped. Check your output device, connection and API settings.", "AI transcription (Beta)");
            }
            finally
            {
                if (_transcription == request)
                {
                    StopTranscription();
                    if (!IsDisposed && !Disposing) RefreshLayout();
                }
                request.Dispose();
            }
        }

        private void EditTranscriptionSettings()
        {
            StopTranscription();
            RefreshLayout();
            TranscriptionSettings settings;
            try { settings = TranscriptionSettings.Load(); }
            catch (Exception) { settings = new TranscriptionSettings(); }
            using (var dialog = new Form { Text = "AI transcription (Beta)", ClientSize = new Size(470, 315),
                Font = SystemFonts.MessageBoxFont, FormBorderStyle = FormBorderStyle.FixedDialog,
                StartPosition = FormStartPosition.CenterScreen, MinimizeBox = false, MaximizeBox = false,
                BackColor = Color.FromArgb(24, 24, 24), ForeColor = Color.White })
            {
                string[] labels = { "Transcription API URL (OpenAI-compatible HTTPS)", "Model name supplied by your provider", "API key (encrypted for your Windows account)" };
                string[] values = { settings.Endpoint, settings.Model, settings.Key };
                var inputs = new TextBox[3];
                for (int i = 0; i < 3; i++)
                {
                    dialog.Controls.Add(new Label { Text = labels[i], Bounds = new Rectangle(16, 16 + i * 62, 438, 20) });
                    inputs[i] = new TextBox { Text = values[i], Bounds = new Rectangle(16, 38 + i * 62, 438, 25), UseSystemPasswordChar = i == 2 };
                    dialog.Controls.Add(inputs[i]);
                }
                dialog.Controls.Add(new Label { Text = "Uses multipart audio uploads and a JSON text response.\nSaving does not start recording. Clear the key to remove it.", Bounds = new Rectangle(16, 207, 438, 40) });
                var save = new Button { Text = "Save", Bounds = new Rectangle(282, 264, 80, 32) };
                var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, Bounds = new Rectangle(374, 264, 80, 32) };
                save.Click += (s, e) => {
                    if (!TranscriptionSettings.ValidEndpoint(inputs[0].Text.Trim()) || string.IsNullOrWhiteSpace(inputs[1].Text))
                    { MessageBox.Show(dialog, "Enter a valid HTTPS endpoint and model name."); return; }
                    settings.Endpoint = inputs[0].Text.Trim(); settings.Model = inputs[1].Text.Trim(); settings.Key = inputs[2].Text.Trim();
                    try { settings.Save(); dialog.DialogResult = DialogResult.OK; }
                    catch (Exception) { MessageBox.Show(dialog, "Could not save these settings to your Windows account."); }
                };
                dialog.Controls.AddRange(new Control[] { save, cancel });
                dialog.AcceptButton = save; dialog.CancelButton = cancel;
                dialog.ShowDialog(this);
            }
        }
    }
}
