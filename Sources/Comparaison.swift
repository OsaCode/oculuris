import AppKit

/// Ce qui a changé entre deux versions d'un texte, mot à mot.
struct Comparaison: Sendable {
    struct Morceau: Equatable, Sendable { var texte: String; var change: Bool }
    /// Deux alinéas en face l'un de l'autre ; nil si l'alinéa n'existe que d'un côté.
    struct Ligne: Equatable, Sendable { var gauche: [Morceau]?; var droite: [Morceau]? }
    var lignes: [Ligne]
    var identique: Bool { !lignes.contains { l in (l.gauche ?? []).contains(where: \.change) || (l.droite ?? []).contains(where: \.change) } }

    /// Les titres ajoutés entre plusieurs articles réunis ne sont ni des ajouts ni des suppressions.
    mutating func neutraliser(_ titres: Set<String>) {
        func blanchir(_ l: [Morceau]?) -> [Morceau]? {
            guard let l, titres.contains(l.map(\.texte).joined()) else { return l }
            return l.map { Morceau(texte: $0.texte, change: false) }
        }
        for i in lignes.indices { (lignes[i].gauche, lignes[i].droite) = (blanchir(lignes[i].gauche), blanchir(lignes[i].droite)) }
    }

    private struct Mot {
        var texte: String
        var cle: String
        var espace: Bool
        var change = false
        /// Lettres gardées au début et à la fin d'un mot seulement retouché (« héritier », « héritiers »).
        var debut = 0
        var fin = 0
    }

    private static func couper(_ s: String) -> [[Mot]] {
        s.components(separatedBy: .newlines).map { $0.trimmingCharacters(in: .whitespaces) }.filter { !$0.isEmpty }.map { alinea in
            var r: [Mot] = [], mot = ""
            func finir() {
                if !mot.isEmpty { r.append(Mot(texte: mot, cle: mot.precomposedStringWithCanonicalMapping, espace: false)) }
                mot = ""
            }
            for c in alinea {
                if c.isLetter || c.isNumber { mot.append(c); continue }
                finir()
                // Une apostrophe droite ou courbe, un tiret court ou long ne sont pas des modifications du texte.
                let cle = "’‘ʼ".contains(c) ? "'" : "–—‑".contains(c) ? "-" : "«»“”".contains(c) ? "\"" : String(c)
                r.append(Mot(texte: String(c), cle: cle, espace: c.isWhitespace))
            }
            finir()
            return r
        }
    }

    static func calculer(ancien: String, nouveau: String) -> Comparaison {
        var a = couper(ancien), b = couper(nouveau)
        // Le texte entier est comparé d'un bloc : un alinéa coupé en deux sans changer un mot n'est pas une modification.
        let ia = a.indices.flatMap { p in a[p].indices.filter { !a[p][$0].espace }.map { (p, $0) } }
        let ib = b.indices.flatMap { p in b[p].indices.filter { !b[p][$0].espace }.map { (p, $0) } }
        var paires = communs(ia.map { a[$0.0][$0.1].cle }, ib.map { b[$0.0][$0.1].cle })
        paires = epurer(paires, ia.count, ib.count)
        for (p, m) in ia { a[p][m].change = true }
        for (p, m) in ib { b[p][m].change = true }
        for (x, y) in paires {
            a[ia[x].0][ia[x].1].change = false
            b[ib[y].0][ib[y].1].change = false
        }
        // Entre deux mots conservés, autant de mots retirés que d'ajoutés : on regarde s'ils sont seulement retouchés.
        var (x0, y0) = (0, 0)
        for (x, y) in paires + [(ia.count, ib.count)] {
            if x - x0 == y - y0 {
                for k in 0..<(x - x0) {
                    let (pa, ma) = ia[x0 + k], (pb, mb) = ib[y0 + k]
                    let u = Array(a[pa][ma].cle), v = Array(b[pb][mb].cle)
                    guard min(u.count, v.count) >= 4, u.allSatisfy(\.isLetter), v.allSatisfy(\.isLetter) else { continue }
                    var d = 0, f = 0
                    while d < min(u.count, v.count), u[d] == v[d] { d += 1 }
                    while f < min(u.count, v.count) - d, u[u.count - 1 - f] == v[v.count - 1 - f] { f += 1 }
                    guard Double(d + f) >= 0.6 * Double(max(u.count, v.count)) else { continue }
                    (a[pa][ma].debut, a[pa][ma].fin, b[pb][mb].debut, b[pb][mb].fin) = (d, f, d, f)
                }
            }
            (x0, y0) = (x + 1, y + 1)
        }
        return Comparaison(lignes: aligner(a, b).map { g, d in Ligne(gauche: g.map { morceaux(a[$0]) }, droite: d.map { morceaux(b[$0]) }) })
    }

