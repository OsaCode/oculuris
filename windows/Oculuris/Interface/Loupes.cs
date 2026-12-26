using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;

namespace Oculuris;

/// <summary>Rouge, vert, bleu, entre 0 et 1.</summary>
public readonly record struct Teinte(double R, double V, double B)
{
    public static readonly Teinte Noir = new(0, 0, 0), Blanc = new(1, 1, 1);
    public Color Couleur(double opacite = 1) => Color.FromArgb((byte)Math.Round(opacite * 255), (byte)Math.Round(R * 255), (byte)Math.Round(V * 255), (byte)Math.Round(B * 255));
    /// <summary>« #FFD94A », pour l'enregistrer dans les préférences.</summary>
    public string Hexa => $"#{(int)Math.Round(R * 255):X2}{(int)Math.Round(V * 255):X2}{(int)Math.Round(B * 255):X2}";
    public static Teinte? Lire(string? h)
    {
        if (h == null || h.Length != 7 || h[0] != '#' || !int.TryParse(h[1..], System.Globalization.NumberStyles.HexNumber, null, out var n)) return null;
        return new Teinte((n >> 16 & 255) / 255.0, (n >> 8 & 255) / 255.0, (n & 255) / 255.0);
    }
}

public enum EtatLoupe { Loupe, Recherche, Copie }

/// <summary>Apparence de la loupe : sur une pastille de couleur, ou seule.</summary>
public sealed record StyleLoupe(string Id, string Nom, Teinte? Pastille, Teinte Trait, double OpacitePastille = 1, double OpaciteTrait = 1)
{
    public static readonly StyleLoupe[] Tous =
    {
        new("jaune", "Jaune", new Teinte(1, 0.85, 0.29), Teinte.Noir),
        new("orange", "Orange", new Teinte(1, 0.68, 0.36), Teinte.Noir),
        new("rouge", "Rouge", new Teinte(1, 0.52, 0.49), Teinte.Noir),
        new("rose", "Rose", new Teinte(1, 0.68, 0.84), Teinte.Noir),
        new("violet", "Violet", new Teinte(0.79, 0.69, 1), Teinte.Noir),
        new("bleu", "Bleu", new Teinte(0.55, 0.78, 1), Teinte.Noir),
        new("vert", "Vert", new Teinte(0.56, 0.87, 0.56), Teinte.Noir),
        new("gris", "Gris", new Teinte(0.83, 0.84, 0.86), Teinte.Noir),
        new("sombre", "Sombre, loupe blanche", new Teinte(0.13, 0.14, 0.16), Teinte.Blanc),
        new("noire", "Sans fond, loupe noire", null, Teinte.Noir),
        new("blanche", "Sans fond, loupe blanche", null, Teinte.Blanc),
    };

    /// <summary>Style choisi dans la liste, même quand la personnalisation est active.</summary>
    public static StyleLoupe Choisi => Tous.FirstOrDefault(s => s.Id == Preferences.Texte("styleLoupe")) ?? Tous[0];

    public static bool Personnalise
    {
        get => Preferences.Booleen("loupePersonnalisee", false);
        set => Preferences.Ecrire("loupePersonnalisee", value);
    }

    /// <summary>Réglages personnels ; au départ, ceux du style choisi dans la liste.</summary>
    public static StyleLoupe Perso
    {
        get
        {
            var b = Choisi;
            double Opacite(string cle, double defaut) => Math.Min(1, Math.Max(0, Preferences.Nombre(cle, defaut)));
            return new StyleLoupe("perso", "Personnalisé", Teinte.Lire(Preferences.Texte("persoPastille")) ?? b.Pastille ?? new Teinte(1, 0.85, 0.29),
                Teinte.Lire(Preferences.Texte("persoLoupe")) ?? b.Trait, Opacite("persoOpacitePastille", b.Pastille == null ? 0 : 1), Opacite("persoOpaciteLoupe", 1));
        }
        set
        {
            Preferences.Ecrire("persoPastille", value.Pastille?.Hexa);
            Preferences.Ecrire("persoLoupe", value.Trait.Hexa);
            Preferences.Ecrire("persoOpacitePastille", value.OpacitePastille);
            Preferences.Ecrire("persoOpaciteLoupe", value.OpaciteTrait);
        }
    }

    public static StyleLoupe Actuel => Personnalise ? Perso : Choisi;

    /// <summary>Une ombre sous une pastille presque transparente ferait une tache.</summary>
    public bool Ombre => Pastille != null && OpacitePastille > 0.6;

