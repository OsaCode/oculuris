using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;

namespace Oculuris;

public sealed record Trouvaille
{
    public Reference Reference { get; init; } = new();
    /// <summary>Coin haut droit de la mention, en pixels physiques du bureau (origine en haut à gauche de l'écran principal).</summary>
    public Point Point { get; init; }
    /// <summary>Échelle de l'écran où elle a été lue (1,5 à 150 %).</summary>
    public double Echelle { get; init; } = 1;
    /// <summary>Hauteur de la ligne lue, en pixels physiques.</summary>
    public double HauteurLigne { get; init; }
    /// <summary>Cases de la vignette couvertes par la mention.</summary>
    public List<int> Cases { get; init; } = new();
    /// <summary>Petite image de la mention, gardée en mémoire tant que la loupe est affichée.</summary>
    public Image? Vignette { get; init; }
    /// <summary>Nombre de lectures de suite qui ne l'ont pas retrouvée, alors que l'image n'a pas changé à cet endroit.</summary>
    public int Absences { get; init; }
}

/// <summary>Une partie du bureau : un écran.</summary>
public sealed record Ecran(string Id, System.Drawing.Rectangle Cadre, double Echelle);

/// <summary>Regarde les écrans, repère les références et signale où poser les loupes. Ses méthodes s'appellent depuis le fil de l'interface.</summary>
public sealed class Guetteur
{
    private sealed class Etat
    {
        public byte[] Precedente = Array.Empty<byte>();
        public byte[] Lue = Array.Empty<byte>();
        public DateTime DerniereLecture = DateTime.MinValue;
        public List<Trouvaille> Trouvailles = new();
        /// <summary>Loupes retirées depuis peu parce que l'image a changé sous elles (un curseur qui clignote à côté, par exemple) :
        /// relues au même endroit, elles reprennent leur place exacte au lieu de sautiller de quelques pixels.</summary>
        public List<(Trouvaille t, DateTime quand)> Retirees = new();
        public List<LigneLue> Lignes = new();
        public DateTime LectureMouvante = DateTime.MinValue;
        public DateTime LectureEntiere = DateTime.MinValue;
        /// <summary>Lectures de suite qui n'ont rien changé aux loupes.</summary>
        public int Inutiles;
        public double Duree;
        /// <summary>Vignettes de suite où chaque carreau a bougé.</summary>
        public int[] Agitation = Array.Empty<int>();
    }

    /// <summary>Deux lectures d'un même texte immobile donnent des cadres un peu différents : une loupe déjà posée garde sa place, pour ne pas trembler.</summary>
    public static List<Trouvaille> Stabiliser(List<Trouvaille> nouvelles, List<Trouvaille> anciennes)
    {
        var libres = anciennes.ToList();
        return nouvelles.Select(n =>
        {
            double Ecart(Trouvaille a) => Math.Abs(a.Point.X - n.Point.X) + Math.Abs(a.Point.Y - n.Point.Y);
            var proches = libres.Where(a => a.Reference.Cle == n.Reference.Cle && Math.Abs(a.Point.X - n.Point.X) < 12 * n.Echelle && Math.Abs(a.Point.Y - n.Point.Y) < 7 * n.Echelle).ToList();
            if (proches.Count == 0) return n;
            var a = proches.MinBy(Ecart)!;
            libres.Remove(a);
            return n with { Point = a.Point, Cases = a.Cases };
        }).ToList();
    }

    private readonly Detecteur detecteur;
    private readonly Dictionary<string, Etat> etats = new();
    private List<Ecran> ecrans = new();
    private DateTime ecransDu = DateTime.MinValue;
    private CancellationTokenSource? tache;
    private const int largeur = 320;

    public string CodeParDefaut = "";
    public Action<List<Trouvaille>>? QuandChange;
    public Action<Exception>? QuandErreur;

    public Guetteur(Detecteur d) { detecteur = d; }

    public bool Actif => tache != null;

