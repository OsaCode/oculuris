import Foundation
import SQLite3

/// Ce que l'on peut garder sur le Mac, dans l'ordre de la hiérarchie des normes.
enum PartieLocale: String, CaseIterable {
    case constit, const58, cedh, traites, ue, codes, lois, concorde, cjue, cjueTextes, edh, edhTextes, ce, caa, cass, inca

    var nom: String {
        ["constit": "Conseil constitutionnel", "const58": "Constitution de 1958", "cedh": "Convention européenne des droits de l'homme", "traites": "traités et Charte de l'Union européenne", "ue": "règlements et directives de l'Union européenne", "codes": "codes", "lois": "lois", "concorde": "anciens numéros d'articles", "ce": "Conseil d'État et Tribunal des conflits", "caa": "cours administratives d'appel",
         "cass": "arrêts publiés de la Cour de cassation", "inca": "arrêts inédits de la Cour de cassation",
         "cjue": "liste des arrêts de la CJUE", "cjueTextes": "textes des arrêts de la CJUE", "edh": "liste des arrêts de la CourEDH", "edhTextes": "textes des arrêts de la CourEDH"][rawValue]!
    }
    /// Case cochée dans les réglages. Elle ne prend effet qu'au clic sur le bouton de téléchargement.
    var choisie: Bool {
        get { UserDefaults.standard.object(forKey: "source." + rawValue) as? Bool ?? [.constit, .const58, .cedh, .traites, .ue, .codes, .lois, .concorde, .cjue, .cjueTextes, .edh, .edhTextes, .cass].contains(self) }
        nonmutating set { UserDefaults.standard.set(newValue, forKey: "source." + rawValue) }
    }
    static var choisies: Set<PartieLocale> {
        var l = Set(allCases.filter(\.choisie))
        // Les textes se rangent d'après la liste.
        if l.contains(.cjueTextes) { l.insert(.cjue) }
        if l.contains(.edhTextes) { l.insert(.edh) }
        // Sans aucun article sur ce Mac, les anciens numéros ne serviraient à rien.
        return l.isDisjoint(with: [.codes, .lois]) ? l.subtracting([.concorde]) : l
    }
}

enum EtapeBase {
    case telechargement(recus: Int64, total: Int64?)
    /// `part` : portion de l'archive déjà lue, de 0 à 1.
    case lecture(articles: Int, part: Double)
    /// Création des index et remplacement de l'ancienne base.
    case finition
    case misesAJour(faites: Int, total: Int)
}

/// Une base tirée des archives publiées par la DILA : téléchargement, lecture et rangement dans un fichier SQLite.
protocol SourceOfficielle {
    var dossier: URL { get }
    var source: String { get }
    var nomFichier: String { get }
    var parties: Set<PartieLocale> { get }
    func actualiser(complete: Bool, voulues: Set<PartieLocale>, progres: @escaping (EtapeBase) -> Void) throws
}

extension SourceOfficielle {
    var fichier: URL { dossier.appendingPathComponent(nomFichier) }
    var installee: Bool { FileManager.default.fileExists(atPath: fichier.path) }
    var octets: Int64 { taille(fichier) }
    /// Jour de la dernière archive intégrée.
    var date: Date? { horodatage.flatMap(lireHorodatage) }

    func supprimer() throws { if FileManager.default.fileExists(atPath: dossier.path) { try FileManager.default.removeItem(at: dossier) } }

    var horodatage: String? {
        guard installee, let db = try? Sqlite(fichier, creer: false) else { return nil }
        return try? db.lignes("SELECT valeur FROM infos WHERE cle='archive'", []) { $0.texte(0) }.first
    }

    func ecartEnJours(_ a: String, _ b: String) -> Double {
        guard let x = lireHorodatage(a), let y = lireHorodatage(b) else { return .infinity }
        return y.timeIntervalSince(x) / 86_400
    }

    func lireHorodatage(_ s: String) -> Date? {
        let f = DateFormatter()
        f.calendar = Calendar(identifier: .gregorian)
        f.locale = Locale(identifier: "en_US_POSIX")
        f.timeZone = TimeZone(identifier: "Europe/Paris")
        f.dateFormat = "yyyyMMdd-HHmmss"
        return f.date(from: s)
    }

    /// Horodatages de l'archive complète la plus récente et des mises à jour.
    func listerArchives(_ fonds: String) throws -> (globale: String, quotidiennes: [String]) {
        let page = String(decoding: try executer("/usr/bin/curl", ["-sSL", "--fail", "--retry", "3", "--max-time", "60", source]), as: UTF8.self)
        func archives(_ prefixe: String) -> [String] {
            let re = try! NSRegularExpression(pattern: prefixe + "_(\\d{8}-\\d{6})\\.tar\\.gz")
            let n = page as NSString
            return Array(Set(re.matches(in: page, range: NSRange(location: 0, length: n.length)).map { n.substring(with: $0.range(at: 1)) })).sorted()
        }
        guard let globale = archives("Freemium_\(fonds.lowercased())_global").last else { throw Erreur("la liste des archives officielles est illisible") }
        return (globale, archives("(?<![a-zA-Z_])" + fonds))
    }

