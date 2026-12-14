using System.Runtime.InteropServices;
using SynapseFree.Core.Interop;

namespace SynapseFree.Core.Input;

public sealed record RawKeyEvent(string DevicePath, int VirtualKey, int MakeCode, bool IsUp, bool IsExtended);

public sealed record RawMouseButtonEvent(string DevicePath, ushort ButtonFlags, short WheelDelta);

/// <summary>
/// Diagnostic listener: reports every keystroke and mouse button with the path of the physical device that sent it.
/// Runs its own thread with a message-only window. It only observes and can't block input.
/// </summary>
public sealed class RawInputMonitor : IDisposable
{
    private readonly Dictionary<IntPtr, string> _deviceNames = new();
    private readonly ManualResetEventSlim _started = new();
    private Thread? _thread;
    private uint _threadId;
    private User32.WndProc? _wndProc; // kept alive for the lifetime of the window
    private Exception? _startError;

    public event Action<RawKeyEvent>? KeyEvent;
    public event Action<RawMouseButtonEvent>? MouseButtonEvent;

    public void Start()
    {
        _thread = new Thread(Run) { IsBackground = true, Name = "RawInputMonitor" };
        _thread.Start();
        _started.Wait();
        if (_startError is not null)
            throw _startError;
    }

    private void Run()
    {
        try
        {
            _threadId = User32.GetCurrentThreadId();
            _wndProc = WndProc;
            string className = "SynapseFreeRawInput_" + Environment.ProcessId;
            var wc = new User32.WNDCLASSEX
            {
                cbSize = Marshal.SizeOf<User32.WNDCLASSEX>(),
                lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_wndProc),
                hInstance = User32.GetModuleHandle(null),
                lpszClassName = className,
            };
            if (User32.RegisterClassEx(ref wc) == 0)
                throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error(), "RegisterClassEx failed");

            IntPtr hwnd = User32.CreateWindowEx(0, className, "", 0, 0, 0, 0, 0, User32.HWND_MESSAGE, IntPtr.Zero, wc.hInstance, IntPtr.Zero);
            if (hwnd == IntPtr.Zero)
                throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error(), "CreateWindowEx failed");

            var devices = new[]
            {
                new User32.RAWINPUTDEVICE { usUsagePage = 0x01, usUsage = 0x06, dwFlags = User32.RIDEV_INPUTSINK, hwndTarget = hwnd },
                new User32.RAWINPUTDEVICE { usUsagePage = 0x01, usUsage = 0x02, dwFlags = User32.RIDEV_INPUTSINK, hwndTarget = hwnd },
            };
            if (!User32.RegisterRawInputDevices(devices, (uint)devices.Length, (uint)Marshal.SizeOf<User32.RAWINPUTDEVICE>()))
                throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error(), "RegisterRawInputDevices failed");
        }
        catch (Exception ex) // cwm:ignore AP005 -- thread boundary: rethrown to the caller of Start
        {
            _startError = ex;
            _started.Set();
            return;
        }

        _started.Set();
        while (User32.GetMessage(out var msg, IntPtr.Zero, 0, 0) > 0)
        {
            User32.TranslateMessage(ref msg);
            User32.DispatchMessage(ref msg);
        }
    }

    private IntPtr WndProc(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        if (msg == User32.WM_INPUT)
        {
            try
            {
                HandleRawInput(lParam);
            }
            catch
            {
                // Never let an exception escape into native code.
            }
        }
        return User32.DefWindowProc(hwnd, msg, wParam, lParam);
    }

    private void HandleRawInput(IntPtr hRawInput)
    {
        uint headerSize = (uint)Marshal.SizeOf<User32.RAWINPUTHEADER>();
        uint size = 0;
        User32.GetRawInputData(hRawInput, User32.RID_INPUT, IntPtr.Zero, ref size, headerSize);
        if (size == 0)
            return;

        IntPtr buffer = Marshal.AllocHGlobal((int)size);
        try
        {
            if (User32.GetRawInputData(hRawInput, User32.RID_INPUT, buffer, ref size, headerSize) != size)
                return;

            var header = Marshal.PtrToStructure<User32.RAWINPUTHEADER>(buffer);
            string device = DeviceName(header.hDevice);
            if (header.dwType == User32.RIM_TYPEKEYBOARD)
            {
                var kb = Marshal.PtrToStructure<User32.RAWKEYBOARD>(buffer + (int)headerSize);
                KeyEvent?.Invoke(new RawKeyEvent(device, kb.VKey, kb.MakeCode,
                    (kb.Flags & User32.RI_KEY_BREAK) != 0, (kb.Flags & 0x02) != 0));
            }
            else if (header.dwType == User32.RIM_TYPEMOUSE)
            {
                var mouse = Marshal.PtrToStructure<User32.RAWMOUSE>(buffer + (int)headerSize);
                if (mouse.usButtonFlags != 0)
                    MouseButtonEvent?.Invoke(new RawMouseButtonEvent(device, mouse.usButtonFlags, unchecked((short)mouse.usButtonData)));
            }
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    private string DeviceName(IntPtr hDevice)
    {
        if (hDevice == IntPtr.Zero)
            return "(injected / unknown)";
        if (_deviceNames.TryGetValue(hDevice, out var cached))
            return cached;

        uint chars = 0;
        User32.GetRawInputDeviceInfo(hDevice, User32.RIDI_DEVICENAME, null, ref chars);
        string name = "(unknown)";
        if (chars > 0)
        {
            var buffer = new char[chars];
            if (User32.GetRawInputDeviceInfo(hDevice, User32.RIDI_DEVICENAME, buffer, ref chars) > 0)
                name = new string(buffer).TrimEnd('\0');
        }
        _deviceNames[hDevice] = name;
        return name;
    }

    public void Dispose()
    {
        if (_threadId != 0)
            User32.PostThreadMessage(_threadId, User32.WM_QUIT, IntPtr.Zero, IntPtr.Zero);
        _thread?.Join(TimeSpan.FromSeconds(2));
        _started.Dispose();
    }
}
