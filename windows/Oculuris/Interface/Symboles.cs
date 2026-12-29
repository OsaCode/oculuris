using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Oculuris;

/// <summary>Petits dessins des boutons, tracés à la main pour garder le même air que sur Mac.</summary>
public static class Symboles
{
    /// <summary>Tracés pour un carré de 16 unités.</summary>
    private static string Trace(string nom) => nom switch
    {
        "globe" => "M8,1.5 A6.5,6.5 0 1 1 7.99,1.5 Z M1.5,8 H14.5 M8,1.5 C4.8,4.5 4.8,11.5 8,14.5 M8,1.5 C11.2,4.5 11.2,11.5 8,14.5 M2.6,4.8 H13.4 M2.6,11.2 H13.4",
        "horloge" => "M8,1.5 A6.5,6.5 0 1 1 7.99,1.5 Z M8,4.2 V8 L10.6,9.6",
        "copier" => "M5.5,5.5 H13.5 V13.5 H5.5 Z M3,10.5 H2.5 V2.5 H10.5 V3",
        "coche" => "M3,8.5 L6.5,12 L13,4.5",
        "epingle" => "M5,1.8 L11,1.8 M6.4,1.8 L6.4,6.4 M9.6,1.8 L9.6,6.4 M6.4,6.4 C5,7.2 4.2,8.4 4.2,9.8 L11.8,9.8 C11.8,8.4 11,7.2 9.6,6.4 M8,9.8 L8,14.6",
        "croix" => "M4,4 L12,12 M12,4 L4,12",
        "comparer" => "M2,3 H14 V13 H2 Z M8,3 V13",
        // Une reliure assez large pour se voir une fois les deux pages remplies.
        "compare-plein" => "M2,3 H6.6 V13 H2 Z M9.4,3 H14 V13 H9.4 Z",
        "pyramide" => "M8,2 L1.2,13.5 H14.8 Z M3.4,9.6 H12.6 M5.6,5.9 H10.4",
        "gauche" => "M10,3 L5,8 L10,13",
        "droite" => "M6,3 L11,8 L6,13",
        "loupe" => "M6.8,2 A4.8,4.8 0 1 1 6.79,2 Z M10.3,10.3 L14,14",
        "bas" => "M4,6 L8,10 L12,6",
        _ => "",
    };

    public static Geometry Geometrie(string nom)
    {
        var g = Geometry.Parse(Trace(nom));
        g.Freeze();
        return g;
    }

    /// <summary>Le dessin, à la taille voulue, dans la couleur du texte qui l'entoure.</summary>
    public static Path Dessin(string nom, double taille = 16, double epaisseur = 1.3)
    {
        var p = new Path
        {
            Data = Geometrie(nom), Width = taille, Height = taille, Stretch = Stretch.None, StrokeThickness = epaisseur,
            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round,
            SnapsToDevicePixels = false,
        };
        p.LayoutTransform = new ScaleTransform(taille / 16, taille / 16);
        p.Width = p.Height = 16;
        p.SetBinding(Shape.StrokeProperty, new System.Windows.Data.Binding("Foreground") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.FindAncestor, typeof(Control), 1) });
        if (nom == "compare-plein") p.Fill = Theme.Rempli;
        return p;
    }
}

/// <summary>Bouton plat à icône, qui réagit au premier clic même si la fenêtre n'a pas le clavier.</summary>
public sealed class BoutonIcone : Button
{
    private string nom = "";
    public BoutonIcone(string symbole, string infobulle)
    {
        Width = Height = 24;
        Padding = new Thickness(0);
        Focusable = false;
        Template = Gabarit();
        Foreground = Theme.Secondaire;
        Changer(symbole);
        ToolTip = infobulle;
    }

    public void Changer(string symbole, Brush? couleur = null)
    {
        if (symbole != nom) { nom = symbole; Content = Symboles.Dessin(symbole); }
        Foreground = couleur ?? Theme.Secondaire;
    }

    /// <summary>Remplit le dessin par le bas, en gris foncé, sur la part donnée (0 : vide, 1 : plein).</summary>
    public void Remplir(double part)
    {
        if (Content is not Path p) return;
        part = Math.Clamp(part, 0, 1);
        if (part <= 0) { p.Fill = null; return; }
        var plein = ((SolidColorBrush)Theme.Rempli).Color;
        var g = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        g.GradientStops.Add(new GradientStop(Colors.Transparent, 0));
        g.GradientStops.Add(new GradientStop(Colors.Transparent, 1 - part));
        g.GradientStops.Add(new GradientStop(plein, 1 - part));
        g.GradientStops.Add(new GradientStop(plein, 1));
        g.Freeze();
        p.Fill = g;
    }

    private static ControlTemplate? gabarit;
    /// <summary>Un fond léger au survol, rien sinon.</summary>
    public static ControlTemplate Gabarit()
    {
        if (gabarit != null) return gabarit;
        var t = new ControlTemplate(typeof(Button));
        var fond = new FrameworkElementFactory(typeof(Border), "fond");
        fond.SetValue(Border.CornerRadiusProperty, new CornerRadius(5));
        fond.SetValue(Border.BackgroundProperty, Brushes.Transparent);
        var c = new FrameworkElementFactory(typeof(ContentPresenter));
        c.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
        c.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
        fond.AppendChild(c);
        t.VisualTree = fond;
        var survol = new Trigger { Property = IsMouseOverProperty, Value = true };
        survol.Setters.Add(new Setter(Border.BackgroundProperty, Theme.SurvolFonce, "fond"));
        t.Triggers.Add(survol);
        var inactif = new Trigger { Property = IsEnabledProperty, Value = false };
        inactif.Setters.Add(new Setter(OpacityProperty, 0.35));
        t.Triggers.Add(inactif);
        gabarit = t;
        return t;
    }
}
