import AppKit

/// Petite fenêtre flottante qui ne prend jamais la main sur l'application en cours.
class Flottante: NSPanel {
    init(_ cadre: NSRect) {
        super.init(contentRect: cadre, styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: false)
        isOpaque = false
        backgroundColor = .clear
        level = .statusBar
        hidesOnDeactivate = false
        isReleasedWhenClosed = false
        collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary, .stationary]
    }
}

final class VueLoupe: NSView {
    var clic: (() -> Void)?
    override func acceptsFirstMouse(for event: NSEvent?) -> Bool { true }
    override func mouseDown(with event: NSEvent) { clic?() }
    override func resetCursorRects() { addCursorRect(bounds, cursor: .pointingHand) }
    override func draw(_ dirtyRect: NSRect) {
        NSColor(srgbRed: 1, green: 0.85, blue: 0.29, alpha: 1).setFill()
        NSBezierPath(ovalIn: bounds.insetBy(dx: 1, dy: 1)).fill()
        NSColor.black.setStroke()
        let verre = NSBezierPath(ovalIn: NSRect(x: 5, y: 7, width: 6, height: 6))
        verre.lineWidth = 1.5
        verre.stroke()
        let manche = NSBezierPath()
        manche.move(to: NSPoint(x: 10, y: 8))
        manche.line(to: NSPoint(x: 13, y: 5))
        manche.lineWidth = 1.5
        manche.stroke()
    }
}

/// Pose, déplace et retire les loupes.
@MainActor
final class Loupes {
    private var fenetres: [(fenetre: Flottante, vue: VueLoupe)] = []
    var quandClic: ((Trouvaille, NSRect) -> Void)?

    func afficher(_ trouvailles: [Trouvaille]) {
        while fenetres.count < trouvailles.count {
            let cadre = NSRect(x: 0, y: 0, width: 18, height: 18)
            let f = Flottante(cadre)
            let v = VueLoupe(frame: cadre)
            v.setAccessibilityElement(true)
            v.setAccessibilityRole(.button)
            f.contentView = v
            fenetres.append((f, v))
        }
        for (i, t) in trouvailles.enumerated() {
            let (f, v) = fenetres[i]
            f.setFrameOrigin(NSPoint(x: t.point.x - 3, y: t.point.y - 7))
            v.toolTip = t.reference.titre
            v.setAccessibilityLabel(t.reference.titre)
            v.clic = { [weak self, weak f] in
                guard let f else { return }
                self?.quandClic?(t, f.frame)
            }
            f.orderFrontRegardless()
        }
        for (f, _) in fenetres.dropFirst(trouvailles.count) { f.orderOut(nil) }
    }
}

/// L'encart qui montre le texte de l'article ou de l'arrêt.
@MainActor
final class Encart: NSObject, NSWindowDelegate {
    private let fenetre: Flottante
    private let titre = NSTextField(wrappingLabelWithString: "")
    private let details = NSTextField(wrappingLabelWithString: "")
    private let texte = NSTextView(frame: NSRect(x: 0, y: 0, width: 388, height: 100))
    private let defilement = NSScrollView()
    private let ouvrir = NSButton(title: "", target: nil, action: nil)
    private let copier = NSButton(title: "Copier", target: nil, action: nil)
    private let boutons = NSStackView()
    private let hauteurTexte: NSLayoutConstraint
    private let largeurFenetre: NSLayoutConstraint
    /// Vrai quand c'est l'application, et non l'utilisateur, qui change la taille.
    private var ajustement = false
    private var lien: URL?
    private var ancre = NSRect.zero
    private var moniteur: Any?
    private var demande = 0
    private let bibliotheque: Bibliotheque

