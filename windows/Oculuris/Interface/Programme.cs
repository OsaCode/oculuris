using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace Oculuris;

/// <summary>L'application : une icône près de l'horloge, la lecture de l'écran, les loupes et les encarts.</summary>
public sealed class Application
{
    private Forms.NotifyIcon icone = null!;
    private readonly Bibliotheque bibliotheque = new();
    private readonly Loupes loupes = new();
    private readonly GardienBase gardien = new();
    private readonly MiseAJour miseAJour = new();
    private Detecteur detecteur = null!;
    private Guetteur guetteur = null!;
    private Encarts encart = null!;
    private Recherche recherche = null!;
    private Reactivite reactivite = null!;
    private Reglages? reglages;
    private int nombre;
    private string? souci;
    private bool endormi, verrouille;

    private static bool EnPause
    {
        get => Preferences.Booleen("enPause");
        set => Preferences.Ecrire("enPause", value);
    }

    public void Lancer()
    {
        Installateur.Nettoyer();
        var d = Detecteur.Creer(Detecteur.Script());
        if (d == null)
        {
            Dialogue.Dire("L'installation d'Oculuris est incomplète", "Le détecteur de références n'a pas pu démarrer. Retélécharge Oculuris depuis GitHub.");
            System.Windows.Application.Current.Shutdown();
            return;
        }
        detecteur = d;
        d.Configurer(Abreviation.Toutes);
        BaseLegi.Codes = d.Codes.GroupBy(c => BaseLegi.Cle(c.Nom)).ToDictionary(g => g.Key, g => g.First().Id);
        BaseLegi.Noms = d.Codes.GroupBy(c => c.Id).ToDictionary(g => g.Key, g => g.First().Nom);
        gardien.Surveiller();
        miseAJour.Redemarrer = Redemarrer;
        miseAJour.Surveiller();
        Souris.Demarrer();
        CaptureUtilisateur.SurveillerSurgissantes();
        CaptureUtilisateur.SurveillerOutil();
        encart = new Encarts(bibliotheque, d.Codes);
        encart.Completer = (r, s) => d.Completer(r, s);
        encart.Citer = (t, r) => t.Length > 200_000 ? new() : Renvois.Resoudre(d.Detecter(t, ""), t, r);
        encart.Lire = s => d.Detecter(s, Reglages.CodeParDefaut).FirstOrDefault(x => !x.EstArticle || x.Code != null);
        encart.QuandEchappe = () => recherche.Fermer();
        recherche = new Recherche();
        recherche.Chercher = OuvrirSaisie;
        // Une référence qu'on vient de copier est proposée ; il suffit d'appuyer sur Entrée.
        recherche.Proposition = () =>
        {
            try
            {
                var copie = Clipboard.ContainsText() ? Clipboard.GetText() : null;
                if (copie == null || copie.Length >= 80 || d.Detecter(copie, "").Count == 0) return "";
                return copie.Trim();
            }
            catch { return ""; }
        };
        recherche.QuandFerme = () => encart.Cacher();
        recherche.Garder = encart.Contient;
        guetteur = new Guetteur(d) { CodeParDefaut = Reglages.CodeParDefaut };
        reactivite = new Reactivite(guetteur);
        reactivite.Appliquer();
        guetteur.QuandChange = t =>
        {
            nombre = t.Count;
            souci = null;
            loupes.Afficher(t);
        };
        guetteur.QuandErreur = e =>
        {
            souci = e.Message;
            loupes.Afficher(new());
        };
        loupes.QuandClic = (t, cadre) =>
        {
            recherche.Fermer();
            encart.Montrer(t.Reference, cadre, verifier: () => guetteur.Verifier(t));
        };
        loupes.QuandAppuiLong = async (t, cadre) =>
        {
            var r = await guetteur.Verifier(t);
            try
            {
                var c = await bibliotheque.Chercher(r);
                // Un résultat que seul internet pourrait confirmer s'ouvre aussi dans l'encart, avec son lien.
                if (c.Trouve && c.AVerifier != true && c.EnLigne == null)
                {
                    PressePapiers.Deposer(c);
                    return true;
                }
            }
            catch { }
            // Introuvable, plusieurs arrêts possibles ou simple déduction : mieux vaut montrer que copier à l'aveugle.
            encart.Montrer(r, cadre);
            return false;
        };

        CreerIcone();
        Task.Run(() => { try { bibliotheque.Purger(); } catch { } });
        SystemEvents.DisplaySettingsChanged += (_, _) => System.Windows.Application.Current.Dispatcher.BeginInvoke(() => guetteur.EcransChanges());
        SystemEvents.SessionSwitch += (_, e) => System.Windows.Application.Current.Dispatcher.BeginInvoke(() =>
        {
            if (e.Reason is SessionSwitchReason.SessionLock or SessionSwitchReason.ConsoleDisconnect or SessionSwitchReason.RemoteDisconnect) verrouille = true;
            else if (e.Reason is SessionSwitchReason.SessionUnlock or SessionSwitchReason.ConsoleConnect or SessionSwitchReason.RemoteConnect) verrouille = false;
            Actualiser();
        });
        SystemEvents.UserPreferenceChanged += (_, e) =>
        {
            if (e.Category == UserPreferenceCategory.General) System.Windows.Application.Current.Dispatcher.BeginInvoke(DessinerIcone);
        };
        SurveillerEcranEteint();
        Actualiser();
        Unique.QuandRelance = () => recherche.Basculer(PositionIcone());
        // Une minuterie, et non une attente : la lecture de l'écran continue pendant que le message attend sa réponse.
        var minuterie = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        minuterie.Tick += (_, _) => { minuterie.Stop(); ProposerPlans(); if (!Preferences.Booleen("sourcesProposees")) ProposerSources(); };
        minuterie.Start();
    }

