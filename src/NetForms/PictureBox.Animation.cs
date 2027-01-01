using System;
using System.Drawing;

namespace System.Windows.Forms;

public partial class PictureBox
{
    private Image? _animatedImage;

    private void UpdateAnimation()
    {
        Image? next = !IsDisposed && Created && Visible && Enabled && !DesignMode && ImageAnimator.CanAnimate(_image)
            ? _image : null;
        if (ReferenceEquals(next, _animatedImage)) return;
        StopAnimation();
        _animatedImage = next;
        if (next != null) ImageAnimator.Animate(next, FrameChanged);
    }

    private void StopAnimation()
    {
        if (_animatedImage != null) ImageAnimator.StopAnimate(_animatedImage, FrameChanged);
        _animatedImage = null;
    }

    private void FrameChanged(object? sender, EventArgs e)
    {
        Application.Post(() =>
        {
            if (!IsDisposed && ReferenceEquals(sender, _animatedImage)) Invalidate();
        });
    }

    protected override void OnCreateControl()
    {
        base.OnCreateControl();
        UpdateAnimation();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        UpdateAnimation();
    }

    protected override void OnHandleDestroyed(EventArgs e)
    {
        StopAnimation();
        base.OnHandleDestroyed(e);
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        UpdateAnimation();
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        UpdateAnimation();
    }

    protected override void OnParentChanged(EventArgs e)
    {
        base.OnParentChanged(e);
        UpdateAnimation();
    }
}
