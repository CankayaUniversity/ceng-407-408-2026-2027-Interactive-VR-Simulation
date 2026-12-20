using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace WorkplaceStudio.Videos
{
    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            if (args.Length != 3 || !long.TryParse(args[0], out var parent) || parent == 0 ||
                !Regex.IsMatch(args[1], @"\A[A-Za-z0-9_-]{11}\z") || !Regex.IsMatch(args[2], @"\A[A-Za-z0-9.-]{1,150}\z"))
                return;
            SetProcessDpiAwarenessContext(new IntPtr(-4));
            Application.EnableVisualStyles();
            using var window = new PlayerWindow(new IntPtr(parent), args[1], args[2]);
            Application.Run(window);
        }

        [DllImport("user32.dll")]
        static extern bool SetProcessDpiAwarenessContext(IntPtr value);
    }

    sealed class PlayerWindow : Form
    {
        readonly IntPtr parent;
        readonly string videoId, origin, page;
        readonly WebView2 browser;
        bool shown, audible;

        public PlayerWindow(IntPtr parent, string videoId, string appId)
        {
            this.parent = parent;
            this.videoId = videoId;
            origin = "https://" + appId.ToLowerInvariant();
            page = origin + "/player";
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            BackColor = Color.Black;
            Size = new Size(1, 1);
            browser = new WebView2 { Dock = DockStyle.Fill, DefaultBackgroundColor = Color.Black };
            Controls.Add(browser);
            Shown += Initialize;
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var parameters = base.CreateParams;
                if (parent == IntPtr.Zero) return parameters;
                parameters.Parent = parent;
                parameters.Style = (parameters.Style & ~unchecked((int)0x80000000)) | 0x40000000;
                return parameters;
            }
        }

        async void Initialize(object sender, EventArgs args)
        {
            _ = Task.Run(ReadCommands);
            try
            {
                // Studio passes its data folder; started alone, the host keeps the old default.
                var root = Environment.GetEnvironmentVariable("WORKPLACE_STUDIO_DATA");
                if (string.IsNullOrWhiteSpace(root)) root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Cengaverler", "WorkplaceStudio");
                var data = Path.Combine(root.Trim(), "YouTube");
                var environment = await CoreWebView2Environment.CreateAsync(null, data);
                if (IsDisposed) return;
                await browser.EnsureCoreWebView2Async(environment);
                if (IsDisposed) return;
                var web = browser.CoreWebView2;
                web.Settings.AreHostObjectsAllowed = false;
                web.Settings.AreDevToolsEnabled = false;
                web.NewWindowRequested += (_, evt) => evt.Handled = true;
                web.NavigationStarting += (_, evt) => evt.Cancel = evt.Uri != page;
                web.NavigationCompleted += async (_, evt) => { if (evt.IsSuccess) await UpdatePlayback(); else Send("error:network"); };
                web.WebMessageReceived += (_, evt) =>
                {
                    if (evt.Source != page) return;
                    var status = evt.TryGetWebMessageAsString();
                    if (status == "playing" || status == "blocked" || status.StartsWith("error:", StringComparison.Ordinal))
                        Send(status);
                };
                web.AddWebResourceRequestedFilter(page, CoreWebView2WebResourceContext.Document);
                web.WebResourceRequested += (_, evt) =>
                {
                    if (evt.Request.Uri == page)
                        evt.Response = environment.CreateWebResourceResponse(new MemoryStream(Encoding.UTF8.GetBytes(Html())),
                            200, "OK", "Content-Type: text/html; charset=utf-8\r\nReferrer-Policy: strict-origin-when-cross-origin");
                };
                web.Navigate(page);
                Send("ready");
            }
            catch (Exception)
            {
                if (IsDisposed) return;
                Send("error:runtime");
                Close();
            }
        }

        void ReadCommands()
        {
            try
            {
                string line;
                while ((line = Console.ReadLine()) != null)
                {
                    var command = line;
                    BeginInvoke(new Action(() => ApplyCommand(command)));
                }
                BeginInvoke(new Action(Close));
            }
            catch (InvalidOperationException) { }
            catch (IOException) { }
        }

        async void ApplyCommand(string command)
        {
            if (command == "close") { Close(); return; }
            var values = command.Split(' ');
            if (values.Length != 5 || !values.All(value => int.TryParse(value, out _))) return;
            var numbers = Array.ConvertAll(values, int.Parse);
            bool show = numbers[2] > 0 && numbers[3] > 0;
            if (show) Bounds = new Rectangle(numbers[0], numbers[1], numbers[2], numbers[3]);
            else Bounds = new Rectangle(0, 0, 1, 1);
            bool sound = numbers[4] == 1;
            if (shown == show && audible == sound) return;
            shown = show;
            audible = sound;
            await UpdatePlayback();
        }

        async Task UpdatePlayback()
        {
            if (browser.CoreWebView2 != null)
            {
                try { await browser.ExecuteScriptAsync("setPlayback(" + (shown ? "true" : "false") + "," + (audible ? "true" : "false") + ")"); }
                catch (InvalidOperationException) { }
            }
        }

        static void Send(string message)
        {
            Console.WriteLine(message);
            Console.Out.Flush();
        }

        string Html() => @"<!doctype html><html lang=""en""><meta charset=""utf-8"">
<style>html,body,#player{width:100%;height:100%;margin:0;background:#000;display:block}</style>
<div id=""player""></div><script>
let player, ready = false, visible = false, audible = false, wasVisible = false;
const post = value => chrome.webview.postMessage(value);
function setPlayback(show, sound) {
  visible = show; audible = sound;
  if (!ready) return;
  if (sound) player.unMute(); else player.mute();
  if (show && !wasVisible) player.playVideo();
  if (!show && wasVisible) player.pauseVideo();
  wasVisible = show;
}
function onYouTubeIframeAPIReady() {
  player = new YT.Player('player', {
    videoId: '" + videoId + @"',
    playerVars: { origin: '" + origin + @"', playsinline: 1, fs: 0, controls: 1 },
    events: {
      onReady: () => { ready = true; setPlayback(visible, audible); },
      onStateChange: e => { if (e.data === YT.PlayerState.PLAYING) post('playing'); },
      onAutoplayBlocked: () => post('blocked'),
      onError: e => post('error:' + e.data)
    }
  });
}
</script><script src=""https://www.youtube.com/iframe_api"" onerror=""post('error:network')""></script></html>";
    }
}