    /// <summary>Sans source locale, les textes arrivent en ligne, avec du retard : le téléchargement est proposé une fois, au lancement,
    /// puis reste dans le menu de l'icône tant que rien n'est installé.</summary>
    private void ProposerSources()
    {
        if (gardien.Presentes.Count > 0 || gardien.EnCours) return;
        foreach (var k in new[] { "sourcesProposees", "europePropose" }) Preferences.Ecrire(k, true);
        var r = Dialogue.Choisir("Télécharger les textes officiels ?",
            "Oculuris peut garder les codes, les lois, les arrêts publiés et les arrêts européens sur ce PC. Les textes s'ouvrent alors aussitôt, même sans internet, et restent à jour tout seuls.\n\n"
            + "Le téléchargement pèse environ 2,9 Go et se fait en arrière-plan : tu peux utiliser Oculuris pendant ce temps.",
            "Télécharger (recommandé)", "Choisir les textes…", "Plus tard");
        if (r == 0) gardien.Lancer(true);
        if (r is 0 or 1) MontrerReglages(Reglages.Onglet.Textes);
    }

    /// <summary>Nouveautés qui demandent un téléchargement : base installée avant elles, ou source ajoutée depuis.
    /// Proposé une seule fois par nouveauté ; les réglages le rappellent ensuite.</summary>
    private void ProposerPlans()
    {
        var b = BaseLegi.Habituelle;
        var manques = b.Manques;
        if (gardien.EnCours || gardien.Presentes.Count == 0) return;
        bool europe = !BaseEurope.Cjue.Installee && !BaseEurope.Edh.Installee && !Preferences.Booleen("europePropose");
        var cles = manques.Count == 0 ? new List<string>() : (b.SansPlans ? new[] { "plansProposes" } : Array.Empty<string>()).Concat(b.CodesAbsents.Select(c => "codePropose." + c)).ToList();
        bool codes = cles.Any(c => !Preferences.Booleen(c));
        if (!codes && !europe) return;
        foreach (var c in cles.Append("europePropose")) Preferences.Ecrire(c, true);
        var arrets = new List<(string texte, List<string> detail)>
        {
            ("consulter les arrêts de la CJUE", new() { "Cour de justice (CJCE, puis CJUE) et Tribunal de l'Union, depuis 1954 : environ 26 000 arrêts.", "Les textes en français sont gardés sur ce PC et s'ouvrent sans internet. Environ 1,2 Go à télécharger, 340 Mo sur le disque." }),
            ("consulter les arrêts de la CourEDH", new() { "Cour européenne des droits de l'homme, depuis 1960 : environ 29 500 arrêts, dont 11 900 avec un texte français.", "Ces textes sont gardés sur ce PC et s'ouvrent sans internet. Environ 220 Mo à télécharger, 170 Mo sur le disque." }),
        };
        var r = Dialogue.Choisir(codes ? "Retélécharger les codes et les lois ?" : "Ajouter les arrêts européens ?",
            (codes ? $"Ta base date d'avant cette version. Le téléchargement pèse {(europe ? "environ 2,6 Go" : "1,2 Go")}. " : "Le téléchargement pèse environ 1,4 Go et dure à peu près une heure. ")
            + $"Oculuris reste utilisable pendant ce temps{(codes ? ", avec la base actuelle" : "")}. Tu pourras aussi le faire plus tard dans les réglages, onglet Textes et sources.\n\nCela permettra de :",
            Infos.Lignes((codes ? manques : new()).Concat(europe ? arrets : new())), "Télécharger", "Plus tard");
        if (r != 0) return;
        if (codes) gardien.CompleterCodes();
        if (europe) gardien.Ajouter(new[] { PartieLocale.Cjue, PartieLocale.CjueTextes, PartieLocale.Edh, PartieLocale.EdhTextes });
        MontrerReglages(Reglages.Onglet.Textes);
    }

