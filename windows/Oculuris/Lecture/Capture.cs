using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace Oculuris;

/// <summary>Image en mémoire, 4 octets par pixel (bleu, vert, rouge, alpha), de haut en bas.</summary>
public sealed class Image
{
    public readonly int Largeur, Hauteur;
    public readonly byte[] Pixels;
    public Image(int l, int h, byte[] p) { Largeur = l; Hauteur = h; Pixels = p; }

    /// <summary>Morceau de l'image, en pixels depuis le haut à gauche.</summary>
    public Image? Rogner(int x, int y, int l, int h)
    {
        x = Math.Max(0, x); y = Math.Max(0, y);
        l = Math.Min(l, Largeur - x); h = Math.Min(h, Hauteur - y);
        if (l <= 0 || h <= 0) return null;
        var p = new byte[l * h * 4];
        for (int r = 0; r < h; r++) Buffer.BlockCopy(Pixels, ((y + r) * Largeur + x) * 4, p, r * l * 4, l * 4);
        return new Image(l, h, p);
    }

    /// <summary>Copie redimensionnée, avec un lissage de qualité.</summary>
    public Image Redimensionner(int l, int h)
    {
        var poignee = GCHandle.Alloc(Pixels, GCHandleType.Pinned);
        try
        {
            using var source = new Bitmap(Largeur, Hauteur, Largeur * 4, PixelFormat.Format32bppRgb, poignee.AddrOfPinnedObject());
            using var cible = new Bitmap(l, h, PixelFormat.Format32bppRgb);
            using (var g = Graphics.FromImage(cible))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.CompositingMode = CompositingMode.SourceCopy;
                using var attributs = new ImageAttributes();
                attributs.SetWrapMode(WrapMode.TileFlipXY);
                g.DrawImage(source, new Rectangle(0, 0, l, h), 0, 0, Largeur, Hauteur, GraphicsUnit.Pixel, attributs);
            }
            var d = cible.LockBits(new Rectangle(0, 0, l, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
            try
            {
                var p = new byte[l * h * 4];
                for (int r = 0; r < h; r++) Marshal.Copy(d.Scan0 + r * d.Stride, p, r * l * 4, l * 4);
                return new Image(l, h, p);
            }
            finally { cible.UnlockBits(d); }
        }
        finally { poignee.Free(); }
    }
}

/// <summary>Capture des écrans : par la duplication du bureau (voir Miroir), sinon par GDI. Les fenêtres d'Oculuris en sont exclues par Windows (voir Natif.HorsCapture).</summary>
public static class Capture
{
    private static readonly bool sansMiroir = Environment.GetEnvironmentVariable("OCULURIS_GDI") != null;
    /// <summary>Une partie du bureau, en pixels physiques, réduite ou non à la taille <paramref name="l"/> × <paramref name="h"/>.</summary>
    public static Image? Prendre(System.Drawing.Rectangle zone, int l, int h)
    {
        try { if (!sansMiroir && Miroir.Pour(zone)?.Prendre(zone, l, h) is { } i) return i; }
        catch (Exception e) { Journal.Ecrire(e); Miroir.Oublier(); }
        return PrendreGdi(zone, l, h);
    }

    /// <summary>L'écran entier en petit et en niveaux de gris.</summary>
    public static byte[]? Grille(System.Drawing.Rectangle ecran, int l, int h)
    {
        try { if (!sansMiroir && Miroir.Pour(ecran) is { } m && m.Cadre == ecran && m.Grille(l, h) is { } g) return g; }
        catch (Exception e) { Journal.Ecrire(e); Miroir.Oublier(); }
        return PrendreGdi(ecran, l, h) is { } i ? Gris(i) : null;
    }

    /// <summary>Lecture GDI : elle fige l'affichage le temps de la copie (40 ms pour un écran 4K), d'où la duplication quand elle est possible.</summary>
    internal static Image? PrendreGdi(System.Drawing.Rectangle zone, int l, int h)
    {
        var ecran = Natif.GetDC(IntPtr.Zero);
        if (ecran == IntPtr.Zero) return null;
        var memoire = Natif.CreateCompatibleDC(ecran);
        try
        {
            var bmi = new Natif.BITMAPINFOHEADER { biSize = Marshal.SizeOf<Natif.BITMAPINFOHEADER>(), biWidth = l, biHeight = -h, biPlanes = 1, biBitCount = 32 };
            var dib = Natif.CreateDIBSection(memoire, ref bmi, 0, out var bits, IntPtr.Zero, 0);
            if (dib == IntPtr.Zero) return null;
            var ancien = Natif.SelectObject(memoire, dib);
            try
            {
                bool ok;
                if (l == zone.Width && h == zone.Height) ok = Natif.BitBlt(memoire, 0, 0, l, h, ecran, zone.Left, zone.Top, Natif.SRCCOPY);
                else
                {
                    // Une moyenne des pixels, et non un pixel sur dix : un chiffre tapé doit changer la vignette.
                    Natif.SetStretchBltMode(memoire, Natif.HALFTONE);
                    Natif.SetBrushOrgEx(memoire, 0, 0, IntPtr.Zero);
                    ok = Natif.StretchBlt(memoire, 0, 0, l, h, ecran, zone.Left, zone.Top, zone.Width, zone.Height, Natif.SRCCOPY);
                }
                if (!ok) return null;
                var p = new byte[l * h * 4];
                Marshal.Copy(bits, p, 0, p.Length);
                return new Image(l, h, p);
            }
            finally
            {
                Natif.SelectObject(memoire, ancien);
                Natif.DeleteObject(dib);
            }
        }
        finally
        {
            Natif.DeleteDC(memoire);
            Natif.ReleaseDC(IntPtr.Zero, ecran);
        }
    }

    /// <summary>Niveaux de gris, une case par pixel.</summary>
    public static byte[] Gris(Image i)
    {
        var g = new byte[i.Largeur * i.Hauteur];
        var p = i.Pixels;
        for (int k = 0, o = 0; k < g.Length; k++, o += 4) g[k] = (byte)((p[o] * 29 + p[o + 1] * 150 + p[o + 2] * 77) >> 8);
        return g;
    }
}
