import Foundation

/// Un article qui a changé de numéro : l'ancien 1382 du Code civil est devenu le 1240.
struct Correspondance: Codable, Hashable {
    /// Version précise de cet autre article.
    var id: String
    var numero: String
    /// « alinéa 2 », quand la correspondance ne vaut que pour une partie.
    var precision: String?
    var code: String
    /// Nom du code ou de la loi, seulement s'il diffère de celui de l'article affiché.
    var nomCode: String?
    /// Vrai pour l'article d'avant, faux pour celui d'après.
    var ancien: Bool
    /// L'autre article ne reprend pas la règle affichée, mais celle que le même numéro portait avant (ou a portée ensuite) :
    /// pour l'actuel 1382, le 1240, qui a repris l'ancien 1382.
    var croisee: Bool?

    /// « 1382 », « 1110, alinéa 2 », « L. 122-14-4, Code du travail »
    var nom: String {
        var r = Reference(type: "article", debut: 0, fin: 0, ancre: 0, extrait: "")
        r.numero = numero
        return [r.numeroLisible, precision, nomCode].compactMap { $0 }.joined(separator: ", ")
    }
    var phrase: String { (ancien ? "Ancien article " : "Nouvel article ") + nom }
    /// Ce que l'autre article est pour celui de l'encart.
    func explication(_ sien: String) -> String {
        croisee != true ? (ancien ? "D'où vient la règle affichée" : "Où se trouve maintenant la règle affichée")
            : (ancien ? "D'où vient la règle qui porte ensuite le numéro \(sien)" : "Où se trouve maintenant la règle qui portait avant le numéro \(sien)")
    }

    /// L'autre article, dans la version concernée, vu depuis celui de l'encart.
    func reference(depuis r: Reference, _ base: BaseLegi) -> Reference {
        var x = r.seul(numero)
        x.version = id
        x.ancien = nil
        if code != r.code { (x.code, x.nomCode, x.nature, x.numTexte, x.date) = (code, base.nomDuTexte(code), code.contains("TEXT") ? "loi" : nil, nil, nil) }
        return x
    }
}

extension BaseLegi {
    /// Noms des codes, par identifiant, remplis au lancement.
    static var noms: [String: String] = [:]

    func nomDuTexte(_ code: String) -> String { Self.noms[code] ?? texte(id: code)?.nom ?? "autre texte" }

    /// Liens « concordance » d'un article dans son XML : identifiant et intitulé de l'autre article.
    static func concordances(_ p: UnsafeRawBufferPointer) -> [(autre: String, libelle: String)] {
        func chercher(_ s: String, _ de: Int, _ a: Int) -> Int? { position(Array(s.utf8), dans: p, de: de, a: a) }
        guard let debut = chercher("<LIENS>", 0, p.count), let fin = chercher("</LIENS>", debut, p.count) else { return [] }
        var l: [(String, String)] = [], i = debut
        while let a = chercher("<LIEN ", i, fin) {
            let b = chercher("</LIEN>", a, fin) ?? fin
            i = b
            let s = String(decoding: UnsafeRawBufferPointer(rebasing: p[a..<b]), as: UTF8.self)
            guard let ouvrant = s.firstIndex(of: ">") else { continue }
            func attribut(_ n: String) -> String {
                guard let x = s.range(of: " \(n)=\"", range: s.startIndex..<ouvrant), let y = s.range(of: "\"", range: x.upperBound..<s.endIndex) else { return "" }
                return String(s[x.upperBound..<y.lowerBound])
            }
            guard attribut("typelien").uppercased().hasPrefix("CONCORD") else { continue }
            l.append((attribut("id"), texteBrut(String(s[s.index(after: ouvrant)...]))))
        }
        return l
    }

    func garderConcordances(_ id: String, _ liens: [(autre: String, libelle: String)], dans db: Sqlite) throws {
        try db.modifier("DELETE FROM concordances WHERE id=?", [.texte(id)])
        for l in liens where l.autre != id { try db.modifier("REPLACE INTO concordances VALUES(?,?,?)", [.texte(id), .texte(l.autre), .texte(l.libelle)]) }
    }

    static let tableConcordances = "CREATE TABLE IF NOT EXISTS concordances(id TEXT, autre TEXT, libelle TEXT, PRIMARY KEY(id,autre,libelle)) WITHOUT ROWID;"
        + "CREATE INDEX IF NOT EXISTS concordanceInverse ON concordances(autre);"

