import AppKit

/// Barre de recherche qui sort de l'icône de la barre des menus, et y rentre quand on clique ailleurs.
@MainActor
final class Recherche: NSObject, NSTextFieldDelegate {
    private static let taille = NSSize(width: 320, height: 42)
    /// Hauteur en plus quand un message s'affiche sous la saisie.
    private static let ligneMessage: CGFloat = 20

    private let fenetre = FenetreEncart(NSRect(origin: .zero, size: Recherche.taille))
    private let champ = NSTextField(frame: .zero)
    private let loupe = NSImageView()
    private let message = NSTextField(labelWithString: "")
    private let verre: NSView
    private let voile = VueVoile()
    private var moniteur: Any?
    private var depart = NSRect.zero
    /// Change à chaque ouverture ou fermeture : la fin d'une animation dépassée est ignorée.
    private var tour = 0
    private(set) var ouverte = false { didSet { FenetreEncart.rechercheOuverte = ouverte } }
    /// Ouvre la référence tapée sous la barre ; faux si elle n'est pas reconnue.
    var chercher: ((String, NSRect) -> Bool)?
    /// Texte proposé à l'ouverture.
    var proposition: (() -> String)?
    var quandFerme: (() -> Void)?

    override init() {
        verre = Verre.installer(dans: fenetre)
        super.init()
        fenetre.level = .encart
        fenetre.echappement = { [weak self] in self?.fermer() }
        let fond = NSView()
        fenetre.contentView = fond
        for v in [verre, voile] as [NSView] {
            v.translatesAutoresizingMaskIntoConstraints = false
            fond.addSubview(v)
            NSLayoutConstraint.activate([
                v.leadingAnchor.constraint(equalTo: fond.leadingAnchor), v.trailingAnchor.constraint(equalTo: fond.trailingAnchor),
                v.topAnchor.constraint(equalTo: fond.topAnchor), v.bottomAnchor.constraint(equalTo: fond.bottomAnchor),
            ])
        }
        loupe.image = NSImage(systemSymbolName: "magnifyingglass", accessibilityDescription: nil)
        loupe.contentTintColor = .secondaryLabelColor
        champ.isBordered = false
        champ.drawsBackground = false
        champ.focusRingType = .none
        champ.font = .systemFont(ofSize: 16)
        champ.placeholderString = "1240 cciv, art. 8 CEDH…"
        champ.setAccessibilityLabel("Chercher une référence")
        champ.cell?.usesSingleLineMode = true
        champ.cell?.isScrollable = true
        // Entrée lance la recherche, pas un clic ailleurs.
        champ.cell?.sendsActionOnEndEditing = false
        champ.target = self
        champ.action = #selector(valider)
        champ.delegate = self
        message.font = .systemFont(ofSize: 11)
        message.textColor = .secondaryLabelColor
        message.alphaValue = 0
        // Tout est accroché en haut : la barre peut grandir ou rétrécir sans rien déplacer.
        for v in [loupe, champ, message] as [NSView] {
            v.translatesAutoresizingMaskIntoConstraints = false
            v.setContentCompressionResistancePriority(NSLayoutConstraint.Priority(1), for: .horizontal)
            fond.addSubview(v)
        }
        NSLayoutConstraint.activate([
            loupe.leadingAnchor.constraint(equalTo: fond.leadingAnchor, constant: 14),
            loupe.widthAnchor.constraint(equalToConstant: 16),
            loupe.centerYAnchor.constraint(equalTo: fond.topAnchor, constant: Self.taille.height / 2),
            champ.leadingAnchor.constraint(equalTo: loupe.trailingAnchor, constant: 8),
            // Largeur fixe : pendant l'animation, la fenêtre découpe la saisie au lieu de la tasser.
            champ.widthAnchor.constraint(equalToConstant: Self.taille.width - 52),
            champ.centerYAnchor.constraint(equalTo: loupe.centerYAnchor),
            message.leadingAnchor.constraint(equalTo: champ.leadingAnchor, constant: 2),
            message.widthAnchor.constraint(equalTo: champ.widthAnchor),
            message.topAnchor.constraint(equalTo: fond.topAnchor, constant: Self.taille.height - 7),
        ])
    }

