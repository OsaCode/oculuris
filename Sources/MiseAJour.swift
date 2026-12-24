import AppKit

/// Une version publiée sur GitHub.
struct Publication: Decodable {
    var tag_name: String
    var body: String?
    var html_url: String?

    var version: String { tag_name.hasPrefix("v") ? String(tag_name.dropFirst()) : tag_name }
    /// N'accepte que « v0.2 » ou « 0.2.1 » : l'étiquette sert à construire une adresse.
    var valide: Bool { version.range(of: "^\\d+(\\.\\d+){0,3}$", options: .regularExpression) != nil }
}

/// « 0.10 » est plus récent que « 0.9 », et « 0.2 » équivaut à « 0.2.0 ».
func plusRecente(_ a: String, que b: String) -> Bool {
    let x = a.split(separator: ".").map { Int($0) ?? 0 }, y = b.split(separator: ".").map { Int($0) ?? 0 }
    for i in 0..<max(x.count, y.count) {
        let m = i < x.count ? x[i] : 0, n = i < y.count ? y[i] : 0
        if m != n { return m > n }
    }
    return false
}

/// Télécharge et compile les nouvelles versions publiées, avec l'accord de l'utilisateur.
struct Installateur {
    static let depot = "OsaCode/oculuris"
    let dossier: URL

    func derniere() async throws -> Publication? {
        var q = URLRequest(url: URL(string: "https://api.github.com/repos/\(Self.depot)/releases/latest")!, timeoutInterval: 20)
        q.setValue("application/vnd.github+json", forHTTPHeaderField: "Accept")
        q.setValue("Oculuris", forHTTPHeaderField: "User-Agent")
        q.cachePolicy = .reloadIgnoringLocalCacheData
        let (d, r) = try await URLSession.shared.data(for: q)
        let statut = (r as? HTTPURLResponse)?.statusCode ?? 0
        if statut == 404 { return nil }
        guard statut == 200 else { throw Erreur("GitHub a répondu par l'erreur \(statut)") }
        let p = try JSONDecoder().decode(Publication.self, from: d)
        return p.valide ? p : nil
    }

    /// À appeler hors du fil principal. En cas de succès, il reste à redémarrer l'application.
    func installer(_ p: Publication) throws {
        guard p.valide else { throw Erreur("numéro de version inattendu") }
        let f = FileManager.default
        try? f.removeItem(at: dossier)
        try f.createDirectory(at: dossier, withIntermediateDirectories: true)
        let zip = dossier.appendingPathComponent("source.zip"), sources = dossier.appendingPathComponent("sources", isDirectory: true)
        guard lancer("/usr/bin/curl", ["-sSL", "--fail", "--retry", "3", "--proto", "=https", "--proto-redir", "=https", "--max-time", "300", "-o", zip.path,
                                       "https://github.com/\(Self.depot)/archive/refs/tags/\(p.tag_name).zip"]) == 0 else { throw Erreur("le téléchargement a échoué") }
        guard lancer("/usr/bin/ditto", ["-xk", zip.path, sources.path]) == 0,
              let racine = try f.contentsOfDirectory(at: sources, includingPropertiesForKeys: nil).first(where: { f.fileExists(atPath: $0.appendingPathComponent("installer.sh").path) })
        else { throw Erreur("l'archive téléchargée est illisible") }
        try controler(racine, p)
        // La sortie va dans un fichier, pour pouvoir expliquer un échec.
        guard lancer("/bin/bash", [racine.appendingPathComponent("installer.sh").path], journal: journal) == 0 else { throw Erreur(derniereLigne()) }
    }

    /// Le dossier reçu doit bien être Oculuris, dans la version annoncée.
    func controler(_ racine: URL, _ p: Publication) throws {
        let d = try Data(contentsOf: racine.appendingPathComponent("Info.plist"))
        let infos = try PropertyListSerialization.propertyList(from: d, options: [], format: nil) as? [String: Any]
        guard infos?["CFBundleIdentifier"] as? String == "fr.oculuris.app" else { throw Erreur("l'archive ne contient pas Oculuris") }
        let v = infos?["CFBundleShortVersionString"] as? String ?? "?"
        guard !plusRecente(v, que: p.version), !plusRecente(p.version, que: v) else {
            throw Erreur("la version publiée est mal numérotée (\(v) au lieu de \(p.version))")
        }
    }

    private var journal: URL { dossier.appendingPathComponent("installation.log") }

    private func derniereLigne() -> String {
        let t = (try? String(contentsOf: journal, encoding: .utf8)) ?? ""
        return t.split(whereSeparator: \.isNewline).last.map(String.init) ?? "l'installation a échoué"
    }

