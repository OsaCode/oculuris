import Foundation

/// Une version d'un article, avec ses dates (« 2016-10-01 »). `fin` est le premier jour de la suivante.
struct VersionArticle: Codable, Hashable {
    var id: String
    var debut: String
    var fin: String
}

struct ArticleLegi {
    var id: String
    var num: String
    var etat: String
    var debut: String
    var fin: String
    /// Identifiant commun à toutes les versions d'un même article.
    var groupe: String
    var texte: String
    /// Code (« civ ») ou identifiant du texte non codifié (« JORFTEXT000000693454 »).
    var code = ""
}

/// Une loi, une ordonnance, un décret ou la Constitution.
struct TexteLegi {
    var id: String
    var nature: String
    var num: String
    /// Date de signature, « 1991-07-10 ».
    var date: String
    var titre: String

    /// « loi n° 91-647 du 10 juillet 1991 »
    var nom: String {
        let type = nature.hasPrefix("LOI") ? "loi" : nature.hasPrefix("ORDONNANCE") ? "ordonnance" : nature.hasPrefix("DECRET") ? "décret" : "Constitution"
        return type + (num.isEmpty ? "" : " n° \(num)") + (dateLisible(date).map { " du \($0)" } ?? "")
    }
}

/// Copie locale de la base LEGI, publiée chaque jour par la DILA : tous les codes, avec toutes leurs versions.
struct BaseLegi: SourceOfficielle {
    static let habituelle = BaseLegi(dossier: Reserve.habituelle.dossier.deletingLastPathComponent().appendingPathComponent("Base officielle", isDirectory: true),
                                     source: "https://echanges.dila.gouv.fr/OPENDATA/LEGI/")
    let dossier: URL
    let source: String
    var nomFichier: String { "legi.sqlite" }

    // MARK: Consultation

    /// L'article en vigueur ce jour-là ou, à défaut, sa dernière version.
    func article(code: String, numero: String, jour: String) -> ArticleLegi? {
        var numeros = [numero]
        if numero == "1" { numeros.append("1er") }
        // « R. 123-1 » et « R.* 123-1 » désignent le même article.
        if let l = numero.first, l.isLetter { numeros.append(numero.contains("*") ? numero.replacingOccurrences(of: "*", with: "") : "\(l)*\(numero.dropFirst())") }
        while numeros.count < 3 { numeros.append(numero) }
        return lire("WHERE code=? AND num IN (?,?,?) AND debut<fin ORDER BY (debut<=? AND fin>?) DESC, debut DESC LIMIT 1", [code] + numeros + [jour, jour]).first
            // Un article de loi qui ne fait que modifier d'autres textes n'a pas de dates.
            ?? (code.contains("TEXT") ? lire("WHERE code=? AND num IN (?,?,?) LIMIT 1", [code] + numeros).first : nil)
    }

    // MARK: Lois, ordonnances et décrets

    /// Avant la version 0.9, la base ne gardait que les codes et ne le précisait pas.
    var parties: Set<PartieLocale> {
        guard installee, let db = try? Sqlite(fichier, creer: false) else { return [] }
        return db.parties ?? (db.aLaTable("textes") ? [.codes, .lois] : [.codes])
    }
    var contientLois: Bool { parties.contains(.lois) }

    func textes(nature: String, numero: String? = nil, date: String? = nil) -> [TexteLegi] {
        guard let db = try? Sqlite(fichier, creer: false), let (colonne, valeur) = numero.map({ ("num", $0) }) ?? date.map({ ("date", $0) }) else { return [] }
        return chercherTextes(db, "nature LIKE ? AND \(colonne)=? ORDER BY num LIMIT 40", [nature.uppercased() + "%", valeur])
    }

    func texte(id: String) -> TexteLegi? {
        (try? Sqlite(fichier, creer: false)).flatMap { chercherTextes($0, "id=?", [id]).first }
    }

    private func chercherTextes(_ db: Sqlite, _ filtre: String, _ valeurs: [String]) -> [TexteLegi] {
        (try? db.lignes("SELECT id,nature,num,date,titre FROM textes WHERE " + filtre, valeurs) {
            TexteLegi(id: $0.texte(0), nature: $0.texte(1), num: $0.texte(2), date: $0.texte(3), titre: $0.texte(4))
        }) ?? []
    }

    func article(id: String) -> ArticleLegi? { lire("WHERE id=?", [id]).first }

    /// Toutes les versions, de la plus ancienne à la plus récente. Celles qui n'ont jamais été appliquées sont écartées.
    func versions(groupe: String) -> [VersionArticle] {
        guard let db = try? Sqlite(fichier, creer: false) else { return [] }
        return (try? db.lignes("SELECT id,debut,fin FROM articles WHERE groupe=? AND debut<fin ORDER BY debut,id", [groupe]) {
            VersionArticle(id: $0.texte(0), debut: $0.texte(1), fin: $0.texte(2))
        }) ?? []
    }