    /// <summary>Dessinée pour un carré de 18 unités, origine en haut à gauche.</summary>
    public void Dessiner(DrawingContext d, Rect c, EtatLoupe etat = EtatLoupe.Loupe)
    {
        double k = c.Width / 18;
        Point P(double x, double y) => new(c.X + x * k, c.Y + y * k);
        var centre = new Point(c.X + c.Width / 2, c.Y + c.Height / 2);
        // Voile imperceptible : sans lui, un clic à côté du trait traverserait la fenêtre.
        d.DrawEllipse(new SolidColorBrush(Color.FromArgb(5, 128, 128, 128)), null, centre, c.Width / 2, c.Height / 2);
        if (Pastille is { } p && OpacitePastille > 0) d.DrawEllipse(new SolidColorBrush(p.Couleur(OpacitePastille)), null, centre, c.Width / 2 - k, c.Height / 2 - k);
        var g = new StreamGeometry();
        double epaisseur;
        using (var s = g.Open())
        {
            switch (etat)
            {
                case EtatLoupe.Loupe:
                    // Un seul tracé pour le verre et le manche : deux se verraient à leur croisement s'ils sont transparents.
                    s.BeginFigure(P(10.12, 10.12), false, false);
                    s.ArcTo(P(5, 8), new Size(3 * k, 3 * k), 0, true, SweepDirection.Counterclockwise, true, true);
                    s.ArcTo(P(10.12, 10.12), new Size(3 * k, 3 * k), 0, false, SweepDirection.Counterclockwise, true, true);
                    s.LineTo(P(13, 13), true, true);
                    epaisseur = 1.5;
                    break;
                case EtatLoupe.Copie:
                    s.BeginFigure(P(5, 9), false, false);
                    s.LineTo(P(8, 12), true, true);
                    s.LineTo(P(13, 6), true, true);
                    epaisseur = 2;
                    break;
                default:
                    // Trois points, le temps d'aller chercher le texte.
                    foreach (var x in new[] { 5.5, 9, 12.5 })
                    {
                        s.BeginFigure(P(x - 0.75, 9), false, false);
                        s.LineTo(P(x + 0.75, 9), true, true);
                    }
                    epaisseur = 1.8;
                    break;
            }
        }
        var stylo = new Pen(new SolidColorBrush(Trait.Couleur(OpaciteTrait)), epaisseur * k) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        if (etat != EtatLoupe.Loupe) { stylo.StartLineCap = etat == EtatLoupe.Recherche ? PenLineCap.Round : PenLineCap.Flat; }
        d.DrawGeometry(null, stylo, g);
    }

    /// <summary>Aperçu pour les réglages ; la loupe seule y est posée sur un fond contrasté.</summary>
    public ImageSource Apercu(double cote = 18)
    {
        var v = new DrawingVisual();
        using (var d = v.RenderOpen())
        {
            if (Pastille == null)
                d.DrawRoundedRectangle(new SolidColorBrush((Trait == Teinte.Blanc ? new Teinte(0.25, 0.25, 0.25) : Teinte.Blanc).Couleur()), null, new Rect(0, 0, cote, cote), 4, 4);
            Dessiner(d, new Rect(0, 0, cote, cote));
        }
        var i = new DrawingImage(v.Drawing);
        i.Freeze();
        return i;
    }
}

/// <summary>Une loupe : un clic ouvre l'encart, un appui long copie.</summary>
public sealed class VueLoupe : FrameworkElement
{
    public const double Cote = 18, Marge = 4;
    public Action? ClicCourt;
    public Action? AppuiLong;
    private EtatLoupe etat = EtatLoupe.Loupe;
    public EtatLoupe Etat { get => etat; set { if (etat != value) { etat = value; InvalidateVisual(); } } }
    private DispatcherTimer? attente;
    private Action? auRelachement;

    public VueLoupe()
    {
        Width = Height = Cote + 2 * Marge;
        Cursor = Cursors.Hand;
        System.Windows.Controls.ToolTipService.SetInitialShowDelay(this, 500);
    }

    public void Actualiser()
    {
        Effect = StyleLoupe.Actuel.Ombre ? new DropShadowEffect { BlurRadius = 3, ShadowDepth = 0.8, Direction = 270, Opacity = 0.35 } : null;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext d) => StyleLoupe.Actuel.Dessiner(d, new Rect(Marge, Marge, Cote, Cote), etat);

