import Foundation

/// Un article parmi ceux d'une plage : « 1833 à 1844 ».
struct ArticleGroupe: Codable {
    var numero: String
    var texte: String
}

/// Numéro d'article découpé pour être rangé dans l'ordre du code : 1843, 1843-1, 1843-4, 1844.
struct CleArticle: Comparable {
    /// « L », « R », « D »… ou rien. « R* » compte comme « R ».
    var lettres: String
    var jetons: [[Int]]

    private static let rangs = ["bis", "ter", "quater", "quinquies", "sexies", "septies", "octies", "nonies", "decies", "undecies", "duodecies", "terdecies", "quaterdecies",
                                "quindecies", "sexdecies", "septdecies", "octodecies", "novodecies", "vicies"]
    /// Après tout ce qui commence pareil.
    static let fin = [9]

    init(lettres: String, jetons: [[Int]]) { (self.lettres, self.jetons) = (lettres, jetons) }

    init?(_ numero: String) {
        let n = numero.replacingOccurrences(of: "*", with: "").replacingOccurrences(of: ".", with: "").trimmingCharacters(in: .whitespaces)
        lettres = String(n.prefix { $0.isUppercase })
        jetons = []
        guard let re = try? NSRegularExpression(pattern: "[0-9]+|[A-Za-zà-ÿ]+") else { return nil }
        let reste = String(n.dropFirst(lettres.count)) as NSString
        for m in re.matches(in: reste as String, range: NSRange(location: 0, length: reste.length)) {
            let s = reste.substring(with: m.range)
            if let i = Int(s) { jetons.append([2, i]) } else if s == "er" || s == "ER" { continue } else if let i = Self.rangs.firstIndex(of: s.lowercased()) { jetons.append([0, i]) } else {
                jetons.append([1] + s.uppercased().unicodeScalars.map { Int($0.value) })
            }
        }
        guard jetons.first?.first == 2 else { return nil }
    }

    static func < (a: CleArticle, b: CleArticle) -> Bool {
        if a.lettres != b.lettres { return a.lettres < b.lettres }
        for (x, y) in zip(a.jetons, b.jetons) where x != y { return x.lexicographicallyPrecedes(y) }
        return a.jetons.count < b.jetons.count
    }

    /// Début commun à tous les numéros compris entre deux bornes, pour ne pas parcourir tout un code.
    static func commun(_ a: CleArticle, _ b: CleArticle) -> String {
        var p = ""
        for (i, (x, y)) in zip(a.jetons, b.jetons).enumerated() {
            guard x.count == 2, y.count == 2, x[0] == 2, y[0] == 2 else { break }
            let s = String(x[1]), t = String(y[1])
            if i > 0 { p += "-" }
            if s == t { p += s; continue }
            if s.count == t.count { p += s.commonPrefix(with: t) } else if i > 0 { p.removeLast() }
            break
        }
        return p
    }

    /// Bornes de plus en plus lointaines pour « 1101 et suivants » : 1109, 1199, 1999, puis tout le code.
    var horizons: [CleArticle] {
        var l: [CleArticle] = []
        for i in jetons.indices.reversed() where jetons[i].count == 2 && jetons[i][0] == 2 {
            var dizaine = 10
            let n = jetons[i][1]
            while dizaine <= max(10, n * 10) {
                l.append(CleArticle(lettres: lettres, jetons: Array(jetons[..<i]) + [[2, (n / dizaine + 1) * dizaine - 1], Self.fin]))
                dizaine *= 10
            }
        }
        return l + [CleArticle(lettres: lettres, jetons: [Self.fin])]
    }
}

extension Reference {
    /// Vrai si la mention désigne plusieurs articles à la suite.
    var estGroupe: Bool { estArticle && (jusqua != nil || etSuivants == true) }

    /// Le même texte, pour un seul article.
    func seul(_ n: String) -> Reference {
        var r = self
        (r.numero, r.jusqua, r.etSuivants, r.alinea, r.version) = (n, nil, nil, nil, nil)
        return r
    }
}