    public async void Demarrer()
    {
        if (tache != null) return;
        etats.Clear();
        ecransDu = DateTime.MinValue;
        var jeton = (tache = new CancellationTokenSource()).Token;
        var dernier = DateTime.MinValue;
        while (!jeton.IsCancellationRequested)
        {
            try
            {
                // Tout ce qui serait lu pendant un défilement serait déjà faux : les loupes sont cachées, il suffit d'attendre.
                if (Reactivite.Active && DateTime.UtcNow < masqueJusqua)
                {
                    await Task.Delay(150, jeton);
                    continue;
                }
                double geste = Gestes.Depuis();
                var rythme = Rythme.Actuel;
                // Sans geste récent, l'écran est regardé moins souvent ; le premier geste rend aussitôt la cadence normale.
                if (!(geste < 0.5 || (DateTime.UtcNow - dernier).TotalSeconds >= rythme.Vignettes(geste) - 0.05))
                {
                    await Task.Delay(400, jeton);
                    continue;
                }
                dernier = DateTime.UtcNow;
                try { await Tour(geste, rythme, jeton); }
                catch (OperationCanceledException) { throw; }
                catch (Exception e)
                {
                    if (!jeton.IsCancellationRequested) QuandErreur?.Invoke(e);
                    ecransDu = DateTime.MinValue;
                    await Task.Delay(3000, jeton);
                }
                await Task.Delay(rythme.Econome ? 800 : 400, jeton);
            }
            catch (OperationCanceledException) { break; }
        }
    }

    /// <summary>Un écran a été branché, retiré ou redimensionné.</summary>
    public void EcransChanges()
    {
        ecransDu = DateTime.MinValue;
        Miroir.Oublier();
    }

    public void Arreter()
    {
        tache?.Cancel();
        tache = null;
        etats.Clear();
        QuandChange?.Invoke(new());
    }

    // Masquage immédiat (voir Reactivite.cs)

    private DateTime masqueJusqua = DateTime.MinValue;
    private Rect? zoneMasquee;
    private DateTime dernierMouvement = DateTime.MinValue;
    private bool aReafficher;

    /// <summary>Un défilement vient d'avoir lieu, et ses loupes sont encore cachées.</summary>
    public bool MasquageEnCours => aReafficher && DateTime.UtcNow < masqueJusqua;

    /// <summary>Cache les loupes de cette zone (pixels du bureau), ou toutes, jusqu'à ce que le mouvement s'arrête.</summary>
    public void Masquer(Rect? zone)
    {
        if (!Actif) return;
        if (zone is { } z) { z.Inflate(4, 4); zoneMasquee = z; } else zoneMasquee = null;
        ProlongerMasquage();
        aReafficher = true;
        Publier();
    }

    public void ProlongerMasquage()
    {
        dernierMouvement = DateTime.UtcNow;
        masqueJusqua = dernierMouvement.AddSeconds(0.25);
    }

    /// <summary>Compare l'écran sans attendre le prochain tour, et retire les loupes dont le texte a bougé.</summary>
    public async void VerifierVite()
    {
        if (!Actif || CaptureUtilisateur.EnCours || FenetreVerre.Deplacee) return;
        foreach (var pause in new[] { 60, 200 })
        {
            await Task.Delay(pause);
            foreach (var ecran in ecrans)
            {
                int hauteur = Math.Max(1, largeur * ecran.Cadre.Height / Math.Max(1, ecran.Cadre.Width));
                var grille = await Task.Run(() => Capture.Grille(ecran.Cadre, largeur, hauteur));
                if (grille == null || !Actif || !etats.TryGetValue(ecran.Id, out var e)) continue;
                if (e.Lue.Length != grille.Length) continue;
                int avant = e.Trouvailles.Count;
                Retirer(e, grille);
                if (e.Trouvailles.Count != avant) Publier();
            }
        }
    }

    /// <summary>Une loupe disparaît dès que le texte sous elle a bougé.</summary>
    private static void Retirer(Etat e, byte[] grille)
    {
        // L'écran a changé de taille : les anciennes cases ne correspondent plus à rien.
        if (e.Lue.Length != grille.Length)
        {
            e.Trouvailles = new();
            e.Retirees.Clear();
            return;
        }
        var maintenant = DateTime.UtcNow;
        e.Retirees.RemoveAll(r => (maintenant - r.quand).TotalSeconds > 10);
        foreach (var t in e.Trouvailles.Where(t => t.Cases.Count(c => Math.Abs(grille[c] - e.Lue[c]) > 14) * 3 > t.Cases.Count).ToList())
        {
            e.Trouvailles.Remove(t);
            e.Retirees.Add((t, maintenant));
        }
    }

