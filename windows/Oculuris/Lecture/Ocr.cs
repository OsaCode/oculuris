using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading.Tasks;
using System.Windows;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;

namespace Oculuris;

/// <summary>Une ligne de texte lue à l'écran. Elle est gardée tant que l'image n'y change pas.
/// Cadres en fractions de l'écran, origine en bas à gauche, comme sur Mac.</summary>
public sealed class LigneLue
{
    public string Texte = "";
    public Rect Zone, Cadre;
    /// <summary>Chaque mot : sa place dans le texte et son cadre.</summary>
    public List<(int debut, int fin, Rect cadre)> Mots = new();

    /// <summary>Cadre d'une partie du texte : l'union des mots qu'elle touche.</summary>
    public Rect? CadreDe(int debut, int fin)
    {
        Rect? r = null;
        foreach (var m in Mots)
        {
            if (m.fin <= debut || m.debut >= fin) continue;
            var c = m.cadre;
            // Un mot n'est retenu qu'en partie : son cadre est coupé en proportion.
            int n = Math.Max(1, m.fin - m.debut);
            double a = Math.Max(0, debut - m.debut) / (double)n, b = Math.Max(0, m.fin - fin) / (double)n;
            c = new Rect(c.X + c.Width * a, c.Y, Math.Max(c.Width * (1 - a - b), 0.0001), c.Height);
            if (r is { } x) { x.Union(c); r = x; } else r = c;
        }
        return r;
    }
}

/// <summary>Reconnaissance du texte par Windows, sur ce PC, sans connexion.</summary>
public static class Ocr
{
    private static OcrEngine? moteur;
    private static readonly object verrou = new();

    public static OcrEngine? Moteur
    {
        get
        {
            lock (verrou)
            {
                if (moteur != null) return moteur;
                foreach (var langue in new[] { "fr-FR", "fr" })
                {
                    try { moteur = OcrEngine.TryCreateFromLanguage(new Windows.Globalization.Language(langue)); } catch { }
                    if (moteur != null) return moteur;
                }
                return moteur = OcrEngine.TryCreateFromUserProfileLanguages();
            }
        }
    }

    /// <summary>Vrai si la langue française est installée pour la reconnaissance de texte.</summary>
    public static bool Francais => Moteur?.RecognizerLanguage.LanguageTag.StartsWith("fr") == true;

    /// <summary>Lit une image. Les cadres rendus sont en fractions de l'image, origine en bas.</summary>
    public static async Task<List<LigneLue>> Lire(Image image)
    {
        var m = Moteur ?? throw new Erreur("la reconnaissance de texte de Windows n'est pas disponible");
        var r = new List<LigneLue>();
        int max = (int)OcrEngine.MaxImageDimension;
        // Windows refuse les images trop grandes : on les lit par bandes qui se chevauchent.
        var bandes = new List<(int y, int h, int garde0, int garde1)>();
        if (image.Hauteur <= max) bandes.Add((0, image.Hauteur, 0, image.Hauteur));
        else
        {
            int pas = max - 200;
            for (int y = 0; y < image.Hauteur; y += pas)
            {
                int h = Math.Min(max, image.Hauteur - y);
                bandes.Add((y, h, y == 0 ? 0 : y + 100, y + h >= image.Hauteur ? image.Hauteur : y + h - 100));
                if (y + h >= image.Hauteur) break;
            }
        }
        foreach (var (y, h, garde0, garde1) in bandes)
        {
            var morceau = bandes.Count == 1 ? image : image.Rogner(0, y, image.Largeur, h)!;
            double reduction = morceau.Largeur > max ? (double)max / morceau.Largeur : 1;
            if (reduction < 1) morceau = morceau.Redimensionner(max, Math.Max(1, (int)(morceau.Hauteur * reduction)));
            using var bitmap = SoftwareBitmap.CreateCopyFromBuffer(morceau.Pixels.AsBuffer(), BitmapPixelFormat.Bgra8, morceau.Largeur, morceau.Hauteur, BitmapAlphaMode.Ignore);
            var resultat = await m.RecognizeAsync(bitmap);
            foreach (var ligne in resultat.Lines)
            {
                var l = new LigneLue();
                var texte = new System.Text.StringBuilder();
                Rect? union = null;
                foreach (var mot in ligne.Words)
                {
                    if (texte.Length > 0) texte.Append(' ');
                    int debut = texte.Length;
                    texte.Append(Corriger(Zeros(mot.Text, morceau, mot.BoundingRect)));
                    var b = mot.BoundingRect;
                    // Pixels de la bande → pixels de l'image entière.
                    double x0 = b.X / reduction, y0 = b.Y / reduction + y, w = b.Width / reduction, hh = b.Height / reduction;
                    var c = new Rect(x0 / image.Largeur, 1 - (y0 + hh) / image.Hauteur, w / image.Largeur, hh / image.Hauteur);
                    l.Mots.Add((debut, texte.Length, c));
                    if (union is { } u) { u.Union(c); union = u; } else union = c;
                }
                if (union is not { } cadre || texte.Length == 0) continue;
                // Une ligne coupée par le bord d'une bande est lue en entier dans la bande voisine.
                double milieu = (1 - (cadre.Y + cadre.Height / 2)) * image.Hauteur;
                if (milieu < garde0 || milieu >= garde1) continue;
                l.Texte = CorrigerLigne(texte.ToString());
                l.Cadre = cadre;
                r.Add(l);
            }
        }
        return r;
    }