extension BaseLegi {
    /// Numéros en vigueur ce jour-là, de `de` à `a` compris, dans l'ordre du code. Sans `a`, les `limite` premiers à partir de `de`.
    func numeros(code: String, de: String, a: String?, jour: String, limite: Int) -> [String] {
        guard let debut = CleArticle(de) else { return [] }
        if let a {
            guard let fin = CleArticle(a) else { return [] }
            return numeros(code, debut, fin, jour)
        }
        var l: [String] = []
        for h in debut.horizons {
            l = numeros(code, debut, h, jour)
            if l.count >= limite { break }
        }
        return Array(l.prefix(limite))
    }

    private func numeros(_ code: String, _ de: CleArticle, _ a: CleArticle, _ jour: String) -> [String] {
        guard let db = try? Sqlite(fichier, creer: false) else { return [] }
        let commun = CleArticle.commun(de, a)
        var vus: [(CleArticle, String)] = []
        for p in Set([de.lettres + commun, de.lettres.isEmpty ? commun : de.lettres + "*" + commun]) {
            let l = (try? db.lignes("SELECT DISTINCT num FROM articles WHERE code=? AND num>=? AND num<? AND debut<=? AND fin>?", [code, p, p + "\u{10FFFF}", jour, jour]) { $0.texte(0) }) ?? []
            for n in l {
                guard let c = CleArticle(n), c.lettres == de.lettres, c >= de, c <= a, !vus.contains(where: { $0.0 == c }) else { continue }
                vus.append((c, n))
            }
        }
        return vus.sorted { $0.0 < $1.0 }.map(\.1)
    }
}

/// Place des articles dans le plan de leur code, pour ouvrir sur Légifrance la page qui couvre toute une plage.
extension BaseLegi {
    static let tablePlans = "CREATE TABLE plans(id TEXT PRIMARY KEY, chemin TEXT) WITHOUT ROWID;"

    /// Base installée avant que le plan des codes soit gardé : seul un nouveau téléchargement peut l'ajouter.
    var sansPlans: Bool {
        guard parties.contains(.codes), let db = try? Sqlite(fichier, creer: false) else { return false }
        return !db.aLaTable("plans")
    }

    /// Le code puis ses subdivisions, de la plus large à la plus étroite : « 6070721 6090271 32040794 ». Un titre rebaptisé figure
    /// plusieurs fois au même niveau : on garde celui du jour.
    static func plan(_ p: UnsafeRawBufferPointer, jour: String) -> String? {
        func chercher(_ s: String, _ de: Int, _ a: Int) -> Int? { position(Array(s.utf8), dans: p, de: de, a: a) }
        func attribut(_ n: String, _ de: Int, _ a: Int) -> String? {
            let cle = " \(n)=\""
            guard let x = chercher(cle, de, a), let y = chercher("\"", x + cle.utf8.count, a) else { return nil }
            return String(decoding: p[(x + cle.utf8.count)..<y], as: UTF8.self)
        }
        guard let debut = chercher("<TEXTE ", 0, p.count), let finTexte = chercher("</TEXTE>", debut, p.count), let code = attribut("cid", debut, finTexte) else { return nil }
        // Les niveaux sont emboîtés : le premier qui se ferme est le plus étroit.
        let fin = chercher("</TM>", debut, finTexte) ?? debut
        var niveaux: [(id: String, actuel: Bool)] = [], i = debut
        while let t = chercher("<TITRE_TM ", i, fin) {
            let bout = chercher(">", t, fin) ?? fin
            let nouveau = chercher("<TM", i, t) != nil
            i = bout
            guard let id = attribut("id", t, bout), let de = attribut("debut", t, bout), let a = attribut("fin", t, bout) else { return nil }
            let n = (id, de <= jour && a > jour)
            if nouveau { niveaux.append(n) } else if let d = niveaux.last, !d.actuel { niveaux[niveaux.count - 1] = n }
        }
        let numeros = ([code] + niveaux.map(\.id)).compactMap { Int($0.drop { !$0.isNumber }) }
        return numeros.count == niveaux.count + 1 ? numeros.map(String.init).joined(separator: " ") : nil
    }

