using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;

namespace Ibob;

// Asks Windows for the same preview File Explorer shows (a photo, a PDF's first page, a video frame).
static class Thumbnails
{
    const int ThumbnailOnly = 0x08;   // don't fall back to the plain icon; ibob already shows that

    // Returns null when Windows has no preview for this kind of file. iconOk = also accept the plain icon
    // (used for apps, e.g. "shell:AppsFolder\…"), which needs its see-through edges kept.
    public static BitmapSource Get(string path, int size, bool iconOk = false)
    {
        try
        {
            SHCreateItemFromParsingName(path, IntPtr.Zero, typeof(IShellItemImageFactory).GUID, out var factory);
            if (factory.GetImage(new Size2 { Width = size, Height = size }, iconOk ? 0 : ThumbnailOnly, out var bitmap) != 0) return null;
            try
            {
                var image = iconOk ? WithTransparency(bitmap) : Imaging.CreateBitmapSourceFromHBitmap(bitmap, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                image.Freeze();   // so it can be handed from the background thread to the island
                return image;
            }
            finally { DeleteObject(bitmap); }
        }
        catch { return null; }
    }

    // The usual conversion drops transparency (icons get black corners), so copy the 32-bit pixels directly.
    static BitmapSource WithTransparency(IntPtr bitmap)
    {
        GetObject(bitmap, Marshal.SizeOf<BitmapInfo>(), out var info);
        if (info.BitsPerPixel != 32 || info.Bits == IntPtr.Zero)
            return Imaging.CreateBitmapSourceFromHBitmap(bitmap, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
        return BitmapSource.Create(info.Width, info.Height, 96, 96, System.Windows.Media.PixelFormats.Pbgra32, null,
            info.Bits, info.WidthBytes * info.Height, info.WidthBytes);
    }

    [StructLayout(LayoutKind.Sequential)]
    struct BitmapInfo { public int Type, Width, Height, WidthBytes; public ushort Planes, BitsPerPixel; public IntPtr Bits; }

    [DllImport("gdi32.dll")] static extern int GetObject(IntPtr handle, int size, out BitmapInfo info);

    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItemImageFactory
    {
        [PreserveSig] int GetImage(Size2 size, int flags, out IntPtr bitmap);
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Size2 { public int Width, Height; }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
    static extern void SHCreateItemFromParsingName(string path, IntPtr bindContext, [MarshalAs(UnmanagedType.LPStruct)] Guid id, out IShellItemImageFactory factory);

    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr handle);
}
