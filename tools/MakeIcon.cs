using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

// Encode the approved square PNG as a Windows ICO with PNG-compressed frames.
internal static class MakeIcon
{
    static void Main(string[] args)
    {
        int[] sizes = { 16, 20, 24, 32, 40, 48, 64, 96, 128, 256 };
        using (var source = new Bitmap(args[0]))
        using (var output = new BinaryWriter(File.Create(args[1])))
        {
            if (source.Width != source.Height || source.Width < 256)
                throw new InvalidDataException("Expected a square PNG at least 256 pixels wide.");
            output.Write((ushort)0);
            output.Write((ushort)1);
            output.Write((ushort)sizes.Length);
            int offset = 6 + sizes.Length * 16;
            foreach (int size in sizes)
            {
                using (var image = new Bitmap(size, size, PixelFormat.Format32bppArgb))
                using (var stream = new MemoryStream())
                {
                    using (var g = Graphics.FromImage(image))
                    using (var attrs = new ImageAttributes())
                    {
                        g.CompositingMode = CompositingMode.SourceCopy;
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        attrs.SetWrapMode(WrapMode.TileFlipXY);
                        g.DrawImage(source, new Rectangle(0, 0, size, size),
                            0, 0, source.Width, source.Height, GraphicsUnit.Pixel, attrs);
                    }
                    image.Save(stream, ImageFormat.Png);
                    output.Write((byte)(size % 256));
                    output.Write((byte)(size % 256));
                    output.Write((ushort)0);
                    output.Write((ushort)1);
                    output.Write((ushort)32);
                    output.Write((int)stream.Length);
                    output.Write(offset);
                    long next = output.BaseStream.Position;
                    output.BaseStream.Position = offset;
                    output.Write(stream.ToArray());
                    offset += (int)stream.Length;
                    output.BaseStream.Position = next;
                }
            }
        }
    }
}
