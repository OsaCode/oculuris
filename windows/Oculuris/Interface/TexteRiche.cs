using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace Oculuris;

/// <summary>Allure d'un morceau de texte.</summary>
public sealed record Allure
{
    public FontFamily Police { get; init; } = Theme.Serif;
    public double Taille { get; init; } = 15;
    public FontWeight Graisse { get; init; } = FontWeights.Normal;
    public Brush? Couleur { get; init; }
    public string? Lien { get; init; }
    public string? InfoBulle { get; init; }
    public bool Souligne { get; init; }
    /// <summary>Paragraphe centré (titres d'une partie du code).</summary>
    public bool Centre { get; init; }
    public double EspaceApres { get; init; }

    public static Allure Normal => new() { Couleur = Theme.Texte };
    public static Allure Petit => new() { Police = Theme.Systeme, Taille = 11, Couleur = Theme.Secondaire };
}

/// <summary>Texte mis en forme, comme une NSAttributedString : on peut y poser des liens d'après la place des caractères.</summary>
public sealed class TexteRiche
{
    public sealed class Morceau
    {
        public string Texte = "";
        public Allure Allure = Allure.Normal;
        /// <summary>Un tableau : ses rangées, cases séparées par des tabulations.</summary>
        public List<string>? Tableau;
    }

    public readonly List<Morceau> Morceaux = new();

    public string Chaine => string.Concat(Morceaux.Select(m => m.Texte));

    public TexteRiche Ajouter(string s, Allure a)
    {
        if (s.Length > 0) Morceaux.Add(new Morceau { Texte = s, Allure = a });
        return this;
    }

    public TexteRiche Ajouter(TexteRiche t) { Morceaux.AddRange(t.Morceaux); return this; }

    /// <summary>Le texte d'un article, avec ses tableaux.</summary>
    public static TexteRiche MisEnForme(string s, Allure a)
    {
        var r = new TexteRiche();
        if (!s.Contains('\t')) return r.Ajouter(s, a);
        var p = Tableaux.Parties(s);
        for (int i = 0; i < p.Count; i++)
        {
            var (tableau, lignes) = p[i];
            if (!tableau) { r.Ajouter(string.Join("\n", lignes) + (i + 1 < p.Count ? "\n" : ""), a); continue; }
            // Dans la chaîne, chaque case est suivie d'un retour à la ligne, comme sur Mac.
            r.Morceaux.Add(new Morceau { Texte = string.Concat(lignes.SelectMany(l => l.Split('\t')).Select(c => c + "\n")), Allure = a, Tableau = lignes });
        }
        return r;
    }

    public bool ATableau => Morceaux.Any(m => m.Tableau != null);

    /// <summary>Lien déjà posé à cette place ?</summary>
    public string? LienA(int i)
    {
        int p = 0;
        foreach (var m in Morceaux)
        {
            if (i < p + m.Texte.Length) return m.Allure.Lien;
            p += m.Texte.Length;
        }
        return null;
    }

    /// <summary>Change l'allure d'une partie du texte. Les tableaux ne sont pas découpés.</summary>
    public void Modifier(int debut, int longueur, Func<Allure, Allure> f)
    {
        int fin = debut + longueur, p = 0;
        var r = new List<Morceau>();
        foreach (var m in Morceaux)
        {
            int a = p, b = p + m.Texte.Length;
            p = b;
            if (b <= debut || a >= fin || m.Tableau != null) { r.Add(m); continue; }
            int x = Math.Max(debut, a) - a, y = Math.Min(fin, b) - a;
            if (x > 0) r.Add(new Morceau { Texte = m.Texte[..x], Allure = m.Allure });
            r.Add(new Morceau { Texte = m.Texte[x..y], Allure = f(m.Allure) });
            if (y < m.Texte.Length) r.Add(new Morceau { Texte = m.Texte[y..], Allure = m.Allure });
        }
        Morceaux.Clear();
        Morceaux.AddRange(r);
    }

