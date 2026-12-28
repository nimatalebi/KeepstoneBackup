using System.Drawing.Drawing2D;
using NT.KeepstoneBackup.Core.Models;
using NT.KeepstoneBackup.Core.Monitoring;
using static NT.KeepstoneBackup.WinForms.Infrastructure.ManagerStyle;

namespace NT.KeepstoneBackup.WinForms.Infrastructure;

internal sealed class ToggleSwitch : CheckBox
{
    public ToggleSwitch()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        UseVisualStyleBackColor = false;
        SetStyle(ControlStyles.Opaque, true);
        Cursor = Cursors.Hand;
    }

    public override Size GetPreferredSize(Size proposedSize)
    {
        var size = base.GetPreferredSize(proposedSize);
        return new Size(size.Width + LogicalToDeviceUnits(30), Math.Max(size.Height, LogicalToDeviceUnits(26) + Padding.Vertical));
    }

    protected override void OnCheckedChanged(EventArgs e)
    {
        base.OnCheckedChanged(e);
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        int U(int n) => LogicalToDeviceUnits(n);
        var g = e.Graphics;
        // A custom-painted CheckBox cannot rely on the themed background in a buffered grid.
        Control? surface = this;
        while (surface is not null && surface.BackColor.A != 255) surface = surface.Parent;
        g.Clear(surface?.BackColor ?? SystemColors.Window);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        bool rtl = RightToLeft == RightToLeft.Yes;
        var track = new Rectangle(rtl ? Width - Padding.Right - U(38) : Padding.Left + U(2),
            Padding.Top + (Height - Padding.Vertical - U(20))/2, U(36), U(20));
        using var fill = new SolidBrush(!Enabled ? SystemColors.ControlDark : Checked ? Primary : Color.FromArgb(125,140,159));
        using var pill = new GraphicsPath();
        pill.AddRoundedRectangle(track, new Size(U(20), U(20)));
        g.FillPath(fill, pill);
        g.FillEllipse(Brushes.White, track.X + U(Checked ^ rtl ? 19 : 3), track.Y + U(3), U(14), U(14));
        var text = new Rectangle(rtl ? Padding.Left : track.Right + U(7), Padding.Top,
            Math.Max(0, Width - Padding.Horizontal - U(45)), Height - Padding.Vertical);
        TextRenderer.DrawText(g, Text, Font, text, Enabled ? ForeColor : SystemColors.GrayText, TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak |
            (rtl ? TextFormatFlags.RightToLeft | TextFormatFlags.Right : TextFormatFlags.Left));
        if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g, ClientRectangle);
    }
}

internal sealed class NavigationTabs : TabControl
{
    private readonly bool _primary;
    private readonly Font _heading = new("Segoe UI", 10, FontStyle.Bold);
    protected override void Dispose(bool disposing)
    {
        if (disposing) _heading.Dispose();
        base.Dispose(disposing);
    }
    public NavigationTabs(bool primary)
    {
        _primary = primary;
        SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Padding = new Point(primary ? 21 : 18, primary ? 13 : 10);


    }

    protected override void OnSelectedIndexChanged(EventArgs e)
    {
        base.OnSelectedIndexChanged(e);
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var navy = Color.FromArgb(21,40,67);
        g.Clear(Canvas);
        using var band = new SolidBrush(_primary ? navy : Canvas);
        g.FillRectangle(band,0,0,Width,DisplayRectangle.Top);
        for (int i = 0; i < TabCount; i++)
        {
            var rect = GetTabRect(i);
            rect.Inflate(-2,-4);
            var active = i == SelectedIndex;
            if (active)
            {
                using var path = new GraphicsPath();
                int radius = LogicalToDeviceUnits(7);
                path.AddRoundedRectangle(rect, new Size(radius, radius));
                using var fill = new SolidBrush(_primary ? Color.White : Primary);
                g.FillPath(fill, path);
                if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(rect,-4,-4));
            }
            var color = _primary ? active ? navy : Color.FromArgb(212,226,245) : active ? Color.White : Ink;
            TextRenderer.DrawText(g, TabPages[i].Text, _heading, rect, color, TextFormatFlags.HorizontalCenter |
                TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
        }
    }
}

