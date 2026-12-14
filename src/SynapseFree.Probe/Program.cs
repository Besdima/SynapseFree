using SynapseFree.Core.Devices;
using SynapseFree.Core.Hid;
using SynapseFree.Core.Input;
using SynapseFree.Core.Protocol;

// SynapseFree.Probe — diagnostics. enum, mouse, buttons and keys only read. writetest, roundtrip and dpiexp change
// settings on the mouse, verify them, and restore the original values before exiting.
string mode = args.Length > 0 ? args[0].ToLowerInvariant() : "enum";
switch (mode)
{
    case "enum": Enumerate(); break;
    case "mouse": MouseInfo(); break;
    case "buttons": Buttons(args.Length > 1 ? args[1] : "both"); break;
    case "keys": Keys(args.Length > 1 && int.TryParse(args[1], out int seconds) ? seconds : 0); break;
    case "writetest": WriteTest(); break;
    case "roundtrip": RoundTrip(); break;
    case "dpiexp": DpiExperiment(); break;
    case "commit": Commit(); break;
    case "getscan": GetScan(); break;
    case "plate": { var ep = RazerDeviceLocator.Locate(0x0067); if (ep is null) break; using var tr = RazerTransport.Open(ep.Collection.Path, ep.TransactionId); foreach (byte size in new byte[] { 0x01, 0x02, 0x50 }) { var r = tr.TrySend(RazerReport.Create(0x00, 0xB9, size), out var err); Console.WriteLine($"00/B9 size {size:X2}: {(r is null ? err : Convert.ToHexString(r.Arguments, 0, 4) + " (size " + r.DataSize.ToString("X2") + ")")}"); } break; }
    case "platewatch": PlateWatch(args.Length > 1 && int.TryParse(args[1], out int watchSeconds) ? watchSeconds : 75); break;
    default:
        Console.WriteLine("usage: SynapseFree.Probe [enum | mouse | buttons [0..5|both|all] | keys [seconds] | writetest | roundtrip]");
        break;
}

static void Enumerate()
{
    var collections = HidDeviceEnumerator.Enumerate();
    Console.WriteLine($"{collections.Count} Razer HID collections:\n");
    Console.WriteLine($"{"Device",-26} {"Usage",-34} {"In",4} {"Out",4} {"Feat",4} RW  Product");
    foreach (var c in collections)
        Console.WriteLine($"{c.ShortName,-26} {c.UsageDescription,-34} {c.InputReportLength,4} {c.OutputReportLength,4} " +
                          $"{c.FeatureReportLength,4} {(c.OpenedReadWrite ? "rw" : "--")}  {c.ProductName}");

    Console.WriteLine("\nControl-channel probe (get firmware version, every candidate x transaction ID):\n");
    foreach (var pid in collections.Select(c => c.ProductId).Distinct())
    {
        var model = DeviceRegistry.Get(pid);
        Console.WriteLine($"{model.Name} (1532:{pid:X4})");
        var candidates = RazerDeviceLocator.ControlCandidates(collections, model).ToList();
        if (candidates.Count == 0)
            Console.WriteLine("  no collection with a 91-byte feature report");
        foreach (var candidate in candidates)
        {
            var endpoint = RazerDeviceLocator.TryEndpoint(model, candidate);
            if (endpoint is null)
            {
                Console.WriteLine($"  {candidate.ShortName}: no answer");
                continue;
            }

            string serial = "?";
            using (var transport = RazerTransport.Open(candidate.Path, endpoint.TransactionId))
            {
                var response = transport.TrySend(RazerCommands.GetSerial(), out var error);
                if (response is not null)
                    serial = System.Text.Encoding.ASCII.GetString(response.Arguments.Take(22).TakeWhile(b => b != 0).ToArray());
                else
                    serial = "error: " + error;
            }
            Console.WriteLine($"  {candidate.ShortName}: OK  txn=0x{endpoint.TransactionId:X2}  firmware={endpoint.FirmwareVersion}  serial={serial}");
        }
    }
}

