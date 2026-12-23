using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.WebSockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using Nefarius.ViGEm.Client;
using Nefarius.ViGEm.Client.Exceptions;
using Nefarius.ViGEm.Client.Targets;
using Nefarius.ViGEm.Client.Targets.Xbox360;

#nullable enable

Directory.SetCurrentDirectory(AppContext.BaseDirectory);
var certs = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TNVOS", "certs");
var certificateConfig = Path.Combine(certs, "remote-cert.json");
if (!File.Exists(certificateConfig))
{
    Console.Error.WriteLine("TNV Remote certificate not found. Run TNVOS\\setup-certificates.ps1 to create one.");
    return 1;
}

var certificateSettings = JsonSerializer.Deserialize<CertificateSettings>(File.ReadAllText(certificateConfig))
    ?? throw new InvalidDataException("TNV Remote certificate settings are invalid.");
using var certificateStore = new X509Store(StoreName.My, StoreLocation.CurrentUser);
certificateStore.Open(OpenFlags.ReadOnly);
var certificate = certificateStore.Certificates
    .Find(X509FindType.FindByThumbprint, certificateSettings.Thumbprint, validOnly: false)
    .OfType<X509Certificate2>()
    .FirstOrDefault(candidate => candidate.HasPrivateKey)
    ?? throw new InvalidOperationException("TNV Remote certificate private key is unavailable for this Windows user.");
using (certificate)
{
var builder = WebApplication.CreateBuilder(args);
builder.WebHost.ConfigureKestrel(server =>
    server.ListenAnyIP(8443, listen => listen.UseHttps(certificate)));
var app = builder.Build();
var pin = Environment.GetEnvironmentVariable("TNV_PIN");
if (pin is not { Length: 6 } || pin.Any(character => character is < '0' or > '9'))
    pin = RandomNumberGenerator.GetInt32(100_000, 1_000_000).ToString(CultureInfo.InvariantCulture);

var failedLogins = new ConcurrentDictionary<IPAddress, FailedLogins>();
var pairedDevices = new PairedDeviceStore(Path.Combine(
    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
    "TNVOS",
    "paired-devices.json"));
var connectionLimit = new SemaphoreSlim(8, 8);
app.Use(async (context, next) =>
{
    context.Response.Headers["Content-Security-Policy"] =
        "default-src 'self'; connect-src 'self' wss:; img-src 'self' data:; style-src 'self' 'unsafe-inline'; script-src 'self' 'unsafe-inline'; object-src 'none'; base-uri 'none'; frame-ancestors 'none'";
    context.Response.Headers["X-Content-Type-Options"] = "nosniff";
    context.Response.Headers["Referrer-Policy"] = "no-referrer";
    await next();
});
app.UseWebSockets(new WebSocketOptions { KeepAliveInterval = TimeSpan.FromSeconds(30) });
app.MapGet("/", () => Results.Content(
    File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "remote.html")),
    "text/html; charset=utf-8"));
app.Map("/ws", async context =>
{
    var address = context.Connection.RemoteIpAddress;
    if (!context.WebSockets.IsWebSocketRequest ||
        address is null ||
        !IsPrivateAddress(address) ||
        !HasSameOrigin(context))
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        return;
    }

    if (!await connectionLimit.WaitAsync(0, context.RequestAborted))
    {
        context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
        return;
    }

    using var slot = new SemaphoreReleaser(connectionLimit);
    using var socket = await context.WebSockets.AcceptWebSocketAsync();
    var authenticated = false;
    try
    {
        var message = await ReceiveTextAsync(socket, context.RequestAborted);
        if (message is null)
        {
            await CloseSocketAsync(socket, WebSocketCloseStatus.PolicyViolation, "Pairing failed");
            return;
        }

        string? pairingToken = null;
        string? authenticatedToken = null;
        if (message.StartsWith("resume ", StringComparison.Ordinal))
        {
            var candidate = message[7..];
            if (pairedDevices.IsAuthorized(candidate))
            {
                authenticatedToken = candidate;
                authenticated = true;
                await SendTextAsync(socket, "ok", context.RequestAborted);
            }
        }
        else if (message.StartsWith("pair ", StringComparison.Ordinal) &&
            TryAuthenticate(address, message[5..], pin, failedLogins))
        {
            pairingToken = pairedDevices.IssueToken();
            authenticatedToken = pairingToken;
            authenticated = true;
            await SendTextAsync(socket, "paired:" + pairingToken, context.RequestAborted);
        }

        if (!authenticated)
        {
            await CloseSocketAsync(socket, WebSocketCloseStatus.PolicyViolation, "Pairing failed");
            return;
        }

        while (socket.State == WebSocketState.Open && !context.RequestAborted.IsCancellationRequested)
        {
            message = await ReceiveTextAsync(socket, context.RequestAborted);
            if (message is null)
                break;

            if (message == "forget" && authenticatedToken is not null)
            {
                pairedDevices.Forget(authenticatedToken);
                await SendTextAsync(socket, "forgotten", context.RequestAborted);
                break;
            }

            var handled = message.StartsWith("g ", StringComparison.Ordinal) || message.StartsWith("j ", StringComparison.Ordinal)
                ? Pad.Run(message)
                : Input.Run(message);
            if (!handled)
                await SendTextAsync(socket, "error: unsupported command", context.RequestAborted);
        }
    }
    catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
    {
    }
    catch (WebSocketException)
    {
    }
    finally
    {
        if (authenticated)
        {
            Input.ReleaseButtons();
            Pad.Reset();
        }
    }
});

