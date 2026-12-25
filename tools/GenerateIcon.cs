using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

namespace IconBuilder
{
    internal static class Program
    {
        private static void Main(string[] args)
        {
            if (args.Length < 1)
            {
                Console.Error.WriteLine("Usage: GenerateIcon.exe <output.ico> [preview.png]");
                Environment.Exit(1);
            }

            string icoPath = args[0];
            string previewPath = args.Length > 1 ? args[1] : null;

            string dir = Path.GetDirectoryName(icoPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }

            int[] sizes = new int[] { 16, 24, 32, 48, 64, 128, 256 };
            List<byte[]> pngFrames = new List<byte[]>();

            for (int i = 0; i < sizes.Length; i++)
            {
                int sz = sizes[i];
                using (Bitmap bmp = RenderIcon(sz))
                {
                    using (MemoryStream ms = new MemoryStream())
                    {
                        bmp.Save(ms, ImageFormat.Png);
                        byte[] bytes = ms.ToArray();
                        pngFrames.Add(bytes);
                        if (sz == 256 && !string.IsNullOrEmpty(previewPath))
                        {
                            File.WriteAllBytes(previewPath, bytes);
                        }
                    }
                }
            }

            WriteIco(icoPath, sizes, pngFrames);
            Console.WriteLine("Generated icon: " + icoPath);
        }

        private static Bitmap RenderIcon(int size)
        {
            Bitmap bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.CompositingQuality = CompositingQuality.HighQuality;
                g.Clear(Color.Transparent);

                float s = size / 256f;

                // Soft warm rounded-square photo card base
                RectangleF cardRect = new RectangleF(16 * s, 14 * s, 224 * s, 212 * s);
                float cardRadius = 38 * s;

                // Subtle shadow underneath
                using (GraphicsPath shadowPath = CreateRoundedRect(
                    new RectangleF(18 * s, 20 * s, 224 * s, 212 * s), cardRadius))
                using (SolidBrush shadowBrush = new SolidBrush(Color.FromArgb(42, 20, 20, 20)))
                {
                    g.FillPath(shadowBrush, shadowPath);
                }

                // Crisp warm-white outer frame
                using (GraphicsPath cardPath = CreateRoundedRect(cardRect, cardRadius))
                using (SolidBrush cardBrush = new SolidBrush(Color.FromArgb(255, 250, 248, 244)))
                using (Pen borderPen = new Pen(Color.FromArgb(255, 214, 209, 200), Math.Max(1f, 3f * s)))
                {
                    g.FillPath(cardBrush, cardPath);
                    g.DrawPath(borderPen, cardPath);
                }

                // Inner photo viewport
                RectangleF photoRect = new RectangleF(34 * s, 32 * s, 188 * s, 144 * s);
                float photoRadius = 22 * s;
                using (GraphicsPath photoPath = CreateRoundedRect(photoRect, photoRadius))
                {
                    g.SetClip(photoPath);

                    // Calm slate-blue sky gradient
                    using (LinearGradientBrush skyBrush = new LinearGradientBrush(
                        photoRect,
                        Color.FromArgb(255, 59, 107, 140),
                        Color.FromArgb(255, 134, 182, 208),
                        LinearGradientMode.Vertical))
                    {
                        g.FillRectangle(skyBrush, photoRect);
                    }

                    // Warm sun
                    using (SolidBrush sunBrush = new SolidBrush(Color.FromArgb(255, 247, 211, 120)))
                    {
                        g.FillEllipse(sunBrush, 152 * s, 50 * s, 38 * s, 38 * s);
                    }

                    // Distant mountain ridge
                    PointF[] farHill = new PointF[]
                    {
                        new PointF(28 * s, 180 * s),
                        new PointF(96 * s, 96 * s),
                        new PointF(156 * s, 148 * s),
                        new PointF(184 * s, 122 * s),
                        new PointF(230 * s, 180 * s)
                    };
                    using (SolidBrush farBrush = new SolidBrush(Color.FromArgb(255, 45, 86, 112)))
                    {
                        g.FillPolygon(farBrush, farHill);
                    }

                    // Foreground hill
                    PointF[] nearHill = new PointF[]
                    {
                        new PointF(28 * s, 182 * s),
                        new PointF(76 * s, 124 * s),
                        new PointF(138 * s, 182 * s)
                    };
                    using (SolidBrush nearBrush = new SolidBrush(Color.FromArgb(255, 34, 67, 89)))
                    {
                        g.FillPolygon(nearBrush, nearHill);
                    }

                    g.ResetClip();
                }

                // Bottom-left Coral-Red Bin Badge
                float badgeSize = 82 * s;
                RectangleF redBadge = new RectangleF(18 * s, 156 * s, badgeSize, badgeSize);
                DrawBadgeCircle(g, redBadge, Color.FromArgb(255, 201, 74, 74), s);

                // Minimal white trash icon inside red badge
                float rx = redBadge.X + badgeSize * 0.5f;
                float ry = redBadge.Y + badgeSize * 0.5f;
                float stroke = Math.Max(1.3f, 5.2f * s);
                using (Pen wp = new Pen(Color.White, stroke))
                {
                    wp.StartCap = LineCap.Round;
                    wp.EndCap = LineCap.Round;
                    wp.LineJoin = LineJoin.Round;

                    // Lid bar
                    g.DrawLine(wp, rx - 17 * s, ry - 13 * s, rx + 17 * s, ry - 13 * s);
                    // Handle
                    g.DrawLine(wp, rx - 7 * s, ry - 20 * s, rx + 7 * s, ry - 20 * s);
                    // Can body
                    PointF[] binBody = new PointF[]
                    {
                        new PointF(rx - 13 * s, ry - 12 * s),
                        new PointF(rx - 10 * s, ry + 18 * s),
                        new PointF(rx + 10 * s, ry + 18 * s),
                        new PointF(rx + 13 * s, ry - 12 * s)
                    };
                    g.DrawLines(wp, binBody);

                    if (size >= 32)
                    {
                        using (Pen thin = new Pen(Color.White, Math.Max(1.2f, 3.6f * s)))
                        {
                            thin.StartCap = LineCap.Round;
                            thin.EndCap = LineCap.Round;
                            g.DrawLine(thin, rx - 4.5f * s, ry - 3 * s, rx - 3.5f * s, ry + 10 * s);
                            g.DrawLine(thin, rx + 4.5f * s, ry - 3 * s, rx + 3.5f * s, ry + 10 * s);
                        }
                    }
                }

                // Bottom-right Sage/Forest Green Keep Badge
                RectangleF greenBadge = new RectangleF(156 * s, 156 * s, badgeSize, badgeSize);
                DrawBadgeCircle(g, greenBadge, Color.FromArgb(255, 58, 140, 92), s);

                // Bold white checkmark inside green badge
                float gx = greenBadge.X + badgeSize * 0.5f;
                float gy = greenBadge.Y + badgeSize * 0.5f;
                using (Pen cp = new Pen(Color.White, Math.Max(1.8f, 8.2f * s)))
                {
                    cp.StartCap = LineCap.Round;
                    cp.EndCap = LineCap.Round;
                    cp.LineJoin = LineJoin.Round;
                    PointF[] check = new PointF[]
                    {
                        new PointF(gx - 17 * s, gy + 1 * s),
                        new PointF(gx - 4 * s, gy + 14 * s),
                        new PointF(gx + 19 * s, gy - 13 * s)
                    };
                    g.DrawLines(cp, check);
                }
            }