static void MouseInfo()
{
    using var mouse = RazerMouse.TryOpenFirst();
    if (mouse is null)
    {
        Console.WriteLine("No supported Razer mouse answered.");
        return;
    }
    Console.WriteLine($"{mouse.Model.Name} on {mouse.Endpoint.Collection.ShortName}, txn 0x{mouse.Endpoint.TransactionId:X2}, firmware {mouse.FirmwareVersion}");
    Try("Serial", () => mouse.GetSerial());
    Try("DPI", () => mouse.GetDpi().ToString());
    Try("Polling rate", () => $"{mouse.GetPollingRate()} Hz");
}

static void Buttons(string which)
{
    using var mouse = RazerMouse.TryOpenFirst();
    if (mouse is null)
    {
        Console.WriteLine("No supported Razer mouse answered.");
        return;
    }
    byte[] profiles = which switch
    {
        "both" => [0x00, 0x01],
        "all" => [0x00, 0x01, 0x02, 0x03, 0x04, 0x05],
        _ when byte.TryParse(which, out byte p) => [p],
        _ => [0x00, 0x01],
    };
    Console.WriteLine($"Reading button functions from {mouse.Model.Name} (read-only)...\n");
    foreach (byte profile in profiles)
    {
        int answered = 0;
        Console.WriteLine($"Profile {profile}, layer 0:");
        for (int id = 0x01; id <= 0x7F; id++)
        {
            var function = mouse.TryGetButtonFunction((byte)id, layer: 0, profile: profile);
            if (function is null)
                continue;
            answered++;
            Console.WriteLine($"  button 0x{id:X2}: {function.ToHex()}  {function}");
        }
        if (answered == 0)
            Console.WriteLine("  (no button answered)");
        Console.WriteLine();
    }
}

static void Keys(int seconds)
{
    Console.WriteLine(seconds > 0
        ? $"Press keys and mouse buttons for the next {seconds} seconds; each line shows which physical device sent it.\n"
        : "Press keys and mouse buttons; each line shows which physical device sent it. Ctrl+C to quit.\n");
    using var monitor = new RawInputMonitor();
    monitor.KeyEvent += e => Console.WriteLine(
        $"KEY   vk=0x{e.VirtualKey:X2} ({(ConsoleKey)e.VirtualKey,-12}) scan=0x{e.MakeCode:X2}{(e.IsExtended ? "e" : " ")} {(e.IsUp ? "up  " : "down")}  {Short(e.DevicePath)}");
    monitor.MouseButtonEvent += e => Console.WriteLine(
        $"MOUSE flags=0x{e.ButtonFlags:X4} wheel={e.WheelDelta,5}  {Short(e.DevicePath)}");
    monitor.Start();
    var quit = new ManualResetEventSlim();
    Console.CancelKeyPress += (_, a) => { a.Cancel = true; quit.Set(); };
    if (seconds > 0)
        quit.Wait(TimeSpan.FromSeconds(seconds));
    else
        quit.Wait();
    Console.WriteLine("Done.");
}

static string Short(string path)
{
    int start = path.IndexOf("VID_", StringComparison.OrdinalIgnoreCase);
    if (start < 0) return path;
    int end = path.IndexOf('#', start);
    return end > start ? path[start..end] : path[start..];
}

static void Try(string label, Func<string> read)
{
    try { Console.WriteLine($"  {label}: {read()}"); }
    catch (Exception ex) { Console.WriteLine($"  {label}: error: {ex.Message}"); }
}

