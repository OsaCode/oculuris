import Foundation

/// Règlement, directive ou décision de l'Union, tel que publié par son Office des publications.
struct ActeUE {
    var celex: String
    /// Identifiant du texte lu : « 02011L0083-20220528 » pour une version consolidée, sinon celui de l'acte d'origine.
    var version: String
    var titre: String
    var articles: [ArticleTraite]
    /// Pour un acte abrogé : la « version » qui l'annonce, datée du jour de l'abrogation, et le texte qui le remplace.
    var abrogation: (version: String, par: String)?

    private static func jour(_ version: String) -> String? {
        guard version.hasPrefix("0"), let j = version.split(separator: "-").last, j.count == 8 else { return nil }
        return "\(j.prefix(4))-\(j.dropFirst(4).prefix(2))-\(j.suffix(2))"
    }
    var abrogeLe: String? { abrogation.flatMap { Self.jour($0.version) } }
    /// Les trois informations tiennent dans la colonne « version » de la base.
    var versionEcrite: String { abrogation.map { "\(version);\($0.version);\($0.par)" } ?? version }
    mutating func lireVersion(_ s: String) {
        let p = s.split(separator: ";", maxSplits: 2, omittingEmptySubsequences: false).map(String.init)
        version = p[0]
        abrogation = p.count == 3 ? (p[1], p[2]) : nil
    }
    /// Jour de la version consolidée ; nil pour le texte d'origine.
    var consolideAu: String? { Self.jour(version) }
    func article(_ num: String) -> ArticleTraite? { articles.first { $0.num == num } }
}

/// Accès de l'Office des publications (Cellar) prévu pour les programmes : pas de compte, pas de clé.
enum OfficeUE {
    struct Fichier {
        var version: String
        var titre: String
        var adresses: [String]
        /// Versions plus anciennes, de la plus récente à la plus ancienne.
        var anterieures: [Fichier] = []
    }

    private static func demander(_ select: String) throws -> [[String]] {
        let q = "PREFIX xsd: <http://www.w3.org/2001/XMLSchema#> PREFIX cdm: <http://publications.europa.eu/ontology/cdm#> " + select
        let d = try BaseActes.habituelle.executer("/usr/bin/curl", ["-sSL", "--fail", "--retry", "2", "--max-time", "120", "-A", BaseTraites.agent,
            "--data-urlencode", "query=" + q, "--data-urlencode", "format=text/csv", "https://publications.europa.eu/webapi/rdf/sparql"])
        return Array(csv(String(decoding: d, as: UTF8.self)).dropFirst())
    }

    static func csv(_ s: String) -> [[String]] {
        var lignes: [[String]] = [], ligne: [String] = [], champ = "", guillemets = false
        let c = Array(s.unicodeScalars)
        var i = 0
        while i < c.count {
            let x = c[i]
            if guillemets {
                if x != "\"" { champ.unicodeScalars.append(x) } else if i + 1 < c.count, c[i + 1] == "\"" { champ += "\""; i += 1 } else { guillemets = false }
            } else if x == "\"" { guillemets = true } else if x == "," { ligne.append(champ); champ = "" } else if x == "\n" {
                ligne.append(champ)
                lignes.append(ligne)
                (ligne, champ) = ([], "")
            } else if x != "\r" { champ.unicodeScalars.append(x) }
            i += 1
        }
        if !champ.isEmpty || !ligne.isEmpty { lignes.append(ligne + [champ]) }
        return lignes
    }

    private static func valeurs(_ l: [String]) -> String { l.map { "\"\($0)\"^^xsd:string" }.joined(separator: " ") }

