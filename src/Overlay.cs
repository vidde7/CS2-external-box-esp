namespace CS2ExternalBoxEsp;

internal sealed class Overlay : Form
{
    private readonly Game game;
    private readonly EventWaitHandle stopRequested = new(false, EventResetMode.AutoReset, @"Local\CS2ExternalBoxEsp.Stop");
    private System.Threading.Timer? timer;
    private int interval = 8, queuedTick, stopping;
    private bool timerResolution;
    private long nextBackgroundPoll, nextTopmostRefresh;
    private List<Rectangle> boxes = new(64), oldBoxes = new(64);

    public Overlay(Game game)
    {
        this.game = game;
        Text = "CS2 External Box ESP";
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        BackColor = Color.FromArgb(1, 1, 1);
        TransparencyKey = BackColor;
        DoubleBuffered = true;
        Bounds = Screen.PrimaryScreen?.Bounds ?? new Rectangle(0, 0, 1280, 720);
    }

    protected override bool ShowWithoutActivation => true;
    protected override CreateParams CreateParams
    {
        get
        {
            var p = base.CreateParams;
            p.ExStyle |= Native.WsExLayered | Native.WsExTransparent | Native.WsExNoActivate | Native.WsExToolWindow;
            return p;
        }
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        timer = new System.Threading.Timer(QueueRefresh, null, 0, interval);
    }

    private void QueueRefresh(object? state)
    {
        // Keep at most one UI callback pending so slow painting cannot accumulate stale frames.
        if (Volatile.Read(ref stopping) != 0 || Interlocked.CompareExchange(ref queuedTick, 1, 0) != 0) return;
        try
        {
            BeginInvoke((Action)(() =>
            {
                try { if (Volatile.Read(ref stopping) == 0) RefreshFrame(); }
                finally { Volatile.Write(ref queuedTick, 0); }
            }));
        }
        catch (InvalidOperationException) when (Volatile.Read(ref stopping) != 0)
        {
            Volatile.Write(ref queuedTick, 0);
        }
    }

    private void RefreshFrame()
    {
        if (stopRequested.WaitOne(0)) { Close(); return; }
        long now = Environment.TickCount64;
        nint window = game.Window;
        if (window == 0 || Native.GetForegroundWindow() == window || now >= nextBackgroundPoll)
        {
            game.Update();
            nextBackgroundPoll = now + 1000;
        }
        window = game.Window;
        bool active = window != 0 && !Native.IsIconic(window) && Native.GetForegroundWindow() == window;
        if (active && Native.GetClientRect(window, out var rect))
        {
            var origin = new Point();
            if (Native.ClientToScreen(window, ref origin) && rect.Right > 0 && rect.Bottom > 0)
            {
                var bounds = new Rectangle(origin.X, origin.Y, rect.Right, rect.Bottom);
                if (Bounds != bounds) Bounds = bounds;
            }
        }
        if (active && !timerResolution) timerResolution = Native.timeBeginPeriod(1) == 0;
        if (!active && timerResolution) { Native.timeEndPeriod(1); timerResolution = false; }
        int desiredInterval = active ? 8 : 250;
        if (interval != desiredInterval)
        {
            interval = desiredInterval;
            timer?.Change(interval, interval);
        }
        if (Visible != active) Visible = active;
        if (active && now >= nextTopmostRefresh)
        {
            // Foreground games can reorder topmost windows; restore our position without taking focus.
            if (!Native.SetWindowPos(Handle, new nint(-1), 0, 0, 0, 0, Native.SwpNoMove | Native.SwpNoSize | Native.SwpNoActivate))
                System.Diagnostics.Debug.WriteLine($"SetWindowPos failed: {System.Runtime.InteropServices.Marshal.GetLastWin32Error()}");
            nextTopmostRefresh = now + 1000;
        }
        (oldBoxes, boxes) = (boxes, oldBoxes);
        boxes.Clear();
        if (active)
            foreach (var player in game.Players)
                if (Projection.Box(game.Matrix, player, ClientSize, out var box)) boxes.Add(box);
        // Clear the old locations as well as drawing the new ones, avoiding trails and full-screen repaints.
        foreach (var box in oldBoxes) Invalidate(Rectangle.Inflate(box, 2, 2));
        foreach (var box in boxes) Invalidate(Rectangle.Inflate(box, 2, 2));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        foreach (var box in boxes) e.Graphics.DrawRectangle(Pens.White, box);
    }

    private void StopRefresh()
    {
        Volatile.Write(ref stopping, 1);
        var old = Interlocked.Exchange(ref timer, null);
        if (old is null) return;
        using var stopped = new ManualResetEvent(false);
        if (old.Dispose(stopped)) stopped.WaitOne();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        StopRefresh();
        base.OnFormClosing(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            StopRefresh();
            if (timerResolution) { Native.timeEndPeriod(1); timerResolution = false; }
            stopRequested.Dispose();
            game.Dispose();
        }
        base.Dispose(disposing);
    }
}
