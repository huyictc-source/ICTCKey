using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

// Tạo icon phẳng hiện đại (squircle xanh Fluent + chữ K hình học + dấu sắc vàng).
internal static class DrawIcon
{
    private static GraphicsPath Round(float x, float y, float width, float height, float radius)
    {
        var path = new GraphicsPath();
        float d = radius * 2;
        path.AddArc(x, y, d, d, 180, 90);
        path.AddArc(x + width - d, y, d, d, 270, 90);
        path.AddArc(x + width - d, y + height - d, d, d, 0, 90);
        path.AddArc(x, y + height - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    private static byte[] Draw(int size)
    {
        using (var bitmap = new Bitmap(size, size, PixelFormat.Format32bppArgb))
        using (var g = Graphics.FromImage(bitmap))
        using (var tile = Round(10, 10, 236, 236, 62))
        using (var accentFill = new SolidBrush(Color.FromArgb(0, 103, 192)))
        using (var white = new SolidBrush(Color.White))
        using (var gold = new SolidBrush(Color.FromArgb(255, 196, 36)))
        using (var buffer = new MemoryStream())
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.ScaleTransform(size / 256f, size / 256f);

            // Nền phẳng bo góc chuẩn Windows 11.
            g.FillPath(accentFill, tile);

            // Cột dọc chữ K bo tròn đầu.
            using (var stem = Round(62, 64, 30, 132, 14))
                g.FillPath(white, stem);

            // Hai nhánh chéo chữ K sắc nét, tối giản.
            using (var arm = new Pen(Color.White, 28f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            {
                g.DrawLine(arm, 102, 128, 166, 76);
                g.DrawLine(arm, 108, 124, 174, 182);
            }

            // Dấu sắc / tia nhấn màu vàng phẳng ở góc trên phải.
            using (var accentMark = new GraphicsPath())
            {
                accentMark.AddPolygon(new[]
                {
                    new PointF(178, 56),
                    new PointF(204, 32),
                    new PointF(220, 44),
                    new PointF(192, 66)
                });
                g.FillPath(gold, accentMark);
            }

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
                output.Write((byte)0);
                output.Write((byte)0);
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