    /// Pour chaque acte, la dernière version consolidée déjà applicable, ou à défaut le texte d'origine.
    static func trouver(_ celex: [String], aujourdhui: String) throws -> [String: Fichier] {
        // Un numéro CELEX vient du texte lu à l'écran : rien d'autre ne doit entrer dans la requête.
        let sûrs = celex.filter { $0.range(of: "^[0-9A-Z/]+$", options: .regularExpression) != nil }
        guard !sûrs.isEmpty else { return [:] }
        var candidats: [String: [String]] = [:]
        let actes = sûrs.filter { $0.hasPrefix("3") }
        if !actes.isEmpty {
            let jour = aujourdhui.replacingOccurrences(of: "-", with: "")
            for l in try demander("SELECT DISTINCT ?a ?c WHERE { VALUES ?a { \(valeurs(actes)) } ?x cdm:resource_legal_id_celex ?a . ?w cdm:act_consolidated_consolidates_resource_legal ?x ; cdm:resource_legal_id_celex ?c }") where l.count == 2 {
                // Une version consolidée de cet acte, et non d'un acte qu'il modifie ; les versions futures sont écartées.
                let p = l[1].split(separator: "-")
                guard p.count == 2, p[0] == "0" + l[0].dropFirst(), p[1].count == 8, p[1] <= jour else { continue }
                candidats[l[0], default: []].append(l[1])
            }
        }
        // Deux versions candidates au plus : la dernière n'a pas toujours de texte français lisible.
        let choix = Dictionary(uniqueKeysWithValues: Set(sûrs).map { ($0, Array((candidats[$0] ?? []).sorted(by: >).prefix(2)) + [$0]) })
        var fichiers: [String: Fichier] = [:]
        for l in try demander("SELECT DISTINCT ?c ?i ?u WHERE { VALUES ?c { \(valeurs(choix.values.flatMap { $0 })) } ?w cdm:resource_legal_id_celex ?c . ?e cdm:expression_belongs_to_work ?w ; cdm:expression_uses_language <http://publications.europa.eu/resource/authority/language/FRA> . OPTIONAL { ?e cdm:expression_title ?u } ?m cdm:manifestation_manifests_expression ?e ; cdm:manifestation_type ?t . ?i cdm:item_belongs_to_manifestation ?m FILTER(CONTAINS(STR(?t), \"html\")) }") where l.count == 3 {
            var f = fichiers[l[0]] ?? Fichier(version: l[0], titre: l[2], adresses: [])
            if l[1].hasPrefix("http://publications.europa.eu/") || l[1].hasPrefix("https://publications.europa.eu/"), !f.adresses.contains(l[1]) { f.adresses.append(l[1]) }
            fichiers[l[0]] = f
        }
        var r: [String: Fichier] = [:]
        for (c, versions) in choix {
            var l = versions.compactMap { fichiers[$0] }.filter { !$0.adresses.isEmpty }
            for i in l.indices { l[i].adresses.sort() }
            guard var f = l.first else { continue }
            f.anterieures = Array(l.dropFirst())
            if let o = fichiers[c]?.titre, !o.isEmpty { f.titre = o }
            r[c] = f
        }
        return r
    }

    static func lignes(_ f: Fichier) throws -> [String] {
        // Un même document existe parfois sous deux formes (html et xhtml) : on n'en lit qu'une.
        let forme = f.adresses[0].split(separator: "/").dropLast().joined(separator: "/")
        return try f.adresses.filter { $0.split(separator: "/").dropLast().joined(separator: "/") == forme }.flatMap { u in
            BaseTraites.lignes(html: try BaseActes.habituelle.executer("/usr/bin/curl", ["-sSL", "--fail", "--retry", "2", "--max-time", "120", "-A", BaseTraites.agent, u.replacingOccurrences(of: "http://", with: "https://")]))
        }
    }

