using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Interop;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Oculuris;

/// <summary>Met le texte trouvé dans le presse-papiers, selon les réglages de l'onglet « Copiage ».</summary>
public static class PressePapiers
{
    public static void Deposer(Contenu c)
    {
        if (c.Citation is not { } citation)
        {
            Texte(c.Titre + "\n\n" + c.Corps);
            return;
        }
        var d = Copie.Reglages(citation.EstArret).Composer(citation);
        var o = new DataObject();
        o.SetText(d.Texte, TextDataFormat.UnicodeText);
        if (d.Html is { } h) o.SetData(DataFormats.Html, FormatHtml(h));
        // Notion, dans un navigateur ou son application, lit ce format de Chromium et en fait un vrai bloc.
        if (d.Notion is { } n) o.SetData("Chromium Web Custom MIME Data Format", new MemoryStream(n));
        Poser(o);
    }

    public static void Texte(string s)
    {
        var o = new DataObject();
        o.SetText(s, TextDataFormat.UnicodeText);
        Poser(o);
    }

    /// <summary>Une autre application peut tenir le presse-papiers un instant : on réessaie.</summary>
    private static void Poser(DataObject o)
    {
        for (int i = 0; i < 5; i++)
        {
            try { Clipboard.SetDataObject(o, true); return; }
            catch (COMException) { System.Threading.Thread.Sleep(40); }
        }
    }

    /// <summary>Le format HTML du presse-papiers de Windows : un en-tête donne la place du fragment, en octets.</summary>
    public static string FormatHtml(string fragment)
    {
        const string entete = "Version:0.9\r\nStartHTML:{0:D10}\r\nEndHTML:{1:D10}\r\nStartFragment:{2:D10}\r\nEndFragment:{3:D10}\r\n";
        const string avant = "<html><body>\r\n<!--StartFragment-->", apres = "<!--EndFragment-->\r\n</body></html>";
        int tailleEntete = string.Format(entete, 0, 0, 0, 0).Length;
        int debutFragment = tailleEntete + Encoding.UTF8.GetByteCount(avant);
        int finFragment = debutFragment + Encoding.UTF8.GetByteCount(fragment);
        int fin = finFragment + Encoding.UTF8.GetByteCount(apres);
        return string.Format(entete, tailleEntete, fin, debutFragment, finFragment) + avant + fragment + apres;
    }
}

/// <summary>Part de l'écran qu'un encart ne dépasse pas en s'ouvrant. Au-delà, le texte passe à la ligne, puis défile.</summary>
public static class LimitesEncart
{
    public const double LargeurHabituelle = 0.4, HauteurHabituelle = 0.3;
    public static readonly (double min, double max) Largeurs = (0.25, 0.9), Hauteurs = (0.2, 0.9);
    public static double Largeur
    {
        get => Lire("largeurMaxEncart", LargeurHabituelle, Largeurs);
        set => Preferences.Ecrire("largeurMaxEncart", value);
    }
    public static double Hauteur
    {
        get => Lire("hauteurMaxEncart", HauteurHabituelle, Hauteurs);
        set => Preferences.Ecrire("hauteurMaxEncart", value);
    }
    private static double Lire(string cle, double habituelle, (double min, double max) b)
    {
        double v = Preferences.Nombre(cle, 0);
        return v > 0 ? Math.Min(Math.Max(v, b.min), b.max) : habituelle;
    }
}

/// <summary>Fenêtre translucide aux coins arrondis, qui flotte sans prendre la main.</summary>
public partial class FenetreVerre : Flottante
{
    public readonly Border Fond = new();
    public Action? Echappement;
    /// <summary>Ce qu'il y a derrière la fenêtre, flouté : les fenêtres d'Oculuris échappent aux captures, elles ne se voient donc pas elles-mêmes.</summary>
    private readonly System.Windows.Controls.Image derriere = new() { Stretch = Stretch.Fill, IsHitTestVisible = false };
    private readonly Grid racineVerre = new();
    /// <summary>Le filet autour du verre. Les coins arrondis par Windows 11 viennent avec une ombre : l'encart est arrondi par une découpe
    /// de sa fenêtre (Arrondir), et ce filet est dessiné ici.</summary>
    private readonly Border filet = new() { CornerRadius = new CornerRadius(RayonCoins), BorderThickness = new Thickness(1), IsHitTestVisible = false };
    public const double RayonCoins = 8;
    private (int l, int h) decoupe;
    private readonly DispatcherTimer rafraichir = new() { Interval = TimeSpan.FromSeconds(1) };
    private bool aRafraichir;
    private bool enRetrait;

    public FenetreVerre()
    {
        AllowsTransparency = false;
        Background = new SolidColorBrush(Theme.Fond);
        racineVerre.Children.Add(derriere);
        racineVerre.Children.Add(Fond);
        racineVerre.Children.Add(filet);
        Content = racineVerre;
        ChangerVerre();
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape) return;
            e.Handled = true;
            Echappement?.Invoke();
        };
        // Le fond suit ce qui défile derrière, sans excès : une capture d'une petite zone par seconde, trois en mode économie.
        rafraichir.Tick += (_, _) => Photographier();
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible) { Photographier(); rafraichir.Interval = TimeSpan.FromSeconds(Rythme.EconomeChoisi ? 3 : 1); rafraichir.Start(); }
            else rafraichir.Stop();
            if (!IsVisible) Deplacee = false;
            if (!IsVisible && phase != Phase.Repos) Terminer();
            // La copie qui rebondit est préparée au calme : la créer au moment du lâcher ferait un à-coup.
            if (IsVisible && fantome == null && !Sobre) Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, () => { if (fermee) return; fantome ??= new Fantome(); fantome.Creer(); });
        };
        // Fermé, l'encart emporte sa copie.
        Closed += (_, _) => { fermee = true; fantome?.Close(); fantome = null; };
    }

    private const int WS_THICKFRAME = 0x40000, GWL_STYLE = -16, WM_NCCALCSIZE = 0x83, WM_NCHITTEST = 0x84, WM_NCACTIVATE = 0x86, WM_WINDOWPOSCHANGED = 0x47;
    private const int WM_NCLBUTTONDOWN = 0xA1, HTCAPTION = 2, WM_MOVING = 0x216, WM_ENTERSIZEMOVE = 0x231, WM_EXITSIZEMOVE = 0x232;

    protected override void Preparer()
    {
        // Le cadre épais laisse Windows étirer l'encart par ses bords ; sa place est rendue au contenu par WM_NCCALCSIZE.
        Natif.SetWindowLong(Poignee, GWL_STYLE, Natif.GetWindowLong(Poignee, GWL_STYLE) | WS_THICKFRAME);
        HwndSource.FromHwnd(Poignee)?.AddHook(Messages);
        Verre.Appliquer(Poignee);
        Natif.SetWindowPos(Poignee, IntPtr.Zero, 0, 0, 0, 0, Natif.SWP_NOMOVE | Natif.SWP_NOSIZE | Natif.SWP_NOACTIVATE | 0x0020 | 0x0004);
    }

    private IntPtr Messages(IntPtr hwnd, int msg, IntPtr w, IntPtr l, ref bool traite)
    {
        if (msg == WM_NCCALCSIZE && w != IntPtr.Zero) { traite = true; return IntPtr.Zero; }
        // Le bord reste celui d'une fenêtre active, quel que soit le premier plan.
        if (msg == WM_NCACTIVATE) { traite = true; return new IntPtr(1); }
        if (msg == WM_NCHITTEST && ResizeMode == ResizeMode.NoResize) { traite = true; return new IntPtr(1); }
        // Saisi par le haut, l'encart se soulève ; il se repose quand Windows rend la main, au lâcher, qu'il ait bougé ou non.
        if (msg == WM_NCLBUTTONDOWN && w == (IntPtr)HTCAPTION)
        {
            Soulever();
            DefWindowProc(hwnd, msg, w, l);
            Deplacee = false;
            Reposer();
            traite = true;
            return IntPtr.Zero;
        }
        if (msg == WM_ENTERSIZEMOVE) Deplacee = true;
        if (msg == WM_MOVING) AjusterDeplacement(l);
        if (msg == WM_EXITSIZEMOVE) Deplacee = false;
        if (msg == WM_WINDOWPOSCHANGED) Arrondir();
        if (msg == WM_WINDOWPOSCHANGED && IsVisible && !aRafraichir)
        {
            // Déplacée ou étirée : le fond est refait juste après, une seule fois par image.
            aRafraichir = true;
            Dispatcher.BeginInvoke(DispatcherPriority.Render, () => { aRafraichir = false; Photographier(); });
        }
        return IntPtr.Zero;
    }

    /// <summary>Découpe la fenêtre en rectangle aux coins arrondis, à chaque changement de taille.</summary>
    private void Arrondir()
    {
        if (Poignee == IntPtr.Zero || !Natif.GetWindowRect(Poignee, out var r) || (r.Width, r.Height) == decoupe) return;
        decoupe = (r.Width, r.Height);
        // Un pixel de moins que le filet : la découpe, sans lissage, laisse ainsi sa courbe entière.
        int d = (int)Math.Round(2 * (RayonCoins * VisualTreeHelper.GetDpi(this).DpiScaleX - 1));
        SetWindowRgn(Poignee, CreateRoundRectRgn(0, 0, r.Width + 1, r.Height + 1, d, d), true);
    }
    [DllImport("user32.dll")] private static extern IntPtr DefWindowProc(IntPtr h, int m, IntPtr w, IntPtr l);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateRoundRectRgn(int x1, int y1, int x2, int y2, int l, int h);
    [DllImport("user32.dll")] private static extern int SetWindowRgn(IntPtr h, IntPtr rgn, bool redessiner);

    /// <summary>Capture la zone sous la fenêtre. Pour le verre dépoli, en petit : le flou n'a pas besoin de détails, et c'est bien plus léger.</summary>
    private void Photographier()
    {
        if (Poignee == IntPtr.Zero || !IsVisible || CaptureUtilisateur.EnCours) return;
        var c = Cadre;
        if (c.IsEmpty || c.Width < 2 || c.Height < 2) return;
        bool depoli = Verre.Depoli;
        double reduction = depoli ? 0.125 : 1;
        int l = Math.Max(1, (int)(c.Width * reduction)), h = Math.Max(1, (int)(c.Height * reduction));
        // En mode d'essai, la fenêtre est visible des captures : elle s'en retire le temps de la sienne, que Windows applique à l'image suivante.
        if (Visible && !enRetrait)
        {
            enRetrait = true;
            var copie = fantome?.Poignee ?? IntPtr.Zero;
            Natif.SetWindowDisplayAffinity(Poignee, Natif.WDA_EXCLUDEFROMCAPTURE);
            if (copie != IntPtr.Zero) Natif.SetWindowDisplayAffinity(copie, Natif.WDA_EXCLUDEFROMCAPTURE);
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
            t.Tick += (_, _) => { t.Stop(); Photographier(); enRetrait = false; Natif.SetWindowDisplayAffinity(Poignee, 0); if (copie != IntPtr.Zero) Natif.SetWindowDisplayAffinity(copie, 0); };
            t.Start();
            return;
        }
        var zone = new System.Drawing.Rectangle((int)c.X, (int)c.Y, (int)c.Width, (int)c.Height);
        BitmapSource? Prendre()
        {
            Image? i;
            try { i = Capture.Prendre(zone, l, h); }
            catch { i = null; }
            if (i == null) return null;
            // Le flou du verre, fait ici une fois sur la petite image : environ celui de l'ancien effet de rayon 28.
            if (depoli) i.Flouter(1);
            var b = BitmapSource.Create(i.Largeur, i.Hauteur, 96, 96, PixelFormats.Bgr32, null, i.Pixels, i.Largeur * 4);
            b.Freeze();
            return b;
        }
        void Appliquer(BitmapSource? b)
        {
            if (b == null) return;
            // Pendant le geste, l'encart est caché : seule sa copie a besoin du fond. Il le reprend en se reposant.
            if (phase is Phase.Repos or Phase.Retombee) derriere.Source = b;
            fantome?.Fond(b);
        }
        // En mode d'essai, la fenêtre ne s'est retirée des captures que pour cet instant.
        if (Visible) { Appliquer(Prendre()); return; }
        // Hors du fil de l'interface : la lecture de l'écran peut tenir l'accès à l'écran, et l'interface ne doit jamais l'attendre.
        // Une seule capture à la fois ; les demandes faites entre-temps n'en font qu'une, à la fin.
        if (captureEnCours) { captureARefaire = true; return; }
        captureEnCours = true;
        Task.Run(Prendre).ContinueWith(t => Dispatcher.BeginInvoke(() =>
        {
            captureEnCours = false;
            Appliquer(t.IsCompletedSuccessfully ? t.Result : null);
            if (captureARefaire) { captureARefaire = false; Photographier(); }
        }));
    }
    private bool captureEnCours, captureARefaire;
    private bool fermee;

    /// <summary>Applique la translucidité choisie, et le mode clair ou sombre.</summary>
    public void ChangerVerre()
    {
        var f = Theme.Fond;
        Background = new SolidColorBrush(f);
        // Sur Mac, la matière dépolie éclaircit déjà le fond : ici, ce voile de base en tient lieu.
        double socle = Theme.Sombre ? 0.7 : 0.55;
        double voile = Verre.Depoli ? socle + (1 - socle) * Verre.Voile : Verre.Voile;
        Fond.Background = new SolidColorBrush(Color.FromArgb((byte)Math.Round(voile * 255), f.R, f.G, f.B));
        filet.BorderBrush = new SolidColorBrush(Theme.Sombre ? Color.FromRgb(0x68, 0x68, 0x68) : Color.FromRgb(0xD2, 0xD2, 0xD2));
        if (Poignee != IntPtr.Zero) { Verre.Appliquer(Poignee); Photographier(); }
    }
}

