using System;

namespace System.Drawing;

/// <summary>
/// Provides a drawing context. On Windows a caller using GetHdc must release it
/// with ReleaseHdc before continuing managed drawing on the same Graphics.
/// </summary>
public interface IDeviceContext : IDisposable
{
    IntPtr GetHdc();
    void ReleaseHdc();
}
