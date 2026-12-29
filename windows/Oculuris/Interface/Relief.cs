using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Oculuris;

/// <summary>Comme sur Mac : attrapé, l'encart grossit un peu, comme s'il se rapprochait, et tremble tant qu'il est tenu ;
/// lâché, il s'écrase en s'étalant, rebondit à peine, puis reprend sa forme.
/// Le cadre que Windows dessine autour d'une fenêtre ne peut pas se déformer : pendant le geste, l'encart est caché (sans cesser d'exister,
/// Windows continue de le déplacer) et une copie de lui, cadre et coins arrondis compris, bouge à sa place dans une fenêtre transparente.
/// Elle reprend le fond flouté de l'encart à mesure qu'il se déplace. La lecture de l'écran est en pause pendant ce temps (voir Deplacee).</summary>
public partial class FenetreVerre
{
    /// <summary>Un encart est en train d'être déplacé ou étiré : la lecture de l'écran se met en pause, pour laisser l'accès à l'écran à la capture de son fond.</summary>
    public static volatile bool Deplacee;

    private const double Prise = 1.03;
    /// <summary>Le tremblement, suite irrégulière : un va-et-vient parfait aurait l'air mécanique. Angle relatif, décalages en points.</summary>
    private static readonly (double a, double x, double y)[] pas =
        { (0, 0, 0), (1, 0.4, -0.3), (-0.8, -0.5, 0.2), (0.7, 0.2, 0.5), (-1, -0.3, -0.4), (0.9, 0.5, 0.3), (-0.6, -0.4, 0.4), (0.8, 0.1, -0.5), (0, 0, 0) };

    private enum Phase { Repos, Soulevement, Tenu, Retombee }
    private Phase phase = Phase.Repos;
    private DateTime debutPhase;
    private double sx = 1, sy = 1, angle, dx, dy;
    private (double sx, double sy, double angle, double dx, double dy) depart;
    private Fantome? fantome;
    private bool abonneRendu;
    private DateTime derniereImage;

    /// <summary>« Effets d'animation » coupés dans Windows : rien ne bouge.</summary>
    private static bool Sobre => !SystemParameters.ClientAreaAnimation;

    private bool voilee;
    /// <summary>Encart encore en chargement : caché par Windows jusqu'à ce qu'il soit rempli et à sa taille. L'opacité d'une fenêtre
    /// sans transparence ne fait rien sous Windows : il paraissait un instant, petit et vide.</summary>
    public bool Voilee
    {
        get => voilee;
        set { voilee = value; if (Poignee != IntPtr.Zero) Cacher(phase != Phase.Repos); }
    }

    private void Cacher(bool cache)
    {
        int v = cache || voilee ? 1 : 0;
        Natif.DwmSetWindowAttribute(Poignee, 13 /* DWMWA_CLOAK */, ref v, sizeof(int));
    }

    private EventHandler? apresAgrandi;

    /// <summary>Place la fenêtre. Quand elle grandit, Windows montre la partie ajoutée en noir tant que WPF ne l'a pas peinte :
    /// la fenêtre reste masquée le temps de trois images, puis réapparaît déjà peinte.</summary>
    public void Agrandir(Rect px)
    {
        var c = Cadre;
        if (!IsVisible || Poignee == IntPtr.Zero || (px.Width <= c.Width + 1 && px.Height <= c.Height + 1)) { Placer(px); return; }
        if (apresAgrandi != null) CompositionTarget.Rendering -= apresAgrandi;
        Cacher(true);
        Placer(px);
        int images = 0;
        apresAgrandi = (_, _) =>
        {
            if (++images < 3) return;
            CompositionTarget.Rendering -= apresAgrandi;
            apresAgrandi = null;
            Cacher(phase != Phase.Repos);
        };
        CompositionTarget.Rendering += apresAgrandi;
    }

    private void Soulever()
    {
        if (Sobre || Poignee == IntPtr.Zero || !Natif.GetWindowRect(Poignee, out var r)) return;
        if (phase == Phase.Repos)
        {
            fantome ??= new Fantome();
            if (!fantome.Copier(this, Fond, derriere.Source as BitmapSource)) return;
            fantome.Suivre(r);
            // Masquée, la copie garde l'image du geste précédent. Elle reparaît voilée et se redessine tout de suite :
            // tant que la souris ne bouge pas, Windows, qui attend le geste, ne laisse plus rien se dessiner.
            fantome.Voilee = true;
            fantome.Montrer();
            Dispatcher.Invoke(System.Windows.Threading.DispatcherPriority.Loaded, () => { });
            fantome.Voilee = false;
            Cacher(true);
        }
        Commencer(Phase.Soulevement);
    }