    /// <summary>Force une nouvelle lecture, par exemple après un changement de réglage.</summary>
    public void Relire() => etats.Clear();

    private void ActualiserEcrans()
    {
        ecrans = System.Windows.Forms.Screen.AllScreens.Select(s => new Ecran(s.DeviceName, s.Bounds, Natif.Echelle(s))).ToList();
        var presents = ecrans.Select(e => e.Id).ToHashSet();
        foreach (var k in etats.Keys.Where(k => !presents.Contains(k)).ToList()) etats.Remove(k);
        ecransDu = DateTime.UtcNow;
    }

    private async Task Tour(double geste, Rythme rythme, CancellationToken jeton)
    {
        if (CaptureUtilisateur.EnCours || FenetreVerre.Deplacee) return;
        var debutTour = DateTime.UtcNow;
        if ((DateTime.UtcNow - ecransDu).TotalSeconds > 60) ActualiserEcrans();
        foreach (var ecran in ecrans.ToList())
        {
            int hauteur = Math.Max(1, largeur * ecran.Cadre.Height / Math.Max(1, ecran.Cadre.Width));
            var grille = await Task.Run(() => Capture.Grille(ecran.Cadre, largeur, hauteur)) ?? throw new Erreur("capture de l'écran impossible");
            if (jeton.IsCancellationRequested) return;
            if (!etats.TryGetValue(ecran.Id, out var e)) etats[ecran.Id] = e = new Etat();
            int avant = e.Trouvailles.Count;

            Retirer(e, grille);
            var carreaux = Carreaux.Creer(grille, e.Lue, e.Precedente, largeur);
            e.Precedente = grille;
            var maintenant = DateTime.UtcNow;
            var choisis = new HashSet<int>();
            int cases = 0;
            bool mouvant = false;
            if (carreaux is { } c)
            {
                if (e.Agitation.Length != c.Mobiles.Length) e.Agitation = new int[c.Mobiles.Length];
                for (int k = 0; k < c.Mobiles.Length; k++) e.Agitation[k] = c.Mobiles[k] ? e.Agitation[k] + 1 : 0;
                mouvant = (maintenant - e.LectureMouvante).TotalSeconds > rythme.Mouvant(geste);
                choisis = c.Choisir(e.Agitation, mouvant);
                cases = choisis.Sum(k => c.Changees[k]);
                // Une mention gardée de mémoire est vite relue, pour être confirmée ou abandonnée.
                foreach (var t in e.Trouvailles.Where(t => t.Absences > 0))
                {
                    choisis.UnionWith(t.Cases.Select(c.Carreau));
                    cases += 8;
                }
            }
            if (e.Trouvailles.Count != avant) Publier();

            double part = carreaux is { } c2 ? (double)choisis.Count / Math.Max(1, c2.Changees.Length) : 1;
            bool nouveau = carreaux == null || cases >= rythme.Minimum(geste) || (e.Trouvailles.Count != avant && choisis.Count > 0);
            if (!(nouveau && (maintenant - e.DerniereLecture).TotalSeconds > rythme.Attente(geste, e.Inutiles, part, e.Duree))) continue;

            // Une lecture entière de temps en temps, pour ne pas laisser durer une erreur.
            bool entiere = (maintenant - e.LectureEntiere).TotalSeconds > 300;
            var zones = entiere ? null : carreaux?.Zones(choisis, e.Lignes.Select(l => l.Cadre).ToList());
            var debut = DateTime.UtcNow;
            var (lues, lignes) = await Lire(ecran, hauteur, zones, e.Lignes);
            if (jeton.IsCancellationRequested) return;
            // Un défilement pendant la lecture la rend fausse : on recommencera une fois l'écran calme.
            if (dernierMouvement > debut) continue;
            static HashSet<string> Marques(List<Trouvaille> l) => l.Select(t => $"{t.Reference.Cle} {(t.Cases.Count > 0 ? t.Cases[0] : 0)}").ToHashSet();
            var avantLecture = Marques(e.Trouvailles);
            e.Trouvailles = Stabiliser(Modele.Fusionner(e.Trouvailles, lues, t => t.Cases, t => t.Reference, t => t.Absences, (t, n) => t with { Absences = n }), e.Trouvailles.Concat(e.Retirees.Select(r => r.t)).ToList());
            e.Inutiles = Marques(e.Trouvailles).SetEquals(avantLecture) && geste >= 3 ? e.Inutiles + 1 : 0;
            e.Lignes = lignes;
            if (zones != null && carreaux is { } c3)
            {
                // Seul ce qui vient d'être relu est à jour ; le reste sera relu à son tour.
                for (int i = 0; i < grille.Length; i++) if (c3.DansZone(i, zones)) e.Lue[i] = grille[i];
            }
            else
            {
                e.Lue = grille;
                e.LectureEntiere = DateTime.UtcNow;
            }
            // Une ligne gardée de mémoire a pu changer sans être relue : pas de loupe dessus en attendant.
            Retirer(e, grille);
            e.DerniereLecture = DateTime.UtcNow;
            e.Duree = (DateTime.UtcNow - debut).TotalSeconds;
            if (carreaux is { } c4 && mouvant && choisis.Any(k => c4.Mobiles[k])) e.LectureMouvante = DateTime.UtcNow;
            Publier();
        }
        // Le mouvement était fini avant ce tour, donc l'écran a été comparé depuis : ce qui n'a pas bougé revient.
        if (aReafficher && masqueJusqua <= debutTour)
        {
            aReafficher = false;
            Publier();
        }
    }

