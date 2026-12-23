using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using QRCoder;

partial class Shell
{
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int left, top, right, bottom; }
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll", SetLastError = true)] static extern IntPtr SetParent(IntPtr child, IntPtr parent);
    [DllImport("user32.dll")] static extern IntPtr GetWindowLongPtrW(IntPtr h, int i);
    [DllImport("user32.dll")] static extern IntPtr SetWindowLongPtrW(IntPtr h, int i, IntPtr v);
    [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern bool MoveWindow(IntPtr h, int x, int y, int w, int ht, bool repaint);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);

    IntPtr embedded, oldStyle;
    Process remote;
    readonly string pin = RandomNumberGenerator.GetInt32(100000, 1000000).ToString();

    void Embed()
    {
        if (embedded != IntPtr.Zero) { Release(); return; }
        var mine = new WindowInteropHelper(this).Handle;
        var target = GetForegroundWindow();
        var kind = new StringBuilder(64);
        GetClassName(target, kind, 64);
        // Store-app frames and the desktop break when re-parented
        if (target == mine || kind.ToString() is "ApplicationFrameWindow" or "Progman" or "WorkerW" or "Shell_TrayWnd") return;
        ShowWindow(target, 9);
        oldStyle = GetWindowLongPtrW(target, -16);
        SetWindowLongPtrW(target, -16, (IntPtr)((oldStyle.ToInt64() & ~0x80C40000L) | 0x40000000L));
        Marshal.SetLastPInvokeError(0);
        var previousParent = SetParent(target, mine);
        if (previousParent == IntPtr.Zero && Marshal.GetLastPInvokeError() != 0)
        {
            SetWindowLongPtrW(target, -16, oldStyle);
            return;
        }

        embedded = target;
        stage.Visibility = bar.Visibility = Visibility.Collapsed;
        side.Visibility = Visibility.Visible;
        handle.Visibility = Visibility.Collapsed;
        Activate();
        Place();
    }

    void Release()
    {
        if (embedded == IntPtr.Zero) return;
        SetParent(embedded, IntPtr.Zero);
        SetWindowLongPtrW(embedded, -16, oldStyle);
        ShowWindow(embedded, 9);
        embedded = IntPtr.Zero;
        stage.Visibility = Visibility.Visible;
        side.Visibility = Visibility.Collapsed;
        Show(current);
    }

    async Task EnsureRemoteCertificateAsync()
    {
        var certificateInfo = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TNVOS", "certs", "remote-cert.json");
        var activeAddress = GetActiveIpv4Address();
        if (File.Exists(certificateInfo) && activeAddress is not null)
        {
            var configured = JsonSerializer.Deserialize<RemoteCertificateSettings>(File.ReadAllText(certificateInfo));
            if (configured?.IpAddress == activeAddress.ToString())
                return;
        }

        var script = Path.Combine(AppContext.BaseDirectory, "setup-certificates.ps1");
        if (!File.Exists(script))
            throw new FileNotFoundException("The TNV Remote certificate setup helper is missing.", script);

        var info = new ProcessStartInfo("powershell.exe")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        info.ArgumentList.Add("-NoProfile");
        info.ArgumentList.Add("-ExecutionPolicy");
        info.ArgumentList.Add("Bypass");
        info.ArgumentList.Add("-File");
        info.ArgumentList.Add(script);
        using var process = Process.Start(info)
            ?? throw new InvalidOperationException("The TNV Remote certificate setup could not be started.");
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        var details = (await error).Trim();
        _ = await output;
        if (process.ExitCode != 0 || !File.Exists(certificateInfo))
            throw new InvalidOperationException(string.IsNullOrEmpty(details)
                ? "TNV Remote's local certificate could not be created. Check the trusted network connection and restart TNV OS."
                : $"TNV Remote's local certificate could not be created: {details}");
    }

    static System.Net.IPAddress GetActiveIpv4Address() =>
        NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up && n.GetIPProperties().GatewayAddresses.Any())
            .SelectMany(n => n.GetIPProperties().UnicastAddresses)
            .FirstOrDefault(a => a.Address.AddressFamily == AddressFamily.InterNetwork)?.Address;

    void StartRemote()
    {
        var exe = Path.Combine(AppContext.BaseDirectory, "remote", "TNVRemote.exe");
        if (!File.Exists(exe))
            return;
        var info = new ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = true };
        info.Environment["TNV_PIN"] = pin;
        try
        {
            remote = Process.Start(info);
        }
        catch (System.ComponentModel.Win32Exception exception)
        {
            MessageBox.Show($"TNV Remote could not be started: {exception.Message}", "TNV OS remote", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    sealed class RemoteCertificateSettings
    {
        public string IpAddress { get; set; } = "";
    }

    void StopRemote()
    {
        if (remote is not null)
        {
            try
            {
                if (!remote.HasExited)
                    remote.Kill(entireProcessTree: true);
            }
            catch (InvalidOperationException) { }
            remote.Dispose();
            remote = null;
        }
    }

    void Pair()
    {
        var certificateInfo = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TNVOS", "certs", "remote-cert.json");
        if (!File.Exists(certificateInfo))
        {
            MessageBox.Show(
                "TNV Remote's secure local connection is not ready. Restart TNV OS to retry automatic setup. Do not bypass a phone browser certificate warning.",
                "TNV OS remote setup",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return;
        }
        if (remote == null || remote.HasExited)
        {
            MessageBox.Show(
                "TNV Remote is not running. Check the certificate setup and whether another service is using port 8443, then restart TNV OS.",
                "TNV OS remote",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return;
        }
        var ip = GetActiveIpv4Address();
        if (ip == null)
        {
            MessageBox.Show("No active IPv4 network with a gateway was found. Connect the PC to the same trusted Wi-Fi network as your phone.", "TNV OS");
            return;
        }
        var address = $"https://{ip}:8443/";
        var url = $"{address}#pin={Uri.EscapeDataString(pin)}";
        var png = new PngByteQRCode(new QRCodeGenerator().CreateQrCode(url, QRCodeGenerator.ECCLevel.M)).GetGraphic(10);
        var image = new BitmapImage();
        image.BeginInit(); image.StreamSource = new MemoryStream(png); image.EndInit();
        var panel = new StackPanel { Margin = new Thickness(24) };
        panel.Children.Add(new Image { Source = image, Width = 300, Height = 300, Margin = new Thickness(0, 0, 0, 16) });
        panel.Children.Add(new TextBlock
        {
            Text = $"Scan once while the phone and PC are on trusted Wi-Fi. The QR contains the PC address and a temporary pairing code; keep it private until paired.\n\n{address}\n\nA secure mobile browser must trust this PC's local certificate authority before it will open the page. TNV never asks you to bypass the browser warning.",
            FontSize = 17,
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            MaxWidth = 540
        });
        new Window
        {
            Title = "Pair phone · TNV Remote",
            Content = panel,
            SizeToContent = SizeToContent.WidthAndHeight,
            Owner = this,
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        }.ShowDialog();
    }

    void ForgetRemoteDevices()
    {
        if (MessageBox.Show(
                "Forget all paired phones? They will need to scan a new pairing code.",
                "TNV Remote",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;

        StopRemote();
        var pairedDevices = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TNVOS", "paired-devices.json");
        if (File.Exists(pairedDevices))
            File.Delete(pairedDevices);
        StartRemote();
        MessageBox.Show("Paired phones have been forgotten. Scan a new code to pair again.", "TNV Remote");
    }

    void AutoSignIn(bool consented = false)
    {
        if (!consented && MessageBox.Show(
                "Automatic Windows sign-in is optional and is not required by TNV OS. Anyone with physical access to this PC can enter your account without the normal sign-in challenge, and an administrator can recover the encrypted Windows logon secret.\n\nTNV OS never collects or stores your Windows password. Continue only if you consent to download and open the Microsoft-signed Sysinternals Autologon tool. Enter credentials only in that tool, and use its Disable option to restore normal sign-in. Keep your recovery key available.",
                "Automatic Windows sign-in · high risk",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning) != MessageBoxResult.Yes)
            return;
        OpenAutologon();
    }

    void DisableAutomaticSignIn()
    {
        if (MessageBox.Show(
                "Open the verified Microsoft Sysinternals Autologon tool. Select Disable there to restore the normal sign-in challenge. TNV OS does not receive or store your password.",
                "Disable automatic Windows sign-in",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;
        OpenAutologon();
    }

    async void OpenAutologon()
    {
        try
        {
            var script = Path.Combine(AppContext.BaseDirectory, "setup-autologon.ps1");
            if (!File.Exists(script))
                throw new FileNotFoundException("The TNV Autologon helper is missing.", script);

            var info = new ProcessStartInfo("powershell.exe")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            info.ArgumentList.Add("-NoProfile");
            info.ArgumentList.Add("-ExecutionPolicy");
            info.ArgumentList.Add("Bypass");
            info.ArgumentList.Add("-File");
            info.ArgumentList.Add(script);
            info.ArgumentList.Add("-UserConsent");
            using var process = Process.Start(info)
                ?? throw new InvalidOperationException("The verified Microsoft Autologon setup could not be started.");
            var output = process.StandardOutput.ReadToEndAsync();
            var error = process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync();
            var details = (await error).Trim();
            _ = await output;
            if (process.ExitCode != 0)
                throw new InvalidOperationException(string.IsNullOrEmpty(details)
                    ? "The verified Microsoft Autologon tool could not be prepared. Connect to the internet and retry."
                    : $"The verified Microsoft Autologon tool could not be prepared: {details}");
        }
        catch (Exception exception)
        {
            MessageBox.Show(
                $"TNV OS did not change Windows sign-in settings. To continue, connect to the internet and retry; the tool is downloaded only from Microsoft and signature-checked before launch.\n\n{exception.Message}",
                "Microsoft Autologon unavailable",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }
}
