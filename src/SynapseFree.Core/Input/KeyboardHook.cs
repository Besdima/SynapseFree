using System.Runtime.InteropServices;
using SynapseFree.Core.Interop;

namespace SynapseFree.Core.Input;

/// <summary>
/// Hosts a WH_KEYBOARD_LL hook on a dedicated high-priority thread with its own message loop and feeds every event
/// to the <see cref="InputRouter"/>. The callback must stay fast: Windows silently drops hooks that time out.
/// </summary>
public sealed class KeyboardHook : IDisposable
{
    private readonly InputRouter _router;
    private readonly ManualResetEventSlim _started = new();
    private User32.LowLevelHookProc? _proc; // must stay referenced while the hook is installed
    private IntPtr _hook;
    private Thread? _thread;
    private uint _threadId;
    private Exception? _startError;

    public KeyboardHook(InputRouter router) => _router = router;

    public void Start()
    {
        _thread = new Thread(Run) { IsBackground = true, Name = "KeyboardHook", Priority = ThreadPriority.Highest };
        _thread.Start();
        _started.Wait();
        if (_startError is not null)
            throw _startError;
    }

    private void Run()
    {
        _threadId = User32.GetCurrentThreadId();
        _proc = Callback;
        _hook = User32.SetWindowsHookEx(User32.WH_KEYBOARD_LL, _proc, User32.GetModuleHandle(null), 0);
        if (_hook == IntPtr.Zero)
        {
            _startError = new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error(), "SetWindowsHookEx failed");
            _started.Set();
            return;
        }
        _started.Set();

        while (User32.GetMessage(out var msg, IntPtr.Zero, 0, 0) > 0)
        {
            User32.TranslateMessage(ref msg);
            User32.DispatchMessage(ref msg);
        }

        User32.UnhookWindowsHookEx(_hook);
        _hook = IntPtr.Zero;
    }

    private IntPtr Callback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0)
        {
            try
            {
                var data = Marshal.PtrToStructure<User32.KBDLLHOOKSTRUCT>(lParam);
                bool isUp = (data.flags & User32.LLKHF_UP) != 0;
                bool own = (data.flags & User32.LLKHF_INJECTED) != 0 && data.dwExtraInfo == InputInjector.Signature;
                bool extended = (data.flags & User32.LLKHF_EXTENDED) != 0;
                if (_router.Handle(new KeyboardEvent((int)data.vkCode, isUp, own, (int)data.scanCode, extended)))
                    return new IntPtr(1);
            }
            catch
            {
                // Never let an exception unwind into user32; just pass the key through.
            }
        }
        return User32.CallNextHookEx(_hook, nCode, wParam, lParam);
    }

    public void Dispose()
    {
        if (_threadId != 0)
            User32.PostThreadMessage(_threadId, User32.WM_QUIT, IntPtr.Zero, IntPtr.Zero);
        _thread?.Join(TimeSpan.FromSeconds(2));
        _started.Dispose();
    }
}
