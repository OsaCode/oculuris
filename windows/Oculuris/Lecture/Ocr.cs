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
                    texte.Append(mot.Text);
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
                l.Texte = texte.ToString();
                l.Cadre = cadre;
                r.Add(l);
            }
        }
        return r;
    }
}
