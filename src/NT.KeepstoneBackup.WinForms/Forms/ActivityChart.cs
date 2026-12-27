using System.Drawing.Drawing2D;
using NT.KeepstoneBackup.Core.Monitoring;
using NT.KeepstoneBackup.WinForms.Infrastructure;

namespace NT.KeepstoneBackup.WinForms.Forms;

internal sealed class ActivityChart : Control
{
    private JobActivity[] _week = [];
    private readonly ToolTip _tip = new();
    private readonly Rectangle[] _bars = new Rectangle[7];
    private int _hover = -1;

    protected override void Dispose(bool disposing)
    {
        if (disposing) _tip.Dispose();
        base.Dispose(disposing);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        int index = Array.FindIndex(_bars, r => r.Contains(e.Location));
        if (index == _hover || _week.Length == 0) return;
        _hover = index;
        if (index < 0) { _tip.SetToolTip(this, null); return; }
        var day = _week[index];
        _tip.SetToolTip(this, day.Date.ToShortDateString() + Environment.NewLine +
            string.Join(Environment.NewLine, Enum.GetValues<DailyState>().Where(s => s != DailyState.Idle)
                .Select(s => $"{LabelFor(s)}  {day.Count(s)}")));
    }

    private string _summary = "";
    private static bool Fa => Localizer.IsPersian;
    internal static readonly Color[] Colors = [Color.FromArgb(13,157,120), Color.FromArgb(222,66,79),
        Color.FromArgb(222,145,24), Color.FromArgb(52,119,226), Color.FromArgb(139,152,172)];
    internal static string LabelFor(DailyState state) => (Fa
        ? new[] { "موفق", "ناموفق", "ناقص یا لغوشده", "در حال اجرا", "اجرا نشده" }
        : new[] { "Successful", "Failed", "Partial / cancelled", "Running", "Not run" })[(int)state];

    public ActivityChart()
    {
        DoubleBuffered = true;
        Dock = DockStyle.Top;
        Height = 296;
        RightToLeft = RightToLeft.No;
    }

    public void UpdateData(JobActivity[] week, string summary)
    {
        _week = week;
        _summary = summary;
        AccessibleName = summary + " " + string.Join(", ", Enum.GetValues<DailyState>().Select(s => LabelFor(s) + " " + week[^1].Count(s)));
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (_week.Length == 0) return;
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        int U(int n) => LogicalToDeviceUnits(n);
        int width = ClientSize.Width;
        bool dark = SystemColors.Window.GetBrightness() < .5f;
        Color surface = dark ? Color.FromArgb(35,42,55) : Color.White;
        Color ink = dark ? Color.WhiteSmoke : Color.FromArgb(25,41,68);
        Color muted = dark ? Color.LightSteelBlue : Color.FromArgb(79,98,124);
        Color grid = dark ? Color.FromArgb(57,69,87) : Color.FromArgb(228,234,242);
        g.Clear(dark ? Color.FromArgb(24,30,40) : Color.FromArgb(242,246,251));
        using var regular = new Font("Segoe UI", 9);
        using var bold = new Font("Segoe UI", 10, FontStyle.Bold);
        using var large = new Font("Segoe UI", 17, FontStyle.Bold);
        using var pen = new Pen(grid);
        void TextAt(string value, Font font, Color color, int x, int y, int w, int h, bool center = false)
        {
            TextRenderer.DrawText(g, value, font, new Rectangle(x,U(y),w,U(h)), color,
                TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis |
                TextFormatFlags.NoPrefix | (center ? TextFormatFlags.HorizontalCenter : Fa ? TextFormatFlags.Right | TextFormatFlags.RightToLeft : TextFormatFlags.Left));
        }
        void Card(int x, int y, int w, int h)
        {
            using var path = new GraphicsPath();
            path.AddRoundedRectangle(new Rectangle(x,U(y),w,U(h)), new Size(U(10),U(10)));
            using var fill = new SolidBrush(surface);
            g.FillPath(fill,path);
            g.DrawPath(pen,path);
        }
        var today = _week[^1];
        TextAt(Fa ? "وضعیت امروز" : "Today", large, ink, Fa ? width-U(190) : U(16), 4,U(174),36);
        TextAt(_summary, regular, muted, Fa ? U(18) : U(198), 6,width-U(216),34);
        int gap = U(10), tile = (width - 6*gap)/5;
        int left = width * 34 / 100;
        int ringX = Fa ? width-left : gap;
        int plotX = Fa ? gap : left+gap;
        int plotW = width-left-2*gap;
        Card(ringX,132,left-gap,154);
        Card(plotX,132,plotW,154);
        float angle = -90;
        var ring = new Rectangle(ringX+(left-gap-U(94))/2,U(175),U(94),U(94));
        TextAt(Fa ? "وضعیت همهٔ جاب‌ها" : "All jobs today",bold,ink,ringX,139,left-gap,23,true);
        using (var track = new Pen(grid,U(12))) g.DrawEllipse(track,ring);
        foreach (var state in Enum.GetValues<DailyState>())
        {
            int i = (int)state, x = gap+(Fa ? 4-i : i)*(tile+gap);
            int count = today.Count(state);
            Card(x,47,tile,75);
            using var brush = new SolidBrush(Colors[i]);
            g.FillEllipse(brush,Fa ? x+tile-U(22) : x+U(12),U(62),U(10),U(10));
            TextAt(LabelFor(state),regular,muted,x+U(Fa ? 8 : 26),54,tile-U(34),25);
            TextAt(count.ToString(),large,ink,x+U(10),76,tile-U(20),39);
            if (count == 0) continue;
            float sweep = 360f*count/today.Total;
            using var segment = new Pen(Colors[i],U(12));
            g.DrawArc(segment,ring,angle,sweep);
            angle += sweep;
        }
        TextAt(today.Total.ToString(),large,ink,ring.X,197,ring.Width,32,true);
        TextAt(Fa ? "جاب" : "jobs",regular,muted,ring.X,228,ring.Width,18,true);
        TextAt(Fa ? "آخرین وضعیت هر جاب در ۷ روز اخیر" : "Last status per job  /  7 days",bold,ink,plotX+U(14),139,plotW-U(28),23);
        int step = (plotW-U(24))/7;
        int peak = Math.Max(1,_week.Max(d => d.Latest.Count));
        for (int y=189; y<=253; y+=32) g.DrawLine(pen,plotX+U(12),U(y),plotX+plotW-U(12),U(y));
        for (int i=0;i<7;i++)
        {
            var day = _week[i];
            int x = plotX+U(12)+i*step, bottom = U(253), total = 0;
            _bars[i] = new Rectangle(x,U(166),step,U(114));
            foreach (var state in Enum.GetValues<DailyState>().Where(s => s != DailyState.Idle))
            {
                total += day.Count(state);
                int top = U(253)-U(64)*total/peak;
                using var brush = new SolidBrush(Colors[(int)state]);
                g.FillRectangle(brush,x+step/4,top,step/2,bottom-top);
                bottom = top;
            }
            TextAt(total.ToString(),regular,ink,x,232-64*total/peak,step,20,true);
            TextAt(i==6 ? (Fa ? "امروز" : "Today") : day.Date.ToString("MM/dd"),regular,muted,x,256,step,23,true);
        }
    }
}