    static func telecharger(_ celex: String, _ f: Fichier) throws -> ActeUE {
        let texte = try lignes(f)
        if let l = decouper(texte) { return ActeUE(celex: celex, version: f.version, titre: f.titre, articles: l) }
        // Un acte abrogé a une dernière « version » sans article, qui dit seulement par quoi il est remplacé.
        let annonce = texte.firstIndex { $0.range(of: "^abrogée? par ?:?$", options: [.regularExpression, .caseInsensitive]) != nil }
        let par = annonce.flatMap { i in texte[i...].first { $0.range(of: "^(?:Règlement|Directive|Décision)", options: [.regularExpression, .caseInsensitive]) != nil } }
        for a in f.anterieures {
            guard let l = decouper(try lignes(a)) else { continue }
            return ActeUE(celex: celex, version: a.version, titre: f.titre, articles: l, abrogation: annonce == nil ? nil : (f.version, par ?? ""))
        }
        throw Erreur("texte non découpé")
    }

    /// Le nombre d'articles n'est pas connu d'avance : on suit leur numérotation.
    static func decouper(_ brutes: [String]) -> [ArticleTraite]? {
        let suffixe = "(?: (?:bis|ter|quater|quinquies|sexies|septies|octies|nonies|decies|undecies|duodecies|[a-z]))"
        let entete = try! NSRegularExpression(pattern: "^(?:Article|ARTICLE) (premier|PREMIER|1er|\\d{1,3})(\(suffixe)?)(?: ?\\( ?\\d+ ?\\))*\\.?$")
        let colle = try! NSRegularExpression(pattern: "^(.*[.;»]) (Article \\d{1,3})$")
        // Fin du texte, ou notes de bas de page rassemblées à la fin.
        let fin = try! NSRegularExpression(pattern: "^(?:ANNEXES?\\b|Annexe [IVX\\d]|Fait à |En foi de quoi|TABLEAU DE CORRESPONDANCE|\\( ?\\*?\\d+ ?\\) .)")
        let division = try! NSRegularExpression(pattern: "^(?:(?:TITRE|CHAPITRE|PARTIE|SECTION|SOUS-SECTION|Titre|Chapitre|Partie|Section|Sous-section) (?:[IVXL\\d]+|PREMIER|PREMIÈRE|premier|première)(?: ?(?:bis|ter|quater))?\\b(?!.*[.;:,]$)|(?:PREMIÈRE|DEUXIÈME|TROISIÈME|QUATRIÈME) PARTIE)")
        func m(_ re: NSRegularExpression, _ s: String) -> [String]? {
            let n = s as NSString
            return re.firstMatch(in: s, range: NSRange(location: 0, length: n.length)).map { x in (0..<x.numberOfRanges).map { x.range(at: $0).location == NSNotFound ? "" : n.substring(with: x.range(at: $0)) } }
        }
        // Marques de la version consolidée (▼M2, ►C1 … ◄) et appels de note « ( 1 ) ».
        let l = brutes.flatMap { x -> [String] in
            let s = x.replacingOccurrences(of: "[▼►][A-Z]+\\d*\\s?|\\s?◄|\\s*\\( \\d+ \\)", with: "", options: .regularExpression).trimmingCharacters(in: .whitespaces)
            if s.isEmpty { return [] }
            if let c = m(colle, s) { return [c[1], c[2]] }
            return [s]
        }
        let entetes = l.indices.compactMap { i in m(entete, l[i]).map { (ligne: i, n: Int($0[1]) ?? 1, suffixe: $0[2].trimmingCharacters(in: .whitespaces)) } }
        var suites: [[(num: String, texte: [String])]] = [], prochain = 0, precedent = 0, ouvert = false
        for i in l.indices {
            if prochain < entetes.count, entetes[prochain].ligne == i {
                let e = entetes[prochain]
                prochain += 1
                let premier = e.n == 1 && e.suffixe.isEmpty
                // Un acte qui en modifie un autre cite ses articles : « Article 19 bis » au milieu de l'article 1er n'est pas un article de cet acte.
                let bond = e.n > precedent + 1 && entetes[prochain...].prefix { !($0.n == 1 && $0.suffixe.isEmpty) }.contains { $0.n == precedent + 1 && $0.suffixe.isEmpty }
                if premier || (!suites.isEmpty && (e.suffixe.isEmpty ? e.n > precedent && !bond : e.n == precedent)) {
                    if premier { suites.append([]) }
                    let num = e.suffixe.isEmpty ? "\(e.n)" : "\(e.n) \(e.suffixe)"
                    if suites[suites.count - 1].contains(where: { $0.num == num }) { ouvert = false; continue }
                    suites[suites.count - 1].append((num, []))
                    precedent = e.n
                    ouvert = true
                    continue
                }
            }
            if m(fin, l[i]) != nil || m(division, l[i]) != nil { ouvert = false; continue }
            if ouvert { suites[suites.count - 1][suites[suites.count - 1].count - 1].texte.append(l[i]) }
        }
        // La première suite est l'acte lui-même, sauf si c'est un sommaire, bien plus court que la suivante.
        let poids = suites.map { $0.reduce(0) { $0 + $1.texte.reduce(0) { $0 + $1.count } } }
        guard let plusGros = poids.max(), plusGros > 0, let k = poids.firstIndex(where: { $0 * 4 >= plusGros }) else { return nil }
        return suites[k].map { a in
            var t = a.texte.filter { $0.range(of: "^[—–_-]{3,}$", options: .regularExpression) == nil }
            var r = ArticleTraite(num: a.num)
            // « Objet et champ d'application » : une ligne courte, sans ponctuation finale, avant le texte.
            if t.count > 1, t[0].count < 260, let d = t[0].last, !".;:,»".contains(d), t[0].first?.isUppercase == true { r.titre = t.removeFirst() }
            r.texte = t.isEmpty ? "(Cet article n'a plus de texte dans la version consolidée.)" : BaseTraites.recollerListes(t).joined(separator: "\n\n")
            return r
        }
    }
}