    /// <summary>Sur un écran à 100 %, le texte est petit : l'agrandir rend la reconnaissance bien plus sûre.</summary>
    private static double Agrandissement(double echelle) => echelle < 1.25 ? 2 : 1;

    private static async Task<List<LigneLue>> Reconnaitre(Image image, double agrandir)
    {
        if (agrandir > 1) image = await Task.Run(() => image.Redimensionner((int)(image.Largeur * agrandir), (int)(image.Hauteur * agrandir)));
        return await Ocr.Lire(image);
    }

    /// <summary>Relit la mention deux fois en l'agrandissant, pour rattraper un chiffre mal lu.</summary>
    public async Task<Reference> Verifier(Trouvaille t)
    {
        if (t.Vignette is not { } image) return t.Reference;
        var relectures = new List<List<Reference>>();
        foreach (var zoom in new[] { 2, 3 })
        {
            int l = image.Largeur * zoom, h = image.Hauteur * zoom;
            List<LigneLue> lus;
            try { lus = await Reconnaitre(image, zoom); } catch { continue; }
            var lignes = lus.Select(o => new Ligne(o.Texte, o.Cadre)).ToList();
            var texte = CorrectionsOcr.Corriger(string.Concat(Modele.Ordonner(lignes, (double)l / h).Select(x => x.separateur + lignes[x.indice].Texte)));
            var code = CodeParDefaut;
            relectures.Add(await Task.Run(() => detecteur.Detecter(texte, code)));
        }
        var r = Modele.Departager(t.Reference, relectures);
        return r with { Contexte = r.Contexte ?? t.Reference.Contexte, Nom = r.Nom ?? t.Reference.Nom, Voisinage = t.Reference.Voisinage ?? r.Voisinage };
    }

    /// <summary>Découpe les lignes de la mention, plus une au-dessus et une en dessous pour le contexte.</summary>
    private static Image? Decouper(double l, double h, Func<int, int, int, int, Image?> rogner, List<Rect> cadres)
    {
        if (cadres.Count == 0) return null;
        var u = cadres[0];
        foreach (var c in cadres.Skip(1)) u.Union(c);
        double marge = cadres[0].Height * 1.6;
        int x = (int)Math.Floor(u.X * l - marge * h), y = (int)Math.Floor((1 - u.Bottom - marge) * h);
        int x1 = (int)Math.Ceiling(u.Right * l + marge * h), y1 = (int)Math.Ceiling((1 - u.Y + marge) * h);
        return rogner(x, y, x1 - x, y1 - y);
    }

