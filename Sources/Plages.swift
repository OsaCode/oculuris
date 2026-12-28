import Foundation

/// Un article parmi ceux d'une plage : « 1833 à 1844 ».
struct ArticleGroupe: Codable {
    var numero: String
    var texte: String
    /// Titres, chapitres et sections qui commencent avec cet article.
    var sousTitres: [SousTitre]?
}

struct SousTitre: Codable, Hashable {
    /// Profondeur dans le plan du code : 1 pour un livre.
    var niveau: Int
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
    var estGroupe: Bool { estArticle && (jusqua != nil || etSuivants == true || section != nil) }

    /// Le même texte, pour un seul article.
    func seul(_ n: String) -> Reference {
        var r = self
        (r.numero, r.jusqua, r.etSuivants, r.alinea, r.version) = (n, nil, nil, nil, nil)
        (r.section, r.nomSection) = (nil, nil)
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

/// Une subdivision d'un code ou d'une loi : « Chapitre Ier : La responsabilité extracontractuelle en général ».
struct Etage: Hashable {
    /// Le texte puis ses subdivisions, de la plus large à celle-ci : « 6070721 6090271 32040794 ».
    var chemin: String
    var titre: String
}

/// Plan des codes et des lois : dans quel chapitre se trouve chaque article en vigueur.
extension BaseLegi {
    static let tablePlans = "CREATE TABLE plans(id TEXT PRIMARY KEY, chemin TEXT) WITHOUT ROWID; CREATE TABLE sections(id TEXT PRIMARY KEY, titre TEXT) WITHOUT ROWID;"
    static let indexPlans = "CREATE INDEX parChemin ON plans(chemin);"

    /// Base installée avant que le plan soit gardé : seul un nouveau téléchargement peut l'ajouter.
    var sansPlans: Bool {
        guard installee, let db = try? Sqlite(fichier, creer: false) else { return false }
        return !db.aLaTable("sections")
    }

    /// Codes qu'Oculuris reconnaît mais que la base n'a pas reçus, car elle a été installée avant leur ajout.
    var codesAbsents: [String] {
        guard parties.contains(.codes), let db = try? Sqlite(fichier, creer: false) else { return [] }
        let notes = (try? db.lignes("SELECT valeur FROM infos WHERE cle='codes'", []) { $0.texte(0) })?.first
        // Avant la 1.2.8, la base ne disait pas quels codes elle contenait.
        let recus = notes.map { Set($0.split(separator: ",").map(String.init)) } ?? Self.anciens
        return Self.codes.values.filter { !recus.contains($0) }.sorted()
    }
    private static let anciens: Set = ["assur", "casf", "cch", "ccp", "ceseda", "cgct", "cgfp", "cgi", "cgppp", "civ", "cja", "cjpm", "cmf", "coj", "com", "conso", "cp", "cpc", "cpce", "cpi", "cpp", "crpa", "csi", "csp", "css", "educ", "elec", "energ", "env", "lpf", "mut", "patr", "route", "rur", "sport", "transp", "trav", "urb"]

    /// Ce qu'apporterait un nouveau téléchargement, une phrase courte par nouveauté, et son détail ; vide s'il n'y a rien à compléter.
    var manques: [(texte: String, detail: [String])] {
        let absents = codesAbsents.compactMap { Self.noms[$0] }.sorted { $0.localizedStandardCompare($1) == .orderedAscending }
        return (sansPlans ? [("remonter d'un article à son chapitre", ["La pyramide remonte d'un article à son chapitre, puis au titre et au livre.", "Le lien vers Légifrance ouvre la page qui contient toute une plage d'articles."])] : [])
            + (absents.isEmpty ? [] : [("consulter " + (absents.count == 1 ? "un code de plus" : "\(absents.count) codes de plus"), [absents.joined(separator: "\n")])])
    }

    /// Identifiant raccourci : « LEGISCTA000032040794 » devient « 32040794 » et « JORFTEXT000000376606 », « J376606 ».
    private static func court(_ id: String) -> String? {
        Int(id.drop { !$0.isNumber }).map { (id.hasPrefix("LEGI") ? "" : "J") + String($0) }
    }

    /// Place d'un article d'après son XML, avec le titre de chaque subdivision. Un titre rebaptisé figure plusieurs fois au même niveau :
    /// on garde celui du jour.
    static func plan(_ p: UnsafeRawBufferPointer, jour: String) -> (chemin: String, titres: [(id: String, zone: Range<Int>)])? {
        func chercher(_ s: String, _ de: Int, _ a: Int) -> Int? { position(Array(s.utf8), dans: p, de: de, a: a) }
        func attribut(_ n: String, _ de: Int, _ a: Int) -> String? {
            let cle = " \(n)=\""
            guard let x = chercher(cle, de, a), let y = chercher("\"", x + cle.utf8.count, a) else { return nil }
            return String(decoding: p[(x + cle.utf8.count)..<y], as: UTF8.self)
        }
        guard let debut = chercher("<TEXTE ", 0, p.count), let finTexte = chercher("</TEXTE>", debut, p.count),
              let code = attribut("cid", debut, finTexte).flatMap(court) else { return nil }
        // Les niveaux sont emboîtés : le premier qui se ferme est le plus étroit.
        let fin = chercher("</TM>", debut, finTexte) ?? debut
        var niveaux: [(id: String, zone: Range<Int>, actuel: Bool)] = [], i = debut
        while let t = chercher("<TITRE_TM ", i, fin) {
            guard let bout = chercher(">", t, fin) else { return nil }
            let nouveau = chercher("<TM", i, t) != nil, ferme = chercher("</TITRE_TM>", bout, fin) ?? bout + 1
            i = bout
            guard let id = attribut("id", t, bout).flatMap(court), let de = attribut("debut", t, bout), let a = attribut("fin", t, bout) else { return nil }
            let n = (id, (bout + 1)..<max(ferme, bout + 1), de <= jour && a > jour)
            if nouveau { niveaux.append(n) } else if let d = niveaux.last, !d.actuel { niveaux[niveaux.count - 1] = n }
        }
        return (([code] + niveaux.map(\.id)).joined(separator: " "), niveaux.map { ($0.id, $0.zone) })
    }

    /// `connus` : subdivisions dont le titre est déjà rangé.
    func garderPlan(_ a: ArticleLegi, _ p: UnsafeRawBufferPointer, jour: String, connus: inout Set<String>, dans db: Sqlite) throws {
        // Seuls les articles en vigueur ont une place dans le plan actuel.
        guard a.fin > jour, let (chemin, titres) = Self.plan(p, jour: jour) else { return try db.modifier("DELETE FROM plans WHERE id=?", [.texte(a.id)]) }
        try db.modifier("REPLACE INTO plans VALUES(?,?)", [.texte(a.id), .texte(chemin)])
        for t in titres where connus.insert(t.id).inserted {
            let nom = texteBrut(String(decoding: p[t.zone], as: UTF8.self).replacingOccurrences(of: "&#1[03];", with: " ", options: .regularExpression)).split(whereSeparator: \.isWhitespace).joined(separator: " ")
            try db.modifier("REPLACE INTO sections VALUES(?,?)", [.texte(t.id), .texte(nom.hasSuffix(".") ? String(nom.dropLast()) : nom)])
        }
    }

    private func chemin(_ id: String, _ db: Sqlite) -> [Substring] {
        ((try? db.lignes("SELECT chemin FROM plans WHERE id=?", [id]) { $0.texte(0) })?.first ?? "").split(separator: " ")
    }

    /// Subdivisions où se trouve cette version d'un article, de la plus étroite à la plus large.
    func etages(_ id: String) -> [Etage] {
        guard installee, let db = try? Sqlite(fichier, creer: false), db.aLaTable("sections") else { return [] }
        let c = chemin(id, db)
        return c.indices.dropFirst().reversed().compactMap { i in
            (try? db.lignes("SELECT titre FROM sections WHERE id=?", [String(c[i])]) { $0.texte(0) })?.first.map { Etage(chemin: c[...i].joined(separator: " "), titre: $0) }
        }
    }

    /// Pour chaque article d'une suite, les subdivisions qui commencent avec lui. `sous` : partie déjà nommée en haut de l'encart.
    func sousTitres(_ articles: [(numero: String, id: String?)], sous: String?) -> [[SousTitre]] {
        guard installee, let db = try? Sqlite(fichier, creer: false), db.aLaTable("sections") else { return articles.map { _ in [] } }
        let connu = sous?.split(separator: " ").count ?? 1
        var precedent: [Substring]?
        return articles.map { a in
            guard let id = a.id else { return [] }
            let c = chemin(id, db)
            guard c.count > 1 else { return [] }
            defer { precedent = c }
            var debut = c.count
            if let precedent { debut = zip(precedent, c).prefix { $0 == $1 }.count } else {
                // Le premier article peut se trouver au milieu d'un chapitre : on ne nomme que ce qui commence avec lui.
                let jour = jourISO(Date())
                while debut > 1, numeros(section: c[..<debut].joined(separator: " "), jour: jour).first == a.numero { debut -= 1 }
            }
            return c.indices.filter { $0 >= max(debut, connu, 1) }.compactMap { i in
                (try? db.lignes("SELECT titre FROM sections WHERE id=?", [String(c[i])]) { $0.texte(0) })?.first.map { SousTitre(niveau: i, texte: $0) }
            }
        }
    }

    /// Numéros des articles en vigueur d'une subdivision, dans l'ordre.
    func numeros(section: String, jour: String) -> [String] {
        guard let db = try? Sqlite(fichier, creer: false) else { return [] }
        // Le point d'exclamation suit l'espace : l'intervalle prend tout ce qui est rangé dessous.
        let l = (try? db.lignes("SELECT DISTINCT a.num FROM plans p JOIN articles a ON a.id=p.id WHERE (p.chemin=? OR (p.chemin>? AND p.chemin<?)) AND a.debut<=? AND a.fin>?",
                                [section, section + " ", section + "!", jour, jour]) { $0.texte(0) }) ?? []
        // Les annexes n'ont pas toujours de numéro : elles viennent à la fin.
        let ranges = l.compactMap { n in CleArticle(n).map { ($0, n) } }.sorted { a, b in
            // « D. 1234-3 » se range entre « R. 1234-2 » et « R. 1234-4 ».
            let (x, y) = (CleArticle(lettres: "", jetons: a.0.jetons), CleArticle(lettres: "", jetons: b.0.jetons))
            return x == y ? a.0.lettres < b.0.lettres : x < y
        }
        return ranges.map(\.1) + l.filter { !$0.isEmpty && CleArticle($0) == nil }.sorted()
    }

    /// Page de Légifrance d'une subdivision, d'un code ou d'une loi entière.
    static func page(_ chemin: [Substring], article: String?) -> URL? {
        guard let texte = chemin.first, let section = chemin.last else { return nil }
        let site = "https://www.legifrance.gouv.fr/"
        func long(_ s: Substring, _ sorte: String) -> String { (s.hasPrefix("J") ? "JORF" : "LEGI") + sorte + String(format: "%012d", Int(s.drop { !$0.isNumber }) ?? 0) }
        if texte.hasPrefix("J") { return URL(string: site + "loda/id/" + long(texte, "TEXT")) }
        return URL(string: site + (chemin.count == 1 ? "codes/texte_lc/\(long(texte, "TEXT"))/" : "codes/section_lc/\(long(texte, "TEXT"))/\(long(section, "SCTA"))/") + (article.map { "#" + $0 } ?? ""))
    }

    /// Page de Légifrance qui contient tous les articles d'une plage, de la version `premier` au numéro `dernier` : la plus petite
    /// subdivision commune, à défaut le code, ou la loi entière.
    func lienPlage(de premier: String, a dernier: String) -> URL? {
        guard let a = article(id: premier) else { return nil }
        if a.code.contains("TEXT") { return URL(string: "https://www.legifrance.gouv.fr/loda/id/\(a.code)") }
        guard let z = article(code: a.code, numero: dernier, jour: jourISO(Date())), let db = try? Sqlite(fichier, creer: false), db.aLaTable("plans") else { return nil }
        return Self.page(zip(chemin(a.id, db), chemin(z.id, db)).prefix { $0 == $1 }.map(\.0), article: a.id)
    }
}

extension Bibliotheque {
    /// Articles montrés d'abord, puis ajoutés à chaque « Voir la suite ».
    static let premiers = (plage: 40, suivants: 5, ajout: 20)

    /// Au-delà, l'encart serait trop lent à s'ouvrir.
    static let maximum = 200

    /// Plusieurs articles à la suite dans un même encart. `limite` : combien en montrer. `voir` : article à montrer dans tous les cas.
    func groupe(_ demandee: Reference, limite: Int? = nil, voir: String? = nil) async throws -> Contenu {
        var r = demandee, connus: [String]?
        let ouverte = r.jusqua == nil && r.section == nil
        var combien = limite ?? (ouverte ? Self.premiers.suivants : Self.premiers.plage)
        if let s = r.section {
            let l = base.numeros(section: s, jour: jourISO(Date()))
            guard let a = l.first, let z = l.last else { throw Erreur("aucun article en vigueur dans cette partie") }
            (r.numero, r.jusqua) = (a, l.count > 1 ? z : nil)
            connus = l
        } else { connus = await numeros(r, combien + 1) }
        let n = r.numero ?? "", place = voir.flatMap { v in connus?.firstIndex { $0 == v || (CleArticle($0) != nil && CleArticle($0) == CleArticle(v)) } }
        if let place, place < Self.maximum { combien = max(combien, place + 5) }
        // Sans le code sur ce Mac, on ne sait pas ce qu'il y a entre les deux bornes.
        let tous = connus ?? [n] + (r.jusqua.map { [$0] } ?? [])
        guard !tous.isEmpty else { return try await chercher(r.seul(n)) }
        var identifiants: [String?] = []
        var liste: [ArticleGroupe] = [], premier: Contenu?, manque: [String] = []
        for x in tous.prefix(combien) {
            let c = try await chercher(r.seul(x))
            guard c.trouve else { manque.append(x); continue }
            if premier == nil { premier = c }
            liste.append(ArticleGroupe(numero: x, texte: c.corps))
            identifiants.append(c.lien.map(\.lastPathComponent).flatMap { $0.hasPrefix("LEGIARTI") ? $0 : nil })
        }
        for (i, t) in base.sousTitres(zip(liste, identifiants).map { ($0.numero, $1) }, sous: r.section).enumerated() where !t.isEmpty { liste[i].sousTitres = t }
        guard var c = premier else { return try await chercher(r.seul(n)) }
        if ouverte, liste.count == 1 { return try await chercher(r.seul(n)) }
        (c.titre, c.periode, c.versions, c.indice, c.candidats, c.correspondances) = (r.titre, nil, nil, nil, nil, nil)
        c.groupe = liste
        let reste = tous.count - min(combien, tous.count)
        c.suite = reste == 0 ? nil : ouverte ? "Voir les articles suivants" : "Voir la suite (\(reste) article\(reste > 1 ? "s" : ""))"
        c.details = connus == nil ? ["Seulement les deux articles cités : pour voir ceux d'entre les deux, télécharge les textes dans les réglages, onglet Textes et sources"]
            : [ouverte ? "\(liste.count) premiers \(r.mot.lowercased())s" : reste > 0 ? "\(liste.count) premiers \(r.mot.lowercased())s sur \(tous.count)" : "\(liste.count) \(r.mot.lowercased())\(liste.count > 1 ? "s" : "")"]
        if let place, let voir, place >= combien { c.details.append("L'article \(r.seul(voir).numeroLisible) est plus loin : ouvre une partie plus petite pour le voir") }
        if !manque.isEmpty { c.details.append("Introuvable : " + manque.map { r.seul($0).numeroLisible }.joined(separator: ", ")) }
        c.corps = liste.map { "\(r.mot) \(r.seul($0.numero).numeroLisible)\n\($0.texte)" }.joined(separator: "\n\n")
        // Le lien du premier article n'en montrerait qu'un.
        let bout = ouverte ? liste.last?.numero : tous.last
        if let id = c.lien?.lastPathComponent, id.hasPrefix("LEGIARTI"), let bout,
           let page = r.section.map({ BaseLegi.page($0.split(separator: " "), article: nil) }) ?? base.lienPlage(de: id, a: bout) {
            c.lien = page
            c.citation?.lien = page.absoluteString
        }
        if var x = c.citation {
            x.texte = c.corps
            x.numero = r.numeroLisible + (r.jusqua != nil ? " à " + r.finLisible : ouverte ? " et suivants" : "")
            c.citation = x
        }
        return c
    }
}