await app.RunAsync();
return 0;
}

static bool TryAuthenticate(
    IPAddress address,
    string candidate,
    string expected,
    ConcurrentDictionary<IPAddress, FailedLogins> attempts)
{
    var now = DateTimeOffset.UtcNow;
    var state = attempts.GetOrAdd(address, _ => new FailedLogins());
    lock (state)
    {
        if (now - state.LastFailure >= TimeSpan.FromMinutes(1))
            state.Count = 0;
        state.LastFailure = now;

        var matches = candidate.Length == expected.Length &&
            CryptographicOperations.FixedTimeEquals(
                Encoding.ASCII.GetBytes(candidate),
                Encoding.ASCII.GetBytes(expected));
        if (state.Count >= 5)
            return false;
        if (!matches)
        {
            state.Count++;
            return false;
        }

        attempts.TryRemove(address, out _);
        return true;
    }
}

static bool HasSameOrigin(HttpContext context)
{
    var origin = context.Request.Headers.Origin.ToString();
    return Uri.TryCreate(origin, UriKind.Absolute, out var uri) &&
        uri.Scheme == Uri.UriSchemeHttps &&
        uri.Authority.Equals(context.Request.Host.Value, StringComparison.OrdinalIgnoreCase);
}

static bool IsPrivateAddress(IPAddress address)
{
    if (address.IsIPv4MappedToIPv6)
        address = address.MapToIPv4();
    if (IPAddress.IsLoopback(address))
        return true;

    var bytes = address.GetAddressBytes();
    if (address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)
    {
        return bytes[0] == 10 ||
            (bytes[0] == 172 && bytes[1] is >= 16 and <= 31) ||
            (bytes[0] == 192 && bytes[1] == 168) ||
            (bytes[0] == 169 && bytes[1] == 254);
    }

    return address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6 &&
        (address.IsIPv6LinkLocal || (bytes[0] & 0xFE) == 0xFC);
}

static async Task<string?> ReceiveTextAsync(WebSocket socket, CancellationToken cancellationToken)
{
    var buffer = new byte[512];
    using var message = new MemoryStream();
    WebSocketReceiveResult result;
    do
    {
        result = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), cancellationToken);
        if (result.MessageType == WebSocketMessageType.Close)
            return null;
        if (result.MessageType != WebSocketMessageType.Text || message.Length + result.Count > buffer.Length)
            return null;
        message.Write(buffer, 0, result.Count);
    } while (!result.EndOfMessage);

    return Encoding.UTF8.GetString(message.ToArray());
}

static Task SendTextAsync(WebSocket socket, string text, CancellationToken cancellationToken) =>
    socket.SendAsync(Encoding.UTF8.GetBytes(text), WebSocketMessageType.Text, true, cancellationToken);

static async Task CloseSocketAsync(WebSocket socket, WebSocketCloseStatus status, string reason)
{
    if (socket.State == WebSocketState.Open)
        await socket.CloseAsync(status, reason, CancellationToken.None);
}

sealed class FailedLogins
{
    public int Count;
    public DateTimeOffset LastFailure;
}

sealed record StoredDevice(string TokenHash, DateTimeOffset CreatedAt);

sealed class PairedDeviceStore
{
    const int MaximumDevices = 20;
    readonly string path;
    readonly object gate = new();
    readonly List<StoredDevice> devices;

    public PairedDeviceStore(string path)
    {
        this.path = path;
        devices = File.Exists(path)
            ? JsonSerializer.Deserialize<List<StoredDevice>>(File.ReadAllText(path))
                ?? throw new InvalidDataException("Paired-device data is invalid.")
            : new List<StoredDevice>();
        if (devices.Any(device => device is null || !IsHash(device.TokenHash)))
            throw new InvalidDataException("Paired-device data contains an invalid credential.");
    }