    /// <summary>« ¤ » sépare les paragraphes dans le texte recomposé.</summary>
    private static List<string> Voisinage(string texte, int debut, int fin)
    {
        if (debut > fin || fin > texte.Length) return new() { "", "" };
        string Morceau(int a, int b) => texte[Math.Max(0, a)..Math.Min(texte.Length, b)];
        var avant = Morceau(debut - 2000, debut);
        var apres = Morceau(fin, fin + 800);
        var a1 = avant.Split('¤').Last();
        var a2 = apres.Split('¤').First();
        var proche = (a1.Length > 700 ? a1[^700..] : a1) + " " + (a2.Length > 400 ? a2[..400] : a2);
        return new() { proche, avant + " " + apres };
    }

    private static string Extrait(string texte, int a, int b)
    {
        int debut = Math.Max(0, a), fin = Math.Min(texte.Length, b);
        if (debut >= fin) return "";
        return System.Text.RegularExpressions.Regex.Replace(texte[debut..fin].Replace("\n", " "), " +", " ");
    }

    private void Publier()
    {
        var l = etats.Values.SelectMany(e => e.Trouvailles).ToList();
        if (aReafficher) l.RemoveAll(t => zoneMasquee is not { } z || z.Contains(t.Point));
        QuandChange?.Invoke(l);
    }

    /// <summary>Pour les essais : lit une image entière comme s'il s'agissait d'un écran à cette échelle.</summary>
    public async Task<(List<Trouvaille>, List<LigneLue>)> LireImage(Image image, double echelle)
    {
        var e = new Ecran("essai", new System.Drawing.Rectangle(0, 0, image.Largeur, image.Hauteur), echelle);
        return await Lire(e, Math.Max(1, largeur * image.Hauteur / image.Largeur), null, new(), image);
    }

