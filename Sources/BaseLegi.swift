import Foundation
import SQLite3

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

enum EtapeBase {
    case telechargement(recus: Int64, total: Int64?)
    case lecture(articles: Int)
    case misesAJour(faites: Int, total: Int)
}

/// Copie locale de la base LEGI, publiée chaque jour par la DILA : tous les codes, avec toutes leurs versions.
struct BaseLegi {
    static let habituelle = BaseLegi(dossier: Reserve.habituelle.dossier.deletingLastPathComponent().appendingPathComponent("Base officielle", isDirectory: true),
                                     source: "https://echanges.dila.gouv.fr/OPENDATA/LEGI/")
    let dossier: URL
    let source: String
    var fichier: URL { dossier.appendingPathComponent("legi.sqlite") }
    var installee: Bool { FileManager.default.fileExists(atPath: fichier.path) }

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

    /// Faux pour une base installée avant la version 0.8.5, qui ne gardait que les codes.
    var contientLois: Bool {
        guard installee, let db = try? Sqlite(fichier, creer: false) else { return false }
        return db.aLaTable("textes")
    }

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

    /// Jour de la dernière archive intégrée.
    var date: Date? { horodatage.flatMap(lireHorodatage) }

    private func ecartEnJours(_ a: String, _ b: String) -> Double {
        guard let x = lireHorodatage(a), let y = lireHorodatage(b) else { return .infinity }
        return y.timeIntervalSince(x) / 86_400
    }

    private func lireHorodatage(_ s: String) -> Date? {
        let f = DateFormatter()
        f.calendar = Calendar(identifier: .gregorian)
        f.locale = Locale(identifier: "en_US_POSIX")
        f.timeZone = TimeZone(identifier: "Europe/Paris")
        f.dateFormat = "yyyyMMdd-HHmmss"
        return f.date(from: s)
    }

    private var horodatage: String? {
        guard installee, let db = try? Sqlite(fichier, creer: false) else { return nil }
        return try? db.lignes("SELECT valeur FROM infos WHERE cle='archive'", []) { $0.texte(0) }.first
    }

