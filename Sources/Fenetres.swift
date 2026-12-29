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

/// Une fenêtre sans bordure refuse le clavier par défaut : Cmd+C partait vers l'application derrière.
/// Celle-ci l'accepte dès qu'on clique dans son texte ou dans un champ, sans mettre Oculuris au premier plan.
final class FenetreEncart: Flottante {
    var echappement: (() -> Void)?
    /// Vrai le temps de rendre le clavier : macOS le passerait sinon à un encart épinglé.
    private static var rendu = false
    static var rechercheOuverte = false
    override var canBecomeKey: Bool { !Self.rendu }

    /// Rend le clavier au texte que l'utilisateur écrivait. macOS n'offre pas de demande pour cela : il faut retirer la fenêtre et la remettre aussitôt.
    func rendreClavier() {
        // Ouvert depuis la barre de recherche, rien n'attend derrière : Échap doit encore tout fermer.
        guard isVisible, isKeyWindow, !Self.rechercheOuverte else { return }
        let animation = animationBehavior
        animationBehavior = .none
        Self.rendu = true
        orderOut(nil)
        orderFrontRegardless()
        Self.rendu = false
        animationBehavior = animation
    }

    /// L'encart calcule lui-même sa place : macOS ne doit pas le raccourcir près d'un bord de l'écran.
    override func constrainFrameRect(_ frameRect: NSRect, to screen: NSScreen?) -> NSRect { frameRect }