    /// <summary>Les trous du chiffre (le fond qu'il enferme) : un zéro pointé en a un seul, autour du point ; un zéro barré deux, l'un
    /// en haut à gauche et en bas à droite de la barre ; un 8 deux, l'un au-dessus de l'autre ; un 2 aucun.</summary>
    private static bool EstZero(int a, int b, int y0, int y1, Func<int, int, bool> encre)
    {
        int w = b - a, h = y1 - y0;
        var vu = new bool[w * h];
        var trous = new List<(double x, double y, int aire, bool point)>();
        var pile = new Stack<int>();
        for (int depart = 0; depart < w * h; depart++)
        {
            if (vu[depart] || encre(a + depart % w, y0 + depart / w)) continue;
            bool bord = false;
            long sx = 0, sy = 0;
            int aire = 0, minX = w, maxX = 0, minY = h, maxY = 0;
            vu[depart] = true;
            pile.Push(depart);
            while (pile.Count > 0)
            {
                int k = pile.Pop(), x = k % w, y = k / w;
                aire++; sx += x; sy += y;
                minX = Math.Min(minX, x); maxX = Math.Max(maxX, x); minY = Math.Min(minY, y); maxY = Math.Max(maxY, y);
                if (x == 0 || y == 0 || x == w - 1 || y == h - 1) bord = true;
                foreach (var (nx, ny) in new[] { (x - 1, y), (x + 1, y), (x, y - 1), (x, y + 1) })
                {
                    if (nx < 0 || ny < 0 || nx >= w || ny >= h) continue;
                    int q = ny * w + nx;
                    if (vu[q] || encre(a + nx, y0 + ny)) continue;
                    vu[q] = true;
                    pile.Push(q);
                }
            }
            if (bord || aire < 2 || aire * 30 < w * h) continue;
            // Un point au centre du trou : de l'encre au milieu de son cadre.
            int cx = (minX + maxX) / 2, cy = (minY + maxY) / 2;
            bool point = maxX - minX >= 2 && maxY - minY >= 2 && encre(a + cx, y0 + cy);
            trous.Add((sx / (double)aire / w, sy / (double)aire / h, aire, point));
        }
        bool zero = trous.Count == 1 ? trous[0].point
            : trous.Count == 2 && Barre(trous[0].y < trous[1].y ? (trous[0], trous[1]) : (trous[1], trous[0]));
        // La barre d'un zéro monte vers la droite : le trou du haut est à gauche, celui du bas à droite. Les trous d'un 8 sont l'un sous l'autre,
        // ou, en italique, celui du haut à droite.
        static bool Barre(((double x, double y, int, bool) haut, (double x, double y, int, bool) bas) t) => t.bas.y - t.haut.y > 0.12 && t.bas.x - t.haut.x > 0.08;
        return zero;
    }

