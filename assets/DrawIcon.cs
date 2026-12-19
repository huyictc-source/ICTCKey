using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

internal static class DrawIcon
{
    private static GraphicsPath Round(float x, float y, float width, float height, float radius)
    {
        var path = new GraphicsPath();
        float size = radius * 2;
        path.AddArc(x, y, size, size, 180, 90);
        path.AddArc(x + width - size, y, size, size, 270, 90);
        path.AddArc(x + width - size, y + height - size, size, size, 0, 90);
        path.AddArc(x, y + height - size, size, size, 90, 90);
        path.CloseFigure();
        return path;
    }

    private static byte[] Draw(int size)
    {
        using (var bitmap = new Bitmap(size, size, PixelFormat.Format32bppArgb))
        using (var g = Graphics.FromImage(bitmap))
        using (var tile = Round(8, 8, 240, 240, 55))
        using (var gradient = new LinearGradientBrush(new Point(8, 8), new Point(248, 248),
            Color.FromArgb(30, 58, 138), Color.FromArgb(29, 78, 216)))
        using (var white = new Pen(Color.White, 17) { LineJoin = LineJoin.Round })
        using (var key = Round(51, 65, 154, 129, 30))
        using (var gold = new SolidBrush(Color.FromArgb(253, 187, 68)))
        using (var buffer = new MemoryStream())
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.ScaleTransform(size / 256f, size / 256f);
            g.FillPath(gradient, tile);
            g.DrawPath(white, key);
            g.FillPolygon(Brushes.White, new[] {
                new Point(94, 94), new Point(112, 94), new Point(112, 121),
                new Point(145, 94), new Point(168, 94), new Point(130, 127),
                new Point(171, 164), new Point(146, 164), new Point(112, 133),
                new Point(112, 164), new Point(94, 164) });
            g.FillPolygon(gold, new[] {
                new Point(186, 65), new Point(209, 38), new Point(226, 38),
                new Point(218, 54), new Point(198, 72) });
            bitmap.Save(buffer, ImageFormat.Png);
            return buffer.ToArray();
        }
    }

    private static byte[] ToDib(byte[] png)
    {
        using (var bitmap = new Bitmap(new MemoryStream(png)))
        using (var buffer = new MemoryStream())
        using (var dib = new BinaryWriter(buffer))
        {
            int size = bitmap.Width;
            int maskStride = ((size + 31) / 32) * 4;
            dib.Write(40);
            dib.Write(size);
            dib.Write(size * 2);
            dib.Write((ushort)1);
            dib.Write((ushort)32);
            dib.Write(0);
            dib.Write(size * size * 4 + maskStride * size);
            for (int i = 0; i < 4; i++) dib.Write(0);
            for (int y = size - 1; y >= 0; y--)
                for (int x = 0; x < size; x++) dib.Write(bitmap.GetPixel(x, y).ToArgb());
            for (int y = size - 1; y >= 0; y--)
            {
                var row = new byte[maskStride];
                for (int x = 0; x < size; x++)
                    if (bitmap.GetPixel(x, y).A == 0) row[x / 8] |= (byte)(0x80 >> (x % 8));
                dib.Write(row);
            }
            return buffer.ToArray();
        }
    }

    public static void Main(string[] args)
    {
        int[] sizes = { 16, 24, 32, 48, 64, 128, 256 };
        var frames = new byte[sizes.Length][];
        for (int i = 0; i < sizes.Length; i++)
        {
            var png = Draw(sizes[i]);
            frames[i] = sizes[i] == 256 ? png : ToDib(png);
        }
        using (var output = new BinaryWriter(File.Create(Path.Combine(args[0], "ictc-key.ico"))))
        {
            output.Write((ushort)0);
            output.Write((ushort)1);
            output.Write((ushort)sizes.Length);
            int offset = 6 + sizes.Length * 16;
            for (int i = 0; i < sizes.Length; i++)
            {
                output.Write((byte)(sizes[i] % 256));
                output.Write((byte)(sizes[i] % 256));
                output.Write((ushort)0);
                output.Write((ushort)1);
                output.Write((ushort)32);
                output.Write(frames[i].Length);
                output.Write(offset);
                offset += frames[i].Length;
            }
            foreach (var pixels in frames) output.Write(pixels);
        }
        File.WriteAllBytes(Path.Combine(args[0], "ictc-key.png"), frames[frames.Length - 1]);
    }
}