    private func lire(_ suite: String, _ valeurs: [String]) -> [ArticleLegi] {
        guard let db = try? Sqlite(fichier, creer: false) else { return [] }
        return (try? db.lignes("SELECT id,num,etat,debut,fin,groupe,compresse,texte,code FROM articles " + suite, valeurs) { l in
            ArticleLegi(id: l.texte(0), num: l.texte(1), etat: l.texte(2), debut: l.texte(3), fin: l.texte(4), groupe: l.texte(5),
                        texte: String(decoding: decompresser(l.donnees(7), l.entier(6) == 1), as: UTF8.self), code: l.texte(8))
        }) ?? []
    }

    // MARK: Installation et mises à jour

    /// Installe la base, ou lui applique les mises à jour parues depuis. À appeler hors du fil principal.
    /// Avec `complete` à faux, ne télécharge jamais la grosse archive (mises à jour en arrière-plan).
    func actualiser(complete: Bool, voulues: Set<PartieLocale>, progres: @escaping (EtapeBase) -> Void) throws {
        try FileManager.default.createDirectory(at: dossier, withIntermediateDirectories: true)
        let presentes = parties
        let aGarder = complete ? voulues : presentes
        if !presentes.isSubset(of: aGarder), !presentes.isDisjoint(with: aGarder) { try retirer(presentes.subtracting(aGarder)) }
        let (globale, quotidiennes) = try listerArchives("LEGI")

        // Après une longue absence, des mises à jour manquent : il faut repartir de l'archive complète.
        var depuis = horodatage
        // Une partie ajoutée ne peut venir que d'une archive complète.
        if !aGarder.isSubset(of: presentes) || (complete && sansPlans) { depuis = nil }
        if let d = depuis, let premiere = quotidiennes.first(where: { $0 > d }), ecartEnJours(d, premiere) > 4 { depuis = nil }
        if depuis == nil {
            guard complete else { throw Erreur("la base est trop ancienne pour être mise à jour : retélécharge-la dans les réglages") }
            try installer(globale, aGarder, progres)
            depuis = globale
        }
        let restantes = quotidiennes.filter { $0 > depuis! }
        for (i, a) in restantes.enumerated() {
            try verifierAnnulation()
            progres(.misesAJour(faites: i, total: restantes.count))
            let f = try telecharger("LEGI_\(a).tar.gz") { _, _ in }
            try appliquer(f, a)
            try? FileManager.default.removeItem(at: f)
        }
    }

    private func retirer(_ p: Set<PartieLocale>) throws {
        let db = try Sqlite(fichier, creer: false, ecriture: true)
        // L'identifiant d'une loi contient TEXT, celui d'un code non.
        if p.contains(.lois) { try db.executer("DELETE FROM articles WHERE code LIKE '%TEXT%'; DROP TABLE IF EXISTS textes;") }
        if p.contains(.codes) { try db.executer("DELETE FROM articles WHERE code NOT LIKE '%TEXT%'; DROP TABLE IF EXISTS plans;") }
        if p.contains(.concorde) { try db.executer("DROP TABLE IF EXISTS concordances;") }
        try db.noter(parties.subtracting(p))
        try db.executer("VACUUM")
    }

    private func installer(_ archive: String, _ voulues: Set<PartieLocale>, _ progres: @escaping (EtapeBase) -> Void) throws {
        try verifierPlace(5)
        let f = try telecharger("Freemium_legi_global_\(archive).tar.gz") { progres(.telechargement(recus: $0, total: $1)) }
        // La base en service n'est remplacée qu'une fois la nouvelle complète.
        let neuve = dossier.appendingPathComponent("legi.nouvelle.sqlite")
        try? FileManager.default.removeItem(at: neuve)
        do {
            let db = try Sqlite(neuve, creer: true)
            try db.executer("PRAGMA journal_mode=OFF; PRAGMA synchronous=OFF; BEGIN;"
                + "CREATE TABLE articles(id TEXT PRIMARY KEY, code TEXT, num TEXT, etat TEXT, debut TEXT, fin TEXT, groupe TEXT, compresse INTEGER, texte BLOB) WITHOUT ROWID;"
                + "CREATE TABLE textes(id TEXT PRIMARY KEY, nature TEXT, num TEXT, date TEXT, titre TEXT) WITHOUT ROWID;"
                + (voulues.contains(.codes) ? Self.tablePlans : "")
                + "CREATE TABLE infos(cle TEXT PRIMARY KEY, valeur TEXT);" + (voulues.contains(.concorde) ? Self.tableConcordances : ""))
            try db.noter(voulues)
            let n = try integrer(f, dans: db) { progres(.lecture(articles: $0, part: $1)) }
            guard n > 0 else {
                try? FileManager.default.removeItem(at: f)
                throw Erreur("aucun article trouvé dans l'archive officielle")
            }
            progres(.finition)
            try db.executer("CREATE INDEX parNumero ON articles(code,num); CREATE INDEX parGroupe ON articles(groupe);"
                + "CREATE INDEX texteParNumero ON textes(num); CREATE INDEX texteParDate ON textes(date);")
            try db.modifier("INSERT INTO infos VALUES('archive',?)", [.texte(archive)])
            try db.executer("COMMIT")
        }
        if installee { try FileManager.default.removeItem(at: fichier) }
        try FileManager.default.moveItem(at: neuve, to: fichier)
        try? FileManager.default.removeItem(at: f)
    }

