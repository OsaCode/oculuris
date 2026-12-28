import AppKit
import UniformTypeIdentifiers

/// Une façon d'écrire propre à l'utilisateur : « C° » pour la Constitution.
struct Abreviation: Codable, Equatable {
    var abr: String
    var cible: String

    private static let cle = "abreviations"
    static var toutes: [Abreviation] {
        get { UserDefaults.standard.data(forKey: cle).flatMap { try? JSONDecoder().decode([Abreviation].self, from: $0) } ?? [] }
        set { UserDefaults.standard.set(try? JSONEncoder().encode(newValue), forKey: cle) }
    }
    var complete: Bool { ![abr, cible].contains { $0.trimmingCharacters(in: .whitespaces).isEmpty } }
}

/// Ce que le détecteur a compris d'une abréviation.
struct Verdict: Codable {
    var ok: Bool
    var message: String
}

/// Pile verticale de lignes que l'on ajoute et retire, commune aux deux tableaux des réglages.
@MainActor
private func pileDeLignes() -> NSStackView {
    let p = NSStackView(views: [])
    p.orientation = .vertical
    p.alignment = .leading
    p.spacing = 6
    return p
}

/// Tableau « J'écris … cela désigne … » de l'onglet Détection.
@MainActor
final class TableAbreviations: NSObject, NSComboBoxDelegate {
    private struct Ligne {
        let vue: NSStackView
        let abr: NSTextField
        let cible: NSComboBox
        let etat: NSTextField
        let retirer: NSButton
    }
    let vue = pileDeLignes()
    private let cibles: [String]
    private var lignes: [Ligne] = []
    /// Enregistre, prévient le détecteur et renvoie ce qu'il a compris.
    var quandChange: (([Abreviation]) -> [Verdict])?
    var quandTailleChange: (() -> Void)?
    var quandAjout: (() -> Void)?

    init(codes: [CodeConnu]) {
        cibles = ["Constitution"] + codes.map(\.nom) + Traite.codes.map(\.nom) + BaseActes.principaux.map(\.nom) + ["Conseil constitutionnel", "Conseil d'État", "Tribunal des conflits", "Cour administrative d'appel", "Cour de cassation"]
            + ["1re chambre civile", "2e chambre civile", "3e chambre civile", "chambre commerciale", "chambre sociale", "chambre criminelle", "chambre mixte", "assemblée plénière"].map { "Cour de cassation, " + $0 }
        super.init()
    }

    func charger() {
        for l in lignes { l.vue.removeFromSuperview() }
        lignes = []
        for a in Abreviation.toutes { ajouter(a) }
        juger(enregistrer: false)
    }

    @objc func ajouterVide() {
        ajouter(Abreviation(abr: "", cible: ""))
        quandAjout?()
        lignes.last?.abr.window?.makeFirstResponder(lignes.last?.abr)
    }

    private func ajouter(_ a: Abreviation) {
        let abr = NSTextField(), cible = NSComboBox(), etat = NSTextField(wrappingLabelWithString: "")
        abr.stringValue = a.abr
        abr.placeholderString = "C°"
        abr.delegate = self
        cible.addItems(withObjectValues: cibles)
        cible.completes = true
        cible.numberOfVisibleItems = 12
        cible.stringValue = a.cible
        cible.placeholderString = "Constitution, loi n° 85-677, Civ. 1re, 3 mai 2000…"
        cible.delegate = self
        etat.font = .systemFont(ofSize: 11)
        etat.preferredMaxLayoutWidth = Reglages.largeur
        let retirer = NSButton(title: "−", target: self, action: #selector(retirerLigne))
        retirer.toolTip = "Retirer cette abréviation"
        abr.widthAnchor.constraint(equalToConstant: 100).isActive = true
        cible.widthAnchor.constraint(equalToConstant: 290).isActive = true
        let haut = NSStackView(views: [abr, NSTextField(labelWithString: "→"), cible, retirer])
        haut.spacing = 8
        let v = pileDeLignes()
        v.spacing = 2
        v.addArrangedSubview(haut)
        v.addArrangedSubview(etat)
        vue.addArrangedSubview(v)
        lignes.append(Ligne(vue: v, abr: abr, cible: cible, etat: etat, retirer: retirer))
    }

    @objc private func retirerLigne(_ b: NSButton) {
        guard let i = lignes.firstIndex(where: { $0.retirer === b }) else { return }
        lignes.remove(at: i).vue.removeFromSuperview()
        juger(enregistrer: true)
    }

    func controlTextDidEndEditing(_ notification: Notification) { juger(enregistrer: true) }

    func comboBoxSelectionDidChange(_ notification: Notification) {
        guard let c = notification.object as? NSComboBox, c.indexOfSelectedItem >= 0, cibles.indices.contains(c.indexOfSelectedItem) else { return }
        // Le champ ne contient pas encore l'élément choisi à ce moment.
        c.stringValue = cibles[c.indexOfSelectedItem]
        juger(enregistrer: true)
    }

    private func juger(enregistrer: Bool) {
        let valeurs = lignes.map { Abreviation(abr: $0.abr.stringValue.trimmingCharacters(in: .whitespaces), cible: $0.cible.stringValue.trimmingCharacters(in: .whitespaces)) }
        let completes = valeurs.filter(\.complete)
        if enregistrer {
            if completes == Abreviation.toutes, lignes.allSatisfy({ !$0.etat.stringValue.isEmpty }) { return }
            Abreviation.toutes = completes
        }
        var verdicts = (quandChange?(completes) ?? [])[...]
        for (l, v) in zip(lignes, valeurs) {
            let verdict = v.complete ? verdicts.popFirst() : nil
            l.etat.stringValue = verdict.map { ($0.ok ? "✓ " : "✗ ") + $0.message } ?? ""
            l.etat.textColor = verdict?.ok == false ? .labelColor : .secondaryLabelColor
            l.etat.isHidden = verdict == nil
        }
        quandTailleChange?()
    }

    @objc func exporter() {
        let p = NSSavePanel()
        p.nameFieldStringValue = "Abréviations Oculuris.json"
        p.allowedContentTypes = [.json]
        guard p.runModal() == .OK, let u = p.url else { return }
        let e = JSONEncoder()
        e.outputFormatting = [.prettyPrinted, .sortedKeys]
        do { try e.encode(Abreviation.toutes).write(to: u) } catch { prevenir("Exportation impossible", error.localizedDescription) }
    }

    /// Ajoute les abréviations d'un fichier ; celles qui existent déjà prennent le sens du fichier.
    @objc func importer() {
        let p = NSOpenPanel()
        p.allowedContentTypes = [.json]
        guard p.runModal() == .OK, let u = p.url else { return }
        guard let d = try? Data(contentsOf: u), let l = try? JSONDecoder().decode([Abreviation].self, from: d) else {
            return prevenir("Fichier non reconnu", "Choisis un fichier exporté depuis Oculuris.")
        }
        let nouvelles = l.filter(\.complete)
        Abreviation.toutes = Abreviation.toutes.filter { a in !nouvelles.contains { $0.abr == a.abr } } + nouvelles
        charger()
    }

    private func prevenir(_ titre: String, _ texte: String) {
        let a = NSAlert()
        a.messageText = titre
        a.informativeText = texte
        a.runModal()
    }
}

/// Tableau « élément de la référence → ce que je veux copier » de l'onglet Copiage.
@MainActor
final class TableRemplacements: NSObject, NSTextFieldDelegate {
    private struct Ligne {
        let vue: NSStackView
        let element: NSPopUpButton
        let texte: NSTextField
        let retirer: NSButton
        /// Texte proposé d'office ; tant qu'il n'a pas été modifié, il suit la présentation choisie.
        var propose: String
    }
    let vue = pileDeLignes()
    private var lignes: [Ligne] = []
    private var elements: [Copie.Element] = []
    /// Vrai pour la jurisprudence, faux pour les dispositions ; nil avant le premier affichage.
    private(set) var genre: Bool?
    var quandChange: (([Copie.Remplacement]) -> Void)?
    var quandAjout: (() -> Void)?
    private var usage: (String) -> String = { _ in "" }

