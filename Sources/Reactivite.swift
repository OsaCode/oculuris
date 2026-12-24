import AppKit

/// Fait disparaître les loupes dès que macOS annonce un défilement ou un changement d'application ou de bureau,
/// sans attendre la prochaine comparaison de l'écran. Entièrement facultatif : tout passe par `actif`.
@MainActor
final class Reactivite {
    private let guetteur: Guetteur
    private var moniteur: Any?
    /// En cours tant que dure le défilement.
    private var suivi: Task<Void, Never>?
    private var observateurs: [NSObjectProtocol] = []

    static var actif: Bool {
        get { UserDefaults.standard.object(forKey: "masquageImmediat") as? Bool ?? true }
        set { UserDefaults.standard.set(newValue, forKey: "masquageImmediat") }
    }

    init(guetteur: Guetteur) { self.guetteur = guetteur }

    /// À rappeler après un changement de réglage.
    func appliquer() {
        arreter()
        guard Self.actif else { return }
        ecouter()
        let centre = NSWorkspace.shared.notificationCenter
        observateurs = [
            centre.addObserver(forName: NSWorkspace.activeSpaceDidChangeNotification, object: nil, queue: .main) { [weak self] _ in
                MainActor.assumeIsolated { self?.guetteur.masquer(nil) }
            },
            // Deux applications peuvent être côte à côte : on revérifie tout de suite au lieu de tout cacher, pour éviter un clignotement.
            centre.addObserver(forName: NSWorkspace.didActivateApplicationNotification, object: nil, queue: .main) { [weak self] _ in
                MainActor.assumeIsolated { self?.guetteur.verifierVite() }
            },
        ]
    }

    private func ecouter() {
        guard moniteur == nil else { return }
        moniteur = NSEvent.addGlobalMonitorForEvents(matching: .scrollWheel) { [weak self] e in
            guard e.scrollingDeltaX != 0 || e.scrollingDeltaY != 0 else { return }
            MainActor.assumeIsolated { self?.defilement() }
        }
    }

    private func cesserDEcouter() {
        if let m = moniteur { NSEvent.removeMonitor(m) }
        moniteur = nil
    }

    private func arreter() {
        suivi?.cancel()
        suivi = nil
        cesserDEcouter()
        for o in observateurs { NSWorkspace.shared.notificationCenter.removeObserver(o) }
        observateurs = []
    }

    /// Une souris rapide envoie des centaines de crans par seconde, et chacun réveillerait Oculuris, ce qui coûte de l'énergie.
    /// Seul le premier est écouté ; ensuite, on demande de temps en temps à macOS de quand date le dernier.
    private func defilement() {
        guard suivi == nil else { return }
        // La fenêtre sous la souris n'est cherchée qu'au début du geste.
        guetteur.masquer(fenetreSousLaSouris())
        suivi = Task { [weak self] in
            self?.cesserDEcouter()
            repeat {
                self?.guetteur.prolongerMasquage()
                try? await Task.sleep(nanoseconds: 120_000_000)
            } while !Task.isCancelled && Guetteur.depuis([.scrollWheel]) < 0.2
            guard !Task.isCancelled, let self else { return }
            self.suivi = nil
            self.ecouter()
        }
    }

    /// Cadre de la fenêtre qui défile, en coordonnées AppKit. Les loupes des autres fenêtres restent en place.
    private func fenetreSousLaSouris() -> NSRect? {
        let souris = NSEvent.mouseLocation
        guard let haut = NSScreen.screens.first?.frame.maxY,
              let liste = CGWindowListCopyWindowInfo([.optionOnScreenOnly, .excludeDesktopElements], kCGNullWindowID) as? [[String: Any]] else { return nil }
        let moi = Int(ProcessInfo.processInfo.processIdentifier)
        for f in liste {
            guard f[kCGWindowLayer as String] as? Int == 0, f[kCGWindowOwnerPID as String] as? Int != moi,
                  let b = f[kCGWindowBounds as String] as? [String: Any], let x = b["X"] as? Double, let y = b["Y"] as? Double,
                  let l = b["Width"] as? Double, let h = b["Height"] as? Double else { continue }
            // Les fenêtres sont mesurées depuis le haut de l'écran principal, AppKit compte depuis le bas.
            let cadre = NSRect(x: x, y: Double(haut) - y - h, width: l, height: h)
            if cadre.contains(souris) { return cadre }
        }
        return nil
    }
}