    private async Task<(List<Trouvaille>, List<LigneLue>)> Lire(Ecran ecran, int hauteurGrille, List<Rect>? zones, List<LigneLue> connues, Image? fournie = null)
    {
        var f = ecran.Cadre;
        // Seules les zones à relire sont copiées : une image de tout l'écran pèse 33 Mo en 4K.
        Image? Rogner(int x, int y, int l, int h)
        {
            int x0 = Math.Max(0, x), y0 = Math.Max(0, y), x1 = Math.Min(f.Width, x + l), y1 = Math.Min(f.Height, y + h);
            if (x1 <= x0 || y1 <= y0) return null;
            if (fournie != null) return fournie.Rogner(x0, y0, x1 - x0, y1 - y0);
            return Capture.Prendre(new System.Drawing.Rectangle(f.Left + x0, f.Top + y0, x1 - x0, y1 - y0), x1 - x0, y1 - y0);
        }
        double agrandir = Agrandissement(ecran.Echelle);

        // La reconnaissance du texte est de loin ce qui coûte le plus : elle ne porte que sur les zones changées.
        var candidats = zones == null ? new List<LigneLue>() : connues.Where(l => !zones.Any(z => z.Contains(new Point(l.Cadre.X + l.Cadre.Width / 2, l.Cadre.Y + l.Cadre.Height / 2)))).ToList();
        var gardees = candidats.ToList();
        double L = f.Width, H = f.Height;
        foreach (var z in zones ?? new List<Rect> { new(0, 0, 1, 1) })
        {
            int px = (int)Math.Floor(z.X * L), py = (int)Math.Floor((1 - z.Bottom) * H);
            int px1 = (int)Math.Ceiling(z.Right * L), py1 = (int)Math.Ceiling((1 - z.Y) * H);
            px = Math.Max(0, px); py = Math.Max(0, py); px1 = Math.Min((int)L, px1); py1 = Math.Min((int)H, py1);
            // Trop petit pour être lu.
            if (px1 - px <= 8 || py1 - py <= 8) continue;
            var morceau = await Task.Run(() => Rogner(px, py, px1 - px, py1 - py));
            if (morceau == null) { if (zones == null) throw new Erreur("capture de l'écran impossible"); continue; }
            var zone = new Rect(px / L, 1 - py1 / H, (px1 - px) / L, (py1 - py) / H);
            foreach (var lue in await Reconnaitre(morceau, agrandir))
            {
                Rect Placer(Rect b) => new(zone.X + b.X * zone.Width, zone.Y + b.Y * zone.Height, b.Width * zone.Width, b.Height * zone.Height);
                lue.Zone = zone;
                lue.Cadre = Placer(lue.Cadre);
                lue.Mots = lue.Mots.Select(m => (m.debut, m.fin, Placer(m.cadre))).ToList();
                // Un bout de ligne voisine aperçu au bord : elle est déjà connue en entier.
                bool deja = gardees.Any(g =>
                {
                    var i = Rect.Intersect(g.Cadre, lue.Cadre);
                    return !i.IsEmpty && i.Width * i.Height > lue.Cadre.Width * lue.Cadre.Height * 0.3;
                });
                if (!deja) candidats.Add(lue);
            }
        }
        var lignes = candidats.Select(c => new Ligne(c.Texte, c.Cadre)).ToList();
        var texte = new System.Text.StringBuilder();
        var debuts = new List<(int indice, int debut, int fin)>();
        foreach (var (i, separateur) in Modele.Ordonner(lignes, (double)ecran.Cadre.Width / ecran.Cadre.Height))
        {
            texte.Append(separateur);
            int d = texte.Length;
            texte.Append(lignes[i].Texte);
            debuts.Add((i, d, texte.Length));
        }
        var s = texte.ToString();
        var code = CodeParDefaut;
        s = CorrectionsOcr.Corriger(s);
        var detectees = await Task.Run(() => detecteur.Detecter(s, code));
        var trouvees = new List<Trouvaille>();
        foreach (var trouvee in detectees)
        {
            var r = trouvee;
            if (!r.EstArticle && r.Pourvoi == null) r = r with { Voisinage = Voisinage(s, r.Debut, r.Fin) };
            if (r.CodeSuppose == true) r = r with { Contexte = Extrait(s, r.Debut - 25, r.Ancre + 30) };
            if (r.EstArticle && r.Code == null && code != Reglages.Demander) continue;
            // La loupe va à la fin de la mention, sur la ligne où elle se termine.
            var l = debuts.LastOrDefault(x => x.debut < r.Ancre);
            if (l == default && !debuts.Any(x => x.debut < r.Ancre)) continue;
            int debut = Math.Max(r.Debut, l.debut) - l.debut, fin = Math.Min(r.Ancre, l.fin) - l.debut;
            if (fin <= debut) continue;
            var candidat = candidats[l.indice];
            var b = candidat.CadreDe(debut, fin) ?? candidat.Cadre;
            int x0 = Math.Max(0, (int)(b.X * largeur)), x1 = Math.Min(largeur - 1, (int)(b.Right * largeur));
            int y0 = Math.Max(0, (int)((1 - b.Bottom) * hauteurGrille)), y1 = Math.Min(hauteurGrille - 1, (int)((1 - b.Y) * hauteurGrille));
            if (x0 > x1 || y0 > y1) continue;
            var cases = new List<int>();
            for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++) cases.Add(y * largeur + x);
            trouvees.Add(new Trouvaille
            {
                Reference = r,
                Point = new Point(f.Left + b.Right * f.Width, f.Top + (1 - b.Bottom) * f.Height),
                Echelle = ecran.Echelle,
                HauteurLigne = candidat.Cadre.Height * f.Height,
                Cases = cases,
                Vignette = Decouper(L, H, Rogner, debuts.Where(x => x.debut < r.Ancre && x.fin > r.Debut).Select(x => candidats[x.indice].Cadre).ToList()),
            });
        }
        return (trouvees, candidats);
    }
}

/// <summary>Le moment du dernier geste de l'utilisateur : touche, clic, défilement ou mouvement de la souris.</summary>
public static class Gestes
{
    [StructLayout(LayoutKind.Sequential)]
    private struct LASTINPUTINFO { public uint cbSize; public uint dwTime; }
    [DllImport("user32.dll")] private static extern bool GetLastInputInfo(ref LASTINPUTINFO i);

    /// <summary>Secondes depuis le dernier geste.</summary>
    public static double Depuis()
    {
        var i = new LASTINPUTINFO { cbSize = (uint)Marshal.SizeOf<LASTINPUTINFO>() };
        if (!GetLastInputInfo(ref i)) return 0;
        return Math.Max(0, (uint)Environment.TickCount - i.dwTime) / 1000.0;
    }
}
