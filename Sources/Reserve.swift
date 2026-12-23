import Foundation

/// Une référence déjà consultée, avec le jour où son texte a été récupéré.
struct Fiche: Codable {
    var cle: String
    var recupereeLe: Date
    /// Vrai si le texte vient de PISTE, faux s'il vient d'une copie libre.
    var officielle: Bool
    var contenu: Contenu
}

/// Garde les fiches sur le disque, un fichier lisible par référence.
struct Reserve {
    static let delais: [(nom: String, jours: Int)] = [
        ("Jusqu'à la fermeture", 0), ("1 semaine", 7), ("2 semaines", 14), ("1 mois", 30), ("3 mois", 90), ("1 an", 365),
    ]
    static var jours: Int {
        get { UserDefaults.standard.object(forKey: "joursReserve") as? Int ?? 14 }
        set { UserDefaults.standard.set(newValue, forKey: "joursReserve") }
    }
    static let habituelle = Reserve(dossier: FileManager.default.urls(for: .applicationSupportDirectory, in: .userDomainMask)[0]
        .appendingPathComponent("Oculuris/Références", isDirectory: true))

    let dossier: URL

    func creerDossier() throws {
        try FileManager.default.createDirectory(at: dossier, withIntermediateDirectories: true)
    }

    /// Seuls les fichiers créés par l'application sont comptés et supprimés.
    private var fichiers: [URL] {
        let tous = (try? FileManager.default.contentsOfDirectory(at: dossier, includingPropertiesForKeys: [.fileSizeKey])) ?? []
        return tous.filter { $0.lastPathComponent.hasSuffix(").oculuris.json") }
    }

    private func fichier(_ r: Reference) -> URL {
        // Empreinte stable de la référence (FNV-1a), pour que deux titres voisins ne se confondent pas.
        var h: UInt32 = 2_166_136_261
        for o in r.cle.utf8 { h = (h ^ UInt32(o)) &* 16_777_619 }
        let nom = String(r.titre.map { "/:\\\n".contains($0) ? "-" : $0 }.prefix(90))
        return dossier.appendingPathComponent("\(nom) (\(String(h, radix: 16))).oculuris.json")
    }

    private func lire(_ u: URL) -> Fiche? {
        let d = JSONDecoder()
        d.dateDecodingStrategy = .iso8601
        return (try? Data(contentsOf: u)).flatMap { try? d.decode(Fiche.self, from: $0) }
    }

    func lire(_ r: Reference, jours: Int, maintenant: Date = Date()) -> Fiche? {
        guard let f = lire(fichier(r)), f.cle == r.cle, Self.valable(f, jours, maintenant) else { return nil }
        return f
    }

    func garder(_ f: Fiche, _ r: Reference) throws {
        try creerDossier()
        let e = JSONEncoder()
        e.dateEncodingStrategy = .iso8601
        e.outputFormatting = [.prettyPrinted, .sortedKeys, .withoutEscapingSlashes]
        try e.encode(f).write(to: fichier(r), options: .atomic)
    }

    static func valable(_ f: Fiche, _ jours: Int, _ maintenant: Date) -> Bool {
        maintenant.timeIntervalSince(f.recupereeLe) < Double(jours) * 86_400
    }

    /// Supprime les fiches trop anciennes, ou illisibles.
    func purger(jours: Int, maintenant: Date = Date()) {
        for u in fichiers {
            if let f = lire(u), Self.valable(f, jours, maintenant) { continue }
            try? FileManager.default.removeItem(at: u)
        }
    }

    func bilan() -> (nombre: Int, octets: Int) {
        let l = fichiers
        return (l.count, l.reduce(0) { $0 + ((try? $1.resourceValues(forKeys: [.fileSizeKey]).fileSize) ?? 0) })
    }
}

/// L'application s'appelait « Loupe juridique » : reprend une fois ses réglages et ses références gardées.
func reprendreAncienneVersion() {
    let d = UserDefaults.standard
    guard !d.bool(forKey: "ancienneVersionReprise") else { return }
    d.set(true, forKey: "ancienneVersionReprise")
    let anciens = d.persistentDomain(forName: "fr.loupejuridique.app") ?? [:]
    for cle in ["codeParDefaut", "joursReserve", "enPause", "largeurEncart", "hauteurTexteEncart2"] where d.object(forKey: cle) == nil {
        if let v = anciens[cle] { d.set(v, forKey: cle) }
    }
    let nouveau = Reserve.habituelle.dossier
    let racine = nouveau.deletingLastPathComponent().deletingLastPathComponent()
    deplacerReferences(de: racine.appendingPathComponent("Loupe juridique/Références", isDirectory: true), vers: nouveau)
}

/// Version 1.0.2 : demander la source au clic devient le réglage de tous, une seule fois. Un choix fait ensuite est respecté.
func passerALaQuestion(_ d: UserDefaults = .standard) {
    guard !d.bool(forKey: "sourceDemandeeAuClic") else { return }
    d.set(true, forKey: "sourceDemandeeAuClic")
    d.set(Reglages.demander, forKey: "codeParDefaut")
}

func deplacerReferences(de ancien: URL, vers nouveau: URL) {
    let f = FileManager.default
    guard let fichiers = try? f.contentsOfDirectory(at: ancien, includingPropertiesForKeys: nil), !fichiers.isEmpty,
          (try? f.createDirectory(at: nouveau, withIntermediateDirectories: true)) != nil else { return }
    for u in fichiers where u.lastPathComponent.hasSuffix(").loupe.json") {
        let nom = String(u.lastPathComponent.dropLast(".loupe.json".count)) + ".oculuris.json"
        try? f.moveItem(at: u, to: nouveau.appendingPathComponent(nom))
    }
}