    func verifierPlace(_ go: Int64) throws {
        #if canImport(Darwin)
        if let libre = try? dossier.resourceValues(forKeys: [.volumeAvailableCapacityForImportantUsageKey]).volumeAvailableCapacityForImportantUsage, libre < go * 1_000_000_000 {
            throw Erreur("il faut au moins \(go) Go libres sur le disque pendant l'installation")
        }
        #endif
    }

    /// Lit l'archive au fil de l'eau, sans rien décompresser sur le disque, et appelle `f` pour chaque document terminé par `fin`.
    func parcourir(_ archive: URL, _ motifs: [String], fin balise: String, avance: ((Double) -> Void)? = nil, _ f: (UnsafeRawBufferPointer) throws -> Void) throws {
        let fin = Array(balise.utf8)
        var tampon = Data()
        try extraire(archive, motifs, avance: avance) { bloc in
            tampon.append(bloc)
            try enLiberant {
                let consommes = try tampon.withUnsafeBytes { p -> Int in
                    var debut = 0
                    while let i = position(fin, dans: p, de: debut, a: p.count) {
                        try f(UnsafeRawBufferPointer(rebasing: p[debut..<i]))
                        debut = i + fin.count
                    }
                    return debut
                }
                tampon = Data(tampon.dropFirst(consommes))
            }
        }
    }

    /// Envoie bout à bout le contenu des fichiers de l'archive qui correspondent à l'un des motifs ; aucun est un résultat normal.
    func extraire(_ archive: URL, _ motifs: [String], avance: ((Double) -> Void)? = nil, _ f: (Data) throws -> Void) throws {
        let tar = Process(), sortie = Pipe()
        let journal = dossier.appendingPathComponent("tar.log")
        _ = FileManager.default.createFile(atPath: journal.path, contents: nil)
        defer { try? FileManager.default.removeItem(at: journal) }
        tar.executableURL = URL(fileURLWithPath: "/usr/bin/tar")
        tar.arguments = ["-xOzf", "-"] + motifs.flatMap { ["--include", $0] }
        tar.environment = ["LC_ALL": "C"]
        // tar lit l'archive par cette entrée, et la position y est partagée : elle dit où il en est.
        let entree = try FileHandle(forReadingFrom: archive), poids = Double(max(taille(archive), 1))
        tar.standardInput = entree
        tar.standardOutput = sortie
        tar.standardError = try FileHandle(forWritingTo: journal)
        try tar.run()
        defer { if tar.isRunning { tar.terminate() } }
        while let bloc = try sortie.fileHandleForReading.read(upToCount: 1 << 20), !bloc.isEmpty {
            try verifierAnnulation()
            try f(bloc)
            if let avance, let p = try? entree.offset() { avance(min(1, Double(p) / poids)) }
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

    /// Télécharge un fichier en reprenant là où une tentative précédente s'est arrêtée.
    func telecharger(_ nom: String, _ progres: (Int64, Int64?) -> Void) throws -> URL {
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

    func taille(_ u: URL) -> Int64 { ((try? FileManager.default.attributesOfItem(atPath: u.path))?[.size] as? NSNumber)?.int64Value ?? 0 }

    func verifierAnnulation() throws { if Task.isCancelled { throw CancellationError() } }

    func executer(_ programme: String, _ arguments: [String]) throws -> Data {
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

func position(_ motif: [UInt8], dans p: UnsafeRawBufferPointer, de: Int, a fin: Int) -> Int? {
    guard de < fin, let base = p.baseAddress, let r = memmem(base + de, fin - de, motif, motif.count) else { return nil }
    return UnsafeRawPointer(r) - base
}

func enLiberant(_ f: () throws -> Void) rethrows {
    #if canImport(Darwin)
    try autoreleasepool(invoking: f)
    #else
    try f()
    #endif
}

func compresser(_ s: String) -> (Data, Bool) {
    let d = Data(s.utf8)
    #if canImport(Darwin)
    if d.count > 200, let c = try? (d as NSData).compressed(using: .zlib) as Data, c.count < d.count { return (c, true) }
    #endif
    return (d, false)
}

func decompresser(_ d: Data, _ compresse: Bool) -> Data {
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

    /// Parties contenues dans la base ; nil si elle ne le précise pas.
    var parties: Set<PartieLocale>? {
        (try? lignes("SELECT valeur FROM infos WHERE cle='parties'", []) { $0.texte(0) })?.first.map { Set($0.split(separator: ",").compactMap { PartieLocale(rawValue: String($0)) }) }
    }
    func noter(_ p: Set<PartieLocale>) throws {
        try modifier("REPLACE INTO infos VALUES('parties',?)", [.texte(p.map(\.rawValue).sorted().joined(separator: ","))])
    }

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
