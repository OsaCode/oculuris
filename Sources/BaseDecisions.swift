import Foundation

/// Une décision du Conseil constitutionnel, du Conseil d'État, du Tribunal des conflits, d'une cour administrative d'appel ou de la Cour de cassation.
struct DecisionLocale {
    var id: String
    /// « CC », « CE », « TC », « CAA » ou « CASS »
    var juridiction: String
    /// Nom complet, ville comprise pour une cour d'appel.
    var nomJuridiction: String
    var formation: String
    /// « 298348 », « 17PA01234 », « 71-44 DC », « 07-21.881 »
    var num: String
    var date: String
    /// A : recueil Lebon, B : mentionnée aux tables, C : inédite. P et I : arrêt de la Cour de cassation publié au Bulletin, ou inédit.
    var publication: String
    var titre: String
    var solution: String
    var themes: String
    var resume: String
    var texte: String

    var mentionPublication: String? { ["A": "Publié au recueil Lebon", "B": "Mentionné aux tables du recueil Lebon", "C": "Inédit au recueil Lebon", "P": "Publié au Bulletin", "I": "Inédit"][String(publication.prefix(1))] }
    var lien: URL? { URL(string: "https://www.legifrance.gouv.fr/\(juridiction == "CC" ? "cons" : juridiction == "CASS" ? "juri" : "ceta")/id/\(id)") }
}

/// Copie locale d'une des bases CONSTIT, JADE, CASS et INCA de la DILA.
struct BaseDecisions: SourceOfficielle {
    private static let racine = Reserve.habituelle.dossier.deletingLastPathComponent()
    static let constit = BaseDecisions(fonds: "CONSTIT", dossier: racine.appendingPathComponent("Conseil constitutionnel", isDirectory: true),
                                       source: "https://echanges.dila.gouv.fr/OPENDATA/CONSTIT/")
    static let administratives = BaseDecisions(fonds: "JADE", dossier: racine.appendingPathComponent("Juridictions administratives", isDirectory: true),
                                               source: "https://echanges.dila.gouv.fr/OPENDATA/JADE/")
    static let cassation = BaseDecisions(fonds: "CASS", dossier: racine.appendingPathComponent("Cour de cassation", isDirectory: true),
                                         source: "https://echanges.dila.gouv.fr/OPENDATA/CASS/")
    static let inedits = BaseDecisions(fonds: "INCA", dossier: racine.appendingPathComponent("Cour de cassation (inédits)", isDirectory: true),
                                       source: "https://echanges.dila.gouv.fr/OPENDATA/INCA/")
    static func pour(_ juridiction: String) -> (base: BaseDecisions, partie: PartieLocale) {
        juridiction == "CC" ? (constit, .constit) : (administratives, juridiction == "CAA" ? .caa : .ce)
    }

    let fonds: String
    let dossier: URL
    let source: String
    var nomFichier: String { fonds.lowercased() + ".sqlite" }

    var parties: Set<PartieLocale> {
        guard installee, let db = try? Sqlite(fichier, creer: false) else { return [] }
        return db.parties ?? []
    }

    // MARK: Consultation

    /// Par numéro ou par date. Une même décision a parfois été publiée deux fois : on garde la plus récente.
    func decisions(_ juridiction: String, numero: String? = nil, date: String? = nil) -> [DecisionLocale] {
        guard installee, let db = try? Sqlite(fichier, creer: false) else { return [] }
        var r: [DecisionLocale] = []
        if let numero {
            let cle = Self.numeros(numero).first ?? numero
            r = (try? db.lignes(Self.colonnes + "JOIN numeros n ON n.id=d.id WHERE n.num=? AND juridiction=? ORDER BY d.id DESC LIMIT 20", [cle, juridiction], Self.lire)) ?? []
            // « 61-1 » existe en plusieurs natures : DC, QPC, avis…
            if let nature = numero.split(separator: " ").dropFirst().last.map(String.init), r.contains(where: { $0.num.hasSuffix(" " + nature) }) { r.removeAll { !$0.num.hasSuffix(" " + nature) } }
        } else if let date {
            // Une date citée sans numéro vise presque toujours une décision publiée ; les inédites ne servent qu'à défaut.
            for filtre in ["CC", "CASS"].contains(juridiction) ? [""] : ["AND publication='A' ", "AND publication='B' ", ""] where r.isEmpty {
                r = (try? db.lignes(Self.colonnes + "WHERE date=? AND juridiction=? \(filtre)ORDER BY d.id DESC LIMIT 60", [date, juridiction], Self.lire)) ?? []
            }
        }
        var vus = Set<String>()
        return r.filter { vus.insert($0.num.isEmpty ? $0.id : $0.num + $0.date + $0.formation).inserted }
    }