    /// <summary>Le zéro pointé ou barré (Consolas, la police du Bloc-notes ; Cascadia) est souvent lu « 8 » ou « 2 » : « 1240 » devient « 1248 », « 2022 » « 2822 ».
    /// Chaque signe du nombre est isolé d'après ses taches d'encre, puis on regarde les trous de ceux qui ont été lus 8 ou 2 (voir EstZero).</summary>
    internal static string Zeros(string mot, Image image, Windows.Foundation.Rect cadre)
    {
        int n = mot.Length;
        if (n < 2 || n > 12 || !mot.All(c => char.IsAsciiDigit(c) || c is '.' or ',' or '-' or '/') || !char.IsAsciiDigit(mot[0]) || !mot.Any(c => c is '8' or '2')) return mot;
        int x0 = Math.Max(0, (int)cadre.X), y0 = Math.Max(0, (int)cadre.Y);
        int x1 = Math.Min(image.Largeur, (int)Math.Ceiling(cadre.X + cadre.Width)), y1 = Math.Min(image.Hauteur, (int)Math.Ceiling(cadre.Y + cadre.Height));
        int h = y1 - y0;
        if (h < 7) return mot;
        var p = image.Pixels;
        int Gris(int x, int y) { int o = (y * image.Largeur + x) * 4; return (p[o] * 29 + p[o + 1] * 150 + p[o + 2] * 77) >> 8; }
        // Le fond est la teinte du bord du cadre ; l'encre, ce qui s'en écarte franchement (texte sombre ou clair).
        var bord = new List<int>();
        for (int x = x0; x < x1; x++) { bord.Add(Gris(x, y0)); bord.Add(Gris(x, y1 - 1)); }
        bord.Sort();
        int fond = bord[bord.Count / 2], ecartMax = 0;
        for (int y = y0; y < y1; y++) for (int x = x0; x < x1; x++) ecartMax = Math.Max(ecartMax, Math.Abs(Gris(x, y) - fond));
        if (ecartMax < 60) return mot;
        // Chaque signe est un ensemble de taches d'encre : on les étiquette, puis on regroupe celles qui se superposent (le point dans le zéro).
        int w = x1 - x0;
        var tache = new int[w * h];
        var cadres = new List<(int minX, int maxX, int minY, int maxY)>();
        var pile = new Stack<int>();
        for (int k = 0; k < w * h; k++)
        {
            if (tache[k] != 0 || Math.Abs(Gris(x0 + k % w, y0 + k / w) - fond) <= ecartMax / 2) continue;
            int id = cadres.Count + 1, minX = w, maxX = 0, minY = h, maxY = 0;
            tache[k] = id;
            pile.Push(k);
            while (pile.Count > 0)
            {
                int q = pile.Pop(), x = q % w, y = q / w;
                minX = Math.Min(minX, x); maxX = Math.Max(maxX, x); minY = Math.Min(minY, y); maxY = Math.Max(maxY, y);
                for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int nx = x + dx, ny = y + dy;
                        if (nx < 0 || ny < 0 || nx >= w || ny >= h) continue;
                        int s = ny * w + nx;
                        if (tache[s] != 0 || Math.Abs(Gris(x0 + nx, y0 + ny) - fond) <= ecartMax / 2) continue;
                        tache[s] = id;
                        pile.Push(s);
                    }
            }
            cadres.Add((minX, maxX, minY, maxY));
        }
        var signes = new List<(int minX, int maxX, int minY, int maxY, HashSet<int> ids)>();
        foreach (var id in Enumerable.Range(1, cadres.Count).OrderBy(i => cadres[i - 1].minX))
        {
            var c = cadres[id - 1];
            int dernier = signes.Count - 1;
            if (dernier >= 0)
            {
                var s = signes[dernier];
                int commun = Math.Min(s.maxX, c.maxX) - Math.Max(s.minX, c.minX) + 1;
                if (commun * 2 > Math.Min(s.maxX - s.minX, c.maxX - c.minX) + 1)
                {
                    s.ids.Add(id);
                    signes[dernier] = (Math.Min(s.minX, c.minX), Math.Max(s.maxX, c.maxX), Math.Min(s.minY, c.minY), Math.Max(s.maxY, c.maxY), s.ids);
                    continue;
                }
            }
            signes.Add((c.minX, c.maxX, c.minY, c.maxY, new HashSet<int> { id }));
        }
        // Les signes ne correspondent pas un à un aux caractères lus : on ne touche à rien.
        if (signes.Count != n) return mot;
        var r = mot.ToCharArray();
        for (int i = 0; i < n; i++)
        {
            if (r[i] is not ('8' or '2')) continue;
            var s = signes[i];
            if (s.maxY - s.minY < 6 || s.maxX - s.minX < 3) continue;
            if (EstZero(s.minX, s.maxX + 1, s.minY, s.maxY + 1, (x, y) => s.ids.Contains(tache[y * w + x]))) r[i] = '0';
        }
        return new string(r);
    }

    private static readonly System.Text.RegularExpressions.Regex zeroFinal = new(@"^(\d{2,})[aoOøØQD@](?=[,.;:)]?$)", System.Text.RegularExpressions.RegexOptions.Compiled);

    /// <summary>Le zéro barré ou pointé de certaines polices (Consolas, celle du Bloc-notes) est parfois lu « a », « @ » ou « o » : « 124a » est « 1240 ».
    /// Aucun numéro d'article ou de pourvoi ne s'écrit ainsi, collé à une lettre.</summary>
    public static string Corriger(string mot) => zeroFinal.Replace(mot, "${1}0");

    private static readonly System.Text.RegularExpressions.Regex zeroApresArticle = new(@"(?<=\b(?:[Aa]rt(?:icle)?s?\.?)\s+(?:[LRDA]\.?\s*)?\d[\d-]*\d)[eêéè](?=[\s,.;:)]|$)", System.Text.RegularExpressions.RegexOptions.Compiled);

    /// <summary>Le même zéro lu « e » ou « ê », corrigé seulement juste après « article » ou « art. » : ailleurs, « 2e » est souvent voulu.
    /// Le remplacement garde la longueur du texte, donc la place des mots.</summary>
    public static string CorrigerLigne(string ligne) => zeroApresArticle.Replace(ligne, "0");
}