    private func appliquer(_ f: URL, _ archive: String) throws {
        let db = try Sqlite(fichier, creer: false, ecriture: true)
        try db.executer("BEGIN IMMEDIATE")
        do {
            // Les suppressions d'abord : un article déplacé figure aussi parmi les ajouts.
            var octets = Data()
            try extraire(f, ["*liste_suppression*"]) { octets.append($0) }
            let liste = String(decoding: octets, as: UTF8.self), concorde = db.aLaTable("concordances"), plans = db.aLaTable("plans")
            let re = try! NSRegularExpression(pattern: "LEGIARTI\\d{12}")
            for m in re.matches(in: liste, range: NSRange(location: 0, length: (liste as NSString).length)) {
                let id = (liste as NSString).substring(with: m.range)
                try db.modifier("DELETE FROM articles WHERE id=?", [.texte(id)])
                if concorde { try db.modifier("DELETE FROM concordances WHERE id=?", [.texte(id)]) }
                if plans { try db.modifier("DELETE FROM plans WHERE id=?", [.texte(id)]) }
            }
            _ = try integrer(f, dans: db) { _, _ in }
            try db.modifier("REPLACE INTO infos VALUES('archive',?)", [.texte(archive)])
            try db.executer("COMMIT")
        } catch {
            try? db.executer("ROLLBACK")
            throw error
        }
    }

    private func integrer(_ archive: URL, dans db: Sqlite, _ progres: (Int, Double) -> Void) throws -> Int {
        var total = 0, part = 0.0, dernier = Date()
        var connus = Set<String>()
        let voulues = db.parties ?? (db.aLaTable("textes") ? [.codes, .lois] : [.codes])
        let concorde = voulues.contains(.concorde) && db.aLaTable("concordances")
        let plans = voulues.contains(.codes) && db.aLaTable("plans"), jour = jourISO(Date())
        var motifs: [String] = []
        if voulues.contains(.codes) { motifs.append("*/code_en_vigueur/*/LEGIARTI*.xml") }
        if voulues.contains(.lois) { motifs.append("*/TNC_en_vigueur/*/LEGIARTI*.xml") }
        try parcourir(archive, motifs, fin: "</ARTICLE>", avance: { part = $0 }) { p in
            guard let (code, a, loi) = Self.analyser(p) else { return }
            if let l = loi, connus.insert(l.id).inserted {
                try db.modifier("REPLACE INTO textes VALUES(?,?,?,?,?)", [.texte(l.id), .texte(l.nature), .texte(l.num), .texte(l.date), .texte(l.titre)])
            }
            let (texte, compresse) = compresser(a.texte)
            try db.modifier("REPLACE INTO articles VALUES(?,?,?,?,?,?,?,?,?)",
                            [.texte(a.id), .texte(code), .texte(a.num), .texte(a.etat), .texte(a.debut), .texte(a.fin), .texte(a.groupe),
                             .entier(compresse ? 1 : 0), .donnees(texte)])
            if concorde { try garderConcordances(a.id, Self.concordances(p), dans: db) }
            // Seuls les articles en vigueur ont une place dans le plan actuel du code.
            if plans, loi == nil {
                if a.fin > jour, let chemin = Self.plan(p, jour: jour) { try db.modifier("REPLACE INTO plans VALUES(?,?)", [.texte(a.id), .texte(chemin)]) } else {
                    try db.modifier("DELETE FROM plans WHERE id=?", [.texte(a.id)])
                }
            }
            total += 1
            if total % 100 == 0, -dernier.timeIntervalSinceNow > 0.5 { (dernier, _) = (Date(), progres(total, part)) }
        }
        return total
    }

