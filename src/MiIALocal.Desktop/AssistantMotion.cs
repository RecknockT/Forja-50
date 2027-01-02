using System.Windows.Controls;
using System.Windows.Threading;

namespace MiIALocal.Desktop;

internal sealed class AssistantMotion
{
    private readonly Image sprite;
    private CompanionDrawing pet = new FoxDrawing();
    private readonly DispatcherTimer timer = new(DispatcherPriority.Background);
    private AssistantPortrait? portrait;
    private long lastAction, lastTick, jumpAt = -1000, speakingUntil, frameAt;
    private bool thinking;
    private int frame;
    private double sleep, interest, tilt;
    internal bool Running => timer.IsEnabled;

    internal AssistantMotion(Image image)
    {
        sprite = image;
        timer.Tick += (_, _) => Tick();
        sprite.IsVisibleChanged += (_, _) => { if (sprite.IsVisible) Start(); else timer.Stop(); };
        sprite.MouseEnter += (_, _) => Wake();
        sprite.MouseMove += (_, _) => Wake();
        sprite.Source = pet.Image;
        pet.Pose(0,0,0,0,0,0,0);
    }

    internal void Set(AssistantPortrait? custom, CompanionKind kind = CompanionKind.Fox)
    {
        portrait = custom;
        frame = 0;
        if (custom == null)
        {
            pet = CompanionDrawing.Create(kind);
            pet.Pose(0,0,0,0,0,0,0);
        }
        sprite.Source = custom == null ? pet.Image : custom.Frames[0];
        Start();
    }

    private void Start()
    {
        timer.Stop();
        if (!sprite.IsVisible || portrait?.Frames.Length == 1) return;
        Wake();
        lastTick = Environment.TickCount64;
        if (portrait != null) frameAt = lastTick + portrait.Delays[frame];
        Tick();
        timer.Start();
    }

    internal void Wake() => lastAction = Environment.TickCount64;
    internal void Jump() { Wake(); jumpAt = lastAction; }
    internal void Think(bool active)
    {
        Wake();
        thinking = active;
        if (active) speakingUntil = 0;
    }
    internal void Speak(int length)
    {
        Wake();
        speakingUntil = lastAction + Math.Clamp(length * 32, 1100, 4800);
    }

    private void Tick()
    {
        var now = Environment.TickCount64;
        if (portrait != null)
        {
            if (now >= frameAt)
            {
                frame = (frame + 1) % portrait.Frames.Length;
                sprite.Source = portrait.Frames[frame];
                frameAt = now + portrait.Delays[frame];
            }
            timer.Interval = TimeSpan.FromMilliseconds(Math.Max(1, frameAt - now));
            return;
        }
        var elapsed = Math.Clamp(now - lastTick, 1, 150);
        lastTick = now;
        static double Move(double value, bool on, double step) => Math.Clamp(value + (on ? step : -step), 0, 1);
        sleep = Move(sleep, !thinking && now - lastAction > 60000, elapsed / 550d);
        interest = Move(interest, sprite.IsMouseOver && sleep == 0, elapsed / 180d);
        tilt = Move(tilt, thinking, elapsed / 240d);
        var jump = Math.Sin(Math.PI * Math.Clamp((now - jumpAt) / 390d, 0, 1));
        var blink = Math.Max(0, 1 - Math.Abs(now % 4100 - 2000) / 125d);
        var speaking = now < speakingUntil;
        pet.Pose(now / 1000d, sleep, interest, jump, tilt, speaking ? 1 : 0, blink);
        timer.Interval = TimeSpan.FromMilliseconds(sleep == 1 ? 250 : speaking || now - jumpAt < 400 ? 33 : 55);
    }
}