    /// <summary>Le document affiché. <paramref name="clic"/> reçoit le lien et sa place à l'écran.</summary>
    public FlowDocument Document(Action<string, Hyperlink> clic)
    {
        var d = new FlowDocument { PagePadding = new Thickness(0), FontFamily = Theme.Serif, FontSize = 15, Foreground = Theme.Texte, TextAlignment = TextAlignment.Left };
        Paragraph? courant = null;
        Paragraph Nouveau()
        {
            var x = new Paragraph { Margin = new Thickness(0) };
            d.Blocks.Add(x);
            return x;
        }
        foreach (var m in Morceaux)
        {
            if (m.Tableau is { } lignes)
            {
                d.Blocks.Add(Tableau(lignes, m.Allure));
                courant = null;
                continue;
            }
            var bouts = m.Texte.Split('\n');
            for (int i = 0; i < bouts.Length; i++)
            {
                if (i > 0) courant = null;
                courant ??= Nouveau();
                if (m.Allure.Centre) { courant.TextAlignment = TextAlignment.Center; }
                if (m.Allure.EspaceApres > 0) courant.Margin = new Thickness(0, 0, 0, m.Allure.EspaceApres);
                if (bouts[i].Length == 0) continue;
                courant.Inlines.Add(Element(bouts[i], m.Allure, clic));
            }
        }
        // Un paragraphe vide garde la hauteur d'une ligne, comme une ligne blanche sur Mac.
        // La liste est figée avant : ajouter au document pendant qu'on le parcourt lève « la collection a été modifiée ».
        foreach (var p in d.Blocks.OfType<Paragraph>().Where(p => p.Inlines.Count == 0).ToList()) p.Inlines.Add(new Run("​"));
        return d;
    }

    private static Inline Element(string s, Allure a, Action<string, Hyperlink> clic)
    {
        // Les guillemets français ne se séparent pas de leur texte en fin de ligne.
        s = System.Text.RegularExpressions.Regex.Replace(s, "« ([^«»\\n]{1,40}) »", m => "«\u00A0" + m.Groups[1].Value.Replace(' ', '\u00A0') + "\u00A0»");
        var run = new Run(s) { FontFamily = a.Police, FontSize = a.Taille, FontWeight = a.Graisse };
        if (a.Couleur != null) run.Foreground = a.Couleur;
        if (a.Lien is not { } lien)
        {
            if (a.Souligne) run.TextDecorations = TextDecorations.Underline;
            return run;
        }
        var h = new Hyperlink(run) { Foreground = a.Couleur ?? Theme.Lien, TextDecorations = TextDecorations.Underline, Cursor = System.Windows.Input.Cursors.Hand };
        if (a.InfoBulle != null) h.ToolTip = a.InfoBulle;
        h.Click += (_, _) => clic(lien, h);
        return h;
    }

    private static Table Tableau(List<string> lignes, Allure a)
    {
        var grille = lignes.Select(l => l.Split('\t')).ToList();
        int colonnes = grille.Max(g => g.Length);
        var t = new Table { CellSpacing = 0, BorderBrush = Theme.Separateur, BorderThickness = new Thickness(0.5), Margin = new Thickness(0, 2, 0, 2) };
        for (int c = 0; c < colonnes; c++) t.Columns.Add(new TableColumn());
        var groupe = new TableRowGroup();
        t.RowGroups.Add(groupe);
        foreach (var g in grille)
        {
            var rang = new TableRow();
            for (int c = 0; c < colonnes; c++)
            {
                // Des nombres et des mots courts se lisent mieux centrés.
                bool centre = grille.All(x => c < x.Length && x[c].Length < 80);
                var p = new Paragraph(new Run(c < g.Length ? g[c] : "") { FontFamily = a.Police, FontSize = a.Taille }) { Margin = new Thickness(0), TextAlignment = centre ? TextAlignment.Center : TextAlignment.Left };
                rang.Cells.Add(new TableCell(p) { BorderBrush = Theme.Separateur, BorderThickness = new Thickness(0.5), Padding = new Thickness(4) });
            }
            groupe.Rows.Add(rang);
        }
        return t;
    }

