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
    private var encart: Encarts!
    private let textesOfficiels = NSMenuItem(title: "", action: #selector(Application.telechargerTextes), keyEquivalent: "")
    private let fermerEncarts = NSMenuItem(title: "", action: #selector(Application.fermerEpingles), keyEquivalent: "")
    private var recherche: Recherche!
    private let options = NSMenu()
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
        if horsApplications(Bundle.main.bundlePath) {
            let a = NSAlert()
            a.messageText = "Glisse d'abord Oculuris dans Applications"
            a.informativeText = "Oculuris est ouverte depuis le fichier téléchargé. Dans la fenêtre du .dmg, fais glisser son icône sur le dossier Applications, puis ouvre-la depuis ce dossier. Sinon, elle ne pourra pas se mettre à jour."
            a.addButton(withTitle: "Quitter")
            a.addButton(withTitle: "Continuer quand même")
            NSApp.activate(ignoringOtherApps: true)
            if a.runModal() == .alertFirstButtonReturn { return NSApp.terminate(nil) }
        }
        reprendreAncienneVersion()
        passerALaQuestion()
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
        BaseLegi.noms = Dictionary(d.codes.map { ($0.id, $0.nom) }, uniquingKeysWith: { a, _ in a })
        gardien.surveiller()
        miseAJour.surveiller()
        encart = Encarts(bibliotheque: bibliotheque, codes: d.codes)
        encart.completer = { d.completer($0, source: $1) }
        encart.citer = { t, r in t.utf16.count > 200_000 ? [] : Renvois.resoudre(d.detecter(t, codeParDefaut: ""), dans: t, depuis: r) }
        encart.relire = { s in
            func lire(_ s: String) -> Reference? { d.detecter(s, codeParDefaut: "").first { !$0.estArticle || $0.code != nil } }
            return lire(s) ?? lire("art. " + s)
        }
        encart.quandEchappe = { [weak self] in self?.recherche.fermer() }
        recherche = Recherche()
        recherche.chercher = { [weak self] s, barre in self?.ouvrirSaisie(s, barre) ?? false }
        // Une référence qu'on vient de copier est proposée ; il suffit d'appuyer sur Entrée.
        recherche.proposition = {
            guard let copie = NSPasteboard.general.string(forType: .string), copie.count < 80, !d.detecter(copie, codeParDefaut: "").isEmpty else { return "" }
            return copie.trimmingCharacters(in: .whitespacesAndNewlines)
        }
        recherche.quandFerme = { [weak self] in
            self?.icone.button?.highlight(false)
            self?.encart.cacher()
        }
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
            self.recherche.fermer()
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
        reglages.quandLimitesChangent = { [weak self] in self?.encart.changerLimites() }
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
        _ = NotificationCenter.default.addObserver(forName: NSApplication.didChangeScreenParametersNotification, object: nil, queue: .main) { [weak self] _ in
            MainActor.assumeIsolated { self?.guetteur.ecransChanges() }
        }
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
        // Une minuterie, et non une tâche : la lecture de l'écran continue pendant que le message attend sa réponse.
        _ = Timer.scheduledTimer(withTimeInterval: 2, repeats: false) { [weak self] _ in MainActor.assumeIsolated {
            self?.proposerPlans()
            self?.attendreProposition()
        } }
    }

    /// Première ouverture : les textes officiels sont proposés d'office, une seule fois. Après l'autorisation de lire l'écran, car macOS
    /// fait alors redémarrer l'application, et deux questions à la fois embrouilleraient.
    private func attendreProposition() {
        guard !UserDefaults.standard.bool(forKey: "sourcesProposees"), gardien.presentes.isEmpty, !gardien.enCours else { return }
        if CGPreflightScreenCaptureAccess() { return proposerSources() }
        _ = Timer.scheduledTimer(withTimeInterval: 5, repeats: false) { [weak self] _ in MainActor.assumeIsolated { self?.attendreProposition() } }
    }

    private func proposerSources() {
        for k in ["sourcesProposees", "europePropose"] { UserDefaults.standard.set(true, forKey: k) }
        let a = NSAlert()
        a.messageText = "Télécharger les textes officiels ?"
        a.informativeText = "Oculuris peut garder les codes, les lois, les arrêts publiés et les arrêts européens sur ce Mac. Les textes s'ouvrent alors aussitôt, même sans internet, et restent à jour tout seuls.\n\n"
            + "Le téléchargement pèse environ 2,9 Go et se fait en arrière-plan : tu peux utiliser Oculuris pendant ce temps."
        a.addButton(withTitle: "Télécharger (recommandé)")
        a.addButton(withTitle: "Choisir les textes…")
        a.addButton(withTitle: "Plus tard")
        NSApp.activate(ignoringOtherApps: true)
        let reponse = a.runModal()
        if reponse == .alertThirdButtonReturn { return }
        if reponse == .alertFirstButtonReturn { gardien.lancer(complete: true) }
        reglages.montrerTextes()
    }

    @objc private func telechargerTextes() { if gardien.enCours { reglages.montrerTextes() } else { proposerSources() } }

    /// Nouveautés qui demandent un téléchargement : base installée avant elles, ou source ajoutée depuis. Proposé une seule fois par nouveauté ; les réglages le rappellent ensuite.
    private func proposerPlans() {
        let d = UserDefaults.standard, base = BaseLegi.habituelle, manques = base.manques
        guard !gardien.enCours, !gardien.presentes.isEmpty else { return }
        let europe = !BaseEurope.cjue.installee && !BaseEurope.edh.installee && !d.bool(forKey: "europePropose")
        let cles = manques.isEmpty ? [] : (base.sansPlans ? ["plansProposes"] : []) + base.codesAbsents.map { "codePropose." + $0 }
        let codes = cles.contains { !d.bool(forKey: $0) }
        guard codes || europe else { return }
        (cles + ["europePropose"]).forEach { d.set(true, forKey: $0) }
        let arrets: [(texte: String, detail: [String])] = [
            ("consulter les arrêts de la CJUE", ["Cour de justice (CJCE, puis CJUE) et Tribunal de l'Union, depuis 1954 : environ 26 000 arrêts.", "Les textes en français sont gardés sur ce Mac et s'ouvrent sans internet. Environ 1,2 Go à télécharger, 340 Mo sur le disque."]),
            ("consulter les arrêts de la CourEDH", ["Cour européenne des droits de l'homme, depuis 1960 : environ 29 500 arrêts, dont 11 900 avec un texte français.", "Ces textes sont gardés sur ce Mac et s'ouvrent sans internet. Environ 220 Mo à télécharger, 170 Mo sur le disque."]),
        ]
        let a = NSAlert()
        a.messageText = codes ? "Retélécharger les codes et les lois ?" : "Ajouter les arrêts européens ?"
        a.informativeText = (codes ? "Ta base date d'avant cette version. Le téléchargement pèse \(europe ? "environ 2,6 Go" : "1,2 Go"). " : "Le téléchargement pèse environ 1,4 Go et dure à peu près une heure. ") + "Oculuris reste utilisable pendant ce temps\(codes ? ", avec la base actuelle" : ""). "
            + "Tu pourras aussi le faire plus tard dans les réglages, onglet Textes et sources.\n\nCela permettra de :"
        let pile = NSStackView(views: lignesInfo((codes ? manques : []) + (europe ? arrets : [])))
        pile.orientation = .vertical
        pile.alignment = .leading
        pile.spacing = 6
        pile.setFrameSize(pile.fittingSize)
        a.accessoryView = pile
        a.addButton(withTitle: "Télécharger")
        a.addButton(withTitle: "Plus tard")
        NSApp.activate(ignoringOtherApps: true)
        guard a.runModal() == .alertFirstButtonReturn else { return }
        if codes { gardien.completerCodes() }
        if europe { gardien.ajouter([.cjue, .cjueTextes, .edh, .edhTextes]) }
        reglages.montrerTextes()
    }

    private func creerMenus() {
        icone = NSStatusBar.system.statusItem(withLength: NSStatusItem.squareLength)
        let image = Bundle.main.url(forResource: "barre", withExtension: "pdf").flatMap { NSImage(contentsOf: $0) }
            ?? NSImage(systemSymbolName: "text.magnifyingglass", accessibilityDescription: nil)
        image?.size = NSSize(width: 18, height: 18)
        image?.accessibilityDescription = "Oculuris"
        // Modèle : macOS le dessine en noir ou en blanc selon la barre des menus.
        image?.isTemplate = true
        icone.button?.image = image

        icone.button?.toolTip = "Clic : chercher une référence\nClic droit : options"
        icone.button?.target = self
        icone.button?.action = #selector(cliquerIcone)
        icone.button?.sendAction(on: [.leftMouseUp, .rightMouseUp])

        options.delegate = self
        options.autoenablesItems = false
        etat.isEnabled = false
        let ouvrirReglages = NSMenuItem(title: "Réglages…", action: #selector(montrerReglages), keyEquivalent: ",")
        let redemarrer = NSMenuItem(title: "Redémarrer Oculuris", action: #selector(redemarrerApplication), keyEquivalent: "")
        for i in [nouveaute, pause, autoriser, textesOfficiels, fermerEncarts, ouvrirReglages, redemarrer] { i.target = self }
        let quitter = NSMenuItem(title: "Quitter Oculuris", action: #selector(NSApplication.terminate(_:)), keyEquivalent: "q")
        for i in [etat, autoriser, textesOfficiels, pause, fermerEncarts, nouveaute, .separator(), ouvrirReglages, .separator(), redemarrer, quitter] { options.addItem(i) }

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
        // Reste là tant que rien n'est téléchargé, pour qui a répondu « Plus tard ».
        textesOfficiels.isHidden = !gardien.enCours && !gardien.presentes.isEmpty
        textesOfficiels.title = gardien.enCours ? "Voir le téléchargement des textes…" : "Télécharger les textes officiels…"
        fermerEncarts.isHidden = encart.nombreEpingles == 0
        fermerEncarts.title = encart.nombreEpingles == 1 ? "Fermer l'encart épinglé" : "Fermer les \(encart.nombreEpingles) encarts épinglés"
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

    @objc private func fermerEpingles() { encart.fermerEpingles() }

    @objc private func montrerReglages() { reglages.montrer() }

    /// Saisie à la main, pour ce que la lecture de l'écran aurait manqué. L'encart s'ouvre juste sous la barre.
    private func ouvrirSaisie(_ saisie: String, _ barre: NSRect) -> Bool {
        let code = Reglages.codeParDefaut
        func lire(_ s: String) -> Reference? { detecteur.detecter(s, codeParDefaut: code).first { !$0.estArticle || $0.code != nil } }
        // « 2276 » seul : l'encart demandera d'où vient l'article.
        let groupe = lire("art. " + saisie).flatMap { $0.estGroupe ? $0 : nil }
        guard let r = groupe ?? lire(saisie) ?? lire("art. " + saisie) ?? detecteur.detecter("art. " + saisie, codeParDefaut: "").first else {
            encart.cacher()
            return false
        }
        // L'encart laisse de la place pour une loupe : ici, un petit écart suffit.
        encart.montrer(r, pres: NSRect(x: barre.minX, y: barre.minY + 14, width: barre.width, height: barre.height - 14))
        return true
    }

    /// Clic gauche : la recherche. Clic droit, ou Ctrl et clic : les options.
    @objc private func cliquerIcone() {
        guard let b = icone.button, let f = b.window else { return }
        let e = NSApp.currentEvent
        if e?.type == .rightMouseUp || (e?.type == .leftMouseUp && e?.modifierFlags.contains(.control) == true) {
            recherche.fermer()
            // Le menu n'est attaché que le temps de l'ouvrir : sinon, il répondrait aussi au clic gauche.
            icone.menu = options
            b.performClick(nil)
            icone.menu = nil
            return
        }
        recherche.basculer(depuis: f.convertToScreen(b.convert(b.bounds, to: nil)))
        // Le bouton s'éteint de lui-même à la fin du clic : on le rallume juste après.
        DispatchQueue.main.async { [weak self] in self?.icone.button?.highlight(self?.recherche.ouverte == true) }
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
