using System.Drawing.Drawing2D;

namespace NT.KeepstoneBackup.WinForms.Infrastructure;

/// <summary>Paint the field surround on the grid, leaving editing, IME and keyboard behavior native.</summary>
internal sealed class InputGrid : TableLayoutPanel
{
    private static readonly Font FieldFont = new("Segoe UI", 10);

    internal InputGrid()
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
    }

    private static bool IsField(Control c) => c is TextBox or NumericUpDown or ComboBox or DateTimePicker;

    protected override void OnControlAdded(ControlEventArgs e)
    {
        base.OnControlAdded(e);
        if (e.Control is not { } field || !IsField(field)) return;
        field.Font = FieldFont;
        field.ForeColor = ManagerStyle.Ink;
        field.BackColor = SystemColors.Window;
        switch (field)
        {
            case TextBox box:
                box.BorderStyle = BorderStyle.None;
                break;
            case NumericUpDown number:
                number.BorderStyle = BorderStyle.None;
                number.TextAlign = HorizontalAlignment.Center;
                break;
            case ComboBox combo:
                combo.FlatStyle = FlatStyle.Flat;
                combo.IntegralHeight = true;
                break;
        }
        field.Enter += Repaint;
        field.Leave += Repaint;
        field.EnabledChanged += Repaint;
        field.VisibleChanged += Repaint;
        field.SizeChanged += Repaint;
    }

    protected override void OnControlRemoved(ControlEventArgs e)
    {
        if (e.Control is { } field && IsField(field))
        {
            field.Enter -= Repaint;
            field.Leave -= Repaint;
            field.EnabledChanged -= Repaint;
            field.VisibleChanged -= Repaint;
            field.SizeChanged -= Repaint;
        }
        base.OnControlRemoved(e);
    }

    private void Repaint(object? sender, EventArgs e) => Invalidate();

    private Rectangle Frame(Control field) => Rectangle.Inflate(field.Bounds, LogicalToDeviceUnits(9),
        LogicalToDeviceUnits(field is ComboBox or DateTimePicker ? 5 : field is NumericUpDown ? 6 : 8));

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        foreach (Control field in Controls)
            if (IsField(field) && field.CanFocus && Frame(field).Contains(e.Location))
            {
                field.Focus();
                break;
            }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        foreach (Control field in Controls)
        {
            if (!IsField(field) || !field.Visible) continue;
            var bounds = Frame(field);
            if (!bounds.IntersectsWith(e.ClipRectangle)) continue;
            var active = field.ContainsFocus;
            var border = active ? ManagerStyle.Accent : ManagerStyle.Dark ? Color.SlateGray : Color.FromArgb(183,198,217);
            using var pen = new Pen(border, LogicalToDeviceUnits(active ? 2 : 1));
            using var surface = new SolidBrush(field.Enabled ? SystemColors.Window : SystemColors.Control);
            using var path = new GraphicsPath();
            int diameter = LogicalToDeviceUnits(13);
            path.AddRoundedRectangle(bounds, new Size(diameter, diameter));
            g.FillPath(surface,path);
            g.DrawPath(pen,path);
        }
    }

    internal static Padding FieldMargin(Control c) =>
        c is TextBox ? new Padding(13,13,13,13) : new Padding(13,10,13,10);

    internal static Control Filter(ComboBox combo)
    {
        var host = new InputGrid { Width = combo.Width, Height = 43, Margin = Padding.Empty, ColumnCount = 1 };
        host.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        combo.Dock = DockStyle.Top;
        combo.Margin = new Padding(12, 8, 12, 8);
        host.Controls.Add(combo, 0, 0);
        return host;
    }

    internal static Control Search(TextBox box, int width)
    {
        var host = new InputGrid { Width = width, Height = 40, Margin = Padding.Empty, ColumnCount = 1, RowCount = 1 };
        host.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        box.Dock = DockStyle.Top;
        box.Margin = new Padding(12,10,12,10);
        host.Controls.Add(box,0,0);
        return host;
    }
}
