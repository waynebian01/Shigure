namespace Shigure;

/// <summary>模块列表空白处不改变当前选中项。</summary>
internal sealed class ModuleListBox : UiThemedListBox
{
    private bool _ignoreMouseUp;

    protected override void WndProc(ref Message message)
    {
        const int leftDown = 0x0201;
        const int leftUp = 0x0202;
        const int leftDoubleClick = 0x0203;
        if (message.Msg is leftDown or leftDoubleClick)
        {
            var coordinates = unchecked((long)message.LParam);
            var point = new Point(unchecked((short)(coordinates & 0xffff)),
                unchecked((short)((coordinates >> 16) & 0xffff)));
            if (IndexFromPoint(point) == NoMatches)
            {
                _ignoreMouseUp = true;
                return;
            }
            _ignoreMouseUp = false;
        }
        else if (message.Msg == leftUp && _ignoreMouseUp)
        {
            _ignoreMouseUp = false;
            return;
        }
        base.WndProc(ref message);
    }
}