            return bmp;
        }

        private static void DrawBadgeCircle(Graphics g, RectangleF rect, Color fill, float s)
        {
            RectangleF shadow = new RectangleF(rect.X, rect.Y + 4 * s, rect.Width, rect.Height);
            using (SolidBrush sb = new SolidBrush(Color.FromArgb(55, 0, 0, 0)))
            {
                g.FillEllipse(sb, shadow);
            }

            float ring = Math.Max(1.2f, 4.5f * s);
            RectangleF outer = new RectangleF(rect.X - ring, rect.Y - ring, rect.Width + ring * 2, rect.Height + ring * 2);
            using (SolidBrush whiteBrush = new SolidBrush(Color.FromArgb(255, 250, 248, 244)))
            {
                g.FillEllipse(whiteBrush, outer);
            }

            using (SolidBrush fillBrush = new SolidBrush(fill))
            {
                g.FillEllipse(fillBrush, rect);
            }
        }

        private static GraphicsPath CreateRoundedRect(RectangleF rect, float radius)
        {
            GraphicsPath path = new GraphicsPath();
            float d = radius * 2f;
            if (d > rect.Width) d = rect.Width;
            if (d > rect.Height) d = rect.Height;

            path.AddArc(rect.X, rect.Y, d, d, 180, 90);
            path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
            path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
            path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        private static void WriteIco(string path, int[] sizes, List<byte[]> frames)
        {
            using (FileStream fs = new FileStream(path, FileMode.Create, FileAccess.Write))
            using (BinaryWriter bw = new BinaryWriter(fs))
            {
                // ICONDIR header
                bw.Write((ushort)0);              // Reserved
                bw.Write((ushort)1);              // Type: 1 = ICO
                bw.Write((ushort)frames.Count);   // Image count

                int offset = 6 + (16 * frames.Count);

                for (int i = 0; i < frames.Count; i++)
                {
                    int sz = sizes[i];
                    byte dim = sz >= 256 ? (byte)0 : (byte)sz;
                    bw.Write(dim);                // Width
                    bw.Write(dim);                // Height
                    bw.Write((byte)0);            // Palette colors
                    bw.Write((byte)0);            // Reserved
                    bw.Write((ushort)1);          // Color planes
                    bw.Write((ushort)32);         // Bits per pixel
                    bw.Write((uint)frames[i].Length); // Image data size
                    bw.Write((uint)offset);       // Offset
                    offset += frames[i].Length;
                }

                for (int i = 0; i < frames.Count; i++)
                {
                    bw.Write(frames[i]);
                }
            }
        }
    }
}
