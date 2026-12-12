namespace PainelAtalhos;

internal sealed class NoteScrollBar : Control
{
    readonly Func<(int Offset, int Page, int Total)> read;
    readonly Action<int> scroll;
    int dragOffset;
    bool hover;

    internal NoteScrollBar(Func<(int Offset, int Page, int Total)> read, Action<int> scroll)
    {
        this.read = read;
        this.scroll = scroll;
        DoubleBuffered = true;
    }

    Rectangle Thumb()
    {
        var (offset, page, total) = read();
        if (page <= 0 || total <= page || Height <= 0) return Rectangle.Empty;
        int height = Math.Clamp((int)((long)Height * page / total), Math.Min(Height, LogicalToDeviceUnits(22)), Height);
        int y = (int)((long)(Height - height) * Math.Clamp(offset, 0, total - page) / (total - page));
        return new Rectangle(LogicalToDeviceUnits(2), y, Width - LogicalToDeviceUnits(4), height);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(BackColor);
        var thumb = Thumb();
        var color = Capture || hover ? Theme.Accent : Theme.Muted;
        if (!thumb.IsEmpty) Theme.Rounded(e.Graphics, thumb, thumb.Width / 2, color, color);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        var thumb = Thumb();
        if (e.Button != MouseButtons.Left || thumb.IsEmpty) return;
        dragOffset = thumb.Contains(e.Location) ? e.Y - thumb.Y : thumb.Height / 2;
        Capture = true;
        DragTo(e.Y);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (Capture) DragTo(e.Y);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        Capture = false;
        Invalidate();
    }

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hover = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = false; Invalidate(); }

    void DragTo(int y)
    {
        var (_, page, total) = read();
        int travel = Height - Thumb().Height;
        if (travel > 0 && total > page)
            scroll((int)Math.Round((total - page) * Math.Clamp((y - dragOffset) / (double)travel, 0, 1)));
        Invalidate();
    }
}