    var octets: Int64 { taille(fichier) }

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
    func actualiser(complete: Bool, progres: @escaping (EtapeBase) -> Void) throws {
        try FileManager.default.createDirectory(at: dossier, withIntermediateDirectories: true)
        let page = String(decoding: try executer("/usr/bin/curl", ["-sSL", "--fail", "--retry", "3", "--max-time", "60", source]), as: UTF8.self)
        func archives(_ prefixe: String) -> [String] {
            let re = try! NSRegularExpression(pattern: prefixe + "_(\\d{8}-\\d{6})\\.tar\\.gz")
            let n = page as NSString
            return Array(Set(re.matches(in: page, range: NSRange(location: 0, length: n.length)).map { n.substring(with: $0.range(at: 1)) })).sorted()
        }
        guard let globale = archives("Freemium_legi_global").last else { throw Erreur("la liste des archives officielles est illisible") }
        let quotidiennes = archives("(?<![a-zA-Z_])LEGI")

        // Après une longue absence, des mises à jour manquent : il faut repartir de l'archive complète.
        var depuis = horodatage
        // Les lois ne peuvent venir que d'une archive complète.
        if complete, !contientLois { depuis = nil }
        if let d = depuis, let premiere = quotidiennes.first(where: { $0 > d }), ecartEnJours(d, premiere) > 4 { depuis = nil }
        if depuis == nil {
            guard complete else { throw Erreur("la base est trop ancienne pour être mise à jour : retélécharge-la dans les réglages") }
            try installer(globale, progres)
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

    func supprimer() throws { if FileManager.default.fileExists(atPath: dossier.path) { try FileManager.default.removeItem(at: dossier) } }

    private func installer(_ archive: String, _ progres: @escaping (EtapeBase) -> Void) throws {
        #if canImport(Darwin)
        if let libre = try? dossier.resourceValues(forKeys: [.volumeAvailableCapacityForImportantUsageKey]).volumeAvailableCapacityForImportantUsage, libre < 5_000_000_000 {
            throw Erreur("il faut au moins 5 Go libres sur le disque pendant l'installation")
        }
        #endif
        let f = try telecharger("Freemium_legi_global_\(archive).tar.gz") { progres(.telechargement(recus: $0, total: $1)) }
        // La base en service n'est remplacée qu'une fois la nouvelle complète.
        let neuve = dossier.appendingPathComponent("legi.nouvelle.sqlite")
        try? FileManager.default.removeItem(at: neuve)
        do {
            let db = try Sqlite(neuve, creer: true)
            try db.executer("PRAGMA journal_mode=OFF; PRAGMA synchronous=OFF; BEGIN;"
                + "CREATE TABLE articles(id TEXT PRIMARY KEY, code TEXT, num TEXT, etat TEXT, debut TEXT, fin TEXT, groupe TEXT, compresse INTEGER, texte BLOB) WITHOUT ROWID;"
                + "CREATE TABLE textes(id TEXT PRIMARY KEY, nature TEXT, num TEXT, date TEXT, titre TEXT) WITHOUT ROWID;"
                + "CREATE TABLE infos(cle TEXT PRIMARY KEY, valeur TEXT);")
            let n = try integrer(f, dans: db) { progres(.lecture(articles: $0)) }
            guard n > 0 else {
                try? FileManager.default.removeItem(at: f)
                throw Erreur("aucun article trouvé dans l'archive officielle")
            }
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
            let liste = String(decoding: octets, as: UTF8.self)
            let re = try! NSRegularExpression(pattern: "LEGIARTI\\d{12}")
            for m in re.matches(in: liste, range: NSRange(location: 0, length: (liste as NSString).length)) {
                try db.modifier("DELETE FROM articles WHERE id=?", [.texte((liste as NSString).substring(with: m.range))])
            }
            _ = try integrer(f, dans: db) { _ in }
            try db.modifier("REPLACE INTO infos VALUES('archive',?)", [.texte(archive)])
            try db.executer("COMMIT")
        } catch {
            try? db.executer("ROLLBACK")
            throw error
        }
    }

    /// Lit les articles de l'archive au fil de l'eau, sans rien décompresser sur le disque.
    private func integrer(_ archive: URL, dans db: Sqlite, _ progres: (Int) -> Void) throws -> Int {
        let fin = Array("</ARTICLE>".utf8)
        var tampon = Data()
        var total = 0
        var connus = Set<String>()
        let avecLois = db.aLaTable("textes")
        try extraire(archive, ["*/code_en_vigueur/*/LEGIARTI*.xml"] + (avecLois ? ["*/TNC_en_vigueur/*/LEGIARTI*.xml"] : [])) { bloc in
            tampon.append(bloc)
            try enLiberant {
                let consommes = try tampon.withUnsafeBytes { p -> Int in
                    var debut = 0
                    while let f = position(fin, dans: p, de: debut, a: p.count) {
                        if let (code, a, loi) = Self.analyser(UnsafeRawBufferPointer(rebasing: p[debut..<f])), avecLois || loi == nil {
                            if let l = loi, connus.insert(l.id).inserted {
                                try db.modifier("REPLACE INTO textes VALUES(?,?,?,?,?)", [.texte(l.id), .texte(l.nature), .texte(l.num), .texte(l.date), .texte(l.titre)])
                            }
                            let (texte, compresse) = compresser(a.texte)
                            try db.modifier("REPLACE INTO articles VALUES(?,?,?,?,?,?,?,?,?)",
                                            [.texte(a.id), .texte(code), .texte(a.num), .texte(a.etat), .texte(a.debut), .texte(a.fin), .texte(a.groupe),
                                             .entier(compresse ? 1 : 0), .donnees(texte)])
                            total += 1
                            if total % 5000 == 0 { progres(total) }
                        }
                        debut = f + fin.count
                    }
                    return debut
                }
                tampon = Data(tampon.dropFirst(consommes))
            }
        }
        return total
    }

    /// Envoie bout à bout le contenu des fichiers de l'archive qui correspondent à l'un des motifs ; aucun est un résultat normal.
    private func extraire(_ archive: URL, _ motifs: [String], _ f: (Data) throws -> Void) throws {
        let tar = Process(), sortie = Pipe()
        let journal = dossier.appendingPathComponent("tar.log")
        _ = FileManager.default.createFile(atPath: journal.path, contents: nil)
        defer { try? FileManager.default.removeItem(at: journal) }
        tar.executableURL = URL(fileURLWithPath: "/usr/bin/tar")
        tar.arguments = ["-xOzf", archive.path] + motifs.flatMap { ["--include", $0] }
        tar.environment = ["LC_ALL": "C"]
        tar.standardOutput = sortie
        tar.standardError = try FileHandle(forWritingTo: journal)
        try tar.run()
        defer { if tar.isRunning { tar.terminate() } }
        while let bloc = try sortie.fileHandleForReading.read(upToCount: 1 << 20), !bloc.isEmpty {
            try verifierAnnulation()
            try f(bloc)
        }
        tar.waitUntilExit()
        guard tar.terminationStatus != 0 else { return }
        // tar traite « aucun fichier trouvé » comme une erreur : seules les autres comptent.
        let plaintes = ((try? String(contentsOf: journal, encoding: .utf8)) ?? "").split(whereSeparator: \.isNewline)
            .filter { !$0.contains("Not found in archive") && !$0.contains("Error exit delayed") }
        guard !plaintes.isEmpty else { return }
        // Archive abîmée : on la retéléchargera la prochaine fois.
        try? FileManager.default.removeItem(at: archive)
        throw Erreur("une archive officielle est incomplète, réessaie")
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

    // MARK: Outils

    /// Télécharge un fichier en reprenant là où une tentative précédente s'est arrêtée.
    private func telecharger(_ nom: String, _ progres: (Int64, Int64?) -> Void) throws -> URL {
        let fini = dossier.appendingPathComponent(nom), partiel = dossier.appendingPathComponent(nom + ".partiel")
        if FileManager.default.fileExists(atPath: fini.path) { return fini }
        for f in (try? FileManager.default.contentsOfDirectory(at: dossier, includingPropertiesForKeys: nil)) ?? []
        where f.pathExtension == "partiel" && f.lastPathComponent != partiel.lastPathComponent { try? FileManager.default.removeItem(at: f) }
        let entetes = String(decoding: (try? executer("/usr/bin/curl", ["-sSIL", "--max-time", "30", source + nom])) ?? Data(), as: UTF8.self)
        let total = entetes.split(whereSeparator: \.isNewline).last { $0.lowercased().hasPrefix("content-length:") }
            .flatMap { Int64($0.split(separator: ":")[1].trimmingCharacters(in: .whitespaces)) }
        if total == nil || taille(partiel) != total {
            let curl = Process()
            curl.executableURL = URL(fileURLWithPath: "/usr/bin/curl")
            curl.arguments = ["-sSL", "--fail", "--retry", "5", "--retry-delay", "5", "--speed-limit", "1000", "--speed-time", "60",
                              "-C", "-", "-o", partiel.path, source + nom]
            curl.standardOutput = FileHandle.nullDevice
            curl.standardError = FileHandle.nullDevice
            try curl.run()
            defer { if curl.isRunning { curl.terminate() } }
            while curl.isRunning {
                try verifierAnnulation()
                progres(taille(partiel), total)
                Thread.sleep(forTimeInterval: 0.3)
            }
            // 33 et 36 : le serveur refuse la reprise, il faudra repartir de zéro.
            if [33, 36].contains(curl.terminationStatus) { try? FileManager.default.removeItem(at: partiel) }
            guard curl.terminationStatus == 0 else { throw Erreur("le téléchargement s'est interrompu ; il reprendra où il s'est arrêté") }
        }
        if let t = total, taille(partiel) != t {
            try? FileManager.default.removeItem(at: partiel)
            throw Erreur("le fichier téléchargé est incomplet, réessaie")
        }
        try FileManager.default.moveItem(at: partiel, to: fini)
        return fini
    }

    private func taille(_ u: URL) -> Int64 { ((try? FileManager.default.attributesOfItem(atPath: u.path))?[.size] as? NSNumber)?.int64Value ?? 0 }

    private func verifierAnnulation() throws { if Task.isCancelled { throw CancellationError() } }

    private func executer(_ programme: String, _ arguments: [String]) throws -> Data {
        let p = Process(), sortie = Pipe()
        p.executableURL = URL(fileURLWithPath: programme)
        p.arguments = arguments
        p.standardOutput = sortie
        p.standardError = FileHandle.nullDevice
        try p.run()
        let d = try sortie.fileHandleForReading.readToEnd() ?? Data()
        p.waitUntilExit()
        guard p.terminationStatus == 0 else { throw Erreur(programme.hasSuffix("curl") ? "le site officiel ne répond pas" : "une archive officielle est illisible") }
        return d
    }
}

private func position(_ motif: [UInt8], dans p: UnsafeRawBufferPointer, de: Int, a fin: Int) -> Int? {
    guard de < fin, let base = p.baseAddress, let r = memmem(base + de, fin - de, motif, motif.count) else { return nil }
    return UnsafeRawPointer(r) - base
}

private func enLiberant(_ f: () throws -> Void) rethrows {
    #if canImport(Darwin)
    try autoreleasepool(invoking: f)
    #else
    try f()
    #endif
}

private func compresser(_ s: String) -> (Data, Bool) {
    let d = Data(s.utf8)
    #if canImport(Darwin)
    if d.count > 200, let c = try? (d as NSData).compressed(using: .zlib) as Data, c.count < d.count { return (c, true) }
    #endif
    return (d, false)
}

private func decompresser(_ d: Data, _ compresse: Bool) -> Data {
    #if canImport(Darwin)
    if compresse { return (try? (d as NSData).decompressed(using: .zlib) as Data) ?? Data() }
    #endif
    return d
}

/// Le strict nécessaire pour parler à SQLite.
final class Sqlite {
    enum Valeur { case texte(String), entier(Int64), donnees(Data) }
    struct Ligne {
        fileprivate let s: OpaquePointer
        func texte(_ i: Int32) -> String { sqlite3_column_text(s, i).map { String(cString: $0) } ?? "" }
        func entier(_ i: Int32) -> Int64 { sqlite3_column_int64(s, i) }
        func donnees(_ i: Int32) -> Data { sqlite3_column_blob(s, i).map { Data(bytes: $0, count: Int(sqlite3_column_bytes(s, i))) } ?? Data() }
    }
    private var db: OpaquePointer?
    private var prets: [String: OpaquePointer] = [:]
    private static let copie = unsafeBitCast(-1, to: sqlite3_destructor_type.self)

    init(_ u: URL, creer: Bool, ecriture: Bool = false) throws {
        let mode = creer ? SQLITE_OPEN_READWRITE | SQLITE_OPEN_CREATE : ecriture ? SQLITE_OPEN_READWRITE : SQLITE_OPEN_READONLY
        guard sqlite3_open_v2(u.path, &db, mode, nil) == SQLITE_OK else { throw erreur() }
        sqlite3_busy_timeout(db, 5000)
    }
    deinit {
        for s in prets.values { sqlite3_finalize(s) }
        sqlite3_close(db)
    }
    private func erreur() -> Erreur { Erreur("base locale : " + (sqlite3_errmsg(db).map { String(cString: $0) } ?? "erreur inconnue")) }

    func executer(_ sql: String) throws { guard sqlite3_exec(db, sql, nil, nil, nil) == SQLITE_OK else { throw erreur() } }

    func aLaTable(_ nom: String) -> Bool { (try? lignes("SELECT 1 FROM sqlite_master WHERE type='table' AND name=?", [nom]) { _ in true })?.isEmpty == false }

    private func preparer(_ sql: String, _ valeurs: [Valeur]) throws -> OpaquePointer {
        var s = prets[sql]
        if s == nil {
            guard sqlite3_prepare_v2(db, sql, -1, &s, nil) == SQLITE_OK, let s else { throw erreur() }
            prets[sql] = s
        }
        sqlite3_reset(s)
        for (i, v) in valeurs.enumerated() {
            let n = Int32(i + 1)
            switch v {
            case .texte(let t): sqlite3_bind_text(s, n, t, -1, Self.copie)
            case .entier(let e): sqlite3_bind_int64(s, n, e)
            case .donnees(let d): _ = d.withUnsafeBytes { sqlite3_bind_blob(s, n, $0.baseAddress, Int32($0.count), Self.copie) }
            }
        }
        return s!
    }

    func modifier(_ sql: String, _ valeurs: [Valeur]) throws {
        let s = try preparer(sql, valeurs)
        guard sqlite3_step(s) == SQLITE_DONE else { throw erreur() }
        sqlite3_reset(s)
    }

    func lignes<T>(_ sql: String, _ valeurs: [String], _ f: (Ligne) -> T) throws -> [T] {
        let s = try preparer(sql, valeurs.map { .texte($0) })
        var r: [T] = []
        var etat = sqlite3_step(s)
        while etat == SQLITE_ROW {
            r.append(f(Ligne(s: s)))
            etat = sqlite3_step(s)
        }
        sqlite3_reset(s)
        guard etat == SQLITE_DONE else { throw erreur() }
        return r
    }
}