    private struct Fiche { var id: String; var num: String; var code: String; var debut: String; var fin: String; var groupe: String }

    private func fiches(_ db: Sqlite, _ filtre: String, _ v: String) -> [Fiche] {
        (try? db.lignes("SELECT id,num,code,debut,fin,groupe FROM articles WHERE \(filtre) ORDER BY debut,id", [v]) {
            Fiche(id: $0.texte(0), num: $0.texte(1), code: $0.texte(2), debut: $0.texte(3), fin: $0.texte(4), groupe: $0.texte(5))
        }) ?? []
    }

    /// « Code des impositions… - art. L211-151 (VD) », vingt fois de suite : une ligne par texte, ses articles dans l'ordre.
    static func regrouper(_ intitules: [String]) -> [String] {
        var ordre: [String] = [], articles: [String: [String]] = [:]
        for l in intitules {
            guard let x = l.range(of: " - art. ") else {
                ordre.append(l)
                continue
            }
            let texte = String(l[..<x.lowerBound]), numero = l[x.upperBound...].replacingOccurrences(of: "( \\([A-Z]+\\)|, v\\. init\\.)$", with: "", options: .regularExpression)
            if articles[texte] == nil { ordre.append(texte) }
            if articles[texte]?.contains(numero) != true { articles[texte, default: []].append(numero) }
        }
        return ordre.map { t in
            guard let l = articles[t] else { return t }
            return t + " : art. " + l.sorted { x, y in CleArticle(x).flatMap { u in CleArticle(y).map { u < $0 } } ?? (x < y) }.joined(separator: ", ")
        }
    }

