using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

static class MakeIcon
{
    static int Main()
    {
        string dir = AppContext.BaseDirectory;
        string root = Path.GetFullPath(Path.Combine(dir, "..", "..", "..", ".."));
        if (!File.Exists(Path.Combine(root, "WpsRemoval.csproj")))
            root = Directory.GetCurrentDirectory();
        int[] sizes = { 16, 24, 32, 48, 64, 256 };
        var pngs = new byte[sizes.Length][];
        for (int i = 0; i < sizes.Length; i++)
        {
            using (var bmp = new Bitmap(sizes[i], sizes[i], PixelFormat.Format32bppArgb))
            {
                Draw(bmp);
                using (var ms = new MemoryStream())
                {
                    bmp.Save(ms, ImageFormat.Png);
                    pngs[i] = ms.ToArray();
                }
            }
        }
        string ico = Path.Combine(root, "app.ico");
        File.WriteAllBytes(ico, Pack(sizes, pngs));
        File.WriteAllBytes(Path.Combine(root, "app-256.png"), pngs[pngs.Length - 1]);
        Console.WriteLine(ico);
        return 0;
    }

    static void Draw(Bitmap bmp)
    {
        int s = bmp.Width;
        using (Graphics g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.Clear(Color.Transparent);
            float pad = Math.Max(0.5f, s * 0.04f);
            using (GraphicsPath box = Round(pad, pad, s - pad * 2, s - pad * 2, s * 0.22f))
            using (var navy = new SolidBrush(Color.FromArgb(255, 0x1B, 0x2A, 0x40)))
                g.FillPath(navy, box);
            float badge = s * 0.58f;
            float bx = (s - badge) / 2f;
            using (var teal = new SolidBrush(Color.FromArgb(255, 0x0E, 0x7A, 0x68)))
                g.FillEllipse(teal, bx, bx, badge, badge);
            float m = s * 0.36f;
            float t = Math.Max(s <= 16 ? 1.7f : 2f, s * 0.085f);
            using (var pen = new Pen(Color.White, t))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                g.DrawLine(pen, m, m, s - m, s - m);
                g.DrawLine(pen, s - m, m, m, s - m);
            }
        }
    }

    static GraphicsPath Round(float x, float y, float w, float h, float r)
    {
        float d = Math.Min(r * 2, Math.Min(w, h));
        var p = new GraphicsPath();
        p.AddArc(x, y, d, d, 180, 90);
        p.AddArc(x + w - d, y, d, d, 270, 90);
        p.AddArc(x + w - d, y + h - d, d, d, 0, 90);
        p.AddArc(x, y + h - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    static byte[] Pack(int[] sizes, byte[][] pngs)
    {
        using (var ms = new MemoryStream())
        using (var w = new BinaryWriter(ms))
        {
            w.Write((ushort)0);
            w.Write((ushort)1);
            w.Write((ushort)sizes.Length);
            int offset = 6 + 16 * sizes.Length;
            for (int i = 0; i < sizes.Length; i++)
            {
                w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
                w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
                w.Write((byte)0);
                w.Write((byte)0);
                w.Write((ushort)1);
                w.Write((ushort)32);
                w.Write(pngs[i].Length);
                w.Write(offset);
                offset += pngs[i].Length;
            }
            foreach (byte[] png in pngs) w.Write(png);
            return ms.ToArray();
        }
    }
}