/// <summary>L'encart en cours, qui se ferme au premier clic ailleurs, et ceux que l'utilisateur a épinglés.</summary>
public sealed class Encarts
{
    private readonly Bibliotheque bibliotheque;
    private readonly List<CodeConnu> codes;
    private Encart? courant;
    private readonly List<Encart> epingles = new();
    public Func<Reference, string, Reference?>? Completer;
    public Func<string, Reference, List<Reference>>? Citer;
    public Action? QuandEchappe;
    public Func<string, Reference?>? Lire;

    public Encarts(Bibliotheque b, IEnumerable<CodeConnu> c) { bibliotheque = b; codes = c.ToList(); }

    public int NombreEpingles => epingles.Count;

    /// <summary>Un encart neuf, jamais affiché, préparé au calme pour que le prochain s'ouvre sans attendre.</summary>
    private Encart? reserve;

    private Encart Nouveau()
    {
        var pret = reserve;
        reserve = null;
        return pret ?? Fabriquer();
    }

    private void Preparer() => System.Windows.Application.Current.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, () =>
    {
        if (reserve != null) return;
        reserve = Fabriquer();
        reserve.Preparer();
    });

    private Encart Fabriquer()
    {
        var e = new Encart(bibliotheque, codes);
        e.Completer = (r, s) => Completer?.Invoke(r, s);
        e.Citer = (t, r) => Citer?.Invoke(t, r) ?? new();
        e.Lire = s => Lire?.Invoke(s);
        e.QuandRenvoi = (r, zone, voisin) => Montrer(r, zone, voisin);
        e.QuandEchappe = () => QuandEchappe?.Invoke();
        e.Occupes = () => epingles.Select(x => x.CadreVisible).ToList();
        e.QuandEpingle = () =>
        {
            epingles.Add(e);
            if (courant == e) courant = null;
        };
        e.QuandFermee = () => epingles.Remove(e);
        return e;
    }

    /// <summary><paramref name="pres"/> : la loupe ou le renvoi, en pixels du bureau.</summary>
    public void Montrer(Reference lue, Rect pres, Rect? voisin = null, Func<Task<Reference>>? verifier = null)
    {
        var e = courant is { Fermee: false } ? courant : Nouveau();
        courant = e;
        e.Montrer(lue, pres, voisin, verifier);
        Preparer();
    }

    /// <summary>Les encarts épinglés restent.</summary>
    public void Cacher() { courant?.Cacher(); courant = null; }
    public void FermerEpingles() { foreach (var e in epingles.ToList()) e.Cacher(); }
    public void ChangerLimites() { Oublier(); courant?.ChangerLimites(); }
    public void ChangerTranslucidite() { Oublier(); foreach (var e in epingles.Append(courant).OfType<Encart>()) e.ChangerTranslucidite(); }
    /// <summary>Un réglage a changé : l'encart préparé d'avance est refait au prochain.</summary>
    private void Oublier() { reserve?.Cacher(); reserve = null; }
    /// <summary>Le point est-il sur un encart ? Un clic là ne doit rien fermer.</summary>
    public bool Contient(Point p) => epingles.Append(courant).OfType<Encart>().Any(e => e.Visible && e.CadreVisible.Contains(p));
}