    /// Plus longue suite de mots communs, dans l'ordre.
    private static func communs(_ a: [String], _ b: [String]) -> [(Int, Int)] {
        var d = 0, f = 0
        while d < min(a.count, b.count), a[d] == b[d] { d += 1 }
        while f < min(a.count, b.count) - d, a[a.count - 1 - f] == b[b.count - 1 - f] { f += 1 }
        var numeros: [String: Int32] = [:]
        func coder(_ l: ArraySlice<String>) -> [Int32] {
            l.map { m in
                if let n = numeros[m] { return n }
                let n = Int32(numeros.count)
                numeros[m] = n
                return n
            }
        }
        let u = coder(a[d..<(a.count - f)]), v = coder(b[d..<(b.count - f)]), n = u.count, m = v.count
        var r = (0..<d).map { ($0, $0) }
        if n > 0, m > 0 {
            if n * m <= 30_000_000, max(n, m) < 65_000 {
                var t = [UInt16](repeating: 0, count: (n + 1) * (m + 1))
                t.withUnsafeMutableBufferPointer { t in
                    for i in stride(from: n - 1, through: 0, by: -1) {
                        for j in stride(from: m - 1, through: 0, by: -1) {
                            t[i * (m + 1) + j] = u[i] == v[j] ? t[(i + 1) * (m + 1) + j + 1] + 1 : max(t[(i + 1) * (m + 1) + j], t[i * (m + 1) + j + 1])
                        }
                    }
                }
                var i = 0, j = 0
                while i < n, j < m {
                    if u[i] == v[j] {
                        r.append((d + i, d + j))
                        i += 1
                        j += 1
                    } else if t[(i + 1) * (m + 1) + j] >= t[i * (m + 1) + j + 1] { i += 1 } else { j += 1 }
                }
            } else {
                // Textes énormes et très différents : méthode du système, moins gourmande en mémoire.
                var retires = Set<Int>(), ajoutes = Set<Int>()
                for c in v.difference(from: u) {
                    switch c {
                    case .remove(let o, _, _): retires.insert(o)
                    case .insert(let o, _, _): ajoutes.insert(o)
                    }
                }
                r += zip((0..<n).filter { !retires.contains($0) }, (0..<m).filter { !ajoutes.contains($0) }).map { (d + $0, d + $1) }
            }
        }
        return r + (0..<f).map { (a.count - f + $0, b.count - f + $0) }
    }

    /// Dans un passage réécrit, un « de » ou une virgule retrouvés par hasard ne sont pas du texte conservé.
    private static func epurer(_ paires: [(Int, Int)], _ na: Int, _ nb: Int) -> [(Int, Int)] {
        // Suites de mots conservés sans interruption.
        var suites: [[(Int, Int)]] = []
        for p in paires {
            if let q = suites.last?.last, q.0 + 1 == p.0, q.1 + 1 == p.1 { suites[suites.count - 1].append(p) } else { suites.append([p]) }
        }
        var garde: [[(Int, Int)]] = []
        for (k, s) in suites.enumerated() {
            let avant = garde.last?.last ?? (-1, -1), apres = k + 1 < suites.count ? suites[k + 1][0] : (na, nb)
            let change = max(s[0].0 - avant.0, s[0].1 - avant.1) - 1, ensuite = max(apres.0 - s[s.count - 1].0, apres.1 - s[s.count - 1].1) - 1
            if s.count <= 2, change >= 4, ensuite >= 4 { continue }
            garde.append(s)
        }
        return garde.flatMap { $0 }
    }

