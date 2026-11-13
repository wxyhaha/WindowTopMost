using Vortice;
using Vortice.DCommon;
using Vortice.Direct2D1;
using Vortice.DXGI;
using Vortice.Mathematics;
using Size = System.Drawing.Size;

namespace WindowTopMost.Forms;

/// <summary>在原生 HWND 上直接呈现透明边框；平移不经过 GDI/WinForms 绘图。</summary>
internal sealed class Direct2DBorderRenderer : IDisposable
{
    private static readonly object FactoryGate = new();
    private static ID2D1Factory? _sharedFactory;
    private static int _factoryUsers;

    private readonly IntPtr _hwnd;
    private ID2D1Factory? _factory;
    private ID2D1HwndRenderTarget? _target;
    private ID2D1SolidColorBrush? _brush;
    private Size _size;
    private bool _disposed;
    public int RenderCount { get; private set; }

    public Direct2DBorderRenderer(IntPtr hwnd)
    {
        _hwnd = hwnd;
        _factory = AcquireFactory();
    }

    private static ID2D1Factory AcquireFactory()
    {
        lock (FactoryGate)
        {
            _sharedFactory ??= D2D1.D2D1CreateFactory<ID2D1Factory>();
            _factoryUsers++;
            return _sharedFactory;
        }
    }

    private static void ReleaseFactory()
    {
        lock (FactoryGate)
        {
            if (_factoryUsers > 0 && --_factoryUsers == 0)
            {
                _sharedFactory?.Dispose();
                _sharedFactory = null;
            }
        }
    }

    public void Draw(Size size, bool force = false)
    {
        if (_disposed || _factory == null || size.Width <= 0 || size.Height <= 0) return;
        bool resized = _size != size;
        if (_target != null && !resized && !force) return;

        for (int attempt = 0; attempt < 2; attempt++)
        {
            if (_target != null && resized && attempt == 0)
            {
                try { _target.Resize(new SizeI(size.Width, size.Height)); }
                catch (SharpGen.Runtime.SharpGenException) { ReleaseTarget(); }
            }
            if (_target == null)
            {
                _target = _factory.CreateHwndRenderTarget(
                    new RenderTargetProperties(RenderTargetType.Default,
                        new PixelFormat(Format.B8G8R8A8_UNorm, Vortice.DCommon.AlphaMode.Premultiplied),
                        96, 96, RenderTargetUsage.None, FeatureLevel.Default),
                    new HwndRenderTargetProperties
                    {
                        Hwnd = _hwnd, PixelSize = new SizeI(size.Width, size.Height), PresentOptions = PresentOptions.None,
                    });
                _target.AntialiasMode = AntialiasMode.Aliased;
                _brush = _target.CreateSolidColorBrush(new Color4(0, 102 / 255f, 204 / 255f, 1));
            }
            _size = size;
            int width = size.Width, height = size.Height, border = BorderOverlayWindow.BorderWidth;
            _target.BeginDraw();
            _target.Clear(new Color4(0, 0, 0, 0));
            _target.FillRectangle(new RawRectF(0, 0, width, border), _brush!);
            _target.FillRectangle(new RawRectF(0, height - border, width, height), _brush!);
            _target.FillRectangle(new RawRectF(0, border, border, height - border), _brush!);
            _target.FillRectangle(new RawRectF(width - border, border, width, height - border), _brush!);
            var result = _target.EndDraw();
            if (result.Code == unchecked((int)0x8899000C)) // D2DERR_RECREATE_TARGET
            {
                ReleaseTarget(); // 立即重建并重绘一帧，避免设备重置期间闪烁空白。
                continue;
            }
            result.CheckError();
            RenderCount++;
            return;
        }
    }

    private void ReleaseTarget()
    {
        _brush?.Dispose();
        _brush = null;
        _target?.Dispose();
        _target = null;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        ReleaseTarget();
        if (_factory != null)
        {
            _factory = null;
            ReleaseFactory();
        }
    }
}