internal sealed class DataGridList : ListView
{
    private readonly int _status;
    private readonly Font _strong = new("Segoe UI", 9, FontStyle.Bold);
    private readonly ImageList _height;
    private int _hot = -1;
    public DataGridList(int status = -1)
    {
        _status = status;
        OwnerDraw = true;
        DoubleBuffered = true;
        BorderStyle = BorderStyle.None;
        _height = new ImageList { ImageSize = new Size(1, LogicalToDeviceUnits(status >= 0 ? 44 : 37)) };
        SmallImageList = _height;
        Font = new Font("Segoe UI", 9.5f);
        DrawColumnHeader += (_, e) =>
        {
            using var brush = new SolidBrush(Dark ? Color.FromArgb(43,55,72) : Color.FromArgb(230,237,247));
            e.Graphics.FillRectangle(brush, e.Bounds);
            Write(e.Graphics, e.Header?.Text ?? "", _strong, e.Bounds, Ink);
        };
        DrawSubItem += PaintCell;
        ColumnWidthChanged += (_, _) => Invalidate();
    }

    private void Write(Graphics g, string value, Font font, Rectangle rect, Color color)
    {
        rect.Inflate(-LogicalToDeviceUnits(9),0);
        if (rect.Width < 1) return;
        TextRenderer.DrawText(g, value, font, rect, color, TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine |
            TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis |
            (Localizer.IsPersian ? TextFormatFlags.RightToLeft | TextFormatFlags.Left : TextFormatFlags.Left));
    }

    private void PaintCell(object? sender, DrawListViewSubItemEventArgs e)
    {
        if (e.Item == null || e.SubItem == null) return;
        var rect = e.Bounds;
        if (e.ColumnIndex == 0) rect.Width = Columns[0].Width;
        var g = e.Graphics;
        bool group = e.Item.Tag is Guid;
        var bg = e.Item.Selected ? Primary : group ? Tint : e.ItemIndex == _hot ? Canvas : SystemColors.Window;
        using var brush = new SolidBrush(bg);
        g.FillRectangle(brush, rect);
        using var divider = new Pen(Dark ? Color.FromArgb(56,69,87) : Color.FromArgb(231,237,245));
        g.DrawLine(divider, rect.Left, rect.Bottom-1, rect.Right, rect.Bottom-1);
        var color = e.Item.Selected ? Color.White : group ? Accent : Ink;
        var font = e.ColumnIndex == 0 || group ? _strong : Font;
        if (e.ColumnIndex == 0 && e.Item.Tag is BackupJob { Group: not null })
            rect.Inflate(-LogicalToDeviceUnits(9),0);
        if (!group && e.ColumnIndex == _status && rect.Width > 40)
        {
            var state = e.Item.ImageKey;
            color = state switch
            {
                nameof(JobState.Ok) => Color.FromArgb(4,110,78),
                nameof(JobState.Failed) => Color.FromArgb(177,37,56),
                nameof(JobState.Running) => Primary,
                nameof(JobState.Warning) or nameof(JobState.Paused) => Color.FromArgb(141,83,4),
                _ => Color.FromArgb(55,73,97)
            };
            var tint = state switch
            {
                nameof(JobState.Ok) => Color.FromArgb(214,247,233),
                nameof(JobState.Failed) => Color.FromArgb(255,227,231),
                nameof(JobState.Running) => Color.FromArgb(221,235,255),
                nameof(JobState.Warning) or nameof(JobState.Paused) => Color.FromArgb(255,240,201),
                _ => Color.FromArgb(232,238,245)
            };
            int width = Math.Min(rect.Width - 12, TextRenderer.MeasureText(e.SubItem.Text, _strong).Width + LogicalToDeviceUnits(20));
            int h = Math.Min(rect.Height-4,LogicalToDeviceUnits(25));
            if (width < 2 || h < 2) return;
            rect = new Rectangle(rect.Left+6, rect.Y+(rect.Height-h)/2,width,h);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using var path = new GraphicsPath();
            path.AddRoundedRectangle(rect,new Size(h,h));
            using var fill = new SolidBrush(tint);
            g.FillPath(fill,path);
            font = _strong;
        }
        Write(g, e.SubItem.Text, font, rect, color);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        SetHot(GetItemAt(e.X,e.Y)?.Index ?? -1);
    }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); SetHot(-1); }
    private void SetHot(int index)
    {
        if (_hot == index) return;
        if (_hot >= 0 && _hot < Items.Count) Invalidate(Items[_hot].Bounds);
        _hot = index;
        if (_hot >= 0) Invalidate(Items[_hot].Bounds);
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing) { _strong.Dispose(); _height.Dispose(); }
        base.Dispose(disposing);
    }
}