    /// <summary>Seul le disque réagit : autour, le clic va à la fenêtre du dessous.</summary>
    protected override HitTestResult? HitTestCore(PointHitTestParameters p)
    {
        var c = new Point(Marge + Cote / 2, Marge + Cote / 2);
        return (p.HitPoint - c).Length <= Cote / 2 ? new PointHitTestResult(this, p.HitPoint) : null;
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        attente?.Stop();
        if (etat == EtatLoupe.Recherche) return;
        CaptureMouse();
        // Retenus dès maintenant : la loupe peut être réattribuée à une autre mention pendant l'appui.
        auRelachement = ClicCourt;
        var longue = AppuiLong;
        attente = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(450) };
        attente.Tick += (_, _) =>
        {
            attente?.Stop();
            auRelachement = null;
            longue?.Invoke();
        };
        attente.Start();
        e.Handled = true;
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        attente?.Stop();
        ReleaseMouseCapture();
        var f = auRelachement;
        auRelachement = null;
        // Glisser hors de la loupe annule tout.
        var p = e.GetPosition(this);
        if (p.X < 0 || p.Y < 0 || p.X > ActualWidth || p.Y > ActualHeight) return;
        f?.Invoke();
        e.Handled = true;
    }
}

/// <summary>Pose, déplace et retire les loupes.</summary>
public sealed class Loupes
{
    private sealed class FenetreLoupe : Flottante
    {
        public readonly VueLoupe Vue = new();
        public FenetreLoupe()
        {
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            SizeToContent = SizeToContent.Manual;
            Content = Vue;
            Vue.Actualiser();
        }
    }

    private readonly List<FenetreLoupe> fenetres = new();
    public Action<Trouvaille, Rect>? QuandClic;
    /// <summary>Copie sans ouvrir l'encart ; renvoie faux si l'encart a dû s'ouvrir.</summary>
    public Func<Trouvaille, Rect, Task<bool>>? QuandAppuiLong;
    /// <summary>Loupes qui montrent autre chose que la loupe, repérées par leur mention et leur place.</summary>
    private readonly Dictionary<string, EtatLoupe> etats = new();
    private List<string> identites = new();

    private static string Identite(Trouvaille t) => $"{t.Reference.Cle}|{(int)(t.Point.X / 4)}|{(int)(t.Point.Y / 4)}";

    private void Marquer(string id, EtatLoupe? e)
    {
        if (e is { } x) etats[id] = x; else etats.Remove(id);
        for (int i = 0; i < identites.Count && i < fenetres.Count; i++) if (identites[i] == id) fenetres[i].Vue.Etat = e ?? EtatLoupe.Loupe;
    }

    private async void Copier(Trouvaille t, Rect cadre)
    {
        var id = Identite(t);
        Marquer(id, EtatLoupe.Recherche);
        bool copie = QuandAppuiLong != null && await QuandAppuiLong(t, cadre);
        if (!copie) { Marquer(id, null); return; }
        Marquer(id, EtatLoupe.Copie);
        await Task.Delay(2000);
        Marquer(id, null);
    }

    /// <summary>Redessine les loupes déjà posées après un changement de style.</summary>
    public void ChangerStyle() { foreach (var f in fenetres) f.Vue.Actualiser(); }

    /// <summary>Cadre de la loupe elle-même, sans sa marge, en pixels du bureau.</summary>
    private static Rect Disque(Rect fenetre, double s) => new(fenetre.X + VueLoupe.Marge * s, fenetre.Y + VueLoupe.Marge * s, VueLoupe.Cote * s, VueLoupe.Cote * s);

    public void Afficher(List<Trouvaille> trouvailles)
    {
        while (fenetres.Count < trouvailles.Count) fenetres.Add(new FenetreLoupe());
        identites = trouvailles.Select(Identite).ToList();
        for (int i = 0; i < trouvailles.Count; i++)
        {
            var t = trouvailles[i];
            var f = fenetres[i];
            var v = f.Vue;
            double s = t.Echelle;
            v.Etat = etats.TryGetValue(identites[i], out var e) ? e : EtatLoupe.Loupe;
            // À cheval sur le coin haut droit de la fin de la mention, comme sur Mac.
            double cote = (VueLoupe.Cote + 2 * VueLoupe.Marge) * s;
            var cadre = new Rect(t.Point.X - (3 + VueLoupe.Marge) * s, t.Point.Y - (11 + VueLoupe.Marge) * s, cote, cote);
            v.ToolTip = t.Reference.Titre + "\nClic : ouvrir. Appui long : copier.";
            System.Windows.Automation.AutomationProperties.SetName(v, t.Reference.Titre);
            v.ClicCourt = () => QuandClic?.Invoke(t, Disque(f.Cadre, s));
            v.AppuiLong = () => Copier(t, Disque(f.Cadre, s));
            f.Montrer();
            f.Placer(cadre);
        }
        foreach (var f in fenetres.Skip(trouvailles.Count)) if (f.IsVisible) f.Hide();
    }
}