// Writes F24 to side button 0x4B (the "=" button), reads it back, then restores the original binding.
static void WriteTest()
{
    using var mouse = RazerMouse.TryOpenFirst();
    if (mouse is null)
    {
        Console.WriteLine("No supported Razer mouse answered.");
        return;
    }
    const byte button = 0x4B;
    var original = mouse.GetButtonFunction(button);
    Console.WriteLine($"Original 0x{button:X2}: {original.ToHex()} ({original})");
    try
    {
        var f24 = ButtonFunction.Keyboard(HidUsages.F24);
        mouse.SetButtonFunction(button, f24);
        var readBack = mouse.GetButtonFunction(button);
        Console.WriteLine($"After write: {readBack.ToHex()} ({readBack}) -> {(readBack.Equals(f24) ? "OK" : "MISMATCH")}");
    }
    finally
    {
        mouse.SetButtonFunction(button, original);
        var restored = mouse.GetButtonFunction(button);
        Console.WriteLine($"Restored:    {restored.ToHex()} ({restored}) -> {(restored.Equals(original) ? "OK" : "MISMATCH")}");
    }
}

// Changes DPI, polling rate and every side button (both plates), verifies each by reading back, and puts everything back.
static void RoundTrip()
{
    using var mouse = RazerMouse.TryOpenFirst();
    if (mouse is null)
    {
        Console.WriteLine("No supported Razer mouse answered.");
        return;
    }

    var (dpiX, dpiY) = mouse.GetDpi();
    int hz = mouse.GetPollingRate();
    Console.WriteLine($"Start: {dpiX}x{dpiY} DPI, {hz} Hz");
    try
    {
        mouse.SetDpi(800);
        Console.WriteLine($"Set 800 DPI   -> reads {mouse.GetDpi()}");
        mouse.SetPollingRate(500);
        Console.WriteLine($"Set 500 Hz    -> reads {mouse.GetPollingRate()} Hz");
    }
    finally
    {
        mouse.SetDpi(dpiX, dpiY);
        mouse.SetPollingRate(hz);
        Console.WriteLine($"Restored      -> {mouse.GetDpi()} DPI, {mouse.GetPollingRate()} Hz");
    }

    var before = NagaButtonTable.All.Select(b => (b.Id, Function: mouse.GetButtonFunction(b.Id))).ToList();
    try
    {
        var state = new SynapseFree.Core.Config.NagaHardwareState();
        NagaButtonTable.Claim(mouse, state);
        Console.WriteLine($"Claim         -> state={NagaButtonTable.ReadClaimState(mouse)}, backed up {state.OriginalFunctions.Count} buttons");
    }
    finally
    {
        // Put back exactly what was there (not the factory defaults), then activate it.
        foreach (var (id, function) in before)
            mouse.SetButtonFunction(id, function);
        mouse.CommitButtonFunctions();
        var after = NagaButtonTable.All.Select(b => mouse.GetButtonFunction(b.Id)).ToList();
        bool same = before.Select(b => b.Function).SequenceEqual(after);
        Console.WriteLine($"Restore       -> {(same ? $"all {after.Count} buttons identical to before" : "MISMATCH")}");
        foreach (var ((id, _), function) in before.Zip(after))
            Console.WriteLine($"  0x{id:X2}: {function.ToHex()}  {function}");
    }
}

// Which storage byte does DPI write/read need on this mouse? Tries each combination, then restores.
static void DpiExperiment()
{
    var endpoint = RazerDeviceLocator.Locate(0x0067);
    if (endpoint is null)
    {
        Console.WriteLine("Naga Trinity not found.");
        return;
    }
    using var transport = RazerTransport.Open(endpoint.Collection.Path, endpoint.TransactionId);
    string Read(byte store)
    {
        var r = transport.TrySend(RazerCommands.GetDpi(store), out var error);
        return r is null ? "error " + error : $"{RazerCommands.ParseDpi(r)} raw={Convert.ToHexString(r.Arguments, 0, 7)}";
    }
    Console.WriteLine($"Initial: read(0)={Read(0)}  read(1)={Read(1)}");
    foreach (byte store in new byte[] { 0x00, 0x01 })
    {
        var w = transport.TrySend(RazerCommands.SetDpi(800, 800, store), out var error);
        Console.WriteLine($"write 800 store={store}: {(w is null ? "error " + error : "ok")} -> read(0)={Read(0)}  read(1)={Read(1)}");
        Thread.Sleep(300);
    }
    foreach (byte store in new byte[] { 0x00, 0x01 })
        transport.TrySend(RazerCommands.SetDpi(2500, 2500, store), out _);
    Console.WriteLine($"Restored: read(0)={Read(0)}  read(1)={Read(1)}");
}

