using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Oculuris;

/// <summary>Couleurs et polices, qui suivent le mode clair ou sombre de Windows.</summary>
public static class Theme
{
    public static bool Sombre
    {
        get
        {
            // Pour les essais : force le thème sombre sans toucher aux réglages de Windows.
            if (Environment.GetEnvironmentVariable("OCULURIS_SOMBRE") is { } force) return force == "1";
            try { return Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) is int v && v == 0; }
            catch { return false; }
        }
    }

    private static SolidColorBrush Pinceau(byte r, byte v, byte b, byte a = 255) { var p = new SolidColorBrush(Color.FromArgb(a, r, v, b)); p.Freeze(); return p; }

    public static Brush Texte => Sombre ? Pinceau(242, 242, 242) : Pinceau(28, 28, 30);
    public static Brush Secondaire => Sombre ? Pinceau(160, 160, 164) : Pinceau(125, 125, 128);
    /// <summary>Le gris des précisions sous un titre (le « secondaryLabelColor » du Mac), plus foncé que celui des icônes.</summary>
    public static Brush Precision => Sombre ? Pinceau(190, 190, 194) : Pinceau(64, 64, 68);
    public static Brush Separateur => Sombre ? Pinceau(255, 255, 255, 40) : Pinceau(0, 0, 0, 34);
    /// <summary>Aucune couleur : un lien a la couleur du texte, et se reconnaît à son soulignement.</summary>
    public static Brush Lien => Texte;
    /// <summary>Gris foncé : le remplissage des icônes actives, qui restent grises.</summary>
    public static Brush Rempli => Sombre ? Pinceau(205, 205, 210) : Pinceau(80, 80, 85);
    public static Brush Accent => Pinceau(Couleurs.Accent.R, Couleurs.Accent.G, Couleurs.Accent.B);
    public static Brush Rouge => Sombre ? Pinceau(255, 105, 97) : Pinceau(196, 40, 28);
    public static Brush Vert => Sombre ? Pinceau(48, 209, 88) : Pinceau(22, 128, 52);
    /// <summary>Fond des fenêtres, comme windowBackgroundColor sur Mac.</summary>
    public static Color Fond => Sombre ? Color.FromRgb(50, 50, 52) : Color.FromRgb(246, 246, 247);
    public static Brush Survol => Sombre ? Pinceau(255, 255, 255, 26) : Pinceau(0, 0, 0, 18);
    /// <summary>Le fond d'une icône survolée : assez sombre pour qu'on voie qu'elle réagit.</summary>
    public static Brush SurvolFonce => Sombre ? Pinceau(255, 255, 255, 46) : Pinceau(0, 0, 0, 36);

    public static readonly FontFamily Systeme = new("Segoe UI Variable Text, Segoe UI");
    /// <summary>Le texte des articles et des arrêts, comme sur Mac.</summary>
    public static readonly FontFamily Serif = new("Times New Roman");
    public static readonly FontFamily Symboles = new("Segoe Fluent Icons, Segoe MDL2 Assets");

    public static class Couleurs
    {
        public static Color Accent
        {
            get
            {
                try { return SystemParameters.WindowGlassColor is { } c && c.A > 0 ? Color.FromRgb(c.R, c.G, c.B) : Color.FromRgb(0, 120, 212); }
                catch { return Color.FromRgb(0, 120, 212); }
            }
        }
    }
}

/// <summary>Petite fenêtre flottante qui ne prend jamais la main sur l'application en cours, et que la lecture de l'écran ne voit pas.</summary>
public class Flottante : Window
{
    public IntPtr Poignee { get; private set; }
    /// <summary>Pour les essais seulement : les fenêtres d'Oculuris apparaissent alors dans les captures.</summary>
    public static readonly bool Visible = Environment.GetEnvironmentVariable("OCULURIS_VISIBLE") == "1";

