using System;
using System.Drawing;
using System.IO;
using System.Reflection;

namespace PhoenixPatcher.Ui
{
    /// <summary>
    /// Optional brand images supplied by the operator: logo.png for the header,
    /// icon.png for the window and the taskbar button.
    ///
    /// Lookup order is file next to the exe (assets\ then root), then the copy
    /// embedded at build time, then nothing - in which case the drawn phoenix
    /// mark is used. A file on disk always wins, so the images can be swapped
    /// without rebuilding.
    /// </summary>
    internal static class BrandAssets
    {
        private const string LogoResource = "PhoenixPatcher.assets.logo.png";
        private const string IconResource = "PhoenixPatcher.assets.icon.png";

        public static Image LoadLogo()
        {
            return Load(LogoResource, "logo.png");
        }

        public static Icon LoadIcon()
        {
            // icon.png is the dedicated small-size artwork; when it is absent the
            // brand logo stands in, so one file is enough to brand the app.
            Image source = Load(IconResource, "icon.png") ?? Load(LogoResource, "logo.png");
            if (source == null) return null;
            using (source)
                return IconWriter.FromImage(source);
        }

        private static Image Load(string resource, string fileName)
        {
            string baseDirectory = AppDomain.CurrentDomain.BaseDirectory;
            string[] candidates =
            {
                Path.Combine(baseDirectory, "assets", fileName),
                Path.Combine(baseDirectory, fileName),
            };

            foreach (string path in candidates)
            {
                try
                {
                    if (!File.Exists(path)) continue;
                    return Decode(File.ReadAllBytes(path));
                }
                catch (Exception)
                {
                    // A corrupt or locked file must not stop the window; fall
                    // through to the embedded copy and then to the drawn mark.
                }
            }

            try
            {
                using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resource))
                {
                    if (stream == null) return null;
                    using (var memory = new MemoryStream())
                    {
                        stream.CopyTo(memory);
                        return Decode(memory.ToArray());
                    }
                }
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static Image Decode(byte[] bytes)
        {
            using (var stream = new MemoryStream(bytes))
            using (var image = Image.FromStream(stream))
                return new Bitmap(image);
        }
    }
}
