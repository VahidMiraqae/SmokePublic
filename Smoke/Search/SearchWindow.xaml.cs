using System;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using Microsoft.Web.WebView2.Core;

namespace Smoke.Search;

/// <summary>
/// Google in Smoke's own WebView2 window. The page lives here so a captcha can be answered by
/// hand, but the window is parked off screen and shown only when the person has to do something
/// (a captcha) or when the caller asked to see the results. The results are read from the page
/// either way, and closing the window only hides it, so the search and its session survive.
/// An empty answer means "this path could not answer" and the caller falls back to the headless browser.
/// </summary>
public partial class SearchWindow : Window
{
    // The window is parked here while it works unseen; bringing it on screen moves it to the middle.
    private const double OffScreen = -32000;

    private bool _webReady;
    private bool _webFailed;
    private bool _seenByUser;

    /// <summary>Keeps the window out of the Alt+Tab list and the taskbar.</summary>
    private const int WsExToolWindow = 0x80;

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int newValue);

    public SearchWindow()
    {
        InitializeComponent();
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = OffScreen;
        Top = OffScreen;
        SourceInitialized += (_, _) =>
        {
            var handle = new System.Windows.Interop.WindowInteropHelper(this).Handle;
            int style = GetWindowLong(handle, -20); // GWL_EXSTYLE
            SetWindowLong(handle, -20, style | WsExToolWindow);
        };
    }

    /// <summary>Opens the page, waits until it really has results, then runs the script there and
    /// returns its JSON text. The window is only brought on screen when the person must answer a
    /// captcha, or when showWindow was asked for.</summary>
    public async Task<string> ReadAsync(string url, string script, TimeSpan budget, bool showWindow, CancellationToken cancellation = default)
    {
        if (!await EnsureWebViewAsync()) return string.Empty;

        if (showWindow) Reveal();
        else SetStatus("جست‌وجو در جریان است…");
        await Dispatcher.InvokeAsync(() => WebView.CoreWebView2!.Navigate(url));

        var stop = DateTime.UtcNow + budget;
        var pageDeadline = DateTime.UtcNow + TimeSpan.FromSeconds(20); // without a captcha the page answers fast
        bool sawCaptcha = false;

        while (!cancellation.IsCancellationRequested)
        {
            try { await Task.Delay(500, cancellation); } catch (TaskCanceledException) { break; }

            // One probe reports the page state: readyState | href | result count | captcha flag.
            string state = await EvaluateSafeAsync(ProbeScript);
            string[] parts = state.Split('|');
            if (parts.Length < 4) continue;

            if (parts[3] == "1" || parts[1].Contains("/sorry"))
            {
                if (!sawCaptcha)
                {
                    sawCaptcha = true;
                    Reveal(); // only a person can answer this, so now the window has to be seen
                    SetStatus("گوگل کپچا نشان داد — همین‌جا حلش کنید؛ جست‌وجو خودش ادامه می‌یابد.");
                }
                continue; // the rest of the budget belongs to the person answering
            }

            int found = int.TryParse(parts[2], out int n) ? n : 0;
            if ((parts[0] == "complete" || parts[0] == "interactive") && found > 0)
            {
                if (showWindow) SetStatus(found + " نتیجه — لینک‌ها را همین‌جا باز کنید.");
                return await EvaluateSafeAsync(script);
            }

            if (!sawCaptcha && DateTime.UtcNow > pageDeadline) break; // plain timeout on a page with no results
            if (DateTime.UtcNow > stop) break;
        }

        if (sawCaptcha) SetStatus("کپچا پاسخ داده نشد؛ جست‌وجو به حالت بدون صفحه می‌رود.");
        else if (!cancellation.IsCancellationRequested)
        {
            // Google did not answer: no results, an error page, or a page that never loaded. The window
            // opens so the person sees what Google actually showed, the same as it does for a captcha.
            Reveal();
            SetStatus("گوگل جواب نداد؛ صفحه همین‌جا باز است؛ جست‌وجو به حالت بدون صفحه می‌رود.");
        }
        return string.Empty;
    }

    /// <summary>Brings the window to the middle of the screen; the first time only.</summary>
    private void Reveal()
    {
        Dispatcher.InvokeAsync(() =>
        {
            if (!_seenByUser)
            {
                _seenByUser = true;
                Left = (SystemParameters.PrimaryScreenWidth - Width) / 2;
                Top = (SystemParameters.PrimaryScreenHeight - Height) / 2;
            }
            Show();
            Activate();
        });
    }

    /// <summary>
    /// The single probe the wait loop runs; it only reads, never changes the page. The captcha test is
    /// structural on purpose: the sorry page is recognised by its own address, and its words only count
    /// when the page brought no results. Testing the page text for those words alone reads a search for
    /// "captcha" as a captcha, and brings this window in front of the person for nothing.
    /// </summary>
    private const string ProbeScript =
        "(() => { const t = (document.body && document.body.innerText) || '';" +
        "const found = document.querySelectorAll('#search h3, #rhs h3, div.g h3').length;" +
        "const sorry = location.pathname.startsWith('/sorry') ||" +
        " (found === 0 && /unusual traffic|not a robot|captcha/i.test(t.slice(0, 4000)));" +
        "return document.readyState + '|' + location.href + '|' + found + '|' + (sorry ? '1' : '0'); })()";

    private async Task<string> EvaluateSafeAsync(string script)
    {
        if (!_webReady) return string.Empty;
        try
        {
            // InvokeAsync hands back the script's Task; awaiting the operation gives that Task,
            // and awaiting it gives the script's JSON text. WebView2 is touched only on the UI thread.
            Task<string> operation = await Dispatcher.InvokeAsync(() => WebView.CoreWebView2!.ExecuteScriptAsync(script));
            string answer = await operation;
            // ExecuteScriptAsync hands back a JSON value; the script's own answer is JSON text.
            try { return JsonSerializer.Deserialize<string>(answer) ?? string.Empty; }
            catch (JsonException) { return answer; }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine("Search page read failed: " + ex.Message);
            return string.Empty;
        }
    }

    /// <summary>The person closing the window only hides it: the next search reuses this page and
    /// its session, and the current search keeps its results either way.</summary>
    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        if (Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished) return; // the app itself is closing the window
        e.Cancel = true;
        Hide();
    }

    private void SetStatus(string text) => Dispatcher.InvokeAsync(() => Status.Text = text);

    private async Task<bool> EnsureWebViewAsync()
    {
        if (_webReady) return true;
        if (_webFailed) return false;
        try
        {
            // WebView2 needs the interface thread for both the environment and the control: other
            // threads of the app (the web host, for example) have their COM apartment already set.
            Task<bool> attach = await Dispatcher.InvokeAsync(() => AttachAsync());
            bool ready = await attach;
            _webReady = ready;
            return ready;
        }
        catch (Exception ex)
        {
            _webFailed = true;
            Smoke.Services.ErrorLog.Write("Search WebView2 init", ex);
            System.Diagnostics.Debug.WriteLine("Search WebView2 init failed: " + ex.GetType().Name + ": " + ex.Message);
            SetStatus("WebView2 در این سیستم کار نمی‌کند؛ جست‌وجو به حالت بدون صفحه می‌رود.");
            return false;
        }
    }

    /// <summary>Runs on the interface thread: WebView2 needs it for both the environment and the control.</summary>
    private async Task<bool> AttachAsync()
    {
        // The same profile as the top bar, so one Smoke browser session covers both.
        string userDataFolder = System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Smoke", "WebView2");
        CoreWebView2Environment environment = await CoreWebView2Environment.CreateAsync(null, userDataFolder);
        await WebView.EnsureCoreWebView2Async(environment);
        CoreWebView2 core = WebView.CoreWebView2;
        // A result clicked in this window opens in this window, not in a detached popup.
        core.NewWindowRequested += (_, args) =>
        {
            args.Handled = true;
            core.Navigate(args.Uri);
        };
        return true;
    }
}
