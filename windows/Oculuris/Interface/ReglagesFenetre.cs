using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;

namespace Oculuris;

/// <summary>La fenêtre des réglages : les mêmes onglets et les mêmes libellés que sur Mac.</summary>
public sealed partial class Reglages
{
    private const double Largeur = 560;
    private readonly Window fenetre;
    private readonly IReadOnlyList<CodeConnu> codes;
    private readonly Bibliotheque bibliotheque;
    private readonly GardienBase gardien;
    private readonly MiseAJour miseAJour;
    private readonly TabControl onglets = new() { Margin = new Thickness(16, 12, 16, 0) };
    private readonly Dictionary<Onglet, StackPanel> pages = new();

    // Général
    private readonly CheckBox ouverture = Case("Ouvrir au démarrage de Windows");
    private readonly CheckBox caseEconomie = Case("Économiser l'énergie", "Oculuris regarde l'écran moins souvent : les loupes apparaissent et disparaissent un peu plus tard. Ce mode s'active aussi tout seul quand l'économiseur d'énergie de Windows est allumé.");
    private readonly CheckBox verifAuto = Case("Vérifier chaque jour s'il existe une nouvelle version");
    private readonly TextBlock etatMaj = Note("");
    private readonly Button boutonMaj = Bouton("");

    // Apparence
    private readonly ComboBox choixStyle = Liste(240);
    private readonly CheckBox personnaliser = Case("Personnaliser");
    private readonly Button couleurLoupe = Bouton(""), couleurPastille = Bouton("");
    private readonly Slider opaciteLoupe = Curseur(0.1, 1), opacitePastille = Curseur(0, 1);
    private readonly TextBlock valeurLoupe = new(), valeurPastille = new();
    private readonly System.Windows.Controls.Image exempleLoupe = new() { Width = 22, Height = 22 };
    private readonly List<FrameworkElement> lignesPerso = new();
    private readonly CheckBox caseReactivite = Case("Cacher les loupes dès que la page défile", "Décoché, Oculuris attend sa prochaine comparaison de l'écran, environ une demi-seconde.");
    private readonly ComboBox choixVerre = new() { Width = 120, HorizontalAlignment = HorizontalAlignment.Left, ToolTip = "Dépoli : le fond est flouté, le texte reste lisible. Clair : on voit nettement au travers." };
    private readonly Slider translucidite = Curseur(0, 1);
    private readonly Slider largeurEncart = Curseur(LimitesEncart.Largeurs.min, LimitesEncart.Largeurs.max, "Largeur qu'un encart ne dépasse pas en s'ouvrant, en part de l'écran. Un titre long peut l'élargir un peu plus.");
    private readonly Slider hauteurEncart = Curseur(LimitesEncart.Hauteurs.min, LimitesEncart.Hauteurs.max, "Hauteur qu'un encart ne dépasse pas en s'ouvrant, en part de l'écran. Au-delà, le texte défile.");
    private readonly TextBlock valeurTranslucidite = new(), valeurLargeur = new(), valeurHauteur = new();

    // Détection
    private readonly StackPanel tableAbreviations = new();
    private readonly List<(TextBox abr, ComboBox cible, TextBlock etat, FrameworkElement vue)> abreviations = new();
    private readonly List<string> cibles;

    // Textes et sources
    private readonly List<(PartieLocale partie, CheckBox caseSource)> casesSources;
    private readonly Button boutonBase = Bouton("");
    private readonly ProgressBar barre = new() { Height = 6, Minimum = 0, Maximum = 1, Width = Largeur };
    private readonly TextBlock etatBase = Note("");
    /// <summary>Ce qu'apporterait un nouveau téléchargement des codes, une ligne par nouveauté, avec son détail au survol.</summary>
    private readonly ContentControl aCompleter = new() { Focusable = false };
    private readonly ComboBox choixCode = Liste(340);
    private readonly ComboBox choixDelai = Liste(180);
    private readonly TextBlock stockage = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBox ident = new() { Width = Largeur };
    private readonly PasswordBox secret = new() { Width = Largeur };
    private readonly TextBlock etat = Note("");

    // Copiage
    private readonly ComboBox genreCopie = Liste(180);
    private readonly ComboBox choixFormat = Liste(220), choixPlace = Liste(240), choixNiveau = Liste(270), couleurEncadre = Liste(150);
    private readonly CheckBox casePerso = Case("Personnaliser");
    private readonly TextBox icone = new() { Width = 44, FontSize = 16, TextAlignment = TextAlignment.Center };
    private FrameworkElement? ligneEncadre;
    private readonly StackPanel tableRemplacements = new();
    private readonly List<(ComboBox element, TextBox texte, FrameworkElement vue)> remplacements = new();
    private List<Copie.Element> elements = new();
    private Button? ajoutRemplacement;
    private readonly CheckBox caseGuillemets = Case("Mettre le texte entre guillemets"), caseItalique = Case("Mettre le texte en italique"), caseGras = Case("Mettre la référence en gras"),
        caseLien = Case("Faire de la référence un lien vers Légifrance ou Judilibre"), casePublication = Case("Préciser si la décision est publiée");
    private readonly TextBlock noteFormat = Note(""), apercuCopie = new() { TextWrapping = TextWrapping.Wrap, MaxWidth = Largeur, FontSize = 12 };
    private bool remplissage;

    private static CheckBox Case(string titre, string? aide = null) => new() { Content = titre, ToolTip = aide };
    private static Button Bouton(string titre) => new() { Content = titre, Padding = new Thickness(12, 4, 12, 4), HorizontalAlignment = HorizontalAlignment.Left };
    private static ComboBox Liste(double largeur) => new() { Width = largeur, HorizontalAlignment = HorizontalAlignment.Left };
    private static Slider Curseur(double min, double max, string? aide = null) => new() { Minimum = min, Maximum = max, Width = 180, VerticalAlignment = VerticalAlignment.Center, ToolTip = aide };
    private static TextBlock Note(string s) => new() { Text = s, TextWrapping = TextWrapping.Wrap, FontSize = 11, MaxWidth = Largeur, Foreground = Brushes.Gray };
    private static TextBlock Intitule(string s) => new() { Text = s, FontWeight = FontWeights.Bold, FontSize = 13, Margin = new Thickness(0, 8, 0, 0) };