    /// Les arrêts de la Cour de cassation d'un jour, `limite` au plus. Les résumés sont survolés d'abord, et les textes intégraux,
    /// bien plus lourds, ne sont lus que pour les arrêts les plus proches des notes.
    /// `complet` est faux si, faute de résumés, le choix n'a pas pu se faire sur le contexte.
    func arretsDuJour(_ date: String, formation: String?, proche: String, large: String, limite: Int = 60) -> (arrets: [DecisionLocale], complet: Bool) {
        guard installee, let db = try? Sqlite(fichier, creer: false) else { return ([], true) }
        var condition = "WHERE date=? AND juridiction='CASS' ", valeurs = [date]
        if let f = formation, f != "Chambre des requêtes" {
            condition += f == "Chambre civile" ? "AND formation LIKE ? " : "AND formation=? "
            valeurs.append(f == "Chambre civile" ? "%chambre civile" : f)
        }
        var l = (try? db.lignes("SELECT id,num,formation,themes,resume FROM decisions \(condition)ORDER BY id DESC LIMIT 1000", valeurs) {
            (id: $0.texte(0), num: $0.texte(1), formation: $0.texte(2), themes: $0.texte(3), resume: $0.texte(4))
        }) ?? []
        // Les arrêts avec résumé d'abord, car ce sont ceux qu'on cite.
        if l.contains(where: { !$0.resume.isEmpty }) { l.removeAll { $0.resume.isEmpty } }
        // Les arrêts du XIXe siècle n'ont pas de numéro : sans autre candidat, ce n'est pas gênant.
        if l.count > 1 { l.removeAll { $0.num.isEmpty } }
        var vus = Set<String>()
        l = l.filter { vus.insert($0.num + $0.formation).inserted }
        var complet = true
        if l.count > limite {
            complet = l.contains { !$0.resume.isEmpty }
            if complet { l = Contexte.classer(proche: proche, large: large, l.map { ($0.themes, $0.resume, "") }).ordre.map { l[$0] } }
            l = Array(l.prefix(limite))
        }
        guard !l.isEmpty else { return ([], true) }
        let lus = (try? db.lignes("\(Self.colonnes)WHERE d.id IN (\(l.map { _ in "?" }.joined(separator: ",")))", l.map(\.id), Self.lire)) ?? []
        let parId = Dictionary(lus.map { ($0.id, $0) }, uniquingKeysWith: { a, _ in a })
        return (l.compactMap { parId[$0.id] }, complet)
    }

    private static let colonnes = "SELECT d.id,juridiction,nom,formation,d.num,date,publication,titre,solution,themes,resume,compresse,texte FROM decisions d "
    private static func lire(_ l: Sqlite.Ligne) -> DecisionLocale {
        DecisionLocale(id: l.texte(0), juridiction: l.texte(1), nomJuridiction: l.texte(2), formation: l.texte(3), num: l.texte(4), date: l.texte(5), publication: l.texte(6),
                       titre: l.texte(7), solution: l.texte(8), themes: l.texte(9), resume: l.texte(10),
                       texte: String(decoding: decompresser(l.donnees(12), l.entier(11) == 1), as: UTF8.self))
    }

    /// Le numéro tel qu'on le cherche. « 63099 ! 58711 » en donne deux, « 2010-14/22 QPC » aussi, « 00012 » devient « 12 ».
    static func numeros(_ s: String) -> [String] {
        var annee = "", r: [String] = []
        for m in s.uppercased().replacingOccurrences(of: ".", with: "").split(whereSeparator: { !($0.isLetter || $0.isNumber || $0 == "-") }).map(String.init) {
            guard m.contains(where: \.isNumber) else { continue }
            if let t = m.firstIndex(of: "-"), t != m.startIndex { annee = String(m[..<t]); r.append(m) } else if !annee.isEmpty { r.append(annee + "-" + m) } else {
                let court = String(m.drop { $0 == "0" })
                r.append(court.isEmpty ? m : court)
            }
        }
        return r
    }