    public Flottante()
    {
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        SourceInitialized += (_, _) =>
        {
            Poignee = new WindowInteropHelper(this).Handle;
            int ex = Natif.GetWindowLong(Poignee, Natif.GWL_EXSTYLE);
            Natif.SetWindowLong(Poignee, Natif.GWL_EXSTYLE, ex | Natif.WS_EX_NOACTIVATE | Natif.WS_EX_TOOLWINDOW | Natif.WS_EX_TOPMOST);
            CaptureUtilisateur.Inscrire(Poignee);
            Preparer();
        };
    }

    /// <summary>Crée la fenêtre de Windows sans l'afficher.</summary>
    public void Creer() { if (Poignee == IntPtr.Zero) new WindowInteropHelper(this).EnsureHandle(); }

    protected virtual void Preparer() { }

    /// <summary>Place la fenêtre, en pixels du bureau.</summary>
    public void Placer(Rect px)
    {
        Creer();
        Natif.SetWindowPos(Poignee, Natif.HWND_TOPMOST, (int)Math.Round(px.X), (int)Math.Round(px.Y), (int)Math.Round(px.Width), (int)Math.Round(px.Height), Natif.SWP_NOACTIVATE);
    }

    /// <summary>Cadre actuel, en pixels du bureau.</summary>
    public Rect Cadre
    {
        get
        {
            if (Poignee == IntPtr.Zero || !Natif.GetWindowRect(Poignee, out var r)) return Rect.Empty;
            return new Rect(r.Left, r.Top, r.Width, r.Height);
        }
    }

    /// <summary>Échelle de l'écran où se trouve la fenêtre.</summary>
    public double Echelle => VisualTreeHelper.GetDpi(this).DpiScaleX;

    /// <summary>Affiche sans activer.</summary>
    public void Montrer()
    {
        Creer();
        if (!IsVisible) Show();
        Natif.SetWindowPos(Poignee, Natif.HWND_TOPMOST, 0, 0, 0, 0, Natif.SWP_NOMOVE | Natif.SWP_NOSIZE | Natif.SWP_NOACTIVATE | Natif.SWP_SHOWWINDOW);
    }

    private static IntPtr precedente;
    [DllImport("user32.dll")] private static extern bool AttachThreadInput(uint de, uint vers, bool lier);
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();

    /// <summary>Prend le clavier, pour un champ ou une sélection à copier. La fenêtre d'avant est retenue pour le lui rendre.</summary>
    public void PrendreClavier()
    {
        var avant = Natif.GetForegroundWindow();
        if (avant == Poignee) return;
        Natif.GetWindowThreadProcessId(avant, out var pid);
        if (pid != Environment.ProcessId) precedente = avant;
        int ex = Natif.GetWindowLong(Poignee, Natif.GWL_EXSTYLE);
        Natif.SetWindowLong(Poignee, Natif.GWL_EXSTYLE, ex & ~Natif.WS_EX_NOACTIVATE);
        // Windows ne laisse une application passer devant que si elle partage un instant la file d'entrée de celle qui l'est déjà.
        uint devant = Natif.GetWindowThreadProcessId(avant, out _), moi = GetCurrentThreadId();
        bool lie = devant != 0 && devant != moi && AttachThreadInput(moi, devant, true);
        try
        {
            Activate();
            Natif.SetForegroundWindow(Poignee);
        }
        finally { if (lie) AttachThreadInput(moi, devant, false); }
        Natif.SetWindowLong(Poignee, Natif.GWL_EXSTYLE, ex | Natif.WS_EX_NOACTIVATE);
    }

    /// <summary>Rend le clavier à la fenêtre où l'utilisateur écrivait.</summary>
    public static void RendreClavier()
    {
        if (precedente != IntPtr.Zero) Natif.SetForegroundWindow(precedente);
        precedente = IntPtr.Zero;
    }

    public bool AClavier => Poignee != IntPtr.Zero && Natif.GetForegroundWindow() == Poignee;
}

/// <summary>Écoute la souris de tout le bureau, sur un fil à part : un fil de l'interface occupé ralentirait sinon le pointeur partout.</summary>
public static class Souris
{
    /// <summary>Clic gauche ou droit, en pixels du bureau.</summary>
    public static event Action<Point>? Clic;
    /// <summary>Molette, au plus une fois tous les 120 ms : une souris rapide envoie des centaines de crans par seconde.</summary>
    public static event Action<Point>? Defilement;