    /// Extrait un article de son XML. Renvoie nil pour un code que le détecteur ne connaît pas, et pour les arrêtés, trop nombreux.
    static func analyser(_ p: UnsafeRawBufferPointer) -> (code: String, article: ArticleLegi, loi: TexteLegi?)? {
        func entre(_ a: String, _ b: String, de: Int = 0, a fin: Int? = nil) -> Range<Int>? {
            let a = Array(a.utf8), b = Array(b.utf8), fin = fin ?? p.count
            guard let i = position(a, dans: p, de: de, a: fin), let j = position(b, dans: p, de: i + a.count, a: fin) else { return nil }
            return (i + a.count)..<j
        }
        func texte(_ r: Range<Int>?) -> String? { r.map { String(decoding: p[$0], as: UTF8.self) } }
        guard let contexte = entre("<TEXTE ", ">"), let nature = texte(entre(" nature=\"", "\"", de: contexte.lowerBound, a: contexte.upperBound)) else { return nil }
        let estLoi = ["LOI", "ORDONNANCE", "DECRET", "CONSTITUTION"].contains { nature.hasPrefix($0) }
        guard estLoi || nature == "CODE" else { return nil }
        guard let id = texte(entre("<ID>", "</ID>")), let num = texte(entre("<NUM>", "</NUM>")),
              let debut = texte(entre("<DATE_DEBUT>", "</DATE_DEBUT>")),
              let fin = texte(entre("<DATE_FIN>", "</DATE_FIN>")),
              let titre = texte(entre("c_titre_court=\"", "\"")) else { return nil }
        let etat = texte(entre("<ETAT>", "</ETAT>")) ?? ""
        var loi: TexteLegi?
        if estLoi {
            func attribut(_ n: String) -> String { texte(entre(" \(n)=\"", "\"", de: contexte.lowerBound - 1, a: contexte.upperBound + 1)) ?? "" }
            // Le premier titre est celui du Journal officiel ; le suivant, celui de la version consolidée la plus récente.
            var complet = titre, i = contexte.upperBound
            for _ in 0..<2 {
                guard let t = entre("<TITRE_TXT", "</TITRE_TXT>", de: i), let d = entre(">", "</TITRE_TXT>", de: t.lowerBound) else { break }
                complet = texte(d) ?? complet
                i = t.upperBound
            }
            guard !attribut("cid").isEmpty else { return nil }
            loi = TexteLegi(id: attribut("cid"), nature: nature, num: attribut("num").trimmingCharacters(in: .whitespaces), date: attribut("date_signature"), titre: texteBrut(complet))
        }
        guard let code = loi?.id ?? codePourTitre(titre) else { return nil }
        var groupe = id
        if let v = entre("<VERSIONS>", "</VERSIONS>") {
            var i = v.lowerBound
            while let l = entre("<LIEN_ART", "/>", de: i, a: v.upperBound) {
                if let n = texte(entre(" id=\"", "\"", de: l.lowerBound, a: l.upperBound)), n < groupe { groupe = n }
                i = l.upperBound
            }
        }
        var contenu = ""
        if let b = entre("<BLOC_TEXTUEL>", "</BLOC_TEXTUEL>") { contenu = texte(entre("<CONTENU>", "</CONTENU>", de: b.lowerBound, a: b.upperBound)) ?? "" }
        // Article sans dates : il modifie d'autres textes et n'a pas de contenu propre. On garde la liste de ce qu'il touche.
        if estLoi, debut >= fin, let liens = entre("<LIENS>", "</LIENS>") {
            var i = liens.lowerBound
            while let l = entre("<LIEN ", "</LIEN>", de: i, a: liens.upperBound) {
                if texte(entre(" sens=\"", "\"", de: l.lowerBound - 1, a: l.upperBound)) == "cible", let d = entre(">", "</LIEN>", de: l.lowerBound), let t = texte(d) { contenu += "<p>\(t)</p>" }
                i = l.upperBound
            }
        }
        return (code, ArticleLegi(id: id, num: num.trimmingCharacters(in: .whitespacesAndNewlines).replacingOccurrences(of: ". ", with: ""),
                                  etat: etat, debut: debut, fin: fin, groupe: groupe, texte: contenu, code: code), loi)
    }

    /// Noms des codes dans detecteur.js, remplis au lancement.
    static var codes: [String: String] = [:]

    static func codePourTitre(_ titre: String) -> String? {
        // « Code général des impôts, CGI. » mais pas « Code général des impôts, annexe I, CGIAN1. »
        let t = cle(titre)
        return t.contains("annexe") ? nil : codes[t] ?? codes[cle(titre.components(separatedBy: ",")[0])]
    }
    static func cle(_ s: String) -> String {
        String(s.folding(options: [.diacriticInsensitive, .caseInsensitive], locale: Locale(identifier: "fr_FR")).lowercased()
            .replacingOccurrences(of: "&apos;", with: "'").replacingOccurrences(of: "’", with: "'").filter { $0.isLetter || $0 == "'" })
    }

}