    /// <summary>Largeur de la ligne la plus longue, sans passer à la ligne, en unités de l'écran.</summary>
    public double LargeurNaturelle(double dpi)
    {
        double max = 0;
        foreach (var m in Morceaux)
        {
            if (m.Tableau != null) return double.PositiveInfinity;
        }
        // Lignes reconstituées sur l'ensemble des morceaux.
        double ligne = 0;
        foreach (var m in Morceaux)
        {
            var bouts = m.Texte.Split('\n');
            for (int i = 0; i < bouts.Length; i++)
            {
                if (i > 0) { max = Math.Max(max, ligne); ligne = 0; }
                if (bouts[i].Length == 0) continue;
                var f = new FormattedText(bouts[i], CultureInfo.GetCultureInfo("fr-FR"), FlowDirection.LeftToRight,
                    new Typeface(m.Allure.Police, FontStyles.Normal, m.Allure.Graisse, FontStretches.Normal), m.Allure.Taille, Brushes.Black, dpi);
                ligne += f.WidthIncludingTrailingWhitespace;
            }
        }
        return Math.Ceiling(Math.Max(max, ligne)) + 2;
    }
}

/// <summary>Texte en lecture seule qu'on peut sélectionner, sans le fond que le thème de Windows 11 donne aux champs de saisie :
/// celui-ci devient blanc dès qu'on clique dedans, ce qui jure avec le verre de l'encart.</summary>
public static class TexteLibre
{
    private static System.Windows.Controls.ControlTemplate? modele;

    public static System.Windows.Controls.ControlTemplate Modele
    {
        get
        {
            if (modele != null) return modele;
            var t = new System.Windows.Controls.ControlTemplate(typeof(System.Windows.Controls.Primitives.TextBoxBase));
            var defil = new FrameworkElementFactory(typeof(System.Windows.Controls.ScrollViewer), "PART_ContentHost");
            defil.SetValue(System.Windows.Controls.ScrollViewer.FocusableProperty, false);
            defil.SetValue(System.Windows.Controls.ScrollViewer.BackgroundProperty, Brushes.Transparent);
            defil.SetValue(System.Windows.Controls.ScrollViewer.PaddingProperty, new TemplateBindingExtension(System.Windows.Controls.Control.PaddingProperty));
            defil.SetValue(System.Windows.Controls.ScrollViewer.VerticalScrollBarVisibilityProperty, new TemplateBindingExtension(System.Windows.Controls.ScrollViewer.VerticalScrollBarVisibilityProperty));
            defil.SetValue(System.Windows.Controls.ScrollViewer.HorizontalScrollBarVisibilityProperty, new TemplateBindingExtension(System.Windows.Controls.ScrollViewer.HorizontalScrollBarVisibilityProperty));
            t.VisualTree = defil;
            t.Seal();
            return modele = t;
        }
    }

    /// <summary>Un paragraphe sélectionnable, à la hauteur de son contenu.</summary>
    public static System.Windows.Controls.RichTextBox Paragraphe(IEnumerable<Inline> morceaux, FontFamily police, double taille, Brush couleur, Thickness marge)
    {
        var p = new Paragraph { Margin = new Thickness(0) };
        p.Inlines.AddRange(morceaux);
        return new System.Windows.Controls.RichTextBox(new FlowDocument(p) { PagePadding = new Thickness(0), FontFamily = police, FontSize = taille, Foreground = couleur, TextAlignment = TextAlignment.Left })
        {
            Template = Modele, IsReadOnly = true, IsUndoEnabled = false, Background = Brushes.Transparent, BorderThickness = new Thickness(0),
            Padding = new Thickness(0), Margin = marge, FocusVisualStyle = null, CaretBrush = Brushes.Transparent,
            VerticalScrollBarVisibility = System.Windows.Controls.ScrollBarVisibility.Disabled,
            HorizontalScrollBarVisibility = System.Windows.Controls.ScrollBarVisibility.Disabled,
        };
    }
}