    /// Met face à face les alinéas qui se ressemblent le plus, sans changer leur ordre.
    private static func aligner(_ a: [[Mot]], _ b: [[Mot]]) -> [(Int?, Int?)] {
        func sac(_ l: [Mot]) -> [String: Int] { l.reduce(into: [:]) { if !$1.espace { $0[$1.cle, default: 0] += 1 } } }
        let sa = a.map(sac), sb = b.map(sac), n = a.count, m = b.count
        func ressemblance(_ i: Int, _ j: Int) -> Double {
            let total = sa[i].values.reduce(0, +) + sb[j].values.reduce(0, +)
            guard total > 0 else { return 0 }
            let r = 2 * Double(sa[i].reduce(0) { $0 + min($1.value, sb[j][$1.key] ?? 0) }) / Double(total)
            return r >= 0.35 ? r : 0
        }
        var p = [[Double]](repeating: [Double](repeating: 0, count: m), count: n), t = [[Double]](repeating: [Double](repeating: 0, count: m + 1), count: n + 1)
        for i in stride(from: n - 1, through: 0, by: -1) {
            for j in stride(from: m - 1, through: 0, by: -1) {
                p[i][j] = ressemblance(i, j)
                t[i][j] = max(t[i + 1][j], t[i][j + 1], p[i][j] > 0 ? t[i + 1][j + 1] + p[i][j] : 0)
            }
        }
        var r: [(Int?, Int?)] = [], i = 0, j = 0
        while i < n || j < m {
            if i < n, j < m, p[i][j] > 0, t[i][j] == t[i + 1][j + 1] + p[i][j] {
                r.append((i, j))
                i += 1
                j += 1
            } else if j >= m || (i < n && t[i][j] == t[i + 1][j]) {
                r.append((i, nil))
                i += 1
            } else {
                r.append((nil, j))
                j += 1
            }
        }
        return r
    }

    private static func morceaux(_ l: [Mot]) -> [Morceau] {
        var r: [Morceau] = []
        func ajouter(_ s: String, _ change: Bool) {
            if s.isEmpty { return }
            if r.last?.change == change { r[r.count - 1].texte += s } else { r.append(Morceau(texte: s, change: change)) }
        }
        for (k, m) in l.enumerated() {
            // Une espace entre deux mots changés suit leur sort.
            if m.espace { ajouter(m.texte, k > 0 && k + 1 < l.count && l[k - 1].change && l[k + 1].change && l[k - 1].fin == 0 && l[k + 1].debut == 0); continue }
            guard m.change else { ajouter(m.texte, false); continue }
            ajouter(String(m.texte.prefix(m.debut)), false)
            ajouter(String(m.texte.dropFirst(m.debut).dropLast(m.fin)), true)
            ajouter(String(m.texte.suffix(m.fin)), false)
        }
        return r
    }

    // MARK: Affichage

    /// Le texte d'une colonne : un alinéa par ligne du tableau, vide si l'autre version est seule à l'avoir.
    func colonne(gauche: Bool, police: NSFont) -> NSAttributedString {
        // Un peu de noir ou de blanc selon le mode : le vert du système est trop pâle pour du texte.
        let teinte = gauche ? NSColor.systemRed.blended(withFraction: 0.12, of: .labelColor) ?? .systemRed
            : NSColor.systemGreen.blended(withFraction: 0.35, of: .labelColor) ?? .systemGreen
        let base: [NSAttributedString.Key: Any] = [.font: police, .foregroundColor: NSColor.labelColor]
        let r = NSMutableAttributedString(string: "")
        for (i, l) in lignes.enumerated() {
            if i > 0 { r.append(NSAttributedString(string: "\n", attributes: base)) }
            for m in (gauche ? l.gauche : l.droite) ?? [] {
                var a = base
                if m.change { a[.foregroundColor] = teinte }
                // Un retour à la ligne interne décalerait tous les alinéas suivants.
                r.append(NSAttributedString(string: m.texte.replacingOccurrences(of: "\n", with: "\u{2028}"), attributes: a))
            }
        }
        return r
    }
}

/// Deux zones de texte indépendantes, qui défilent ensemble, leurs alinéas face à face.
final class VueComparaison: NSView {
    let gauche = TexteEncart(frame: .zero)
    let droite = TexteEncart(frame: .zero)
    private let titres = [NSTextField(labelWithString: ""), NSTextField(labelWithString: "")]
    private static let ecart: CGFloat = 24, entete: CGFloat = 22, interligne: CGFloat = 8

    override var isFlipped: Bool { true }

    override init(frame: NSRect) {
        super.init(frame: frame)
        // Pas d'étirement automatique : il s'ajouterait à la largeur déjà donnée, et la colonne de droite sortirait de l'encart.
        autoresizingMask = []
        for t in titres {
            t.font = .boldSystemFont(ofSize: 11)
            t.textColor = .secondaryLabelColor
            t.lineBreakMode = .byTruncatingTail
            addSubview(t)
        }
        for v in [gauche, droite] {
            v.isEditable = false
            v.drawsBackground = false
            v.isVerticallyResizable = false
            v.isHorizontallyResizable = false
            v.textContainerInset = .zero
            v.textContainer?.lineFragmentPadding = 0
            v.textContainer?.widthTracksTextView = true
            v.linkTextAttributes = [.cursor: NSCursor.pointingHand]
            addSubview(v)
        }
    }

    required init?(coder: NSCoder) { fatalError() }