    // Icône et menu

    private readonly Forms.ContextMenuStrip options = new();
    private readonly Forms.ToolStripMenuItem etat = new() { Enabled = false };
    private readonly Forms.ToolStripMenuItem pause = new();
    private readonly Forms.ToolStripMenuItem fermerEncarts = new();
    private readonly Forms.ToolStripMenuItem telecharger = new() { Text = "Télécharger les textes officiels…" };
    private readonly Forms.ToolStripMenuItem nouveaute = new();

    private void CreerIcone()
    {
        icone = new Forms.NotifyIcon { Text = "Oculuris\nClic : chercher une référence\nClic droit : options", Visible = true };
        DessinerIcone();
        pause.Click += (_, _) => { EnPause = !EnPause; Actualiser(); };
        fermerEncarts.Click += (_, _) => encart.FermerEpingles();
        telecharger.Click += (_, _) => { if (gardien.EnCours) MontrerReglages(Reglages.Onglet.Textes); else ProposerSources(); };
        nouveaute.Click += (_, _) => miseAJour.Proposer();
        var ouvrirReglages = new Forms.ToolStripMenuItem("Réglages…");
        ouvrirReglages.Click += (_, _) => MontrerReglages();
        var redemarrer = new Forms.ToolStripMenuItem("Redémarrer Oculuris");
        redemarrer.Click += (_, _) => Redemarrer();
        var quitter = new Forms.ToolStripMenuItem("Quitter Oculuris");
        quitter.Click += (_, _) => Quitter();
        options.Items.AddRange(new Forms.ToolStripItem[] { etat, pause, fermerEncarts, nouveaute, telecharger, new Forms.ToolStripSeparator(), ouvrirReglages, new Forms.ToolStripSeparator(), redemarrer, quitter });
        options.Opening += (_, _) => PreparerMenu();
        options.Font = new System.Drawing.Font("Segoe UI", 9f);
        icone.MouseUp += (_, e) =>
        {
            if (e.Button == Forms.MouseButtons.Right || (e.Button == Forms.MouseButtons.Left && (Forms.Control.ModifierKeys & Forms.Keys.Control) != 0))
            {
                recherche.Fermer();
                // Le menu doit appartenir à une fenêtre au premier plan, sinon il ne se ferme pas d'un clic ailleurs.
                Natif.SetForegroundWindow(fenetreMenu.Handle);
                options.Show(Forms.Cursor.Position);
                return;
            }
            if (e.Button == Forms.MouseButtons.Left) recherche.Basculer(PositionIcone());
        };
    }

    private readonly Forms.Form fenetreMenu = new() { ShowInTaskbar = false, FormBorderStyle = Forms.FormBorderStyle.None, Size = new System.Drawing.Size(0, 0), Opacity = 0 };

    private static Point PositionIcone()
    {
        var p = Forms.Cursor.Position;
        return new Point(p.X, p.Y);
    }

