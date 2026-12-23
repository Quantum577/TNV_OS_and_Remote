using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using Microsoft.Win32;

partial class Shell : Window
{
    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr h, int id, uint mod, uint vk);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);

    readonly Grid stage = new();
    readonly WrapPanel bar = new() { Margin = new Thickness(10), Visibility = Visibility.Collapsed };
    readonly StackPanel tabs = new() { Orientation = Orientation.Horizontal };
    readonly TextBox address = new() { Width = 620, FontSize = 20, Padding = new Thickness(8) };
    readonly WebView2 home = new();
    readonly Dictionary<WebView2, Button> pages = new();
    readonly HashSet<string> known = new();
    WebView2 current;
    CoreWebView2Environment env;
    static string StartupMarkerPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "TNVOS",
        "startup.pending");

    [STAThread]
    static void Main(string[] args)
    {
        var launchedAtSignIn = args.Any(argument =>
            argument.Equals("--startup", StringComparison.OrdinalIgnoreCase));
        var decision = StartupRecoveryPolicy.Decide(
            launchedAtSignIn,
            File.Exists(StartupMarkerPath));

        if (decision == StartupLaunchDecision.PauseAfterPreviousFailure)
        {
            try
            {
                SetStartupEnabled(false);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or SecurityException)
            {
                MessageBox.Show(
                    $"TNV OS did not finish starting during the previous sign-in. Automatic startup could not be paused: {exception.Message}\n\nStart TNV OS manually from the Start menu to recover.",
                    "TNV OS startup recovery",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
                return;
            }

            try
            {
                File.Delete(StartupMarkerPath);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or SecurityException)
            {
                MessageBox.Show(
                    $"TNV OS automatic startup has been paused, but its recovery marker could not be removed: {exception.Message}",
                    "TNV OS startup recovery",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }

            MessageBox.Show(
                "TNV OS did not finish starting during the previous sign-in. Automatic startup has been paused to prevent a repeated failure. Start TNV OS manually from the Start menu; re-enable startup in Settings after recovery.",
                "TNV OS startup recovery",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return;
        }

        if (decision == StartupLaunchDecision.RecordPendingAttempt)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(StartupMarkerPath)!);
                File.WriteAllText(StartupMarkerPath, DateTimeOffset.UtcNow.ToString("O"));
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or SecurityException)
            {
                MessageBox.Show(
                    $"TNV OS could not prepare startup recovery protection: {exception.Message}\n\nIf startup fails, launch TNV OS manually from the Start menu.",
                    "TNV OS startup",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }
        }

        new Application().Run(new Shell());
    }

    Shell()
    {
        Title = "TNV OS"; WindowStyle = WindowStyle.None; WindowState = WindowState.Maximized;
        Background = new SolidColorBrush(Color.FromRgb(7, 16, 28));
        bar.Children.Add(Btn("Home", () => Show(home)));
        bar.Children.Add(Btn("Back", () => current?.CoreWebView2?.GoBack()));
        bar.Children.Add(Btn("Forward", () => current?.CoreWebView2?.GoForward()));
        bar.Children.Add(Btn("Reload", () => current?.CoreWebView2?.Reload()));
        bar.Children.Add(Btn("Stop", () => current?.CoreWebView2?.Stop()));
        bar.Children.Add(address);
        bar.Children.Add(Btn("New tab", () => Open("https://www.google.com")));
        bar.Children.Add(Btn("Close tab", CloseTab));
        bar.Children.Add(Btn("Open in Edge", () => {
            if (current != home && current?.Source != null)
                Process.Start(new ProcessStartInfo("microsoft-edge:" + current.Source.AbsoluteUri) { UseShellExecute = true });
        }));
        bar.Children.Add(tabs);
        address.KeyDown += (s, e) => { if (e.Key == Key.Enter) current?.CoreWebView2?.Navigate(ToUrl(address.Text)); };
        var root = new DockPanel();
        DockPanel.SetDock(bar, Dock.Top);
        root.Children.Add(bar); Polish(root); BuildSide(root); root.Children.Add(stage); stage.Children.Add(home);
        Content = root; current = home;
        Loaded += async (s, e) =>
        {
            ApplySelectedDisplay();
            await Guard(Start);
            try { await InitializeRemote(); }
            catch (Exception ex)
            {
                if (home.CoreWebView2 is not null)
                    home.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(new
                    {
                        remoteError = $"TNV Remote is unavailable. TNV OS remains ready; connect to trusted Wi-Fi and retry pairing. Details: {ex.Message}"
                    }));
                else
                    MessageBox.Show(ex.Message, "TNV Remote");
            }
        };
        Closing += (s, e) =>
        {
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
            ClearStartupMarker();
            Release();
            StopRemote();
        };
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
        SourceInitialized += (s, e) => {
            var h = new WindowInteropHelper(this).Handle;
            RegisterHotKey(h, 2, 0x0002 | 0x0001, 0x45); // Ctrl+Alt+E embeds
            RegisterHotKey(h, 1, 0x0002 | 0x0001, 0x24); // Ctrl+Alt+Home
            HwndSource.FromHwnd(h).AddHook((IntPtr w, int msg, IntPtr wp, IntPtr lp, ref bool done) => {
                if (msg == 0x0312) {
                    if (wp.ToInt32() == 2) Embed();
                    else { Release(); WindowState = WindowState.Maximized; Activate(); SetForegroundWindow(w); Show(home); }
                    done = true;
                }
                return IntPtr.Zero;
            });
        };
    }

    static Button Btn(string text, Action act)
    {
        var b = new Button { Content = Face(text), ToolTip = text, FontSize = 18, Margin = new Thickness(3), Padding = new Thickness(12, 6, 12, 6) };
        b.Click += (s, e) => act();
        return b;
    }

    async Task Guard(Func<Task> work)
    {
        try { await work(); }
        catch (Exception ex) { MessageBox.Show(ex.Message, "TNV OS"); }
    }

    async Task Start()
    {
        var data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TNVOS", "web");
        env = await CoreWebView2Environment.CreateAsync(null, data);
        await home.EnsureCoreWebView2Async(env);
        home.CoreWebView2.WebMessageReceived += (s, e) => Handle(e.TryGetWebMessageAsString());
        home.Source = new Uri(Path.Combine(AppContext.BaseDirectory, "ui.html"));
    }

    async Task InitializeRemote()
    {
        await EnsureRemoteCertificateAsync();
        StartRemote();
    }

    void Handle(string message)
    {
        var p = message.Split('|', 2);
        var arg = p.Length > 1 ? p[1] : "";
        try
        {
            if (p[0] == "ready") { ClearStartupMarker(); SendApps(); SendDisplays(); }
            else if (p[0] == "refresh-apps") SendApps();
            else if (p[0] == "display") SetPreferredDisplay(arg);
            else if (p[0] == "followSpacedesk") SetFollowSpacedesk(arg == "1");
            else if (p[0] == "launch" && known.Contains(arg)) { Release(); Process.Start("explorer.exe", "\"shell:AppsFolder\\" + arg + "\""); AutoEmbed(); }
            else if (p[0] == "explorer") { Release(); Process.Start("explorer.exe"); AutoEmbed(); }
            else if (p[0] == "settings" && arg.StartsWith("ms-settings:")) Process.Start(new ProcessStartInfo(arg) { UseShellExecute = true });
            else if (p[0] == "media") Media(byte.Parse(arg));
            else if (p[0] == "web") Open(ToUrl(arg));
            else if (p[0] == "desktop") WindowState = WindowState.Minimized;
            else if (p[0] == "exit") Close();
            else if (p[0] == "pair") Pair();
            else if (p[0] == "autologon") AutoSignIn();
            else if (p[0] == "autologon-consented") AutoSignIn(consented: true);
            else if (p[0] == "autologon-disable") DisableAutomaticSignIn();
            else if (p[0] == "startup") ToggleStartup();
            else if (p[0] == "startup-enable") SetStartupEnabled(arg == "1");
            else if (p[0] == "forget-remote") ForgetRemoteDevices();
            else if (p[0] == "lock") Process.Start("rundll32.exe", "user32.dll,LockWorkStation");
            else if ((p[0] == "off" || p[0] == "restart") &&
                     MessageBox.Show(p[0] == "off" ? "Shut down the PC?" : "Restart the PC?", "TNV OS", MessageBoxButton.YesNo) == MessageBoxResult.Yes)
                Process.Start("shutdown.exe", p[0] == "off" ? "/s /t 0" : "/r /t 0");
        }
        catch (Exception ex) { MessageBox.Show(ex.Message, "TNV OS"); }
    }

    // Windows' own Apps folder: desktop and Store apps with their real names
    void SendApps()
    {
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
        var list = new List<object>();
        var currentKnown = new HashSet<string>();
        foreach (dynamic item in shell.NameSpace("shell:AppsFolder").Items())
        {
            string name = item.Name, id = item.Path;
            currentKnown.Add(id);
            list.Add(new { name, id, icon = GetIcon(id) });
        }
        known.Clear();
        known.UnionWith(currentKnown);
        home.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(new { apps = list }));
    }

    [StructLayout(LayoutKind.Sequential)] struct SIZE { public int cx, cy; }
    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IImageFactory { [PreserveSig] int GetImage(SIZE size, int flags, out IntPtr bitmap); }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
    static extern void SHCreateItemFromParsingName(string path, IntPtr ctx, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out IImageFactory item);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);

    static string GetIcon(string id)
    {
        IntPtr bitmap = IntPtr.Zero;
        try
        {
            var iid = typeof(IImageFactory).GUID;
            SHCreateItemFromParsingName("shell:AppsFolder\\" + id, IntPtr.Zero, ref iid, out var f);
            if (f.GetImage(new SIZE { cx = 96, cy = 96 }, 0, out bitmap) != 0) return null;
            var png = new System.Windows.Media.Imaging.PngBitmapEncoder();
            png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(Imaging.CreateBitmapSourceFromHBitmap(
                bitmap, IntPtr.Zero, Int32Rect.Empty, System.Windows.Media.Imaging.BitmapSizeOptions.FromEmptyOptions())));
            using var m = new MemoryStream();
            png.Save(m);
            return "data:image/png;base64," + Convert.ToBase64String(m.ToArray());
        }
        catch { return null; }
        finally { if (bitmap != IntPtr.Zero) DeleteObject(bitmap); }
    }

    void ToggleStartup()
    {
        using var key = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run")
            ?? throw new InvalidOperationException("The Windows startup setting could not be opened.");
        var enabled = key.GetValue("TNVOS") is not null;
        var action = enabled ? "remove TNV OS from Windows sign-in startup" : "start TNV OS automatically after you sign in";
        if (MessageBox.Show(
                $"Do you want to {action}?\n\nThis does not change your Windows sign-in or password.",
                "TNV OS startup",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;

        SetStartupEnabled(!enabled);

        MessageBox.Show(enabled
            ? "TNV OS will no longer start after you sign in."
            : "TNV OS will start after you sign in. Windows sign-in is unchanged.", "TNV OS");
    }

    static void SetStartupEnabled(bool enabled)
    {
        using var key = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run")
            ?? throw new InvalidOperationException("The Windows startup setting could not be opened.");
        if (!enabled)
        {
            key.DeleteValue("TNVOS", throwOnMissingValue: false);
            return;
        }

        if (string.IsNullOrWhiteSpace(Environment.ProcessPath))
            throw new InvalidOperationException("The TNV OS executable path could not be determined.");
        key.SetValue("TNVOS", "\"" + Environment.ProcessPath + "\" --startup");
    }

    static void ClearStartupMarker()
    {
        try
        {
            if (File.Exists(StartupMarkerPath))
                File.Delete(StartupMarkerPath);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or SecurityException)
        {
            MessageBox.Show(
                $"TNV OS could not clear its startup recovery marker: {exception.Message}",
                "TNV OS startup recovery",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }

    static string ToUrl(string text)
    {
        text = text.Trim();
        if (text.StartsWith("http://") || text.StartsWith("https://")) return text;
        if (text.Contains('.') && !text.Contains(' ')) return "https://" + text;
        return "https://www.google.com/search?q=" + Uri.EscapeDataString(text);
    }

    async void Open(string url) => await Guard(async () =>
    {
        var view = new WebView2();
        var tab = Btn("Loading", () => Show(view));
        tab.MaxWidth = 220;
        pages[view] = tab; tabs.Children.Add(tab); stage.Children.Add(view);
        Show(view);
        await view.EnsureCoreWebView2Async(env);
        var core = view.CoreWebView2;
        core.DocumentTitleChanged += (s, e) => tab.ToolTip = core.DocumentTitle; core.DocumentTitleChanged += (s, e) => tab.Content = new TextBlock { Text = core.DocumentTitle, TextTrimming = TextTrimming.CharacterEllipsis };
        core.SourceChanged += (s, e) => { if (current == view) address.Text = core.Source; };
        core.ContainsFullScreenElementChanged += (s, e) => { if (current != view) return; if (core.ContainsFullScreenElement) bar.Visibility = handle.Visibility = Visibility.Collapsed; else Chrome(view); };
        core.NewWindowRequested += (s, e) => { e.Handled = true; Open(e.Uri); };
        Watch(view);
        core.Navigate(url);
    });

    void Show(WebView2 view)
    {
        current = view;
        foreach (var v in stage.Children.OfType<WebView2>()) v.Visibility = v == view ? Visibility.Visible : Visibility.Collapsed;
        Chrome(view);
        address.Text = view == home ? "" : view.Source?.AbsoluteUri ?? "";
        view.Focus();
    }

    void CloseTab()
    {
        if (current == home) return;
        var old = current;
        tabs.Children.Remove(pages[old]); pages.Remove(old); stage.Children.Remove(old); old.Dispose();
        Show(pages.Keys.LastOrDefault() ?? home);
    }
}