    /// Page de Légifrance qui contient tous les articles d'une plage, de la version `premier` au numéro `dernier` : le plus petit chapitre
    /// commun, à défaut le code, ou la loi entière.
    func lienPlage(de premier: String, a dernier: String) -> URL? {
        guard let a = article(id: premier) else { return nil }
        let site = "https://www.legifrance.gouv.fr/"
        if a.code.contains("TEXT") { return URL(string: site + "loda/id/\(a.code)") }
        guard let z = article(code: a.code, numero: dernier, jour: jourISO(Date())), let db = try? Sqlite(fichier, creer: false), db.aLaTable("plans") else { return nil }
        func chemin(_ id: String) -> [Int] { ((try? db.lignes("SELECT chemin FROM plans WHERE id=?", [id]) { $0.texte(0) })?.first ?? "").split(separator: " ").compactMap { Int($0) } }
        let commun = zip(chemin(a.id), chemin(z.id)).prefix { $0 == $1 }.map(\.0)
        guard let code = commun.first, let section = commun.last else { return nil }
        let texte = String(format: "LEGITEXT%012d", code)
        return URL(string: site + (commun.count == 1 ? "codes/texte_lc/\(texte)/" : "codes/section_lc/\(texte)/" + String(format: "LEGISCTA%012d/", section)) + "#\(a.id)")
    }
}

extension Bibliotheque {
    /// Articles montrés d'abord, puis ajoutés à chaque « Voir la suite ».
    static let premiers = (plage: 40, suivants: 5, ajout: 20)

    /// Plusieurs articles à la suite dans un même encart. `limite` : combien en montrer.
    func groupe(_ r: Reference, limite: Int? = nil) async throws -> Contenu {
        let n = r.numero ?? "", combien = limite ?? (r.jusqua == nil ? Self.premiers.suivants : Self.premiers.plage)
        let connus = await numeros(r, combien + 1)
        // Sans le code sur ce Mac, on ne sait pas ce qu'il y a entre les deux bornes.
        let tous = connus ?? [n] + (r.jusqua.map { [$0] } ?? [])
        guard !tous.isEmpty else { return try await chercher(r.seul(n)) }
        var liste: [ArticleGroupe] = [], premier: Contenu?, manque: [String] = []
        for x in tous.prefix(combien) {
            let c = try await chercher(r.seul(x))
            guard c.trouve else { manque.append(x); continue }
            if premier == nil { premier = c }
            liste.append(ArticleGroupe(numero: x, texte: c.corps))
        }
        guard var c = premier else { return try await chercher(r.seul(n)) }
        if r.jusqua == nil, liste.count == 1 { return try await chercher(r.seul(n)) }
        (c.titre, c.periode, c.versions, c.indice, c.candidats, c.correspondances) = (r.titre, nil, nil, nil, nil, nil)
        c.groupe = liste
        let reste = tous.count - min(combien, tous.count)
        c.suite = reste == 0 ? nil : r.jusqua == nil ? "Voir les articles suivants" : "Voir la suite (\(reste) article\(reste > 1 ? "s" : ""))"
        c.details = connus == nil ? ["Seulement les deux articles cités : pour voir ceux d'entre les deux, télécharge les textes dans les réglages, onglet Textes et sources"]
            : [r.jusqua == nil ? "\(liste.count) premiers \(r.mot.lowercased())s" : reste > 0 ? "\(liste.count) premiers \(r.mot.lowercased())s sur \(tous.count)" : "\(liste.count) \(r.mot.lowercased())\(liste.count > 1 ? "s" : "")"]
        if !manque.isEmpty { c.details.append("Introuvable : " + manque.map { r.seul($0).numeroLisible }.joined(separator: ", ")) }
        c.corps = liste.map { "\(r.mot) \(r.seul($0.numero).numeroLisible)\n\($0.texte)" }.joined(separator: "\n\n")
        // Le lien du premier article n'en montrerait qu'un.
        let bout = r.jusqua == nil ? liste.last?.numero : tous.last
        if let id = c.lien?.lastPathComponent, id.hasPrefix("LEGIARTI"), let bout, let page = base.lienPlage(de: id, a: bout) {
            c.lien = page
            c.citation?.lien = page.absoluteString
        }
        if var x = c.citation {
            x.texte = c.corps
            x.numero = r.numeroLisible + (r.jusqua != nil ? " à " + r.finLisible : " et suivants")
            c.citation = x
        }
        return c
    }
}
