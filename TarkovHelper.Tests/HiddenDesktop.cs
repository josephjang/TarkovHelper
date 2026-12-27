using System.ComponentModel;
using System.Runtime.InteropServices;

namespace TarkovHelper.Tests;

/// <summary>
/// A Windows desktop that never shows on the screen, for a test that opens a popup. A popup is
/// always a window of its own. On the user's desktop it would show there and take the focus from
/// the program that the user works in. The keyboard focus works on this desktop. The mouse capture
/// of WPF does not, because Windows gives no cursor position outside the desktop on the screen.
/// <para>
/// One desktop is for one thread. With a shared one, the first window of a later thread took two
/// seconds to create. Dispose it when the thread has ended.
/// </para>
/// </summary>
internal sealed class HiddenDesktop : IDisposable
{
    private const uint GenericAll = 0x10000000;

    private readonly IntPtr _handle;

    internal HiddenDesktop()
    {
        _handle = CreateDesktop(
            "TarkovHelper.Tests-" + Guid.NewGuid().ToString("N"), IntPtr.Zero, IntPtr.Zero, 0, GenericAll, IntPtr.Zero);
        if (_handle == IntPtr.Zero) throw new Win32Exception();
    }

    /// <summary>
    /// Moves the current thread to the desktop and makes it an STA thread. Windows moves only a
    /// thread without windows, and an STA thread already has one. The thread therefore has to
    /// start without an apartment state.
    /// </summary>
    internal void EnterAsSta()
    {
        if (!SetThreadDesktop(_handle)) throw new Win32Exception();

        // .NET gives a new thread the MTA state, and changes that only by way of Unknown.
        Thread.CurrentThread.SetApartmentState(ApartmentState.Unknown);
        Thread.CurrentThread.SetApartmentState(ApartmentState.STA);
    }

    /// <summary>
    /// Windows refuses while a thread still uses the desktop, and a helper thread of WPF can do
    /// that. It then removes the desktop with the process, so the result does not matter.
    /// </summary>
    public void Dispose() => CloseDesktop(_handle);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateDesktop(
        string name, IntPtr device, IntPtr deviceMode, int flags, uint access, IntPtr security);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetThreadDesktop(IntPtr desktop);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseDesktop(IntPtr desktop);
}
