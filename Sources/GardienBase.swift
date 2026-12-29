import Foundation

/// Lance les téléchargements de la base officielle et raconte où ils en sont.
@MainActor
final class GardienBase {
    /// Dans l'ordre des téléchargements : les plus légers d'abord.
    private let bases: [(nom: String, poids: String, parties: Set<PartieLocale>, base: SourceOfficielle)] = [
        ("Conseil constitutionnel", "13 Mo", [.constit], BaseDecisions.constit),
        ("Constitution de 1958", "moins de 1 Mo", [.const58], BaseTraites.constitution1958),
        ("Convention européenne des droits de l'homme", "1 Mo", [.cedh], BaseTraites.cedh),
        ("Traités et Charte de l'Union", "2 Mo", [.traites], BaseTraites.habituelle),
        ("Règlements et directives de l'Union", "30 Mo", [.ue], BaseActes.habituelle),
        ("Cour de cassation, arrêts publiés", "250 Mo", [.cass], BaseDecisions.cassation),
        ("Cour de cassation, arrêts inédits", "660 Mo", [.inca], BaseDecisions.inedits),
        ("Codes et lois", "1,2 Go", [.codes, .lois, .concorde], BaseLegi.habituelle),
        ("Jurisprudence administrative", "1,2 Go", [.ce, .caa], BaseDecisions.administratives),
        // Leurs textes arrivent un par un, en près d'une heure : ils passent après tout le reste.
        ("Arrêts de la CourEDH", "1 Mo, ou environ 220 Mo avec tous les textes", [.edh, .edhTextes], BaseEurope.edh),
        ("Arrêts de la CJUE", "16 Mo, ou environ 1,2 Go avec tous les textes", [.cjue, .cjueTextes], BaseEurope.cjue),
    ]
    private var tache: Task<Void, Never>?
    private var minuterie: Timer?
    private(set) var message = ""
    private(set) var progression: Double?
    var quandChange: (() -> Void)?

    var enCours: Bool { tache != nil }
    /// Ce qui est vraiment sur le Mac, quelles que soient les cases cochées.
    var presentes: Set<PartieLocale> { bases.reduce(into: []) { $0.formUnion($1.base.parties) } }

    /// Parties demandées dont le téléchargement n'est pas fini : il reprend au lancement suivant.
    private var voulues: Set<PartieLocale> {
        get { Set((UserDefaults.standard.stringArray(forKey: "telechargementVoulu") ?? []).compactMap(PartieLocale.init)) }
        set { UserDefaults.standard.set(newValue.isEmpty ? nil : newValue.map(\.rawValue).sorted(), forKey: "telechargementVoulu") }
    }

    /// Vérifie au lancement, puis toutes les six heures. Ne touche à rien si la base n'est pas installée, sauf téléchargement à reprendre.
    func surveiller() {
        actualiserEnFond()
        minuterie = Timer.scheduledTimer(withTimeInterval: 6 * 3600, repeats: true) { [weak self] _ in
            Task { @MainActor in self?.actualiserEnFond() }
        }
    }

    private func actualiserEnFond() { if !voulues.isEmpty || bases.contains(where: \.base.installee) { lancer(complete: false) } }

    /// Avec `complete`, applique les cases cochées : télécharge ce qui manque et retire le reste. Sinon, met seulement à jour ce qui est installé.
    /// `codesSeuls` : ne touche qu'aux codes et aux lois, en gardant les parties installées.
    func lancer(complete: Bool, codesSeuls: Bool = false) {
        guard tache == nil else { return }
        let legi = BaseLegi.habituelle.parties
        let voulues = codesSeuls ? legi : PartieLocale.choisies, reprises = complete ? [] : self.voulues
        let aTraiter = codesSeuls ? bases.filter { !$0.parties.isDisjoint(with: legi) } : bases.filter { $0.base.installee || !reprises.isDisjoint(with: $0.parties) || (complete && !voulues.isDisjoint(with: $0.parties)) }
        guard !aTraiter.isEmpty else { return dire("Coche au moins une source à télécharger.") }
        if complete, !codesSeuls { self.voulues = voulues }
        enTete = ""
        dire("Connexion au site officiel…")
        tache = Task { [weak self] in
            var echecs: [String] = [], restantes: Set<PartieLocale> = []
            do {
                for b in aTraiter {
                    self?.commencer(b.nom)
                    // Une reprise complète ce qui manque sans jamais rien retirer.
                    let aReprendre = !reprises.isDisjoint(with: b.parties)
                    let travail = Task.detached(priority: .utility) {
                        if complete, voulues.isDisjoint(with: b.parties) { return try b.base.supprimer() }
                        let parties = aReprendre ? reprises.intersection(b.parties).union(b.base.parties) : voulues.intersection(b.parties)
                        try b.base.actualiser(complete: complete || aReprendre, voulues: parties) { etape in Task { @MainActor in self?.suivre(etape, b.nom) } }
                    }
                    // Une source en panne n'empêche pas les suivantes.
                    do { try await withTaskCancellationHandler { try await travail.value } onCancel: { travail.cancel() } } catch is CancellationError { throw CancellationError() } catch {
                        echecs.append("\(b.nom) : \(error.localizedDescription).")
                        restantes.formUnion((complete && !codesSeuls ? voulues : reprises).intersection(b.parties))
                    }
                }
                if !codesSeuls { self?.voulues = restantes }
                self?.finir(echecs.joined(separator: "\n"))
            } catch {
                // Arrêté par l'utilisateur : il le relancera lui-même.
                self?.voulues = []
                 self?.finir("Téléchargement interrompu ; il reprendra où il s'est arrêté.") }
        }
    }

