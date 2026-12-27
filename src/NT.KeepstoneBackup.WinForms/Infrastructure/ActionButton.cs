using System.Drawing.Drawing2D;
using static NT.KeepstoneBackup.WinForms.Infrastructure.ManagerStyle;

namespace NT.KeepstoneBackup.WinForms.Infrastructure;

internal sealed class ActionButton : Button
{
    [System.ComponentModel.DefaultValue(false)]
    internal bool Emphasized { get; set; }
    [System.ComponentModel.DefaultValue(false)]
    internal bool Destructive { get; set; }
    private bool _hover, _pressed;

    internal ActionButton()
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
        Cursor = Cursors.Hand;
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        BackColor = SystemColors.Window;
        ForeColor = Ink;
    }

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = false; Invalidate(); }
    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); _pressed = e.Button == MouseButtons.Left; Invalidate(); }
    protected override void OnMouseCaptureChanged(EventArgs e) { _pressed = false; base.OnMouseCaptureChanged(e); Invalidate(); }
    protected override void OnMouseUp(MouseEventArgs e) { _pressed = false; base.OnMouseUp(e); Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (SystemInformation.HighContrast) { base.OnPaint(e); return; }
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? SystemColors.Control);
        if (Width < 6 || Height < 6) return;
        bool primary = Emphasized || BackColor == Primary || DialogResult == DialogResult.OK;
        bool selected = BackColor == Tint;
        bool danger = Destructive && Enabled;
        var bg = !Enabled ? Canvas : primary ? Primary : selected ? Tint : BackColor;
        var fg = !Enabled ? SystemColors.GrayText : primary ? Color.White : danger ?
            (Dark ? Color.LightSalmon : Color.FromArgb(179, 38, 55)) : ForeColor;
        if (_hover && Enabled)
            bg = primary ? Color.FromArgb(18, 68, 149) : danger ? (Dark ? Color.Maroon : Color.MistyRose) : Tint;
        if (_pressed && _hover && Enabled) bg = primary ? Color.FromArgb(14, 49, 111) : ControlPaint.Dark(bg, .08f);
        var edge = primary ? bg : danger ? fg : selected || (_hover && Enabled) ? Accent :
            Dark ? Color.FromArgb(64, 79, 98) : Color.FromArgb(204, 215, 230);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        int U(int n) => LogicalToDeviceUnits(n);
        using var shape = new GraphicsPath();
        int diameter = Math.Min(U(14), Math.Min(Width, Height) - 4);
        shape.AddRoundedRectangle(new Rectangle(1, 1, Width - 3, Height - 3), new Size(diameter, diameter));
        using var fill = new SolidBrush(bg);
        using var pen = new Pen(edge);
        g.FillPath(fill, shape);
        g.DrawPath(pen, shape);
        bool rtl = RightToLeft == RightToLeft.Yes;
        bool center = TextAlign == ContentAlignment.MiddleCenter;
        var area = new Rectangle(Padding.Left + U(4), 1, Width - Padding.Horizontal - U(8), Height - 2);
        if (Image is { } icon)
        {
            int dx = icon.Width + U(7);
            g.DrawImage(icon, rtl ? area.Right - icon.Width : area.Left, (Height - icon.Height) / 2, icon.Width, icon.Height);
            if (!rtl) area.X += dx;
            area.Width -= dx;
        }
        var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis |
            (UseMnemonic ? TextFormatFlags.HidePrefix : TextFormatFlags.NoPrefix) |
            (rtl ? TextFormatFlags.RightToLeft : 0) |
            (center ? TextFormatFlags.HorizontalCenter : rtl ? TextFormatFlags.Right : TextFormatFlags.Left);
        TextRenderer.DrawText(g, Text, Font, area, fg, flags);
        if (Focused && ShowFocusCues)
            ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(ClientRectangle, -4, -4), fg, bg);
    }
}

internal sealed class ManagerToolbarRenderer : ToolStripSystemRenderer
{
    protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e) { }

    private static void DrawAction(ToolStripItemRenderEventArgs e, bool primary = false)
    {
        var item = e.Item;
        if (!primary && !(item.Enabled && (item.Selected || item.Pressed))) return;
        var rect = new Rectangle(1, 2, item.Width - 3, item.Height - 4);
        if (rect.Width < 4 || rect.Height < 4) return;
        using var shape = new GraphicsPath();
        shape.AddRoundedRectangle(rect, new Size(13, 13));
        using var fill = new SolidBrush(primary ? item.Selected ? Color.FromArgb(18, 68, 149) : Primary : Tint);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        e.Graphics.FillPath(fill, shape);
    }

    protected override void OnRenderButtonBackground(ToolStripItemRenderEventArgs e) => DrawAction(e);
    protected override void OnRenderDropDownButtonBackground(ToolStripItemRenderEventArgs e)
    {
        DrawAction(e);
    }
    protected override void OnRenderSplitButtonBackground(ToolStripItemRenderEventArgs e)
    {
        DrawAction(e, true);
        Arrow(e, Color.White);
    }
    private static void Arrow(ToolStripItemRenderEventArgs e, Color color)
    {
        int x = e.Item.RightToLeft == RightToLeft.Yes ? 8 : e.Item.Width - 9;
        int y = e.Item.Height / 2;
        using var pen = new Pen(color, 1.5f);
        e.Graphics.DrawLines(pen, new Point[] { new(x - 3, y - 1), new(x, y + 2), new(x + 3, y - 1) });
    }
}