    override func performKeyEquivalent(with event: NSEvent) -> Bool {
        if event.modifierFlags.intersection([.command, .shift, .option, .control]) == .command {
            switch event.charactersIgnoringModifiers?.lowercased() {
            case "c": if firstResponder?.tryToPerform(#selector(NSText.copy(_:)), with: self) == true { return true }
            case "a": if firstResponder?.tryToPerform(#selector(NSText.selectAll(_:)), with: self) == true { return true }
            case "v": if firstResponder?.tryToPerform(#selector(NSText.paste(_:)), with: self) == true { return true }
            default: break
            }
        }
        return super.performKeyEquivalent(with: event)
    }

    override func sendEvent(_ event: NSEvent) {
        if event.type == .keyDown && event.keyCode == 53 { echappement?() } else { super.sendEvent(event) }
    }
}

extension NSWindow.Level {
    /// Au-dessus des loupes : sinon, celles du texte recouvert flotteraient sur l'encart.
    static let encart = NSWindow.Level(rawValue: NSWindow.Level.statusBar.rawValue + 1)
}

extension NSCursor {
    /// macOS ignore le curseur demandé par une application en arrière-plan, ce qu'Oculuris est presque toujours (mesuré le 28/12/2026 avec `currentSystem`).
    /// Ce réglage de la connexion au serveur d'affichage le permet. Il n'est pas documenté : s'il disparaît, la flèche reste, sans autre effet.
    static let permettreEnArrierePlan: Void = {
        typealias Connexion = @convention(c) () -> Int32
        typealias Regler = @convention(c) (Int32, Int32, CFString, CFTypeRef) -> Int32
        let ici = dlopen(nil, RTLD_NOW)
        guard let a = dlsym(ici, "CGSMainConnectionID"), let b = dlsym(ici, "CGSSetConnectionProperty") else { return }
        let c = unsafeBitCast(a, to: Connexion.self)()
        _ = unsafeBitCast(b, to: Regler.self)(c, c, "SetsCursorInBackground" as CFString, kCFBooleanTrue)
    }()

    /// Croix à quatre flèches : « déplacer ». macOS n'en propose pas aux applications.
    static let deplacer: NSCursor = {
        let cote: CGFloat = 24, c = cote / 2
        let image = NSImage(size: NSSize(width: cote, height: cote), flipped: false) { _ in
            // Une branche, du centre vers le haut ; les trois autres s'en déduisent par rotation.
            let branche: [(CGFloat, CGFloat)] = [(0.9, 0.9), (0.9, 5.8), (3.4, 5.8), (0, 9.8), (-3.4, 5.8), (-0.9, 5.8)]
            let p = NSBezierPath()
            for tour in 0..<4 {
                for (x, y) in branche {
                    let (u, v) = [(x, y), (-y, x), (-x, -y), (y, -x)][tour]
                    let q = NSPoint(x: c + u, y: c + v)
                    if p.isEmpty { p.move(to: q) } else { p.line(to: q) }
                }
            }
            p.close()
            p.lineJoinStyle = .round
            p.lineWidth = 2.6
            NSColor.white.setStroke()
            p.stroke()
            NSColor.black.setFill()
            p.fill()
            return true
        }
        return NSCursor(image: image, hotSpot: NSPoint(x: c, y: c))
    }()
}

/// Haut de l'encart : on le saisit pour déplacer la fenêtre. Son curseur est choisi par `Bords`.
final class Poignee: NSView {
    var saisir: (() -> Void)?
    /// Déplacement de la souris depuis la prise.
    var glisser: ((CGSize) -> Void)?
    var lacher: (() -> Void)?
    private var depart = NSPoint.zero

    override func acceptsFirstMouse(for event: NSEvent?) -> Bool { true }
    // Position à l'écran, et non dans la fenêtre : celle-ci bouge sous la souris.
    override func mouseDown(with event: NSEvent) {
        depart = NSEvent.mouseLocation
        NSCursor.deplacer.set()
        saisir?()
    }
    override func mouseDragged(with event: NSEvent) {
        NSCursor.deplacer.set()
        let p = NSEvent.mouseLocation
        glisser?(CGSize(width: p.x - depart.x, height: p.y - depart.y))
    }
    override func mouseUp(with event: NSEvent) { lacher?() }
}

/// Bords de l'encart : on les saisit pour l'étirer. Ceux de macOS ne font que quelques points sur une fenêtre sans cadre.
final class Bords: NSView {
    /// Côtés tirés par la souris ; deux à la fois dans un coin.
    struct Cotes: OptionSet {
        let rawValue: Int
        static let gauche = Cotes(rawValue: 1), droite = Cotes(rawValue: 2), haut = Cotes(rawValue: 4), bas = Cotes(rawValue: 8)
    }

    /// Largeur de la bande sensible, et longueur des coins. Au-delà, on mordrait sur le texte et les boutons.
    static let bande: CGFloat = 10, coin: CGFloat = 26
    var saisir: (() -> Void)?
    var etirer: ((Cotes, CGSize) -> Void)?
    var lacher: (() -> Void)?
    /// Zone qui déplace l'encart, et icônes posées dessus, qui gardent la flèche.
    weak var poignee: NSView?
    weak var icones: NSView?
    private var depart = NSPoint.zero
    private var pris: Cotes?
    private var survol = false

    static func cotes(_ p: NSPoint, _ t: NSSize) -> Cotes {
        let g = p.x, d = t.width - p.x, b = p.y, h = t.height - p.y
        guard min(g, d, b, h) >= 0, min(g, d, b, h) <= bande else { return [] }
        var c: Cotes = []
        // Près d'un coin, un seul bord touché suffit à prendre les deux.
        let horizontal = min(g, d) <= bande, vertical = min(b, h) <= bande
        if horizontal || (vertical && min(g, d) <= coin) { c.insert(g < d ? .gauche : .droite) }
        if vertical || (horizontal && min(b, h) <= coin) { c.insert(b < h ? .bas : .haut) }
        return c
    }

    /// Cadre étiré : le bord opposé ne bouge pas, même quand la taille minimale est atteinte.
    static func etire(_ f: NSRect, _ c: Cotes, _ d: CGSize, minimum: NSSize, ecran: NSRect) -> NSRect {
        var (x0, x1, y0, y1) = (f.minX, f.maxX, f.minY, f.maxY)
        if c.contains(.gauche) { x0 = min(max(x0 + d.width, ecran.minX), x1 - minimum.width) }
        if c.contains(.droite) { x1 = max(min(x1 + d.width, ecran.maxX), x0 + minimum.width) }
        if c.contains(.bas) { y0 = min(max(y0 + d.height, ecran.minY), y1 - minimum.height) }
        if c.contains(.haut) { y1 = max(min(y1 + d.height, ecran.maxY), y0 + minimum.height) }
        return NSRect(x: x0, y: y0, width: x1 - x0, height: y1 - y0)
    }

    /// Curseur des bords et du haut de l'encart ; rien ailleurs, où le texte et les boutons ont le leur.
    /// Tout passe par ici : les zones de curseur de macOS ne valent que pour une fenêtre active, ce que l'encart est rarement.
    private func curseur(en p: NSPoint) -> NSCursor? {
        func dans(_ v: NSView?) -> Bool { v.map { $0.convert($0.bounds, to: self).contains(p) } ?? false }
        let c = Self.cotes(p, bounds.size)
        if !c.isEmpty { return curseur(c) }
        return dans(poignee) && !dans(icones) ? .deplacer : nil
    }

    private func curseur(_ c: Cotes) -> NSCursor {
        #if compiler(>=6.0)
        if #available(macOS 15.0, *) {
            switch c {
            case [.gauche, .haut]: return .frameResize(position: .topLeft, directions: .all)
            case [.droite, .haut]: return .frameResize(position: .topRight, directions: .all)
            case [.gauche, .bas]: return .frameResize(position: .bottomLeft, directions: .all)
            case [.droite, .bas]: return .frameResize(position: .bottomRight, directions: .all)
            default: break
            }
        }
        #endif
        return c.contains(.gauche) || c.contains(.droite) ? .resizeLeftRight : .resizeUpDown
    }

    override func acceptsFirstMouse(for event: NSEvent?) -> Bool { true }

    /// Le centre laisse passer les clics vers le texte et les boutons.
    override func hitTest(_ point: NSPoint) -> NSView? {
        Self.cotes(convert(point, from: superview), bounds.size).isEmpty ? nil : self
    }

    override func updateTrackingAreas() {
        super.updateTrackingAreas()
        for z in trackingAreas { removeTrackingArea(z) }
        addTrackingArea(NSTrackingArea(rect: .zero, options: [.mouseMoved, .mouseEnteredAndExited, .activeAlways, .inVisibleRect], owner: self, userInfo: nil))
    }

    override func mouseMoved(with event: NSEvent) {
        guard pris == nil else { return }
        let c = curseur(en: convert(event.locationInWindow, from: nil))
        if let c { c.set() } else if survol { NSCursor.arrow.set() }
        survol = c != nil
    }

    override func mouseExited(with event: NSEvent) {
        // Toujours : le curseur du texte ne doit pas suivre la souris hors de l'encart.
        if pris == nil { NSCursor.arrow.set() }
        survol = false
    }

    override func mouseDown(with event: NSEvent) {
        let c = Self.cotes(convert(event.locationInWindow, from: nil), bounds.size)
        guard !c.isEmpty else { return }
        pris = c
        depart = NSEvent.mouseLocation
        saisir?()
    }

    override func mouseDragged(with event: NSEvent) {
        guard let c = pris else { return }
        curseur(c).set()
        let p = NSEvent.mouseLocation
        etirer?(c, CGSize(width: p.x - depart.x, height: p.y - depart.y))
    }

    override func mouseUp(with event: NSEvent) {
        guard pris != nil else { return }
        pris = nil
        lacher?()
    }
}

/// Épingle et croix : un seul clic suffit, même si l'encart n'a pas le clavier.
final class BoutonEncart: NSButton {
    private var survole = false { didSet { if survole != oldValue { needsDisplay = true } } }

    override func acceptsFirstMouse(for event: NSEvent?) -> Bool { true }

    override func updateTrackingAreas() {
        super.updateTrackingAreas()
        for z in trackingAreas where z.owner === self { removeTrackingArea(z) }
        addTrackingArea(NSTrackingArea(rect: .zero, options: [.mouseEnteredAndExited, .activeAlways, .inVisibleRect], owner: self, userInfo: nil))
        // Une icône peut glisser sous la souris, ou s'en éloigner, quand ses voisines changent.
        survole = window.map { $0.isVisible && !isHiddenOrHasHiddenAncestor && bounds.contains(convert($0.mouseLocationOutsideOfEventStream, from: nil)) } ?? false
    }
    override func mouseEntered(with event: NSEvent) { survole = true }
    override func mouseExited(with event: NSEvent) { survole = false }
    override func viewDidHide() {
        super.viewDidHide()
        survole = false
    }

    /// Fond plus sombre sous la souris (plus clair en mode sombre), pour montrer ce qu'on va cliquer.
    override func draw(_ dirtyRect: NSRect) {
        if survole, isEnabled, title.isEmpty {
            let sombre = effectiveAppearance.bestMatch(from: [.aqua, .darkAqua]) == .darkAqua
            (sombre ? NSColor.white.withAlphaComponent(0.18) : NSColor.black.withAlphaComponent(0.14)).setFill()
            // Un carré, le même pour toutes : selon son dessin, une icône déborde plus ou moins de sa case.
            NSBezierPath(roundedRect: NSRect(x: bounds.midX - 11, y: bounds.midY - 11, width: 22, height: 22), xRadius: 5, yRadius: 5).fill()
        }
        super.draw(dirtyRect)
    }
}

/// Petit « i » dans un rond : son texte s'affiche dès le survol, sans le délai d'une bulle d'aide ordinaire.
final class IconeInfo: NSImageView {
    var lignes: [String] = [] { didSet { bulle.performClose(nil) } }
    private(set) lazy var bulle: NSPopover = {
        let b = NSPopover()
        b.behavior = .applicationDefined
        b.animates = false
        return b
    }()

    override func updateTrackingAreas() {
        super.updateTrackingAreas()
        for z in trackingAreas where z.owner === self { removeTrackingArea(z) }
        addTrackingArea(NSTrackingArea(rect: .zero, options: [.mouseEnteredAndExited, .activeAlways, .inVisibleRect], owner: self, userInfo: nil))
    }
    override func mouseEntered(with event: NSEvent) { montrer() }
    override func mouseExited(with event: NSEvent) { bulle.close() }
    override func viewDidHide() {
        super.viewDidHide()
        bulle.close()
    }

    func montrer() {
        guard !lignes.isEmpty, !bulle.isShown, window != nil else { return }
        let t = NSTextField(wrappingLabelWithString: lignes.joined(separator: "\n\n"))
        t.font = .systemFont(ofSize: 11)
        t.isSelectable = false
        t.preferredMaxLayoutWidth = 340
        let taille = t.sizeThatFits(NSSize(width: 340, height: CGFloat.greatestFiniteMagnitude)), marge: CGFloat = 12
        let vue = NSView(frame: NSRect(x: 0, y: 0, width: ceil(taille.width) + 2 * marge, height: ceil(taille.height) + 2 * marge))
        t.frame = vue.bounds.insetBy(dx: marge, dy: marge)
        vue.addSubview(t)
        let c = NSViewController()
        c.view = vue
        bulle.contentViewController = c
        bulle.contentSize = vue.frame.size
        bulle.show(relativeTo: bounds, of: self, preferredEdge: .maxY)
    }
}

/// Une ligne par nouveauté, suivie de son « i » : « • consulter 31 codes de plus (i) ».
@MainActor
func lignesInfo(_ l: [(texte: String, detail: [String])], avant: String = "• ", taille: CGFloat = NSFont.systemFontSize, couleur: NSColor = .labelColor) -> [NSView] {
    l.map { x in
        let t = NSTextField(labelWithString: avant + x.texte), i = IconeInfo()
        t.font = .systemFont(ofSize: taille)
        t.textColor = couleur
        i.image = NSImage(systemSymbolName: "info.circle", accessibilityDescription: "Voir le détail")?.withSymbolConfiguration(.init(pointSize: taille, weight: .regular))
        i.contentTintColor = .secondaryLabelColor
        i.lignes = x.detail
        let r = NSStackView(views: [t, i])
        r.spacing = 4
        return r
    }
}

/// Réagit au premier clic, même si l'encart n'a pas encore le clavier.
final class TexteEncart: NSTextView {
    override func acceptsFirstMouse(for event: NSEvent?) -> Bool { true }
    /// Un clic dans le texte prend le clavier, pour que Cmd+C copie la sélection.
    override var needsPanelToBecomeKey: Bool { true }

    /// Les renvois n'ouvrent un encart qu'ici : collés ailleurs, ce seraient des liens morts.
    override func copy(_ sender: Any?) {
        guard let t = textStorage, selectedRange().length > 0 else { return }
        let s = NSMutableAttributedString(attributedString: t.attributedSubstring(from: selectedRange()))
        let tout = NSRange(location: 0, length: s.length)
        s.enumerateAttribute(.link, in: tout) { v, zone, _ in
            guard v != nil else { return }
            for a in [.link, .toolTip, .underlineStyle] as [NSAttributedString.Key] { s.removeAttribute(a, range: zone) }
        }
        let p = NSPasteboard.general
        p.clearContents()
        if let d = s.rtf(from: tout, documentAttributes: [:]) { p.setData(d, forType: .rtf) }
        p.setString(s.string, forType: .string)
    }
}

final class VueLoupe: NSView {
    enum Etat { case loupe, recherche, copie }

    var clic: (() -> Void)?
    var appuiLong: (() -> Void)?
    var etat = Etat.loupe { didSet { if etat != oldValue { needsDisplay = true } } }
    /// Durée après laquelle un clic devient un appui long.
    private static let delai: UInt64 = 450_000_000
    private var attente: Task<Void, Never>?
    private var auRelachement: (() -> Void)?

    override func acceptsFirstMouse(for event: NSEvent?) -> Bool { true }
    override func resetCursorRects() { addCursorRect(bounds, cursor: .pointingHand) }

    override func mouseDown(with event: NSEvent) {
        attente?.cancel()
        guard etat != .recherche else { return }
        // Retenus dès maintenant : la loupe peut être réattribuée à une autre mention pendant l'appui.
        auRelachement = clic
        let long = appuiLong
        attente = Task { [weak self] in
            try? await Task.sleep(nanoseconds: Self.delai)
            guard !Task.isCancelled else { return }
            self?.auRelachement = nil
            long?()
        }
    }

    override func mouseUp(with event: NSEvent) {
        attente?.cancel()
        let f = auRelachement
        auRelachement = nil
        f?()
    }

    /// Glisser hors de la loupe annule tout.
    override func mouseDragged(with event: NSEvent) {
        guard !bounds.contains(convert(event.locationInWindow, from: nil)) else { return }
        attente?.cancel()
        auRelachement = nil
    }

    override func draw(_ dirtyRect: NSRect) { StyleLoupe.actuel.dessiner(dans: bounds, etat) }
}

/// Rouge, vert, bleu, entre 0 et 1.
struct Teinte: Equatable {
    var r: CGFloat
    var v: CGFloat
    var b: CGFloat
    static let noir = Teinte(r: 0, v: 0, b: 0), blanc = Teinte(r: 1, v: 1, b: 1)

    func couleur(_ opacite: CGFloat = 1) -> NSColor { NSColor(srgbRed: r, green: v, blue: b, alpha: opacite) }

    /// « #FFD94A », pour l'enregistrer dans les préférences.
    var hexa: String { String(format: "#%02X%02X%02X", Int((r * 255).rounded()), Int((v * 255).rounded()), Int((b * 255).rounded())) }
    init(r: CGFloat, v: CGFloat, b: CGFloat) {
        self.r = r
        self.v = v
        self.b = b
    }
    init?(hexa: String?) {
        guard let h = hexa, h.count == 7, h.hasPrefix("#"), let n = Int(h.dropFirst(), radix: 16) else { return nil }
        self.init(r: CGFloat(n >> 16 & 255) / 255, v: CGFloat(n >> 8 & 255) / 255, b: CGFloat(n & 255) / 255)
    }
}

/// Apparence de la loupe : sur une pastille de couleur, ou seule.
struct StyleLoupe {
    var id: String
    var nom: String
    /// Couleur de la pastille, ou nil pour la loupe seule.
    var pastille: Teinte?
    var trait = Teinte.noir
    var opacitePastille: CGFloat = 1
    var opaciteTrait: CGFloat = 1

    static let tous = [
        StyleLoupe(id: "jaune", nom: "Jaune", pastille: Teinte(r: 1, v: 0.85, b: 0.29)),
        StyleLoupe(id: "orange", nom: "Orange", pastille: Teinte(r: 1, v: 0.68, b: 0.36)),
        StyleLoupe(id: "rouge", nom: "Rouge", pastille: Teinte(r: 1, v: 0.52, b: 0.49)),
        StyleLoupe(id: "rose", nom: "Rose", pastille: Teinte(r: 1, v: 0.68, b: 0.84)),
        StyleLoupe(id: "violet", nom: "Violet", pastille: Teinte(r: 0.79, v: 0.69, b: 1)),
        StyleLoupe(id: "bleu", nom: "Bleu", pastille: Teinte(r: 0.55, v: 0.78, b: 1)),
        StyleLoupe(id: "vert", nom: "Vert", pastille: Teinte(r: 0.56, v: 0.87, b: 0.56)),
        StyleLoupe(id: "gris", nom: "Gris", pastille: Teinte(r: 0.83, v: 0.84, b: 0.86)),
        StyleLoupe(id: "sombre", nom: "Sombre, loupe blanche", pastille: Teinte(r: 0.13, v: 0.14, b: 0.16), trait: .blanc),
        StyleLoupe(id: "noire", nom: "Sans fond, loupe noire", pastille: nil),
        StyleLoupe(id: "blanche", nom: "Sans fond, loupe blanche", pastille: nil, trait: .blanc),
    ]

    /// Style choisi dans la liste, même quand la personnalisation est active.
    static var choisi: StyleLoupe {
        let id = UserDefaults.standard.string(forKey: "styleLoupe")
        return tous.first { $0.id == id } ?? tous[0]
    }

    static var personnalise: Bool {
        get { UserDefaults.standard.bool(forKey: "loupePersonnalisee") }
        set { UserDefaults.standard.set(newValue, forKey: "loupePersonnalisee") }
    }

    /// Réglages personnels ; au départ, ceux du style choisi dans la liste.
    static var perso: StyleLoupe {
        get {
            let d = UserDefaults.standard, base = choisi
            func opacite(_ cle: String, _ defaut: CGFloat) -> CGFloat { (d.object(forKey: cle) as? Double).map { CGFloat(min(1, max(0, $0))) } ?? defaut }
            return StyleLoupe(id: "perso", nom: "Personnalisé",
                              pastille: Teinte(hexa: d.string(forKey: "persoPastille")) ?? base.pastille ?? Teinte(r: 1, v: 0.85, b: 0.29),
                              trait: Teinte(hexa: d.string(forKey: "persoLoupe")) ?? base.trait,
                              opacitePastille: opacite("persoOpacitePastille", base.pastille == nil ? 0 : 1),
                              opaciteTrait: opacite("persoOpaciteLoupe", 1))
        }
        set {
            let d = UserDefaults.standard
            d.set(newValue.pastille?.hexa, forKey: "persoPastille")
            d.set(newValue.trait.hexa, forKey: "persoLoupe")
            d.set(Double(newValue.opacitePastille), forKey: "persoOpacitePastille")
            d.set(Double(newValue.opaciteTrait), forKey: "persoOpaciteLoupe")
        }
    }

    static var actuel: StyleLoupe { personnalise ? perso : choisi }

    /// Une ombre sous une pastille presque transparente ferait une tache.
    var ombre: Bool { pastille != nil && opacitePastille > 0.6 }

    /// Dessinée pour un carré de 18 points.
    func dessiner(dans cadre: NSRect, _ etat: VueLoupe.Etat = .loupe) {
        // Voile imperceptible : sans lui, un clic à côté du trait traverserait la fenêtre.
        NSColor(srgbRed: 0.5, green: 0.5, blue: 0.5, alpha: 0.02).setFill()
        NSBezierPath(ovalIn: cadre).fill()
        if let p = pastille, opacitePastille > 0 {
            p.couleur(opacitePastille).setFill()
            NSBezierPath(ovalIn: cadre.insetBy(dx: 1, dy: 1)).fill()
        }
        let t: NSBezierPath
        switch etat {
        case .loupe:
            // Un seul tracé pour le verre et le manche : deux se verraient à leur croisement s'ils sont transparents.
            t = NSBezierPath(ovalIn: NSRect(x: cadre.minX + 5, y: cadre.minY + 7, width: 6, height: 6))
            t.move(to: NSPoint(x: cadre.minX + 10.1, y: cadre.minY + 7.9))
            t.line(to: NSPoint(x: cadre.minX + 13, y: cadre.minY + 5))
            t.lineWidth = 1.5
        case .copie:
            t = NSBezierPath()
            t.move(to: NSPoint(x: cadre.minX + 5, y: cadre.minY + 9))
            t.line(to: NSPoint(x: cadre.minX + 8, y: cadre.minY + 6))
            t.line(to: NSPoint(x: cadre.minX + 13, y: cadre.minY + 12))
            t.lineWidth = 2
        case .recherche:
            // Trois points, le temps d'aller chercher le texte.
            t = NSBezierPath()
            for x in [5.5, 9, 12.5] as [CGFloat] {
                t.move(to: NSPoint(x: cadre.minX + x - 0.75, y: cadre.minY + 9))
                t.line(to: NSPoint(x: cadre.minX + x + 0.75, y: cadre.minY + 9))
            }
            t.lineWidth = 1.8
        }
        trait.couleur(opaciteTrait).setStroke()
        t.stroke()
    }

    /// Aperçu pour le menu des réglages ; la loupe blanche seule y est posée sur un fond sombre.
    var apercu: NSImage {
        NSImage(size: NSSize(width: 18, height: 18), flipped: false) { cadre in
            if pastille == nil {
                (trait == .blanc ? Teinte(r: 0.25, v: 0.25, b: 0.25) : .blanc).couleur().setFill()
                NSBezierPath(roundedRect: cadre, xRadius: 4, yRadius: 4).fill()
            }
            dessiner(dans: cadre)
            return true
        }
    }
}

/// Fond de l'encart : le verre d'Apple quand macOS le propose, un flou classique sinon.
enum Verre {
    static let rayon: CGFloat = 14
    /// Le Liquid Glass demande macOS 26, et des outils d'Apple qui le connaissent.
    static var disponible: Bool {
        #if compiler(>=6.2)
        if #available(macOS 26.0, *) { return true }
        #endif
        return false
    }

    /// Dépoli : le fond est flouté, on n'en voit que les masses. Clair : on le devine nettement.
    static var depoli: Bool {
        get { UserDefaults.standard.object(forKey: "verreDepoli") as? Bool ?? true }
        set { UserDefaults.standard.set(newValue, forKey: "verreDepoli") }
    }

    /// 0 : opaque. 1 : le plus translucide. Retenu séparément pour chaque verre, car ils n'ont pas la même densité.
    static var translucidite: CGFloat {
        get { CGFloat(min(1, max(0, UserDefaults.standard.object(forKey: cle) as? Double ?? (depoli ? 0.9 : 0.5)))) }
        set { UserDefaults.standard.set(Double(newValue), forKey: cle) }
    }
    private static var cle: String { depoli ? "transluciditeDepoli" : "transluciditeClair" }

    /// Densité du voile. Le verre dépoli est lisible seul ; le clair en garde toujours un peu.
    static var voile: CGFloat { 1 - (depoli ? 1 : 0.88) * translucidite }

    @MainActor
    static func regler(_ vue: NSView) {
        #if compiler(>=6.2)
        if #available(macOS 26.0, *), let v = vue.subviews.first as? NSGlassEffectView { v.style = depoli ? .regular : .clear }
        #endif
    }

    @MainActor
    static func installer(dans fenetre: NSWindow) -> NSView {
        #if compiler(>=6.2)
        if #available(macOS 26.0, *) {
            let v = NSGlassEffectView()
            v.cornerRadius = rayon
            v.style = depoli ? .regular : .clear
            // L'ombre du système suit le rectangle de la fenêtre et laisse des triangles gris dans les coins.
            fenetre.hasShadow = false
            garderClair(fenetre)
            // Le verre dépoli dessine aussi sa propre ombre, que le bord carré de la fenêtre couperait dans les coins :
            // tout ce qui dépasse de l'arrondi est retiré.
            let decoupe = NSView()
            decoupe.wantsLayer = true
            decoupe.layer?.cornerRadius = rayon
            decoupe.layer?.masksToBounds = true
            v.translatesAutoresizingMaskIntoConstraints = false
            decoupe.addSubview(v)
            NSLayoutConstraint.activate([
                v.leadingAnchor.constraint(equalTo: decoupe.leadingAnchor), v.trailingAnchor.constraint(equalTo: decoupe.trailingAnchor),
                v.topAnchor.constraint(equalTo: decoupe.topAnchor), v.bottomAnchor.constraint(equalTo: decoupe.bottomAnchor),
            ])
            return decoupe
        }
        #endif
        let v = NSVisualEffectView()
        v.material = .popover
        v.state = .active
        // Un masque, et non un arrondi de calque : l'ombre épouse alors les coins.
        let cote = rayon * 2 + 1
        let masque = NSImage(size: NSSize(width: cote, height: cote), flipped: false) { cadre in
            NSColor.black.setFill()
            NSBezierPath(roundedRect: cadre, xRadius: rayon, yRadius: rayon).fill()
            return true
        }
        masque.capInsets = NSEdgeInsets(top: rayon, left: rayon, bottom: rayon, right: rayon)
        masque.resizingMode = .stretch
        v.maskImage = masque
        fenetre.hasShadow = true
        return v
    }

    /// macOS dépolit le verre clair des fenêtres inactives, or l'encart l'est toujours au-dessus d'une autre application.
    /// Méthode non documentée : si elle disparaît, l'encart sera simplement moins translucide.
    @MainActor
    private static func garderClair(_ fenetre: NSWindow) {
        #if canImport(ObjectiveC)
        let s = NSSelectorFromString("_setForceMainAppearance:")
        guard fenetre.responds(to: s), let methode = fenetre.method(for: s) else { return }
        typealias Appel = @convention(c) (AnyObject, Selector, Bool) -> Void
        unsafeBitCast(methode, to: Appel.self)(fenetre, s, true)
        #endif
    }
}

/// Voile posé entre le verre et le texte : il estompe ce qu'on voit au travers, et trace le bord de l'encart.
final class VueVoile: NSView {
    override func draw(_ dirtyRect: NSRect) {
        NSColor.windowBackgroundColor.withAlphaComponent(Verre.voile).setFill()
        let forme = NSBezierPath(roundedRect: bounds.insetBy(dx: 0.5, dy: 0.5), xRadius: Verre.rayon, yRadius: Verre.rayon)
        forme.fill()
        NSColor.separatorColor.setStroke()
        forme.lineWidth = 1
        forme.stroke()
    }
}

/// Pose, déplace et retire les loupes.
@MainActor
final class Loupes {
    private var fenetres: [(fenetre: Flottante, vue: VueLoupe)] = []
    var quandClic: ((Trouvaille, NSRect) -> Void)?
    /// Copie sans ouvrir l'encart ; renvoie faux si l'encart a dû s'ouvrir.
    var quandAppuiLong: ((Trouvaille, NSRect) async -> Bool)?
    /// Loupes qui montrent autre chose que la loupe, repérées par leur mention et leur place.
    private var etats: [String: VueLoupe.Etat] = [:]
    private var identites: [String] = []