    private func lancer(_ programme: String, _ arguments: [String], journal: URL? = nil) -> Int32 {
        let p = Process()
        p.executableURL = URL(fileURLWithPath: programme)
        p.arguments = arguments
        p.environment = ProcessInfo.processInfo.environment.merging(["OCULURIS_REDEMARRE_SEUL": "1"]) { _, b in b }
        p.standardInput = FileHandle.nullDevice
        p.standardOutput = FileHandle.nullDevice
        p.standardError = FileHandle.nullDevice
        if let j = journal {
            _ = FileManager.default.createFile(atPath: j.path, contents: nil)
            if let h = try? FileHandle(forWritingTo: j) {
                p.standardOutput = h
                p.standardError = h
            }
        }
        do { try p.run() } catch { return -1 }
        p.waitUntilExit()
        return p.terminationStatus
    }
}

@MainActor
final class MiseAJour {
    private let installateur = Installateur(dossier: FileManager.default.urls(for: .cachesDirectory, in: .userDomainMask)[0]
        .appendingPathComponent("fr.oculuris.app/MiseAJour", isDirectory: true))
    private(set) var disponible: Publication?
    private(set) var message = ""
    private(set) var occupe = false
    private var minuterie: Timer?
    var quandChange: (() -> Void)?

    static var version: String { Bundle.main.infoDictionary?["CFBundleShortVersionString"] as? String ?? "0" }
    /// Numéro court du commit dont vient l'application, inscrit par installer.sh.
    static var revision: String? { Bundle.main.infoDictionary?["OculurisRevision"] as? String }
    static var automatique: Bool {
        get { UserDefaults.standard.object(forKey: "verifierMisesAJour") as? Bool ?? true }
        set { UserDefaults.standard.set(newValue, forKey: "verifierMisesAJour") }
    }

    /// Une vérification au lancement, puis une par jour. Rien n'est installé sans clic.
    func surveiller() {
        if Self.automatique { verifier(discret: true) }
        minuterie = Timer.scheduledTimer(withTimeInterval: 24 * 3600, repeats: true) { [weak self] _ in
            Task { @MainActor in if Self.automatique { self?.verifier(discret: true) } }
        }
    }

    func verifier(discret: Bool) {
        guard !occupe else { return }
        if !discret { dire("Recherche…") }
        Task {
            do {
                let p = try await installateur.derniere()
                disponible = p.flatMap { plusRecente($0.version, que: Self.version) ? $0 : nil }
                dire(disponible.map { "La version \($0.version) est disponible." } ?? (discret ? "" : "Oculuris est à jour."))
            } catch { if !discret { dire("Vérification impossible : \(error.localizedDescription).") } }
        }
    }

    func proposer() {
        guard let p = disponible, !occupe else { return }
        let a = NSAlert()
        a.messageText = "Installer Oculuris \(p.version) ?"
        let notes = (p.body ?? "").trimmingCharacters(in: .whitespacesAndNewlines)
        a.informativeText = "Tu utilises la version \(Self.version). Oculuris va télécharger la nouvelle version depuis GitHub, la préparer pendant une minute environ, puis redémarrer."
            + (notes.isEmpty ? "" : "\n\nNouveautés :\n" + String(notes.prefix(600)) + (notes.count > 600 ? "…" : ""))
        a.addButton(withTitle: "Mettre à jour")
        a.addButton(withTitle: "Plus tard")
        NSApp.activate(ignoringOtherApps: true)
        guard a.runModal() == .alertFirstButtonReturn else { return }
        occupe = true
        dire("Préparation de la version \(p.version)… Oculuris redémarrera tout seul.")
        let i = installateur
        Task {
            do {
                try await Task.detached(priority: .userInitiated) { try i.installer(p) }.value
                occupe = false
                disponible = nil
                dire("Version \(p.version) installée, redémarrage…")
                redemarrer()
            } catch {
                occupe = false
                dire("Mise à jour impossible : \(error.localizedDescription)")
                let b = NSAlert()
                b.messageText = "La mise à jour a échoué"
                b.informativeText = "\(error.localizedDescription)\n\nTa version actuelle est toujours là et continue de fonctionner."
                b.addButton(withTitle: "OK")
                b.addButton(withTitle: "Voir sur GitHub")
                NSApp.activate(ignoringOtherApps: true)
                if b.runModal() == .alertSecondButtonReturn, let u = URL(string: "https://github.com/\(Installateur.depot)/releases/latest") { NSWorkspace.shared.open(u) }
            }
        }
    }

    private func dire(_ m: String) {
        message = m
        quandChange?()
    }
}