    // MARK: Installation et mises à jour

    func actualiser(complete: Bool, voulues: Set<PartieLocale>, progres: @escaping (EtapeBase) -> Void) throws {
        try FileManager.default.createDirectory(at: dossier, withIntermediateDirectories: true)
        let presentes = parties
        let aGarder = complete ? voulues : presentes
        if !presentes.isSubset(of: aGarder), !presentes.isDisjoint(with: aGarder) { try retirer(presentes.subtracting(aGarder), aGarder.intersection(presentes)) }
        let (globale, quotidiennes) = try listerArchives(fonds)
        var depuis = aGarder.isSubset(of: presentes) ? horodatage : nil
        // Une archive complète plus récente et aucune mise à jour antérieure en ligne : il manque peut-être des jours.
        if let d = depuis, globale > d, (quotidiennes.first ?? globale) > d { depuis = nil }
        if depuis == nil {
            guard complete || fonds == "CONSTIT" else { throw Erreur("la base est trop ancienne pour être mise à jour : clique sur le bouton dans les réglages") }
            try installer(globale, aGarder, progres)
            depuis = globale
        }
        let restantes = quotidiennes.filter { $0 > depuis! }
        for (i, a) in restantes.enumerated() {
            try verifierAnnulation()
            progres(.misesAJour(faites: i, total: restantes.count))
            let f = try telecharger("\(fonds)_\(a).tar.gz") { _, _ in }
            try appliquer(f, a)
            try? FileManager.default.removeItem(at: f)
        }
    }

    private func retirer(_ p: Set<PartieLocale>, _ restantes: Set<PartieLocale>) throws {
        let db = try Sqlite(fichier, creer: false, ecriture: true)
        for x in p { try db.executer("DELETE FROM decisions WHERE juridiction " + (x == .caa ? "= 'CAA'" : "IN ('CE','TC')")) }
        try db.executer("DELETE FROM numeros WHERE id NOT IN (SELECT id FROM decisions)")
        try db.noter(restantes)
        try db.executer("VACUUM")
    }

    private func installer(_ archive: String, _ voulues: Set<PartieLocale>, _ progres: @escaping (EtapeBase) -> Void) throws {
        try verifierPlace(["CONSTIT": 1, "CASS": 2, "INCA": 3][fonds] ?? 5)
        let f = try telecharger("Freemium_\(fonds.lowercased())_global_\(archive).tar.gz") { progres(.telechargement(recus: $0, total: $1)) }
        let neuve = dossier.appendingPathComponent("nouvelle.sqlite")
        try? FileManager.default.removeItem(at: neuve)
        do {
            let db = try Sqlite(neuve, creer: true)
            try db.executer("PRAGMA journal_mode=OFF; PRAGMA synchronous=OFF; BEGIN;"
                + "CREATE TABLE decisions(id TEXT PRIMARY KEY, juridiction TEXT, nom TEXT, formation TEXT, num TEXT, date TEXT, publication TEXT, titre TEXT, solution TEXT, themes TEXT, resume TEXT, compresse INTEGER, texte BLOB);"
                + "CREATE TABLE numeros(num TEXT, id TEXT, PRIMARY KEY(num,id)) WITHOUT ROWID;"
                + "CREATE TABLE infos(cle TEXT PRIMARY KEY, valeur TEXT);")
            try db.noter(voulues)
            guard try integrer(f, dans: db, { progres(.lecture(articles: $0)) }) > 0 else {
                try? FileManager.default.removeItem(at: f)
                throw Erreur("aucune décision trouvée dans l'archive officielle")
            }
            try db.executer("CREATE INDEX parDate ON decisions(date,juridiction,publication); CREATE INDEX numeroParId ON numeros(id);")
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
            var octets = Data()
            try extraire(f, ["*liste_suppression*"]) { octets.append($0) }
            let liste = String(decoding: octets, as: UTF8.self)
            let re = try! NSRegularExpression(pattern: "(CETA|CONS|JURI)TEXT\\d{12}")
            for m in re.matches(in: liste, range: NSRange(location: 0, length: (liste as NSString).length)) { try effacer((liste as NSString).substring(with: m.range), db) }
            _ = try integrer(f, dans: db) { _ in }
            try db.modifier("REPLACE INTO infos VALUES('archive',?)", [.texte(archive)])
            try db.executer("COMMIT")
        } catch {
            try? db.executer("ROLLBACK")
            throw error
        }
    }

