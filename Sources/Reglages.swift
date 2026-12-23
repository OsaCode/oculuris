import AppKit
import ServiceManagement

@MainActor
final class Reglages: NSObject, NSWindowDelegate {
    private let fenetre: NSWindow
    private let codes: [CodeConnu]
    private let bibliotheque: Bibliotheque
    private let choixCode = NSPopUpButton()
    private let ouverture = NSButton(checkboxWithTitle: "Ouvrir au démarrage du Mac", target: nil, action: nil)
    private let choixStyle = NSPopUpButton()
    private let choixDelai = NSPopUpButton()
    private let stockage = NSTextField(labelWithString: "")
    private let ident = NSTextField()
    private let secret = NSSecureTextField()
    private let etat = NSTextField(wrappingLabelWithString: "")
    private let autorisation = NSTextField(wrappingLabelWithString: "")
    var quandCodeChange: ((String) -> Void)?
    var quandStyleChange: (() -> Void)?

    static var codeParDefaut: String {
        get { UserDefaults.standard.string(forKey: "codeParDefaut") ?? "civ" }
        set { UserDefaults.standard.set(newValue, forKey: "codeParDefaut") }
    }

    init(codes: [CodeConnu], bibliotheque: Bibliotheque) {
        self.codes = codes
        self.bibliotheque = bibliotheque
        fenetre = NSWindow(contentRect: NSRect(x: 0, y: 0, width: 480, height: 420), styleMask: [.titled, .closable], backing: .buffered, defer: false)
        super.init()
        fenetre.title = "Réglages d'Oculuris"
        fenetre.isReleasedWhenClosed = false

        choixCode.addItem(withTitle: "Ignorer l'article")
        for c in codes { choixCode.addItem(withTitle: c.nom) }
        choixCode.target = self
        choixCode.action = #selector(changerCode)
        ouverture.target = self
        ouverture.action = #selector(changerOuverture)
        for s in StyleLoupe.tous {
            choixStyle.addItem(withTitle: s.nom)
            choixStyle.lastItem?.image = s.apercu
        }
        choixStyle.target = self
        choixStyle.action = #selector(changerStyle)
        for d in Reserve.delais { choixDelai.addItem(withTitle: d.nom) }
        choixDelai.target = self
        choixDelai.action = #selector(changerDelai)
        stockage.textColor = .secondaryLabelColor
        ident.placeholderString = "Client ID"
        secret.placeholderString = "Client Secret"

        let enregistrer = NSButton(title: "Enregistrer et tester", target: self, action: #selector(enregistrerPiste))
        let inscription = NSButton(title: "Ouvrir piste.gouv.fr", target: self, action: #selector(ouvrirPiste))
        let systeme = NSButton(title: "Ouvrir les autorisations du Mac", target: self, action: #selector(ouvrirAutorisations))
        let ouvrirDossier = NSButton(title: "Ouvrir le dossier", target: self, action: #selector(montrerDossier))
        let delai = NSStackView(views: [NSTextField(labelWithString: "Garder les textes consultés :"), choixDelai])
        delai.spacing = 8
        let espace = NSStackView(views: [ouvrirDossier, stockage])
        espace.spacing = 10
        let boutons = NSStackView(views: [enregistrer, inscription])
        boutons.spacing = 8

        let pile = NSStackView(views: [
            intitule("Article cité sans code"), choixCode,
            intitule("Apparence de la loupe"), choixStyle, ouverture,
            intitule("Lecture de l'écran"), autorisation, systeme,
            intitule("Références gardées sur ce Mac"), delai, espace,
            intitule("Accès PISTE (facultatif)"),
            note("Il donne la version à jour des articles et les arrêts récents. Sans lui, l'application utilise des copies libres. Les identifiants restent dans le trousseau de ce Mac."),
            ident, secret, boutons, etat,
        ])
        pile.orientation = .vertical
        pile.alignment = .leading
        pile.spacing = 8
        for v in [ouverture, systeme, espace] as [NSView] { pile.setCustomSpacing(20, after: v) }
        pile.translatesAutoresizingMaskIntoConstraints = false
        let vue = NSView()
        vue.addSubview(pile)
        fenetre.contentView = vue
        NSLayoutConstraint.activate([
            pile.leadingAnchor.constraint(equalTo: vue.leadingAnchor, constant: 24),
            pile.trailingAnchor.constraint(equalTo: vue.trailingAnchor, constant: -24),
            pile.topAnchor.constraint(equalTo: vue.topAnchor, constant: 20),
            pile.bottomAnchor.constraint(equalTo: vue.bottomAnchor, constant: -20),
            pile.widthAnchor.constraint(equalToConstant: 432),
            ident.widthAnchor.constraint(equalToConstant: 432),
            secret.widthAnchor.constraint(equalToConstant: 432),
        ])
    }

    private func intitule(_ s: String) -> NSTextField {
        let l = NSTextField(labelWithString: s)
        l.font = .boldSystemFont(ofSize: 13)
        return l
    }
    private func note(_ s: String) -> NSTextField {
        let l = NSTextField(wrappingLabelWithString: s)
        l.font = .systemFont(ofSize: 11)
        l.textColor = .secondaryLabelColor
        l.preferredMaxLayoutWidth = 432
        return l
    }

    func montrer() {
        choixCode.selectItem(at: (codes.firstIndex { $0.id == Self.codeParDefaut } ?? -1) + 1)
        ouverture.state = SMAppService.mainApp.status == .enabled ? .on : .off
        choixStyle.selectItem(at: StyleLoupe.tous.firstIndex { $0.id == StyleLoupe.actuel.id } ?? 0)
        choixDelai.selectItem(at: Reserve.delais.firstIndex { $0.jours == Reserve.jours } ?? 2)
        actualiserStockage()
        Task {
            await bibliotheque.purger()
            actualiserStockage()
        }
        ident.stringValue = Trousseau.lire("id")
        secret.stringValue = Trousseau.lire("secret")
        etat.stringValue = ""
        autorisation.stringValue = CGPreflightScreenCaptureAccess() ? "Autorisée." : "Pas encore autorisée : coche Oculuris dans Enregistrement de l'écran, puis relance l'application."
        if !fenetre.isVisible { fenetre.center() }
        NSApp.activate(ignoringOtherApps: true)
        fenetre.makeKeyAndOrderFront(nil)
    }

    @objc private func changerCode() {
        let i = choixCode.indexOfSelectedItem
        Self.codeParDefaut = i > 0 ? codes[i - 1].id : ""
        quandCodeChange?(Self.codeParDefaut)
    }

    @objc private func changerStyle() {
        let i = choixStyle.indexOfSelectedItem
        guard StyleLoupe.tous.indices.contains(i) else { return }
        UserDefaults.standard.set(StyleLoupe.tous[i].id, forKey: "styleLoupe")
        quandStyleChange?()
    }

    @objc private func changerDelai() {
        let i = choixDelai.indexOfSelectedItem
        guard Reserve.delais.indices.contains(i) else { return }
        Reserve.jours = Reserve.delais[i].jours
        Task {
            await bibliotheque.purger()
            actualiserStockage()
        }
    }

    private func actualiserStockage() {
        let b = Reserve.habituelle.bilan()
        stockage.stringValue = b.nombre == 0 ? "Aucune référence gardée"
            : "\(b.nombre) référence\(b.nombre > 1 ? "s" : ""), \(ByteCountFormatter.string(fromByteCount: Int64(b.octets), countStyle: .file))"
    }

    @objc private func montrerDossier() {
        do {
            try Reserve.habituelle.creerDossier()
            NSWorkspace.shared.open(Reserve.habituelle.dossier)
        } catch { stockage.stringValue = "Dossier inaccessible : \(error.localizedDescription)" }
    }

    @objc private func changerOuverture() {
        do {
            if ouverture.state == .on { try SMAppService.mainApp.register() } else { try SMAppService.mainApp.unregister() }
        } catch {
            ouverture.state = SMAppService.mainApp.status == .enabled ? .on : .off
            etat.stringValue = "Ouverture au démarrage impossible : \(error.localizedDescription)"
        }
    }

    @objc private func enregistrerPiste() {
        Trousseau.ecrire("id", ident.stringValue.trimmingCharacters(in: .whitespacesAndNewlines))
        Trousseau.ecrire("secret", secret.stringValue.trimmingCharacters(in: .whitespacesAndNewlines))
        guard !ident.stringValue.isEmpty, !secret.stringValue.isEmpty else {
            etat.stringValue = "Identifiants effacés."
            Task { await bibliotheque.oublier() }
            return
        }
        etat.stringValue = "Test en cours…"
        Task {
            await bibliotheque.oublier()
            do {
                try await bibliotheque.testerPiste()
                etat.stringValue = "Connexion réussie."
            } catch { etat.stringValue = "Échec : \(error.localizedDescription)" }
        }
    }

    @objc private func ouvrirPiste() { NSWorkspace.shared.open(URL(string: "https://piste.gouv.fr/registration")!) }
    @objc private func ouvrirAutorisations() { Self.ouvrirAutorisationEcran() }
    static func ouvrirAutorisationEcran() {
        NSWorkspace.shared.open(URL(string: "x-apple.systempreferences:com.apple.preference.security?Privacy_ScreenCapture")!)
    }
}