    private static Dispatcher? ui;
    private static Thread? fil;
    private static Natif.HookProc? rappel;
    private static IntPtr crochet;
    private static Natif.HookProc? rappelClavier;
    private static IntPtr crochetClavier;
    private static long prochainDefilement;

    public static void Demarrer()
    {
        if (fil != null) return;
        ui = Dispatcher.CurrentDispatcher;
        fil = new Thread(() =>
        {
            rappel = Recevoir;
            crochet = Natif.SetWindowsHookEx(Natif.WH_MOUSE_LL, rappel, Natif.GetModuleHandle(null), 0);
            rappelClavier = Touche;
            crochetClavier = Natif.SetWindowsHookEx(Natif.WH_KEYBOARD_LL, rappelClavier, Natif.GetModuleHandle(null), 0);
            while (GetMessage(out var m, IntPtr.Zero, 0, 0) > 0) { TranslateMessage(ref m); DispatchMessage(ref m); }
            if (crochet != IntPtr.Zero) Natif.UnhookWindowsHookEx(crochet);
            if (crochetClavier != IntPtr.Zero) Natif.UnhookWindowsHookEx(crochetClavier);
        }) { IsBackground = true, Name = "Souris", Priority = ThreadPriority.AboveNormal };
        fil.Start();
    }

    /// <summary>Impr. écran, ou Windows + Maj + S : l'outil Capture d'écran va photographier l'écran. Les fenêtres d'Oculuris doivent
    /// y paraître dès maintenant, avant que Windows ne fige l'image : c'est fait ici, sur le fil du crochet, sans attendre l'interface.</summary>
    private static IntPtr Touche(int code, IntPtr w, IntPtr l)
    {
        if (code >= 0 && ((int)w == Natif.WM_KEYDOWN || (int)w == Natif.WM_SYSKEYDOWN))
        {
            int vk = Marshal.ReadInt32(l);
            bool windows = Natif.GetAsyncKeyState(0x5B) < 0 || Natif.GetAsyncKeyState(0x5C) < 0;
            if (vk == 0x2C || (vk == 0x53 && windows && Natif.GetAsyncKeyState(Natif.VK_SHIFT) < 0))
            {
                CaptureUtilisateur.Commencer();
                ui?.BeginInvoke(CaptureUtilisateur.Surveiller);
            }
        }
        return Natif.CallNextHookEx(crochetClavier, code, w, l);
    }

