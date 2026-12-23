import Foundation

/// Lance les téléchargements de la base officielle et raconte où ils en sont.
@MainActor
final class GardienBase {
    private let base = BaseLegi.habituelle
    private var tache: Task<Void, Never>?
    private var minuterie: Timer?
    private(set) var message = ""
    private(set) var progression: Double?
    var quandChange: (() -> Void)?

    var enCours: Bool { tache != nil }
    var installee: Bool { base.installee }
    var contientLois: Bool { base.contientLois }

    /// Vérifie au lancement, puis toutes les six heures. Ne touche à rien si la base n'est pas installée.
    func surveiller() {
        actualiserEnFond()
        minuterie = Timer.scheduledTimer(withTimeInterval: 6 * 3600, repeats: true) { [weak self] _ in
            Task { @MainActor in self?.actualiserEnFond() }
        }
    }

    private func actualiserEnFond() { if installee { lancer(complete: false) } }

    func lancer(complete: Bool) {
        guard tache == nil else { return }
        dire("Connexion au site officiel…")
        let base = self.base
        tache = Task { [weak self] in
            let travail = Task.detached(priority: .utility) {
                try base.actualiser(complete: complete) { etape in Task { @MainActor in self?.suivre(etape) } }
            }
            do {
                try await withTaskCancellationHandler { try await travail.value } onCancel: { travail.cancel() }
                self?.finir("")
            } catch is CancellationError {
                self?.finir("Téléchargement interrompu ; il reprendra où il s'est arrêté.")
            } catch { self?.finir("Échec : \(error.localizedDescription).") }
        }
    }

    func annuler() { tache?.cancel() }

    func supprimer() {
        guard tache == nil else { return }
        do {
            try base.supprimer()
            dire("")
        } catch { dire("Suppression impossible : \(error.localizedDescription)") }
    }

    /// Phrase à montrer quand rien n'est en cours.
    var bilan: String {
        guard installee else { return "Tous les codes, et les lois, ordonnances et décrets en vigueur, à jour chaque jour et avec leurs versions antérieures, même hors connexion. Téléchargement unique de 1,2 Go." }
        let date = base.date.flatMap { dateLisible(jourISO($0)) } ?? "date inconnue"
        return "À jour au \(date). Taille : \(ByteCountFormatter.string(fromByteCount: base.octets, countStyle: .file))."
            + (base.contientLois ? "" : "\nCette copie ne contient que les codes. Pour y ajouter les lois, ordonnances et décrets, il faut la retélécharger une fois (1,2 Go).")
    }

    private func suivre(_ e: EtapeBase) {
        guard enCours else { return }
        switch e {
        case .telechargement(let recus, let total):
            progression = total.map { Double(recus) / Double(max($0, 1)) }
            let f = { (n: Int64) in ByteCountFormatter.string(fromByteCount: n, countStyle: .file) }
            dire("Téléchargement : \(f(recus))" + (total.map { " sur \(f($0))" } ?? ""))
        case .lecture(let n):
            progression = nil
            dire("Rangement des articles : \(n) lus. Cela prend quelques minutes.")
        case .misesAJour(let faites, let total):
            progression = Double(faites) / Double(max(total, 1))
            dire("Mises à jour quotidiennes : \(faites) sur \(total)")
        }
    }

    private func finir(_ m: String) {
        tache = nil
        progression = nil
        dire(m)
    }

    private func dire(_ m: String) {
        message = m
        quandChange?()
    }
}
