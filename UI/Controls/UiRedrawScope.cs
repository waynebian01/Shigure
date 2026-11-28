using System.Runtime.InteropServices;

namespace Shigure;

/// <summary>批量替换子控件时暂停窗口绘制，完成后统一刷新。</summary>
internal sealed class UiRedrawScope : IDisposable
{
    private readonly Control _control;
    private readonly IntPtr _handle;

    internal UiRedrawScope(Control control)
    {
        _control = control;
        if (control.IsHandleCreated && control.Visible)
        {
            _handle = control.Handle;
            SendMessage(_handle, 0x000B, IntPtr.Zero, IntPtr.Zero);
        }
    }

    public void Dispose()
    {
        if (_handle == IntPtr.Zero || _control.IsDisposed || !_control.IsHandleCreated || _control.Handle != _handle) return;
        SendMessage(_handle, 0x000B, new IntPtr(1), IntPtr.Zero);
        // 内容变短时也要擦除原子控件占用的区域，再重绘父窗口和子控件。
        const uint invalidate = 0x0001, erase = 0x0004, allChildren = 0x0080, updateNow = 0x0100, frame = 0x0400;
        RedrawWindow(_handle, IntPtr.Zero, IntPtr.Zero, invalidate | erase | allChildren | updateNow | frame);
    }

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool RedrawWindow(IntPtr window, IntPtr updateRect, IntPtr updateRegion, uint flags);
}