    private func identite(_ t: Trouvaille) -> String { "\(t.reference.cle)|\(Int(t.point.x / 4))|\(Int(t.point.y / 4))" }

    private func marquer(_ id: String, _ e: VueLoupe.Etat?) {
        etats[id] = e
        for (i, x) in identites.enumerated() where x == id && i < fenetres.count { fenetres[i].vue.etat = e ?? .loupe }
    }

    private func copier(_ t: Trouvaille, _ cadre: NSRect) {
        let id = identite(t)
        marquer(id, .recherche)
        Task {
            let copie = await quandAppuiLong?(t, cadre) ?? false
            guard copie else { return marquer(id, nil) }
            marquer(id, .copie)
            try? await Task.sleep(nanoseconds: 2_000_000_000)
            marquer(id, nil)
        }
    }

    /// Redessine les loupes déjà posées après un changement de style.
    func changerStyle() {
        for (f, v) in fenetres {
            f.hasShadow = StyleLoupe.actuel.ombre
            v.needsDisplay = true
            f.invalidateShadow()
        }
    }

    func afficher(_ trouvailles: [Trouvaille]) {
        while fenetres.count < trouvailles.count {
            let cadre = NSRect(x: 0, y: 0, width: 18, height: 18)
            let f = Flottante(cadre)
            let v = VueLoupe(frame: cadre)
            v.setAccessibilityElement(true)
            v.setAccessibilityRole(.button)
            f.contentView = v
            f.hasShadow = StyleLoupe.actuel.ombre
            fenetres.append((f, v))
        }
        identites = trouvailles.map(identite)
        for (i, t) in trouvailles.enumerated() {
            let (f, v) = fenetres[i]
            v.etat = etats[identites[i]] ?? .loupe
            f.setFrameOrigin(NSPoint(x: t.point.x - 3, y: t.point.y - 7))
            v.toolTip = t.reference.titre + "\nClic : ouvrir. Appui long : copier."
            v.setAccessibilityLabel(t.reference.titre)
            v.clic = { [weak self, weak f] in
                guard let f else { return }
                self?.quandClic?(t, f.frame)
            }
            v.appuiLong = { [weak self, weak f] in
                guard let f else { return }
                self?.copier(t, f.frame)
            }
            f.orderFrontRegardless()
        }
        for (f, _) in fenetres.dropFirst(trouvailles.count) { f.orderOut(nil) }
    }
}

/// Met le texte trouvé dans le presse-papiers, selon les réglages de l'onglet « Copiage ».
@MainActor
func deposer(_ c: Contenu) {
    let p = NSPasteboard.general
    p.clearContents()
    guard let citation = c.citation else {
        p.setString(c.titre + "\n\n" + c.corps, forType: .string)
        return
    }
    let d = Copie.reglages(arret: citation.estArret).composer(citation)
    p.setString(d.texte, forType: .string)
    if let h = d.html { p.setString(h, forType: .html) }
    if let n = d.notion { p.setData(n, forType: NSPasteboard.PasteboardType("org.chromium.web-custom-data")) }
}

/// Part de l'écran qu'un encart ne dépasse pas en s'ouvrant. Au-delà, le texte passe à la ligne, puis défile.
enum LimitesEncart {
    static let largeurHabituelle = 0.4, hauteurHabituelle = 0.3
    static let largeurs = 0.25...0.9, hauteurs = 0.2...0.9

    static var largeur: Double {
        get { lire("largeurMaxEncart", largeurHabituelle, largeurs) }
        set { UserDefaults.standard.set(newValue, forKey: "largeurMaxEncart") }
    }
    static var hauteur: Double {
        get { lire("hauteurMaxEncart", hauteurHabituelle, hauteurs) }
        set { UserDefaults.standard.set(newValue, forKey: "hauteurMaxEncart") }
    }
    private static func lire(_ cle: String, _ habituelle: Double, _ bornes: ClosedRange<Double>) -> Double {
        let v = UserDefaults.standard.double(forKey: cle)
        return v > 0 ? min(max(v, bornes.lowerBound), bornes.upperBound) : habituelle
    }
}

/// L'encart en cours, qui se ferme au premier clic ailleurs, et ceux que l'utilisateur a épinglés.
@MainActor
final class Encarts {
    private let creer: () -> Encart
    private var courant: Encart?
    private var epingles: [Encart] = []
    var completer: ((Reference, String) -> Reference?)?
    var citer: ((String, Reference) -> [Reference])?
    var relire: ((String) -> Reference?)?
    var quandEchappe: (() -> Void)?

    init(bibliotheque: Bibliotheque, codes: [CodeConnu]) { creer = { Encart(bibliotheque: bibliotheque, codes: codes) } }

    var nombreEpingles: Int { epingles.count }

    private func nouveau() -> Encart {
        let e = creer()
        e.completer = { [weak self] in self?.completer?($0, $1) }
        e.citer = { [weak self] in self?.citer?($0, $1) ?? [] }
        e.relire = { [weak self] in self?.relire?($0) }
        e.quandRenvoi = { [weak self] r, zone, voisin in self?.montrer(r, pres: zone, voisin: voisin) }
        e.quandEchappe = { [weak self] in self?.quandEchappe?() }
        e.occupes = { [weak self] in self?.epingles.map(\.cadre) ?? [] }
        e.quandEpingle = { [weak self, weak e] in
            guard let self, let e else { return }
            self.epingles.append(e)
            if self.courant === e { self.courant = nil }
        }
        e.quandFermee = { [weak self, weak e] in self?.epingles.removeAll { $0 === e } }
        return e
    }

    func montrer(_ lue: Reference, pres cadre: NSRect, voisin: NSRect? = nil, verifier: (() async -> Reference)? = nil) {
        let e = courant ?? nouveau()
        courant = e
        e.montrer(lue, pres: cadre, voisin: voisin, verifier: verifier)
    }

    /// Les encarts épinglés restent.
    func cacher() { courant?.cacher() }
    func fermerEpingles() { for e in epingles { e.cacher() } }
    /// Un encart épinglé garde la taille qu'il a.
    func changerLimites() { courant?.changerLimites() }
    func changerTranslucidite() { for e in epingles + [courant].compactMap({ $0 }) { e.changerTranslucidite() } }
}

/// L'encart qui montre le texte de l'article ou de l'arrêt.
@MainActor
final class Encart: NSObject, NSWindowDelegate, NSTextViewDelegate, NSTextFieldDelegate {
    private let fenetre: FenetreEncart
    private let titre = NSTextField(wrappingLabelWithString: "")
    private let details = NSTextField(wrappingLabelWithString: "")
    private let phraseManques = NSTextField(labelWithString: "Certaines dispositions liées sont manquantes dans la base locale")
    private let iconeManques = IconeInfo()
    private lazy var ligneManques = NSStackView(views: [phraseManques, iconeManques])
    private let periode = NSTextField(labelWithString: "")
    private let avant = NSButton(title: "", target: nil, action: nil)
    private let apres = NSButton(title: "", target: nil, action: nil)
    private let rang = NSTextField(labelWithString: "")
    private let lignePeriode = NSStackView()
    private let texte = TexteEncart(frame: NSRect(x: 0, y: 0, width: 388, height: 100))
    private let defilement = NSScrollView()
    private let ouvrir = BoutonEncart(title: "", target: nil, action: nil)
    private let copier = BoutonEncart(title: "", target: nil, action: nil)
    private let boutons = NSStackView()
    /// « De quel texte vient cet article ? », affiché quand la mention ne le dit pas.
    private let champSource = NSComboBox()
    private let boutonSource = NSButton(title: "Chercher", target: nil, action: nil)
    private let ligneSource = NSStackView()
    private var enQuestion = false
    /// Quand la source locale ne suffit pas : la référence, à corriger au besoin, puis réessayer sur ce Mac ou chercher sur internet.
    private var internetCache = true {
        didSet { for v in [champInternet, boutonReessayer, boutonInternet] as [NSView] { v.isHidden = internetCache } }
    }
    private let champInternet = NSTextField()
    private let boutonReessayer = NSButton(title: "Réessayer en local", target: nil, action: nil)
    private let boutonInternet = NSButton(title: "", target: nil, action: nil)
    /// Vrai entre une recherche lancée depuis le champ et sa réponse : le clavier revient ensuite au champ, ou au document.
    private var depuisChamp = false
    /// Vrai pendant une recherche : rien à corriger tant que la réponse n'est pas là.
    private var enRecherche = false
    private var aEnvoyer: Reference?
    /// Relit une référence tapée à la main.
    var relire: ((String) -> Reference?)?
    var quandEchappe: (() -> Void)?
    private let poignee = Poignee()
    private let bordures = Bords()
    /// Cadre au moment où l'utilisateur a saisi un bord ; rien le reste du temps.
    private var etirement: (cadre: NSRect, minimum: NSSize)?
    private let epingle = BoutonEncart(title: "", target: nil, action: nil)
    private let comparer = BoutonEncart(title: "", target: nil, action: nil)
    /// Anciens et nouveaux numéros de l'article.
    private let horloge = BoutonEncart(title: "", target: nil, action: nil)
    /// Remonte de l'article à son chapitre, puis à la partie au-dessus.
    private let pyramide = BoutonEncart(title: "", target: nil, action: nil)
    /// L'article d'où l'on est parti, les parties qui le contiennent, de la plus petite à la plus grande, et celle qui est ouverte.
    private var place: (article: Reference, etages: [Etage], etage: Int?)?
    private let outils = NSStackView()
    /// Les deux textes comparés. `contenu` reste l'article ouvert, qu'il soit à droite ou à gauche.
    private struct Confrontation {
        var ecarts: Comparaison
        var titres: (String, String)
        /// Articles d'un autre numéro choisis dans le menu ; vide pour les versions du même article.
        var choisis: [Correspondance] = []
        /// Pages officielles des articles choisis, ouvertes en même temps que celle de l'article.
        var liens: [URL] = []
        /// Version montrée à gauche et dernière qu'on puisse y mettre ; rien si les flèches n'ont pas de sens.
        var rang: (indice: Int, dernier: Int, versions: [VersionArticle])?
    }
    private var ancienne: Confrontation?
    private let choixComparaison = NSPopUpButton(frame: .zero, pullsDown: true)
    /// Largeur de l'encart avant la comparaison, pour la lui rendre ensuite.
    private var largeurSimple: CGFloat?
    /// Place laissée à droite du titre, selon le nombre d'icônes visibles.
    private var reserve: CGFloat { CGFloat([pyramide, horloge, comparer, ouvrir, copier, epingle].filter { !$0.isHidden }.count) * 24 + 2 }
    private var limiteTitre: NSLayoutConstraint!
    private(set) var epinglee = false
    /// L'utilisateur a choisi la place : l'encart ne revient plus près de la mention.
    private var deplacee = false
    var quandEpingle: (() -> Void)?
    var quandFermee: (() -> Void)?
    /// Cadres des encarts épinglés, pour ne pas en couvrir un exactement.
    var occupes: (() -> [NSRect])?
    /// Cadre visible, sans la marge ajoutée pendant un déplacement.
    var cadre: NSRect { fenetre.frame.insetBy(dx: marge, dy: marge) }
    private let racine = NSView()
    private let fond = NSView()
    private var bords: [NSLayoutConstraint] = []
    /// Place vide autour de l'encart, le temps qu'il grossisse sans être coupé par le bord de sa fenêtre.
    private var marge: CGFloat = 0
    /// Coin en haut à gauche au moment de la prise : il reste juste même si le texte arrive et change la hauteur.
    private var origine = NSPoint.zero
    private var saisies = 0
    /// Taille de l'encart tenu, par rapport à sa taille normale.
    private static let prise: CGFloat = 1.03
    /// Complète la référence avec ce que l'utilisateur a tapé, ou renvoie nil si ce n'est pas compris.
    var completer: ((Reference, String) -> Reference?)?
    /// Articles et arrêts cités dans un texte, d'après l'article où ils se trouvent.
    var citer: ((String, Reference) -> [Reference])?
    /// Ouvre l'un d'eux dans un encart voisin.
    var quandRenvoi: ((Reference, NSRect, NSRect) -> Void)?
    private var renvois: [Reference] = []
    private let colonnes = VueComparaison(frame: .zero)
    /// Encart d'où l'on vient : celui-ci s'ouvre à côté.
    private var voisin: NSRect?
    /// Numéros d'une plage d'articles, en haut de l'encart : un clic mène à l'article.
    private let sommaire = DefilementLateral()
    private let numeros = NSStackView()
    /// Place du titre de chaque article dans le texte.
    private var titresGroupe: [NSRange] = []
    private let copierReference = NSButton(title: "Copier la référence", target: nil, action: nil)
    private let hauteurTexte: NSLayoutConstraint
    /// Au moins une ligne de texte, sauf quand l'encart ne fait que demander le code.
    private let texteAuMoins: NSLayoutConstraint
    private let pile = NSStackView()
    /// La question prend toute la largeur ; cachée, elle ne doit pas empêcher l'encart de rétrécir.
    private lazy var largeurSource = ligneSource.widthAnchor.constraint(equalTo: pile.widthAnchor)
    private let largeurFenetre: NSLayoutConstraint
    private let verre: NSView
    private let voile = VueVoile()
    /// Vrai quand c'est l'application, et non l'utilisateur, qui change la taille.
    private var ajustement = false
    private var lien: URL?
    private var contenu: Contenu?
    private var reference: Reference?
    private var ancre = NSRect.zero
    private var moniteur: Any?
    private var demande = 0
    private var internetPermis = false
    private let bibliotheque: Bibliotheque

