using System.Diagnostics;
using System.Drawing;
using System.Numerics;
using System.Runtime.InteropServices;

namespace Poe2Overlay.Core.Interaction;

public enum MouseClick { None, Left, Right }

/// <summary>One movement of the pointer, with or without a click at its end.</summary>
public sealed class MouseJob
{
    private volatile string? _stopped;
    private volatile bool _finished;

    public bool Finished => _finished;
    /// <summary>True when the pointer arrived and any click was made.</summary>
    public bool Succeeded => _finished && _stopped is null;
    /// <summary>Why it was refused or stopped, or null.</summary>
    public string? Reason => _stopped;

    internal void Stop(string reason) => _stopped ??= reason;
    internal void Finish() => _finished = true;
}

public sealed partial class InputControl
{
    private const long UserMouseQuietMs = 300; // how long your mouse must rest before a plugin may take it
    private const int UserMouseSlack = 4;      // pixels of your own movement that are ignored, such as a bumped desk
    private const long ClickWaitMs = 1500;     // how long a click waits for room in the limit
    private const int StepMs = 8;

    private MouseJob? _mouseJob; // the one plugin movement running
    private long _userMouseAt = -UserMouseQuietMs;
    private int _userMoved;      // used on the hook thread only
    private MouseJob? _movedDuring;

    /// <summary>True while a plugin is using the mouse.</summary>
    public bool MouseBusy => Volatile.Read(ref _mouseJob) is not null;

    /// <summary>
    /// Moves the pointer to a place in the game window, as a hand would, and clicks there if asked. Only one movement
    /// runs at a time. Moving is not counted by the limit; the click is. It stops as soon as you move or click the mouse.
    /// </summary>
    /// <param name="target">The thing to point at, such as an item slot, in game window pixels.</param>
    /// <param name="stillValid">
    /// Asked just before the click, from another thread. Return false when the target is gone or changed.
    /// </param>
    /// <returns>The movement. One that was refused is already finished and says why.</returns>
    public MouseJob StartMouse(RectangleF target, MouseClick click = MouseClick.None, Func<bool>? stillValid = null)
    {
        var job = new MouseJob();
        var refusal = Refusal(click);
        if (refusal is null && !TryAim(target, out _)) refusal = "the target is outside the game window";
        if (refusal is null && Interlocked.CompareExchange(ref _mouseJob, job, null) is not null)
            refusal = "another movement is running";
        if (refusal is not null)
        {
            job.Stop(refusal);
            job.Finish();
            return job;
        }

        new Thread(() => RunMouse(job, target, click, stillValid)) { IsBackground = true, Name = "Mouse movement" }.Start();
        return job;
    }

    private string? Refusal(MouseClick click)
    {
        if (!Active) return "input is not being counted (Input Limiter)";
        if (!GameInFront()) return "the game is not in front";
        if (Environment.TickCount64 - Interlocked.Read(ref _userMouseAt) < UserMouseQuietMs) return "you are using the mouse";
        if (Down(1) || Down(2) || Down(4) || Down(5) || Down(6)) return "a mouse button is held";
        // Shift, Ctrl and Alt change what a click does.
        if (click != MouseClick.None && (Down(0x10) || Down(0x11) || Down(0x12))) return "Shift, Ctrl or Alt is held";
        return null;
    }

    private static bool Down(int key) => (GetAsyncKeyState(key) & 0x8000) != 0;

    // A screen point near the middle of the target, not the same one each time.
    private bool TryAim(RectangleF target, out Vector2 point)
    {
        point = default;
        var window = GetForegroundWindow();
        var origin = new POINT();
        if (!GameInFront() || !GetClientRect(window, out var client) || !ClientToScreen(window, ref origin)) return false;
        var x = target.X + target.Width * (0.3f + 0.4f * Random.Shared.NextSingle());
        var y = target.Y + target.Height * (0.3f + 0.4f * Random.Shared.NextSingle());
        if (!(x >= 0 && y >= 0 && x < client.Right && y < client.Bottom)) return false;
        point = new Vector2(origin.X + x, origin.Y + y);
        return true;
    }