    func montrer(_ c: Comparaison, police: NSFont, titres t: (String, String)) {
        titres[0].stringValue = t.0
        titres[1].stringValue = t.1
        gauche.textStorage?.setAttributedString(c.colonne(gauche: true, police: police))
        droite.textStorage?.setAttributedString(c.colonne(gauche: false, police: police))
    }

    /// La largeur est toujours celle de la zone visible, y compris quand on étire l'encart.
    override func viewDidMoveToSuperview() {
        super.viewDidMoveToSuperview()
        NotificationCenter.default.removeObserver(self, name: NSView.frameDidChangeNotification, object: nil)
        guard let s = superview else { return }
        s.postsFrameChangedNotifications = true
        NotificationCenter.default.addObserver(self, selector: #selector(suivreLargeur), name: NSView.frameDidChangeNotification, object: s)
    }

    @objc private func suivreLargeur() {
        guard let l = superview?.bounds.width, l > 0, abs(l - frame.width) > 0.5 else { return }
        setFrameSize(NSSize(width: l, height: 0))
    }

    /// La hauteur découle de la largeur : elle est recalculée à chaque étirement.
    override func setFrameSize(_ t: NSSize) { super.setFrameSize(NSSize(width: t.width, height: disposer(t.width))) }

    private func disposer(_ largeur: CGFloat) -> CGFloat {
        let l = max(40, ((largeur - Self.ecart) / 2).rounded(.down))
        for (i, t) in titres.enumerated() { t.frame = NSRect(x: CGFloat(i) * (l + Self.ecart), y: 0, width: l, height: 16) }
        let vues = [gauche, droite]
        for (i, v) in vues.enumerated() { v.frame = NSRect(x: CGFloat(i) * (l + Self.ecart), y: Self.entete, width: l, height: v.frame.height) }
        let paragraphes = vues.map { Self.paragraphes($0) }
        let mesures = zip(vues, paragraphes).map { Self.mesurer($0, $1) }
        // L'alinéa le plus court est suivi d'un blanc, pour que le suivant commence à la même hauteur des deux côtés.
        for i in 0..<2 {
            guard let texte = vues[i].textStorage else { continue }
            texte.beginEditing()
            for (k, zone) in paragraphes[i].enumerated() where k < mesures[i].count {
                let autre = k < mesures[1 - i].count ? mesures[1 - i][k] : 0
                Self.espacer(texte, zone, max(mesures[i][k], autre) - mesures[i][k] + (k + 1 < max(mesures[0].count, mesures[1].count) ? Self.interligne : 0))
            }
            texte.endEditing()
        }
        var haut: CGFloat = 0
        for v in vues {
            guard let g = v.layoutManager, let c = v.textContainer else { continue }
            g.ensureLayout(for: c)
            haut = max(haut, g.usedRect(for: c).height)
        }
        // Même hauteur des deux côtés : on peut commencer une sélection sous le texte le plus court.
        for v in vues { v.frame = NSRect(x: v.frame.minX, y: Self.entete, width: l, height: haut + 4) }
        return Self.entete + haut + 4
    }

    private static func paragraphes(_ v: NSTextView) -> [NSRange] {
        let s = (v.textStorage?.string ?? "") as NSString
        var r: [NSRange] = [], debut = 0
        while debut < s.length {
            let p = s.paragraphRange(for: NSRange(location: debut, length: 0))
            r.append(p)
            debut = NSMaxRange(p)
        }
        return r
    }

    private static func espacer(_ t: NSTextStorage, _ zone: NSRange, _ apres: CGFloat) {
        let p = NSMutableParagraphStyle()
        p.paragraphSpacing = apres
        t.addAttribute(.paragraphStyle, value: p, range: zone)
    }

    /// Hauteur de chaque alinéa, sans l'espace qui le suit.
    private static func mesurer(_ v: NSTextView, _ zones: [NSRange]) -> [CGFloat] {
        guard let t = v.textStorage, let g = v.layoutManager, let c = v.textContainer else { return [] }
        t.beginEditing()
        for z in zones { espacer(t, z, 0) }
        t.endEditing()
        g.ensureLayout(for: c)
        return zones.map { z in
            let glyphes = g.glyphRange(forCharacterRange: z, actualCharacterRange: nil)
            guard glyphes.length > 0 else { return 0 }
            return g.lineFragmentRect(forGlyphAt: NSMaxRange(glyphes) - 1, effectiveRange: nil).maxY - g.lineFragmentRect(forGlyphAt: glyphes.location, effectiveRange: nil).minY
        }
    }
}