// Tells the mouse to start using the button table stored in its memory (class 0x00, id 0xB3).
static void Commit()
{
    using var mouse = RazerMouse.TryOpenFirst();
    if (mouse is null)
    {
        Console.WriteLine("No supported Razer mouse answered.");
        return;
    }
    try
    {
        mouse.CommitButtonFunctions();
        Console.WriteLine("Commit accepted. The stored button table is now active.");
    }
    catch (RazerException ex)
    {
        Console.WriteLine($"Commit failed: {ex.Message}");
    }
}

// Read-only discovery: sends GET commands (id >= 0x80) in a few classes and prints the ones the mouse answers.
static void GetScan()
{
    var endpoint = RazerDeviceLocator.Locate(0x0067);
    if (endpoint is null)
    {
        Console.WriteLine("Naga Trinity not found.");
        return;
    }
    using var transport = RazerTransport.Open(endpoint.Collection.Path, endpoint.TransactionId);
    transport.BusyTimeout = TimeSpan.FromMilliseconds(200);
    foreach (byte cls in new byte[] { 0x00, 0x02, 0x04, 0x05 })
    {
        for (int id = 0x80; id <= 0x9F; id++)
        {
            if (cls == 0x02 && id == 0x8C)
                continue; // button table, already known
            var request = RazerReport.Create(cls, (byte)id, 0x50);
            var response = transport.TrySend(request, out var error);
            if (response is null)
            {
                if (error is not null && !error.Contains("NotSupported") && !error.Contains("Failure"))
                    Console.WriteLine($"  {cls:X2}/{id:X2}: {error}");
                continue;
            }
            int len = Math.Clamp((int)response.DataSize, 1, 80);
            Console.WriteLine($"  {cls:X2}/{id:X2} size={response.DataSize:X2}: {Convert.ToHexString(response.Arguments, 0, len)}");
        }
    }
}