    private static StackPanel Ligne(string nom, params UIElement[] vues)
    {
        var p = new StackPanel { Orientation = Orientation.Horizontal };
        p.Children.Add(new TextBlock { Text = nom, Width = 150, VerticalAlignment = VerticalAlignment.Center });
        foreach (var v in vues) { if (v is FrameworkElement f) { f.Margin = new Thickness(0, 0, 10, 0); f.VerticalAlignment = VerticalAlignment.Center; } p.Children.Add(v); }
        return p;
    }

    private static StackPanel Rangee(params UIElement[] vues)
    {
        var p = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var v in vues) { if (v is FrameworkElement f) f.Margin = new Thickness(0, 0, 8, 0); p.Children.Add(v); }
        return p;
    }

    public Reglages(IReadOnlyList<CodeConnu> codes, Bibliotheque bibliotheque, GardienBase gardien, MiseAJour miseAJour)
    {
        this.codes = codes;
        this.bibliotheque = bibliotheque;
        this.gardien = gardien;
        this.miseAJour = miseAJour;
        cibles = new[] { "Constitution" }.Concat(codes.Select(c => c.Nom)).Concat(Traite.Codes.Select(c => c.Nom)).Concat(BaseActes.Principaux.Select(c => c.Nom))
            .Concat(new[] { "Conseil constitutionnel", "Conseil d'État", "Tribunal des conflits", "Cour administrative d'appel", "Cour de cassation" })
            .Concat(new[] { "1re chambre civile", "2e chambre civile", "3e chambre civile", "chambre commerciale", "chambre sociale", "chambre criminelle", "chambre mixte", "assemblée plénière" }.Select(c => "Cour de cassation, " + c)).ToList();
        casesSources = new (PartieLocale, string, string)[]
        {
            (PartieLocale.Constit, "Décisions (DC, QPC…)", "Toutes les décisions du Conseil constitutionnel depuis 1958"),
            (PartieLocale.Const58, "Const. 1958", "Constitution du 4 octobre 1958, dans sa version en vigueur. La source « Lois » y ajoute les versions antérieures"),
            (PartieLocale.Cedh, "Convention et protocoles", "Convention européenne des droits de l'homme et ses Protocoles n° 1, 4, 6, 7, 12, 13 et 16"),
            (PartieLocale.Traites, "Traités et Charte", "TUE, TFUE et Charte des droits fondamentaux de l'Union européenne"),
            (PartieLocale.Ue, "Règl. et directives", "Les principaux actes de l'Union européenne (RGPD, Rome I, Bruxelles I bis, directives de consommation, de droit du travail…), dans leur dernière version consolidée. Tout autre acte se télécharge depuis l'encart, d'un clic, puis reste sur ce PC"),
            (PartieLocale.Cjue, "Liste des arrêts", "Tous les arrêts de la Cour de justice (CJCE, puis CJUE) et du Tribunal de l'Union. Sans « Tous les textes », chacun se télécharge depuis l'encart, d'un clic, puis reste sur ce PC"),
            (PartieLocale.CjueTextes, "Tous les textes", "Télécharge aussi d'avance le texte de chaque arrêt, pour les ouvrir sans internet. Environ 1,2 Go à télécharger, 340 Mo sur le disque, 45 minutes"),
            (PartieLocale.Edh, "Liste des arrêts", "Tous les arrêts de la Cour européenne des droits de l'homme. Sans « Tous les textes », chacun se télécharge depuis l'encart, d'un clic, puis reste sur ce PC. Plus de la moitié n'existent qu'en anglais : Oculuris le dit et donne le lien"),
            (PartieLocale.EdhTextes, "Tous les textes", "Télécharge aussi d'avance les 11 900 arrêts qui ont un texte français, pour les ouvrir sans internet. Environ 220 Mo à télécharger, 170 Mo sur le disque, 10 minutes"),
            (PartieLocale.Codes, "Codes", "Tous les codes, avec leurs versions antérieures"),
            (PartieLocale.Lois, "Lois", "Constitution, lois, ordonnances et décrets en vigueur, avec leurs versions antérieures"),
            (PartieLocale.Concorde, "Anciens numéros", "Correspondances entre anciens et nouveaux articles : le 1240 du Code civil est l'ancien 1382"),
            (PartieLocale.Ce, "CE et TC", "Conseil d'État et Tribunal des conflits"),
            (PartieLocale.Caa, "CAA", "Cours administratives d'appel"),
            (PartieLocale.Cass, "Arrêts publiés", "Arrêts de la Cour de cassation publiés au Bulletin"),
            (PartieLocale.Inca, "Inédits", "Arrêts de la Cour de cassation non publiés"),
        }.Select(x => (x.Item1, Case(x.Item2, x.Item3))).ToList();

        fenetre = new Window
        {
            Title = "Réglages d'Oculuris", Width = Largeur + 80, SizeToContent = SizeToContent.Height, MaxHeight = 700, ResizeMode = ResizeMode.CanMinimize,
            WindowStartupLocation = WindowStartupLocation.CenterScreen, Icon = Icones.Rendre(Icones.Application(), 32), ShowInTaskbar = true,
        };
        fenetre.Closing += (_, e) => { e.Cancel = true; fenetre.Hide(); };
        fenetre.Content = onglets;

        // Général
        ouverture.Click += (_, _) =>
        {
            try { Installation.OuvertureAuDemarrage = ouverture.IsChecked == true; }
            catch (Exception e) { ouverture.IsChecked = Installation.OuvertureAuDemarrage; etatMaj.Text = $"Ouverture au démarrage impossible : {e.Message}"; }
        };
        caseEconomie.Click += (_, _) => Rythme.EconomeChoisi = caseEconomie.IsChecked == true;
        verifAuto.Click += (_, _) => MiseAJour.Automatique = verifAuto.IsChecked == true;
        boutonMaj.Click += (_, _) => { if (miseAJour.Disponible != null) miseAJour.Proposer(); else miseAJour.Verifier(false); };
        miseAJour.QuandChange += ActualiserMaj;
        var relancer = Bouton("Redémarrer Oculuris");
        relancer.Click += (_, _) => Redemarrer?.Invoke();
        var soutien = Bouton("Soutenir sur Ko-fi");
        soutien.ToolTip = "ko-fi.com/osaaa";
        soutien.Click += (_, _) => Liens.Ouvrir("https://ko-fi.com/osaaa");
        var version = new TextBlock { FontSize = 13, Margin = new Thickness(0, 8, 0, 0) };
        version.Inlines.Add(new Run($"Oculuris {Version.Courante}") { FontWeight = FontWeights.Bold });
        Page(Onglet.General, "Général",
            Intitule("Démarrage"), ouverture,
            Intitule("Lecture de l'écran"), caseEconomie,
            Note("Oculuris lit l'écran avec la reconnaissance de texte de Windows, sans rien envoyer sur internet. Ses propres fenêtres n'apparaissent pas dans les captures d'écran."),
            version, verifAuto, etatMaj, Rangee(boutonMaj, relancer), soutien);

        // Apparence
        foreach (var s in StyleLoupe.Tous) choixStyle.Items.Add(ElementStyle(s));
        choixStyle.SelectionChanged += (_, _) =>
        {
            if (remplissage || choixStyle.SelectedIndex < 0) return;
            Preferences.Ecrire("styleLoupe", StyleLoupe.Tous[choixStyle.SelectedIndex].Id);
            QuandStyleChange?.Invoke();
        };
        personnaliser.Click += (_, _) =>
        {
            StyleLoupe.Personnalise = personnaliser.IsChecked == true;
            // Fige le point de départ, pour que changer ensuite la liste ne modifie pas les réglages personnels.
            if (StyleLoupe.Personnalise) StyleLoupe.Perso = StyleLoupe.Perso;
            ActualiserPerso();
            QuandStyleChange?.Invoke();
        };
        couleurLoupe.Click += (_, _) => ChoisirCouleur(true);
        couleurPastille.Click += (_, _) => ChoisirCouleur(false);
        foreach (var c in new[] { couleurLoupe, couleurPastille }) { c.Width = 44; c.Height = 24; c.Padding = new Thickness(0); }
        opaciteLoupe.ValueChanged += (_, _) => ChangerPerso();
        opacitePastille.ValueChanged += (_, _) => ChangerPerso();
        lignesPerso.Add(Ligne("Couleur de la loupe", couleurLoupe, exempleLoupe));
        lignesPerso.Add(Ligne("Couleur de la pastille", couleurPastille));
        lignesPerso.Add(Ligne("Opacité de la loupe", opaciteLoupe, valeurLoupe));
        lignesPerso.Add(Ligne("Opacité de la pastille", opacitePastille, valeurPastille));
        caseReactivite.Click += (_, _) => { Reactivite.Active = caseReactivite.IsChecked == true; QuandReactiviteChange?.Invoke(); };
        choixVerre.Items.Add("Dépoli");
        choixVerre.Items.Add("Clair");
        choixVerre.SelectionChanged += (_, _) =>
        {
            if (remplissage) return;
            Verre.Depoli = choixVerre.SelectedIndex == 0;
            remplissage = true;
            translucidite.Value = Verre.Translucidite;
            remplissage = false;
            Legendes();
            QuandTransluciditeChange?.Invoke();
        };
        translucidite.ValueChanged += (_, _) =>
        {
            if (remplissage) return;
            Verre.Translucidite = translucidite.Value;
            Legendes();
            QuandTransluciditeChange?.Invoke();
        };
        largeurEncart.ValueChanged += (_, _) => ChangerLimites();
        hauteurEncart.ValueChanged += (_, _) => ChangerLimites();
        var exemple = Bouton("Voir un exemple");
        exemple.Click += (_, _) =>
        {
            var h = new System.Windows.Interop.WindowInteropHelper(fenetre).Handle;
            if (h != IntPtr.Zero && Natif.GetWindowRect(h, out var r)) QuandExemple?.Invoke(new Rect(r.Left, r.Top, r.Width, r.Height));
        };
        var habituelles = Bouton("Tailles par défaut");
        habituelles.Click += (_, _) =>
        {
            remplissage = true;
            largeurEncart.Value = LimitesEncart.LargeurHabituelle;
            hauteurEncart.Value = LimitesEncart.HauteurHabituelle;
            remplissage = false;
            ChangerLimites();
        };
        Page(Onglet.Apparence, "Apparence",
            new UIElement[] { Intitule("Loupe"), Rangee(choixStyle, personnaliser) }.Concat(lignesPerso).Concat(new UIElement[]
            {
                caseReactivite,
                Intitule("Encart"), Ligne("Type de verre", choixVerre), Ligne("Translucidité", translucidite, valeurTranslucidite),
                Ligne("Largeur maximale", largeurEncart, valeurLargeur), Ligne("Hauteur maximale", hauteurEncart, valeurHauteur), Rangee(exemple, habituelles),
            }).ToArray());

        // Détection
        var ajouter = Bouton("+ Ajouter");
        ajouter.Click += (_, _) => { AjouterAbreviation(new Abreviation("", "")); abreviations.Last().abr.Focus(); };
        var importer = Bouton("Importer…");
        importer.Click += (_, _) => Importer();
        var exporter = Bouton("Exporter…");
        exporter.Click += (_, _) => Exporter();
        Page(Onglet.Detection, "Détection",
            Intitule("Mes abréviations"),
            Note("À gauche, ce que tu écris ; à droite, ce que cela désigne : un code, la Constitution ou une juridiction de la liste, ou bien une loi ou un arrêt écrits normalement, par exemple « loi n° 85-677 du 5 juillet 1985 »."),
            tableAbreviations, Rangee(ajouter, importer, exporter),
            Note("L'abréviation d'un texte est reconnue à côté d'un article (« art. 55 C° »), celle d'un arrêt après le mot « arrêt », « affaire » ou « jurisprudence ». Elle passe avant celles d'Oculuris."));

        // Textes et sources
        foreach (var (p, c) in casesSources)
        {
            var partie = p;
            c.Click += (_, _) =>
            {
                partie.Choisir(c.IsChecked == true);
                // Les textes d'une cour ne servent à rien sans sa liste.
                switch (partie, c.IsChecked == true)
                {
                    case (PartieLocale.CjueTextes, true): PartieLocale.Cjue.Choisir(true); break;
                    case (PartieLocale.EdhTextes, true): PartieLocale.Edh.Choisir(true); break;
                    case (PartieLocale.Cjue, false): PartieLocale.CjueTextes.Choisir(false); break;
                    case (PartieLocale.Edh, false): PartieLocale.EdhTextes.Choisir(false); break;
                }
                ActualiserBase();
            };
        }
        boutonBase.Click += (_, _) => { if (gardien.EnCours) gardien.Annuler(); else gardien.Lancer(true); };
        gardien.QuandChange += ActualiserBase;
        choixCode.Items.Add("Ignorer l'article");
        choixCode.Items.Add("Demander la source au clic (par défaut)");
        foreach (var c in codes) choixCode.Items.Add(c.Nom);
        choixCode.SelectionChanged += (_, _) =>
        {
            if (remplissage) return;
            int i = choixCode.SelectedIndex;
            CodeParDefaut = i > 1 ? codes[i - 2].Id : i == 1 ? Demander : "";
            QuandCodeChange?.Invoke(CodeParDefaut);
        };
        foreach (var d in Reserve.Delais) choixDelai.Items.Add(d.nom);
        choixDelai.SelectionChanged += async (_, _) =>
        {
            if (remplissage || choixDelai.SelectedIndex < 0) return;
            Reserve.Jours = Reserve.Delais[choixDelai.SelectedIndex].jours;
            await Task.Run(() => { try { bibliotheque.Purger(); } catch { } });
            ActualiserStockage();
        };
        var ouvrirDossier = Bouton("Ouvrir le dossier");
        ouvrirDossier.Click += (_, _) =>
        {
            try { Directory.CreateDirectory(Reserve.Habituelle.Dossier); Liens.Dossier(Reserve.Habituelle.Dossier); }
            catch (Exception e) { stockage.Text = $"Dossier inaccessible : {e.Message}"; }
        };
        var enregistrer = Bouton("Enregistrer et tester");
        enregistrer.Click += (_, _) => EnregistrerPiste();
        var inscription = Bouton("Ouvrir piste.gouv.fr");
        inscription.Click += (_, _) => Liens.Ouvrir("https://piste.gouv.fr/registration");
        // Livrés avec Oculuris : ces cases, toujours cochées, montrent qu'ils sont là.
        var livres = new[] { ("DDHC", "Déclaration des droits de l'homme et du citoyen de 1789"), ("Préambule 1946", "Préambule de la Constitution du 27 octobre 1946") }
            .Select(x => (UIElement)new CheckBox { Content = x.Item1, IsChecked = true, IsEnabled = false, ToolTip = x.Item2 + ", livré avec Oculuris : rien à télécharger" }).ToArray();
        UIElement Source(string nom, PartieLocale[] parties, params UIElement[] plus)
        {
            var g = new DockPanel();
            var l = new TextBlock { Text = nom, Width = 190, Margin = new Thickness(0, 6, 0, 0) };
            DockPanel.SetDock(l, Dock.Left);
            g.Children.Add(l);
            var p = new WrapPanel();
            foreach (var c in casesSources.Where(x => parties.Contains(x.partie)).Select(x => x.caseSource).Concat(plus))
            {
                if (c is CheckBox b) { b.MinWidth = 0; b.Margin = new Thickness(0, 0, 14, 0); }
                p.Children.Add(c);
            }
            g.Children.Add(p);
            return g;
        }
        ident.SetValue(TextBoxHint, "Client ID");
        Page(Onglet.Textes, "Textes et sources",
            Intitule("Sources locales"),
            Note("Textes officiels gardés sur ce PC : ils s'ouvrent aussitôt, même hors connexion, et se mettent à jour chaque jour."),
            Note("Quand une source est là, Oculuris ne cherche ses textes sur internet que si tu cliques sur « Chercher sur internet »."),
            Source("Sources constitutionnelles", new[] { PartieLocale.Const58 }, livres),
            Source("Conseil constitutionnel", new[] { PartieLocale.Constit }),
            Source("Normes de la CEDH", new[] { PartieLocale.Cedh }),
            Source("Textes de l'Union européenne", new[] { PartieLocale.Traites, PartieLocale.Ue }),
            Source("Arrêts de la CJUE", new[] { PartieLocale.Cjue, PartieLocale.CjueTextes }),
            Source("Arrêts de la CourEDH", new[] { PartieLocale.Edh, PartieLocale.EdhTextes }),
            Source("Dispositions légales", new[] { PartieLocale.Codes, PartieLocale.Lois, PartieLocale.Concorde }),
            Source("Jurisprudence administrative", new[] { PartieLocale.Ce, PartieLocale.Caa }),
            Source("Jurisprudence judiciaire", new[] { PartieLocale.Cass, PartieLocale.Inca }),
            boutonBase, barre, aCompleter, etatBase,
            Intitule("Article cité sans code ni loi"), choixCode,
            Intitule("Références gardées sur ce PC"), Rangee(new TextBlock { Text = "Garder les textes consultés :", VerticalAlignment = VerticalAlignment.Center }, choixDelai), Rangee(ouvrirDossier, stockage),
            Intitule("Accès PISTE (facultatif)"),
            Note("Il donne les arrêts récents. Sans lui, l'application utilise des copies libres. Les identifiants restent dans le gestionnaire d'identifiants de Windows."),
            Etiquette("Client ID"), ident, Etiquette("Client Secret"), secret, Rangee(enregistrer, inscription), etat);

        // Copiage
        genreCopie.Items.Add("Disposition");
        genreCopie.Items.Add("Jurisprudence");
        genreCopie.SelectedIndex = 0;
        genreCopie.SelectionChanged += (_, _) => ActualiserCopie();
        foreach (var f in Copie.Formats) choixFormat.Items.Add(f.nom);
        foreach (var p in Copie.Places) choixPlace.Items.Add(p.nom);
        foreach (var c in Copie.Couleurs) couleurEncadre.Items.Add(c.nom);
        foreach (var c in new[] { choixFormat, choixPlace, choixNiveau, couleurEncadre }) c.SelectionChanged += (_, _) => ChangerCopie();
        foreach (var c in new[] { casePerso, caseGuillemets, caseItalique, caseGras, caseLien, casePublication }) c.Click += (_, _) => ChangerCopie();
        icone.TextChanged += (_, _) =>
        {
            if (remplissage) return;
            // Un seul emoji : le dernier saisi remplace le précédent.
            var e = Copie.Emoji(icone.Text) ?? "";
            if (icone.Text != e) { remplissage = true; icone.Text = e; icone.CaretIndex = e.Length; remplissage = false; }
            ChangerCopie();
        };
        var emojis = Bouton("Emoji…");
        emojis.Click += (_, _) => OuvrirEmojis();
        ligneEncadre = Ligne("Icône et couleur", icone, emojis, couleurEncadre);
        ajoutRemplacement = Bouton("+ Remplacer un élément");
        ajoutRemplacement.Click += (_, _) =>
        {
            var pris = remplacements.Select(r => elements[Math.Max(0, r.element.SelectedIndex)].Id).ToHashSet();
            var id = (elements.FirstOrDefault(e => !pris.Contains(e.Id)) ?? elements[0]).Id;
            AjouterRemplacement(new Copie.Remplacement(id, Usage(id)));
            ChangerCopie();
            remplacements.Last().texte.Focus();
        };
        Page(Onglet.Copiage, "Copiage",
            Intitule("Bouton Copier"), genreCopie,
            Ligne("Format", choixFormat), ligneEncadre, Ligne("Référence", choixNiveau, casePerso), tableRemplacements, ajoutRemplacement, Ligne("Emplacement", choixPlace),
            caseGuillemets, caseItalique, caseGras, caseLien, casePublication, noteFormat,
            Intitule("Ce qui sera copié"), apercuCopie);

        onglets.SelectionChanged += (s, e) =>
        {
            if (e.Source != onglets) return;
            switch ((Onglet)onglets.SelectedIndex)
            {
                case Onglet.General: ActualiserMaj(); break;
                case Onglet.Detection: ChargerAbreviations(); break;
                case Onglet.Textes: ActualiserBase(); break;
                case Onglet.Copiage: ActualiserCopie(); break;
            }
        };
    }

    private static readonly DependencyProperty TextBoxHint = DependencyProperty.RegisterAttached("Indication", typeof(string), typeof(Reglages));

    private static TextBlock Etiquette(string s) => new() { Text = s, FontSize = 11, Margin = new Thickness(0, 4, 0, 0) };

    private void Page(Onglet o, string titre, params UIElement[] vues)
    {
        var pile = new StackPanel { Margin = new Thickness(8, 8, 8, 20), Width = Largeur };
        foreach (var v in vues)
        {
            if (v is FrameworkElement f && f.Margin == default) f.Margin = new Thickness(0, 0, 0, 8);
            pile.Children.Add(v);
        }
        pages[o] = pile;
        onglets.Items.Add(new TabItem { Header = titre, Content = new ScrollViewer { Content = pile, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = 560 } });
    }

    private static FrameworkElement ElementStyle(StyleLoupe s)
    {
        var p = new StackPanel { Orientation = Orientation.Horizontal };
        p.Children.Add(new System.Windows.Controls.Image { Source = s.Apercu(16), Width = 16, Height = 16, Margin = new Thickness(0, 0, 8, 0) });
        p.Children.Add(new TextBlock { Text = s.Nom });
        return p;
    }

    /// <summary>Pour les essais : la fenêtre s'ouvre sans prendre la main.</summary>
    public static bool SansActiver;

    public void Montrer(Onglet? onglet = null)
    {
        remplissage = true;
        choixCode.SelectedIndex = CodeParDefaut == Demander ? 1 : codes.ToList().FindIndex(c => c.Id == CodeParDefaut) is int i && i >= 0 ? i + 2 : 0;
        ouverture.IsChecked = Installation.OuvertureAuDemarrage;
        choixStyle.SelectedIndex = Math.Max(0, Array.FindIndex(StyleLoupe.Tous, s => s.Id == StyleLoupe.Choisi.Id));
        choixDelai.SelectedIndex = Math.Max(0, Array.FindIndex(Reserve.Delais, d => d.jours == Reserve.Jours) is int k && k >= 0 ? k : 2);
        ident.Text = Trousseau.Lire("id");
        secret.Password = Trousseau.Lire("secret");
        etat.Text = "";
        caseReactivite.IsChecked = Reactivite.Active;
        caseEconomie.IsChecked = Rythme.EconomeChoisi;
        verifAuto.IsChecked = MiseAJour.Automatique;
        remplissage = false;
        ActualiserPerso();
        ActualiserBase();
        ActualiserStockage();
        ActualiserMaj();
        _ = Task.Run(() => { try { bibliotheque.Purger(); } catch { } }).ContinueWith(_ => fenetre.Dispatcher.BeginInvoke(ActualiserStockage));
        if (onglet is { } o) onglets.SelectedIndex = (int)o;
        else if (onglets.SelectedIndex < 0) onglets.SelectedIndex = 0;
        if (onglets.SelectedIndex == (int)Onglet.Detection) ChargerAbreviations();
        if (onglets.SelectedIndex == (int)Onglet.Copiage) ActualiserCopie();
        fenetre.ShowActivated = !SansActiver;
        fenetre.Show();
        if (fenetre.WindowState == WindowState.Minimized) fenetre.WindowState = WindowState.Normal;
        if (!SansActiver) fenetre.Activate();
    }

    // Mise à jour

    private void ActualiserMaj()
    {
        etatMaj.Text = miseAJour.Message;
        etatMaj.Visibility = miseAJour.Message.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        boutonMaj.Content = miseAJour.Disponible is { } p ? $"Mettre à jour vers {p.Version}" : "Rechercher une mise à jour";
        boutonMaj.IsEnabled = !miseAJour.Occupe;
    }

    // Loupe

    private void ActualiserPerso()
    {
        remplissage = true;
        var s = StyleLoupe.Perso;
        personnaliser.IsChecked = StyleLoupe.Personnalise;
        choixStyle.IsEnabled = !StyleLoupe.Personnalise;
        foreach (var l in lignesPerso) l.Visibility = StyleLoupe.Personnalise ? Visibility.Visible : Visibility.Collapsed;
        couleurLoupe.Background = new SolidColorBrush(s.Trait.Couleur());
        couleurPastille.Background = new SolidColorBrush((s.Pastille ?? new Teinte(1, 0.85, 0.29)).Couleur());
        opaciteLoupe.Value = s.OpaciteTrait;
        opacitePastille.Value = s.OpacitePastille;
        largeurEncart.Value = LimitesEncart.Largeur;
        hauteurEncart.Value = LimitesEncart.Hauteur;
        choixVerre.SelectedIndex = Verre.Depoli ? 0 : 1;
        translucidite.Value = Verre.Translucidite;
        remplissage = false;
        Legendes();
    }

    private void Legendes()
    {
        static string Pourcent(double x) => $"{(int)Math.Round(x * 100)} %";
        valeurLoupe.Text = Pourcent(opaciteLoupe.Value);
        valeurPastille.Text = Pourcent(opacitePastille.Value);
        valeurTranslucidite.Text = Pourcent(translucidite.Value);
        valeurLargeur.Text = Pourcent(LimitesEncart.Largeur) + " de l'écran";
        valeurHauteur.Text = Pourcent(LimitesEncart.Hauteur) + " de l'écran";
        exempleLoupe.Source = StyleLoupe.Perso.Apercu(22);
    }

    private void ChangerPerso(Teinte? trait = null, Teinte? pastille = null)
    {
        if (remplissage) return;
        var s = StyleLoupe.Perso;
        StyleLoupe.Perso = s with { Trait = trait ?? s.Trait, Pastille = pastille ?? s.Pastille, OpaciteTrait = opaciteLoupe.Value, OpacitePastille = opacitePastille.Value };
        ActualiserPerso();
        QuandStyleChange?.Invoke();
    }

    private void ChoisirCouleur(bool loupe)
    {
        var s = StyleLoupe.Perso;
        var t = loupe ? s.Trait : s.Pastille ?? new Teinte(1, 0.85, 0.29);
        using var d = new System.Windows.Forms.ColorDialog { FullOpen = true, Color = System.Drawing.Color.FromArgb((int)(t.R * 255), (int)(t.V * 255), (int)(t.B * 255)) };
        if (d.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;
        var n = new Teinte(d.Color.R / 255.0, d.Color.G / 255.0, d.Color.B / 255.0);
        if (loupe) ChangerPerso(trait: n); else ChangerPerso(pastille: n);
    }

    private void ChangerLimites()
    {
        if (remplissage) return;
        // Par pas de 5 %, pour retrouver facilement une valeur.
        static double Arrondi(double x) => Math.Round(x * 20) / 20;
        double l = Arrondi(largeurEncart.Value), h = Arrondi(hauteurEncart.Value);
        if (l == LimitesEncart.Largeur && h == LimitesEncart.Hauteur) return;
        (LimitesEncart.Largeur, LimitesEncart.Hauteur) = (l, h);
        Legendes();
        QuandLimitesChangent?.Invoke();
    }

    // Abréviations

    private void ChargerAbreviations()
    {
        tableAbreviations.Children.Clear();
        abreviations.Clear();
        foreach (var a in Abreviation.Toutes) AjouterAbreviation(a);
        Juger(false);
    }

    private void AjouterAbreviation(Abreviation a)
    {
        var abr = new TextBox { Text = a.Abr, Width = 100 };
        var cible = new ComboBox { IsEditable = true, Width = 290, ItemsSource = cibles, Text = a.Cible, IsTextSearchEnabled = true, ToolTip = "Constitution, loi n° 85-677, Civ. 1re, 3 mai 2000…" };
        var etatLigne = new TextBlock { FontSize = 11, TextWrapping = TextWrapping.Wrap, MaxWidth = Largeur, Visibility = Visibility.Collapsed };
        var retirer = new Button { Content = "−", Width = 28, ToolTip = "Retirer cette abréviation" };
        var haut = Rangee(abr, new TextBlock { Text = "→", VerticalAlignment = VerticalAlignment.Center }, cible, retirer);
        var v = new StackPanel { Margin = new Thickness(0, 0, 0, 6) };
        v.Children.Add(haut);
        v.Children.Add(etatLigne);
        tableAbreviations.Children.Add(v);
        abreviations.Add((abr, cible, etatLigne, v));
        abr.LostFocus += (_, _) => Juger(true);
        cible.LostFocus += (_, _) => Juger(true);
        cible.DropDownClosed += (_, _) => Juger(true);
        retirer.Click += (_, _) =>
        {
            int i = abreviations.FindIndex(x => x.vue == v);
            if (i < 0) return;
            abreviations.RemoveAt(i);
            tableAbreviations.Children.Remove(v);
            Juger(true);
        };
    }

    private void Juger(bool enregistrer)
    {
        var valeurs = abreviations.Select(l => new Abreviation(l.abr.Text.Trim(), (l.cible.Text ?? "").Trim())).ToList();
        var completes = valeurs.Where(v => v.Complete).ToList();
        if (enregistrer)
        {
            if (completes.SequenceEqual(Abreviation.Toutes) && abreviations.All(l => l.etat.Text.Length > 0)) return;
            Abreviation.Toutes = completes;
        }
        var verdicts = new Queue<Verdict>(QuandAbreviationsChange?.Invoke(completes) ?? new());
        for (int i = 0; i < abreviations.Count; i++)
        {
            var l = abreviations[i];
            var verdict = valeurs[i].Complete && verdicts.Count > 0 ? verdicts.Dequeue() : null;
            l.etat.Text = verdict == null ? "" : (verdict.Ok ? "✓ " : "✗ ") + verdict.Message;
            l.etat.Foreground = Brushes.Gray;
            l.etat.Visibility = verdict == null ? Visibility.Collapsed : Visibility.Visible;
        }
    }

    private void Exporter()
    {
        var d = new SaveFileDialog { FileName = "Abréviations Oculuris.json", Filter = "JSON|*.json" };
        if (d.ShowDialog(fenetre) != true) return;
        try { File.WriteAllText(d.FileName, JsonSerializer.Serialize(Abreviation.Toutes, new JsonSerializerOptions(Json.Options) { WriteIndented = true })); }
        catch (Exception e) { Dialogue.Dire("Exportation impossible", e.Message); }
    }

    /// <summary>Ajoute les abréviations d'un fichier ; celles qui existent déjà prennent le sens du fichier.</summary>
    private void Importer()
    {
        var d = new OpenFileDialog { Filter = "JSON|*.json" };
        if (d.ShowDialog(fenetre) != true) return;
        List<Abreviation>? l;
        try { l = JsonSerializer.Deserialize<List<Abreviation>>(File.ReadAllText(d.FileName), Json.Options); } catch { l = null; }
        if (l == null) { Dialogue.Dire("Fichier non reconnu", "Choisis un fichier exporté depuis Oculuris."); return; }
        var nouvelles = l.Where(a => a.Complete).ToList();
        Abreviation.Toutes = Abreviation.Toutes.Where(a => !nouvelles.Any(n => n.Abr == a.Abr)).Concat(nouvelles).ToList();
        ChargerAbreviations();
        QuandAbreviationsChange?.Invoke(Abreviation.Toutes);
    }

    // Textes et sources

    private void ActualiserBase()
    {
        foreach (var (p, c) in casesSources)
        {
            c.IsChecked = p.Choisie();
            c.IsEnabled = !gardien.EnCours;
        }
        etatBase.Text = string.Join("\n", (gardien.EnCours ? new[] { gardien.Message } : new[] { gardien.Message, gardien.AFaire, gardien.Bilan }).Where(s => s.Length > 0));
        var manques = gardien.EnCours ? new() : gardien.ACompleter;
        aCompleter.Content = manques.Count == 0 ? null : Infos.Lignes(manques, "À retélécharger une fois (1,2 Go) pour ", etatBase.FontSize, etatBase.Foreground);
        aCompleter.Visibility = manques.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        barre.Visibility = gardien.EnCours && gardien.Progression != null ? Visibility.Visible : Visibility.Collapsed;
        barre.Value = gardien.Progression ?? 0;
        boutonBase.Content = gardien.EnCours ? "Interrompre" : "Télécharger et mettre à jour";
    }

    private void ActualiserStockage()
    {
        var (nombre, octets) = Reserve.Habituelle.Bilan();
        stockage.Text = nombre == 0 ? "Aucune référence gardée" : $"{nombre} référence{(nombre > 1 ? "s" : "")}, {Taille(octets)}";
    }

    private static string Taille(long o) => o < 1_000_000 ? $"{Math.Max(1, o / 1000)} Ko" : $"{o / 1_000_000.0:0.#} Mo";

    private async void EnregistrerPiste()
    {
        Trousseau.Ecrire("id", ident.Text.Trim());
        Trousseau.Ecrire("secret", secret.Password.Trim());
        bibliotheque.Oublier();
        if (ident.Text.Trim().Length == 0 || secret.Password.Trim().Length == 0)
        {
            etat.Text = "Identifiants effacés.";
            return;
        }
        etat.Text = "Test en cours…";
        try
        {
            await bibliotheque.TesterPiste();
            etat.Text = "Connexion réussie.";
        }
        catch (Exception e) { etat.Text = $"Échec : {e.Message}"; }
    }

    // Copiage

    private bool PourArrets => genreCopie.SelectedIndex == 1;
    private IEnumerable<CodeConnu> TousLesCodes => codes.Concat(Traite.Codes);
    private string Usage(string element) => Copie.Usage(element, Copie.Reglages(PourArrets).Niveau_, TousLesCodes);

    private void AjouterRemplacement(Copie.Remplacement r)
    {
        var menu = new ComboBox { Width = 230 };
        foreach (var e in elements) menu.Items.Add(e.Nom);
        menu.SelectedIndex = Math.Max(0, elements.FindIndex(e => e.Id == r.Element));
        var texte = new TextBox { Text = r.Texte, Width = 175 };
        var retirer = new Button { Content = "−", Width = 28, ToolTip = "Ne plus remplacer cet élément" };
        var v = Rangee(menu, new TextBlock { Text = "→", VerticalAlignment = VerticalAlignment.Center }, texte, retirer);
        v.Margin = new Thickness(0, 0, 0, 6);
        tableRemplacements.Children.Add(v);
        remplacements.Add((menu, texte, v));
        string propose = Usage(r.Element);
        menu.SelectionChanged += (_, _) =>
        {
            if (remplissage) return;
            var t = Usage(elements[Math.Max(0, menu.SelectedIndex)].Id);
            // Un texte déjà personnalisé est gardé.
            if (texte.Text == propose || texte.Text.Length == 0) texte.Text = t;
            propose = t;
            ChangerCopie();
        };
        texte.TextChanged += (_, _) => ChangerCopie();
        retirer.Click += (_, _) =>
        {
            remplacements.RemoveAll(x => x.vue == v);
            tableRemplacements.Children.Remove(v);
            ChangerCopie();
        };
    }

    private List<Copie.Remplacement> ValeursRemplacements => remplacements.Select(r => new Copie.Remplacement(elements[Math.Max(0, r.element.SelectedIndex)].Id, r.texte.Text)).ToList();

    private void ChangerCopie()
    {
        if (remplissage) return;
        var avant = Copie.Reglages(PourArrets);
        var c = new Copie
        {
            Cadre = new Copie.Encadre(icone.Text, Copie.Couleurs[Math.Max(0, couleurEncadre.SelectedIndex)].id),
            Format_ = Copie.Formats[Math.Max(0, choixFormat.SelectedIndex)].format,
            Place_ = Copie.Places[Math.Max(0, choixPlace.SelectedIndex)].place,
            Niveau_ = (Copie.Niveau)Math.Max(0, choixNiveau.SelectedIndex),
            Guillemets = caseGuillemets.IsChecked == true, Italique = caseItalique.IsChecked == true, Gras = caseGras.IsChecked == true,
            Lien = caseLien.IsChecked == true, Publication = casePublication.IsChecked == true,
            Personnalise = casePerso.IsChecked == true,
            Remplacements = ValeursRemplacements,
        };
        c.Enregistrer(PourArrets);
        ActualiserCopie(recharger: false);
    }

    private void ActualiserCopie() => ActualiserCopie(true);

    private void ActualiserCopie(bool recharger)
    {
        bool arret = PourArrets;
        var c = Copie.Reglages(arret);
        remplissage = true;
        try
        {
            if (recharger || choixNiveau.Items.Count == 0)
            {
                choixNiveau.Items.Clear();
                foreach (var n in Enum.GetValues<Copie.Niveau>()) choixNiveau.Items.Add(Copie.Nom(n, arret));
                elements = Copie.Elements(arret, TousLesCodes);
                tableRemplacements.Children.Clear();
                remplacements.Clear();
                foreach (var r in c.Remplacements) AjouterRemplacement(r);
            }
            choixFormat.SelectedIndex = Array.FindIndex(Copie.Formats, f => f.format == c.Format_);
            choixPlace.SelectedIndex = Array.FindIndex(Copie.Places, p => p.place == c.Place_);
            choixNiveau.SelectedIndex = (int)c.Niveau_;
            casePerso.IsChecked = c.Personnalise;
            tableRemplacements.Visibility = ajoutRemplacement!.Visibility = c.Personnalise ? Visibility.Visible : Visibility.Collapsed;
            couleurEncadre.SelectedIndex = Math.Max(0, Array.FindIndex(Copie.Couleurs, x => x.id == c.Cadre.Couleur));
            if (icone.Text != c.Cadre.Icone) icone.Text = c.Cadre.Icone;
            caseGuillemets.IsChecked = c.Guillemets;
            caseItalique.IsChecked = c.Italique;
            caseGras.IsChecked = c.Gras;
            caseLien.IsChecked = c.Lien;
            casePublication.IsChecked = c.Publication;
            caseLien.Content = arret ? "Faire de la référence un lien vers Judilibre" : "Faire de la référence un lien vers Légifrance";
            casePublication.Visibility = arret ? Visibility.Visible : Visibility.Collapsed;
            ligneEncadre!.Visibility = c.Format_ == Copie.Format.Encadre ? Visibility.Visible : Visibility.Collapsed;
            noteFormat.Text = c.Format_ switch
            {
                Copie.Format.Citation => "Notion en fera un bloc citation au collage. Ailleurs, les signes de mise en forme resteront visibles.",
                Copie.Format.Encadre => "Laisse l'emoji vide pour un encadré sans icône. Hors de Notion, c'est une citation qui sera collée.",
                _ => "",
            };
            noteFormat.Visibility = c.Format_ == Copie.Format.Simple ? Visibility.Collapsed : Visibility.Visible;

            // L'aperçu montre l'élément remplacé en dernier, pour qu'on voie l'effet de ce qu'on vient de taper.
            var exemple = Copie.Exemple(c.Personnalise ? c.Remplacements.LastOrDefault(r => r.Texte.Length > 0)?.Element : null, arret, TousLesCodes);
            apercuCopie.Inlines.Clear();
            if (c.Format_ == Copie.Format.Encadre && c.Cadre.Icone.Length > 0) apercuCopie.Inlines.Add(new Run(c.Cadre.Icone + "  "));
            foreach (var m in c.Morceaux(exemple))
                apercuCopie.Inlines.Add(new Run(m.Texte)
                {
                    FontWeight = m.Gras ? FontWeights.Bold : FontWeights.Normal, FontStyle = m.Italique ? FontStyles.Italic : FontStyles.Normal,
                    Foreground = SystemColors.ControlTextBrush, TextDecorations = m.Lien == null ? null : TextDecorations.Underline,
                });
        }
        finally { remplissage = false; }
    }

    [DllImport("user32.dll")] private static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);

    /// <summary>Le panneau des emojis de Windows (touche Windows + point).</summary>
    private void OuvrirEmojis()
    {
        icone.Focus();
        icone.SelectAll();
        const byte WIN = 0x5B, POINT = 0xBE;
        const uint RELACHE = 2;
        keybd_event(WIN, 0, 0, UIntPtr.Zero);
        keybd_event(POINT, 0, 0, UIntPtr.Zero);
        keybd_event(POINT, 0, RELACHE, UIntPtr.Zero);
        keybd_event(WIN, 0, RELACHE, UIntPtr.Zero);
    }
}