    private func effacer(_ id: String, _ db: Sqlite) throws {
        try db.modifier("DELETE FROM decisions WHERE id=?", [.texte(id)])
        try db.modifier("DELETE FROM numeros WHERE id=?", [.texte(id)])
    }

    private func integrer(_ archive: URL, dans db: Sqlite, _ progres: (Int) -> Void) throws -> Int {
        let voulues = db.parties ?? []
        var total = 0
        let (prefixe, racine) = ["CONSTIT": ("CONSTEXT", "CONSTIT"), "JADE": ("CETATEXT", "ADMIN")][fonds] ?? ("JURITEXT", "JUDI")
        try parcourir(archive, ["*/\(prefixe)*.xml"], fin: "</TEXTE_JURI_\(racine)>") { p in
            guard let d = Self.analyser(p, voulues, fonds) else { return }
            let (texte, compresse) = compresser(d.texte)
            // Avec un index sur `id`, l'effacement ne coûte rien ; pendant l'installation, il n'y a rien à effacer.
            try db.modifier("DELETE FROM numeros WHERE id=? AND EXISTS(SELECT 1 FROM decisions WHERE id=?)", [.texte(d.id), .texte(d.id)])
            try db.modifier("REPLACE INTO decisions VALUES(?,?,?,?,?,?,?,?,?,?,?,?,?)",
                            [.texte(d.id), .texte(d.juridiction), .texte(d.nomJuridiction), .texte(d.formation), .texte(d.num), .texte(d.date), .texte(d.publication), .texte(d.titre),
                             .texte(d.solution), .texte(d.themes), .texte(d.resume), .entier(compresse ? 1 : 0), .donnees(texte)])
            for n in Set(Self.numeros(d.num)) { try db.modifier("INSERT OR IGNORE INTO numeros VALUES(?,?)", [.texte(n), .texte(d.id)]) }
            total += 1
            if total % 5000 == 0 { progres(total) }
        }
        return total
    }

    static func juridiction(_ nom: String) -> String? {
        let n = nom.folding(options: [.diacriticInsensitive, .caseInsensitive], locale: Locale(identifier: "fr_FR")).lowercased()
        if n.hasPrefix("conseil constitutionnel") { return "CC" }
        if n.hasPrefix("conseil d") { return "CE" }
        if n.contains("conflits") { return "TC" }
        if n.hasPrefix("caa") || n.hasPrefix("cour administrative d'appel") { return "CAA" }
        return nil
    }

    /// Codes de la DILA et noms du détecteur.
    private static let formations = [
        "CHAMBRE_CIVILE_1": "1re chambre civile", "CHAMBRE_CIVILE_2": "2e chambre civile", "CHAMBRE_CIVILE_3": "3e chambre civile", "CHAMBRE_COMMERCIALE": "Chambre commerciale",
        "CHAMBRE_SOCIALE": "Chambre sociale", "CHAMBRE_CRIMINELLE": "Chambre criminelle", "ASSEMBLEE_PLENIERE": "Assemblée plénière", "CHAMBRE_MIXTE": "Chambre mixte",
        "CHAMBRES_REUNIES": "Chambres réunies", "AVIS": "Avis",
    ]