    init(bibliotheque: Bibliotheque) {
        self.bibliotheque = bibliotheque
        fenetre = Flottante(NSRect(x: 0, y: 0, width: 420, height: 200))
        // Priorités basses : elles donnent la taille de départ, mais cèdent quand on étire la fenêtre.
        hauteurTexte = defilement.heightAnchor.constraint(equalToConstant: 60)
        hauteurTexte.priority = NSLayoutConstraint.Priority(250)
        let fond = NSVisualEffectView()
        largeurFenetre = fond.widthAnchor.constraint(equalToConstant: 420)
        largeurFenetre.priority = NSLayoutConstraint.Priority(490)
        super.init()
        fenetre.hasShadow = true
        fenetre.styleMask.insert(.resizable)
        fenetre.contentMinSize = NSSize(width: 340, height: 160)
        fenetre.delegate = self

        fond.material = .popover
        fond.state = .active
        fond.wantsLayer = true
        fond.layer?.cornerRadius = 12
        fond.layer?.masksToBounds = true
        fenetre.contentView = fond

        titre.font = .boldSystemFont(ofSize: 15)
        details.font = .systemFont(ofSize: 11)
        details.textColor = .secondaryLabelColor
        texte.isEditable = false
        texte.drawsBackground = false
        texte.font = NSFont(name: "Times New Roman", size: 15) ?? .systemFont(ofSize: 14)
        texte.textColor = .labelColor
        texte.textContainerInset = NSSize(width: 0, height: 2)
        texte.textContainer?.lineFragmentPadding = 0
        texte.textContainer?.widthTracksTextView = true
        texte.isVerticallyResizable = true
        texte.isHorizontallyResizable = false
        texte.autoresizingMask = [.width]
        texte.minSize = .zero
        texte.maxSize = NSSize(width: CGFloat.greatestFiniteMagnitude, height: CGFloat.greatestFiniteMagnitude)
        defilement.documentView = texte
        defilement.drawsBackground = false
        defilement.hasVerticalScroller = true
        defilement.autohidesScrollers = true

        let fermer = NSButton(title: "Fermer", target: self, action: #selector(cacher))
        for (b, action) in [(ouvrir, #selector(ouvrirLien)), (copier, #selector(copierTexte))] {
            b.target = self
            b.action = action
        }
        for b in [ouvrir, copier, fermer] {
            b.bezelStyle = .rounded
            b.controlSize = .small
        }
        for b in [ouvrir, copier, fermer] { boutons.addArrangedSubview(b) }
        boutons.spacing = 8
        let pile = NSStackView(views: [titre, details, defilement, boutons])
        pile.orientation = .vertical
        // Par défaut, la pile laisse la place libre en bas au lieu d'étirer le texte.
        pile.distribution = .fill
        pile.alignment = .leading
        pile.spacing = 8
        pile.translatesAutoresizingMaskIntoConstraints = false
        fond.addSubview(pile)
        for v in [titre, details] {
            v.setContentHuggingPriority(.required, for: .vertical)
            v.setContentCompressionResistancePriority(.required, for: .vertical)
        }
        boutons.setHuggingPriority(.required, for: .vertical)
        defilement.setContentHuggingPriority(NSLayoutConstraint.Priority(1), for: .vertical)
        NSLayoutConstraint.activate([
            pile.leadingAnchor.constraint(equalTo: fond.leadingAnchor, constant: 16),
            pile.trailingAnchor.constraint(equalTo: fond.trailingAnchor, constant: -16),
            pile.topAnchor.constraint(equalTo: fond.topAnchor, constant: 14),
            pile.bottomAnchor.constraint(equalTo: fond.bottomAnchor, constant: -14),
            defilement.widthAnchor.constraint(equalTo: pile.widthAnchor),
            defilement.heightAnchor.constraint(greaterThanOrEqualToConstant: 24),
            hauteurTexte, largeurFenetre,
        ])
    }

    /// Dernière taille choisie en étirant l'encart, reprise à chaque ouverture.
    private var tailleChoisie: (largeur: CGFloat, hauteurTexte: CGFloat) {
        let d = UserDefaults.standard
        let l = d.double(forKey: "largeurEncart"), h = d.double(forKey: "hauteurTexteEncart2")
        return (l > 0 ? l : 420, h > 0 ? h : 340)
    }

    func windowDidResize(_ notification: Notification) {
        guard !ajustement else { return }
        adapterLargeur(fenetre.frame.width)
        fenetre.contentView?.layoutSubtreeIfNeeded()
        guard fenetre.inLiveResize else { return }
        UserDefaults.standard.set(Double(fenetre.frame.width), forKey: "largeurEncart")
        UserDefaults.standard.set(Double(defilement.frame.height), forKey: "hauteurTexteEncart2")
    }

    private func adapterLargeur(_ l: CGFloat) {
        largeurFenetre.constant = l
        for v in [titre, details] { v.preferredMaxLayoutWidth = l - 32 }
    }

    func montrer(_ lue: Reference, pres cadre: NSRect, verifier: (() async -> Reference)? = nil) {
        ancre = cadre
        demande += 1
        let numero = demande
        remplir(Contenu(titre: lue.titre, corps: "Recherche en cours…"), lue)
        if moniteur == nil {
            moniteur = NSEvent.addGlobalMonitorForEvents(matching: [.leftMouseDown, .rightMouseDown]) { [weak self] _ in
                Task { @MainActor in self?.cacher() }
            }
        }
        fenetre.orderFrontRegardless()
        Task {
            let r = await verifier?() ?? lue
            var c: Contenu
            do { c = try await bibliotheque.chercher(r) } catch {
                c = Contenu(titre: r.titre, corps: "La recherche a échoué : \(error.localizedDescription).",
                            lien: r.estArticle ? Bibliotheque.rechercheLegifrance(r) : Bibliotheque.rechercheJudilibre(r),
                            nomLien: r.estArticle ? "Ouvrir sur Légifrance" : "Chercher sur Judilibre")
            }
            if numero == demande && fenetre.isVisible { remplir(c, r) }
        }
    }

    private func remplir(_ c: Contenu, _ r: Reference) {
        var d = c.details
        if r.codeSuppose == true { d.insert("Aucun code trouvé à côté du numéro : celui-ci est supposé" + (r.contexte.map { "\nLu à l'écran : « …\($0)… »" } ?? ""), at: 0) }
        if let a = r.alinea { d.append("Mention de l'alinéa \(a)") }
        titre.stringValue = c.titre
        details.stringValue = d.joined(separator: "\n")
        details.isHidden = d.isEmpty
        texte.string = c.corps
        lien = c.lien
        ouvrir.title = c.nomLien
        ouvrir.isHidden = c.lien == nil

        ajustement = true
        defer { ajustement = false }
        let ecran = (NSScreen.screens.first { $0.frame.intersects(ancre) } ?? NSScreen.main)?.visibleFrame ?? .zero
        let choix = tailleChoisie
        let largeur = min(choix.largeur, ecran.width - 16)
        adapterLargeur(largeur)
        texte.setFrameSize(NSSize(width: largeur - 32, height: texte.frame.height))
        if let gestion = texte.layoutManager, let conteneur = texte.textContainer {
            gestion.ensureLayout(for: conteneur)
            hauteurTexte.constant = min(choix.hauteurTexte, max(24, gestion.usedRect(for: conteneur).height + 8))
        }
        fenetre.contentView?.layoutSubtreeIfNeeded()
        // Somme des éléments : un texte court garde un encart court, même après un long arrêt.
        let hautDetails = d.isEmpty ? 0 : details.intrinsicContentSize.height + 8
        let voulue = 14 + titre.intrinsicContentSize.height + 8 + hautDetails + hauteurTexte.constant + 8 + boutons.fittingSize.height + 14
        let taille = NSSize(width: largeur, height: min(max(voulue, 160), ecran.height - 16))
        var x = ancre.minX
        var y = ancre.minY - taille.height - 22
        if y < ecran.minY + 8 { y = ancre.maxY + 6 }
        x = max(ecran.minX + 8, min(x, ecran.maxX - taille.width - 8))
        y = max(ecran.minY + 8, min(y, ecran.maxY - taille.height - 8))
        fenetre.setFrame(NSRect(x: x, y: y, width: taille.width, height: taille.height), display: true)
        texte.scrollToBeginningOfDocument(nil)
    }

    @objc func cacher() {
        demande += 1
        fenetre.orderOut(nil)
        if let m = moniteur { NSEvent.removeMonitor(m) }
        moniteur = nil
    }

    @objc private func ouvrirLien() {
        if let l = lien { NSWorkspace.shared.open(l) }
        cacher()
    }

    @objc private func copierTexte() {
        NSPasteboard.general.clearContents()
        NSPasteboard.general.setString(titre.stringValue + "\n\n" + texte.string, forType: .string)
        copier.title = "Copié"
        Task { [weak self] in
            try? await Task.sleep(nanoseconds: 1_500_000_000)
            self?.copier.title = "Copier"
        }
    }
}
