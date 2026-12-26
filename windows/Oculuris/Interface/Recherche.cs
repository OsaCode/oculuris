using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Oculuris;

/// <summary>Barre de recherche qui sort de l'icône, près de l'horloge, et y rentre quand on clique ailleurs.</summary>
public sealed class Recherche
{
    private const double Largeur = 320, Hauteur = 42, LigneMessage = 20;

    private readonly FenetreVerre fenetre = new();
    private readonly TextBox champ = new()
    {
        BorderThickness = new Thickness(0), Background = Brushes.Transparent, FontFamily = Theme.Systeme, FontSize = 16,
        VerticalContentAlignment = VerticalAlignment.Center, Padding = new Thickness(0), FocusVisualStyle = null,
    };
    private readonly TextBlock indication = new() { Text = "1240 cciv, art. 8 CEDH…", FontFamily = Theme.Systeme, FontSize = 16, IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock message = new() { FontFamily = Theme.Systeme, FontSize = 11, Visibility = Visibility.Collapsed, Margin = new Thickness(40, 0, 14, 6) };
    /// <summary>L'endroit d'où sort la barre : le pointeur au moment du clic sur l'icône, en pixels du bureau.</summary>
    private Point depart;
    private int tour;
    public bool Ouverte { get; private set; }
    public Func<string, Rect, bool>? Chercher;
    public Func<string>? Proposition;
    public Action? QuandFerme;
    /// <summary>Un clic là ne ferme pas la barre (l'encart qu'elle a ouvert).</summary>
    public Func<Point, bool>? Garder;

    public Recherche()
    {
        fenetre.Echappement = Fermer;
        fenetre.Width = Largeur;
        fenetre.Height = Hauteur;
        var grille = new Grid();
        // Le message se place au-dessus du champ quand la barre sort du bas de l'écran, en dessous sinon : le champ ne bouge jamais.
        grille.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grille.RowDefinitions.Add(new RowDefinition { Height = new GridLength(Hauteur) });
        grille.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var ligne = new DockPanel { Margin = new Thickness(14, 0, 14, 0) };
        var loupe = new ContentControl { Content = Symboles.Dessin("loupe", 16, 1.5), Foreground = Theme.Secondaire, Width = 16, Height = 16, Margin = new Thickness(0, 0, 10, 0), Focusable = false };
        DockPanel.SetDock(loupe, Dock.Left);
        ligne.Children.Add(loupe);
        var zone = new Grid();
        zone.Children.Add(indication);
        zone.Children.Add(champ);
        ligne.Children.Add(zone);
        Grid.SetRow(ligne, 1);
        grille.Children.Add(ligne);
        Grid.SetRow(message, 2);
        grille.Children.Add(message);
        fenetre.Fond.Child = grille;
        // Un champ nu, sans le soulignement ni la croix des champs de Windows 11 : comme la barre du Mac.
        var nu = new ControlTemplate(typeof(TextBox));
        var hote = new FrameworkElementFactory(typeof(ScrollViewer), "PART_ContentHost");
        hote.SetValue(ScrollViewer.HorizontalScrollBarVisibilityProperty, ScrollBarVisibility.Hidden);
        hote.SetValue(ScrollViewer.VerticalScrollBarVisibilityProperty, ScrollBarVisibility.Hidden);
        hote.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        nu.VisualTree = hote;
        champ.Template = nu;
        champ.Foreground = Theme.Texte;
        champ.CaretBrush = Theme.Texte;
        indication.Foreground = Theme.Secondaire;
        message.Foreground = Theme.Secondaire;
        System.Windows.Automation.AutomationProperties.SetName(champ, "Chercher une référence");
        champ.TextChanged += (_, _) =>
        {
            indication.Visibility = champ.Text.Length == 0 ? Visibility.Visible : Visibility.Hidden;
            if (message.Visibility == Visibility.Visible) Dire(null);
        };
        champ.PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter) return;
            e.Handled = true;
            Valider();
        };
        Souris.Clic += p =>
        {
            if (!Ouverte || fenetre.Cadre.Contains(p) || CaptureUtilisateur.EnCours || Garder?.Invoke(p) == true || (p - depart).Length < 24) return;
            Fermer();
        };
    }

    /// <summary>Vrai quand l'icône est en bas de l'écran : la barre monte alors au-dessus de la barre des tâches, et grandit vers le haut.</summary>
    private bool EnBas
    {
        get
        {
            var t = Ecrans.ZoneUtile(System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point((int)depart.X, (int)depart.Y)));
            return depart.Y >= t.Top + t.Height / 2;
        }
    }

    /// <summary>Place définitive : au-dessus de la barre des tâches, même masquée, sans dépasser de l'écran.</summary>
    private Rect Arrivee(double hauteur)
    {
        var e = System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point((int)depart.X, (int)depart.Y));
        double s = Natif.Echelle(e);
        var t = Ecrans.ZoneUtile(e);
        double l = Largeur * s, h = hauteur * s;
        double x = Math.Max(t.Left + 8 * s, Math.Min(depart.X - l / 2, t.Right - l - 8 * s));
        // La barre des tâches est le plus souvent en bas : la barre de recherche monte au-dessus.
        double y = EnBas ? t.Bottom - 8 * s - h : t.Top + 8 * s;
        return new Rect(x, y, l, h);
    }

    public void Basculer(Point icone) { if (Ouverte) Fermer(); else Ouvrir(icone); }

    private void Ouvrir(Point icone)
    {
        tour++;
        Ouverte = true;
        depart = icone;
        message.Visibility = Visibility.Collapsed;
        fenetre.ChangerVerre();
        champ.Text = Proposition?.Invoke() ?? "";
        fenetre.Placer(Arrivee(Hauteur));
        fenetre.Opacity = 0;
        fenetre.Montrer();
        fenetre.Placer(Arrivee(Hauteur));
        // La barre prend le clavier : l'utilisateur tape directement.
        fenetre.PrendreClavier();
        champ.Focus();
        Keyboard.Focus(champ);
        champ.SelectAll();
        Animer(1, SystemParameters.ClientAreaAnimation ? 0.18 : 0);
    }

    private void Animer(double opacite, double duree, Action? fin = null)
    {
        var a = new DoubleAnimation(opacite, TimeSpan.FromSeconds(duree)) { EasingFunction = new QuadraticEase { EasingMode = opacite > 0 ? EasingMode.EaseOut : EasingMode.EaseIn } };
        if (fin != null) a.Completed += (_, _) => fin();
        fenetre.BeginAnimation(UIElement.OpacityProperty, a);
    }

    public void Fermer()
    {
        if (!Ouverte) return;
        Ouverte = false;
        tour++;
        int ce = tour;
        bool clavier = fenetre.AClavier;
        QuandFerme?.Invoke();
        Animer(0, SystemParameters.ClientAreaAnimation ? 0.14 : 0, () => { if (tour == ce) fenetre.Hide(); });
        if (clavier) Flottante.RendreClavier();
    }

    private void Valider()
    {
        var s = champ.Text.Trim();
        if (!Ouverte || s.Length == 0) return;
        bool reconnue = Chercher?.Invoke(s, Arrivee(Hauteur)) ?? false;
        Dire(reconnue ? null : "Référence non reconnue. Exemple : 1240 cciv");
        if (!reconnue) champ.SelectAll();
    }

    private void Dire(string? m)
    {
        if (m != null) message.Text = m;
        bool enBas = EnBas;
        Grid.SetRow(message, enBas ? 0 : 2);
        message.Margin = enBas ? new Thickness(40, 6, 14, 0) : new Thickness(40, 0, 14, 6);
        message.Visibility = m == null ? Visibility.Collapsed : Visibility.Visible;
        double h = Hauteur + (m == null ? 0 : LigneMessage);
        fenetre.Height = h;
        fenetre.Placer(Arrivee(h));
    }
}
