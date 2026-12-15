using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;

namespace PhoenixPatcher.Ui
{
    /// <summary>
    /// Writes the window icon from the same vector the header draws, so the
    /// exe, the taskbar and the chrome can never drift apart.
    ///
    /// Small entries are stored as DIBs instead of PNG: System.Drawing (and a
    /// few shell paths) cannot decode PNG-compressed icon entries, and the
    /// window still asks for its icon through that API.
    /// </summary>
    internal static class IconWriter
    {
        private static readonly int[] Sizes = { 16, 20, 24, 32, 40, 48, 64, 128, 256 };

        public static void Write(string path)
        {
            // An icon.png next to the target file wins, then the brand logo: that
            // is how the Explorer icon, the taskbar button and the header all end
            // up showing the operator's own image instead of the drawn phoenix.
            string directory = Path.GetDirectoryName(Path.GetFullPath(path)) ?? ".";
            string supplied = Path.Combine(directory, "icon.png");
            if (!File.Exists(supplied)) supplied = Path.Combine(directory, "logo.png");

            Image source = File.Exists(supplied) ? LoadImage(supplied) : null;
            try
            {
                File.WriteAllBytes(path,
                    source != null ? Compose(Fit(source)) : Compose(Phoenix));
            }
            finally
            {
                if (source != null) source.Dispose();
            }
        }

        /// <summary>
        /// Turns an arbitrary image into a multi-size icon, so a supplied
        /// icon.png still has a sharp 16 px taskbar entry.
        /// </summary>
        public static Icon FromImage(Image source)
        {
            byte[] data = Compose(Fit(source));

            using (var stream = new MemoryStream(data))
                return new Icon(stream);
        }

        private static void Phoenix(Graphics g, int size)
        {
            PhoenixMark.DrawBadge(g, new RectangleF(0, 0, size, size));
        }

        private static Action<Graphics, int> Fit(Image source)
        {
            return (g, size) =>
            {
                // Preserve the aspect ratio and centre the image: stretching a
                // wordmark into a square would be worse than a little padding.
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.SmoothingMode = SmoothingMode.HighQuality;

                float scale = Math.Min(size / (float)source.Width, size / (float)source.Height);
                float width = source.Width * scale;
                float height = source.Height * scale;
                g.DrawImage(source, new RectangleF(
                    (size - width) / 2f, (size - height) / 2f, width, height));
            };
        }

        private static Image LoadImage(string path)
        {
            try
            {
                using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var decoded = Image.FromStream(stream))
                    return new Bitmap(decoded);
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static byte[] Compose(Action<Graphics, int> draw)
        {
            var images = new List<byte[]>();

            foreach (int size in Sizes)
            {
                using (var bitmap = new Bitmap(size, size, PixelFormat.Format32bppArgb))
                {
                    using (Graphics g = Graphics.FromImage(bitmap))
                    {
                        g.Clear(Color.Transparent);
                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        draw(g, size);
                    }
                    images.Add(size <= 64 ? EncodeDib(bitmap) : EncodePng(bitmap));
                }
            }

            using (var stream = new MemoryStream())
            using (var writer = new BinaryWriter(stream))
            {
                writer.Write((ushort)0);
                writer.Write((ushort)1);
                writer.Write((ushort)images.Count);

                int offset = 6 + 16 * images.Count;
                for (int i = 0; i < images.Count; i++)
                {
                    int size = Sizes[i];
                    writer.Write((byte)(size >= 256 ? 0 : size));
                    writer.Write((byte)(size >= 256 ? 0 : size));
                    writer.Write((byte)0);
                    writer.Write((byte)0);
                    writer.Write((ushort)1);
                    writer.Write((ushort)32);
                    writer.Write((uint)images[i].Length);
                    writer.Write((uint)offset);
                    offset += images[i].Length;
                }

                foreach (byte[] image in images) writer.Write(image);
                writer.Flush();
                return stream.ToArray();
            }
        }

        private static byte[] EncodePng(Bitmap bitmap)
        {
            using (var stream = new MemoryStream())
            {
                bitmap.Save(stream, ImageFormat.Png);
                return stream.ToArray();
            }
        }

        private static byte[] EncodeDib(Bitmap bitmap)
        {
            int size = bitmap.Width;
            int maskStride = (size + 31) / 32 * 4;
            var pixels = new byte[size * size * 4];

            BitmapData data = bitmap.LockBits(
                new Rectangle(0, 0, size, size), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                var row = new byte[size * 4];
                for (int y = 0; y < size; y++)
                {
                    Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), row, 0, row.Length);
                    // DIB rows run bottom-up.
                    Buffer.BlockCopy(row, 0, pixels, (size - 1 - y) * row.Length, row.Length);
                }
            }
            finally
            {
                bitmap.UnlockBits(data);
            }

            using (var stream = new MemoryStream())
            using (var writer = new BinaryWriter(stream))
            {
                writer.Write(40);
                writer.Write(size);
                writer.Write(size * 2);
                writer.Write((short)1);
                writer.Write((short)32);
                writer.Write(0);
                writer.Write(pixels.Length);
                writer.Write(0);
                writer.Write(0);
                writer.Write(0);
                writer.Write(0);
                writer.Write(pixels);
                writer.Write(new byte[maskStride * size]);
                writer.Flush();
                return stream.ToArray();
            }
        }

        public static void WritePreview(string path, int size)
        {
            using (var bitmap = new Bitmap(size, size, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(bitmap))
                {
                    g.Clear(Color.Transparent);
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    PhoenixMark.DrawBadge(g, new RectangleF(0, 0, size, size));
                }
                bitmap.Save(path, ImageFormat.Png);
            }
        }
    }
}