/// Copie locale des principaux actes de l'Union, et de ceux que l'utilisateur a consultés.
struct BaseActes: SourceOfficielle {
    static let habituelle = BaseActes(dossier: BaseTraites.habituelle.dossier.deletingLastPathComponent().appendingPathComponent("Union européenne", isDirectory: true), source: "https://publications.europa.eu/")
    /// Liste de detecteur.js, remplie au lancement.
    nonisolated(unsafe) static var principaux: [CodeConnu] = []
    let dossier: URL
    let source: String
    var nomFichier: String { "actes.sqlite" }
    var parties: Set<PartieLocale> { installee ? [.ue] : [] }

    private func ouvrir() throws -> Sqlite {
        try FileManager.default.createDirectory(at: dossier, withIntermediateDirectories: true)
        let db = try Sqlite(fichier, creer: true)
        try db.executer("CREATE TABLE IF NOT EXISTS actes(celex TEXT PRIMARY KEY, version TEXT, titre TEXT); CREATE TABLE IF NOT EXISTS articles(celex TEXT, rang INTEGER, num TEXT, titre TEXT, texte TEXT, PRIMARY KEY(celex,num)); CREATE TABLE IF NOT EXISTS infos(cle TEXT PRIMARY KEY, valeur TEXT);")
        return db
    }

    private func versions() -> [String: String] {
        guard installee, let db = try? Sqlite(fichier, creer: false) else { return [:] }
        return Dictionary((try? db.lignes("SELECT celex,version FROM actes", []) { l -> (String, String) in
            // Pour un acte abrogé, la dernière version connue est celle qui annonce l'abrogation.
            let p = l.texte(1).split(separator: ";").map(String.init)
            return (l.texte(0), p.count > 1 ? p[1] : p.first ?? "")
        }) ?? [], uniquingKeysWith: { $1 })
    }

