import AppKit

/// Ce qui a changé entre deux versions d'un texte, mot à mot.
struct Comparaison: Sendable {
    struct Morceau: Equatable, Sendable { var texte: String; var change: Bool }
    /// Deux alinéas en face l'un de l'autre ; nil si l'alinéa n'existe que d'un côté.
    struct Ligne: Equatable, Sendable { var gauche: [Morceau]?; var droite: [Morceau]? }
    var lignes: [Ligne]
    var identique: Bool { !lignes.contains { l in (l.gauche ?? []).contains(where: \.change) || (l.droite ?? []).contains(where: \.change) } }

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

    /// Deux colonnes : en rouge à gauche ce qui a disparu, en vert à droite ce qui a été ajouté.
    @MainActor
    func rendre(police: NSFont, titres: (String, String)) -> NSAttributedString {
        // Un peu de noir ou de blanc selon le mode : le vert du système est trop pâle pour du texte.
        let rouge = NSColor.systemRed.blended(withFraction: 0.12, of: .labelColor) ?? .systemRed
        let vert = NSColor.systemGreen.blended(withFraction: 0.35, of: .labelColor) ?? .systemGreen
        let tableau = NSTextTable()
        tableau.numberOfColumns = 2
        tableau.layoutAlgorithm = .fixedLayoutAlgorithm
        tableau.setContentWidth(100, type: .percentageValueType)
        let r = NSMutableAttributedString(string: "")
        func cellule(_ rang: Int, _ colonne: Int, _ contenu: [Morceau], _ base: [NSAttributedString.Key: Any], _ teinte: NSColor) {
            let c = NSTextTableBlock(table: tableau, startingRow: rang, rowSpan: 1, startingColumn: colonne, columnSpan: 1)
            c.setContentWidth(50, type: .percentageValueType)
            c.setWidth(12, type: .absoluteValueType, for: .padding, edge: colonne == 0 ? .maxX : .minX)
            c.setWidth(8, type: .absoluteValueType, for: .padding, edge: .maxY)
            c.verticalAlignment = .topAlignment
            let p = NSMutableParagraphStyle()
            p.textBlocks = [c]
            let debut = r.length
            for m in contenu {
                var a = base
                if m.change { a[.foregroundColor] = teinte }
                r.append(NSAttributedString(string: m.texte, attributes: a))
            }
            // Chaque case d'un tableau se termine par un retour à la ligne, même vide.
            r.append(NSAttributedString(string: "\n", attributes: base))
            r.addAttribute(.paragraphStyle, value: p, range: NSRange(location: debut, length: r.length - debut))
        }
        let entete: [NSAttributedString.Key: Any] = [.font: NSFont.boldSystemFont(ofSize: 11), .foregroundColor: NSColor.secondaryLabelColor]
        let corps: [NSAttributedString.Key: Any] = [.font: police, .foregroundColor: NSColor.labelColor]
        cellule(0, 0, [Morceau(texte: titres.0, change: false)], entete, rouge)
        cellule(0, 1, [Morceau(texte: titres.1, change: false)], entete, vert)
        for (i, l) in lignes.enumerated() {
            cellule(i + 1, 0, l.gauche ?? [], corps, rouge)
            cellule(i + 1, 1, l.droite ?? [], corps, vert)
        }
        return r
    }
}