    /// <summary>Au lâcher, l'encart encore caché reprend le fond de sa copie, puis en demande un frais à sa nouvelle place :
    /// il les dessine pendant le rebond, et reparaît à la fin déjà à jour.</summary>
    private void Reposer()
    {
        if (phase is not (Phase.Soulevement or Phase.Tenu)) return;
        Commencer(Phase.Retombee);
        if (fantome?.FondActuel is { } b) derriere.Source = b;
        Photographier();
    }

    /// <summary>Windows déplace l'encart caché ; la copie le suit.</summary>
    private void AjusterDeplacement(IntPtr l)
    {
        if (phase == Phase.Repos || fantome == null) return;
        fantome.Suivre(Marshal.PtrToStructure<Natif.RECT>(l));
    }

    private void Commencer(Phase p)
    {
        depart = (sx, sy, angle, dx, dy);
        phase = p;
        debutPhase = DateTime.UtcNow;
        if (!abonneRendu) { CompositionTarget.Rendering += Animer; abonneRendu = true; }
    }

    private static double Adoucir(double t) => t < 0.5 ? 2 * t * t : 1 - 2 * (1 - t) * (1 - t);

    /// <summary>Spline de Catmull-Rom : le tremblement passe par chaque pas sans à-coup.</summary>
    private static double Courbe(double a, double b, double c, double d, double t) =>
        0.5 * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t * t + (3 * b - a - 3 * c + d) * t * t * t);

    private void Animer(object? o, EventArgs e)
    {
        if (fantome == null) { Terminer(); return; }
        // Soixante images par seconde suffisent : un écran plus rapide redessinerait la copie bien plus souvent pour rien.
        var maintenant = DateTime.UtcNow;
        if ((maintenant - derniereImage).TotalMilliseconds < 15) return;
        derniereImage = maintenant;
        double t = (maintenant - debutPhase).TotalSeconds;
        switch (phase)
        {
            case Phase.Soulevement:
                {
                    double k = Adoucir(Math.Min(1, t / 0.14));
                    sx = depart.sx + (Prise - depart.sx) * k;
                    sy = depart.sy + (Prise - depart.sy) * k;
                    angle = depart.angle * (1 - k); dx = depart.dx * (1 - k); dy = depart.dy * (1 - k);
                    if (t >= 0.14) Commencer(Phase.Tenu);
                    break;
                }
            case Phase.Tenu:
                {
                    // Même amplitude au bord, environ trois points, quelle que soit la taille de l'encart ; un cycle par seconde.
                    double amplitude = Math.Min(0.018, 3 / Math.Max(1, Math.Max(fantome.Largeur, fantome.Hauteur) / 2)) * 180 / Math.PI;
                    double u = (t % 1.0) / 1.0 * (pas.Length - 1);
                    int i = (int)u;
                    double f = u - i;
                    (double a, double x, double y) P(int n) => pas[Math.Clamp(n, 0, pas.Length - 1)];
                    angle = Courbe(P(i - 1).a, P(i).a, P(i + 1).a, P(i + 2).a, f) * amplitude;
                    dx = 2 * Courbe(P(i - 1).x, P(i).x, P(i + 1).x, P(i + 2).x, f);
                    dy = 2 * Courbe(P(i - 1).y, P(i).y, P(i + 1).y, P(i + 2).y, f);
                    break;
                }
            case Phase.Retombee:
                {
                    // Il s'écrase en s'étalant, rebondit à peine, puis reprend sa forme.
                    var etapes = new[] { (x: depart.sx, y: depart.sy, t: 0.0), (x: 1.016, y: 0.968, t: 0.4), (x: 0.993, y: 1.01, t: 0.72), (x: 1.0, y: 1.0, t: 1.0) };
                    double v = Math.Min(1, t / 0.36);
                    int n = 1;
                    while (n < etapes.Length - 1 && v > etapes[n].t) n++;
                    double k = Adoucir((v - etapes[n - 1].t) / (etapes[n].t - etapes[n - 1].t));
                    sx = etapes[n - 1].x + (etapes[n].x - etapes[n - 1].x) * k;
                    sy = etapes[n - 1].y + (etapes[n].y - etapes[n - 1].y) * k;
                    double r = 1 - Adoucir(Math.Min(1, v / 0.4));
                    angle = depart.angle * r; dx = depart.dx * r; dy = depart.dy * r;
                    if (v >= 1) { Terminer(); return; }
                    break;
                }
            default:
                return;
        }
        fantome.Deformer(sx, sy, angle, dx, dy);
    }

    private void Terminer()
    {
        phase = Phase.Repos;
        sx = sy = 1; angle = dx = dy = 0;
        if (abonneRendu) { CompositionTarget.Rendering -= Animer; abonneRendu = false; }
        if (Poignee != IntPtr.Zero)
        {
            Cacher(false);
            Photographier();
        }
        // L'encart réapparaît d'abord, la copie s'efface à l'image suivante : rien ne clignote.
        var f = fantome;
        if (f != null) _ = Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Render, () => { if (phase == Phase.Repos) f.Hide(); });
    }
}

