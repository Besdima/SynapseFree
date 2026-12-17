using System.Runtime.InteropServices;
using SynapseFree.Core.Interop;

namespace SynapseFree.Core.Input;

/// <summary>
/// Hosts a WH_KEYBOARD_LL hook on a dedicated high-priority thread with its own message loop and feeds every event
/// to the <see cref="InputRouter"/>. The callback must stay fast: Windows silently drops hooks that time out.
/// <para>
/// Windows calls the most recently installed low-level hook first, and a hook that swallows a key hides it from the
/// older ones. Apps that grab the keyboard (the Remote Desktop clients) install their own hook when they come to the
/// front, which would hide the Naga's keys from this one; <see cref="MoveToFront"/> puts this hook ahead again.
/// </para>
/// </summary>
public sealed class KeyboardHook : IDisposable
{
    private const uint WM_APP_MOVE_TO_FRONT = 0x8000 + 0x52; // WM_APP + 'R'

    private readonly InputRouter _router;
    private readonly ManualResetEventSlim _started = new();
    private User32.LowLevelHookProc? _proc; // must stay referenced while the hook is installed
    private IntPtr _hook;
    private Thread? _thread;
    private uint _threadId;
    private Exception? _startError;
    private bool _reinstallFailed;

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
            if (msg.hwnd == IntPtr.Zero && msg.message == WM_APP_MOVE_TO_FRONT)
            {
                Reinstall();
                continue;
            }
            User32.TranslateMessage(ref msg);
            User32.DispatchMessage(ref msg);
        }

        User32.UnhookWindowsHookEx(_hook);
        _hook = IntPtr.Zero;
    }

    /// <summary>
    /// Makes this hook the first one Windows calls again (by installing it anew), so a keyboard-grabbing app that
    /// hooked in later can't swallow keys before SynapseFree sees them. Safe to call from any thread, often.
    /// </summary>
    public void MoveToFront()
    {
        if (_threadId != 0 && _hook != IntPtr.Zero)
            User32.PostThreadMessage(_threadId, WM_APP_MOVE_TO_FRONT, IntPtr.Zero, IntPtr.Zero);
    }

    /// <summary>
    /// Runs on the hook thread. The new hook goes in before the old one comes out, so no key is missed; and hook
    /// callbacks only run while this thread waits for messages, so no key is handled twice in between.
    /// </summary>
    private void Reinstall()
    {
        IntPtr fresh = User32.SetWindowsHookEx(User32.WH_KEYBOARD_LL, _proc!, User32.GetModuleHandle(null), 0);
        if (fresh == IntPtr.Zero)
        {
            if (!_reinstallFailed)
                Diagnostics.Log.Warn($"Couldn't move the keyboard hook to the front (error {Marshal.GetLastWin32Error()}); keeping the current one.");
            _reinstallFailed = true;
            return;
        }
        IntPtr old = _hook;
        _hook = fresh;
        User32.UnhookWindowsHookEx(old);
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
