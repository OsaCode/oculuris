using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;

namespace Oculuris;

/// <summary>Comme sur Mac : attrapé, l'encart grossit un peu, comme s'il se rapprochait, et tremble tant qu'il est tenu ;
/// lâché, il s'écrase en s'étalant, rebondit à peine, puis reprend sa forme.
/// La fenêtre grandit avec lui (Windows ne laisse rien dépasser d'une fenêtre), et son contenu, de taille fixe, est agrandi d'autant.</summary>
public partial class FenetreVerre
{
    private const double Prise = 1.03;
    /// <summary>Le tremblement, suite irrégulière : un va-et-vient parfait aurait l'air mécanique. Angle relatif, décalages en points.</summary>
    private static readonly (double a, double x, double y)[] pas =
        { (0, 0, 0), (1, 0.4, -0.3), (-0.8, -0.5, 0.2), (0.7, 0.2, 0.5), (-1, -0.3, -0.4), (0.9, 0.5, 0.3), (-0.6, -0.4, 0.4), (0.8, 0.1, -0.5), (0, 0, 0) };

    private enum Phase { Repos, Soulevement, Tenu, Retombee }
    private Phase phase = Phase.Repos;
    private DateTime debutPhase;
    /// <summary>Le cadre que la fenêtre aurait sans relief, en pixels du bureau ; elle est agrandie autour de son centre.</summary>
    private Natif.RECT logique;
    /// <summary>Le cadre sans relief et la souris au moment de la prise : la fenêtre suit la souris d'autant.</summary>
    private Natif.RECT logiqueDepart;
    private Natif.POINT sourisDepart;
    private double sx = 1, sy = 1, angle, dx, dy;
    private (double sx, double sy, double angle, double dx, double dy) depart;
    private readonly ScaleTransform agrandi = new();
    private readonly RotateTransform tourne = new();
    private readonly TranslateTransform decale = new();
    private bool abonneRendu;

    /// <summary>Vrai pendant l'animation : la fenêtre change de taille sans que le fond flouté soit refait à chaque image.</summary>
    private bool Relief => phase is Phase.Soulevement or Phase.Retombee;

    /// <summary>« Effets d'animation » coupés dans Windows : rien ne bouge.</summary>
    private static bool Sobre => !SystemParameters.ClientAreaAnimation;

    private void Soulever()
    {
        if (Sobre || Poignee == IntPtr.Zero || !Natif.GetWindowRect(Poignee, out var r)) return;
        if (phase == Phase.Repos)
        {
            logique = r;
            // Le contenu garde sa taille : seul le dessin est agrandi.
            racineVerre.Width = racineVerre.ActualWidth;
            racineVerre.Height = racineVerre.ActualHeight;
            racineVerre.RenderTransformOrigin = new Point(0.5, 0.5);
            racineVerre.RenderTransform = new TransformGroup { Children = { agrandi, tourne, decale } };
        }
        logiqueDepart = logique;
        Natif.GetCursorPos(out sourisDepart);
        Commencer(Phase.Soulevement);
    }

    private void Reposer()
    {
        if (phase is Phase.Soulevement or Phase.Tenu) Commencer(Phase.Retombee);
    }

    /// <summary>Pendant que Windows déplace la fenêtre, il part de sa taille agrandie : on remplace le cadre qu'il propose par celui
    /// qui suit la souris depuis la prise, agrandi autour de son centre.</summary>
    private void AjusterDeplacement(IntPtr l)
    {
        if (phase == Phase.Repos || !Natif.GetCursorPos(out var p)) return;
        int x = p.X - sourisDepart.X, y = p.Y - sourisDepart.Y;
        logique = new Natif.RECT { Left = logiqueDepart.Left + x, Top = logiqueDepart.Top + y, Right = logiqueDepart.Right + x, Bottom = logiqueDepart.Bottom + y };
        Marshal.StructureToPtr(Agrandir(logique), l, false);
    }

    private Natif.RECT Agrandir(Natif.RECT r)
    {
        double cx = (r.Left + r.Right) / 2.0, cy = (r.Top + r.Bottom) / 2.0, w = r.Width * sx, h = r.Height * sy;
        int g = (int)Math.Round(cx - w / 2), t = (int)Math.Round(cy - h / 2);
        return new Natif.RECT { Left = g, Top = t, Right = g + (int)Math.Round(w), Bottom = t + (int)Math.Round(h) };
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
        double t = (DateTime.UtcNow - debutPhase).TotalSeconds;
        double w = Math.Max(1, racineVerre.Width), h = Math.Max(1, racineVerre.Height);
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
                    // Même amplitude au bord, environ un point et demi, quelle que soit la taille de l'encart.
                    double amplitude = Math.Min(0.009, 1.5 / Math.Max(1, Math.Max(w, h) / 2)) * 180 / Math.PI;
                    double u = (t % 0.6) / 0.6 * (pas.Length - 1);
                    int i = (int)u;
                    double f = u - i;
                    (double a, double x, double y) P(int n) => pas[Math.Clamp(n, 0, pas.Length - 1)];
                    angle = Courbe(P(i - 1).a, P(i).a, P(i + 1).a, P(i + 2).a, f) * amplitude;
                    dx = Courbe(P(i - 1).x, P(i).x, P(i + 1).x, P(i + 2).x, f);
                    dy = Courbe(P(i - 1).y, P(i).y, P(i + 1).y, P(i + 2).y, f);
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
        // Tourné ou décalé, le dessin couvre encore toute la fenêtre : on l'agrandit juste ce qu'il faut.
        double rad = Math.Abs(angle) * Math.PI / 180;
        double couvre = Math.Cos(rad) + Math.Sin(rad) * Math.Max(w / h, h / w) + 2 * Math.Max(Math.Abs(dx), Math.Abs(dy)) / Math.Min(w, h);
        agrandi.ScaleX = sx * couvre;
        agrandi.ScaleY = sy * couvre;
        tourne.Angle = angle;
        decale.X = dx;
        decale.Y = dy;
        if (phase != Phase.Tenu || t < 0.02) Placer(Agrandir(logique));
    }

    private void Placer(Natif.RECT r) =>
        Natif.SetWindowPos(Poignee, IntPtr.Zero, r.Left, r.Top, r.Width, r.Height, Natif.SWP_NOZORDER | Natif.SWP_NOACTIVATE);

    private void Terminer()
    {
        phase = Phase.Repos;
        sx = sy = 1; angle = dx = dy = 0;
        CompositionTarget.Rendering -= Animer;
        abonneRendu = false;
        Placer(logique);
        racineVerre.RenderTransform = Transform.Identity;
        racineVerre.Width = racineVerre.Height = double.NaN;
        Photographier();
    }
}
