import AppKit

@MainActor
final class Application: NSObject, NSApplicationDelegate, NSMenuDelegate {
    static let unique = Application()

    private var icone: NSStatusItem!
    private let etat = NSMenuItem(title: "", action: nil, keyEquivalent: "")
    private let pause = NSMenuItem(title: "", action: #selector(Application.basculerPause), keyEquivalent: "")
    private let autoriser = NSMenuItem(title: "Autoriser la lecture de l'écran…", action: #selector(Application.demanderAutorisation), keyEquivalent: "")
    private let bibliotheque = Bibliotheque()
    private let loupes = Loupes()
    private let gardien = GardienBase()
    private let miseAJour = MiseAJour()
    private let nouveaute = NSMenuItem(title: "", action: #selector(Application.installerNouveaute), keyEquivalent: "")
    private var detecteur: Detecteur!
    private var guetteur: Guetteur!
    private var encart: Encart!
    private var reactivite: Reactivite!
    private var reglages: Reglages!
    private var temoin: Flottante!
    private var nombre = 0
    private var souci: String?
    private var endormi = false

    private var enPause: Bool {
        get { UserDefaults.standard.bool(forKey: "enPause") }
        set { UserDefaults.standard.set(newValue, forKey: "enPause") }
    }

    func applicationDidFinishLaunching(_ notification: Notification) {
        reprendreAncienneVersion()
        guard let chemin = Bundle.main.url(forResource: "detecteur", withExtension: "js"),
              let script = try? String(contentsOf: chemin, encoding: .utf8), let d = Detecteur(script: script) else {
            let a = NSAlert()
            a.messageText = "L'installation d'Oculuris est incomplète"
            a.informativeText = "Le fichier detecteur.js manque. Relance l'installation."
            a.runModal()
            NSApp.terminate(nil)
            return
        }
        detecteur = d
        _ = d.configurer(Abreviation.toutes)
        BaseLegi.codes = Dictionary(d.codes.map { (BaseLegi.cle($0.nom), $0.id) }, uniquingKeysWith: { a, _ in a })
        gardien.surveiller()
        miseAJour.surveiller()
        encart = Encart(bibliotheque: bibliotheque, codes: d.codes)
        encart.completer = { d.completer($0, source: $1) }
        reglages = Reglages(codes: d.codes, bibliotheque: bibliotheque, gardien: gardien, miseAJour: miseAJour)
        guetteur = Guetteur(detecteur: d)
        guetteur.codeParDefaut = Reglages.codeParDefaut
        reactivite = Reactivite(guetteur: guetteur)
        reactivite.appliquer()
        reglages.quandReactiviteChange = { [weak self] in self?.reactivite.appliquer() }
        guetteur.quandChange = { [weak self] t in
            self?.nombre = t.count
            self?.souci = nil
            self?.loupes.afficher(t)
        }
        guetteur.quandErreur = { [weak self] e in
            self?.souci = e.localizedDescription
            self?.loupes.afficher([])
        }
        loupes.quandClic = { [weak self] t, cadre in
            guard let self else { return }
            self.encart.montrer(t.reference, pres: cadre) { await self.guetteur.verifier(t) }
        }
        reglages.quandStyleChange = { [weak self] in self?.loupes.changerStyle() }
        loupes.quandAppuiLong = { [weak self] t, cadre in
            guard let self else { return false }
            let r = await self.guetteur.verifier(t)
            if let c = try? await self.bibliotheque.chercher(r), c.trouve, c.aVerifier != true {
                deposer(c)
                return true
            }
            // Introuvable, plusieurs arrêts possibles ou simple déduction : mieux vaut montrer que copier à l'aveugle.
            self.encart.montrer(r, pres: cadre)
            return false
        }
        reglages.quandTransluciditeChange = { [weak self] in self?.encart.changerTranslucidite() }
        // À droite des réglages, pour voir l'effet du curseur en direct.
        reglages.quandExemple = { [weak self] cadre in
            guard let self, let r = self.detecteur.detecter("article 1240 du code civil", codeParDefaut: "civ").first else { return }
            self.encart.montrer(r, pres: NSRect(x: cadre.maxX + 12, y: cadre.maxY, width: 1, height: 1))
        }
        reglages.quandAbreviationsChange = { [weak self] l in
            let verdicts = d.configurer(l)
            self?.guetteur.relire()
            return verdicts
        }
        reglages.quandCodeChange = { [weak self] c in
            self?.guetteur.codeParDefaut = c
            self?.guetteur.relire()
        }

        // Une fenêtre invisible toujours présente, pour que la capture d'écran sache exclure les loupes.
        temoin = Flottante(NSRect(x: 0, y: 0, width: 1, height: 1))
        temoin.alphaValue = 0.01
        temoin.ignoresMouseEvents = true
        temoin.orderFrontRegardless()

        creerMenus()
        Task { await bibliotheque.purger() }
        let centre = NSWorkspace.shared.notificationCenter
        for (nom, dort) in [(NSWorkspace.screensDidSleepNotification, true), (NSWorkspace.sessionDidResignActiveNotification, true),
                            (NSWorkspace.screensDidWakeNotification, false), (NSWorkspace.sessionDidBecomeActiveNotification, false)] {
            _ = centre.addObserver(forName: nom, object: nil, queue: .main) { [weak self] _ in
                Task { @MainActor in
                    self?.endormi = dort
                    self?.actualiser()
                }
            }
        }
        if !CGPreflightScreenCaptureAccess() { CGRequestScreenCaptureAccess() }
        actualiser()
    }

    private func creerMenus() {
        icone = NSStatusBar.system.statusItem(withLength: NSStatusItem.squareLength)
        let image = NSImage(systemSymbolName: "text.magnifyingglass", accessibilityDescription: "Oculuris")
        image?.isTemplate = true
        icone.button?.image = image

        let menu = NSMenu()
        menu.delegate = self
        menu.autoenablesItems = false
        etat.isEnabled = false
        let chercher = NSMenuItem(title: "Chercher une référence…", action: #selector(chercherReference), keyEquivalent: "f")
        let ouvrirReglages = NSMenuItem(title: "Réglages…", action: #selector(montrerReglages), keyEquivalent: ",")
        let redemarrer = NSMenuItem(title: "Redémarrer Oculuris", action: #selector(redemarrerApplication), keyEquivalent: "")
        for i in [nouveaute, pause, autoriser, chercher, ouvrirReglages, redemarrer] { i.target = self }
        let quitter = NSMenuItem(title: "Quitter Oculuris", action: #selector(NSApplication.terminate(_:)), keyEquivalent: "q")
        for i in [etat, autoriser, pause, nouveaute, .separator(), chercher, ouvrirReglages, .separator(), redemarrer, quitter] { menu.addItem(i) }
        icone.menu = menu

        // Sans ce menu, Copier et Coller ne marcheraient pas dans les champs des réglages.
        let principal = NSMenu()
        let edition = NSMenuItem()
        let sousMenu = NSMenu(title: "Édition")
        sousMenu.addItem(withTitle: "Couper", action: #selector(NSText.cut(_:)), keyEquivalent: "x")
        sousMenu.addItem(withTitle: "Copier", action: #selector(NSText.copy(_:)), keyEquivalent: "c")
        sousMenu.addItem(withTitle: "Coller", action: #selector(NSText.paste(_:)), keyEquivalent: "v")
        sousMenu.addItem(withTitle: "Tout sélectionner", action: #selector(NSText.selectAll(_:)), keyEquivalent: "a")
        sousMenu.addItem(withTitle: "Fermer", action: #selector(NSWindow.performClose(_:)), keyEquivalent: "w")
        edition.submenu = sousMenu
        principal.addItem(edition)
        NSApp.mainMenu = principal
    }

    private func actualiser() {
        let marche = !enPause && !endormi && CGPreflightScreenCaptureAccess()
        if marche { guetteur.demarrer() } else {
            guetteur.arreter()
            encart.cacher()
        }
        icone.button?.appearsDisabled = !marche
    }

    func menuWillOpen(_ menu: NSMenu) {
        let permis = CGPreflightScreenCaptureAccess()
        if permis && !guetteur.actif && !enPause { actualiser() }
        autoriser.isHidden = permis
        nouveaute.isHidden = miseAJour.disponible == nil
        nouveaute.isEnabled = !miseAJour.occupe
        nouveaute.title = miseAJour.occupe ? "Mise à jour en cours…" : "Mettre à jour vers la version \(miseAJour.disponible?.version ?? "")…"
        pause.isHidden = !permis
        pause.title = enPause ? "Reprendre" : "Mettre en pause"
        if !permis { etat.title = "Autorisation manquante" }
        else if enPause { etat.title = "En pause" }
        else if let s = souci { etat.title = "Lecture impossible : \(s)" }
        else { etat.title = nombre == 0 ? "Aucune référence à l'écran" : nombre == 1 ? "1 référence à l'écran" : "\(nombre) références à l'écran" }
    }

    @objc private func basculerPause() {
        enPause.toggle()
        actualiser()
    }

    @objc private func demanderAutorisation() {
        CGRequestScreenCaptureAccess()
        Reglages.ouvrirAutorisationEcran()
    }

    @objc private func installerNouveaute() { miseAJour.proposer() }
    @objc private func redemarrerApplication() { redemarrer() }

    @objc private func montrerReglages() { reglages.montrer() }

    /// Saisie à la main, pour ce que la lecture de l'écran aurait manqué.
    @objc private func chercherReference() {
        let a = NSAlert()
        a.messageText = "Chercher une référence"
        a.informativeText = "Par exemple : 1240 cciv, L. 225-38 ccom, art. 37 loi n° 91-647"
        let champ = NSTextField(frame: NSRect(x: 0, y: 0, width: 280, height: 24))
        if let copie = NSPasteboard.general.string(forType: .string), copie.count < 80,
           !detecteur.detecter(copie, codeParDefaut: "").isEmpty { champ.stringValue = copie }
        a.accessoryView = champ
        a.addButton(withTitle: "Chercher")
        a.addButton(withTitle: "Annuler")
        a.window.initialFirstResponder = champ
        NSApp.activate(ignoringOtherApps: true)
        guard a.runModal() == .alertFirstButtonReturn else { return }
        let saisie = champ.stringValue
        let code = Reglages.codeParDefaut
        func lire(_ s: String) -> Reference? { detecteur.detecter(s, codeParDefaut: code).first { !$0.estArticle || $0.code != nil } }
        // « 2276 » seul : l'encart demandera d'où vient l'article.
        guard let r = lire(saisie) ?? lire("art. " + saisie) ?? detecteur.detecter("art. " + saisie, codeParDefaut: "").first else {
            let b = NSAlert()
            b.messageText = "Référence non reconnue"
            b.informativeText = "Essaie avec le numéro suivi du code ou de la loi, par exemple 1240 cciv."
            b.runModal()
            return
        }
        let souris = NSEvent.mouseLocation
        encart.montrer(r, pres: NSRect(x: souris.x, y: souris.y, width: 1, height: 1))
    }
}

// NSApplication ne garde pas son délégué : la propriété statique le maintient en vie.
/// Quitte, puis rouvre l'application dès que celle-ci est vraiment fermée.
@MainActor
func redemarrer() {
    let p = Process()
    p.executableURL = URL(fileURLWithPath: "/bin/sh")
    p.arguments = ["-c", "i=0; while kill -0 \"$1\" 2>/dev/null && [ $i -lt 50 ]; do sleep 0.2; i=$((i+1)); done; exec /usr/bin/open \"$0\"",
                   Bundle.main.bundlePath, String(ProcessInfo.processInfo.processIdentifier)]
    do {
        try p.run()
        NSApp.terminate(nil)
    } catch {
        let a = NSAlert()
        a.messageText = "Redémarrage impossible"
        a.informativeText = error.localizedDescription
        a.runModal()
    }
}

MainActor.assumeIsolated {
    let application = NSApplication.shared
    application.delegate = Application.unique
    application.setActivationPolicy(.accessory)
    application.run()
}