    /// <summary>Noire sur une barre des tâches claire, blanche sur une sombre ; estompée en pause.</summary>
    private void DessinerIcone()
    {
        bool clair = false;
        try { clair = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "SystemUsesLightTheme", 0) is int v && v == 1; } catch { }
        var ancienne = icone.Icon;
        icone.Icon = Icones.Notification(clair, !Marche);
        ancienne?.Dispose();
    }

    private void PreparerMenu()
    {
        if (!guetteur.Actif && Marche) Actualiser();
        int n = encart.NombreEpingles;
        fermerEncarts.Visible = n > 0;
        fermerEncarts.Text = n == 1 ? "Fermer l'encart épinglé" : $"Fermer les {n} encarts épinglés";
        telecharger.Visible = gardien.Presentes.Count == 0 || gardien.EnCours;
        telecharger.Text = gardien.EnCours ? "Voir le téléchargement des textes…" : "Télécharger les textes officiels…";
        nouveaute.Visible = miseAJour.Disponible != null;
        nouveaute.Enabled = !miseAJour.Occupe;
        nouveaute.Text = miseAJour.Occupe ? "Mise à jour en cours…" : $"Mettre à jour vers la version {miseAJour.Disponible?.Version}…";
        pause.Text = EnPause ? "Reprendre" : "Mettre en pause";
        etat.Text = EnPause ? "En pause"
            : souci is { } s ? $"Lecture impossible : {s}"
            : nombre == 0 ? "Aucune référence à l'écran" : nombre == 1 ? "1 référence à l'écran" : $"{nombre} références à l'écran";
    }

    private bool Marche => !EnPause && !endormi && !verrouille;

    private void Actualiser()
    {
        if (Marche) guetteur.Demarrer();
        else
        {
            guetteur.Arreter();
            loupes.Afficher(new());
            encart.Cacher();
        }
        if (icone != null) DessinerIcone();
    }

    public void MontrerReglages(Reglages.Onglet? onglet = null)
    {
        if (reglages == null)
        {
            reglages = new Reglages(detecteur.Codes, bibliotheque, gardien, miseAJour);
            reglages.QuandReactiviteChange = () => reactivite.Appliquer();
            reglages.QuandStyleChange = () => loupes.ChangerStyle();
            reglages.QuandLimitesChangent = () => encart.ChangerLimites();
            reglages.QuandTransluciditeChange = () => encart.ChangerTranslucidite();
            // À droite des réglages, pour voir l'effet du curseur en direct.
            reglages.QuandExemple = cadre =>
            {
                if (detecteur.Detecter("article 1240 du code civil", "civ").FirstOrDefault() is not { } r) return;
                encart.Montrer(r, new Rect(cadre.Right + 12, cadre.Top - 22, 1, 1));
            };
            reglages.QuandAbreviationsChange = l =>
            {
                var verdicts = detecteur.Configurer(l);
                guetteur.Relire();
                return verdicts;
            };
            reglages.QuandCodeChange = c =>
            {
                guetteur.CodeParDefaut = c;
                guetteur.Relire();
            };
            reglages.Redemarrer = Redemarrer;
        }
        reglages.Montrer(onglet);
    }

    /// <summary>Saisie à la main, pour ce que la lecture de l'écran aurait manqué. L'encart s'ouvre juste à côté de la barre.</summary>
    private bool OuvrirSaisie(string saisie, Rect barre)
    {
        var code = Reglages.CodeParDefaut;
        Reference? Lire(string s) => detecteur.Detecter(s, code).FirstOrDefault(r => !r.EstArticle || r.Code != null);
        // « 2276 » seul : l'encart demandera d'où vient l'article.
        var groupe = Lire("art. " + saisie) is { EstGroupe: true } g ? g : null;
        var r = groupe ?? Lire(saisie) ?? Lire("art. " + saisie) ?? detecteur.Detecter("art. " + saisie, "").FirstOrDefault();
        if (r == null)
        {
            encart.Cacher();
            return false;
        }
        // L'encart laisse de la place pour une loupe : ici, un petit écart suffit.
        encart.Montrer(r, new Rect(barre.X, barre.Y, barre.Width, Math.Max(1, barre.Height - 14 * Ecrans.EchellePrincipale)));
        return true;
    }

    // Écran éteint : la lecture s'arrête, comme sur Mac.

    private static readonly Guid AffichageConsole = new("6FE69556-704A-47A0-8F24-C28D936FDA47");
    [DllImport("user32.dll")] private static extern IntPtr RegisterPowerSettingNotification(IntPtr hwnd, ref Guid guid, int flags);
    private HwndSource? ecoute;

    private void SurveillerEcranEteint()
    {
        ecoute = new HwndSource(new HwndSourceParameters("Oculuris") { Width = 0, Height = 0, WindowStyle = 0, ParentWindow = new IntPtr(-3) });
        var g = AffichageConsole;
        RegisterPowerSettingNotification(ecoute.Handle, ref g, 0);
        ecoute.AddHook((IntPtr h, int msg, IntPtr w, IntPtr l, ref bool traite) =>
        {
            const int WM_POWERBROADCAST = 0x218, PBT_POWERSETTINGCHANGE = 0x8013, PBT_APMSUSPEND = 4, PBT_APMRESUMEAUTOMATIC = 0x12;
            if (msg != WM_POWERBROADCAST) return IntPtr.Zero;
            int evt = (int)w;
            if (evt == PBT_POWERSETTINGCHANGE)
            {
                // POWERBROADCAST_SETTING : le GUID (16 octets), la taille (4), puis l'état : 0 éteint, 1 allumé, 2 atténué.
                int valeur = Marshal.ReadInt32(l, 20);
                endormi = valeur == 0;
                Actualiser();
            }
            else if (evt == PBT_APMSUSPEND) { endormi = true; Actualiser(); }
            else if (evt == PBT_APMRESUMEAUTOMATIC) { endormi = false; Actualiser(); }
            return IntPtr.Zero;
        });
    }

    public void Quitter()
    {
        guetteur?.Arreter();
        if (icone != null) icone.Visible = false;
        System.Windows.Application.Current.Shutdown();
    }

    /// <summary>Quitte, puis rouvre l'application dès que celle-ci est vraiment fermée.</summary>
    public void Redemarrer()
    {
        try
        {
            var exe = File.Exists(Installation.Exe) ? Installation.Exe : Installation.Courant;
            Unique.Liberer();
            Process.Start(new ProcessStartInfo(exe, "--apres-redemarrage") { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(exe) });
            Quitter();
        }
        catch (Exception e) { Dialogue.Dire("Redémarrage impossible", e.Message); }
    }
}