    public bool IsAuthorized(string token)
    {
        if (token.Length is < 32 or > 128)
            return false;
        var candidate = SHA256.HashData(Encoding.UTF8.GetBytes(token));
        lock (gate)
        {
            return devices.Any(device =>
                CryptographicOperations.FixedTimeEquals(Convert.FromHexString(device.TokenHash), candidate));
        }
    }

    public string IssueToken()
    {
        var token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
        lock (gate)
        {
            if (devices.Count >= MaximumDevices)
                devices.Remove(devices.MinBy(device => device.CreatedAt)!);
            devices.Add(new StoredDevice(hash, DateTimeOffset.UtcNow));
            Save();
        }
        return token;
    }

    public void Forget(string token)
    {
        var candidate = SHA256.HashData(Encoding.UTF8.GetBytes(token));
        lock (gate)
        {
            var index = devices.FindIndex(device =>
                CryptographicOperations.FixedTimeEquals(Convert.FromHexString(device.TokenHash), candidate));
            if (index >= 0)
            {
                devices.RemoveAt(index);
                Save();
            }
        }
    }

    void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporaryPath = path + ".tmp";
        File.WriteAllText(temporaryPath, JsonSerializer.Serialize(devices));
        File.Move(temporaryPath, path, overwrite: true);
    }

    static bool IsHash(string? value)
    {
        if (value is null || value.Length != 64)
            return false;
        try { return Convert.FromHexString(value).Length == 32; }
        catch (FormatException) { return false; }
    }
}

sealed class SemaphoreReleaser(SemaphoreSlim semaphore) : IDisposable
{
    public void Dispose() => semaphore.Release();
}

[StructLayout(LayoutKind.Explicit, Size = 40)]
struct InputEvent
{
    [FieldOffset(0)] public uint Type;
    [FieldOffset(8)] public int Dx;
    [FieldOffset(12)] public int Dy;
    [FieldOffset(16)] public int Data;
    [FieldOffset(20)] public uint MouseFlags;
    [FieldOffset(8)] public ushort Vk;
    [FieldOffset(10)] public ushort Scan;
    [FieldOffset(12)] public uint KeyFlags;
}

static class Input
{
    const uint KeyUp = 0x0002;
    const uint ExtendedKey = 0x0001;
    const uint Unicode = 0x0004;
    const uint MouseLeftDown = 0x0002;
    const uint MouseLeftUp = 0x0004;
    const uint MouseRightDown = 0x0008;
    const uint MouseRightUp = 0x0010;
    const uint MouseMiddleDown = 0x0020;
    const uint MouseMiddleUp = 0x0040;

    static readonly HashSet<ushort> AllowedKeys = new(
        Enumerable.Range(0x30, 10)
            .Concat(Enumerable.Range(0x41, 26))
            .Concat(Enumerable.Range(0x70, 12))
            .Concat(new[] { 8, 9, 13, 16, 17, 18, 27, 32, 33, 34, 35, 36, 37, 38, 39, 40, 46, 91, 173, 174, 175, 176, 177, 179 })
            .Select(value => (ushort)value));

    [DllImport("user32.dll", SetLastError = true)]
    static extern uint SendInput(uint count, InputEvent[] inputs, int size);

