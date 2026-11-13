using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace WindowTopMost.Managers;

/// <summary>
/// 程序图标生成器。
/// 通过 GDI+ 绘制推针/置顶图标，输出为有效的 .ico 格式文件流。
/// </summary>
internal static class IconHelper
{
    private static readonly Color IconBlue = Color.FromArgb(0, 102, 204);

    /// <summary>
    /// 生成程序图标（32x32，推针图案）。
    /// </summary>
    public static Icon CreateAppIcon()
    {
        const int size = 32;
        using var bitmap = new Bitmap(size, size, PixelFormat.Format32bppArgb);

        using (var g = Graphics.FromImage(bitmap))
        {
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);

            // --- 蓝色圆形背景 ---
            using var bgBrush = new SolidBrush(IconBlue);
            // 稍微内缩避免边缘锯齿
            g.FillEllipse(bgBrush, 1, 1, size - 2, size - 2);

            // --- 白色向上箭头（寓意"置顶"） ---
            using var whiteBrush = new SolidBrush(Color.White);

            // 箭头主体：三角形 + 矩形杆
            var arrowHead = new PointF[]
            {
                new(16, 6),          // 顶部顶点
                new(26, 16),         // 右上
                new(21, 16),         // 右内
                new(21, 25),         // 右下
                new(11, 25),         // 左下
                new(11, 16),         // 左内
                new(6, 16),          // 左上
            };
            g.FillPolygon(whiteBrush, arrowHead);

            // 可选：加一点高光让图标更立体
            using var highlightBrush = new SolidBrush(Color.FromArgb(80, 255, 255, 255));
            g.FillEllipse(highlightBrush, 5, 5, 10, 6);
        }

        return BitmapToIcon(bitmap);
    }

    /// <summary>
    /// 将 32bpp ARGB Bitmap 转换为独立 .ico 图标。
    /// 写入标准 ICO 格式（BITMAPINFOHEADER + BGRA 像素数据），
    /// 支持透明通道。
    /// </summary>
    private static Icon BitmapToIcon(Bitmap bitmap)
    {
        int w = bitmap.Width;
        int h = bitmap.Height;
        int stride = w * 4; // 32bpp

        // 锁定位图，获取 BGRA 像素数据
        BitmapData? data = null;
        byte[] pixels;
        try
        {
            data = bitmap.LockBits(
                new Rectangle(0, 0, w, h),
                ImageLockMode.ReadOnly,
                PixelFormat.Format32bppArgb);

            pixels = new byte[stride * h];
            Marshal.Copy(data.Scan0, pixels, 0, pixels.Length);
        }
        finally
        {
            if (data != null)
                bitmap.UnlockBits(data);
        }

        // ICO 需要 bottom-up 的 XOR 位图数据
        var xorMask = new byte[pixels.Length];
        for (int y = 0; y < h; y++)
        {
            Buffer.BlockCopy(pixels, y * stride, xorMask, (h - 1 - y) * stride, stride);
        }

        // AND 掩码：32bpp 图标全部置 0（透明度由 alpha 通道处理）
        int andStride = ((w + 31) / 32) * 4;
        var andMask = new byte[andStride * h];

        using var ms = new MemoryStream();
        using var bw = new BinaryWriter(ms);

        // ---- ICO 文件头 ----
        bw.Write((short)0);     // reserved
        bw.Write((short)1);     // 类型: ICO
        bw.Write((short)1);     // 图片数量: 1

        // ---- 目录项 ----
        bw.Write((byte)(w >= 256 ? 0 : w)); // 宽度
        bw.Write((byte)(h >= 256 ? 0 : h)); // 高度
        bw.Write((byte)0);                  // 颜色数（0 = 不适用）
        bw.Write((byte)0);                  // reserved
        bw.Write((short)1);                 // 颜色平面数
        bw.Write((short)32);                // 每像素位数
        int dataSize = 40 + xorMask.Length + andMask.Length;
        bw.Write(dataSize);                 // 图像数据大小
        bw.Write(22);                       // 图像数据偏移（22 = 文件头 + 目录项大小）

        // ---- BITMAPINFOHEADER ----
        bw.Write(40);      // biSize
        bw.Write(w);       // biWidth
        bw.Write(h * 2);   // biHeight（XOR + AND 合并高度）
        bw.Write((short)1); // biPlanes
        bw.Write((short)32); // biBitCount
        bw.Write(0);        // biCompression (BI_RGB)
        bw.Write(0);        // biSizeImage
        bw.Write(0);        // biXPelsPerMeter
        bw.Write(0);        // biYPelsPerMeter
        bw.Write(0);        // biClrUsed
        bw.Write(0);        // biClrImportant

        // ---- XOR 掩码（BGRA 像素，bottom-up） ----
        bw.Write(xorMask);

        // ---- AND 掩码（全 0） ----
        bw.Write(andMask);

        bw.Flush();
        ms.Position = 0;

        using var icon = new Icon(ms);
        return (Icon)icon.Clone();
    }
}