    private static IntPtr Recevoir(int code, IntPtr w, IntPtr l)
    {
        if (code >= 0)
        {
            int m = (int)w;
            if (m == Natif.WM_LBUTTONDOWN || m == Natif.WM_RBUTTONDOWN || m == Natif.WM_MBUTTONDOWN)
            {
                var p = Marshal.PtrToStructure<Natif.POINT>(l);
                ui?.BeginInvoke(() => Clic?.Invoke(new Point(p.X, p.Y)));
            }
            else if (m == Natif.WM_MOUSEWHEEL || m == Natif.WM_MOUSEHWHEEL)
            {
                long t = Environment.TickCount64;
                if (t >= prochainDefilement)
                {
                    prochainDefilement = t + 120;
                    var p = Marshal.PtrToStructure<Natif.POINT>(l);
                    ui?.BeginInvoke(() => Defilement?.Invoke(new Point(p.X, p.Y)));
                }
            }
        }
        return Natif.CallNextHookEx(crochet, code, w, l);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MSG { public IntPtr hwnd; public uint message; public IntPtr wParam, lParam; public uint time; public Natif.POINT pt; }
    [DllImport("user32.dll")] private static extern int GetMessage(out MSG m, IntPtr hwnd, uint min, uint max);
    [DllImport("user32.dll")] private static extern bool TranslateMessage(ref MSG m);
    [DllImport("user32.dll")] private static extern IntPtr DispatchMessage(ref MSG m);
}

/// <summary>Fond translucide des encarts : un verre dépoli (flou acrylique) ou clair, avec un voile réglable.</summary>
public static class Verre
{
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)] private struct Marges { public int Gauche, Droite, Haut, Bas; }
    [System.Runtime.InteropServices.DllImport("dwmapi.dll")] private static extern int DwmExtendFrameIntoClientArea(IntPtr h, ref Marges m);
    public const double Rayon = 14;

    public static bool Depoli
    {
        get => Preferences.Booleen("verreDepoli", true);
        set => Preferences.Ecrire("verreDepoli", value);
    }

    /// <summary>0 : opaque. 1 : le plus translucide. Retenu séparément pour chaque verre.</summary>
    public static double Translucidite
    {
        get => Math.Min(1, Math.Max(0, Preferences.Nombre(Cle, Depoli ? 0.9 : 0.5)));
        set => Preferences.Ecrire(Cle, value);
    }
    private static string Cle => Depoli ? "transluciditeDepoli" : "transluciditeClair";

    /// <summary>Densité du voile. Le verre dépoli est lisible seul ; le clair en garde toujours un peu.</summary>
    public static double Voile => 1 - (Depoli ? 1 : 0.88) * Translucidite;

    /// <summary>Mode sombre. Le flou, les coins arrondis et le filet sont dessinés par la fenêtre (voir FenetreVerre).</summary>
    public static void Appliquer(IntPtr hwnd)
    {
        int sombre = Theme.Sombre ? 1 : 0;
        Natif.DwmSetWindowAttribute(hwnd, Natif.DWMWA_USE_IMMERSIVE_DARK_MODE, ref sombre, sizeof(int));
        // Ni coins arrondis ni bord de Windows : ses coins arrondis viennent avec une ombre.
        int coins = 1 /* DWMWCP_DONOTROUND */;
        Natif.DwmSetWindowAttribute(hwnd, Natif.DWMWA_WINDOW_CORNER_PREFERENCE, ref coins, sizeof(int));
        int bord = unchecked((int)0xFFFFFFFE) /* DWMWA_COLOR_NONE */;
        Natif.DwmSetWindowAttribute(hwnd, Natif.DWMWA_BORDER_COLOR, ref bord, sizeof(int));
        // Le thème Windows 11 de WPF étend le cadre de Windows dans la fenêtre : c'est ce qui lui vaut l'ombre. L'extension est remise à zéro.
        var marges = new Marges();
        DwmExtendFrameIntoClientArea(hwnd, ref marges);
    }
}

/// <summary>Les fenêtres d'Oculuris sont cachées à la lecture de l'écran, donc aussi aux captures d'écran de l'utilisateur. Quand il en prend une,
/// elles redeviennent visibles le temps de l'outil de capture ; la lecture de l'écran attend, et cliquer dans l'outil ne ferme pas les encarts.</summary>
public static class CaptureUtilisateur
{
    private static readonly object verrou = new();
    private static readonly List<IntPtr> fenetres = new();
    private static volatile bool enCours;
    private static DateTime debut, outilVu, outilParti;
    private static System.Windows.Threading.DispatcherTimer? minuterie;

    public static bool EnCours => enCours;

    public static void Inscrire(IntPtr h)
    {
        lock (verrou)
        {
            if (fenetres.Contains(h)) return;
            if (fenetres.Count > 64) fenetres.RemoveAll(x => !Natif.IsWindow(x));
            fenetres.Add(h);
        }
        if (!Flottante.Visible && !enCours) Natif.HorsCapture(h);
    }

    private static Natif.WinEventProc? rappelApparition;