/// <summary>Une seule Oculuris à la fois : relancée, elle ouvre simplement la barre de recherche de la première.</summary>
public static class Unique
{
    private static Mutex? verrou;
    private static EventWaitHandle? signal;
    public static Action? QuandRelance;

    /// <summary>Faux si une autre Oculuris tourne déjà (elle est alors prévenue).</summary>
    public static bool Prendre(bool attendre)
    {
        var nom = Environment.GetEnvironmentVariable("OCULURIS_INSTANCE") ?? "";
        verrou = new Mutex(false, @"Local\Oculuris.Instance" + nom);
        bool libre;
        try { libre = verrou.WaitOne(attendre ? TimeSpan.FromSeconds(10) : TimeSpan.Zero); }
        catch (AbandonedMutexException) { libre = true; }
        signal = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\Oculuris.Relance" + nom);
        if (!libre)
        {
            signal.Set();
            return false;
        }
        var s = signal;
        var ui = Dispatcher.CurrentDispatcher;
        new Thread(() =>
        {
            while (true)
            {
                try { s.WaitOne(); } catch { return; }
                ui.BeginInvoke(() => QuandRelance?.Invoke());
            }
        }) { IsBackground = true, Name = "Relance" }.Start();
        return true;
    }

    public static void Liberer()
    {
        try { verrou?.ReleaseMutex(); } catch { }
    }
}