// Interactive experiment (needs the user): finds which GET response changes when the side plate is swapped, and
// checks which keys the top buttons send. The top buttons and the 2-button plate are temporarily programmed with
// test keys and restored on exit.
static void PlateWatch(int seconds)
{
    if (System.Diagnostics.Process.GetProcessesByName("SynapseFree").Length > 0)
    {
        Console.WriteLine("SynapseFree is running. Exit it from the tray icon first, then run this again.");
        return;
    }
    var collections = HidDeviceEnumerator.Enumerate();
    var endpoint = RazerDeviceLocator.Locate(0x0067, collections);
    if (endpoint is null)
    {
        Console.WriteLine("Naga Trinity not found.");
        return;
    }
    var clock = System.Diagnostics.Stopwatch.StartNew();
    string T() => $"[{clock.Elapsed.TotalSeconds,5:0.0}s]";

    using var mouse = RazerMouse.Open(endpoint);
    using var transport = RazerTransport.Open(endpoint.Collection.Path, endpoint.TransactionId);
    transport.BusyTimeout = TimeSpan.FromMilliseconds(200);

    // 1. Which GET commands answer?
    var last = new Dictionary<(byte, byte), string>();
    foreach (byte cls in new byte[] { 0x00, 0x02, 0x04, 0x05, 0x06, 0x07, 0x0F })
    {
        for (int id = 0x80; id <= 0xBF; id++)
        {
            if (cls == 0x02 && id == 0x8C)
                continue;
            var response = transport.TrySend(RazerReport.Create(cls, (byte)id, 0x50), out _);
            if (response is not null)
                last[(cls, (byte)id)] = Convert.ToHexString(response.Arguments, 0, Math.Clamp((int)response.DataSize, 1, 80));
        }
    }
    Console.WriteLine($"{T()} Watching {last.Count} GET commands for changes.");

    // 2. Temporary test keys on the top buttons and the 2-button plate.
    var tests = new (byte Id, string Name, byte Usage)[]
    {
        (0x03, "wheel click", 0x88), (0x34, "tilt left", 0x89), (0x35, "tilt right", 0x8A),
        (0x0B, "DPI up", 0x92), (0x0C, "DPI down", 0x93),
        (0x05, "2-plate 0x05", 0x72), (0x04, "2-plate 0x04", 0x73),
    };
    var originals = tests.Select(t => (t.Id, Function: mouse.GetButtonFunction(t.Id))).ToList();
    string backupFile = Path.Combine(Path.GetTempPath(), "synapsefree-platewatch-backup.txt");
    File.WriteAllLines(backupFile, originals.Select(o => $"{o.Id:X2} {o.Function.ToHex()}"));
    Console.WriteLine($"{T()} Backed up the originals to {backupFile}");

    try
    {
        foreach (var t in tests)
        {
            try
            {
                mouse.SetButtonFunction(t.Id, ButtonFunction.Keyboard(t.Usage));
                Console.WriteLine($"{T()} 0x{t.Id:X2} ({t.Name}) -> HID usage 0x{t.Usage:X2}: ok");
            }
            catch (RazerException ex)
            {
                Console.WriteLine($"{T()} 0x{t.Id:X2} ({t.Name}) -> HID usage 0x{t.Usage:X2}: FAILED {ex.Message}");
            }
        }
        mouse.CommitButtonFunctions();

        // 3. Watch keys, vendor input reports and GET responses.
        using var monitor = new RawInputMonitor();
        monitor.KeyEvent += e =>
        {
            if (!e.IsUp)
                Console.WriteLine($"{T()} KEY vk=0x{e.VirtualKey:X2} scan=0x{e.MakeCode:X2}{(e.IsExtended ? "e" : "")}  {Short(e.DevicePath)}");
        };
        monitor.MouseButtonEvent += e =>
        {
            if ((e.ButtonFlags & 0x0C00) == 0) // ignore wheel scrolling
                Console.WriteLine($"{T()} MOUSE flags=0x{e.ButtonFlags:X4}  {Short(e.DevicePath)}");
        };
        monitor.Start();

        foreach (var c in collections.Where(c => c.ProductId == 0x0067 && c.OpenedReadWrite && c.InputReportLength > 0))
        {
            var device = HidDevice.TryOpen(c.Path);
            if (device is null || !device.IsReadWrite)
                continue;
            var name = c.ShortName;
            new Thread(() =>
            {
                var buffer = new byte[c.InputReportLength];
                while (device.TryReadInput(buffer, out int read))
                    Console.WriteLine($"{T()} HID {name}: {Convert.ToHexString(buffer, 0, read)}");
            }) { IsBackground = true }.Start();
        }

        Console.WriteLine($"{T()} Ready. Follow the steps now ({seconds} s).");
        var readyAt = clock.Elapsed;
        while (clock.Elapsed - readyAt < TimeSpan.FromSeconds(seconds))
        {
            foreach (var key in last.Keys.ToList())
            {
                var response = transport.TrySend(RazerReport.Create(key.Item1, key.Item2, 0x50), out _);
                if (response is null)
                    continue;
                string hex = Convert.ToHexString(response.Arguments, 0, Math.Clamp((int)response.DataSize, 1, 80));
                if (hex != last[key])
                {
                    Console.WriteLine($"{T()} GET {key.Item1:X2}/{key.Item2:X2} changed: {last[key].TrimEnd('0')} -> {hex.TrimEnd('0')}");
                    last[key] = hex;
                }
            }
            Thread.Sleep(400);
        }
    }
    finally
    {
        foreach (var (id, function) in originals)
            mouse.SetButtonFunction(id, function);
        mouse.CommitButtonFunctions();
        Console.WriteLine($"{T()} Restored the original functions of the test buttons. Done.");
    }
}
