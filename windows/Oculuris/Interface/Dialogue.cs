using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Oculuris;

/// <summary>Petite fenêtre de question, avec de vrais noms de boutons (« Mettre à jour », « Plus tard »), comme les alertes du Mac.</summary>
public static class Dialogue
{
    /// <summary>Vrai : premier bouton. Faux : second. Null : fermée sans répondre.</summary>
    public static bool? Demander(string titre, string texte, string oui, string? non)
    {
        bool? reponse = null;
        var f = new Window
        {
            Title = "Oculuris", SizeToContent = SizeToContent.WidthAndHeight, ResizeMode = ResizeMode.NoResize, WindowStartupLocation = WindowStartupLocation.CenterScreen,
            Topmost = true, ShowInTaskbar = true, Background = new SolidColorBrush(Theme.Fond), FontFamily = Theme.Systeme,
            Icon = Icones.Rendre(Icones.Application(), 32),
        };
        var pile = new StackPanel { Margin = new Thickness(24, 20, 24, 18), MaxWidth = 440 };
        var tete = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
        var image = new System.Windows.Controls.Image { Source = Icones.Rendre(Icones.Application(), 96), Width = 48, Height = 48, Margin = new Thickness(0, 0, 14, 0), VerticalAlignment = VerticalAlignment.Top };
        DockPanel.SetDock(image, Dock.Left);
        tete.Children.Add(image);
        tete.Children.Add(new TextBlock { Text = titre, FontSize = 15, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Foreground = Theme.Texte, VerticalAlignment = VerticalAlignment.Center });
        pile.Children.Add(tete);
        if (texte.Length > 0) pile.Children.Add(new TextBlock { Text = texte, FontSize = 13, TextWrapping = TextWrapping.Wrap, Foreground = Theme.Texte, Margin = new Thickness(0, 0, 0, 18) });
        var boutons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        if (non != null)
        {
            var b = new Button { Content = non, MinWidth = 96, Padding = new Thickness(12, 4, 12, 4), Margin = new Thickness(0, 0, 8, 0), IsCancel = true };
            b.Click += (_, _) => { reponse = false; f.Close(); };
            boutons.Children.Add(b);
        }
        var o = new Button { Content = oui, MinWidth = 96, Padding = new Thickness(12, 4, 12, 4), IsDefault = true, IsCancel = non == null };
        o.Click += (_, _) => { reponse = true; f.Close(); };
        boutons.Children.Add(o);
        pile.Children.Add(boutons);
        f.Content = pile;
        f.Loaded += (_, _) => { f.Activate(); o.Focus(); };
        f.ShowDialog();
        return reponse;
    }

    public static void Dire(string titre, string texte) => Demander(titre, texte, "OK", null);
}

public static class Liens
{
    public static void Ouvrir(string? url)
    {
        if (url == null || !(url.StartsWith("https://") || url.StartsWith("http://"))) return;
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
    }

    /// <summary>Ouvre un dossier dans l'Explorateur.</summary>
    public static void Dossier(string chemin)
    {
        try { Process.Start(new ProcessStartInfo("explorer.exe", $"\"{chemin}\"") { UseShellExecute = true }); } catch { }
    }
}

public static class Ecrans
{
    public static double EchellePrincipale => System.Windows.Forms.Screen.PrimaryScreen is { } e ? Natif.Echelle(e) : 1;

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct DonneesBarre { public int cbSize; public IntPtr hWnd; public uint uCallbackMessage, uEdge; public int Gauche, Haut, Droite, Bas; public IntPtr lParam; }
    [System.Runtime.InteropServices.DllImport("shell32.dll")] private static extern UIntPtr SHAppBarMessage(uint message, ref DonneesBarre donnees);

    /// <summary>Zone utile de l'écran, en pixels. Une barre des tâches masquée automatiquement compte comme dépliée :
    /// ce qui s'ouvre en bas reste au-dessus d'elle quand elle réapparaît.</summary>
    public static System.Drawing.Rectangle ZoneUtile(System.Windows.Forms.Screen ecran)
    {
        var t = ecran.WorkingArea;
        var d = new DonneesBarre { cbSize = System.Runtime.InteropServices.Marshal.SizeOf<DonneesBarre>() };
        const uint ETAT = 4, POSITION = 5, MASQUEE = 1;
        if (((ulong)SHAppBarMessage(ETAT, ref d) & MASQUEE) == 0 || SHAppBarMessage(POSITION, ref d) == UIntPtr.Zero) return t;
        var barre = System.Drawing.Rectangle.FromLTRB(d.Gauche, d.Haut, d.Droite, d.Bas);
        var b = ecran.Bounds;
        // La barre masquée déborde de l'écran : seul le bord où elle se tient compte.
        if (!barre.IntersectsWith(System.Drawing.Rectangle.Inflate(b, 4, 4))) return t;
        int epaisseur = d.uEdge is 1 or 3 ? barre.Height : barre.Width;
        return d.uEdge switch
        {
            0 => System.Drawing.Rectangle.FromLTRB(Math.Max(t.Left, b.Left + epaisseur), t.Top, t.Right, t.Bottom),
            1 => System.Drawing.Rectangle.FromLTRB(t.Left, Math.Max(t.Top, b.Top + epaisseur), t.Right, t.Bottom),
            2 => System.Drawing.Rectangle.FromLTRB(t.Left, t.Top, Math.Min(t.Right, b.Right - epaisseur), t.Bottom),
            _ => System.Drawing.Rectangle.FromLTRB(t.Left, t.Top, t.Right, Math.Min(t.Bottom, b.Bottom - epaisseur)),
        };
    }
}