    func annuler() { tache?.cancel() }

    /// Retélécharge les codes et les lois pour y ajouter ce qui manque, une fois finie la mise à jour en cours.
    func completerCodes() {
        Task {
            while let t = tache { await t.value }
            if !BaseLegi.habituelle.manques.isEmpty { lancer(complete: true, codesSeuls: true) }
        }
    }

    /// Télécharge ces sources en plus des autres, sans rien retirer, après le téléchargement en cours.
    func ajouter(_ parties: Set<PartieLocale>) {
        parties.forEach { $0.choisie = true }
        voulues.formUnion(parties)
        Task {
            while let t = tache { await t.value }
            // Un téléchargement arrêté par l'utilisateur vide la liste : celui-ci ne part pas non plus.
            if !voulues.isEmpty { lancer(complete: false) }
        }
    }

    /// Ce qu'un nouveau téléchargement des codes ajouterait ; vide si les cases cochées le prévoient déjà ou n'en veulent pas.
    var aCompleter: [(texte: String, detail: [String])] {
        let voulues = PartieLocale.choisies.intersection([.codes, .lois, .concorde]), base = BaseLegi.habituelle
        return voulues.isDisjoint(with: [.codes, .lois]) || !voulues.isSubset(of: base.parties) ? [] : base.manques
    }

    /// Ce que fera le bouton, d'après les cases cochées.
    var aFaire: String {
        let voulues = PartieLocale.choisies, presentes = presentes
        let nouvelles = bases.filter { !voulues.intersection($0.parties).isSubset(of: presentes) }
        let retirees = PartieLocale.allCases.filter { presentes.contains($0) && !voulues.contains($0) }
        var l: [String] = []
        if !nouvelles.isEmpty {
            l.append("À télécharger : " + nouvelles.map { b in
                // Une source peut n'être là qu'à moitié : on nomme ce qui manque, sans quoi elle semble redemandée pour rien.
                let la = b.parties.intersection(presentes)
                guard !la.isEmpty else { return "\(b.nom) (\(b.poids))" }
                let manque = PartieLocale.allCases.filter { b.parties.contains($0) && voulues.contains($0) && !presentes.contains($0) }.map(\.nom).joined(separator: " et ")
                if b.base is BaseEurope { return "\(manque) (\(b.poids))" }
                return "\(manque) (\(b.poids) : l'archive officielle est d'un seul bloc, avec ce que tu as déjà)"
            }.joined(separator: ", ") + ".")
        }
        if !retirees.isEmpty { l.append("À retirer de ce Mac : " + retirees.map(\.nom).joined(separator: ", ") + ". Il faudra les retélécharger pour les retrouver.") }
        return l.joined(separator: "\n")
    }

    /// Place prise, au total et par source.
    var bilan: String {
        let l = bases.filter(\.base.installee)
        guard !l.isEmpty else { return "Rien sur ce Mac pour l'instant : chaque texte demande un clic sur « Chercher sur internet »." }
        let f = { (n: Int64) in ByteCountFormatter.string(fromByteCount: n, countStyle: .file) }
        return "Place prise sur ce Mac : \(f(l.reduce(0) { $0 + $1.base.octets }))\n" + l.map { b in
            "• \(b.nom) : \(f(b.base.octets)), à jour au \(b.base.date.flatMap { dateLisible(jourISO($0)) } ?? "date inconnue")"
        }.joined(separator: "\n")
    }

    private var enTete = ""
    private var debutLecture: Date?
    private func commencer(_ nom: String) {
        enTete = nom
        debutLecture = nil
        progression = nil
        dire("\(nom) : recherche des mises à jour…")
    }

    private func suivre(_ e: EtapeBase, _ nom: String) {
        guard enCours, nom == enTete else { return }
        switch e {
        case .telechargement(let recus, let total):
            progression = total.map { Double(recus) / Double(max($0, 1)) }
            let f = { (n: Int64) in ByteCountFormatter.string(fromByteCount: n, countStyle: .file) }
            dire("\(nom) : \(f(recus))" + (total.map { " sur \(f($0))" } ?? ""))
        case .lecture(let n, let part):
            progression = part
            let debut = debutLecture ?? Date()
            debutLecture = debut
            // Les premières secondes ne disent rien de fiable sur la suite.
            let passe = Date().timeIntervalSince(debut), reste = part > 0.03 && passe > 8 ? passe * (1 - part) / part : nil
            let attente = reste.map { $0 < 60 ? ", encore moins d'une minute" : ", encore \(Int(($0 / 60).rounded(.up))) min environ" } ?? ""
            dire("\(nom) : rangement, \(Int(part * 100)) %, \(n.formatted(.number.locale(Locale(identifier: "fr_FR")))) textes lus\(attente)")
        case .finition:
            progression = 1
            dire("\(nom) : dernière étape, création de l'index…")
        case .misesAJour(let faites, let total):
            progression = Double(faites) / Double(max(total, 1))
            dire("\(nom) : mise à jour \(faites + 1) sur \(total)")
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