    /// Renvoie nil pour une juridiction que l'on ne garde pas.
    static func analyser(_ p: UnsafeRawBufferPointer, _ voulues: Set<PartieLocale>, _ fonds: String) -> DecisionLocale? {
        func plage(_ a: String, _ b: String, de: Int = 0) -> Range<Int>? {
            let a = Array(a.utf8), b = Array(b.utf8)
            guard let i = position(a, dans: p, de: de, a: p.count), let j = position(b, dans: p, de: i + a.count, a: p.count) else { return nil }
            return (i + a.count)..<j
        }
        func champ(_ b: String) -> String {
            let brut = plage("<\(b)>", "</\(b)>").map { String(decoding: p[$0], as: UTF8.self) } ?? ""
            return texteBrut(brut).trimmingCharacters(in: .whitespacesAndNewlines)
        }
        func tous(_ b: String) -> [String] {
            var r: [String] = [], i = 0
            while let o = plage("<\(b) ", "</\(b)>", de: i) {
                let t = String(decoding: p[o], as: UTF8.self)
                if let f = t.firstIndex(of: ">") { r.append(propre(String(t[t.index(after: f)...]))) }
                i = o.upperBound
            }
            return r.filter { !$0.isEmpty }
        }
        let nom = champ("JURIDICTION")
        if fonds == "CASS" || fonds == "INCA" {
            // Le Tribunal des conflits vient de la base administrative.
            guard nom.lowercased().hasPrefix("cour de cassation"), !champ("ID").isEmpty else { return nil }
            var pourvois: [String] = [], i = 0
            while let o = plage("<NUMERO_AFFAIRE>", "</NUMERO_AFFAIRE>", de: i) {
                let n = String(decoding: p[o], as: UTF8.self).trimmingCharacters(in: .whitespacesAndNewlines).replacingOccurrences(of: ".", with: "")
                // « 07-21881 » s'écrit « 07-21.881 ».
                pourvois.append(n.range(of: "^\\d{2}-\\d{5}$", options: .regularExpression) != nil ? n.dropLast(3) + "." + n.suffix(3) : n)
                i = o.upperBound
            }
            let bloc = plage("<BLOC_TEXTUEL>", "</BLOC_TEXTUEL>").map { String(decoding: p[$0], as: UTF8.self) } ?? ""
            let f = champ("FORMATION")
            return DecisionLocale(id: champ("ID"), juridiction: "CASS", nomJuridiction: nom, formation: formations[f] ?? f.replacingOccurrences(of: "_", with: " ").capitalized,
                                  num: pourvois.joined(separator: " "), date: champ("DATE_DEC"), publication: fonds == "CASS" ? "P" : "I", titre: propre(champ("TITRE")),
                                  solution: champ("SOLUTION"), themes: tous("SCT").joined(separator: "\n"), resume: tous("ANA").joined(separator: "\n\n"), texte: propre(bloc))
        }
        guard let j = juridiction(nom), voulues.contains(BaseDecisions.pour(j).partie), !champ("ID").isEmpty else { return nil }
        var num = champ("NUMERO")
        if j == "CC" { num = num.trimmingCharacters(in: CharacterSet(charactersIn: " /")) + " " + champ("NATURE") }
        let date = champ("DATE_DEC")
        let bloc = plage("<BLOC_TEXTUEL>", "</BLOC_TEXTUEL>").map { String(decoding: p[$0], as: UTF8.self) } ?? ""
        return DecisionLocale(id: champ("ID"), juridiction: j, nomJuridiction: nom, formation: champ("FORMATION"), num: num, date: date == "2999-01-01" ? "" : date,
                              publication: champ("PUBLI_RECUEIL"), titre: propre(champ("TITRE")), solution: champ("SOLUTION"),
                              themes: tous("SCT").map(sansCode).joined(separator: "\n"), resume: tous("ANA").map(sansCode).joined(separator: "\n\n"), texte: propre(bloc))
    }

    /// Les résumés administratifs commencent par un code de classement : « 37-04-04-01 En vertu… ».
    private static func sansCode(_ s: String) -> String {
        s.replacingOccurrences(of: "^(?:z?\\d{2}(?:-[0-9A-Z]{2,})*z?[,;\\s]+)+(?=\\S)", with: "", options: .regularExpression)
    }

    /// Dans ces deux bases, les entités sont parfois codées deux fois (« &amp;nbsp; »).
    private static func propre(_ s: String) -> String {
        var t = s.replacingOccurrences(of: "\n", with: " ").replacingOccurrences(of: "\t", with: " ").replacingOccurrences(of: "&amp;", with: "&")
        t = texteBrut(t).replacingOccurrences(of: "\u{a0}", with: " ")
        return t.replacingOccurrences(of: " {2,}", with: " ", options: .regularExpression).replacingOccurrences(of: "\n ", with: "\n")
    }
}
