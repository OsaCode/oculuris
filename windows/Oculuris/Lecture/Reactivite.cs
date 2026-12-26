using System;
using System.Runtime.InteropServices;
using System.Windows;

namespace Oculuris;

/// <summary>Fait disparaître les loupes dès qu'une fenêtre défile ou qu'une autre application passe au premier plan,
/// sans attendre la prochaine comparaison de l'écran. Entièrement facultatif : tout passe par <see cref="Active"/>.</summary>
public sealed class Reactivite
{
    private readonly Guetteur guetteur;
    private IntPtr crochetPremierPlan;
    // Gardé en vie tant que le crochet existe : Windows l'appelle directement.
    private Natif.WinEventProc? premierPlan;
    private bool abonne;

    public static bool Active
    {
        get => Preferences.Booleen("masquageImmediat", true);
        set => Preferences.Ecrire("masquageImmediat", value);
    }

    public Reactivite(Guetteur g) { guetteur = g; }

    /// <summary>À rappeler après un changement de réglage.</summary>
    public void Appliquer()
    {
        Arreter();
        if (!Active) return;
        // La molette est écoutée sur un fil à part, qui ne retient jamais le pointeur.
        Souris.Demarrer();
        Souris.Defilement += Defilement;
        abonne = true;
        premierPlan = (_, _, _, _, _, _, _) => guetteur.VerifierVite();
        crochetPremierPlan = Natif.SetWinEventHook(Natif.EVENT_SYSTEM_FOREGROUND, Natif.EVENT_SYSTEM_FOREGROUND, IntPtr.Zero, premierPlan, 0, 0, Natif.WINEVENT_OUTOFCONTEXT);
    }

    public void Arreter()
    {
        if (abonne) Souris.Defilement -= Defilement;
        abonne = false;
        if (crochetPremierPlan != IntPtr.Zero) Natif.UnhookWinEvent(crochetPremierPlan);
        crochetPremierPlan = IntPtr.Zero;
    }

    private void Defilement(Point p)
    {
        // La fenêtre sous la souris n'est cherchée qu'au début du geste.
        if (guetteur.MasquageEnCours) guetteur.ProlongerMasquage();
        else guetteur.Masquer(FenetreSous(new Natif.POINT { X = (int)p.X, Y = (int)p.Y }));
    }

    /// <summary>Cadre de la fenêtre qui défile, en pixels du bureau. Les loupes des autres fenêtres restent en place.</summary>
    private static Rect? FenetreSous(Natif.POINT p)
    {
        var h = Natif.WindowFromPoint(p);
        if (h == IntPtr.Zero) return null;
        h = Natif.GetAncestor(h, 2);
        Natif.GetWindowThreadProcessId(h, out var pid);
        if (pid == Environment.ProcessId) return null;
        if (Natif.DwmGetWindowAttribute(h, Natif.DWMWA_EXTENDED_FRAME_BOUNDS, out var r, Marshal.SizeOf<Natif.RECT>()) != 0 && !Natif.GetWindowRect(h, out r)) return null;
        return new Rect(r.Left, r.Top, r.Width, r.Height);
    }
}
