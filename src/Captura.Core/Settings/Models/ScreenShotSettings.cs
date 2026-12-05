using System.Collections.Generic;

namespace Captura
{
    public class ScreenShotSettings : PropertyStore
    {
        public ImageFormats ImageFormat
        {
            get => Get(ImageFormats.Png);
            set => Set(value);
        }

        public string[] SaveTargets
        {
            get => Get(new []{ "Disk" });
            set => Set(value);
        }

        public bool WindowShotTransparent
        {
            get => Get(true);
            set => Set(value);
        }

        public string ExternalEditor
        {
            get => Get("mspaint");
            set => Set(value);
        }

        public IEnumerable<string> GetImageExtensions()
        {
            switch (ImageFormat)
            {
                case ImageFormats.Jpg:
                    yield return ".jpg";
                    yield return ".jpeg";
                    break;
                case ImageFormats.Png:
                    yield return ".png";
                    break;
                case ImageFormats.Gif:
                    yield return ".gif";
                    break;
                case ImageFormats.Bmp:
                    yield return ".bmp";
                    yield return ".dib";
                    break;
                case ImageFormats.Webp:
                    yield return ".webp";
                    break;
                case ImageFormats.Avif:
                    yield return ".avif";
                    yield return ".av1";
                    break;
            }
        }

        /// <summary>
        /// Returns all supported image extensions (used for editor detection).
        /// </summary>
        public static IEnumerable<string> GetAllImageExtensions()
        {
            yield return ".jpg";
            yield return ".jpeg";
            yield return ".png";
            yield return ".gif";
            yield return ".bmp";
            yield return ".dib";
            yield return ".webp";
            yield return ".avif";
            yield return ".av1";
        }
    }
}