using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows.Interop;

partial class Shell
{
    readonly string settingsPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "TNVOS",
        "settings.json");
    readonly ShellSettings settings = LoadSettings();

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct DisplayDevice
    {
        public int Size;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceString;
        public uint StateFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceId;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceKey;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern bool EnumDisplayDevices(string device, uint deviceNumber, ref DisplayDevice displayDevice, uint flags);

    [DllImport("user32.dll", SetLastError = true)]
    static extern bool SetWindowPos(IntPtr window, IntPtr insertAfter, int x, int y, int width, int height, uint flags);

    void SendDisplays()
    {
        if (home.CoreWebView2 is null)
            return;

        var displays = System.Windows.Forms.Screen.AllScreens.Select(screen =>
        {
            var name = FriendlyDisplayName(screen.DeviceName);
            return new
            {
                deviceName = screen.DeviceName,
                name,
                isPrimary = screen.Primary,
                isSpacedesk = name.Contains("spacedesk", StringComparison.OrdinalIgnoreCase)
            };
        }).ToArray();

        home.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(new
        {
            displays,
            selectedDisplay = settings.PreferredDisplay,
            followSpacedesk = settings.FollowSpacedesk
        }));
    }

    void SetPreferredDisplay(string deviceName)
    {
        if (!System.Windows.Forms.Screen.AllScreens.Any(screen => screen.DeviceName == deviceName))
            return;

        settings.PreferredDisplay = deviceName;
        SaveSettings();
        ApplySelectedDisplay();
        SendDisplays();
    }

    void SetFollowSpacedesk(bool enabled)
    {
        settings.FollowSpacedesk = enabled;
        SaveSettings();
        ApplySelectedDisplay();
        SendDisplays();
    }

    void ApplySelectedDisplay()
    {
        var screens = System.Windows.Forms.Screen.AllScreens;
        if (screens.Length == 0)
            return;

        var target = settings.FollowSpacedesk
            ? screens.FirstOrDefault(screen => FriendlyDisplayName(screen.DeviceName)
                .Contains("spacedesk", StringComparison.OrdinalIgnoreCase))
            : null;
        target ??= screens.FirstOrDefault(screen => screen.DeviceName == settings.PreferredDisplay);
        target ??= screens.FirstOrDefault(screen => screen.Primary) ?? screens[0];

        WindowState = System.Windows.WindowState.Normal;
        var bounds = target.Bounds;
        if (!SetWindowPos(
                new WindowInteropHelper(this).Handle,
                IntPtr.Zero,
                bounds.Left,
                bounds.Top,
                bounds.Width,
                bounds.Height,
                0x0004 | 0x0010))
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        WindowState = System.Windows.WindowState.Maximized;
    }

    void OnDisplaySettingsChanged(object sender, EventArgs args)
    {
        Dispatcher.BeginInvoke(new Action(() =>
        {
            ApplySelectedDisplay();
            SendDisplays();
        }));
    }

    void SaveSettings()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(settingsPath)!);
        var temporaryPath = settingsPath + ".tmp";
        File.WriteAllText(temporaryPath, JsonSerializer.Serialize(settings));
        File.Move(temporaryPath, settingsPath, overwrite: true);
    }

    static ShellSettings LoadSettings()
    {
        var path = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "TNVOS",
            "settings.json");
        if (!File.Exists(path))
            return new ShellSettings();
        return JsonSerializer.Deserialize<ShellSettings>(File.ReadAllText(path))
            ?? throw new InvalidDataException("TNV OS display settings are invalid. Remove the TNV OS settings file to restore defaults.");
    }

    static string FriendlyDisplayName(string deviceName)
    {
        var displayDevice = new DisplayDevice { Size = Marshal.SizeOf<DisplayDevice>() };
        return EnumDisplayDevices(deviceName, 0, ref displayDevice, 0) &&
            !string.IsNullOrWhiteSpace(displayDevice.DeviceString)
                ? displayDevice.DeviceString
                : deviceName;
    }
}

sealed class ShellSettings
{
    public string PreferredDisplay { get; set; } = "";
    public bool FollowSpacedesk { get; set; }
}
