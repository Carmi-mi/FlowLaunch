using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

internal static class GenerateBrandAssets
{
    private const string Svg = "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 256 256\"><rect x=\"12\" y=\"12\" width=\"232\" height=\"232\" rx=\"56\" fill=\"#147D89\"/><path d=\"M74 67H189L161 95H102V119H161L133 147H102V189H74Z\" fill=\"#FFFFFF\"/></svg>";

    private static Bitmap Render(int size)
    {
        var bitmap = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.Clear(Color.Transparent);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.ScaleTransform(size / 256f, size / 256f);
            using (var tile = new GraphicsPath())
            using (var fill = new SolidBrush(Color.FromArgb(20, 125, 137)))
            {
                const float d = 112;
                tile.AddArc(12, 12, d, d, 180, 90);
                tile.AddArc(132, 12, d, d, 270, 90);
                tile.AddArc(132, 132, d, d, 0, 90);
                tile.AddArc(12, 132, d, d, 90, 90);
                tile.CloseFigure(); g.FillPath(fill, tile);
            }
            // A solid F with forward-cut terminals stays legible at tray sizes.
            using (var ink = new SolidBrush(Color.White))
                g.FillPolygon(ink, new[] { new Point(74,67), new Point(189,67), new Point(161,95), new Point(102,95), new Point(102,119), new Point(161,119), new Point(133,147), new Point(102,147), new Point(102,189), new Point(74,189) });
        }
        return bitmap;
    }

    private static void WriteIcon(string path)
    {
        int[] sizes = { 16, 20, 24, 32, 48, 64, 128, 256 };
        var images = new List<byte[]>();
        foreach (int size in sizes)
            using (var bitmap = Render(size))
            using (var stream = new MemoryStream())
            { bitmap.Save(stream, ImageFormat.Png); images.Add(stream.ToArray()); }
        using (var writer = new BinaryWriter(File.Create(path)))
        {
            writer.Write((ushort)0); writer.Write((ushort)1); writer.Write((ushort)sizes.Length);
            uint offset = (uint)(6 + sizes.Length * 16);
            for (int i = 0; i < sizes.Length; i++)
            {
                byte dimension = sizes[i] == 256 ? (byte)0 : (byte)sizes[i];
                writer.Write(dimension); writer.Write(dimension); writer.Write((byte)0); writer.Write((byte)0);
                writer.Write((ushort)1); writer.Write((ushort)32); writer.Write((uint)images[i].Length); writer.Write(offset);
                offset += (uint)images[i].Length;
            }
            foreach (byte[] image in images) writer.Write(image);
        }
    }

    private static void Main(string[] args)
    {
        Directory.CreateDirectory(args[0]);
        using (var image = Render(256)) image.Save(Path.Combine(args[0], "flow-mark.png"), ImageFormat.Png);
        File.WriteAllText(Path.Combine(args[0], "flow-mark.svg"), Svg);
        if (args.Length > 1) WriteIcon(args[1]);
    }
}