/// <summary>L'encart qui montre le texte de l'article ou de l'arrêt.</summary>
public sealed class Encart
{
    private readonly FenetreVerre fenetre = new();
    private readonly Bibliotheque bibliotheque;
    private readonly TextBlock titre = new() { TextWrapping = TextWrapping.Wrap, FontFamily = Theme.Systeme };
    private readonly TextBlock details = new() { TextWrapping = TextWrapping.Wrap, FontFamily = Theme.Systeme, FontSize = 12 };
    private readonly TextBlock periode = new() { FontFamily = Theme.Systeme, FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
    private readonly BoutonIcone avant = new("gauche", "Version précédente") { Width = 20, Height = 20 };
    private readonly BoutonIcone apres = new("droite", "Version suivante") { Width = 20, Height = 20 };
    private readonly TextBlock rang = new() { FontFamily = Theme.Systeme, FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
    private readonly Button choixComparaison = new() { FontFamily = Theme.Systeme, FontSize = 12, Padding = new Thickness(6, 1, 6, 1), Focusable = false };
    private readonly StackPanel lignePeriode = new() { Orientation = Orientation.Horizontal };
    private readonly RichTextBox texte = new()
    {
        IsReadOnly = true, IsDocumentEnabled = true, BorderThickness = new Thickness(0), Background = Brushes.Transparent, Padding = new Thickness(0),
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, IsUndoEnabled = false,
        FocusVisualStyle = null, CaretBrush = Brushes.Transparent, Template = TexteLibre.Modele, MinHeight = 0,
    };
    private readonly ScrollViewer defilementColonnes = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
    private readonly Grid colonnes = new();
    private readonly BoutonIcone ouvrir = new("globe", "Ouvrir sur Légifrance");
    private readonly BoutonIcone copier = new("copier", "Copier");
    private readonly BoutonIcone epingle = new("epingle", "Garder cet encart au premier plan");
    private readonly BoutonIcone comparer = new("comparer", "Comparer avec la version précédente");
    /// <summary>Anciens et nouveaux numéros de l'article.</summary>
    private readonly BoutonIcone horloge = new("horloge", "Ancien numéro");
    /// <summary>Remonte de l'article à son chapitre, puis à la partie au-dessus.</summary>
    private readonly BoutonIcone pyramide = new("pyramide", "Ouvrir la partie du code où se trouve cet article");
    private readonly StackPanel outils = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 10, 10, 0) };
    private readonly StackPanel boutons = new() { Orientation = Orientation.Horizontal };
    private readonly Button copierReference = new() { Content = "Copier la référence", FontFamily = Theme.Systeme, FontSize = 12, Padding = new Thickness(8, 2, 8, 2), Focusable = false };
    /// <summary>« De quel texte vient cet article ? », affiché quand la mention ne le dit pas.</summary>
    private readonly ComboBox champSource = new() { IsEditable = true, MinWidth = 250, FontFamily = Theme.Systeme, FontSize = 13, IsTextSearchEnabled = true };
    private readonly Button boutonSource = new() { Content = "Chercher", FontFamily = Theme.Systeme, FontSize = 12, Padding = new Thickness(10, 2, 10, 2), Margin = new Thickness(8, 0, 0, 0) };
    /// <summary>Champ et « Chercher » : étiré en largeur, le champ s'allonge et le bouton reste à droite, à sa taille.</summary>
    private readonly DockPanel ligneSource = new() { LastChildFill = true };
    /// <summary>Recherche en ligne, quand la source locale aurait dû suffire : la référence à envoyer, modifiable, ce qui partira et ce qui reste sur le PC.</summary>
    private readonly TextBox champEnLigne = new() { FontFamily = Theme.Systeme, FontSize = 13, VerticalContentAlignment = VerticalAlignment.Center, ToolTip = "Corrige la référence avant de l'envoyer" };
    /// <summary>Le texte d'exemple du champ vide, comme sur Mac.</summary>
    private readonly TextBlock exempleEnLigne = new() { Text = "art. 1240 C. civ., Com., 8 mars 2017…", FontFamily = Theme.Systeme, FontSize = 13, IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(11, 0, 0, 0) };
    private readonly Button boutonEnLigne = new() { Content = "Chercher sur internet", FontFamily = Theme.Systeme, FontSize = 12, Padding = new Thickness(8, 2, 8, 2), Focusable = false, ToolTip = "Seule la référence est envoyée, jamais le texte de ton document" };
    private readonly Button boutonReessayer = new() { Content = "Réessayer en local", FontFamily = Theme.Systeme, FontSize = 12, Padding = new Thickness(8, 2, 8, 2), Focusable = false };
    /// <summary>La recherche suivante vient du cadre : le clavier y revient si elle échoue encore.</summary>
    private bool depuisCadre;
    private readonly StackPanel cadreEnLigne = new();
    /// <summary>Une barre arrondie, comme la recherche : le champ à gauche, les deux boutons plats à droite.</summary>
    private readonly Border ligneEnLigne = new() { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Padding = new Thickness(4), HorizontalAlignment = HorizontalAlignment.Stretch };
    /// <summary>Le cadre blanc du champ, de la hauteur des boutons, comme sur Mac.</summary>
    private readonly Border cadreChamp = new() { CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1), Height = 26 };

    private static Brush FondBouton => new SolidColorBrush(Theme.Sombre ? Color.FromArgb(34, 255, 255, 255) : Color.FromArgb(20, 0, 0, 0));
    private static Brush SurvolBouton => new SolidColorBrush(Theme.Sombre ? Color.FromArgb(52, 255, 255, 255) : Color.FromArgb(36, 0, 0, 0));

    /// <summary>Les boutons à texte du Mac : gris clair, sans bord, arrondis, 24 de haut, en 13.</summary>
    private void HabillerBoutons()
    {
        Brush fond = FondBouton, survol = SurvolBouton;
        foreach (var b in new[] { boutonReessayer, boutonEnLigne, copierReference, boutonSource, choixComparaison })
        {
            b.Template = BoutonPlat(survol);
            b.Background = fond;
            b.Foreground = Theme.Texte;
            b.FontSize = 13;
            b.Height = 24;
            b.Padding = new Thickness(12, 0, 12, 0);
        }
        cadreChamp.Background = new SolidColorBrush(Theme.Sombre ? Color.FromRgb(30, 30, 32) : Colors.White);
        cadreChamp.BorderBrush = new SolidColorBrush(Theme.Sombre ? Color.FromRgb(84, 84, 88) : Color.FromRgb(211, 213, 213));
        champEnLigne.Background = Brushes.Transparent;
        champEnLigne.CaretBrush = Theme.Texte;
        champEnLigne.SelectionBrush = Theme.Secondaire;
    }

    /// <summary>« Recherche en cours… » : pas de cadre pendant ce temps.</summary>
    private Contenu? attente;
    /// <summary>Le résultat local montré avant le clic, pour dire si internet n'a rien trouvé de mieux.</summary>
    private Contenu? avantEnLigne;
    /// <summary>Relit une référence tapée, comme le détecteur la lirait à l'écran.</summary>
    public Func<string, Reference?>? Lire;
    /// <summary>Numéros d'une plage d'articles, en haut de l'encart : un clic mène à l'article.</summary>
    private readonly ScrollViewer sommaire = new() { HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, Height = 26 };
    private readonly StackPanel numeros = new() { Orientation = Orientation.Horizontal };
    private readonly StackPanel pile = new() { Margin = new Thickness(16, 14, 16, 14) };
    private readonly Grid racine = new();

    private bool enQuestion;
    public Action? QuandEchappe;
    public Action? QuandEpingle;
    public Action? QuandFermee;
    public Func<List<Rect>>? Occupes;
    public Func<Reference, string, Reference?>? Completer;
    public Func<string, Reference, List<Reference>>? Citer;
    public Action<Reference, Rect, Rect>? QuandRenvoi;

    private sealed class Confrontation
    {
        public Comparaison Ecarts = new();
        public (string, string) Titres;
        public List<Correspondance> Choisis = new();
        public List<string> Liens = new();
        public (int indice, int dernier, List<VersionArticle> versions)? Rang;
    }
    private Confrontation? ancienne;
    private double? largeurSimple;
    private (Reference article, List<Etage> etages, int? etage)? place;
    public bool Epinglee { get; private set; }
    private bool deplacee;
    private List<Reference> renvois = new();
    private Rect? voisin;
    private List<int> titresGroupe = new();
    private List<Paragraph> paragraphesGroupe = new();
    private string? lien;
    private Contenu? contenu;
    private Reference? reference;
    private Rect ancre;
    private int demande;
    private bool abonne;
    private (double largeur, double hauteurTexte)? etiree;
    private bool ajustement;
    /// <summary>Bouton à garder sous la souris quand le contenu change, avec sa place à l'écran.</summary>
    private (FrameworkElement bouton, double x, double haut)? ancrage;

    private const double TexteMinimum = 90, HautSommaire = 26;

    public Encart(Bibliotheque b, List<CodeConnu> codes)
    {
        bibliotheque = b;
        fenetre.ResizeMode = ResizeMode.CanResize;
        fenetre.MinWidth = 300;
        fenetre.MinHeight = 96;
        fenetre.Echappement = () =>
        {
            bool seul = Epinglee;
            Cacher();
            if (!seul) QuandEchappe?.Invoke();
        };
        fenetre.SourceInitialized += (_, _) => HwndSource.FromHwnd(fenetre.Poignee)?.AddHook(Messages);

        titre.Foreground = Theme.Texte;
        details.Foreground = periode.Foreground = rang.Foreground = Theme.Precision;
        avant.Click += (_, _) => ChangerVersion(-1);
        apres.Click += (_, _) => ChangerVersion(1);
        choixComparaison.Click += (_, _) => { if (choixComparaison.ContextMenu is { } m) { m.PlacementTarget = choixComparaison; m.Placement = PlacementMode.Bottom; m.IsOpen = true; } };
        choixComparaison.Visibility = Visibility.Collapsed;
        foreach (var v in new FrameworkElement[] { periode, choixComparaison, avant, rang, apres })
        {
            v.Margin = new Thickness(0, 0, 6, 0);
            lignePeriode.Children.Add(v);
        }
        texte.Foreground = Theme.Texte;
        texte.PreviewMouseLeftButtonDown += (_, _) => fenetre.PrendreClavier();
        // Les renvois n'ouvrent un encart qu'ici : collés ailleurs, ce seraient des liens morts.
        texte.CommandBindings.Add(new CommandBinding(ApplicationCommands.Copy, (_, e) =>
        {
            var s = texte.Selection.Text;
            if (s.Length > 0) PressePapiers.Texte(s.Replace("​", ""));
            e.Handled = true;
        }));
        defilementColonnes.Content = colonnes;
        defilementColonnes.Visibility = Visibility.Collapsed;

        copierReference.Click += (_, _) => CopierSeule();
        // Comme sur Mac : une seule ligne de boutons, tout en bas.
        foreach (var bouton in new[] { boutonReessayer, boutonEnLigne, copierReference })
        {
            bouton.Margin = new Thickness(0, 0, 8, 0);
            boutons.Children.Add(bouton);
        }
        champSource.ItemsSource = new[] { "Constitution" }.Concat(codes.Select(c => c.Nom)).Concat(Traite.Codes.Select(c => c.Nom)).Concat(BaseActes.Principaux.Select(c => c.Nom)).ToList();
        champSource.PreviewKeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; DonnerSource(); } };
        champSource.DropDownClosed += (_, _) => { if (champSource.SelectedIndex >= 0) DonnerSource(); };
        champSource.PreviewMouseLeftButtonDown += (_, _) => fenetre.PrendreClavier();
        boutonSource.Click += (_, _) => DonnerSource();
        // Le texte d'exemple du champ vide, comme sur Mac.
        var exempleSource = new TextBlock { Text = "code civil, cciv, loi n° 85-677…", FontFamily = Theme.Systeme, FontSize = 13, IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0), Foreground = Theme.Secondaire };
        void Exemple() => exempleSource.Visibility = string.IsNullOrEmpty(champSource.Text) ? Visibility.Visible : Visibility.Collapsed;
        champSource.AddHandler(System.Windows.Controls.Primitives.TextBoxBase.TextChangedEvent, new TextChangedEventHandler((_, _) => Exemple()));
        champSource.SelectionChanged += (_, _) => Exemple();
        var grilleSource = new Grid();
        grilleSource.Children.Add(champSource);
        grilleSource.Children.Add(exempleSource);
        DockPanel.SetDock(boutonSource, Dock.Right);
        ligneSource.Children.Add(boutonSource);
        ligneSource.Children.Add(grilleSource);
        ligneSource.Visibility = Visibility.Collapsed;
        champEnLigne.TextChanged += (_, _) => MontrerEnvoi();
        champEnLigne.PreviewKeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; Reessayer(); } };
        champEnLigne.PreviewMouseLeftButtonDown += (_, _) => fenetre.PrendreClavier();
        boutonReessayer.Click += (_, _) => Reessayer();
        boutonEnLigne.Click += (_, _) => ChercherEnLigne();
        // Comme sur Mac : le champ seul, sur toute la largeur, blanc et arrondi ; les boutons sont dans la ligne du bas.
        var grille = new Grid();
        champEnLigne.Template = ChampPlat();
        champEnLigne.Padding = new Thickness(0, 0, 4, 0);
        champEnLigne.Margin = new Thickness(2, 0, 0, 0);
        champEnLigne.MinHeight = 0;
        champEnLigne.VerticalAlignment = VerticalAlignment.Center;
        grille.Children.Add(champEnLigne);
        grille.Children.Add(exempleEnLigne);
        exempleEnLigne.Margin = new Thickness(5, 0, 0, 0);
        cadreChamp.Child = grille;
        champEnLigne.TextChanged += (_, _) => exempleEnLigne.Visibility = champEnLigne.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        cadreEnLigne.Children.Add(cadreChamp);
        cadreEnLigne.Visibility = Visibility.Collapsed;
        sommaire.Content = numeros;
        sommaire.Visibility = Visibility.Collapsed;
        // Une souris n'a souvent qu'une molette verticale : elle fait défiler la ligne de côté.
        sommaire.PreviewMouseWheel += (_, e) => { sommaire.ScrollToHorizontalOffset(sommaire.HorizontalOffset - e.Delta / 3.0); e.Handled = true; };

        foreach (var v in new FrameworkElement[] { titre, lignePeriode, details, sommaire, ligneSource, texte, defilementColonnes, cadreEnLigne, boutons })
        {
            v.Margin = new Thickness(0, 0, 0, 8);
            v.HorizontalAlignment = HorizontalAlignment.Stretch;
            pile.Children.Add(v);
        }
        boutons.Margin = new Thickness(0);
        boutons.HorizontalAlignment = HorizontalAlignment.Left;
        // Tout part du même bord gauche, comme sur Mac : une largeur limitée ne doit pas centrer le titre.
        titre.HorizontalAlignment = details.HorizontalAlignment = HorizontalAlignment.Left;
        lignePeriode.HorizontalAlignment = HorizontalAlignment.Left;
        // La zone de texte de Windows garde une petite marge intérieure : le texte s'aligne ainsi sur le titre.
        texte.Margin = new Thickness(-4, 0, -4, 8);

        epingle.Click += (_, _) => { if (Epinglee) Cacher(); else Epingler(); };
        comparer.Click += (_, _) => BasculerComparaison();
        horloge.Click += (_, _) => OuvrirCorrespondances();
        pyramide.Click += (_, _) => Monter();
        ouvrir.Click += (_, _) => OuvrirLien();
        copier.Click += (_, _) => CopierTexte();
        horloge.Visibility = pyramide.Visibility = Visibility.Collapsed;
        foreach (var x in new[] { pyramide, horloge, comparer, ouvrir, copier, epingle }) outils.Children.Add(x);

        racine.Children.Add(pile);
        racine.Children.Add(outils);
        fenetre.Fond.Child = racine;
        MontrerCopie(false);
        MontrerEpingle();
    }

    public bool Visible => fenetre.IsVisible;
    /// <summary>Cadre à l'écran, en pixels du bureau.</summary>
    public Rect CadreVisible => fenetre.Cadre;
    private double S => fenetre.Echelle;
    private double ReserveTitre => outils.Children.OfType<FrameworkElement>().Count(b => b.Visibility == Visibility.Visible) * 24 + 2;

    // Fenêtre : déplacement et étirement par Windows lui-même.

    private const int WM_NCHITTEST = 0x84, WM_ENTERSIZEMOVE = 0x231, WM_EXITSIZEMOVE = 0x232, WM_MOVING = 0x216, WM_SIZING = 0x214;
    private const int HTCLIENT = 1, HTCAPTION = 2, HTLEFT = 10, HTRIGHT = 11, HTTOP = 12, HTTOPLEFT = 13, HTTOPRIGHT = 14, HTBOTTOM = 15, HTBOTTOMLEFT = 16, HTBOTTOMRIGHT = 17;
    private const int WM_SETCURSOR = 0x20, IDC_SIZEALL = 32646;
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern IntPtr LoadCursor(IntPtr instance, int nom);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern IntPtr SetCursor(IntPtr curseur);
    private Point departDeplacement;
    private bool enDeplacement, enEtirement;

    private IntPtr Messages(IntPtr hwnd, int msg, IntPtr w, IntPtr l, ref bool traite)
    {
        switch (msg)
        {
            case WM_NCHITTEST:
                {
                    int x = (short)((long)l & 0xFFFF), y = (short)(((long)l >> 16) & 0xFFFF);
                    var c = fenetre.Cadre;
                    double s = S, gx = (x - c.Left) / s, gy = (y - c.Top) / s, dx = (c.Right - x) / s, dy = (c.Bottom - y) / s;
                    const double bande = 8, coin = 22;
                    bool g = gx <= bande, d = dx <= bande, h = gy <= bande, b = dy <= bande;
                    bool gc = gx <= coin, dc = dx <= coin, hc = gy <= coin, bc = dy <= coin;
                    int r = HTCLIENT;
                    if ((h && gc) || (g && hc)) r = HTTOPLEFT;
                    else if ((h && dc) || (d && hc)) r = HTTOPRIGHT;
                    else if ((b && gc) || (g && bc)) r = HTBOTTOMLEFT;
                    else if ((b && dc) || (d && bc)) r = HTBOTTOMRIGHT;
                    else if (g) r = HTLEFT;
                    else if (d) r = HTRIGHT;
                    else if (h) r = HTTOP;
                    else if (b) r = HTBOTTOM;
                    else
                    {
                        // Le haut de l'encart, titre compris, sert de poignée ; les icônes restent cliquables.
                        var p = racine.PointFromScreen(new Point(x, y));
                        var o = outils.TranslatePoint(new Point(0, 0), racine);
                        bool surOutils = p.X >= o.X && p.X <= o.X + outils.ActualWidth && p.Y >= o.Y && p.Y <= o.Y + outils.ActualHeight;
                        double basTitre = titre.TranslatePoint(new Point(0, titre.ActualHeight), racine).Y + 4;
                        if (!surOutils && p.Y <= basTitre) r = HTCAPTION;
                    }
                    traite = true;
                    return (IntPtr)r;
                }
            case WM_SETCURSOR when ((long)l & 0xFFFF) == HTCAPTION:
                // La poignée montre la croix fléchée de Windows ; les icônes, hors poignée, gardent la flèche.
                SetCursor(LoadCursor(IntPtr.Zero, IDC_SIZEALL));
                traite = true;
                return (IntPtr)1;
            case WM_ENTERSIZEMOVE:
                Natif.GetCursorPos(out var curseur);
                departDeplacement = new Point(curseur.X, curseur.Y);
                enDeplacement = true;
                break;
            case WM_MOVING:
                if (enDeplacement && !ajustement)
                {
                    Natif.GetCursorPos(out var p);
                    // Déplacer un encart, c'est vouloir le garder. Un simple clic qui tremble ne compte pas.
                    if (!Epinglee && Math.Abs(p.X - departDeplacement.X) + Math.Abs(p.Y - departDeplacement.Y) > 3 * S) Epingler();
                    deplacee = true;
                }
                break;
            case WM_SIZING:
                enEtirement = true;
                break;
            case WM_EXITSIZEMOVE:
                enDeplacement = false;
                if (enEtirement)
                {
                    enEtirement = false;
                    texte.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
                    fenetre.UpdateLayout();
                    if (ancienne == null) etiree = (fenetre.ActualWidth, enQuestion ? details.Margin.Top : texte.ActualHeight);
                    else
                    {
                        Preferences.Ecrire("largeurComparaison", fenetre.ActualWidth);
                        Preferences.Ecrire("hauteurComparaison", defilementColonnes.ActualHeight);
                    }
                }
                break;
        }
        return IntPtr.Zero;
    }

    /// <summary>La pile suit la taille de la fenêtre quand on l'étire.</summary>
    private void SuivreTaille()
    {
        fenetre.SizeChanged += (_, e) =>
        {
            if (ajustement || !enEtirement) return;
            Disposer(e.NewSize.Width, e.NewSize.Height);
        };
    }

    /// <summary>Le texte prend toute la hauteur laissée par le reste.</summary>
    private void Disposer(double largeur, double hauteur)
    {
        double interieur = largeur - 32;
        double autour = 28 + pile.Children.OfType<FrameworkElement>().Where(v => v != texte && v != defilementColonnes && v.Visibility == Visibility.Visible)
            .Sum(v => { v.Measure(new Size(interieur, double.PositiveInfinity)); return v.DesiredSize.Height + v.Margin.Bottom; }) + 8;
        if (enQuestion)
        {
            // La question n'a pas de texte : le vide se place entre le titre et la question, le bas reste collé.
            details.Margin = new Thickness(0, 0, 0, 8);
            double plein = 28 + pile.Children.OfType<FrameworkElement>().Where(v => v.Visibility == Visibility.Visible)
                .Sum(v => { v.Measure(new Size(v == titre ? titre.MaxWidth : interieur, double.PositiveInfinity)); return v.DesiredSize.Height; });
            details.Margin = new Thickness(0, Math.Max(0, hauteur - plein), 0, 8);
            titre.MaxWidth = interieur - ReserveTitre;
            return;
        }
        var zone = ancienne == null ? (FrameworkElement)texte : defilementColonnes;
        zone.Height = Math.Max(24, hauteur - autour);
        titre.MaxWidth = interieur - ReserveTitre;
    }

    // Affichage

    public void Montrer(Reference lue, Rect pres, Rect? voisin = null, Func<Task<Reference>>? verifier = null)
    {
        accordEnLigne = false;
        ancre = pres;
        this.voisin = voisin;
        deplacee = false;
        etiree = null;
        ancrage = null;
        SurveillerClics();
        // Une réponse locale arrive presque aussitôt : l'encart attend un instant pour s'ouvrir directement à sa taille.
        fenetre.Creer();
        fenetre.Voilee = true;
        Charger(lue, verifier);
        fenetre.Montrer();
        var numero = demande;
        var minuterie = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        minuterie.Tick += (_, _) => { minuterie.Stop(); fenetre.Voilee = false; };
        minuterie.Start();
    }

    private bool suitTaille;

    /// <summary>L'utilisateur a demandé d'aller en ligne : l'accord vaut pour cet encart et sa référence, candidats compris, pas pour les suivants.</summary>
    private bool accordEnLigne;

    /// <summary>Un clic ailleurs ferme l'encart, sauf s'il est épinglé.</summary>
    private void SurveillerClics()
    {
        if (!suitTaille) { SuivreTaille(); suitTaille = true; }
        if (abonne || Epinglee) return;
        Souris.Clic += ClicAilleurs;
        abonne = true;
    }

    private void ArreterClics()
    {
        if (abonne) Souris.Clic -= ClicAilleurs;
        abonne = false;
    }

    private void ClicAilleurs(Point p)
    {
        if (Epinglee || !fenetre.IsVisible || fenetre.Cadre.Contains(p) || CaptureUtilisateur.EnCours) return;
        // Un menu de l'encart est ouvert : le clic est pour lui.
        if (Menus.Ouvert) return;
        // La liste des codes peut déborder sous l'encart : choisir un code n'est pas cliquer ailleurs.
        if (champSource.IsDropDownOpen && champSource.Template.FindName("PART_Popup", champSource) is System.Windows.Controls.Primitives.Popup { Child: FrameworkElement liste } && liste.IsVisible)
        {
            var coin = liste.PointToScreen(new Point(0, 0));
            var bout = liste.PointToScreen(new Point(liste.ActualWidth, liste.ActualHeight));
            if (new Rect(coin, bout).Contains(p)) return;
        }
        Cacher();
    }

    private void MontrerEpingle() => epingle.Changer(Epinglee ? "croix" : "epingle");

    private void MontrerCopie(bool faite) => copier.Changer(faite ? "coche" : "copier");

    private void Epingler()
    {
        if (Epinglee) return;
        Epinglee = true;
        ArreterClics();
        MontrerEpingle();
        epingle.ToolTip = "Fermer";
        QuandEpingle?.Invoke();
    }

    private void Charger(Reference lue, Func<Task<Reference>>? verifier = null)
    {
        var avant = avantEnLigne;
        var clavier = depuisCadre;
        depuisCadre = false;
        avantEnLigne = null;
        cadreEnLigne.Visibility = Visibility.Collapsed;
        int numero = ++demande;
        enQuestion = false;
        ancienne = null;
        largeurSimple = null;
        attente = new Contenu { Titre = lue.Titre, Corps = accordEnLigne ? $"Recherche sur internet en cours… ({Bibliotheque.DelaiEnLigne} secondes au plus)" : "Recherche en cours…" };
        Remplir(attente, lue);
        Poursuivre().ContinueWith(t => { if (t.Exception is { } e) Journal.Ecrire(e); }, TaskScheduler.Default);

        async Task Poursuivre()
        {
            // Une réponse déjà en mémoire arrive tout de suite : elle attend que la fenêtre soit affichée.
            await Task.Yield();
            var r = verifier != null ? await verifier() : lue;
            if (r.EstArticle && r.Code == null)
            {
                if (numero == demande && fenetre.IsVisible) DemanderSource(r);
                return;
            }
            Contenu c;
            try { c = await bibliotheque.Chercher(r, accordEnLigne); }
            catch (Exception e)
            {
                c = new Contenu
                {
                    Titre = r.Titre, Corps = $"La recherche a échoué : {e.Message}.",
                    // Réseau coupé après le clic : le cadre reste, pour réessayer.
                    EnLigne = accordEnLigne ? "Chercher sur internet" : null,
                    Lien = Bibliotheque.SiteOfficiel(r).lien, NomLien = Bibliotheque.SiteOfficiel(r).nom,
                };
            }
            // Un arrêt introuvable dans les bases l'est souvent aussi sur les sites officiels : le web a plus de chances.
            if (!r.EstArticle && !c.Trouve && (c.Candidats ?? new()).Count == 0)
            {
                c = c.Copie();
                c.Lien = Bibliotheque.RechercheWeb(r);
                c.NomLien = "Chercher sur Google";
            }
            if (avant != null && c.Corps == avant.Corps)
            {
                c = c.Copie();
                c.Details.Add("Cherché aussi sur internet : rien de plus précis");
            }
            if (numero == demande && fenetre.IsVisible)
            {
                Remplir(c, r);
                Devoiler();
                // Toujours introuvable : le clavier reste au champ, pour corriger encore ; trouvé, il retourne au document.
                if (clavier && !c.Trouve && c.Candidats is not { Count: > 0 } && cadreEnLigne.Visibility == Visibility.Visible)
                    _ = fenetre.Dispatcher.BeginInvoke(DispatcherPriority.Input, () => { fenetre.PrendreClavier(); champEnLigne.Focus(); champEnLigne.SelectAll(); });
                else if (clavier) _ = fenetre.Dispatcher.BeginInvoke(DispatcherPriority.Background, () => Flottante.RendreClavier());
            }
        }
    }

    /// <summary>Montre l'encart rempli, une fois sa taille prise.</summary>
    private void Devoiler() => fenetre.Dispatcher.BeginInvoke(DispatcherPriority.Render, () => fenetre.Voilee = false);

    private void DemanderSource(Reference r)
    {
        enQuestion = true;
        Remplir(new Contenu { Titre = r.Titre, Details = new() { "De quel texte vient cet article ?" }, Corps = "" }, r);
        // La dernière réponse est proposée : dans un même cours, c'est souvent la même.
        champSource.Text = Preferences.Texte("derniereSource") ?? "";
        Devoiler();
        fenetre.PrendreClavier();
        fenetre.Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
        {
            champSource.Focus();
            if (champSource.Template.FindName("PART_EditableTextBox", champSource) is TextBox t) { t.Focus(); t.SelectAll(); }
        });
    }

    /// <summary>La référence tapée dans le cadre : celle d'origine si rien n'a changé, sinon relue comme à l'écran.</summary>
    private Reference? SaisieEnLigne()
    {
        var s = champEnLigne.Text.Trim();
        if (reference is not { } r) return null;
        if (s == r.Titre) return r;
        if (s.Length == 0 || (Lire?.Invoke(s) ?? Lire?.Invoke("art. " + s)) is not { } lu) return null;
        // Le voisinage reste pour classer les résultats sur ce PC.
        return lu with { Voisinage = r.Voisinage?.ToList() };
    }

    /// <summary>Regroupe les intitulés par texte, sans « (VD) » ni « v. init. », articles triés ; une ligne vide entre deux textes.</summary>
    private static string Manquantes(List<string> l)
    {
        var groupes = new List<(string texte, List<string> articles)>();
        var seuls = new List<string>();
        foreach (var brut in l)
        {
            var x = System.Text.RegularExpressions.Regex.Replace(brut, @"\s*\(VD\)|,\s*v\.\s*init\.", "").Trim();
            var i = x.LastIndexOf(" - art. ", StringComparison.Ordinal);
            if (i < 0) { if (!seuls.Contains(x)) seuls.Add(x); continue; }
            var (texte, article) = (x[..i].Trim(), x[(i + 8)..].Trim());
            var g = groupes.FirstOrDefault(y => y.texte == texte);
            if (g.texte == null) { g = (texte, new List<string>()); groupes.Add(g); }
            if (!g.articles.Contains(article)) g.articles.Add(article);
        }
        static string Cle(string s) => System.Text.RegularExpressions.Regex.Replace(s, @"\d+", m => m.Value.PadLeft(8, '0'));
        return string.Join("\n\n", groupes.Select(g => $"{g.texte} : art. {string.Join(", ", g.articles.OrderBy(Cle, StringComparer.Ordinal))}").Concat(seuls));
    }

    /// <summary>Un i gris dans un rond ; sa bulle s'ouvre sans délai au survol et se ferme quand la souris s'en va.</summary>
    private static FrameworkElement Information(string bulle) => Infos.Icone(bulle);

    private void MontrerEnvoi()
    {
        var r = SaisieEnLigne();
        var sites = r != null ? Bibliotheque.Sites(r) : null;
        boutonReessayer.IsEnabled = r != null;
        boutonEnLigne.IsEnabled = sites != null;
        boutonEnLigne.Content = sites != null ? $"Chercher sur internet ({sites})" : "Chercher sur internet";
        champEnLigne.Foreground = r == null ? Theme.Secondaire : Theme.Texte;
        exempleEnLigne.Foreground = Theme.Secondaire;
    }

    /// <summary>Un champ sans cadre : la barre autour en tient lieu.</summary>
    private static ControlTemplate ChampPlat()
    {
        var t = new ControlTemplate(typeof(TextBox));
        var fond = new FrameworkElementFactory(typeof(Border));
        fond.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
        fond.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
        var hote = new FrameworkElementFactory(typeof(ScrollViewer), "PART_ContentHost");
        hote.SetValue(ScrollViewer.VerticalAlignmentProperty, VerticalAlignment.Center);
        hote.SetValue(ScrollViewer.HorizontalScrollBarVisibilityProperty, ScrollBarVisibility.Hidden);
        hote.SetValue(ScrollViewer.VerticalScrollBarVisibilityProperty, ScrollBarVisibility.Disabled);
        fond.AppendChild(hote);
        t.VisualTree = fond;
        return t;
    }

    /// <summary>Bouton à texte, plat et arrondi, un peu plus foncé au survol, comme les icônes de l'encart.</summary>
    private static ControlTemplate BoutonPlat(Brush survol)
    {
        var t = new ControlTemplate(typeof(Button));
        var fond = new FrameworkElementFactory(typeof(Border), "fond");
        fond.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
        fond.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
        fond.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
        var c = new FrameworkElementFactory(typeof(ContentPresenter));
        c.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        c.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        fond.AppendChild(c);
        t.VisualTree = fond;
        var dessus = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        dessus.Setters.Add(new Setter(Border.BackgroundProperty, survol, "fond"));
        t.Triggers.Add(dessus);
        var inactif = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
        inactif.Setters.Add(new Setter(UIElement.OpacityProperty, 0.4));
        t.Triggers.Add(inactif);
        return t;
    }

    /// <summary>Le clic qui autorise internet, pour cet encart seulement.</summary>
    private void ChercherEnLigne()
    {
        if (cadreEnLigne.Visibility != Visibility.Visible || SaisieEnLigne() is not { } r || Bibliotheque.Sites(r) == null) return;
        accordEnLigne = true;
        avantEnLigne = contenu is { Trouve: true } a ? a : null;
        depuisCadre = true;
        Charger(r);
    }

    /// <summary>La référence corrigée, cherchée sur ce PC seulement, comme à l'ouverture.</summary>
    private void Reessayer()
    {
        if (cadreEnLigne.Visibility != Visibility.Visible || SaisieEnLigne() is not { } r) return;
        accordEnLigne = false;
        depuisCadre = true;
        Charger(r);
    }

    private void DonnerSource()
    {
        if (!enQuestion || reference is not { } r) return;
        var saisie = (champSource.Text.Length == 0 && champSource.SelectedItem is string choisi ? choisi : champSource.Text).Trim();
        if (saisie.Length == 0) return;
        if (Completer?.Invoke(r, saisie) is not { } complete)
        {
            Remplir(new Contenu { Titre = r.Titre, Details = new() { $"Je ne reconnais pas « {saisie} ». Essaie avec le nom du code, une abréviation (cciv, cpc…) ou une loi (loi n° 85-677)." }, Corps = "" }, r);
            return;
        }
        Preferences.Ecrire("derniereSource", saisie);
        Charger(complete);
        // Le clavier n'était pris que pour la réponse : il retourne au texte que l'utilisateur écrivait.
        fenetre.Dispatcher.BeginInvoke(DispatcherPriority.Background, () => { if (!enQuestion) Flottante.RendreClavier(); });
    }

    private static Allure Normal => Allure.Normal;
    private static Allure Petit => Allure.Petit;
    private static Allure LienSysteme(string lien, double taille = 12) => new() { Police = Theme.Systeme, Taille = taille, Lien = lien, Couleur = Theme.Lien };

    /// <summary>Une liste à choisir si l'arrêt n'est pas trouvé ; sinon l'arrêt, avec un lien vers les autres.</summary>
    private TexteRiche AvecCandidats(Contenu c, List<Candidat> l)
    {
        var t = new TexteRiche();
        if (c.Trouve)
        {
            t.Ajouter($"Pas le bon {(reference?.EstArticle == true ? "texte" : "arrêt")} ? Voir {(l.Count == 1 ? "l'autre" : $"les {l.Count} autres")}{(l.FirstOrDefault()?.Titre == null || c.MemeAffaire != true ? " de ce jour" : " de la même affaire")}", LienSysteme("autres"));
            t.Ajouter("\n\n" + c.Corps, Normal);
            return t;
        }
        for (int i = 0; i < l.Count; i++)
        {
            var x = l[i];
            if (i > 0) t.Ajouter("\n\n", Normal);
            t.Ajouter(x.Titre ?? $"n° {x.Numero}", LienSysteme($"choix:{x.Numero}", 13) with { Graisse = FontWeights.Bold });
            t.Ajouter($"  {x.Publication}\n", Petit);
            if (x.Themes.Count > 0) t.Ajouter(string.Join(", ", x.Themes.Take(5)) + "\n", Petit);
            t.Ajouter(x.Resume.Length == 0 ? "Pas de résumé." : x.Resume, Normal);
        }
        return t;
    }

    /// <summary>Les articles à la suite, chacun sous son numéro ; un clic sur le numéro ouvre l'article seul.</summary>
    private TexteRiche AvecGroupe(List<ArticleGroupe> g, string? suite, Reference r)
    {
        var t = new TexteRiche();
        titresGroupe = new();
        var niveaux = g.SelectMany(a => a.SousTitres ?? new()).Select(s => s.Niveau).ToList();
        int large = niveaux.Count == 0 ? 1 : niveaux.Min();
        for (int i = 0; i < g.Count; i++)
        {
            var a = g[i];
            if (i > 0) t.Ajouter("\n\n", Normal);
            titresGroupe.Add(t.Chaine.Length);
            foreach (var s in a.SousTitres ?? new())
            {
                // Le plus large des titres affichés est le plus grand.
                double taille = Math.Max(12, 15 - (s.Niveau - large));
                t.Ajouter(s.Texte + "\n", new Allure { Police = Theme.Systeme, Taille = taille, Graisse = FontWeights.SemiBold, Couleur = Theme.Secondaire, Centre = true, EspaceApres = 6 });
            }
            var nom = $"{r.Mot} {r.Seul(a.Numero).NumeroLisible}";
            t.Ajouter(nom, new Allure { Police = Theme.Systeme, Taille = 13, Graisse = FontWeights.Bold, Couleur = Theme.Texte, Lien = $"renvoi:{i}", InfoBulle = "Ouvrir seul", Souligne = true });
            t.Ajouter(TexteRiche.MisEnForme("\n" + a.Texte, Normal));
        }
        if (suite != null) t.Ajouter("\n\n" + suite, LienSysteme("suite"));
        return t;
    }

    private void RemplirSommaire(List<ArticleGroupe> g, Reference r)
    {
        numeros.Children.Clear();
        for (int i = 0; i < g.Count; i++)
        {
            int k = i;
            // Comme sur Mac : une pastille grise, sans bord.
            var b = new Button { Content = r.Seul(g[i].Numero).NumeroLisible, FontFamily = Theme.Systeme, FontSize = 12, Padding = new Thickness(10, 0, 10, 0), Height = 20, Margin = new Thickness(0, 0, 4, 0), Focusable = false, Template = BoutonPlat(SurvolBouton), Background = FondBouton, Foreground = Theme.Texte };
            b.Click += (_, _) => Aller(k);
            numeros.Children.Add(b);
        }
    }

    /// <summary>Amène l'article en haut de la zone de texte.</summary>
    private void Aller(int i)
    {
        if (i < 0 || i >= titresGroupe.Count) return;
        var p = Position(texte.Document, titresGroupe[i]);
        if (p == null) return;
        var r = p.GetCharacterRect(LogicalDirection.Forward);
        if (r.IsEmpty) return;
        var defil = Defilement(texte);
        defil?.ScrollToVerticalOffset(Math.Max(0, defil.VerticalOffset + r.Top - 2));
    }

    private static ScrollViewer? Defilement(DependencyObject d)
    {
        if (d is ScrollViewer s) return s;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++) if (Defilement(VisualTreeHelper.GetChild(d, i)) is { } x) return x;
        return null;
    }

    /// <summary>Place dans le document du caractère n de la chaîne d'origine.</summary>
    private static TextPointer? Position(FlowDocument d, int n)
    {
        int vus = 0;
        bool premier = true;
        foreach (var b in d.Blocks)
        {
            if (!premier) vus++; // le retour à la ligne entre deux paragraphes
            premier = false;
            if (b is Paragraph p)
            {
                foreach (var run in p.Inlines.SelectMany(Runs))
                {
                    var s = run.Text == "​" ? "" : run.Text;
                    if (n <= vus + s.Length) return run.ContentStart.GetPositionAtOffset(Math.Max(0, n - vus));
                    vus += s.Length;
                }
            }
            else if (b is Table t)
            {
                int longueur = t.RowGroups.SelectMany(g => g.Rows).SelectMany(r => r.Cells).Sum(c => new TextRange(c.ContentStart, c.ContentEnd).Text.Length + 1) - 1;
                if (n <= vus + longueur) return t.ContentStart;
                vus += longueur;
            }
        }
        return null;
    }

    private static IEnumerable<Run> Runs(Inline i) => i switch
    {
        Run r => new[] { r },
        Span s => s.Inlines.SelectMany(Runs),
        _ => Array.Empty<Run>(),
    };

    // Correspondances et plan du code

    /// <summary>L'horloge ouvre l'ancien article à côté ; s'il y en a plusieurs, elle demande lequel.</summary>
    private void OuvrirCorrespondances()
    {
        if (contenu?.Correspondances is not { Count: > 0 } l) return;
        if (l.Count == 1) { OuvrirCorrespondance(l[0]); return; }
        var m = Menus.Creer();
        foreach (var x in l)
        {
            var i = new MenuItem { Header = x.Phrase, ToolTip = reference != null ? x.Explication(reference.NumeroLisible) : null };
            i.Click += (_, _) => OuvrirCorrespondance(x);
            m.Items.Add(i);
        }
        Menus.Ouvrir(m, horloge);
    }

    private void OuvrirCorrespondance(Correspondance x)
    {
        if (reference is not { } r) return;
        var zone = Zone(horloge);
        Epingler();
        QuandRenvoi?.Invoke(x.Reference(r, BaseLegi.Habituelle), zone, CadreVisible);
    }

    /// <summary>Cadre d'un élément, en pixels du bureau.</summary>
    private static Rect Zone(FrameworkElement e)
    {
        var a = e.PointToScreen(new Point(0, 0));
        var b = e.PointToScreen(new Point(e.ActualWidth, e.ActualHeight));
        return new Rect(a, b);
    }

    private void MontrerPlace(Contenu c, Reference r)
    {
        if (r.Section == null)
        {
            place = null;
            if (c.Trouve && r.EstArticle && !r.EstGroupe && c.Lien?.Split('/').Last() is { } id && id.StartsWith("LEGIARTI"))
            {
                var l = BaseLegi.Habituelle.Etages(id);
                if (l.Count > 0) place = (r, l, null);
            }
        }
        pyramide.Visibility = place == null || ancienne != null || enQuestion ? Visibility.Collapsed : Visibility.Visible;
        pyramide.IsEnabled = true;
        if (place is not { } p) return;
        // Grise, elle se remplit par le bas à mesure qu'on remonte dans le plan.
        pyramide.Changer("pyramide");
        pyramide.Remplir(p.etage is { } niveau ? (niveau + 1.0) / p.etages.Count : 0);
        var nom = $"l'article {p.article.NumeroLisible}";
        pyramide.ToolTip = p.etage is { } e
            ? p.etages[e].Titre + "\n" + (e + 1 < p.etages.Count ? $"Cliquer pour remonter à : {p.etages[e + 1].Titre}" : $"Cliquer pour revenir à {nom}")
            : p.etages[0].Titre + "\nCliquer pour ouvrir cette partie\nClic droit : tout le plan";
        // Clic droit : tout le plan, pour aller directement à un niveau.
        var menu = Menus.Creer();
        void Ajouter(string titre, int tag, int retrait, bool coche)
        {
            var i = new MenuItem { Header = titre, IsCheckable = false, IsChecked = coche, Padding = new Thickness(Math.Min(retrait, 15) * 12, 2, 8, 2) };
            i.Click += (_, _) => OuvrirEtage(tag < 0 ? null : tag);
            menu.Items.Add(i);
        }
        for (int i = p.etages.Count - 1; i >= 0; i--) Ajouter(p.etages[i].Titre, i, p.etages.Count - 1 - i, p.etage == i);
        Ajouter($"Article {p.article.NumeroLisible}", -1, p.etages.Count, p.etage == null);
        pyramide.ContextMenu = menu;
    }

    private void Monter()
    {
        if (place is not { } p) return;
        int suivant = p.etage is { } e ? e + 1 : 0;
        OuvrirEtage(suivant < p.etages.Count ? suivant : null);
    }

    /// <summary>Ouvre une partie du code à la place de l'article, sans le perdre de vue ; null ramène à l'article seul.</summary>
    private async void OuvrirEtage(int? e)
    {
        if (place is not { } p) return;
        int numero = ++demande;
        var voir = p.article.Numero ?? "";
        var r = p.article;
        if (e is { } k)
        {
            if (k < 0 || k >= p.etages.Count) return;
            r = r.Seul(voir) with { Section = p.etages[k].Chemin, NomSection = p.etages[k].Titre };
        }
        pyramide.IsEnabled = false;
        try
        {
            var c = e == null ? await bibliotheque.Chercher(r, accordEnLigne) : await bibliotheque.Groupe(r, voir: voir);
            if (numero != demande || !fenetre.IsVisible) return;
            place = (p.article, p.etages, e);
            // La pyramide reste sous la souris : on peut cliquer plusieurs fois de suite.
            var z = Zone(pyramide);
            ancrage = (pyramide, z.X, fenetre.Cadre.Top);
            Remplir(c, r);
            var cle = CleArticle.Lire(voir);
            int i = c.Groupe?.FindIndex(a => a.Numero == voir || (cle != null && CleArticle.Lire(a.Numero) == cle)) ?? -1;
            if (i > 0) _ = fenetre.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => Aller(i));
        }
        catch (Exception x)
        {
            if (numero != demande || !fenetre.IsVisible || contenu is not { } c || reference is not { } actuelle) return;
            c = c.Copie();
            // Un nouvel échec remplace le précédent au lieu de s'y ajouter.
            c.Details.RemoveAll(d => d.StartsWith("Partie inaccessible : "));
            c.Details.Add($"Partie inaccessible : {x.Message}");
            Remplir(c, actuelle);
        }
    }

    /// <summary>Ajoute les articles suivants, sans perdre l'endroit où l'on en est.</summary>
    private async void VoirSuite()
    {
        if (reference is not { } r || contenu?.Groupe?.Count is not { } n) return;
        int numero = ++demande;
        Contenu c;
        try { c = await bibliotheque.Groupe(r, limite: n + Bibliotheque.Premiers.ajout); } catch { return; }
        if (numero != demande || !fenetre.IsVisible) return;
        var defil = Defilement(texte);
        double y = defil?.VerticalOffset ?? 0;
        Remplir(c, r);
        _ = fenetre.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => Defilement(texte)?.ScrollToVerticalOffset(y));
    }

    /// <summary>Rend cliquables les articles et arrêts cités dans le texte affiché.</summary>
    private void LierRenvois(TexteRiche t, Contenu c, Reference r)
    {
        if (!c.Trouve || enQuestion || Citer == null) return;
        var s = t.Chaine;
        var depuis = r;
        // La date de l'arrêt dit de quelle rédaction il parle.
        if ((c.Citation?.Date ?? r.Date) is { } d)
        {
            var m = System.Text.RegularExpressions.Regex.Match(d, "^[0-9]{4}-[0-9]{2}-[0-9]{2}");
            depuis = depuis with { Date = m.Success ? m.Value : Dates.DateISO(d) };
        }
        int premier = renvois.Count;
        // Dans un arrêt, « l'arrêt du 21 janvier 2021 » sans autre précision est presque toujours celui des juges du fond.
        var cites = Citer(s, depuis).Where(x => r.EstArticle || x.JugeInconnu != true).ToList();
        renvois.AddRange(cites);
        for (int i = 0; i < cites.Count; i++)
        {
            var (debut, longueur) = Renvois.Etendue(cites[i], s);
            if (longueur <= 0 || t.LienA(debut) != null) continue;
            var titreCite = cites[i].Titre;
            int k = premier + i;
            t.Modifier(debut, longueur, a => a with { Lien = $"renvoi:{k}", InfoBulle = "Ouvrir : " + titreCite, Souligne = true });
        }
    }

    private void Cliquer(string l, Hyperlink h)
    {
        if (reference is not { } r || contenu is not { } c) return;
        if (l == "autres")
        {
            var liste = new Contenu
            {
                Titre = r.Titre, Details = new() { $"Choisis {(r.EstArticle ? "le texte" : "l'arrêt")} cité : Oculuris s'en souviendra" }, Corps = "",
                Lien = Bibliotheque.SiteOfficiel(r).lien, NomLien = Bibliotheque.SiteOfficiel(r).nom,
                Candidats = c.Candidats,
            };
            Remplir(liste, r);
        }
        else if (l == "suite") VoirSuite();
        else if (l.StartsWith("renvoi:") && int.TryParse(l[7..], out var i) && i >= 0 && i < renvois.Count)
        {
            // L'encart de départ reste ouvert, pour pouvoir y revenir.
            var zone = h.ContentStart.GetCharacterRect(LogicalDirection.Forward);
            var ecran = texte.PointToScreen(zone.TopLeft);
            var bas = texte.PointToScreen(zone.BottomRight);
            Epingler();
            QuandRenvoi?.Invoke(renvois[i], new Rect(ecran, new Point(Math.Max(bas.X, ecran.X + 1), bas.Y)), CadreVisible);
        }
        else if (l.StartsWith("choix:"))
        {
            ChoixArrets.Garder(l[6..], r);
            Charger(r);
        }
    }

    private async void CopierSeule()
    {
        if (contenu?.Citation is not { } ci) return;
        PressePapiers.Texte(Copie.Reglages(true).Reference(ci));
        copierReference.Content = "Référence copiée";
        int numero = demande;
        await Task.Delay(1800);
        if (demande == numero) copierReference.Content = "Copier la référence";
    }

    // Comparaison

    /// <summary>Compare d'abord avec l'article correspondant, s'il y en a un, sinon avec la version précédente du même numéro.</summary>
    private void BasculerComparaison()
    {
        if (contenu is not { } c || reference is not { } r) return;
        if (ancienne != null)
        {
            demande++;
            ancienne = null;
            Remplir(c, r);
            largeurSimple = null;
            return;
        }
        largeurSimple = fenetre.ActualWidth;
        Comparer(Premieres(c));
    }

    /// <summary>Les articles qui portent la même règle : les autres, liés au seul numéro, n'ont rien à y faire.</summary>
    private static List<Correspondance> Comparables(Contenu c) => (c.Correspondances ?? new()).Where(x => x.Croisee != true).ToList();

    private static List<Correspondance> Premieres(Contenu c)
    {
        var l = Comparables(c);
        var anciens = l.Where(x => x.Ancien).ToList();
        return anciens.Count == 0 ? l : anciens;
    }

    /// <summary><paramref name="choisis"/> vide : les versions du même article. <paramref name="indice"/> : version à mettre à gauche.</summary>
    private async void Comparer(List<Correspondance> choisis, int? indice = null)
    {
        if (contenu is not { } c || reference is not { } r) return;
        int numero = ++demande;
        foreach (var b in new Control[] { avant, apres, comparer, choixComparaison }) b.IsEnabled = false;
        var actuel = c;
        try
        {
            var nouvelle = await Confronter(c, r, choisis, indice);
            if (numero != demande || !fenetre.IsVisible) return;
            ancienne = nouvelle;
        }
        catch (Exception e)
        {
            if (ancienne == null) largeurSimple = null;
            var erreur = $"Comparaison impossible : {e.Message}";
            actuel = actuel.Copie();
            if (!actuel.Details.Contains(erreur)) actuel.Details.Add(erreur);
        }
        if (numero != demande || !fenetre.IsVisible) return;
        Remplir(actuel, r);
    }

    private static string Entete(Contenu c, string? numero = null)
    {
        var p = (c.Periode ?? "").Replace("Version en vigueur ", "");
        if (numero == null) return c.Periode ?? "";
        return $"Article {numero}" + (p.Length == 0 ? "" : $", {p}");
    }

    private async Task<Confrontation> Confronter(Contenu c, Reference r, List<Correspondance> choisis, int? indice)
    {
        static string Corps(Contenu x) => x.Trouve ? Tableaux.EnLigne(x.Corps) : "";
        static Task<Comparaison> Calculer(string a, string b, HashSet<string>? titres = null) => Task.Run(() =>
        {
            var e = Comparaison.Calculer(a, b);
            e.Neutraliser(titres ?? new());
            return e;
        });
        if (choisis.Count == 0)
        {
            if (c.Versions is not { Count: > 1 } versions || c.Indice is not { } i) throw new Erreur("cet article n'a qu'une version");
            // La toute première version ne peut être comparée qu'à la suivante, qui passe alors à droite.
            if (i == 0)
            {
                var suivante = await bibliotheque.Version(versions[1], versions, r);
                return new Confrontation { Ecarts = await Calculer(Corps(c), Corps(suivante)), Titres = (Entete(c), Entete(suivante)) };
            }
            int k = Math.Min(Math.Max(indice ?? i - 1, 0), i - 1);
            var vieille = await bibliotheque.Version(versions[k], versions, r);
            return new Confrontation { Ecarts = await Calculer(Corps(vieille), Corps(c)), Titres = (Entete(vieille), Entete(c)), Rang = (k, i - 1, versions) };
        }
        var premier = choisis[0];
        var autres = new List<(Correspondance lien, Contenu contenu)>();
        foreach (var x in choisis) autres.Add((x, await bibliotheque.Chercher(x.Reference(r, BaseLegi.Habituelle), accordEnLigne)));
        (int, int, List<VersionArticle>)? rangs = null;
        // Un seul ancien article : les flèches remontent dans ses propres versions.
        if (autres.Count == 1 && premier.Ancien && autres[0].contenu.Versions is { } vs && autres[0].contenu.Indice is { } dernier)
        {
            int k = Math.Min(Math.Max(indice ?? dernier, 0), dernier);
            if (k != dernier) autres[0] = (autres[0].lien, await bibliotheque.Version(vs[k], vs, premier.Reference(r, BaseLegi.Habituelle)));
            rangs = (k, dernier, vs);
        }
        var titres = autres.Count > 1 ? autres.Select(a => $"Article {a.lien.Nom}").ToList() : new();
        var texteAutres = autres.Count == 1 ? Corps(autres[0].contenu) : string.Join("\n", titres.Zip(autres).Select(p => p.First + "\n" + Corps(p.Second.contenu)));
        var nom = autres.Count == 1 ? Entete(autres[0].contenu, premier.Nom) : $"{(premier.Ancien ? "Anciens" : "Nouveaux")} articles " + string.Join(" ; ", choisis.Select(x => x.Nom));
        var sien = Entete(c, r.NumeroLisible);
        var liens = autres.Select(a => a.contenu.Lien).OfType<string>().ToList();
        return premier.Ancien
            ? new Confrontation { Ecarts = await Calculer(texteAutres, Corps(c), titres.ToHashSet()), Titres = (nom, sien), Choisis = choisis, Liens = liens, Rang = rangs }
            : new Confrontation { Ecarts = await Calculer(Corps(c), texteAutres, titres.ToHashSet()), Titres = (sien, nom), Choisis = choisis, Liens = liens };
    }

    /// <summary>Le menu : le même numéro, puis chaque article lié. Plusieurs peuvent être cochés, tant qu'ils sont tous anciens ou tous nouveaux.</summary>
    private void RemplirChoix(Contenu c, Reference r, Confrontation a)
    {
        var l = Comparables(c);
        var anciens = l.Where(x => x.Ancien).ToList();
        var libelle = a.Choisis.Count == 0 ? $"Comparé à l'article {r.NumeroLisible}"
            : "Comparé à " + (a.Choisis.Count == 1 ? "l'article " : $"{a.Choisis.Count} articles : ") + string.Join(", ", a.Choisis.Select(x => x.Numero));
        // Comme sur Mac : le libellé, puis un chevron vers le bas.
        var contenuChoix = new TextBlock();
        contenuChoix.Inlines.Add(new Run(libelle));
        contenuChoix.Inlines.Add(new Run("   \uE70D") { FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 9, BaselineAlignment = BaselineAlignment.Center });
        choixComparaison.Content = contenuChoix;
        var menu = Menus.Creer();
        void Ajouter(string titre, bool coche, Action action)
        {
            var i = new MenuItem { Header = titre, IsChecked = coche };
            i.Click += (_, _) => action();
            menu.Items.Add(i);
        }
        if ((c.Versions?.Count ?? 0) > 1) Ajouter($"Article {r.NumeroLisible}, même numéro", a.Choisis.Count == 0, () => Comparer(new()));
        foreach (var x in l)
        {
            Ajouter(x.Phrase, a.Choisis.Contains(x), () =>
            {
                var garde = a.Choisis.Where(y => y.Ancien == x.Ancien).ToList();
                if (garde.Contains(x)) garde.Remove(x); else garde.Add(x);
                // Tout décocher ramène au point de départ.
                Comparer(garde.Count == 0 ? ((contenu?.Versions?.Count ?? 0) > 1 ? new() : new() { x }) : l.Where(garde.Contains).ToList());
            });
        }
        var nouveaux = l.Where(x => !x.Ancien).ToList();
        if (anciens.Count > 1) Ajouter("Tous les anciens articles", a.Choisis.SequenceEqual(anciens), () => Comparer(anciens));
        if (nouveaux.Count > 1) Ajouter("Tous les nouveaux articles", a.Choisis.SequenceEqual(nouveaux), () => Comparer(nouveaux));
        choixComparaison.ContextMenu = menu;
        choixComparaison.IsEnabled = true;
    }

    private async void ChangerVersion(int pas)
    {
        if (ancienne is { } a)
        {
            if (a.Rang is not { } g || g.indice + pas < 0 || g.indice + pas > g.dernier) return;
            Comparer(a.Choisis, g.indice + pas);
            return;
        }
        if (contenu?.Versions is not { } versions || contenu.Indice is not { } i || reference is not { } r || i + pas < 0 || i + pas >= versions.Count) return;
        int numero = ++demande;
        avant.IsEnabled = apres.IsEnabled = false;
        Contenu c;
        try { c = await bibliotheque.Version(versions[i + pas], versions, r); }
        catch (Exception e)
        {
            if (contenu is not { } actuel) return;
            c = actuel.Copie();
            c.Details.RemoveAll(d => d.StartsWith("Version inaccessible : "));
            c.Details.Add($"Version inaccessible : {e.Message}");
        }
        if (numero == demande && fenetre.IsVisible) Remplir(c, r);
    }

    /// <summary>Deux colonnes, leurs alinéas face à face : en rouge ce qui a été supprimé, en vert ce qui a été ajouté.</summary>
    private void MontrerColonnes(Comparaison e, (string, string) titres)
    {
        colonnes.Children.Clear();
        colonnes.RowDefinitions.Clear();
        colonnes.ColumnDefinitions.Clear();
        colonnes.ColumnDefinitions.Add(new ColumnDefinition());
        colonnes.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
        colonnes.ColumnDefinitions.Add(new ColumnDefinition());
        void Case(UIElement v, int rangee, int colonne) { Grid.SetRow(v, rangee); Grid.SetColumn(v, colonne); colonnes.Children.Add(v); }
        colonnes.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Case(new TextBlock { Text = titres.Item1, FontFamily = Theme.Systeme, FontSize = 12, FontWeight = FontWeights.Bold, Foreground = Theme.Precision, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 0, 6) }, 0, 0);
        Case(new TextBlock { Text = titres.Item2, FontFamily = Theme.Systeme, FontSize = 12, FontWeight = FontWeights.Bold, Foreground = Theme.Precision, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 0, 6) }, 0, 2);
        for (int i = 0; i < e.Lignes.Count; i++)
        {
            colonnes.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var l = e.Lignes[i];
            for (int cote = 0; cote < 2; cote++)
            {
                var morceaux = cote == 0 ? l.Gauche : l.Droite;
                // Sélectionnable, comme le texte de l'article.
                var runs = (morceaux ?? new()).Select(m => { var run = new Run(m.Texte); if (m.Change) run.Foreground = cote == 0 ? Theme.Rouge : Theme.Vert; return (Inline)run; }).ToList();
                // La zone de texte de Windows garde une marge intérieure : décalée d'autant, la colonne s'aligne sur son titre, comme sur Mac.
                var tb = TexteLibre.Paragraphe(runs, Theme.Serif, 15, Theme.Texte, new Thickness(-5, 0, 0, i + 1 < e.Lignes.Count ? 8 : 0));
                tb.PreviewMouseLeftButtonDown += (_, _) => fenetre.PrendreClavier();
                Case(tb, i + 1, cote * 2);
            }
        }
    }

    private void Remplir(Contenu c, Reference r)
    {
        reference = r;
        MontrerPlace(c, r);
        periode.Text = c.Periode ?? "";
        lignePeriode.Visibility = c.Periode == null && ancienne == null ? Visibility.Collapsed : Visibility.Visible;
        var liens = c.Correspondances ?? new();
        var comparables = Comparables(c);
        choixComparaison.Visibility = ancienne == null || comparables.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        periode.Visibility = choixComparaison.Visibility == Visibility.Collapsed ? Visibility.Visible : Visibility.Collapsed;
        int nombre = c.Versions?.Count ?? 0, i = c.Indice ?? 0;
        foreach (var v in new FrameworkElement[] { avant, rang, apres }) v.Visibility = nombre < 2 ? Visibility.Collapsed : Visibility.Visible;
        avant.IsEnabled = i > 0;
        apres.IsEnabled = i < nombre - 1;
        rang.Text = $"{i + 1} sur {nombre}";
        comparer.Visibility = (nombre < 2 && comparables.Count == 0) || enQuestion ? Visibility.Collapsed : Visibility.Visible;
        comparer.IsEnabled = true;
        horloge.Visibility = liens.Count == 0 || enQuestion ? Visibility.Collapsed : Visibility.Visible;
        horloge.ToolTip = string.Join("\n", liens.Select(x =>
        {
            var e = x.Explication(r.NumeroLisible);
            return $"{x.Phrase} : {(e.Length > 0 ? char.ToLower(e[0]) + e[1..] : e)}";
        }));
        comparer.Changer(ancienne == null ? "comparer" : "compare-plein");
        comparer.ToolTip = ancienne == null ? (liens.Count == 0 ? "Comparer avec la version précédente" : "Comparer avec une autre version, ou avec un ancien numéro")
            : "Quitter la comparaison\nEn rouge, ce qui a été supprimé ; en vert, ce qui a été ajouté";
        var d = c.Details.ToList();
        if (ancienne is { } a)
        {
            RemplirChoix(c, r, a);
            foreach (var v in new FrameworkElement[] { avant, rang, apres }) v.Visibility = (a.Rang?.versions.Count ?? 0) < 2 || a.Rang?.dernier == 0 ? Visibility.Collapsed : Visibility.Visible;
            if (a.Rang is { } g)
            {
                avant.IsEnabled = g.indice > 0;
                apres.IsEnabled = g.indice < g.dernier;
                rang.Text = $"{g.indice + 1} sur {g.dernier + 1}";
            }
            d = new();
            // Les colonnes portent déjà leurs dates : la ligne ne sert qu'au menu et aux flèches.
            periode.Visibility = Visibility.Collapsed;
            lignePeriode.Visibility = choixComparaison.Visibility == Visibility.Collapsed && avant.Visibility == Visibility.Collapsed ? Visibility.Collapsed : Visibility.Visible;
        }
        ligneSource.Visibility = enQuestion ? Visibility.Visible : Visibility.Collapsed;
        // Dernière ligne de la question : la marge du bas de l'encart suffit, comme sous les boutons.
        ligneSource.Margin = new Thickness(0);
        // Le cadre pour corriger la référence et chercher encore, dès que le texte exact manque :
        // introuvable, panne de réseau, plusieurs arrêts possibles, ou résultat local qu'internet pourrait préciser.
        // Comme sur Mac : un texte trouvé le cache, même avec d'autres arrêts possibles (le lien « Pas le bon arrêt ? » y mène).
        bool exact = c.Trouve && c.EnLigne == null;
        bool cadre = !exact && !enQuestion && ancienne == null && c != attente && c.Groupe == null && !r.EstGroupe;
        if (cadre && cadreEnLigne.Visibility != Visibility.Visible) champEnLigne.Text = r.Titre;
        cadreEnLigne.Visibility = cadre ? Visibility.Visible : Visibility.Collapsed;
        boutonReessayer.Visibility = boutonEnLigne.Visibility = cadreEnLigne.Visibility;
        if (cadre) MontrerEnvoi();
        if (r.CodeSuppose == true && r.Code != null) d.Insert(0, "Aucun code trouvé à côté du numéro : celui-ci est supposé" + (r.Contexte is { } ctx ? $"\nLu à l'écran : « …{ctx}… »" : ""));
        if (r.Alinea is { } al) d.Add($"Mention de l'alinéa {al}");

        titre.Inlines.Clear();
        titre.Inlines.Add(new Run(c.Titre.Replace("n° ", "n° ")) { FontWeight = FontWeights.Bold, FontSize = 15, Foreground = Theme.Texte });
        // Date inconnue : signalée comme une date périmée, puisqu'on ne peut pas garantir le texte.
        var date = c.Fraicheur() ?? (r.EstArticle && c.Trouve && r.Ancien != true && r.Nature != "traite" ? ("(date inconnue)", true) : null);
        // Une date périmée ou inconnue se distingue sans couleur : plus foncée que la date à jour.
        if (date is { } x) titre.Inlines.Add(new Run("  " + x.texte) { FontSize = 12, Foreground = x.perimee ? Theme.Texte : Theme.Precision });
        titre.ToolTip = date?.perimee == true ? (c.HorsVigueur == true ? "Version consultée pour mémoire : les flèches ramènent à la version en vigueur."
            : "Ce texte date de plus de 15 jours, ou sa date est inconnue : vérifiez sur Légifrance.") : null;
        details.Text = string.Join("\n", d);
        // Correspondances hors de la base : une phrase courte, la liste au survol du (i).
        bool manque = c.Manquantes is { Count: > 0 } && ancienne == null && !enQuestion;
        if (manque)
        {
            details.Inlines.Add(new Run((d.Count > 0 ? "\n" : "") + "Certaines dispositions liées sont manquantes dans la base locale "));
            details.Inlines.Add(new InlineUIContainer(Information(Manquantes(c.Manquantes!))) { BaselineAlignment = BaselineAlignment.Center });
        }
        details.Visibility = d.Count == 0 && !manque ? Visibility.Collapsed : Visibility.Visible;

        renvois = (c.Groupe ?? new()).Select(g => r.Seul(g.Numero)).ToList();
        if (ancienne is { } a2)
        {
            MontrerColonnes(a2.Ecarts, a2.Titres);
            texte.Visibility = Visibility.Collapsed;
            defilementColonnes.Visibility = Visibility.Visible;
        }
        else
        {
            var t = c.Groupe is { } g ? AvecGroupe(g, c.Suite, r) : c.Candidats is { Count: > 0 } l ? AvecCandidats(c, l) : TexteRiche.MisEnForme(c.Corps, Normal);
            LierRenvois(t, c, r);
            texte.Document = t.Document(Cliquer);
            texteRiche = t;
            // La question n'a pas de texte : pas de ligne vide sous le champ, comme sur Mac.
            texte.Visibility = enQuestion ? Visibility.Collapsed : Visibility.Visible;
            defilementColonnes.Visibility = Visibility.Collapsed;
        }
        RemplirSommaire(c.Groupe ?? new(), r);
        sommaire.Visibility = (c.Groupe?.Count ?? 0) < 2 ? Visibility.Collapsed : Visibility.Visible;
        lien = c.Lien;
        contenu = c;
        MontrerCopie(false);
        copier.IsEnabled = c.Trouve;
        // Un arrêt sans résumé : seule sa référence peut être copiée.
        copier.ToolTip = c.Citation?.Texte.Length == 0 ? "Copier la référence (pas de résumé)" : "Copier";
        copierReference.Content = "Copier la référence";
        HabillerBoutons();
        copierReference.Visibility = c.Citation?.EstArret == true ? Visibility.Visible : Visibility.Collapsed;
        int pages = ancienne?.Liens.Count ?? 0;
        ouvrir.ToolTip = pages == 0 ? c.NomLien : pages == 1 ? "Ouvrir les deux articles sur Légifrance" : $"Ouvrir les {pages + 1} articles sur Légifrance";
        boutons.Visibility = enQuestion || copierReference.Visibility != Visibility.Visible && cadreEnLigne.Visibility != Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
        ouvrir.Visibility = c.Lien == null ? Visibility.Collapsed : Visibility.Visible;
        Placer(d.Count == 0);
    }

    private TexteRiche texteRiche = new();

    /// <summary>Taille et place de l'encart, comme sur Mac : près de la loupe, sans sortir de l'écran ni couvrir un encart épinglé.</summary>
    private void Placer(bool sansDetails)
    {
        ajustement = true;
        try
        {
            // Un encart déplacé ou épinglé vit sa vie : son écran et sa largeur sont les siens.
            bool fixe = deplacee || Epinglee;
            var actuel = fenetre.Cadre;
            var repere = fixe && !actuel.IsEmpty ? new Point(actuel.X + actuel.Width / 2, actuel.Y + actuel.Height / 2) : new Point(ancre.X + ancre.Width / 2, ancre.Y + ancre.Height / 2);
            var ecranWin = System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point((int)repere.X, (int)repere.Y));
            var travail = Ecrans.ZoneUtile(ecranWin);
            double s = Natif.Echelle(ecranWin);
            // En unités de l'écran (comme les points sur Mac).
            var ecran = new Rect(travail.Left / s, travail.Top / s, travail.Width / s, travail.Height / s);
            double largeurChoisie = Preferences.Nombre("largeurComparaison", 780), hauteurChoisie = Preferences.Nombre("hauteurComparaison", 440);
            double maximum = Math.Min(Math.Max(ecran.Width * LimitesEncart.Largeur, 360), ecran.Width - 16);
            double largeur = Math.Min(ancienne != null ? largeurChoisie : etiree?.largeur ?? (fixe ? largeurSimple ?? actuel.Width / S : LargeurNaturelle(maximum, Math.Max(maximum, ecran.Width * 0.64), s)), ecran.Width - 16);
            double interieur = largeur - 32;
            titre.MaxWidth = interieur - ReserveTitre;
            texte.Height = double.NaN;
            defilementColonnes.Height = double.NaN;
            // Comme sur Mac : l'écart sous le texte ne sert que si le champ ou les boutons le suivent.
            bool suite = cadreEnLigne.Visibility == Visibility.Visible || boutons.Visibility == Visibility.Visible;
            texte.Margin = new Thickness(-4, 0, -4, suite ? 8 : 0);
            defilementColonnes.Margin = new Thickness(0, 0, 0, suite ? 8 : 0);
            // Somme des éléments autour du texte. Le vide d'une question étirée se rajoute ensuite.
            details.Margin = new Thickness(0, 0, 0, 8);
            double autour = 28;
            foreach (var v in pile.Children.OfType<FrameworkElement>())
            {
                if (v == texte || v == defilementColonnes || v.Visibility != Visibility.Visible) continue;
                v.Measure(new Size(v == titre ? titre.MaxWidth : interieur, double.PositiveInfinity));
                // La taille voulue compte déjà la marge de l'élément.
                autour += v.DesiredSize.Height;
            }
            if (suite) autour += 8;
            double hauteurTexte;
            if (ancienne != null)
            {
                colonnes.Margin = new Thickness(0);
                colonnes.Measure(new Size(interieur, double.PositiveInfinity));
                hauteurTexte = Math.Min(hauteurChoisie, Math.Max(24, colonnes.DesiredSize.Height + 4));
                // Comme sur Mac : un texte qui défile laisse libre la place de sa barre, à droite.
                if (colonnes.DesiredSize.Height + 4 > hauteurChoisie) colonnes.Margin = new Thickness(0, 0, 16, 0);
                defilementColonnes.Height = hauteurTexte;
            }
            else if (enQuestion)
            {
                // Sans étirement, la question reste compacte ; étirée, le vide passe au-dessus d'elle.
                hauteurTexte = etiree?.hauteurTexte ?? 0;
                details.Margin = new Thickness(0, hauteurTexte, 0, 8);
            }
            else
            {
                double plafond = etiree?.hauteurTexte ?? Math.Max(TexteMinimum, ecran.Height * LimitesEncart.Hauteur - autour);
                texte.Padding = new Thickness(0);
                double besoin = Mesurer(interieur);
                // Comme sur Mac : un texte qui défile laisse libre la place de sa barre, à droite.
                if (besoin > plafond) texte.Padding = new Thickness(0, 0, 16, 0);
                hauteurTexte = Math.Min(plafond, besoin);
                texte.Height = hauteurTexte;
                // Un texte qui tient en entier n'a pas de barre : sa place obligerait à passer à la ligne, donc à défiler.
                texte.VerticalScrollBarVisibility = besoin > plafond ? ScrollBarVisibility.Auto : ScrollBarVisibility.Hidden;
            }
            // Un texte court garde un encart court, même après un long arrêt.
            var taille = new Size(largeur, Math.Min(Math.Max(autour + hauteurTexte, enQuestion ? 0 : 96), ecran.Height - 16));
            // La place se calcule en unités de l'écran, avec l'axe vertical vers le bas.
            var a = new Rect(ancre.X / s, ancre.Y / s, ancre.Width / s, ancre.Height / s);
            double x = a.Left, y = a.Bottom + 22;
            if (y + taille.Height > ecran.Bottom - 8) y = a.Top - 6 - taille.Height;
            if (voisin is { } vp)
            {
                var v = new Rect(vp.X / s, vp.Y / s, vp.Width / s, vp.Height / s);
                // À droite de l'encart d'où l'on vient, sinon à gauche, sinon sous le renvoi.
                var autres = (Occupes?.Invoke() ?? new()).Where(o => o != vp).Select(o => new Rect(o.X / s, o.Y / s, o.Width / s, o.Height / s)).ToList();
                foreach (var bord in new[] { v.Right + 10, v.Left - 10 - taille.Width })
                {
                    var p = new Rect(bord, v.Top, taille.Width, taille.Height);
                    if (p.Left >= ecran.Left + 8 && p.Right <= ecran.Right - 8 && !autres.Any(o => o.IntersectsWith(p))) { (x, y) = (p.Left, p.Top); break; }
                }
            }
            x = Math.Max(ecran.Left + 8, Math.Min(x, ecran.Right - taille.Width - 8));
            y = Math.Max(ecran.Top + 8, Math.Min(y, ecran.Bottom - taille.Height - 8));
            if (fixe && !actuel.IsEmpty)
            {
                // Le coin en haut à gauche ne bouge plus, même si le texte change de longueur.
                x = actuel.X / s;
                y = Math.Min(actuel.Y / s, ecran.Bottom - 8 - taille.Height);
                if (ancienne != null) x = Math.Max(ecran.Left + 8, Math.Min(x, ecran.Right - taille.Width - 8));
            }
            else
            {
                // Décalé d'un cran s'il tombe pile sur un encart épinglé.
                var pris = (Occupes?.Invoke() ?? new()).Select(o => new Rect(o.X / s, o.Y / s, o.Width / s, o.Height / s)).ToList();
                for (int essais = 0; essais < 12 && pris.Any(o => Math.Abs(o.Left - x) < 12 && Math.Abs(o.Top - y) < 12); essais++)
                {
                    x = x + 26 <= ecran.Right - taille.Width - 8 ? x + 26 : ecran.Left + 8;
                    y = y + 26 <= ecran.Bottom - taille.Height - 8 ? y + 26 : ecran.Top + 8;
                }
            }
            if (ancrage is { } g)
            {
                ancrage = null;
                if (!fixe)
                {
                    // Le bouton reste sous la souris.
                    double decalage = g.x / s - x - (largeur - 10 - (outils.Children.OfType<FrameworkElement>().Where(b => b.Visibility == Visibility.Visible).SkipWhile(b => b != g.bouton).Count()) * 24);
                    x = Math.Max(ecran.Left + 8, Math.Min(x + decalage, ecran.Right - taille.Width - 8));
                    y = Math.Max(ecran.Top + 8, Math.Min(g.haut / s, ecran.Bottom - 8 - taille.Height));
                }
            }
            Poser(new Rect(x * s, y * s, taille.Width * s, taille.Height * s));
            Defilement(texte)?.ScrollToTop();
            defilementColonnes.ScrollToTop();
        }
        finally { ajustement = false; }
    }

    /// <summary>Pose la fenêtre en pixels ; si Windows la remet à l'échelle en changeant d'écran, elle est reposée juste après.</summary>
    private void Poser(Rect px)
    {
        fenetre.Agrandir(px);
        fenetre.Dispatcher.BeginInvoke(DispatcherPriority.Render, () =>
        {
            var c = fenetre.Cadre;
            if (Math.Abs(c.X - px.X) > 1 || Math.Abs(c.Y - px.Y) > 1 || Math.Abs(c.Width - px.Width) > 1 || Math.Abs(c.Height - px.Height) > 1)
            {
                ajustement = true;
                fenetre.Placer(px);
                ajustement = false;
            }
        });
    }

    /// <summary>Largeur qui montre le titre, les icônes et le texte sans retour à la ligne, si possible.</summary>
    private double LargeurNaturelle(double maximum, double limite, double s)
    {
        double l = 0;
        double Mesure(FrameworkElement v) { v.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity)); return v.DesiredSize.Width; }
        if (lignePeriode.Visibility == Visibility.Visible) l = Math.Max(l, Mesure(lignePeriode));
        if (ligneSource.Visibility == Visibility.Visible) l = Math.Max(l, Mesure(ligneSource));
        if (cadreEnLigne.Visibility == Visibility.Visible) l = Math.Max(l, Mesure(boutons));
        if (boutons.Visibility == Visibility.Visible) l = Math.Max(l, Mesure(boutons));
        if (sommaire.Visibility == Visibility.Visible) l = Math.Max(l, Mesure(numeros));
        // Une longue précision passe à la ligne plutôt que d'élargir un article court.
        if (details.Visibility == Visibility.Visible)
        {
            var max = details.MaxWidth;
            details.MaxWidth = double.PositiveInfinity;
            l = Math.Max(l, Math.Min(420, Mesure(details) + 6));
            details.MaxWidth = max;
        }
        // La zone de texte de Windows garde une dizaine d'unités pour son curseur : sans elles, une ligne tenant tout juste passerait à la ligne.
        l = Math.Max(l, Math.Min(texteRiche.LargeurNaturelle(s) + 10, maximum - 32));
        // Le titre tient toujours sur une ligne, quitte à dépasser un peu : seul un titre démesuré est coupé.
        var mt = titre.MaxWidth;
        titre.MaxWidth = double.PositiveInfinity;
        double entete = Math.Min(Mesure(titre) + 6 + ReserveTitre + 32, limite);
        titre.MaxWidth = mt;
        return Math.Max(fenetre.MinWidth, Math.Max(Math.Min(maximum, l + 32), entete));
    }

    /// <summary>Hauteur que prend le texte dans cette largeur.</summary>
    private double Mesurer(double largeur)
    {
        // La zone de texte déborde de ses marges négatives : elle s'affiche plus large que l'intérieur, elle se mesure de même.
        largeur -= texte.Margin.Left + texte.Margin.Right;
        texte.Width = largeur;
        texte.Height = double.NaN;
        // Mesuré sans la place de la barre de défilement : une ligne tenant tout juste passerait sinon à la ligne.
        texte.VerticalScrollBarVisibility = ScrollBarVisibility.Hidden;
        texte.Measure(new Size(largeur, double.PositiveInfinity));
        // La taille voulue compte la marge du dessous, déjà comptée autour du texte.
        double h = texte.Document is { } d ? Math.Max(24, texte.DesiredSize.Height - texte.Margin.Bottom + 4) : 24;
        texte.Width = double.NaN;
        return h;
    }

    /// <summary>Applique tout de suite un changement des limites de taille à l'encart ouvert.</summary>
    public void ChangerLimites()
    {
        if (!fenetre.IsVisible || ancienne != null || enQuestion || contenu is not { } c || reference is not { } r) return;
        etiree = null;
        Remplir(c, r);
    }

    public void ChangerTranslucidite() => fenetre.ChangerVerre();

    /// <summary>Crée la fenêtre sans l'afficher.</summary>
    public void Preparer() => fenetre.Creer();

    /// <summary>Vrai une fois l'encart fermé : sa fenêtre est détruite, le suivant en aura une neuve.</summary>
    public bool Fermee { get; private set; }

    /// <summary>Ferme l'encart pour de bon : rien n'en reste, ni pour l'écran ni pour les captures.</summary>
    public void Cacher()
    {
        if (Fermee) return;
        Fermee = true;
        demande++;
        ArreterClics();
        if (fenetre.AClavier) Flottante.RendreClavier();
        fenetre.Close();
        if (Epinglee) QuandFermee?.Invoke();
    }

    private void OuvrirLien()
    {
        // L'article de départ en dernier : c'est son onglet qui reste devant.
        foreach (var l in (ancienne?.Liens ?? new()).Where(x => x != lien).Append(lien).OfType<string>()) Liens.Ouvrir(l);
        if (Epinglee) return;
        Cacher();
        QuandEchappe?.Invoke();
    }

    private async void CopierTexte()
    {
        if (contenu is not { Trouve: true } c) return;
        PressePapiers.Deposer(c);
        MontrerCopie(true);
        int numero = demande;
        await Task.Delay(1800);
        if (demande == numero) MontrerCopie(false);
    }
}

/// <summary>Menus des encarts : ils s'ouvrent sans activer la fenêtre, et un clic dedans ne ferme pas l'encart.</summary>
public static class Menus
{
    public static bool Ouvert { get; private set; }

    public static ContextMenu Creer()
    {
        var m = new ContextMenu { FontFamily = Theme.Systeme, FontSize = 12 };
        m.Opened += (_, _) => Ouvert = true;
        m.Closed += (_, _) => Ouvert = false;
        return m;
    }

    public static void Ouvrir(ContextMenu m, FrameworkElement sous)
    {
        m.PlacementTarget = sous;
        m.Placement = PlacementMode.Bottom;
        m.IsOpen = true;
    }
}