    init(bibliotheque: Bibliotheque, codes: [CodeConnu]) {
        self.bibliotheque = bibliotheque
        fenetre = FenetreEncart(NSRect(x: 0, y: 0, width: 420, height: 200))
        // Priorités basses : elles donnent la taille de départ, mais cèdent quand on étire la fenêtre.
        hauteurTexte = defilement.heightAnchor.constraint(equalToConstant: 60)
        hauteurTexte.priority = NSLayoutConstraint.Priority(250)
        texteAuMoins = defilement.heightAnchor.constraint(greaterThanOrEqualToConstant: 24)
        verre = Verre.installer(dans: fenetre)
        largeurFenetre = fond.widthAnchor.constraint(equalToConstant: 420)
        largeurFenetre.priority = NSLayoutConstraint.Priority(490)
        super.init()
        fenetre.styleMask.insert(.resizable)
        // Déplacer l'encart, l'étirer ou cliquer sur une icône laisse le clavier au texte que l'utilisateur écrit.
        fenetre.becomesKeyOnlyIfNeeded = true
        fenetre.contentMinSize = NSSize(width: 300, height: 96)
        fenetre.delegate = self
        fenetre.level = .encart
        fenetre.echappement = { [weak self] in
            guard let self else { return }
            let seul = self.epinglee
            self.cacher()
            if !seul { self.quandEchappe?() }
        }

        fenetre.contentView = racine
        fond.wantsLayer = true
        fond.translatesAutoresizingMaskIntoConstraints = false
        racine.addSubview(fond)
        bords = [fond.leadingAnchor.constraint(equalTo: racine.leadingAnchor), racine.trailingAnchor.constraint(equalTo: fond.trailingAnchor),
                 fond.topAnchor.constraint(equalTo: racine.topAnchor), racine.bottomAnchor.constraint(equalTo: fond.bottomAnchor)]
        NSLayoutConstraint.activate(bords)
        poignee.saisir = { [weak self] in self?.soulever() }
        poignee.glisser = { [weak self] d in
            guard let self else { return }
            // Déplacer un encart, c'est vouloir le garder. Un simple clic qui tremble ne compte pas.
            if !self.epinglee {
                guard hypot(d.width, d.height) > 3 else { return }
                self.epingler()
            }
            self.fenetre.setFrameTopLeftPoint(NSPoint(x: self.origine.x + d.width, y: self.origine.y + d.height))
        }
        poignee.lacher = { [weak self] in self?.reposer() }
        for v in [verre, voile] as [NSView] {
            v.translatesAutoresizingMaskIntoConstraints = false
            fond.addSubview(v)
            NSLayoutConstraint.activate([
                v.leadingAnchor.constraint(equalTo: fond.leadingAnchor), v.trailingAnchor.constraint(equalTo: fond.trailingAnchor),
                v.topAnchor.constraint(equalTo: fond.topAnchor), v.bottomAnchor.constraint(equalTo: fond.bottomAnchor),
            ])
        }

        titre.font = .boldSystemFont(ofSize: 15)
        // Sélectionnable, un titre perd ses deux tailles de texte dès que l'encart reçoit le clavier.
        titre.isSelectable = false
        details.isSelectable = false
        fenetre.initialFirstResponder = texte
        details.font = .systemFont(ofSize: 11)
        details.textColor = .secondaryLabelColor
        phraseManques.font = .systemFont(ofSize: 11)
        phraseManques.textColor = .secondaryLabelColor
        iconeManques.image = NSImage(systemSymbolName: "info.circle", accessibilityDescription: "Voir les dispositions manquantes")?.withSymbolConfiguration(.init(pointSize: 11, weight: .regular))
        iconeManques.contentTintColor = .secondaryLabelColor
        ligneManques.spacing = 4
        ligneManques.isHidden = true
        periode.font = .systemFont(ofSize: 11)
        periode.textColor = .secondaryLabelColor
        periode.lineBreakMode = .byTruncatingTail
        periode.setContentCompressionResistancePriority(NSLayoutConstraint.Priority(200), for: .horizontal)
        rang.font = .systemFont(ofSize: 11)
        rang.textColor = .secondaryLabelColor
        for (b, symbole, nom, action) in [(avant, "chevron.left", "Version précédente", #selector(versionAvant)),
                                          (apres, "chevron.right", "Version suivante", #selector(versionApres))] {
            b.image = NSImage(systemSymbolName: symbole, accessibilityDescription: nom)
            b.isBordered = false
            b.toolTip = nom
            b.target = self
            b.action = action
        }
        choixComparaison.controlSize = .small
        choixComparaison.font = .systemFont(ofSize: 11)
        choixComparaison.target = self
        choixComparaison.action = #selector(choisirComparaison)
        choixComparaison.isHidden = true
        for v in [periode, choixComparaison, avant, rang, apres] as [NSView] { lignePeriode.addArrangedSubview(v) }
        lignePeriode.spacing = 6
        lignePeriode.setHuggingPriority(.required, for: .vertical)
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
        texte.delegate = self
        // Chaque lien garde sa couleur : en comparaison, le rouge et le vert doivent rester visibles.
        texte.linkTextAttributes = [.cursor: NSCursor.pointingHand]
        for v in [colonnes.gauche, colonnes.droite] { v.delegate = self }
        defilement.documentView = texte
        defilement.drawsBackground = false
        defilement.hasVerticalScroller = true
        defilement.autohidesScrollers = true

        copierReference.target = self
        copierReference.action = #selector(copierSeule)
        copierReference.bezelStyle = .rounded
        // Une seule ligne de boutons, tout en bas.
        for b in [boutonReessayer, boutonInternet, copierReference] { boutons.addArrangedSubview(b) }
        boutons.spacing = 8
        champSource.addItems(withObjectValues: ["Constitution"] + codes.map(\.nom) + Traite.codes.map(\.nom) + BaseActes.principaux.map(\.nom))
        champSource.completes = true
        champSource.numberOfVisibleItems = 12
        champSource.placeholderString = "code civil, cciv, loi n° 85-677…"
        // Entrée ou un choix dans la liste lancent la recherche, pas un simple clic ailleurs.
        champSource.cell?.sendsActionOnEndEditing = false
        // 250 points au départ, puis le champ suit la largeur de l'encart.
        let largeurChamp = champSource.widthAnchor.constraint(equalToConstant: 250)
        largeurChamp.priority = NSLayoutConstraint.Priority(100)
        champSource.setContentHuggingPriority(NSLayoutConstraint.Priority(1), for: .horizontal)
        champSource.setContentCompressionResistancePriority(NSLayoutConstraint.Priority(90), for: .horizontal)
        boutonSource.setContentHuggingPriority(.required, for: .horizontal)
        NSLayoutConstraint.activate([largeurChamp, champSource.widthAnchor.constraint(greaterThanOrEqualToConstant: 170)])
        for c in [champSource, boutonSource] as [NSControl] {
            c.target = self
            c.action = #selector(donnerSource)
        }
        for v in [champSource, boutonSource] as [NSView] { ligneSource.addArrangedSubview(v) }
        ligneSource.spacing = 8
        ligneSource.isHidden = true
        ligneSource.setHuggingPriority(.required, for: .vertical)
        champInternet.placeholderString = "art. 1240 C. civ., Com., 8 mars 2017…"
        champInternet.toolTip = "Corrige la référence avant de l'envoyer"
        champInternet.delegate = self
        // Le cadre du champ actif prendrait la couleur du système.
        champInternet.focusRingType = .none
        champSource.focusRingType = .none
        champInternet.cell?.sendsActionOnEndEditing = false
        champInternet.cell?.isScrollable = true
        for (c, action) in [(champInternet, #selector(reessayer)), (boutonReessayer, #selector(reessayer)), (boutonInternet, #selector(chercherSurInternet))] as [(NSControl, Selector)] {
            c.target = self
            c.action = action
        }
        for b in [boutonReessayer, boutonInternet] { b.bezelStyle = .rounded }
        // Dans un encart étroit, c'est le nom du site qui se coupe.
        boutonInternet.setContentCompressionResistancePriority(.defaultLow, for: .horizontal)
        boutonInternet.cell?.lineBreakMode = .byTruncatingTail
        internetCache = true
        numeros.spacing = 4
        numeros.translatesAutoresizingMaskIntoConstraints = false
        sommaire.documentView = numeros
        sommaire.drawsBackground = false
        sommaire.isHidden = true
        NSLayoutConstraint.activate([
            numeros.leadingAnchor.constraint(equalTo: sommaire.contentView.leadingAnchor), numeros.topAnchor.constraint(equalTo: sommaire.contentView.topAnchor),
            sommaire.heightAnchor.constraint(equalToConstant: Self.hautSommaire),
        ])
        for v in [titre, lignePeriode, details, ligneManques, sommaire, ligneSource, defilement, champInternet, boutons] as [NSView] { pile.addArrangedSubview(v) }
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
            defilement.widthAnchor.constraint(equalTo: pile.widthAnchor), champInternet.widthAnchor.constraint(equalTo: pile.widthAnchor), champInternet.heightAnchor.constraint(equalTo: boutonReessayer.heightAnchor), sommaire.widthAnchor.constraint(equalTo: pile.widthAnchor),
            texteAuMoins,
            hauteurTexte, largeurFenetre,
        ])
        for (b, action) in [(epingle, #selector(cliquerEpingle)), (comparer, #selector(basculerComparaison)), (horloge, #selector(ouvrirCorrespondances)), (pyramide, #selector(monter)),
                            (ouvrir, #selector(ouvrirLien)), (copier, #selector(copierTexte))] {
            b.isBordered = false
            b.target = self
            b.action = action
        }
        ouvrir.image = NSImage(systemSymbolName: "globe", accessibilityDescription: "Ouvrir la source")
        ouvrir.contentTintColor = .secondaryLabelColor
        horloge.image = NSImage(systemSymbolName: "clock", accessibilityDescription: "Ancien numéro")
        horloge.contentTintColor = .secondaryLabelColor
        horloge.isHidden = true
        pyramide.image = Self.dessinPyramide(0)
        pyramide.isHidden = true
        for b in [pyramide, horloge, comparer, ouvrir, copier, epingle] { outils.addArrangedSubview(b) }
        outils.spacing = 0
        for v in [poignee, outils] as [NSView] {
            v.translatesAutoresizingMaskIntoConstraints = false
            fond.addSubview(v)
        }
        NSLayoutConstraint.activate([
            poignee.leadingAnchor.constraint(equalTo: fond.leadingAnchor), poignee.trailingAnchor.constraint(equalTo: fond.trailingAnchor),
            poignee.topAnchor.constraint(equalTo: fond.topAnchor), poignee.bottomAnchor.constraint(equalTo: titre.bottomAnchor, constant: 4),
            outils.trailingAnchor.constraint(equalTo: fond.trailingAnchor, constant: -10), outils.topAnchor.constraint(equalTo: fond.topAnchor, constant: 10),
        ])
        for b in [epingle, pyramide, horloge, comparer, ouvrir, copier] {
            b.widthAnchor.constraint(equalToConstant: 24).isActive = true
            b.heightAnchor.constraint(equalToConstant: 24).isActive = true
        }
        // En dernier, donc au-dessus de tout : seul le bord réagit.
        bordures.translatesAutoresizingMaskIntoConstraints = false
        fond.addSubview(bordures)
        (bordures.poignee, bordures.icones) = (poignee, outils)
        _ = NSCursor.permettreEnArrierePlan
        NSLayoutConstraint.activate([
            bordures.leadingAnchor.constraint(equalTo: fond.leadingAnchor), bordures.trailingAnchor.constraint(equalTo: fond.trailingAnchor),
            bordures.topAnchor.constraint(equalTo: fond.topAnchor), bordures.bottomAnchor.constraint(equalTo: fond.bottomAnchor),
        ])
        bordures.saisir = { [weak self] in
            guard let self else { return }
            self.retirerMarge()
            // Le titre et les précisions gardent leur place : seul le texte peut se réduire, jusqu'à une ligne.
            let mini = self.fenetre.contentMinSize, fixe = self.cadre.height - self.defilement.frame.height
            self.etirement = (self.cadre, NSSize(width: mini.width, height: min(self.cadre.height, max(mini.height, fixe + self.texteAuMoins.constant))))
        }
        bordures.etirer = { [weak self] cotes, d in
            guard let self, let depart = self.etirement else { return }
            let ecran = (self.fenetre.screen ?? NSScreen.main)?.visibleFrame ?? depart.cadre
            self.poser(Bords.etire(depart.cadre, cotes, d, minimum: depart.minimum, ecran: ecran.union(depart.cadre)))
        }
        bordures.lacher = { [weak self] in self?.etirement = nil }
        limiteTitre = titre.widthAnchor.constraint(lessThanOrEqualTo: pile.widthAnchor, constant: -reserve)
        limiteTitre.isActive = true
        montrerCopie(false)
        montrerEpingle()
    }

    /// Même sur un petit écran, quelques lignes de texte restent visibles.
    private static let texteMinimum: CGFloat = 90
    /// Taille donnée à la main à cet encart ; elle vaut tant qu'il reste ouvert.
    private var etiree: (largeur: CGFloat, hauteurTexte: CGFloat)?
    /// Bouton à garder sous la souris quand le contenu change, avec sa place à l'écran.
    private var ancrage: (bouton: NSView, x: CGFloat, haut: CGFloat)?

    /// Dernière taille choisie en étirant une comparaison, reprise à chaque fois : deux colonnes demandent plus de place.
    private var tailleComparaison: (largeur: CGFloat, hauteurTexte: CGFloat) {
        let d = UserDefaults.standard
        let l = d.double(forKey: "largeurComparaison"), h = d.double(forKey: "hauteurComparaison")
        return (l > 0 ? l : 780, h > 0 ? h : 440)
    }

    /// Largeur qui montre le titre, les icônes et le texte sans retour à la ligne, si possible.
    private func largeurNaturelle(_ maximum: CGFloat, titre limite: CGFloat) -> CGFloat {
        var l: CGFloat = 0
        if !lignePeriode.isHidden { l = max(l, lignePeriode.fittingSize.width) }
        if !ligneSource.isHidden { l = max(l, ligneSource.fittingSize.width) }
        if !ligneManques.isHidden { l = max(l, ligneManques.fittingSize.width) }
        if !internetCache { l = max(l, min(420, maximum - 32)) }
        if !boutons.isHidden { l = max(l, boutons.fittingSize.width) }
        if !sommaire.isHidden { l = max(l, numeros.fittingSize.width) }
        // Une longue précision passe à la ligne plutôt que d'élargir un article court.
        if !details.isHidden { l = max(l, min(420, ceil(details.attributedStringValue.size().width) + 6)) }
        l = max(l, mesurer(maximum - 32).largeur)
        // Le titre tient toujours sur une ligne, quitte à dépasser un peu : seul un titre démesuré est coupé.
        let entete = min(ceil(titre.attributedStringValue.size().width) + 6 + reserve + 32, limite)
        return max(fenetre.contentMinSize.width, min(maximum, l + 32), entete)
    }

    private static func aUnTableau(_ t: NSAttributedString) -> Bool {
        var oui = false
        t.enumerateAttribute(.paragraphStyle, in: NSRange(location: 0, length: t.length)) { v, _, stop in
            if (v as? NSParagraphStyle)?.textBlocks.isEmpty == false { oui = true; stop.pointee = true }
        }
        return oui
    }

    /// Place que prend le texte dans cette largeur : sa ligne la plus longue et sa hauteur. Mesuré à part : dans l'encart, macOS ramène
    /// le texte à la largeur du moment, qui n'est pas encore la bonne.
    private func mesurer(_ largeur: CGFloat) -> (largeur: CGFloat, hauteur: CGFloat) {
        let contenu = NSTextStorage(attributedString: texte.textStorage ?? NSAttributedString(string: ""))
        let gestion = NSLayoutManager(), conteneur = NSTextContainer(size: NSSize(width: largeur, height: 10_000_000))
        conteneur.lineFragmentPadding = 0
        gestion.addTextContainer(conteneur)
        contenu.addLayoutManager(gestion)
        gestion.ensureLayout(for: conteneur)
        var longue: CGFloat = 0
        gestion.enumerateLineFragments(forGlyphRange: gestion.glyphRange(for: conteneur)) { _, utile, _, _, _ in longue = max(longue, utile.width) }
        // Un tableau prend toute la largeur permise.
        if Self.aUnTableau(contenu) { longue = largeur - 2 }
        // Le contenu doit rester en vie jusqu'ici : la mise en page ne le retient pas.
        return withExtendedLifetime(contenu) { (ceil(longue) + 2, max(24, ceil(gestion.usedRect(for: conteneur).height) + 8)) }
    }

    func windowDidResize(_ notification: Notification) {
        guard !ajustement else { return }
        adapterLargeur(cadre.width)
        fenetre.contentView?.layoutSubtreeIfNeeded()
        guard fenetre.inLiveResize || etirement != nil else { return }
        defilement.hasVerticalScroller = true
        guard ancienne != nil else { return etiree = (cadre.width, defilement.frame.height) }
        UserDefaults.standard.set(Double(cadre.width), forKey: "largeurComparaison")
        UserDefaults.standard.set(Double(defilement.frame.height), forKey: "hauteurComparaison")
    }

    private func adapterLargeur(_ l: CGFloat) {
        largeurFenetre.constant = l
        titre.preferredMaxLayoutWidth = l - 32 - reserve
        limiteTitre.constant = -reserve
        details.preferredMaxLayoutWidth = l - 32
    }

    func montrer(_ lue: Reference, pres cadre: NSRect, voisin: NSRect? = nil, verifier: (() async -> Reference)? = nil) {
        retirerMarge()
        ancre = cadre
        self.voisin = voisin
        deplacee = false
        etiree = nil
        ancrage = nil
        surveillerClics()
        // Une réponse locale arrive presque aussitôt : l'encart attend un instant pour s'ouvrir directement à sa taille.
        fenetre.alphaValue = 0
        charger(lue, verifier: verifier)
        fenetre.orderFrontRegardless()
        Task { [weak self] in
            try? await Task.sleep(nanoseconds: 200_000_000)
            self?.fenetre.alphaValue = 1
        }
    }

    // MARK: Déplacement

    private func poser(_ visible: NSRect) { fenetre.setFrame(visible.insetBy(dx: -marge, dy: -marge), display: true) }

    private func reglerMarge(_ m: CGFloat) {
        guard m != marge else { return }
        let visible = cadre
        ajustement = true
        CATransaction.begin()
        CATransaction.setDisableActions(true)
        marge = m
        for b in bords { b.constant = m }
        poser(visible)
        racine.layoutSubtreeIfNeeded()
        CATransaction.commit()
        ajustement = false
    }

    private func retirerMarge() {
        saisies += 1
        fond.layer?.removeAllAnimations()
        reglerMarge(0)
    }

    /// Agrandissement autour du centre, quel que soit le point d'ancrage choisi par AppKit.
    private func echelle(_ x: CGFloat, _ y: CGFloat, angle: CGFloat = 0, decalage: CGSize = .zero) -> CATransform3D {
        guard let c = fond.layer else { return CATransform3DIdentity }
        let centre = CGPoint(x: (0.5 - c.anchorPoint.x) * c.bounds.width, y: (0.5 - c.anchorPoint.y) * c.bounds.height)
        var t = CATransform3DIdentity
        (t.m11, t.m12) = (x * cos(angle), x * sin(angle))
        (t.m21, t.m22) = (-y * sin(angle), y * cos(angle))
        t.m41 = centre.x - (centre.x * t.m11 + centre.y * t.m21) + decalage.width
        t.m42 = centre.y - (centre.x * t.m12 + centre.y * t.m22) + decalage.height
        return t
    }

    /// Tant qu'il est tenu, l'encart tremble : il ne peut pas rester en l'air.
    private func trembler() {
        guard let c = fond.layer else { return }
        // Même amplitude au bord, environ un point et demi, quelle que soit la taille de l'encart.
        let angle = min(0.009, 1.5 / max(1, max(c.bounds.width, c.bounds.height) / 2))
        // Suite irrégulière : un va-et-vient parfait aurait l'air mécanique.
        let pas: [(a: CGFloat, x: CGFloat, y: CGFloat)] = [(0, 0, 0), (1, 0.4, -0.3), (-0.8, -0.5, 0.2), (0.7, 0.2, 0.5), (-1, -0.3, -0.4), (0.9, 0.5, 0.3), (-0.6, -0.4, 0.4), (0.8, 0.1, -0.5), (0, 0, 0)]
        let a = CAKeyframeAnimation(keyPath: "transform")
        a.values = pas.map { NSValue(caTransform3D: echelle(Self.prise, Self.prise, angle: $0.a * angle, decalage: CGSize(width: $0.x, height: $0.y))) }
        a.calculationMode = .cubic
        a.duration = 0.6
        a.repeatCount = .infinity
        c.add(a, forKey: "relief")
    }

    private func animer(_ etapes: [(x: CGFloat, y: CGFloat)], instants: [Double], duree: Double, fin: (() -> Void)? = nil) {
        guard let c = fond.layer else { return }
        // Repris en plein mouvement, l'encart repart de la taille qu'il a à cet instant.
        let actuel = c.presentation()?.transform ?? CATransform3DIdentity
        let a = CAKeyframeAnimation(keyPath: "transform")
        a.values = ([actuel] + etapes.map { echelle($0.x, $0.y) }).map { NSValue(caTransform3D: $0) }
        a.keyTimes = ([0] + instants).map { NSNumber(value: $0) }
        a.timingFunctions = etapes.map { _ in CAMediaTimingFunction(name: .easeInEaseOut) }
        a.duration = duree
        a.fillMode = .forwards
        a.isRemovedOnCompletion = false
        saisies += 1
        let ce = saisies
        CATransaction.begin()
        CATransaction.setCompletionBlock { MainActor.assumeIsolated { [weak self] in if self?.saisies == ce { fin?() } } }
        c.add(a, forKey: "relief")
        CATransaction.commit()
    }

    private var sobre: Bool { NSWorkspace.shared.accessibilityDisplayShouldReduceMotion }

    /// Attrapé, l'encart grossit un peu, comme s'il se rapprochait.
    private func soulever() {
        if !sobre {
            reglerMarge((max(cadre.width, cadre.height) * 0.02).rounded(.up) + 4)
            animer([(Self.prise, Self.prise)], instants: [1], duree: 0.14) { [weak self] in self?.trembler() }
        }
        origine = NSPoint(x: fenetre.frame.minX, y: fenetre.frame.maxY)
    }

    /// Lâché, il s'écrase en s'étalant, rebondit à peine, puis reprend sa forme.
    private func reposer() {
        guard marge > 0 else { return }
        animer([(1.016, 0.968), (0.993, 1.01), (1, 1)], instants: [0.4, 0.72, 1], duree: 0.36) { [weak self] in self?.retirerMarge() }
    }

    /// Un clic ailleurs ferme l'encart, sauf s'il est épinglé.
    private func surveillerClics() {
        guard moniteur == nil, !epinglee else { return }
        moniteur = NSEvent.addGlobalMonitorForEvents(matching: [.leftMouseDown, .rightMouseDown]) { [weak self] _ in
            Task { @MainActor in if self?.epinglee == false { self?.cacher() } }
        }
    }

    private func arreterClics() {
        if let m = moniteur { NSEvent.removeMonitor(m) }
        moniteur = nil
    }

    private func montrerEpingle() {
        epingle.image = NSImage(systemSymbolName: epinglee ? "xmark" : "pin", accessibilityDescription: epinglee ? "Fermer" : "Épingler")
        epingle.contentTintColor = .secondaryLabelColor
        epingle.toolTip = epinglee ? "Fermer" : "Garder cet encart au premier plan"
    }

    private func montrerCopie(_ faite: Bool) {
        copier.image = NSImage(systemSymbolName: faite ? "checkmark" : "square.on.square", accessibilityDescription: faite ? "Copié" : "Copier")
        copier.contentTintColor = .secondaryLabelColor
    }

    private func epingler() {
        guard !epinglee else { return }
        epinglee = true
        arreterClics()
        montrerEpingle()
        quandEpingle?()
    }

    /// Épingle, puis croix : un encart épinglé qu'on ne veut plus garder n'a plus qu'à disparaître.
    @objc private func cliquerEpingle() { epinglee ? cacher() : epingler() }

    /// Déplacé à la main, ou par l'application quand `ajustement` est vrai.
    func windowDidMove(_ notification: Notification) { if !ajustement { deplacee = true } }

    /// `internet` : l'utilisateur a cliqué sur « Chercher sur internet ». L'accord vaut pour cette référence, pas pour les suivantes.
    private func charger(_ lue: Reference, internet: Bool = false, verifier: (() async -> Reference)? = nil) {
        demande += 1
        internetPermis = internet
        enRecherche = true
        depuisChamp = false
        let numero = demande
        enQuestion = false
        ancienne = nil
        largeurSimple = nil
        remplir(Contenu(titre: lue.titre, corps: internet ? "Recherche sur internet en cours… (30 secondes au plus)" : "Recherche en cours…"), lue)
        Task {
            let r = await verifier?() ?? lue
            if r.estArticle, r.code == nil {
                if numero == demande && fenetre.isVisible {
                    enRecherche = false
                    demanderSource(r)
                }
                return
            }
            var c: Contenu
            do { c = try await bibliotheque.chercher(r, internet: internet) } catch {
                c = Contenu(titre: r.titre, corps: "La recherche a échoué : \(error.localizedDescription).",
                            lien: Bibliotheque.siteOfficiel(r).lien, nomLien: Bibliotheque.siteOfficiel(r).nom)
                // Réseau coupé après un clic : le cadre reste, pour réessayer.
                c.internet = internet
            }
            // Un arrêt introuvable dans les bases l'est souvent aussi sur les sites officiels : le web a plus de chances.
            if !r.estArticle, !c.trouve, (c.candidats ?? []).isEmpty { (c.lien, c.nomLien) = (Bibliotheque.rechercheWeb(r), "Chercher sur Google") }
            if numero == demande && fenetre.isVisible {
                enRecherche = false
                remplir(c, r)
                fenetre.alphaValue = 1
                if depuisChamp {
                    depuisChamp = false
                    // Toujours introuvable : on peut corriger encore. Trouvé : le clavier revient au document.
                    if internetCache || c.trouve || !(c.candidats ?? []).isEmpty { fenetre.rendreClavier() } else if fenetre.isKeyWindow { champInternet.selectText(nil) }
                }
            }
        }
    }

    /// Texte introuvable, liste d'arrêts possibles ou résultat peu sûr : la référence peut avoir été mal lue, on doit pouvoir la corriger.
    private func montrerInternet(_ c: Contenu, _ r: Reference) {
        internetCache = c.trouve && c.internet != true || !(c.groupe ?? []).isEmpty || enRecherche || ancienne != nil || enQuestion
        guard !internetCache else { return }
        champInternet.stringValue = r.titre
        lireChamp()
    }

    private func lireChamp() {
        guard let r = reference else { return }
        let saisie = champInternet.stringValue.trimmingCharacters(in: .whitespacesAndNewlines)
        var lue = saisie == r.titre ? r : relire?(saisie)
        // Corrigée, la référence garde le texte qui l'entoure : il départage les résultats, sur ce Mac.
        if lue?.estArticle == false { lue?.voisinage = r.voisinage }
        aEnvoyer = lue
        let sources = lue.map(Bibliotheque.sourcesInternet) ?? []
        // Une référence illisible se voit à son texte grisé et aux boutons éteints.
        champInternet.textColor = lue == nil ? .secondaryLabelColor : .labelColor
        boutonReessayer.isEnabled = lue != nil
        boutonInternet.isEnabled = !sources.isEmpty
        boutonInternet.title = "Chercher sur internet" + (sources.isEmpty ? "" : " (\(sources.joined(separator: ", ")))")
        boutonInternet.toolTip = "Seule la référence est envoyée, jamais le texte de ton document"
    }

    func controlTextDidChange(_ n: Notification) { if n.object as? NSTextField === champInternet { lireChamp() } }

    /// Entrée dans le champ ou « Réessayer en local » : la référence corrigée, sur ce Mac seulement.
    @objc private func reessayer() { relancer(internet: false) }

    @objc private func chercherSurInternet() { relancer(internet: true) }

    private func relancer(internet: Bool) {
        guard !internetCache, let lue = aEnvoyer else { return NSSound.beep() }
        charger(lue, internet: internet)
        depuisChamp = true
    }

    private func demanderSource(_ r: Reference) {
        fenetre.alphaValue = 1
        enQuestion = true
        remplir(Contenu(titre: r.titre, details: ["De quel texte vient cet article ?"], corps: ""), r)
        // La dernière réponse est proposée : dans un même cours, c'est souvent la même.
        champSource.stringValue = UserDefaults.standard.string(forKey: "derniereSource") ?? ""
        fenetre.makeKey()
        champSource.selectText(nil)
    }

    @objc private func donnerSource() {
        guard enQuestion, let r = reference else { return }
        // Juste après un choix dans la liste, le champ peut encore contenir l'ancien texte.
        let i = champSource.indexOfSelectedItem
        let saisie = (champSource.stringValue.isEmpty && i >= 0 ? champSource.itemObjectValue(at: i) as? String ?? "" : champSource.stringValue).trimmingCharacters(in: .whitespaces)
        guard !saisie.isEmpty else { return }
        guard let complete = completer?(r, saisie) else {
            remplir(Contenu(titre: r.titre, details: ["Je ne reconnais pas « \(saisie) ». Essaie avec le nom du code, une abréviation (cciv, cpc…) ou une loi (loi n° 85-677)."], corps: ""), r)
            return
        }
        UserDefaults.standard.set(saisie, forKey: "derniereSource")
        charger(complete)
        // Le clavier n'était pris que pour la réponse. Au tour suivant : la touche Entrée est encore en cours de traitement.
        Task { @MainActor [weak self] in
            guard let self, !self.enQuestion else { return }
            self.fenetre.rendreClavier()
        }
    }

    private static let police = NSFont(name: "Times New Roman", size: 15) ?? NSFont.systemFont(ofSize: 14)
    private static let normal: [NSAttributedString.Key: Any] = [.font: police, .foregroundColor: NSColor.labelColor]
    private static let petit: [NSAttributedString.Key: Any] = [.font: NSFont.systemFont(ofSize: 11), .foregroundColor: NSColor.secondaryLabelColor]

    /// Une liste à choisir si l'arrêt n'est pas trouvé ; sinon l'arrêt, avec un lien vers les autres.
    private func avecCandidats(_ c: Contenu, _ l: [Candidat]) -> NSAttributedString {
        let t = NSMutableAttributedString(string: "")
        func ajouter(_ s: String, _ a: [NSAttributedString.Key: Any]) { t.append(NSAttributedString(string: s, attributes: a)) }
        if c.trouve {
            ajouter("Pas le bon \(reference?.estArticle == true ? "texte" : "arrêt") ? Voir \(l.count == 1 ? "l'autre" : "les \(l.count) autres")\(l.first?.titre == nil || c.memeAffaire != true ? " de ce jour" : " de la même affaire")", [.font: NSFont.systemFont(ofSize: 12), .link: "autres", .foregroundColor: NSColor.labelColor, .underlineStyle: NSUnderlineStyle.single.rawValue])
            ajouter("\n\n" + c.corps, Self.normal)
            return t
        }
        for (i, x) in l.enumerated() {
            ajouter((i > 0 ? "\n\n" : ""), Self.normal)
            ajouter(x.titre ?? "n° \(x.numero)", [.font: NSFont.boldSystemFont(ofSize: 13), .link: "choix:\(x.numero)", .foregroundColor: NSColor.labelColor, .underlineStyle: NSUnderlineStyle.single.rawValue])
            ajouter("  \(x.publication)\n", Self.petit)
            if !x.themes.isEmpty { ajouter(x.themes.prefix(5).joined(separator: ", ") + "\n", Self.petit) }
            ajouter(x.resume.isEmpty ? "Pas de résumé." : x.resume, Self.normal)
        }
        return t
    }

    // MARK: Plage d'articles

    private static let hautSommaire: CGFloat = 26

    /// Les articles à la suite, chacun sous son numéro ; un clic sur le numéro ouvre l'article seul.
    private func avecGroupe(_ g: [ArticleGroupe], _ suite: String?, _ r: Reference) -> NSAttributedString {
        let t = NSMutableAttributedString(string: "")
        titresGroupe = []
        let large = g.flatMap { $0.sousTitres ?? [] }.map(\.niveau).min() ?? 1
        for (i, a) in g.enumerated() {
            if i > 0 { t.append(NSAttributedString(string: "\n\n", attributes: Self.normal)) }
            let nom = "\(r.mot) \(r.seul(a.numero).numeroLisible)", depart = t.length
            for s in a.sousTitres ?? [] {
                let centre = NSMutableParagraphStyle()
                centre.alignment = .center
                centre.paragraphSpacing = 6
                // Le plus large des titres affichés est le plus grand.
                let taille = max(12, 15 - CGFloat(s.niveau - large))
                t.append(NSAttributedString(string: s.texte + "\n", attributes: [.font: NSFont.systemFont(ofSize: taille, weight: .semibold), .foregroundColor: NSColor.secondaryLabelColor,
                                                                               .paragraphStyle: centre]))
            }
            // Aller à un article montre aussi les titres qui le précèdent.
            titresGroupe.append(NSRange(location: depart, length: t.length - depart + (nom as NSString).length))
            t.append(NSAttributedString(string: nom, attributes: [.font: NSFont.boldSystemFont(ofSize: 13), .foregroundColor: NSColor.labelColor, .link: "renvoi:\(i)",
                                                                  .toolTip: "Ouvrir seul", .underlineStyle: NSUnderlineStyle.single.rawValue]))
            t.append(Tableaux.misEnForme("\n" + a.texte, Self.normal))
        }
        if let suite { t.append(NSAttributedString(string: "\n\n" + suite, attributes: [.font: NSFont.systemFont(ofSize: 12), .link: "suite", .foregroundColor: NSColor.labelColor, .underlineStyle: NSUnderlineStyle.single.rawValue])) }
        return t
    }

    private func remplirSommaire(_ g: [ArticleGroupe], _ r: Reference) {
        for v in numeros.arrangedSubviews { v.removeFromSuperview() }
        for (i, a) in g.enumerated() {
            let b = BoutonEncart(title: r.seul(a.numero).numeroLisible, target: self, action: #selector(allerArticle))
            b.bezelStyle = .rounded
            b.controlSize = .small
            b.tag = i
            numeros.addArrangedSubview(b)
        }
    }

    /// L'horloge ouvre l'ancien article à côté ; s'il y en a plusieurs, elle demande lequel.
    @objc private func ouvrirCorrespondances() {
        guard let l = contenu?.correspondances, !l.isEmpty else { return }
        if l.count == 1 { return ouvrirCorrespondance(l[0]) }
        let menu = NSMenu()
        for (i, x) in l.enumerated() {
            let m = NSMenuItem(title: x.phrase, action: #selector(choisirCorrespondance), keyEquivalent: "")
            m.target = self
            m.tag = i
            m.toolTip = reference.map { x.explication($0.numeroLisible) }
            menu.addItem(m)
        }
        _ = menu.popUp(positioning: nil, at: NSPoint(x: 0, y: horloge.isFlipped ? horloge.bounds.maxY + 4 : -4), in: horloge)
    }

    @objc private func choisirCorrespondance(_ m: NSMenuItem) {
        guard let l = contenu?.correspondances, l.indices.contains(m.tag) else { return }
        ouvrirCorrespondance(l[m.tag])
    }

    private func ouvrirCorrespondance(_ x: Correspondance) {
        guard let r = reference else { return }
        let zone = fenetre.convertToScreen(horloge.convert(horloge.bounds, to: nil))
        epingler()
        quandRenvoi?(x.reference(depuis: r, .habituelle), zone, cadre)
    }

    /// Amène l'article en haut de la zone de texte.
    @objc private func allerArticle(_ b: NSButton) {
        aller(b.tag)
    }

    private func aller(_ i: Int) {
        guard titresGroupe.indices.contains(i), let g = texte.layoutManager, let c = texte.textContainer else { return }
        g.ensureLayout(for: c)
        let glyphes = g.glyphRange(forCharacterRange: titresGroupe[i], actualCharacterRange: nil)
        let y = g.boundingRect(forGlyphRange: glyphes, in: c).minY + texte.textContainerInset.height
        texte.scroll(NSPoint(x: 0, y: max(0, min(y, texte.frame.height - defilement.contentSize.height))))
    }

    // MARK: Plan du code

    /// `rempli` : de 0, sur l'article, à 1, tout en haut du plan. La pyramide se remplit par le bas à mesure qu'on remonte.
    private static func dessinPyramide(_ rempli: CGFloat) -> NSImage {
        let i = NSImage(size: NSSize(width: 16, height: 14), flipped: false) { _ in
            let p = NSBezierPath()
            p.lineWidth = 1.2
            p.lineJoinStyle = .round
            p.move(to: NSPoint(x: 8, y: 13))
            p.line(to: NSPoint(x: 1, y: 1.5))
            p.line(to: NSPoint(x: 15, y: 1.5))
            p.close()
            for (y, x) in [(5.3, 3.3), (9.1, 5.6)] {
                p.move(to: NSPoint(x: x, y: y))
                p.line(to: NSPoint(x: 16 - x, y: y))
            }
            // Image modèle : la teinte du bouton fait le gris, l'opacité distingue le trait du remplissage.
            NSColor.black.withAlphaComponent(rempli > 0 ? 0.5 : 1).setStroke()
            p.stroke()
            if rempli > 0 {
                NSBezierPath(rect: NSRect(x: 0, y: 0, width: 16, height: 1.5 + 11.5 * rempli)).addClip()
                let plein = NSBezierPath()
                plein.move(to: NSPoint(x: 8, y: 13))
                plein.line(to: NSPoint(x: 1, y: 1.5))
                plein.line(to: NSPoint(x: 15, y: 1.5))
                plein.close()
                NSColor.black.withAlphaComponent(0.6).setFill()
                plein.fill()
            }
            return true
        }
        i.isTemplate = true
        i.accessibilityDescription = "Ouvrir la partie du code où se trouve cet article"
        return i
    }

    private func montrerPlace(_ c: Contenu, _ r: Reference) {
        if r.section == nil {
            place = nil
            if c.trouve, r.estArticle, !r.estGroupe, let id = c.lien?.lastPathComponent, id.hasPrefix("LEGIARTI") {
                let l = BaseLegi.habituelle.etages(id)
                if !l.isEmpty { place = (r, l, nil) }
            }
        }
        pyramide.isHidden = place == nil || ancienne != nil || enQuestion
        pyramide.isEnabled = true
        guard let p = place else { return }
        pyramide.image = Self.dessinPyramide(p.etage.map { CGFloat($0 + 1) / CGFloat(p.etages.count) } ?? 0)
        pyramide.contentTintColor = p.etage == nil ? .secondaryLabelColor : .labelColor
        let nom = "l'article \(p.article.numeroLisible)"
        if let e = p.etage {
            pyramide.toolTip = p.etages[e].titre + "\n" + (e + 1 < p.etages.count ? "Cliquer pour remonter à : \(p.etages[e + 1].titre)" : "Cliquer pour revenir à \(nom)")
        } else { pyramide.toolTip = p.etages[0].titre + "\nCliquer pour ouvrir cette partie" }
        // Clic droit : tout le plan, pour aller directement à un niveau.
        let menu = NSMenu()
        func ajouter(_ titre: String, _ tag: Int, _ retrait: Int, _ coche: Bool) {
            let m = NSMenuItem(title: titre, action: #selector(choisirEtage), keyEquivalent: "")
            m.target = self
            m.tag = tag
            m.indentationLevel = min(retrait, 15)
            m.state = coche ? .on : .off
            menu.addItem(m)
        }
        for (i, x) in p.etages.enumerated().reversed() { ajouter(x.titre, i, p.etages.count - 1 - i, p.etage == i) }
        ajouter("Article \(p.article.numeroLisible)", -1, p.etages.count, p.etage == nil)
        pyramide.menu = menu
    }

    @objc private func monter() {
        guard let p = place else { return }
        let suivant = p.etage.map { $0 + 1 } ?? 0
        ouvrirEtage(suivant < p.etages.count ? suivant : nil)
    }

    @objc private func choisirEtage(_ m: NSMenuItem) { ouvrirEtage(m.tag < 0 ? nil : m.tag) }

    /// Ouvre une partie du code à la place de l'article, sans le perdre de vue ; nil ramène à l'article seul.
    private func ouvrirEtage(_ e: Int?) {
        guard let p = place else { return }
        demande += 1
        let numero = demande, voir = p.article.numero ?? ""
        var r = p.article
        if let e {
            guard p.etages.indices.contains(e) else { return }
            r = r.seul(voir)
            (r.section, r.nomSection) = (p.etages[e].chemin, p.etages[e].titre)
        }
        pyramide.isEnabled = false
        Task {
            do {
                let c = e == nil ? try await bibliotheque.chercher(r) : try await bibliotheque.groupe(r, voir: voir)
                guard numero == demande, fenetre.isVisible else { return }
                place?.etage = e
                // La pyramide reste sous la souris : on peut cliquer plusieurs fois de suite.
                ancrage = (pyramide, fenetre.frame.minX + pyramide.convert(NSPoint.zero, to: nil).x, cadre.maxY)
                remplir(c, r)
                if let i = c.groupe?.firstIndex(where: { $0.numero == voir || (CleArticle(voir) != nil && CleArticle($0.numero) == CleArticle(voir)) }), i > 0 { aller(i) }
            } catch {
                guard numero == demande, fenetre.isVisible, var c = contenu, let actuelle = reference else { return }
                c.details.append("Partie inaccessible : \(error.localizedDescription)")
                remplir(c, actuelle)
            }
        }
    }

    /// Ajoute les articles suivants, sans perdre l'endroit où l'on en est.
    private func voirSuite() {
        guard let r = reference, let n = contenu?.groupe?.count else { return }
        demande += 1
        let numero = demande
        Task {
            guard let c = try? await bibliotheque.groupe(r, limite: n + Bibliotheque.premiers.ajout), numero == demande, fenetre.isVisible else { return }
            let y = defilement.contentView.bounds.minY
            remplir(c, r)
            texte.scroll(NSPoint(x: 0, y: y))
        }
    }

    /// Rend cliquables les articles et arrêts cités dans le texte affiché.
    private func lierRenvois(_ vue: NSTextView, _ c: Contenu, _ r: Reference) {
        guard c.trouve, !enQuestion, let t = vue.textStorage, let citer else { return }
        let s = t.string as NSString
        var depuis = r
        // La date de l'arrêt dit de quelle rédaction il parle.
        if let d = c.citation?.date ?? r.date {
            depuis.date = d.range(of: "^[0-9]{4}-[0-9]{2}-[0-9]{2}", options: .regularExpression).map { String(d[$0]) } ?? dateISO(d)
        }
        let premier = renvois.count
        // Dans un arrêt, « l'arrêt du 21 janvier 2021 » sans autre précision est presque toujours celui des juges du fond.
        let cites = citer(t.string, depuis).filter { r.estArticle || $0.jugeInconnu != true }
        renvois += cites
        t.beginEditing()
        for (i, x) in cites.enumerated() {
            let zone = Renvois.etendue(x, dans: s)
            guard t.attribute(.link, at: zone.location, effectiveRange: nil) == nil else { continue }
            t.addAttributes([.link: "renvoi:\(premier + i)", .toolTip: "Ouvrir : " + x.titre, .underlineStyle: NSUnderlineStyle.single.rawValue], range: zone)
        }
        t.endEditing()
    }

    func textView(_ textView: NSTextView, clickedOnLink link: Any, at charIndex: Int) -> Bool {
        guard let l = link as? String, let r = reference, let c = contenu else { return false }
        if l == "autres" {
            var liste = Contenu(titre: r.titre, details: ["Choisis \(r.estArticle ? "le texte" : "l'arrêt") cité : Oculuris s'en souviendra"], corps: "",
                                lien: Bibliotheque.siteOfficiel(r).lien, nomLien: Bibliotheque.siteOfficiel(r).nom)
            liste.candidats = c.candidats
            remplir(liste, r)
        } else if l == "suite" {
            voirSuite()
        } else if l.hasPrefix("renvoi:"), let i = Int(l.dropFirst(7)), renvois.indices.contains(i) {
            // L'encart de départ reste ouvert, pour pouvoir y revenir.
            let zone = textView.firstRect(forCharacterRange: NSRange(location: charIndex, length: 1), actualRange: nil)
            epingler()
            quandRenvoi?(renvois[i], zone, cadre)
        } else if l.hasPrefix("choix:") {
            ChoixArrets.garder(String(l.dropFirst(6)), r)
            charger(r, internet: internetPermis)
        }
        return true
    }

    @objc private func copierSeule() {
        guard let s = contenu?.citation.map(Copie.reglages(arret: true).reference) else { return }
        NSPasteboard.general.clearContents()
        NSPasteboard.general.setString(s, forType: .string)
        copierReference.title = "Référence copiée"
        let numero = demande
        Task { [weak self] in
            try? await Task.sleep(nanoseconds: 1_800_000_000)
            if self?.demande == numero { self?.copierReference.title = "Copier la référence" }
        }
    }

    @objc private func versionAvant() { changerVersion(-1) }
    @objc private func versionApres() { changerVersion(1) }

    // MARK: Comparaison

    /// Compare d'abord avec l'article correspondant, s'il y en a un, sinon avec la version précédente du même numéro ; le menu propose le reste.
    @objc private func basculerComparaison() {
        guard let c = contenu, let r = reference else { return }
        if ancienne != nil {
            demande += 1
            ancienne = nil
            remplir(c, r)
            largeurSimple = nil
            return
        }
        largeurSimple = cadre.width
        comparer(avec: premieres(c))
    }

    /// Les articles qui portent la même règle : les autres, liés au seul numéro, n'ont rien à y faire.
    private static func comparables(_ c: Contenu) -> [Correspondance] { (c.correspondances ?? []).filter { $0.croisee != true } }

    /// Les anciens articles, sinon les nouveaux ; vide sans correspondance.
    private func premieres(_ c: Contenu) -> [Correspondance] {
        let l = Self.comparables(c), anciens = l.filter(\.ancien)
        return anciens.isEmpty ? l : anciens
    }

    /// `avec` vide : les versions du même article. `indice` : version à mettre à gauche.
    private func comparer(avec choisis: [Correspondance], indice: Int? = nil) {
        guard let c = contenu, let r = reference else { return }
        demande += 1
        let numero = demande
        for b in [avant, apres, comparer, choixComparaison] as [NSControl] { b.isEnabled = false }
        Task {
            var actuel = c
            do {
                let nouvelle = try await confronter(c, r, choisis, indice)
                guard numero == demande, fenetre.isVisible else { return }
                ancienne = nouvelle
            } catch {
                if ancienne == nil { largeurSimple = nil }
                let erreur = "Comparaison impossible : \(error.localizedDescription)"
                if !actuel.details.contains(erreur) { actuel.details.append(erreur) }
            }
            guard numero == demande, fenetre.isVisible else { return }
            remplir(actuel, r)
        }
    }

    private static func entete(_ c: Contenu, _ numero: String? = nil) -> String {
        let p = (c.periode ?? "").replacingOccurrences(of: "Version en vigueur ", with: "")
        guard let numero else { return c.periode ?? "" }
        return "Article \(numero)" + (p.isEmpty ? "" : ", \(p)")
    }

    private func confronter(_ c: Contenu, _ r: Reference, _ choisis: [Correspondance], _ indice: Int?) async throws -> Confrontation {
        func corps(_ x: Contenu) -> String { x.trouve ? Tableaux.enLigne(x.corps) : "" }
        func calculer(_ a: String, _ b: String, _ titres: Set<String> = []) async -> Comparaison {
            await Task.detached(priority: .userInitiated) {
                var e = Comparaison.calculer(ancien: a, nouveau: b)
                e.neutraliser(titres)
                return e
            }.value
        }
        let bibliotheque = bibliotheque
        guard let premier = choisis.first else {
            guard let versions = c.versions, let i = c.indice, versions.count > 1 else { throw Erreur("cet article n'a qu'une version") }
            // La toute première version ne peut être comparée qu'à la suivante, qui passe alors à droite.
            if i == 0 {
                let suivante = try await bibliotheque.version(versions[1], parmi: versions, r)
                return Confrontation(ecarts: await calculer(corps(c), corps(suivante)), titres: (Self.entete(c), Self.entete(suivante)))
            }
            let k = min(max(indice ?? i - 1, 0), i - 1), vieille = try await bibliotheque.version(versions[k], parmi: versions, r)
            return Confrontation(ecarts: await calculer(corps(vieille), corps(c)), titres: (Self.entete(vieille), Self.entete(c)), rang: (k, i - 1, versions))
        }
        var autres: [(lien: Correspondance, contenu: Contenu)] = []
        for x in choisis { autres.append((x, try await bibliotheque.chercher(x.reference(depuis: r, .habituelle)))) }
        var rang: (Int, Int, [VersionArticle])?
        // Un seul ancien article : les flèches remontent dans ses propres versions.
        if autres.count == 1, premier.ancien, let versions = autres[0].contenu.versions, let dernier = autres[0].contenu.indice {
            let k = min(max(indice ?? dernier, 0), dernier)
            if k != dernier { autres[0].contenu = try await bibliotheque.version(versions[k], parmi: versions, premier.reference(depuis: r, .habituelle)) }
            rang = (k, dernier, versions)
        }
        let titres = autres.count > 1 ? autres.map { "Article \($0.lien.nom)" } : []
        let texte = autres.count == 1 ? corps(autres[0].contenu) : zip(titres, autres).map { $0 + "\n" + corps($1.contenu) }.joined(separator: "\n")
        let nom = autres.count == 1 ? Self.entete(autres[0].contenu, premier.nom) : "\(premier.ancien ? "Anciens" : "Nouveaux") articles " + choisis.map(\.nom).joined(separator: " ; ")
        let sien = Self.entete(c, r.numeroLisible), liens = autres.compactMap(\.contenu.lien)
        return premier.ancien ? Confrontation(ecarts: await calculer(texte, corps(c), Set(titres)), titres: (nom, sien), choisis: choisis, liens: liens, rang: rang)
            : Confrontation(ecarts: await calculer(corps(c), texte, Set(titres)), titres: (sien, nom), choisis: choisis, liens: liens)
    }

    /// Le menu : le même numéro, puis chaque article lié. Plusieurs peuvent être cochés, tant qu'ils sont tous anciens ou tous nouveaux.
    private func remplirChoix(_ c: Contenu, _ r: Reference, _ a: Confrontation) {
        choixComparaison.removeAllItems()
        func ajouter(_ titre: String, _ coche: Bool, _ tag: Int) {
            choixComparaison.addItem(withTitle: titre)
            choixComparaison.lastItem?.state = coche ? .on : .off
            choixComparaison.lastItem?.tag = tag
        }
        let l = Self.comparables(c), anciens = l.filter(\.ancien)
        // Dans un menu déroulant, le premier élément sert de titre au bouton.
        ajouter(a.choisis.isEmpty ? "Comparé à l'article \(r.numeroLisible)" : "Comparé à " + (a.choisis.count == 1 ? "l'article " : "\(a.choisis.count) articles : ") + a.choisis.map(\.numero).joined(separator: ", "), false, -9)
        if (c.versions?.count ?? 0) > 1 { ajouter("Article \(r.numeroLisible), même numéro", a.choisis.isEmpty, -1) }
        for (i, x) in l.enumerated() { ajouter(x.phrase, a.choisis.contains(x), i) }
        for (tous, nom, tag) in [(anciens, "Tous les anciens articles", -2), (l.filter { !$0.ancien }, "Tous les nouveaux articles", -3)] where tous.count > 1 { ajouter(nom, a.choisis == tous, tag) }
        choixComparaison.isEnabled = true
    }

    @objc private func choisirComparaison() {
        guard let l = contenu.map(Self.comparables), let a = ancienne, let tag = choixComparaison.selectedItem?.tag else { return }
        switch tag {
        case -1: comparer(avec: [])
        case -2: comparer(avec: l.filter(\.ancien))
        case -3: comparer(avec: l.filter { !$0.ancien })
        case 0...:
            guard l.indices.contains(tag) else { return }
            var garde = a.choisis.filter { $0.ancien == l[tag].ancien }
            if garde.contains(l[tag]) { garde.removeAll { $0 == l[tag] } } else { garde.append(l[tag]) }
            // Tout décocher ramène au point de départ.
            comparer(avec: garde.isEmpty ? ((contenu?.versions?.count ?? 0) > 1 ? [] : [l[tag]]) : l.filter(garde.contains))
        default: break
        }
    }

    private func changerVersion(_ pas: Int) {
        if let a = ancienne {
            guard let g = a.rang, (0...g.dernier).contains(g.indice + pas) else { return }
            return comparer(avec: a.choisis, indice: g.indice + pas)
        }
        guard let versions = contenu?.versions, let i = contenu?.indice, let r = reference, versions.indices.contains(i + pas) else { return }
        demande += 1
        let numero = demande
        avant.isEnabled = false
        apres.isEnabled = false
        Task {
            var c: Contenu
            do { c = try await bibliotheque.version(versions[i + pas], parmi: versions, r) } catch {
                guard let actuel = contenu else { return }
                c = actuel
                c.details.append("Version inaccessible : \(error.localizedDescription)")
            }
            if numero == demande && fenetre.isVisible { remplir(c, r) }
        }
    }

    private func remplir(_ c: Contenu, _ r: Reference) {
        reference = r
        montrerPlace(c, r)
        periode.stringValue = c.periode ?? ""
        lignePeriode.isHidden = c.periode == nil && ancienne == nil
        let liens = c.correspondances ?? [], comparables = Self.comparables(c)
        choixComparaison.isHidden = ancienne == nil || comparables.isEmpty
        periode.isHidden = !choixComparaison.isHidden
        let nombre = c.versions?.count ?? 0, i = c.indice ?? 0
        for v in [avant, rang, apres] as [NSView] { v.isHidden = nombre < 2 }
        avant.isEnabled = i > 0
        apres.isEnabled = i < nombre - 1
        rang.stringValue = "\(i + 1) sur \(nombre)"
        comparer.isHidden = (nombre < 2 && comparables.isEmpty) || enQuestion
        comparer.isEnabled = true
        horloge.isHidden = liens.isEmpty || enQuestion
        horloge.toolTip = liens.map { "\($0.phrase) : \($0.explication(r.numeroLisible).prefix(1).lowercased() + $0.explication(r.numeroLisible).dropFirst())" }.joined(separator: "\n")
        comparer.image = NSImage(systemSymbolName: ancienne == nil ? "rectangle.split.2x1" : "rectangle.split.2x1.fill", accessibilityDescription: "Comparer les versions")
        comparer.contentTintColor = .secondaryLabelColor
        comparer.toolTip = ancienne == nil ? liens.isEmpty ? "Comparer avec la version précédente" : "Comparer avec une autre version, ou avec un ancien numéro" : "Quitter la comparaison\nEn rouge, ce qui a été supprimé ; en vert, ce qui a été ajouté"
        var d = c.details
        if let a = ancienne {
            remplirChoix(c, r, a)
            for v in [avant, rang, apres] as [NSView] { v.isHidden = (a.rang?.versions.count ?? 0) < 2 || a.rang?.dernier == 0 }
            if let g = a.rang {
                avant.isEnabled = g.indice > 0
                apres.isEnabled = g.indice < g.dernier
                rang.stringValue = "\(g.indice + 1) sur \(g.dernier + 1)"
            }
            d = []
            // Les colonnes portent déjà leurs dates : la ligne ne sert qu'au menu et aux flèches.
            periode.isHidden = true
            lignePeriode.isHidden = choixComparaison.isHidden && avant.isHidden
        }
        ligneSource.isHidden = !enQuestion
        largeurSource.isActive = enQuestion
        // Rien à lire : la zone de texte, vide, passe sous le titre. Étiré, l'encart garde ainsi la question et son champ en bas.
        texteAuMoins.constant = enQuestion ? 0 : 24
        let place = enQuestion ? 1 : pile.arrangedSubviews.count - 3
        if pile.arrangedSubviews.firstIndex(of: defilement) != place {
            pile.removeArrangedSubview(defilement)
            pile.insertArrangedSubview(defilement, at: place)
        }
        pile.setCustomSpacing(enQuestion ? 0 : pile.spacing, after: defilement)
        if r.codeSuppose == true, r.code != nil { d.insert("Aucun code trouvé à côté du numéro : celui-ci est supposé" + (r.contexte.map { "\nLu à l'écran : « …\($0)… »" } ?? ""), at: 0) }
        if let a = r.alinea { d.append("Mention de l'alinéa \(a)") }
        let t = NSMutableAttributedString(string: c.titre.replacingOccurrences(of: "n° ", with: "n°\u{a0}"), attributes: [.font: NSFont.boldSystemFont(ofSize: 15), .foregroundColor: NSColor.labelColor])
        // Date inconnue ou trop ancienne : plus foncée, puisqu'on ne peut pas garantir le texte.
        let date = c.fraicheur() ?? (r.estArticle && c.trouve && r.ancien != true && r.nature != "traite" ? ("(date inconnue)", true) : nil)
        if let (texteDate, perimee) = date {
            t.append(NSAttributedString(string: "  " + texteDate, attributes: [.font: NSFont.systemFont(ofSize: 11),
                                                                              .foregroundColor: perimee ? NSColor.labelColor : NSColor.secondaryLabelColor]))
        }
        titre.attributedStringValue = t
        titre.toolTip = date?.1 == true ? (c.horsVigueur == true ? "Version consultée pour mémoire : les flèches ramènent à la version en vigueur."
            : "Ce texte date de plus de 15 jours, ou sa date est inconnue : vérifiez sur Légifrance.") : nil
        // La poignée couvre le titre : c'est elle que la souris survole.
        poignee.toolTip = titre.toolTip
        details.stringValue = d.joined(separator: "\n")
        details.isHidden = d.isEmpty
        iconeManques.lignes = c.manquantes ?? []
        ligneManques.isHidden = iconeManques.lignes.isEmpty || ancienne != nil || enQuestion
        if let a = ancienne {
            colonnes.montrer(a.ecarts, police: Self.police, titres: a.titres)
        } else if let g = c.groupe { texte.textStorage?.setAttributedString(avecGroupe(g, c.suite, r)) } else if let l = c.candidats, !l.isEmpty { texte.textStorage?.setAttributedString(avecCandidats(c, l)) } else {
            texte.textStorage?.setAttributedString(Tableaux.misEnForme(c.corps, Self.normal))
        }
        renvois = (c.groupe ?? []).map { r.seul($0.numero) }
        remplirSommaire(c.groupe ?? [], r)
        sommaire.isHidden = (c.groupe?.count ?? 0) < 2
        for v in ancienne == nil ? [texte] : [colonnes.gauche, colonnes.droite] { lierRenvois(v, c, r) }
        let page: NSView = ancienne == nil ? texte : colonnes
        if defilement.documentView !== page { defilement.documentView = page }
        lien = c.lien
        contenu = c
        montrerInternet(c, r)
        montrerCopie(false)
        copier.isEnabled = c.trouve
        // Un arrêt sans résumé : seule sa référence peut être copiée.
        copier.toolTip = c.citation?.texte.isEmpty == true ? "Copier la référence (pas de résumé)" : "Copier"
        copierReference.title = "Copier la référence"
        copierReference.isHidden = c.citation?.estArret != true
        let pages = ancienne?.liens.count ?? 0
        ouvrir.toolTip = pages == 0 ? c.nomLien : pages == 1 ? "Ouvrir les deux articles sur Légifrance" : "Ouvrir les \(pages + 1) articles sur Légifrance"
        boutons.isHidden = enQuestion || copierReference.isHidden && internetCache
        ouvrir.isHidden = c.lien == nil

        ajustement = true
        defer { ajustement = false }
        // Un encart déplacé ou épinglé vit sa vie : son écran et sa largeur sont les siens.
        let fixe = deplacee || epinglee
        let ecran = ((fixe ? fenetre.screen : nil) ?? NSScreen.screens.first { $0.frame.intersects(ancre) } ?? NSScreen.main)?.visibleFrame ?? .zero
        let choix = tailleComparaison
        let maximum = min(max(ecran.width * LimitesEncart.largeur, 360), ecran.width - 16)
        // En comparaison, l'encart s'élargit ; il reprend sa largeur ensuite.
        let largeur = min(ancienne != nil ? choix.largeur : etiree?.largeur ?? (fixe ? largeurSimple ?? cadre.width : largeurNaturelle(maximum, titre: max(maximum, ecran.width * 0.64))), ecran.width - 16)
        adapterLargeur(largeur)
        fenetre.contentView?.layoutSubtreeIfNeeded()
        // Somme des éléments autour du texte.
        let hautDetails = d.isEmpty ? 0 : details.intrinsicContentSize.height + 8
        let hautPeriode = lignePeriode.isHidden ? 0 : lignePeriode.fittingSize.height + 8
        let autour = 14 + titre.intrinsicContentSize.height + 8 + hautPeriode + hautDetails + (ligneManques.isHidden ? 0 : ligneManques.fittingSize.height + 8) + (sommaire.isHidden ? 0 : Self.hautSommaire + 8)
            + (internetCache ? 0 : boutonReessayer.fittingSize.height + 8) + (enQuestion ? ligneSource.fittingSize.height : boutons.isHidden ? 0 : boutons.fittingSize.height + 8) + 14
        var limite: CGFloat = 0
        if ancienne != nil {
            defilement.hasVerticalScroller = true
            // Juste avant de lire la hauteur : une mise en page entre les deux ramènerait les colonnes à l'ancienne largeur.
            colonnes.setFrameSize(NSSize(width: largeur - 32, height: 0))
            hauteurTexte.constant = min(choix.hauteurTexte, max(24, colonnes.frame.height + 4))
        } else {
            let plafond = etiree?.hauteurTexte ?? max(Self.texteMinimum, ecran.height * LimitesEncart.hauteur - autour)
            let besoin = mesurer(largeur - 32).hauteur
            limite = plafond
            hauteurTexte.constant = enQuestion ? etiree?.hauteurTexte ?? 0 : min(plafond, besoin)
            // Un texte qui tient en entier n'a pas de barre : sa place obligerait à passer à la ligne, donc à défiler.
            defilement.hasVerticalScroller = besoin > plafond
        }
        fenetre.contentView?.layoutSubtreeIfNeeded()
        // Un texte court garde un encart court, même après un long arrêt.
        let taille = NSSize(width: largeur, height: min(max(autour + hauteurTexte.constant, 96), ecran.height - 16))
        var x = ancre.minX
        var y = ancre.minY - taille.height - 22
        if y < ecran.minY + 8 { y = ancre.maxY + 6 }
        if let v = voisin {
            // À droite de l'encart d'où l'on vient, sinon à gauche, sinon sous le renvoi.
            let autres = (occupes?() ?? []).filter { $0 != v }
            for bord in [v.maxX + 10, v.minX - 10 - taille.width] {
                let place = NSRect(x: bord, y: v.maxY - taille.height, width: taille.width, height: taille.height)
                if place.minX >= ecran.minX + 8, place.maxX <= ecran.maxX - 8, !autres.contains(where: { $0.intersects(place) }) {
                    (x, y) = (place.minX, place.minY)
                    break
                }
            }
        }
        x = max(ecran.minX + 8, min(x, ecran.maxX - taille.width - 8))
        y = max(ecran.minY + 8, min(y, ecran.maxY - taille.height - 8))
        if fixe {
            // Le coin en haut à gauche ne bouge plus, même si le texte change de longueur.
            (x, y) = (cadre.minX, max(ecran.minY + 8, cadre.maxY - taille.height))
            if ancienne != nil { x = max(ecran.minX + 8, min(x, ecran.maxX - taille.width - 8)) }
        } else {
            // Décalé d'un cran s'il tombe pile sur un encart épinglé.
            let pris = occupes?() ?? []
            var essais = 0
            while essais < 12, pris.contains(where: { abs($0.minX - x) < 12 && abs($0.maxY - (y + taille.height)) < 12 }) {
                essais += 1
                x = x + 26 <= ecran.maxX - taille.width - 8 ? x + 26 : ecran.minX + 8
                y = y - 26 >= ecran.minY + 8 ? y - 26 : ecran.maxY - taille.height - 8
            }
        }
        poser(NSRect(x: x, y: y, width: taille.width, height: taille.height))
        if let g = ancrage {
            ancrage = nil
            if !fixe {
                fenetre.contentView?.layoutSubtreeIfNeeded()
                let decalage = g.x - fenetre.frame.minX - g.bouton.convert(NSPoint.zero, to: nil).x
                poser(NSRect(x: max(ecran.minX + 8, min(x + decalage, ecran.maxX - taille.width - 8)), y: max(ecran.minY + 8, min(g.haut, ecran.maxY - 8) - taille.height),
                             width: taille.width, height: taille.height))
            }
        }
        // En passant de deux colonnes à une, l'encart rétrécit : le texte reprend exactement la largeur visible.
        fenetre.contentView?.layoutSubtreeIfNeeded()
        let visible = defilement.contentSize.width
        if ancienne == nil, visible > 0, abs(texte.frame.width - visible) > 0.5 { texte.setFrameSize(NSSize(width: visible, height: texte.frame.height)) }
        if ancienne == nil, !enQuestion { completerHauteur(limite, ecran, fixe: fixe) }
        if ancienne == nil { texte.scrollToBeginningOfDocument(nil) } else { colonnes.scroll(.zero) }
    }

    /// Une fois l'encart en place, rend au texte les lignes qui lui manqueraient, sans dépasser la hauteur maximale ni sortir de l'écran.
    private func completerHauteur(_ limite: CGFloat, _ ecran: NSRect, fixe: Bool) {
        let manque = min(limite, mesurer(texte.frame.width).hauteur) - defilement.frame.height
        guard manque > 1 else { return }
        var f = cadre
        // Au-dessus de la loupe, il grandit vers le haut ; ailleurs, vers le bas.
        let dessus = !fixe && f.minY >= ancre.maxY
        let hauteur = min(f.height + manque, ecran.height - 16)
        if !dessus { f.origin.y -= hauteur - f.height }
        f.size.height = hauteur
        f.origin.y = max(ecran.minY + 8, min(f.minY, ecran.maxY - 8 - hauteur))
        poser(f)
        fenetre.contentView?.layoutSubtreeIfNeeded()
    }

    /// Applique tout de suite un changement des limites de taille à l'encart ouvert.
    func changerLimites() {
        guard fenetre.isVisible, ancienne == nil, !enQuestion, let c = contenu, let r = reference else { return }
        etiree = nil
        remplir(c, r)
    }

    /// Applique tout de suite un changement de translucidité à l'encart ouvert.
    func changerTranslucidite() {
        Verre.regler(verre)
        voile.needsDisplay = true
    }

    @objc func cacher() {
        demande += 1
        iconeManques.bulle.close()
        fenetre.orderOut(nil)
        retirerMarge()
        arreterClics()
        guard epinglee else { return }
        epinglee = false
        montrerEpingle()
        quandFermee?()
    }

    @objc private func ouvrirLien() {
        // L'article de départ en dernier : c'est son onglet qui reste devant.
        for l in (ancienne?.liens ?? []).filter({ $0 != lien }) + [lien].compactMap({ $0 }) { NSWorkspace.shared.open(l) }
        guard !epinglee else { return }
        cacher()
        quandEchappe?()
    }

    @objc private func copierTexte() {
        guard let c = contenu, c.trouve else { return }
        deposer(c)
        montrerCopie(true)
        let numero = demande
        Task { [weak self] in
            try? await Task.sleep(nanoseconds: 1_800_000_000)
            if self?.demande == numero { self?.montrerCopie(false) }
        }
    }
}

/// Ligne qui défile de côté, sans barre : sur une ligne si basse, elle cacherait le contenu.
/// Une souris n'a souvent qu'une molette verticale : elle fait défiler aussi.
@MainActor
final class DefilementLateral: NSScrollView {
    override func scrollWheel(with event: NSEvent) {
        let dy = event.scrollingDeltaY
        guard abs(dy) > abs(event.scrollingDeltaX), let documentView else { return super.scrollWheel(with: event) }
        let vue = contentView.bounds, fin = max(0, documentView.frame.width - vue.width)
        let x = vue.minX - dy * (event.hasPreciseScrollingDeltas ? 1 : 12)
        contentView.scroll(to: NSPoint(x: min(max(0, x), fin), y: vue.minY))
        reflectScrolledClipView(contentView)
    }
}
