using System;
using System.Collections.Generic;
using System.Drawing.Imaging;
using System.Runtime.CompilerServices;
using System.Threading;

namespace System.Drawing;

/// <summary>Advance the animation clock on a timer. Decoding the selected frame
/// is deferred to UpdateFrames on the caller's (typically the UI) thread.</summary>
public sealed class ImageAnimator
{
    private ImageAnimator() { }

    private sealed class Animation(Image image)
    {
        internal readonly Image Image = image;
        internal readonly int Count = image.GetFrameCount(FrameDimension.Time);
        internal int Frame = image.ActiveFrame;
        internal long Due = Environment.TickCount64 + image.DelayMilliseconds(image.ActiveFrame);
        internal bool Pending;
        internal EventHandler? Handlers;
    }

    private static readonly object s_gate = new();
    private static readonly ConditionalWeakTable<Image, Animation> s_animations = new();
    private static Timer? s_timer;

    public static bool CanAnimate(Image? image) =>
        image?.Frames is { Count: > 1 } frames && frames.Dimension.Equals(FrameDimension.Time);

    public static void Animate(Image? image, EventHandler? onFrameChangedHandler)
    {
        if (image == null || !CanAnimate(image)) return;
        lock (s_gate)
        {
            var animation = s_animations.GetValue(image, static value => new Animation(value));
            animation.Handlers -= onFrameChangedHandler;
            animation.Handlers += onFrameChangedHandler;
            Schedule();
        }
    }

    public static void StopAnimate(Image? image, EventHandler? onFrameChangedHandler)
    {
        if (image == null) return;
        lock (s_gate)
        {
            if (!s_animations.TryGetValue(image, out var animation)) return;
            animation.Handlers -= onFrameChangedHandler;
            if (animation.Handlers == null) s_animations.Remove(image);
            Schedule();
        }
    }

    internal static void Forget(Image image)
    {
        lock (s_gate)
            if (s_animations.Remove(image)) Schedule();
    }

    private static void Schedule()
    {
        long due = long.MaxValue;
        foreach (var pair in s_animations) due = Math.Min(due, pair.Value.Due);
        if (due == long.MaxValue)
        {
            s_timer?.Dispose();
            s_timer = null;
            return;
        }
        s_timer ??= new Timer(Tick);
        s_timer.Change((int)Math.Clamp(due - Environment.TickCount64, 1, int.MaxValue), Timeout.Infinite);
    }

    private static void Tick(object? state)
    {
        List<(Image, EventHandler)>? notifications = null;
        lock (s_gate)
        {
            long now = Environment.TickCount64;
            foreach (var pair in s_animations)
            {
                var animation = pair.Value;
                if (animation.Due > now) continue;
                animation.Frame = (animation.Frame + 1) % animation.Count;
                animation.Due = now + animation.Image.DelayMilliseconds(animation.Frame);
                animation.Pending = true;
                if (animation.Handlers is { } handlers)
                    (notifications ??= []).Add((animation.Image, handlers));
            }
        }
        // Never invoke client code under the registry lock. A handler can
        // update its own frame, unsubscribe, or dispose the image.
        try
        {
            if (notifications != null)
                foreach (var (image, handlers) in notifications) handlers(image, EventArgs.Empty);
        }
        finally { lock (s_gate) Schedule(); }
    }

    public static void UpdateFrames(Image? image)
    {
        if (image == null) return;
        lock (s_gate)
            if (s_animations.TryGetValue(image, out var animation)) Update(animation);
    }

    public static void UpdateFrames()
    {
        lock (s_gate)
            foreach (var pair in s_animations) Update(pair.Value);
    }

    private static void Update(Animation animation)
    {
        if (!animation.Pending) return;
        animation.Image.SelectActiveFrame(FrameDimension.Time, animation.Frame);
        animation.Pending = false;
    }
}
