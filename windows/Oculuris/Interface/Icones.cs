using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Oculuris;

/// <summary>Le logo d'Oculuris, repris des fichiers SVG du dépôt (logos/), dessiné à la taille voulue.</summary>
public static class Icones
{
    // logos/barre-de-menus.svg : la loupe et le S, pour la zone de notification.
    private const string Anneau = "M-70 0A70 70 0 1 1 70 0A70 70 0 1 1 -70 0ZM-51 0A51 51 0 1 0 51 0A51 51 0 1 0 -51 0Z";
    private const string Serpent = "M99.02 52.83Q102.89 57.45 102.49 62.95Q102.08 68.45 97.46 72.32Q93.64 75.53 89.03 75.05Q84.42 74.57 77.57 70.29Q70.26 66.1 66.31 65.76Q62.35 65.41 58.37 68.75Q53.11 73.16 52.68 78.96Q52.25 84.75 56.79 90.16Q60.8 94.94 66.56 96.62Q72.31 98.31 78.31 98.02Q84.32 97.74 94.48 96.26Q106.75 94.38 114.96 94.14Q123.17 93.9 131.68 96.94Q140.2 99.97 147.15 108.25Q154.77 117.33 155.79 127.6Q156.81 137.87 151.01 148.43Q163.81 147.19 174.11 150.09Q184.41 152.98 192.56 162.69Q203.65 175.91 200.95 190.8Q198.25 205.69 182.32 219.06Q173.08 226.81 163.75 230.57Q154.42 234.33 146.74 233.58Q139.05 232.83 134.51 227.42Q130.63 222.8 131.12 217.23Q131.61 211.67 136.23 207.79Q139.89 204.72 144.35 205.18Q148.81 205.65 155.96 209.96Q162.95 214.41 167.38 214.36Q171.81 214.3 176.59 210.29Q181.37 206.28 181.57 199.73Q181.78 193.18 176.97 187.45Q171.09 180.44 162.15 179.66Q153.22 178.88 138.13 180.95Q125.73 182.67 117.52 182.91Q109.31 183.15 100.94 180.14Q92.57 177.12 86.02 169.31Q78.27 160.07 78.01 149.57Q77.75 139.07 84.74 128.32Q70.58 129.89 59.81 127.39Q49.03 124.9 40.61 114.87Q30.19 102.44 32.96 88.45Q35.74 74.45 51.18 61.48Q60.42 53.73 69.83 49.91Q79.24 46.08 86.93 46.83Q94.61 47.57 99.02 52.83ZM101.77 125.97Q94.99 136.01 102.07 144.45Q107.15 150.5 114.82 151.39Q122.49 152.28 134.6 150.54Q136.31 146.11 135.6 141.55Q134.9 136.99 131.55 133.01Q126.88 127.43 119.68 126.14Q112.49 124.85 101.77 125.97Z";

    // logos/icone-app.svg : le même dessin, un peu incliné, sur un carré blanc arrondi.
    private const string AnneauApp = "M-78 0A78 78 0 1 1 78 0A78 78 0 1 1 -78 0ZM-58 0A58 67 0 1 0 58 0A58 67 0 1 0 -58 0Z";
    private const string SerpentApp = "M97.43 60.15Q100.75 64.12 100.41 68.84Q100.06 73.56 96.09 76.89Q92.81 79.64 88.85 79.23Q84.9 78.82 79.01 75.14Q72.74 71.55 69.34 71.25Q65.95 70.96 62.53 73.83Q58.02 77.61 57.65 82.58Q57.27 87.56 61.17 92.2Q64.62 96.31 69.56 97.75Q74.5 99.2 79.65 98.95Q84.81 98.71 93.53 97.44Q104.06 95.83 111.11 95.62Q118.16 95.42 125.47 98.02Q132.78 100.62 138.75 107.73Q145.29 115.53 146.17 124.35Q147.04 133.17 142.07 142.23Q153.06 141.17 161.9 143.65Q170.74 146.14 177.74 154.48Q187.26 165.83 184.94 178.61Q182.62 191.39 168.94 202.87Q161.01 209.52 153 212.75Q144.99 215.98 138.4 215.33Q131.8 214.69 127.9 210.05Q124.57 206.08 124.99 201.3Q125.41 196.52 129.37 193.2Q132.52 190.56 136.35 190.96Q140.18 191.35 146.31 195.06Q152.32 198.88 156.12 198.83Q159.93 198.78 164.03 195.34Q168.13 191.9 168.3 186.28Q168.48 180.65 164.35 175.73Q159.3 169.71 151.63 169.04Q143.96 168.37 131.01 170.15Q120.36 171.63 113.31 171.84Q106.26 172.04 99.08 169.45Q91.89 166.86 86.27 160.16Q79.62 152.23 79.39 143.21Q79.17 134.2 85.17 124.97Q73.01 126.31 63.76 124.17Q54.51 122.03 47.28 113.42Q38.33 102.75 40.71 90.73Q43.1 78.71 56.36 67.58Q64.29 60.93 72.37 57.65Q80.45 54.36 87.05 55Q93.64 55.64 97.43 60.15ZM99.79 122.95Q93.97 131.56 100.05 138.81Q104.41 144.01 110.99 144.77Q117.58 145.54 127.97 144.04Q129.44 140.24 128.84 136.32Q128.23 132.41 125.36 128.99Q121.35 124.2 115.17 123.09Q109 121.98 99.79 122.95Z";

