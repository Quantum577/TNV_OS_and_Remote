using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

partial class Shell
{
    [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, uint flags, IntPtr extra);
    [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
    [StructLayout(LayoutKind.Sequential)] struct MEM { public uint length, load; public ulong a, b, c, d, e, f, g; }
    [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref MEM m);

    readonly StackPanel side = new() { Width = 200, Visibility = Visibility.Collapsed };
    long lastIdle, lastTotal;

    static void Media(byte vk) { keybd_event(vk, 0, 0, IntPtr.Zero); keybd_event(vk, 0, 2, IntPtr.Zero); }

    void BuildSide(DockPanel root)
    {
        side.Children.Add(arrow);
        side.Children.Add(Btn("Home", () => { Release(); Show(home); }));
        side.Children.Add(Btn("Pop out app", Release));
        side.Children.Add(Btn("Show Windows", () => WindowState = WindowState.Minimized));
        side.Children.Add(Btn("Exit TNV OS", Close));
        DockPanel.SetDock(side, Dock.Left);
        root.Children.Add(side);
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        timer.Tick += (s, e) => Stats();
        timer.Start();
    }

    void Stats()
    {
        if (embedded != IntPtr.Zero && !IsWindow(embedded)) Release();
        if (home.CoreWebView2 == null) return;
        GetSystemTimes(out var idle, out var kernel, out var user);
        var total = kernel + user;
        var cpu = total > lastTotal ? 100 - 100 * (idle - lastIdle) / (total - lastTotal) : 0;
        lastIdle = idle; lastTotal = total;
        var m = new MEM { length = (uint)Marshal.SizeOf<MEM>() };
        GlobalMemoryStatusEx(ref m);
        var drives = DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady).ToArray();
        var size = drives.Sum(d => d.TotalSize) / 1000000000;
        var used = size - drives.Sum(d => d.TotalFreeSpace) / 1000000000;
        home.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(new { sys = new { cpu, ram = m.load, used, size } }));
    }

    // move the window a launch brings up into TNV OS
    async void AutoEmbed()
    {
        var mine = new WindowInteropHelper(this).Handle;
        for (var i = 0; i < 40; i++)
        {
            await Task.Delay(250);
            var h = GetForegroundWindow();
            if (h == mine || !IsWindowVisible(h) || (GetWindowLongPtrW(h, -16).ToInt64() & 0x00C00000) != 0x00C00000) continue;
            await Task.Delay(800);
            if (GetForegroundWindow() == h && embedded == IntPtr.Zero) Embed();
            return;
        }
    }

    // thumbnail of video pages for Continue Watching
    void Watch(WebView2 view)
    {
        view.CoreWebView2.SourceChanged += async (s, e) =>
        {
            var url = view.CoreWebView2.Source;
            if (!url.Contains("/watch")) return;
            await Task.Delay(6000);
            try
            {
                if (current != view || view.CoreWebView2.Source != url) return;
                using var m = new MemoryStream();
                await view.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Jpeg, m);
                var img = "data:image/jpeg;base64," + Convert.ToBase64String(m.ToArray());
                home.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(new { watch = new { url, img, title = view.CoreWebView2.DocumentTitle } }));
            }
            catch (Exception) { } // tab closed while waiting
        };
    }
}