    /// Articles d'avant et d'après, pour la version affichée. `absents` : intitulés de ceux qui ne sont pas dans la base.
    func correspondances(_ a: ArticleLegi) -> (articles: [Correspondance], absents: [String]) {
        guard let db = try? Sqlite(fichier, creer: false), db.aLaTable("concordances") else { return ([], []) }
        let siens = fiches(db, "groupe=? AND debut<fin", a.groupe), ids = siens.map(\.id)
        guard !ids.isEmpty else { return ([], []) }
        let trous = ids.map { _ in "?" }.joined(separator: ",")
        let liens = (try? db.lignes("SELECT id,autre,libelle FROM concordances WHERE id IN (\(trous)) OR autre IN (\(trous))", ids + ids) { ($0.texte(0), $0.texte(1), $0.texte(2)) }) ?? []

        // La base officielle recopie les liens d'un article sur toutes ses versions : l'ancien 1240 (sur le paiement) porte lui aussi
        // le lien vers 1382. La version qui porte le lien ne dit donc rien ; celle qu'il désigne, si : c'est un ancien article
        // si elle s'arrête quand l'autre commence, un nouveau si elle commence quand l'autre s'arrête.
        func passage(_ sien: Fiche, _ siennes: [Fiche], _ cite: Fiche, _ famille: [Fiche]) -> (vieux: Fiche, neuf: Fiche)? {
            func anciens(_ l: [Fiche]) -> (Fiche, Fiche)? { l.lazy.compactMap { c in siennes.first { $0.debut == c.fin }.map { (c, $0) } }.first }
            func nouveaux(_ l: [Fiche]) -> (Fiche, Fiche)? { l.lazy.compactMap { c in siennes.last { $0.fin == c.debut }.map { ($0, c) } }.first }
            switch (anciens([cite]), nouveaux([cite])) {
            case (let x?, nil), (nil, let x?): return x
            case (let x?, let y?): return cite.debut >= sien.fin ? y : x
            case (nil, nil): break
            }
            // Le lien désigne parfois une version voisine de la bonne.
            let suite = anciens(famille.filter { $0.debut >= cite.debut }), origine = nouveaux(famille.filter { $0.debut <= cite.debut }.reversed())
            if let x = cite.fin.hasPrefix("2999") ? origine ?? suite : suite ?? origine { return x }
            if cite.fin <= sien.debut { return (cite, sien) }
            return cite.debut >= sien.fin ? (sien, cite) : nil
        }

        struct Passage { var vieux: Fiche; var neuf: Fiche; var precision: [String: String] }
        var passages: [Passage] = [], absents: [String] = []
        for (id, autre, libelle) in liens {
            let direct = ids.contains(id)
            if direct, ids.contains(autre) { continue }
            guard let sien = direct ? siens.first(where: { $0.id == id }) : fiches(db, "id=?", id).first else { continue }
            let cite: Fiche, siennes: [Fiche], famille: [Fiche]
            if direct {
                guard let c = fiches(db, "id=?", autre).first else {
                    if id == a.id, !libelle.isEmpty, !absents.contains(libelle) { absents.append(libelle) }
                    continue
                }
                (cite, siennes, famille) = (c, siens, fiches(db, "groupe=? AND debut<fin", c.groupe))
            } else {
                guard let c = siens.first(where: { $0.id == autre }) else { continue }
                (cite, siennes, famille) = (c, fiches(db, "groupe=? AND debut<fin", sien.groupe), siens)
            }
            guard let (vieux, neuf) = passage(sien, siennes, cite, famille) else { continue }
            var p = Passage(vieux: vieux, neuf: neuf, precision: [:])
            let v = famille.contains { $0.id == vieux.id } ? vieux : neuf
            // « Code civil - art. 1110, alinéa 2 (M) »
            if let x = libelle.range(of: "art\\. [^,(]+, [^(]+", options: .regularExpression), let virgule = libelle[x].range(of: ", ") {
                p.precision[v.id] = String(libelle[virgule.upperBound..<x.upperBound]).trimmingCharacters(in: .whitespaces)
            }
            if let k = passages.firstIndex(where: { $0.vieux.id == p.vieux.id && $0.neuf.id == p.neuf.id }) {
                passages[k].precision.merge(p.precision) { x, _ in x }
            } else { passages.append(p) }
        }

        // Le même numéro a pu désigner deux articles sans rapport : on ne remonte que jusqu'au dernier changement.
        let entrees = passages.filter { p in ids.contains(p.neuf.id) && p.neuf.debut <= a.debut && !passages.contains { ids.contains($0.vieux.id) && $0.vieux.debut >= p.neuf.debut && $0.vieux.debut < a.debut } }
        let sorties = passages.filter { p in ids.contains(p.vieux.id) && p.vieux.debut >= a.debut && !passages.contains { ids.contains($0.neuf.id) && $0.neuf.debut > a.debut && $0.neuf.debut <= p.vieux.debut } }
        let entree = entrees.map(\.neuf.debut).max(), sortie = sorties.map(\.vieux.debut).min()
        // Le même numéro, avant et après la version affichée, quand il a porté une autre règle.
        let avant = passages.filter { p in ids.contains(p.vieux.id) && p.vieux.fin <= a.debut && !passages.contains { ids.contains($0.neuf.id) && $0.neuf.debut > p.vieux.fin && $0.neuf.debut <= a.debut } }
        let apres = passages.filter { p in ids.contains(p.neuf.id) && p.neuf.debut >= a.fin && !passages.contains { ids.contains($0.vieux.id) && $0.vieux.fin < p.neuf.debut && $0.vieux.fin >= a.fin } }
        let depart = avant.map(\.vieux.fin).max(), arrivee = apres.map(\.neuf.debut).min()
        func vers(_ f: Fiche, _ p: Passage, ancien: Bool, croisee: Bool? = nil) -> Correspondance {
            Correspondance(id: f.id, numero: f.num, precision: p.precision[f.id], code: f.code, nomCode: f.code == a.code ? nil : nomDuTexte(f.code), ancien: ancien, croisee: croisee)
        }
        func ranger(_ l: [Correspondance]) -> [Correspondance] {
            l.sorted { x, y in CleArticle(x.numero).flatMap { u in CleArticle(y.numero).map { u < $0 } } ?? (x.numero < y.numero) }
        }
        let droites = ranger(entrees.filter { $0.neuf.debut == entree }.map { vers($0.vieux, $0, ancien: true) })
            + ranger(sorties.filter { $0.vieux.debut == sortie }.map { vers($0.neuf, $0, ancien: false) })
        let croisees = ranger(apres.filter { $0.neuf.debut == arrivee }.map { vers($0.vieux, $0, ancien: true, croisee: true) })
            + ranger(avant.filter { $0.vieux.fin == depart }.map { vers($0.neuf, $0, ancien: false, croisee: true) })
        return (droites + croisees.filter { x in !droites.contains { $0.id == x.id } }, Self.regrouper(absents))
    }
}
