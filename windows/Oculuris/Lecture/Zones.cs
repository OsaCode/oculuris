using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;

namespace Oculuris;

/// <summary>Ce qui a changé à l'écran depuis la dernière lecture, par carreaux de quelques cases, pour ne relire que ces endroits.</summary>
public sealed class Carreaux
{
    public const int Cote = 8;
    public readonly int Largeur, Hauteur, Colonnes, Rangees;
    /// <summary>Nombre de cases changées depuis la dernière lecture, par carreau.</summary>
    public readonly int[] Changees;
    /// <summary>Carreaux encore en mouvement entre les deux dernières vignettes.</summary>
    public readonly bool[] Mobiles;

    private Carreaux(int largeur, int hauteur, int[] c, bool[] m)
    {
        Largeur = largeur; Hauteur = hauteur;
        Colonnes = (largeur + Cote - 1) / Cote;
        Rangees = (hauteur + Cote - 1) / Cote;
        Changees = c; Mobiles = m;
    }

    public static Carreaux? Creer(byte[] grille, byte[] lue, byte[] precedente, int largeur, int seuil = 14)
    {
        if (largeur <= 0 || grille.Length == 0 || grille.Length != lue.Length || grille.Length % largeur != 0) return null;
        int hauteur = grille.Length / largeur;
        int colonnes = (largeur + Cote - 1) / Cote, rangees = (hauteur + Cote - 1) / Cote;
        var c = new int[colonnes * rangees];
        var m = new bool[colonnes * rangees];
        bool comparable = precedente.Length == grille.Length;
        for (int y = 0; y < hauteur; y++)
            for (int x = 0; x < largeur; x++)
            {
                int i = y * largeur + x, k = y / Cote * colonnes + x / Cote;
                if (Math.Abs(grille[i] - lue[i]) > seuil) c[k]++;
                if (comparable && Math.Abs(grille[i] - precedente[i]) > seuil) m[k] = true;
            }
        return new Carreaux(largeur, hauteur, c, m);
    }

    /// <summary>Carreaux à relire maintenant. Ce qui bouge depuis longtemps (une vidéo) attend, sauf si <paramref name="mouvant"/> ;
    /// une page qui défile aussi. Une ligne en cours de frappe est lue tout de suite.</summary>
    public HashSet<int> Choisir(int[] agitation, bool mouvant)
    {
        bool defile = Mobiles.Count(x => x) * 5 > Mobiles.Length;
        if (defile && !mouvant) return new();
        return Enumerable.Range(0, Changees.Length).Where(k => Changees[k] > 0 && (mouvant || !Mobiles[k] || agitation[k] < 10)).ToHashSet();
    }

    public int Carreau(int case_) => case_ / Largeur / Cote * Colonnes + case_ % Largeur / Cote;

    private static Rect Union(Rect a, Rect b) { a.Union(b); return a; }
    private static bool Touche(Rect a, Rect b) => a.Left < b.Right && b.Left < a.Right && a.Top < b.Bottom && b.Top < a.Bottom;