    /// Place définitive : centrée sous l'icône, sans dépasser de l'écran.
    private func arrivee(hauteur: CGFloat) -> NSRect {
        let ecran = (NSScreen.screens.first { $0.frame.intersects(depart) } ?? NSScreen.main)?.frame ?? .zero
        let x = max(ecran.minX + 8, min(depart.midX - Self.taille.width / 2, ecran.maxX - Self.taille.width - 8))
        return NSRect(x: x, y: depart.minY - 8 - hauteur, width: Self.taille.width, height: hauteur)
    }

    private func animer(_ duree: Double, vers cadre: NSRect, opacite: CGFloat, contenu: CGFloat, fin: (() -> Void)? = nil) {
        // « Réduire les animations » : la barre apparaît et disparaît en fondu, sans se déplacer.
        let sobre = NSWorkspace.shared.accessibilityDisplayShouldReduceMotion
        if sobre && opacite > 0 { fenetre.setFrame(cadre, display: true) }
        NSAnimationContext.runAnimationGroup({ c in
            c.duration = duree
            c.timingFunction = CAMediaTimingFunction(name: opacite > 0 ? .easeOut : .easeIn)
            if !sobre { fenetre.animator().setFrame(cadre, display: true) }
            fenetre.animator().alphaValue = opacite
            for v in [loupe, champ] as [NSView] { v.animator().alphaValue = contenu }
        }, completionHandler: { MainActor.assumeIsolated { fin?() } })
    }

    func basculer(depuis icone: NSRect) { ouverte ? fermer() : ouvrir(depuis: icone) }

    private func ouvrir(depuis icone: NSRect) {
        tour += 1
        ouverte = true
        depart = icone
        message.alphaValue = 0
        Verre.regler(verre)
        voile.needsDisplay = true
        champ.stringValue = proposition?() ?? ""
        // Rouverte pendant qu'elle rentrait, la barre repart d'où elle est.
        if !fenetre.isVisible {
            fenetre.setFrame(icone, display: true)
            fenetre.alphaValue = 0
            for v in [loupe, champ] as [NSView] { v.alphaValue = 0 }
        }
        // La barre prend le clavier sans faire passer Oculuris au premier plan.
        fenetre.orderFrontRegardless()
        fenetre.makeKey()
        champ.selectText(nil)
        animer(0.22, vers: arrivee(hauteur: Self.taille.height), opacite: 1, contenu: 1)
        if moniteur == nil {
            moniteur = NSEvent.addGlobalMonitorForEvents(matching: [.leftMouseDown, .rightMouseDown]) { [weak self] _ in
                Task { @MainActor in
                    // Un clic sur l'icône la referme déjà : s'en occuper ici aussi la rouvrirait.
                    guard let self, !self.depart.contains(NSEvent.mouseLocation) else { return }
                    self.fermer()
                }
            }
        }
    }

    func fermer() {
        guard ouverte else { return }
        ouverte = false
        tour += 1
        let ce = tour
        if let m = moniteur { NSEvent.removeMonitor(m) }
        moniteur = nil
        message.alphaValue = 0
        quandFerme?()
        animer(0.18, vers: depart, opacite: 0, contenu: 0) { [weak self] in
            guard let self, self.tour == ce else { return }
            self.fenetre.orderOut(nil)
        }
    }

    @objc private func valider() {
        let s = champ.stringValue.trimmingCharacters(in: .whitespacesAndNewlines)
        guard ouverte, !s.isEmpty else { return }
        let reconnue = chercher?(s, arrivee(hauteur: Self.taille.height)) ?? false
        dire(reconnue ? nil : "Référence non reconnue. Exemple : 1240 cciv")
        if !reconnue { champ.selectText(nil) }
    }

    private func dire(_ m: String?) {
        if let m { message.stringValue = m }
        message.alphaValue = m == nil ? 0 : 1
        animer(0.12, vers: arrivee(hauteur: Self.taille.height + (m == nil ? 0 : Self.ligneMessage)), opacite: 1, contenu: 1)
    }

    func controlTextDidChange(_ obj: Notification) { if message.alphaValue > 0 { dire(nil) } }
}