    var valeurs: [Copie.Remplacement] {
        lignes.map { Copie.Remplacement(element: elements[max(0, $0.element.indexOfSelectedItem)].id, texte: $0.texte.stringValue) }
    }

    func charger(_ l: [Copie.Remplacement], parmi e: [Copie.Element], genre: Bool, usage: @escaping (String) -> String) {
        self.usage = usage
        // Les champs en cours de saisie ne sont pas recréés s'ils disent déjà la même chose.
        if self.genre == genre, l == valeurs { return reproposer() }
        self.genre = genre
        elements = e
        for x in lignes { x.vue.removeFromSuperview() }
        lignes = []
        for r in l { ajouter(r) }
    }

    private func reproposer() {
        var change = false
        for (i, v) in valeurs.enumerated() where v.texte.isEmpty || v.texte == lignes[i].propose {
            let t = usage(v.element)
            if t != v.texte, lignes[i].texte.currentEditor() == nil { lignes[i].texte.stringValue = t; change = true }
            lignes[i].propose = t
        }
        if change { quandChange?(valeurs) }
    }

    @objc func ajouterVide() {
        let pris = Set(valeurs.map(\.element)), id = (elements.first { !pris.contains($0.id) } ?? elements[0]).id
        ajouter(Copie.Remplacement(element: id, texte: usage(id)))
        quandChange?(valeurs)
        quandAjout?()
        lignes.last?.texte.window?.makeFirstResponder(lignes.last?.texte)
    }

    private func ajouter(_ r: Copie.Remplacement) {
        let menu = NSPopUpButton(), texte = NSTextField()
        for e in elements { menu.addItem(withTitle: e.nom) }
        menu.selectItem(at: elements.firstIndex { $0.id == r.element } ?? 0)
        menu.target = self
        menu.action = #selector(changer)
        texte.stringValue = r.texte
        texte.placeholderString = "à écrire"
        texte.delegate = self
        let retirer = NSButton(title: "−", target: self, action: #selector(retirerLigne))
        retirer.toolTip = "Ne plus remplacer cet élément"
        menu.widthAnchor.constraint(equalToConstant: 230).isActive = true
        texte.widthAnchor.constraint(equalToConstant: 175).isActive = true
        let v = NSStackView(views: [menu, NSTextField(labelWithString: "→"), texte, retirer])
        v.spacing = 8
        vue.addArrangedSubview(v)
        lignes.append(Ligne(vue: v, element: menu, texte: texte, retirer: retirer, propose: usage(r.element)))
    }

    @objc private func retirerLigne(_ b: NSButton) {
        guard let i = lignes.firstIndex(where: { $0.retirer === b }) else { return }
        lignes.remove(at: i).vue.removeFromSuperview()
        quandChange?(valeurs)
    }

    @objc private func changer(_ menu: NSPopUpButton) {
        if let i = lignes.firstIndex(where: { $0.element === menu }) {
            let t = usage(valeurs[i].element)
            // Un texte déjà personnalisé est gardé.
            if [lignes[i].propose, ""].contains(lignes[i].texte.stringValue) { lignes[i].texte.stringValue = t }
            lignes[i].propose = t
        }
        quandChange?(valeurs)
    }
    func controlTextDidChange(_ notification: Notification) { quandChange?(valeurs) }
}
