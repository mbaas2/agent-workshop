using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ClickScheduler.App;

// A global low-level keyboard hook, so a confirm/cancel key is observed
// regardless of which window has focus: during capture, the target
// application keeps focus, and confirmation must not require clicking or
// focusing the overlay.
internal sealed class KeyboardHook : IDisposable
{
    // Kept as a field so the GC never collects the delegate while the
    // unmanaged hook still holds a pointer to it.
    private readonly NativeMethods.LowLevelKeyboardProc _proc;
    private readonly IntPtr _hookHandle;

    public event Action<Keys>? KeyDown;

    public KeyboardHook()
    {
        _proc = HookCallback;
        using var currentModule = System.Diagnostics.Process.GetCurrentProcess().MainModule!;
        _hookHandle = NativeMethods.SetWindowsHookEx(
            NativeMethods.WhKeyboardLl, _proc, NativeMethods.GetModuleHandle(currentModule.ModuleName), 0);
    }

    private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0 && ((int)wParam == NativeMethods.WmKeyDown || (int)wParam == NativeMethods.WmSysKeyDown))
        {
            var data = Marshal.PtrToStructure<NativeMethods.KbdLlHookStruct>(lParam);
            KeyDown?.Invoke((Keys)data.VkCode);
        }

        return NativeMethods.CallNextHookEx(_hookHandle, nCode, wParam, lParam);
    }

    public void Dispose() => NativeMethods.UnhookWindowsHookEx(_hookHandle);
}
