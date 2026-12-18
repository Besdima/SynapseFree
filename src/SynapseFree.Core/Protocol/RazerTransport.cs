using SynapseFree.Core.Hid;

namespace SynapseFree.Core.Protocol;

/// <summary>
/// Sends Razer reports over one HID collection with HidD_SetFeature and reads the response with HidD_GetFeature
/// (report ID 0 + 90 bytes). Thread-safe: one request/response exchange at a time.
/// </summary>
public sealed class RazerTransport : IDisposable
{
    public const int FeatureBufferLength = RazerReport.Size + 1; // report ID 0 + 90 bytes

    private readonly HidDevice _device;
    private readonly object _gate = new();

    public RazerTransport(HidDevice device, byte transactionId)
    {
        _device = device;
        TransactionId = transactionId;
    }

    public string DevicePath => _device.Path;
    public byte TransactionId { get; set; }

    /// <summary>Delay between SET_REPORT and the first GET_REPORT. OpenRazer uses roughly 0.6–1 ms for mice.</summary>
    public TimeSpan ResponseDelay { get; set; } = TimeSpan.FromMilliseconds(2);

    /// <summary>How long to keep polling while the device answers BUSY.</summary>
    public TimeSpan BusyTimeout { get; set; } = TimeSpan.FromMilliseconds(500);

    public static RazerTransport Open(string path, byte transactionId) => new(HidDevice.Open(path), transactionId);

    /// <summary>
    /// Sends a request and returns the device's response. A BUSY response is polled again with GET_REPORT only;
    /// the request is not re-sent for that, because a busy write has already been accepted.
    /// <para>
    /// The mouse has one response buffer shared by every program talking to it. If another program's exchange lands in
    /// between, the response belongs to a different command; then the request is sent again (all commands used
    /// here are safe to repeat).
    /// </para>
    /// </summary>
    public RazerReport Send(RazerReport request)
    {
        const int attempts = 4;
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                return SendOnce(request);
            }
            catch (RazerMismatchException) when (attempt < attempts)
            {
                Thread.Sleep(5 * attempt);
            }
        }
    }

    private sealed class RazerMismatchException(string message) : RazerException(message);

    private RazerReport SendOnce(RazerReport request)
    {
        lock (_gate)
        {
            StampTransactionId(request, TransactionId);
            var buffer = new byte[FeatureBufferLength];
            request.WriteTo(buffer.AsSpan(1));

            if (!_device.TrySetFeature(buffer, out int setError))
                throw new RazerException($"SET_REPORT failed (Win32 error {setError}) for {Describe(request)}.");

            Thread.Sleep(ResponseDelay);

            var busyClock = System.Diagnostics.Stopwatch.StartNew(); // monotonic, unaffected by clock changes
            while (true)
            {
                var response = new byte[FeatureBufferLength];
                if (!_device.TryGetFeature(response, out int getError))
                    throw new RazerException($"GET_REPORT failed (Win32 error {getError}) for {Describe(request)}.");

                var parsed = RazerReport.Parse(response.AsSpan(1));
                switch (parsed.Status)
                {
                    case RazerStatus.Successful:
                        if (parsed.CommandClass != request.CommandClass || parsed.CommandId != request.CommandId)
                            throw new RazerMismatchException(
                                $"Response did not match request {Describe(request)}: got {Describe(parsed)}.")
                            { Status = parsed.Status };
                        return parsed;

                    case RazerStatus.Busy:
                    case RazerStatus.New:
                        if (busyClock.Elapsed > BusyTimeout)
                            throw new RazerException($"Device stayed busy for {Describe(request)}.") { Status = parsed.Status };
                        Thread.Sleep(2);
                        continue;

                    default:
                        throw new RazerException($"Device returned {parsed.Status} for {Describe(request)}.")
                        { Status = parsed.Status };
                }
            }
        }
    }

    /// <summary>Gives a request the transport's transaction ID unless it keeps its own.</summary>
    internal static void StampTransactionId(RazerReport request, byte transportId)
    {
        if (!request.OwnTransactionId)
            request.TransactionId = transportId;
    }

    /// <summary>Like <see cref="Send"/> but returns null instead of throwing.</summary>
    public RazerReport? TrySend(RazerReport request, out string? error)
    {
        try
        {
            error = null;
            return Send(request);
        }
        catch (RazerException ex)
        {
            error = ex.Message;
            return null;
        }
    }

    private static string Describe(RazerReport report) => $"class 0x{report.CommandClass:X2} id 0x{report.CommandId:X2}";

    public void Dispose() => _device.Dispose();
}