/// <summary>La copie de l'encart qui bouge pendant qu'on le tient : son image, sur le même fond flouté, avec le cadre, les coins arrondis
/// d'une fenêtre de Windows 11, dans une fenêtre transparente un peu plus grande, où elle s'étale.</summary>
public sealed class Fantome : Flottante
{
    /// <summary>Place autour de l'encart pour qu'il s'y étale en rebondissant, en points.</summary>
    private const double Marge = 24, Rayon = 8;
    private readonly Border carte = new() { CornerRadius = new CornerRadius(Rayon), BorderThickness = new Thickness(1) };
    private readonly Grid interieur = new();
    private readonly System.Windows.Controls.Image fond = new() { Stretch = Stretch.Fill };
    private readonly System.Windows.Controls.Image contenu = new() { Stretch = Stretch.Fill };
    private readonly ScaleTransform agrandi = new();
    private readonly RotateTransform tourne = new();
    private readonly TranslateTransform decale = new();
    private double echelle = 1;
    private readonly Grid ensemble = new();
    public double Largeur { get; private set; }
    /// <summary>Voilée par Windows : présente, mais pas affichée.</summary>
    public bool Voilee
    {
        set { Creer(); int v = value ? 1 : 0; Natif.DwmSetWindowAttribute(Poignee, 13 /* DWMWA_CLOAK */, ref v, sizeof(int)); }
    }
    public double Hauteur { get; private set; }

    public Fantome()
    {
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        interieur.Children.Add(fond);
        interieur.Children.Add(contenu);
        carte.Child = interieur;
        ensemble.Children.Add(carte);
        ensemble.RenderTransformOrigin = new Point(0.5, 0.5);
        ensemble.RenderTransform = new TransformGroup { Children = { agrandi, tourne, decale } };
        Content = new Grid { Children = { ensemble } };
    }

    /// <summary>Les clics traversent la copie : c'est l'encart caché qui reste tenu.</summary>
    protected override void Preparer()
    {
        int ex = Natif.GetWindowLong(Poignee, Natif.GWL_EXSTYLE);
        Natif.SetWindowLong(Poignee, Natif.GWL_EXSTYLE, ex | Natif.WS_EX_TRANSPARENT);
    }

    /// <summary>Photographie le contenu de l'encart (voile compris) à la résolution de l'écran.</summary>
    public bool Copier(Visual fenetre, FrameworkElement source, BitmapSource? flou)
    {
        Largeur = source.ActualWidth;
        Hauteur = source.ActualHeight;
        if (Largeur < 2 || Hauteur < 2) return false;
        echelle = VisualTreeHelper.GetDpi(fenetre).DpiScaleX;
        var image = new RenderTargetBitmap((int)Math.Ceiling(Largeur * echelle), (int)Math.Ceiling(Hauteur * echelle), 96 * echelle, 96 * echelle, PixelFormats.Pbgra32);
        image.Render(source);
        image.Freeze();
        contenu.Source = image;
        carte.Width = ensemble.Width = Largeur;
        carte.Height = ensemble.Height = Hauteur;
        carte.Background = new SolidColorBrush(Theme.Fond);
        carte.BorderBrush = new SolidColorBrush(Theme.Sombre ? Color.FromRgb(0x68, 0x68, 0x68) : Color.FromRgb(0xD2, 0xD2, 0xD2));
        interieur.Clip = new RectangleGeometry(new Rect(0, 0, Largeur - 2, Hauteur - 2), Rayon - 1, Rayon - 1);
        Width = Largeur + 2 * Marge;
        Height = Hauteur + 2 * Marge;
        if (flou != null) Fond(flou);
        Deformer(1, 1, 0, 0, 0);
        return true;
    }

    /// <summary>Le nouveau fond attend l'image suivante de l'animation : la copie n'est redessinée qu'une fois par image, pas deux.</summary>
    private BitmapSource? fondEnAttente;
    public BitmapSource? FondActuel => fondEnAttente ?? fond.Source as BitmapSource;
    public void Fond(BitmapSource image) { if (IsVisible) fondEnAttente = image; else fond.Source = image; }


    /// <summary>Se cale sur le cadre de l'encart, en pixels du bureau.</summary>
    public void Suivre(Natif.RECT r)
    {
        double m = Marge * echelle;
        Placer(new Rect(r.Left - m, r.Top - m, r.Width + 2 * m, r.Height + 2 * m));
    }

    public void Deformer(double sx, double sy, double angle, double dx, double dy)
    {
        if (fondEnAttente != null) { fond.Source = fondEnAttente; fondEnAttente = null; }
        agrandi.ScaleX = sx;
        agrandi.ScaleY = sy;
        tourne.Angle = angle;
        decale.X = dx;
        decale.Y = dy;
    }
}