    private static Geometry Lire(string d) { var g = Geometry.Parse(d); g.Freeze(); return g; }

    /// <summary>Le dessin de la zone de notification, dans le repère du SVG (viewBox -95.37 -79.12 322.24 322.24).</summary>
    public static DrawingGroup Symbole(Color couleur)
    {
        var pinceau = new SolidColorBrush(couleur);
        pinceau.Freeze();
        var g = new DrawingGroup();
        g.Children.Add(new GeometryDrawing(pinceau, null, Lire(Anneau)));
        var manche = new RectangleGeometry(new Rect(-11, 66, 22, 19), 2, 2) { Transform = new RotateTransform(-40) };
        g.Children.Add(new GeometryDrawing(pinceau, null, manche));
        g.Children.Add(new GeometryDrawing(pinceau, null, Lire(Serpent)));
        // Cadre invisible : garde le repère du SVG quelle que soit l'étendue du dessin.
        g.Children.Add(new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(new Rect(-95.37, -79.12, 322.24, 322.24))));
        g.Freeze();
        return g;
    }

    /// <summary>L'icône de l'application, dans un carré de 1024.</summary>
    public static DrawingGroup Application()
    {
        var noir = Brushes.Black;
        var g = new DrawingGroup();
        g.Children.Add(new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(new Rect(0, 0, 1024, 1024))));
        var bord = new Pen(new SolidColorBrush(Color.FromArgb(36, 0, 0, 0)), 4);
        g.Children.Add(new GeometryDrawing(Brushes.White, bord, new RectangleGeometry(new Rect(100, 100, 824, 824), 186, 186)));
        var dessin = new DrawingGroup { Transform = new TransformGroup { Children = { new ScaleTransform(2.0408, 2.0408), new TranslateTransform(402.82, 372.2) } } };
        var anneau = new GeometryGroup { FillRule = FillRule.EvenOdd, Transform = new RotateTransform(-25) };
        anneau.Children.Add(Lire(AnneauApp));
        dessin.Children.Add(new GeometryDrawing(noir, null, anneau));
        dessin.Children.Add(new GeometryDrawing(noir, null, new RectangleGeometry(new Rect(-11, 74, 22, 19), 2, 2) { Transform = new RotateTransform(-40) }));
        dessin.Children.Add(new GeometryDrawing(noir, null, Lire(SerpentApp)));
        var reflet = new Pen(noir, 7) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        dessin.Children.Add(new GeometryDrawing(null, reflet, Lire("M-37 -13A39 39 0 0 1 -13 -37")));
        g.Children.Add(dessin);
        g.Freeze();
        return g;
    }

    public static BitmapSource Rendre(Drawing d, int taille, double marge = 0)
    {
        var v = new DrawingVisual();
        using (var c = v.RenderOpen())
        {
            var b = d.Bounds;
            double echelle = (taille - 2 * marge) / Math.Max(b.Width, b.Height);
            c.PushTransform(new TranslateTransform(marge, marge));
            c.PushTransform(new ScaleTransform(echelle, echelle));
            c.PushTransform(new TranslateTransform(-b.X, -b.Y));
            c.DrawDrawing(d);
        }
        var r = new RenderTargetBitmap(taille, taille, 96, 96, PixelFormats.Pbgra32);
        r.Render(v);
        r.Freeze();
        return r;
    }

    public static byte[] Png(BitmapSource b)
    {
        var e = new PngBitmapEncoder();
        e.Frames.Add(BitmapFrame.Create(b));
        using var m = new MemoryStream();
        e.Save(m);
        return m.ToArray();
    }

    /// <summary>Fichier .ico fait de plusieurs images PNG.</summary>
    public static byte[] Ico(params BitmapSource[] images)
    {
        using var m = new MemoryStream();
        using var w = new BinaryWriter(m);
        w.Write((short)0);
        w.Write((short)1);
        w.Write((short)images.Length);
        var donnees = Array.ConvertAll(images, Png);
        int position = 6 + 16 * images.Length;
        for (int i = 0; i < images.Length; i++)
        {
            int t = images[i].PixelWidth;
            w.Write((byte)(t >= 256 ? 0 : t));
            w.Write((byte)(t >= 256 ? 0 : t));
            w.Write((byte)0);
            w.Write((byte)0);
            w.Write((short)1);
            w.Write((short)32);
            w.Write(donnees[i].Length);
            w.Write(position);
            position += donnees[i].Length;
        }
        foreach (var d in donnees) w.Write(d);
        return m.ToArray();
    }

    /// <summary>Icône de la zone de notification, noire ou blanche selon la barre des tâches.</summary>
    public static System.Drawing.Icon Notification(bool clair, bool estompee)
    {
        var couleur = clair ? Color.FromArgb(estompee ? (byte)110 : (byte)255, 0, 0, 0) : Color.FromArgb(estompee ? (byte)120 : (byte)255, 255, 255, 255);
        double dpi = Ecrans.EchellePrincipale;
        int taille = (int)Math.Round(16 * dpi);
        var image = Rendre(Symbole(couleur), Math.Max(16, taille));
        using var m = new MemoryStream(Ico(image));
        return new System.Drawing.Icon(m);
    }
}