    private void RunMouse(MouseJob job, RectangleF target, MouseClick click, Func<bool>? stillValid)
    {
        timeBeginPeriod(1); // without this, short sleeps last about 16 ms and the movement is jerky
        try
        {
            if (!TryAim(target, out var to) || !GetCursorPos(out var from))
            {
                job.Stop("the game window could not be read");
                return;
            }

            var path = new MousePath(new Vector2(from.X, from.Y), to, Random.Shared);
            var clock = Stopwatch.StartNew();
            while (true)
            {
                if (!MayContinue(job)) return;
                var share = Math.Min(1f, (float)clock.Elapsed.TotalMilliseconds / path.DurationMs);
                if (!MoveTo(path.At(share)))
                {
                    job.Stop("Windows refused the movement");
                    return;
                }
                if (share >= 1f) break;
                Thread.Sleep(StepMs);
            }

            if (click != MouseClick.None) Click(job, click, stillValid);
        }
        catch (Exception ex)
        {
            job.Stop(ex.Message); // an error in stillValid must not end the program
        }
        finally
        {
            timeEndPeriod(1);
            job.Finish();
            Interlocked.CompareExchange(ref _mouseJob, null, job);
        }
    }

    private bool MayContinue(MouseJob job)
    {
        if (!Active) job.Stop("input is no longer being counted");
        else if (!GameInFront()) job.Stop("the game is not in front");
        return job.Reason is null;
    }

    private void Click(MouseJob job, MouseClick click, Func<bool>? stillValid)
    {
        Thread.Sleep(Random.Shared.Next(30, 80)); // the pointer rests before the button goes down
        var deadline = Environment.TickCount64 + ClickWaitMs;
        while (true)
        {
            if (!MayContinue(job)) return;
            if (Down(0x10) || Down(0x11) || Down(0x12)) { job.Stop("Shift, Ctrl or Alt is held"); return; }
            if (stillValid is not null && !stillValid()) { job.Stop("the target changed"); return; }
            if (Limiter.TryPluginAction(Environment.TickCount64)) break;
            if (Environment.TickCount64 > deadline) { job.Stop("the input limit is used up"); return; }
            Thread.Sleep(25);
        }

        var (down, up) = click == MouseClick.Right ? (0x0008u, 0x0010u) : (0x0002u, 0x0004u);
        if (!SendMouse(down)) { job.Stop("Windows refused the click"); return; }
        Thread.Sleep(Random.Shared.Next(40, 90));
        SendMouse(up); // always released once pressed
    }

    // Absolute movement over all monitors. Sent as input, so the hook can tell it from your own movement.
    private static bool MoveTo(Vector2 screen)
    {
        int left = GetSystemMetrics(76), top = GetSystemMetrics(77);
        int width = GetSystemMetrics(78), height = GetSystemMetrics(79);
        if (width <= 0 || height <= 0) return false;
        var x = (int)Math.Ceiling((MathF.Round(screen.X) - left) * 65536.0 / width);
        var y = (int)Math.Ceiling((MathF.Round(screen.Y) - top) * 65536.0 / height);
        return SendMouse(0x0001u | 0x4000u | 0x8000u, x, y); // move, whole desktop, absolute
    }

    private static bool SendMouse(uint flags, int x = 0, int y = 0) =>
        SendInput(1, new[] { new INPUT { Data = new InputData { Mouse = new MOUSEINPUT { X = x, Y = y, Flags = flags, Extra = OwnEvent } } } },
            Marshal.SizeOf<INPUT>()) == 1;

    // Called by the mouse hook for your own movement, before the pointer has moved.
    private void UserMoved(int x, int y)
    {
        Interlocked.Exchange(ref _userMouseAt, Environment.TickCount64);
        if (Volatile.Read(ref _mouseJob) is not { } job || !GetCursorPos(out var at)) return;
        if (!ReferenceEquals(job, _movedDuring)) (_movedDuring, _userMoved) = (job, 0);
        _userMoved += Math.Abs(x - at.X) + Math.Abs(y - at.Y);
        if (_userMoved > UserMouseSlack) job.Stop("you moved the mouse");
    }

    private void UserClicked()
    {
        Interlocked.Exchange(ref _userMouseAt, Environment.TickCount64);
        Volatile.Read(ref _mouseJob)?.Stop("you used a mouse button or the wheel");
    }

    [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll")] private static extern bool GetCursorPos(out POINT point);
    [DllImport("user32.dll")] private static extern bool GetClientRect(nint window, out RECT rect);
    [DllImport("user32.dll")] private static extern bool ClientToScreen(nint window, ref POINT point);
    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);
    [DllImport("winmm.dll")] private static extern uint timeBeginPeriod(uint ms);
    [DllImport("winmm.dll")] private static extern uint timeEndPeriod(uint ms);
}