    static bool Send(params InputEvent[] inputs) =>
        SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<InputEvent>()) == inputs.Length;

    static InputEvent Mouse(uint flags, int x = 0, int y = 0, int data = 0) =>
        new() { Type = 0, MouseFlags = flags, Dx = x, Dy = y, Data = data };

    static InputEvent Key(ushort virtualKey, bool up) =>
        new()
        {
            Type = 1,
            Vk = virtualKey,
            KeyFlags = (up ? KeyUp : 0) |
                (virtualKey is >= 0x25 and <= 0x28 or 0x5B or 0x5C ? ExtendedKey : 0)
        };

    public static bool Run(string message)
    {
        if (message.StartsWith("t ", StringComparison.Ordinal))
        {
            var text = message[2..];
            if (text.Length > 256 || text.Any(char.IsControl))
                return false;

            var inputs = new List<InputEvent>(text.Length * 2);
            foreach (var character in text)
            {
                inputs.Add(new InputEvent { Type = 1, Scan = character, KeyFlags = Unicode });
                inputs.Add(new InputEvent { Type = 1, Scan = character, KeyFlags = Unicode | KeyUp });
            }
            return inputs.Count == 0 || Send(inputs.ToArray());
        }

        var parts = message.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 3 && parts[0] == "m" &&
            TryInt(parts[1], -1000, 1000, out var dx) &&
            TryInt(parts[2], -1000, 1000, out var dy))
            return Send(Mouse(0x0001, dx, dy));

        if (parts.Length == 2 && parts[0] == "s" &&
            TryInt(parts[1], -1200, 1200, out var scroll))
            return Send(Mouse(0x0800, data: scroll));

        if (parts.Length == 1)
        {
            return parts[0] switch
            {
                "l" => Send(Mouse(MouseLeftDown), Mouse(MouseLeftUp)),
                "r" => Send(Mouse(MouseRightDown), Mouse(MouseRightUp)),
                "middle" => Send(Mouse(MouseMiddleDown), Mouse(MouseMiddleUp)),
                "down" => Send(Mouse(MouseLeftDown)),
                "up" => Send(Mouse(MouseLeftUp)),
                _ => false
            };
        }

        if (parts.Length is >= 2 and <= 8 && parts[0] == "k")
        {
            var keys = new List<ushort>(parts.Length - 1);
            foreach (var part in parts.Skip(1))
            {
                if (!ushort.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out var key) ||
                    !AllowedKeys.Contains(key))
                    return false;
                keys.Add(key);
            }

            var inputs = keys.Select(key => Key(key, false))
                .Concat(keys.AsEnumerable().Reverse().Select(key => Key(key, true)))
                .ToArray();
            return Send(inputs);
        }

        return false;
    }

    public static void ReleaseButtons()
    {
        Send(Mouse(MouseLeftUp), Mouse(MouseRightUp), Mouse(MouseMiddleUp));
    }

    static bool TryInt(string value, int minimum, int maximum, out int result) =>
        int.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out result) &&
        result >= minimum && result <= maximum;
}

static class Pad
{
    static IXbox360Controller? pad;
    static readonly Dictionary<string, Xbox360Button> Buttons = new()
    {
        ["A"] = Xbox360Button.A, ["B"] = Xbox360Button.B, ["X"] = Xbox360Button.X, ["Y"] = Xbox360Button.Y,
        ["Start"] = Xbox360Button.Start, ["Select"] = Xbox360Button.Back,
        ["L1"] = Xbox360Button.LeftShoulder, ["R1"] = Xbox360Button.RightShoulder,
        ["▲"] = Xbox360Button.Up, ["▼"] = Xbox360Button.Down, ["◀"] = Xbox360Button.Left, ["▶"] = Xbox360Button.Right
    };

    public static bool Run(string message)
    {
        var parts = message.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 4 && parts[0] == "j" &&
            (parts[1] == "L" || parts[1] == "R") &&
            short.TryParse(parts[2], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var x) &&
            short.TryParse(parts[3], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var y))
        {
            if (!TryConnect())
                return false;
            var left = parts[1] == "L";
            pad!.SetAxisValue(left ? Xbox360Axis.LeftThumbX : Xbox360Axis.RightThumbX, x);
            pad.SetAxisValue(left ? Xbox360Axis.LeftThumbY : Xbox360Axis.RightThumbY, y);
            return true;
        }

        if (parts.Length == 3 && parts[0] == "g" &&
            (parts[2] == "0" || parts[2] == "1"))
        {
            if (!TryConnect())
                return false;
            if (parts[1] is "L2" or "R2")
            {
                pad!.SetSliderValue(parts[1] == "L2" ? Xbox360Slider.LeftTrigger : Xbox360Slider.RightTrigger,
                    (byte)(parts[2] == "1" ? 255 : 0));
                return true;
            }
            if (Buttons.TryGetValue(parts[1], out var button))
            {
                pad!.SetButtonState(button, parts[2] == "1");
                return true;
            }
        }

        return false;
    }

    public static void Reset() => pad?.ResetReport();

    static bool TryConnect()
    {
        if (pad is not null)
            return true;
        try
        {
            var controller = new ViGEmClient().CreateXbox360Controller();
            controller.Connect();
            pad = controller;
            return true;
        }
        catch (Exception exception) when (exception is
            DllNotFoundException or
            InvalidOperationException or
            VigemBusNotFoundException or
            VigemBusAccessFailedException or
            VigemBusVersionMismatchException or
            VigemAllocFailedException or
            VigemNoFreeSlotException)
        {
            return false;
        }
    }

}

sealed record CertificateSettings(string Thumbprint, string IpAddress, string RootThumbprint);