    /// <summary>Menus, listes déroulantes et bulles d'aide d'Oculuris sont des fenêtres à part : cachées elles aussi à la lecture de l'écran,
    /// pour que les articles qu'elles nomment ne soient pas pris pour du texte à l'écran. À appeler une fois, sur le fil de l'interface.</summary>
    public static void SurveillerSurgissantes()
    {
        if (rappelApparition != null) return;
        rappelApparition = (_, _, h, objet, enfant, _, _) =>
        {
            if (objet != 0 || enfant != 0 || h == IntPtr.Zero || Natif.GetAncestor(h, 2) != h) return;
            int style = Natif.GetWindowLong(h, -16);
            const int WS_POPUP = unchecked((int)0x80000000), WS_CAPTION = 0xC00000;
            if ((style & WS_POPUP) == 0 || (style & WS_CAPTION) == WS_CAPTION) return;
            Inscrire(h);
        };
        Natif.SetWinEventHook(0x8002, 0x8002, IntPtr.Zero, rappelApparition, (uint)Environment.ProcessId, 0, Natif.WINEVENT_OUTOFCONTEXT);
    }

    private static Natif.WinEventProc? rappelPremierPlan;

    /// <summary>L'application Capture d'écran, ouverte puis lancée par son bouton « Nouveau » : aucune touche ne l'annonce. Dès qu'elle passe
    /// au premier plan, les encarts redeviennent visibles des captures, et le restent tant qu'elle ou son voile de sélection est devant.
    /// À appeler une fois, sur le fil de l'interface.</summary>
    public static void SurveillerOutil()
    {
        if (rappelPremierPlan != null) return;
        rappelPremierPlan = (_, _, _, _, _, _, _) =>
        {
            if (enCours || !OutilAuPremierPlan()) return;
            Commencer();
            Surveiller();
        };
        Natif.SetWinEventHook(0x0003 /* EVENT_SYSTEM_FOREGROUND */, 0x0003, IntPtr.Zero, rappelPremierPlan, 0, 0, Natif.WINEVENT_OUTOFCONTEXT);
    }

    /// <summary>Sur le fil du crochet : rend les fenêtres visibles des captures.</summary>
    public static void Commencer()
    {
        lock (verrou)
        {
            debut = DateTime.UtcNow;
            outilVu = outilParti = DateTime.MinValue;
            if (enCours) return;
            enCours = true;
            fenetres.RemoveAll(h => !Natif.IsWindow(h));
            // Seulement les fenêtres affichées : l'outil Capture d'écran montre aussi les fenêtres masquées qu'on lui rend visibles.
            foreach (var h in fenetres.Where(Natif.IsWindowVisible)) Natif.SetWindowDisplayAffinity(h, 0);
        }
    }

    /// <summary>Attend que l'outil de capture se ferme (ou ne s'ouvre pas), puis cache à nouveau les fenêtres.</summary>
    public static void Surveiller()
    {
        if (minuterie != null) return;
        minuterie = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        minuterie.Tick += (_, _) =>
        {
            var maintenant = DateTime.UtcNow;
            bool outil = OutilAuPremierPlan();
            if (outil) { outilVu = maintenant; outilParti = DateTime.MinValue; }
            else if (outilVu != DateTime.MinValue && outilParti == DateTime.MinValue) outilParti = maintenant;
            bool fini = outilVu == DateTime.MinValue ? (maintenant - debut).TotalSeconds > 3
                : outilParti != DateTime.MinValue && (maintenant - outilParti).TotalSeconds > 0.6;
            if (!fini && (maintenant - debut).TotalMinutes < 2) return;
            minuterie!.Stop();
            minuterie = null;
            lock (verrou)
            {
                enCours = false;
                fenetres.RemoveAll(h => !Natif.IsWindow(h));
                if (!Flottante.Visible) foreach (var h in fenetres) Natif.HorsCapture(h);
            }
        };
        minuterie.Start();
    }

    private static readonly string[] outils = { "ScreenClippingHost", "SnippingTool", "ScreenSketch" };

    private static bool OutilAuPremierPlan()
    {
        var h = Natif.GetForegroundWindow();
        if (h == IntPtr.Zero) return false;
        Natif.GetWindowThreadProcessId(h, out var pid);
        try
        {
            using var p = System.Diagnostics.Process.GetProcessById((int)pid);
            return outils.Any(o => p.ProcessName.Equals(o, StringComparison.OrdinalIgnoreCase));
        }
        catch { return false; }
    }
}