    func acte(_ celex: String) -> ActeUE? {
        guard installee, let db = try? Sqlite(fichier, creer: false),
              var a = (try? db.lignes("SELECT version,titre FROM actes WHERE celex=?", [celex]) { ActeUE(celex: celex, version: $0.texte(0), titre: $0.texte(1), articles: []) })?.first else { return nil }
        a.lireVersion(a.version)
        a.articles = (try? db.lignes("SELECT num,titre,texte FROM articles WHERE celex=? ORDER BY rang", [celex]) { ArticleTraite(num: $0.texte(0), titre: $0.texte(1), texte: $0.texte(2)) }) ?? []
        return a.articles.isEmpty ? nil : a
    }

    func garder(_ a: ActeUE, _ db: Sqlite? = nil) throws {
        let db = try db ?? ouvrir()
        try db.executer("BEGIN IMMEDIATE")
        do {
            try db.modifier("DELETE FROM articles WHERE celex=?", [.texte(a.celex)])
            for (i, x) in a.articles.enumerated() { try db.modifier("REPLACE INTO articles VALUES(?,?,?,?,?)", [.texte(a.celex), .entier(Int64(i)), .texte(x.num), .texte(x.titre), .texte(x.texte)]) }
            try db.modifier("REPLACE INTO actes VALUES(?,?,?)", [.texte(a.celex), .texte(a.versionEcrite), .texte(a.titre)])
            try db.executer("COMMIT")
        } catch {
            try? db.executer("ROLLBACK")
            throw error
        }
    }

    /// Une vérification par semaine : seuls les actes qui ont une nouvelle version consolidée sont retéléchargés.
    func actualiser(complete: Bool, voulues: Set<PartieLocale>, progres: @escaping (EtapeBase) -> Void) throws {
        let presents = versions(), ids = Array(Set(Self.principaux.map { String($0.id.dropFirst(3)) }).union(presents.keys)).sorted()
        let manque = ids.contains { presents[$0] == nil }
        if let d = date, Date().timeIntervalSince(d) < (complete ? (manque ? 0 : 1) : 7) * 86_400 { return }
        var trouves: [String: OfficeUE.Fichier] = [:]
        for i in stride(from: 0, to: ids.count, by: 25) {
            try verifierAnnulation()
            trouves.merge(try OfficeUE.trouver(Array(ids[i..<min(i + 25, ids.count)]), aujourdhui: aujourdhui())) { $1 }
        }
        guard !trouves.isEmpty else { throw Erreur("l'Office des publications de l'Union ne répond pas comme prévu") }
        let aLire = ids.filter { trouves[$0] == nil ? presents[$0] == nil : trouves[$0]!.version != presents[$0] }
        var echecs: [String] = [], db: Sqlite?
        for (i, c) in aLire.enumerated() {
            try verifierAnnulation()
            progres(.misesAJour(faites: i, total: aLire.count))
            do {
                guard let f = trouves[c] else { throw Erreur("introuvable") }
                let a = try OfficeUE.telecharger(c, f)
                if db == nil { db = try ouvrir() }
                try garder(a, db)
            } catch is CancellationError { throw CancellationError() } catch { echecs.append(Self.principaux.first { $0.id == "ue:" + c }?.nom ?? c) }
        }
        guard installee else { throw Erreur("aucun texte n'a pu être téléchargé") }
        let f = DateFormatter()
        f.calendar = Calendar(identifier: .gregorian)
        f.locale = Locale(identifier: "en_US_POSIX")
        f.timeZone = TimeZone(identifier: "Europe/Paris")
        f.dateFormat = "yyyyMMdd-HHmmss"
        try (db ?? ouvrir()).modifier("REPLACE INTO infos VALUES('archive',?)", [.texte(f.string(from: Date()))])
        if !echecs.isEmpty { throw Erreur("\(echecs.count) acte\(echecs.count > 1 ? "s" : "") non installé\(echecs.count > 1 ? "s" : "") (" + echecs.prefix(4).joined(separator: ", ") + (echecs.count > 4 ? "…" : "") + ")") }
    }
}
