using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Captura.Models;

namespace Captura.Windows.Services
{
    // ReSharper disable once ClassNeverInstantiated.Global
    public class Win32IconExtractor : IIconExtractor
    {
        public ImageSource ExtractIcon(string path, int size = 16)
        {
            if (string.IsNullOrWhiteSpace(path))
                return null;

            try
            {
                // For non-existent files, return null (will be hidden by converter)
                if (!File.Exists(path))
                    return null;

                // Try to get icon via SHGetFileInfo
                // IMPORTANT: Do NOT use SHGFI_USEFILEATTRIBUTES - it returns generic icons
                var shfi = new SHFILEINFO();
                uint flags = SHGFI_ICON | SHGFI_SMALLICON;
                
                // For larger icons requested
                if (size >= 32)
                    flags = SHGFI_ICON | SHGFI_LARGEICON;

                if (SHGetFileInfo(path, 0, out shfi, (uint)Marshal.SizeOf<SHFILEINFO>(), flags))
                {
                    if (shfi.hIcon != IntPtr.Zero)
                    {
                        // Copy icon and destroy the original handle
                        var icon = Icon.FromHandle(shfi.hIcon);
                        var result = IconToImageSource(icon, size);
                        DestroyIcon(shfi.hIcon);
                        return result;
                    }
                }
            }
            catch
            {
                // Fall through to null
            }

            return null;
        }

        public async Task<ImageSource> ExtractIconAsync(EditorInfo editor, int size = 16)
        {
            return await Task.Run(() => ExtractIcon(editor?.ExePath, size));
        }

        static ImageSource IconToImageSource(Icon icon, int size)
        {
            using (var bitmap = icon.ToBitmap())
            {
                if (bitmap.Width != size || bitmap.Height != size)
                {
                    using (var resized = new Bitmap(bitmap, size, size))
                    {
                        return BitmapToImageSource(resized);
                    }
                }

                return BitmapToImageSource(bitmap);
            }
        }

        static ImageSource BitmapToImageSource(Bitmap bitmap)
        {
            using (var ms = new MemoryStream())
            {
                bitmap.Save(ms, ImageFormat.Png);
                ms.Position = 0;
                
                var image = new BitmapImage();
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.StreamSource = ms;
                image.EndInit();
                image.Freeze();
                
                return image;
            }
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool SHGetFileInfo(string pszPath, uint dwFileAttributes, out SHFILEINFO psfi, uint uFileSize, uint uFlags);

        [DllImport("user32.dll")]
        static extern bool DestroyIcon(IntPtr hIcon);

        const uint SHGFI_ICON = 0x000000100;
        const uint SHGFI_SMALLICON = 0x000000002;
        const uint SHGFI_LARGEICON = 0x000000004;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct SHFILEINFO
        {
            public IntPtr hIcon;
            public int iIcon;
            public uint dwFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
            public string szFileName;
        }
    }
}