public static class Programme
{
    [STAThread]
    public static void Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "--essai-ocr") { Essais.Ocr(args[1]); return; }
        if (args.Length > 0 && args[0] == "--essai-chercher") { EssaisRecherche.Chercher(args[1], args[2]); return; }
        if (args.Length > 0 && args[0] == "--essai-captures") { EssaiCaptures.Lancer(args[1], args.Length > 2 ? args[2] : null); return; }
        if (args.Length > 0 && args[0] == "--essai-oublier-echecs") { EssaisEurope.OublierEchecs(args[1], args[2]); return; }
        if (args.Length > 0 && args[0] == "--essai-actualiser-europe") { EssaisEurope.Actualiser(args[1], args[2]); return; }
        if (args.Length > 0 && args[0] == "--essai-vieillir-echecs") { EssaisEurope.VieillirEchecs(args[1], args[2]); return; }
        if (args.Length > 0 && args[0] == "--essai-compter-europe") { EssaisEurope.Compter(args[1], args[2]); return; }
        if (args.Length > 0 && args[0] == "--essai-liste-europe") { EssaisEurope.Liste(args[1], args[2], args[3], args[4]); return; }
        if (args.Length > 0 && args[0] == "--essai-europe") { EssaisEurope.Texte(args[1], args[2], args[3]); return; }
        if (args.Length > 0 && args[0] == "--essai-tests-detecteur") { EssaisDetecteur.Lancer(args[1], args[2], args[3], args[4]); return; }
        if (args.Length > 0 && args[0] == "--essai-verre") { EssaiVerre.Montrer(); return; }
        if (args.Length > 0 && args[0] == "--essai-detecteur") { Essais.Detecteur(args[1], args[2]); return; }
        if (args.Length > 0 && args[0] == "--essai-capture") { Essais.Capture_(args[1]); return; }
        if (args.Length > 0 && args[0] == "--essai-tailles") { EssaiTailles.Lancer(args[1], args[2], double.Parse(args[3], System.Globalization.CultureInfo.InvariantCulture)); return; }
        if (args.Length > 0 && args[0] == "--essai-corrections") { EssaiCorrections.Lancer(args[1], args[2]); return; }
        if (args.Length > 0 && args[0] == "--essai-image") { EssaiImage.Lancer(args[1], double.Parse(args[2], System.Globalization.CultureInfo.InvariantCulture), args[3]); return; }
        if (args.Length > 0 && args[0] == "--essai-ecran") { EssaiEcran.Lancer(args[1], args[2]); return; }
        if (args.Length > 0 && args[0] == "--essai-encart") { EssaiEncart.Montrer(double.Parse(args[1]), double.Parse(args[2])); return; }
        var app = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
#pragma warning disable WPF0001
        // Boutons, listes, menus et barres de défilement de Windows 11, clairs ou sombres selon le système.
        app.ThemeMode = Environment.GetEnvironmentVariable("OCULURIS_SOMBRE") is { } force ? (force == "1" ? ThemeMode.Dark : ThemeMode.Light) : ThemeMode.System;
#pragma warning restore WPF0001
        Forms.Application.EnableVisualStyles();
        Forms.Application.SetHighDpiMode(Forms.HighDpiMode.PerMonitorV2);
        if (args.Length > 0 && args[0] == "--desinstaller") { Installation.Desinstaller(); return; }
        // Après une mise à jour ou un redémarrage, l'ancienne copie met un instant à se fermer.
        bool apres = args.Contains("--apres-redemarrage");
        if (!Unique.Prendre(apres)) return;
        if (!args.Contains("--demarrage") && Installation.ProposerSiBesoin()) { Unique.Liberer(); return; }
        app.DispatcherUnhandledException += (_, e) =>
        {
            Journal.Ecrire(e.Exception);
            e.Handled = true;
        };
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Journal.Ecrire(e.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, e) => { Journal.Ecrire(e.Exception); e.SetObserved(); };
        var oculuris = new Application();
        app.Startup += (_, _) =>
        {
            oculuris.Lancer();
            if (args.FirstOrDefault(a => a.StartsWith("--reglages")) is { } r) { Reglages.SansActiver = true; oculuris.MontrerReglages(int.TryParse(r.Replace("--reglages", "").TrimStart('='), out var o) ? (Reglages.Onglet)o : null); }
        };
        app.Run();
    }
}

/// <summary>Les erreurs inattendues, gardées dans un fichier pour comprendre un souci après coup.</summary>
public static class Journal
{
    public static void Ecrire(Exception? e)
    {
        if (e == null) return;
        try
        {
            Directory.CreateDirectory(Dossiers.Racine);
            var f = Path.Combine(Dossiers.Racine, "erreurs.log");
            if (File.Exists(f) && new FileInfo(f).Length > 1_000_000) File.Delete(f);
            File.AppendAllText(f, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {Version.Courante}\n{e}\n\n");
        }
        catch { }
    }
}