    /// <summary>Zones à relire, en fractions de l'écran comptées depuis le bas. Une zone ne coupe jamais une ligne connue.
    /// null : il y a trop à relire, autant lire l'écran entier.</summary>
    public List<Rect>? Zones(HashSet<int> choisis, List<Rect> lignes)
    {
        var reste = new HashSet<int>(choisis);
        var zones = new List<Rect>();
        while (reste.Count > 0)
        {
            int depart = reste.First();
            reste.Remove(depart);
            var pile = new Stack<int>();
            pile.Push(depart);
            int x0 = int.MaxValue, x1 = 0, y0 = int.MaxValue, y1 = 0;
            while (pile.Count > 0)
            {
                int k = pile.Pop();
                int x = k % Colonnes, y = k / Colonnes;
                (x0, x1, y0, y1) = (Math.Min(x0, x), Math.Max(x1, x), Math.Min(y0, y), Math.Max(y1, y));
                for (int v = Math.Max(0, y - 1); v <= Math.Min(Rangees - 1, y + 1); v++)
                    for (int u = Math.Max(0, x - 1); u <= Math.Min(Colonnes - 1, x + 1); u++)
                        if (reste.Remove(v * Colonnes + u)) pile.Push(v * Colonnes + u);
            }
            // Un carreau de marge : le texte nouveau peut dépasser un peu.
            double l = Largeur, h = Hauteur, c = Cote;
            double gauche = Math.Max(0, (x0 - 1) * c / l), droite = Math.Min(1, (x1 + 2) * c / l);
            double haut = Math.Max(0, (y0 - 1) * c / h), bas = Math.Min(1, (y1 + 2) * c / h);
            zones.Add(new Rect(gauche, 1 - bas, droite - gauche, bas - haut));
        }
        var ecran = new Rect(0, 0, 1, 1);
        // Le bord d'une ligne voisine ne compte pas, sinon les zones s'étendraient de ligne en ligne.
        var coeurs = lignes.Select(r => new Rect(r.X, r.Y + r.Height * 0.25, r.Width, r.Height * 0.5)).ToList();
        // Avec les arrondis, une zone agrandie jusqu'au bord d'une ligne peut sembler ne pas la contenir : sans marge, le calcul ne finirait jamais.
        static bool Contient(Rect z, Rect l)
        {
            const double e = 1e-6;
            return l.Left >= z.Left - e && l.Top >= z.Top - e && l.Right <= z.Right + e && l.Bottom <= z.Bottom + e;
        }
        bool bouge = true;
        int tours = 0;
        while (bouge)
        {
            bouge = false;
            // Par sécurité : au pire, l'écran entier est relu.
            if (++tours > 50) return null;
            for (int i = 0; i < zones.Count; i++)
                for (int j = 0; j < lignes.Count; j++)
                {
                    if (!Touche(zones[i], coeurs[j])) continue;
                    var ligne = lignes[j];
                    var entiere = new Rect(ligne.X - ligne.Height * 0.2, ligne.Y - ligne.Height * 0.2, ligne.Width + ligne.Height * 0.4, ligne.Height * 1.4);
                    entiere.Intersect(ecran);
                    if (entiere.IsEmpty || Contient(zones[i], entiere)) continue;
                    zones[i] = Union(zones[i], entiere);
                    bouge = true;
                }
            var fusion = new List<Rect>();
            foreach (var z in zones)
            {
                int k = fusion.FindIndex(f => Touche(f, z));
                if (k >= 0) { fusion[k] = Union(fusion[k], z); bouge = true; } else fusion.Add(z);
            }
            zones = fusion;
            if (zones.Sum(z => z.Width * z.Height) > 0.5) return null;
        }
        return zones.Count > 8 ? null : zones;
    }

    /// <summary>Cases de la vignette couvertes par ces zones, avec la même origine que la vignette, en haut.</summary>
    public bool DansZone(int case_, List<Rect> zones)
    {
        var p = new Point((case_ % Largeur + 0.5) / Largeur, 1 - (case_ / Largeur + 0.5) / Hauteur);
        return zones.Any(z => z.Contains(p));
    }
}

/// <summary>À quelle vitesse regarder l'écran, selon que l'on s'en sert ou non. <c>geste</c> : secondes depuis la dernière action de l'utilisateur.</summary>
public readonly record struct Rythme(bool Econome)
{
    public static bool EconomeChoisi
    {
        get => Preferences.Booleen("economieEnergie", false);
        set => Preferences.Ecrire("economieEnergie", value);
    }

    /// <summary>Suit aussi l'économiseur d'énergie de Windows.</summary>
    public static Rythme Actuel
    {
        get
        {
            bool systeme = false;
            try { systeme = Windows.System.Power.PowerManager.EnergySaverStatus == Windows.System.Power.EnergySaverStatus.On; } catch { }
            return new Rythme(EconomeChoisi || systeme);
        }
    }

    /// <summary>Secondes entre deux vignettes.</summary>
    public double Vignettes(double geste) => Econome ? (geste < 10 ? 0.8 : 3) : geste < 10 ? 0.4 : geste < 60 ? 1 : 2;
    /// <summary>Secondes au moins entre deux lectures. <paramref name="inutiles"/> : lectures de suite qui n'ont rien changé aux loupes.</summary>
    public double Lectures(double geste, int inutiles)
    {
        double b = Econome ? 2.5 : 1;
        // Pendant la frappe, la ligne modifiée est lue presque en direct : c'est une toute petite partie de l'écran.
        return geste < 3 ? (Econome ? 2 : 0.35) : Math.Min(Econome ? 30 : 16, b * (1 << Math.Min(inutiles, 5)));
    }
    /// <summary>Secondes au moins entre deux lectures de l'écran entier.</summary>
    public double Entieres => Econome ? 2.5 : 1;
    /// <summary>Attente avant la prochaine lecture : relire de grandes parties n'occupe jamais plus d'un tiers du temps.</summary>
    public double Attente(double geste, int inutiles, double part, double duree) =>
        part > 0.2 ? Math.Max(Entieres, Math.Min(duree * 2, 4)) : Math.Max(Lectures(geste, inutiles), Math.Min(Entieres, 0.35 + part * 3));
    /// <summary>Cases changées à partir desquelles une lecture vaut la peine. Un chiffre tapé n'en change que quelques-unes.</summary>
    public int Minimum(double geste) => geste < 5 ? 2 : 8;
    /// <summary>Secondes au moins entre deux lectures d'un endroit qui bouge sans arrêt, comme une vidéo.</summary>
    public double Mouvant(double geste) => Econome ? 20 : 8;
}
