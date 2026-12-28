import AppKit
import ServiceManagement

@MainActor
final class Reglages: NSObject, NSWindowDelegate, NSTextFieldDelegate {
    static let largeur: CGFloat = 500
    private let fenetre: NSWindow
    private let codes: [CodeConnu]
    private let bibliotheque: Bibliotheque
    private let choixCode = NSPopUpButton()
    private let ouverture = NSButton(checkboxWithTitle: "Ouvrir au démarrage du Mac", target: nil, action: nil)
    private let choixStyle = NSPopUpButton()
    private let personnaliser = NSButton(checkboxWithTitle: "Personnaliser", target: nil, action: nil)
    private let couleurLoupe = NSColorWell()
    private let couleurPastille = NSColorWell()
    private let opaciteLoupe = NSSlider(value: 1, minValue: 0.1, maxValue: 1, target: nil, action: nil)
    private let opacitePastille = NSSlider(value: 1, minValue: 0, maxValue: 1, target: nil, action: nil)
    private let valeurLoupe = NSTextField(labelWithString: "")
    private let valeurPastille = NSTextField(labelWithString: "")
    private let exempleLoupe = NSImageView()
    private var lignesPerso: [NSView] = []
    private let translucidite = NSSlider(value: 0.5, minValue: 0, maxValue: 1, target: nil, action: nil)
    private let choixVerre = NSSegmentedControl(labels: ["Dépoli", "Clair"], trackingMode: .selectOne, target: nil, action: nil)
    private var ligneChoixVerre: NSView?
    private let valeurTranslucidite = NSTextField(labelWithString: "")
    private let largeurEncart = NSSlider(value: LimitesEncart.largeurHabituelle, minValue: LimitesEncart.largeurs.lowerBound, maxValue: LimitesEncart.largeurs.upperBound, target: nil, action: nil)
    private let hauteurEncart = NSSlider(value: LimitesEncart.hauteurHabituelle, minValue: LimitesEncart.hauteurs.lowerBound, maxValue: LimitesEncart.hauteurs.upperBound, target: nil, action: nil)
    private let valeurLargeur = NSTextField(labelWithString: "")
    private let valeurHauteur = NSTextField(labelWithString: "")
    private let choixDelai = NSPopUpButton()
    private let stockage = NSTextField(labelWithString: "")
    private let gardien: GardienBase
    private let miseAJour: MiseAJour
    private let onglets = NSSegmentedControl(labels: ["Général", "Apparence", "Détection", "Textes et sources", "Copiage"], trackingMode: .selectOne, target: nil, action: nil)
    /// Dans l'ordre des onglets.
    private enum Onglet: Int { case general, apparence, detection, textes, copiage }
    private var onglet: Onglet { Onglet(rawValue: onglets.selectedSegment) ?? .general }
    private var general: [NSView] = []
    private var apparence: [NSView] = []
    private var detection: [NSView] = []
    private let abreviations: TableAbreviations
    var quandAbreviationsChange: (([Abreviation]) -> [Verdict])?
    private var textes: [NSView] = []
    private var copiage: [NSView] = []
    private let choixFormat = NSPopUpButton()
    private let choixPlace = NSPopUpButton()
    private let choixNiveau = NSPopUpButton()
    private let casePerso = NSButton(checkboxWithTitle: "Personnaliser", target: nil, action: nil)
    private let remplacements = TableRemplacements()
    private var lignesRemplacements: [NSView] = []
    private let caseGuillemets = NSButton(checkboxWithTitle: "Mettre le texte entre guillemets", target: nil, action: nil)
    private let caseItalique = NSButton(checkboxWithTitle: "Mettre le texte en italique", target: nil, action: nil)
    private let caseGras = NSButton(checkboxWithTitle: "Mettre la référence en gras", target: nil, action: nil)
    private let caseLien = NSButton(checkboxWithTitle: "Faire de la référence un lien vers Légifrance ou Judilibre", target: nil, action: nil)
    private let casePublication = NSButton(checkboxWithTitle: "Préciser si la décision est publiée", target: nil, action: nil)
    /// Les mêmes contrôles servent aux deux, selon ce qui est choisi ici.
    private let genreCopie = NSSegmentedControl(labels: ["Disposition", "Jurisprudence"], trackingMode: .selectOne, target: nil, action: nil)
    private let icone = NSTextField()
    private let couleurEncadre = NSPopUpButton()
    private var ligneEncadre: NSView?
    private let apercuCopie = NSTextField(wrappingLabelWithString: "")
    private let noteFormat = NSTextField(wrappingLabelWithString: "")
    private let verifAuto = NSButton(checkboxWithTitle: "Vérifier chaque jour s'il existe une nouvelle version", target: nil, action: nil)
    private let etatMaj = NSTextField(wrappingLabelWithString: "")
    private let boutonMaj = NSButton(title: "", target: nil, action: nil)
    private let etatBase = NSTextField(wrappingLabelWithString: "")
    private let aCompleter = NSStackView()
    private let barre = NSProgressIndicator()
    private let boutonBase = NSButton(title: "", target: nil, action: nil)
    /// Une case par partie, titres courts : le détail est dans la bulle d'aide.
    private let casesSources: [(partie: PartieLocale, case: NSButton)] = [
        (.constit, "Décisions (DC, QPC…)", "Toutes les décisions du Conseil constitutionnel depuis 1958"), (.const58, "Const. 1958", "Constitution du 4 octobre 1958, dans sa version en vigueur. La source « Lois » y ajoute les versions antérieures"),
        (.cedh, "Convention et protocoles", "Convention européenne des droits de l'homme et ses Protocoles n° 1, 4, 6, 7, 12, 13 et 16"),
        (.traites, "Traités et Charte", "TUE, TFUE et Charte des droits fondamentaux de l'Union européenne"),
        (.ue, "Règl. et directives", "Les principaux actes de l'Union européenne (RGPD, Rome I, Bruxelles I bis, directives de consommation, de droit du travail…), dans leur dernière version consolidée. Tout autre acte se télécharge depuis l'encart, d'un clic, puis reste sur ce Mac"),
        (.cjue, "Liste des arrêts", "Tous les arrêts de la Cour de justice (CJCE, puis CJUE) et du Tribunal de l'Union. Sans « Tous les textes », chacun se télécharge depuis l'encart, d'un clic, puis reste sur ce Mac"),
        (.cjueTextes, "Tous les textes", "Télécharge aussi d'avance le texte de chaque arrêt, pour les ouvrir sans internet. Environ 1,2 Go à télécharger, 340 Mo sur le disque, 45 minutes"),
        (.edh, "Liste des arrêts", "Tous les arrêts de la Cour européenne des droits de l'homme. Sans « Tous les textes », chacun se télécharge depuis l'encart, d'un clic, puis reste sur ce Mac. Plus de la moitié n'existent qu'en anglais : Oculuris le dit et donne le lien"),
        (.edhTextes, "Tous les textes", "Télécharge aussi d'avance les 11 900 arrêts qui ont un texte français, pour les ouvrir sans internet. Environ 220 Mo à télécharger, 170 Mo sur le disque, 10 minutes"),
        (.codes, "Codes", "Tous les codes, avec leurs versions antérieures"),
        (.lois, "Lois", "Constitution, lois, ordonnances et décrets en vigueur, avec leurs versions antérieures"), (.concorde, "Anciens numéros", "Correspondances entre anciens et nouveaux articles : le 1240 du Code civil est l'ancien 1382"), (.ce, "CE et TC", "Conseil d'État et Tribunal des conflits"),
        (.caa, "CAA", "Cours administratives d'appel"), (.cass, "Arrêts publiés", "Arrêts de la Cour de cassation publiés au Bulletin"), (.inca, "Inédits", "Arrêts de la Cour de cassation non publiés"),
    ].map { p, titre, aide in
        let b = NSButton(checkboxWithTitle: titre, target: nil, action: nil)
        b.toolTip = aide
        return (p, b)
    }
    private let ident = NSTextField()
    private let secret = NSSecureTextField()
    private let etat = NSTextField(wrappingLabelWithString: "")
    private let autorisation = NSTextField(wrappingLabelWithString: "")
    var quandCodeChange: ((String) -> Void)?
    var quandStyleChange: (() -> Void)?
    var quandReactiviteChange: (() -> Void)?
    private let caseEconomie = NSButton(checkboxWithTitle: "Économiser l'énergie", target: nil, action: nil)
    private let caseReactivite = NSButton(checkboxWithTitle: "Cacher les loupes dès que la page défile", target: nil, action: nil)
    var quandTransluciditeChange: (() -> Void)?
    var quandLimitesChangent: (() -> Void)?
    var quandExemple: ((NSRect) -> Void)?

    /// Valeur de `codeParDefaut` qui fait poser la question au clic.
    nonisolated static let demander = "?"
    static var codeParDefaut: String {
        get { UserDefaults.standard.string(forKey: "codeParDefaut") ?? demander }
        set { UserDefaults.standard.set(newValue, forKey: "codeParDefaut") }
    }

    /// Au-delà, le contenu défile : la fenêtre ne doit jamais grandir au point de cacher ses propres boutons.
    private static let hauteurMax: CGFloat = 640
    private let defilement = NSScrollView()
    private var contenuPage: NSStackView?

    init(codes: [CodeConnu], bibliotheque: Bibliotheque, gardien: GardienBase, miseAJour: MiseAJour) {
        self.gardien = gardien
        self.miseAJour = miseAJour
        self.codes = codes
        self.bibliotheque = bibliotheque
        abreviations = TableAbreviations(codes: codes)
        fenetre = NSWindow(contentRect: NSRect(x: 0, y: 0, width: 548, height: 420), styleMask: [.titled, .closable], backing: .buffered, defer: false)
        super.init()
        fenetre.title = "Réglages d'Oculuris"
        fenetre.isReleasedWhenClosed = false
        fenetre.delegate = self

        choixCode.addItem(withTitle: "Ignorer l'article")
        choixCode.addItem(withTitle: "Demander la source au clic (par défaut)")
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
        caseEconomie.target = self
        caseEconomie.action = #selector(changerEconomie)
        caseEconomie.toolTip = "Oculuris regarde l'écran moins souvent : les loupes apparaissent et disparaissent un peu plus tard. Ce mode s'active aussi tout seul quand le mode économie d'énergie de macOS est allumé."
        caseReactivite.target = self
        caseReactivite.action = #selector(changerReactivite)
        caseReactivite.toolTip = "Décoché, Oculuris attend sa prochaine comparaison de l'écran, environ une demi-seconde."
        personnaliser.target = self
        personnaliser.action = #selector(basculerPerso)
        for c in [couleurLoupe, couleurPastille, opaciteLoupe, opacitePastille] as [NSControl] {
            c.target = self
            c.action = #selector(changerPerso)
        }
        choixVerre.target = self
        choixVerre.action = #selector(changerVerre)
        choixVerre.toolTip = "Dépoli : le fond est flouté, le texte reste lisible. Clair : on voit nettement au travers."
        for s in [largeurEncart, hauteurEncart] {
            s.target = self
            s.action = #selector(changerLimites)
        }
        largeurEncart.toolTip = "Largeur qu'un encart ne dépasse pas en s'ouvrant, en part de l'écran. Un titre long peut l'élargir un peu plus."
        hauteurEncart.toolTip = "Hauteur qu'un encart ne dépasse pas en s'ouvrant, en part de l'écran. Au-delà, le texte défile."
        translucidite.target = self
        translucidite.action = #selector(changerTranslucidite)
        for d in Reserve.delais { choixDelai.addItem(withTitle: d.nom) }
        choixDelai.target = self
        choixDelai.action = #selector(changerDelai)
        stockage.textColor = .secondaryLabelColor
        etatBase.preferredMaxLayoutWidth = Self.largeur
        etatBase.font = .systemFont(ofSize: 11)
        etatBase.textColor = .secondaryLabelColor
        aCompleter.orientation = .vertical
        aCompleter.alignment = .leading
        aCompleter.spacing = 4
        barre.isIndeterminate = false
        barre.minValue = 0
        barre.maxValue = 1
        boutonBase.target = self
        boutonBase.action = #selector(agirSurBase)
        for (_, c) in casesSources {
            c.target = self
            c.action = #selector(changerSources)
        }
        verifAuto.target = self
        verifAuto.action = #selector(changerVerification)
        boutonMaj.target = self
        boutonMaj.action = #selector(agirSurMaj)
        etatMaj.preferredMaxLayoutWidth = Self.largeur
        etatMaj.font = .systemFont(ofSize: 11)
        etatMaj.textColor = .secondaryLabelColor
        miseAJour.quandChange = { [weak self] in self?.actualiserMaj() }
        gardien.quandChange = { [weak self] in self?.actualiserBase() }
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

        func ligne(_ nom: String, _ vues: [NSView]) -> NSStackView {
            let l = NSTextField(labelWithString: nom)
            l.widthAnchor.constraint(equalToConstant: 150).isActive = true
            let p = NSStackView(views: [l] + vues)
            p.spacing = 10
            return p
        }
        func source(_ nom: String, _ parties: [PartieLocale]) -> NSStackView {
            let l = NSTextField(labelWithString: nom)
            l.widthAnchor.constraint(equalToConstant: 190).isActive = true
            let p = NSStackView(views: [l] + casesSources.filter { parties.contains($0.partie) }.map(\.case))
            p.spacing = 14
            return p
        }
        for s in [opaciteLoupe, opacitePastille, translucidite, largeurEncart, hauteurEncart] { s.widthAnchor.constraint(equalToConstant: 180).isActive = true }
        for c in [couleurLoupe, couleurPastille] {
            c.widthAnchor.constraint(equalToConstant: 44).isActive = true
            c.heightAnchor.constraint(equalToConstant: 24).isActive = true
        }
        let ligneStyle = NSStackView(views: [choixStyle, personnaliser])
        ligneStyle.spacing = 12
        lignesPerso = [
            ligne("Couleur de la loupe", [couleurLoupe, exempleLoupe]),
            ligne("Couleur de la pastille", [couleurPastille]),
            ligne("Opacité de la loupe", [opaciteLoupe, valeurLoupe]),
            ligne("Opacité de la pastille", [opacitePastille, valeurPastille]),
        ]
        let exemple = NSButton(title: "Voir un exemple", target: self, action: #selector(montrerExemple))
        let ligneType = ligne("Type de verre", [choixVerre])
        ligneChoixVerre = ligneType
        let ligneVerre = ligne("Translucidité", [translucidite, valeurTranslucidite])
        let ligneLargeur = ligne("Largeur maximale", [largeurEncart, valeurLargeur])
        let ligneHauteur = ligne("Hauteur maximale", [hauteurEncart, valeurHauteur])
        let habituelles = NSButton(title: "Tailles par défaut", target: self, action: #selector(remettreLimites))
        let actionsEncart = NSStackView(views: [exemple, habituelles])
        actionsEncart.spacing = 8
        let relancer = NSButton(title: "Redémarrer Oculuris", target: self, action: #selector(relancerApplication))
        let soutien = NSButton(title: "Soutenir sur Ko-fi", target: self, action: #selector(ouvrirKofi))
        soutien.toolTip = "ko-fi.com/osaaa"
        if let logo = Bundle.main.url(forResource: "kofi", withExtension: "pdf").flatMap({ NSImage(contentsOf: $0) }) {
            logo.size = NSSize(width: 16, height: 16)
            soutien.image = logo
            soutien.imagePosition = .imageLeading
        }
        let actionsMaj = NSStackView(views: [boutonMaj, relancer])
        actionsMaj.spacing = 8
        general = [
            intitule("Démarrage"), ouverture,
            intitule("Lecture de l'écran"), caseEconomie, autorisation, systeme,
            titreVersion(), verifAuto, etatMaj, actionsMaj, soutien,
        ]
        apparence = [intitule("Loupe"), ligneStyle] + lignesPerso + [
            caseReactivite,
            intitule("Encart"), ligneType, ligneVerre, ligneLargeur, ligneHauteur, actionsEncart,
        ]
        abreviations.quandChange = { [weak self] l in self?.quandAbreviationsChange?(l) ?? [] }
        abreviations.quandTailleChange = { [weak self] in if self?.onglet == .detection { self?.ajusterFenetre() } }
        let gestion = NSStackView(views: [
            NSButton(title: "+ Ajouter", target: abreviations, action: #selector(TableAbreviations.ajouterVide)),
            NSButton(title: "Importer…", target: abreviations, action: #selector(TableAbreviations.importer)),
            NSButton(title: "Exporter…", target: abreviations, action: #selector(TableAbreviations.exporter)),
        ])
        gestion.spacing = 8
        abreviations.quandAjout = { [weak self] in self?.montrerFin(gestion) }
        detection = [
            intitule("Mes abréviations"),
            note("À gauche, ce que tu écris ; à droite, ce que cela désigne : un code, la Constitution ou une juridiction de la liste, ou bien une loi ou un arrêt écrits normalement, par exemple « loi n° 85-677 du 5 juillet 1985 »."),
            abreviations.vue, gestion,
            note("L'abréviation d'un texte est reconnue à côté d'un article (« art. 55 C° »), celle d'un arrêt après le mot « arrêt », « affaire » ou « jurisprudence ». Elle passe avant celles d'Oculuris."),
        ]
        // Livrés avec Oculuris : ces cases, toujours cochées, montrent qu'ils sont là.
        let livres = [("DDHC", "Déclaration des droits de l'homme et du citoyen de 1789"), ("Préambule 1946", "Préambule de la Constitution du 27 octobre 1946")].map { titre, nom in
            let b = NSButton(checkboxWithTitle: titre, target: nil, action: nil)
            b.state = .on
            b.isEnabled = false
            b.toolTip = nom + ", livré avec Oculuris : rien à télécharger"
            return b
        }
        let sourcesConstitutionnelles = source("Sources constitutionnelles", [.const58])
        for b in livres { sourcesConstitutionnelles.addArrangedSubview(b) }
        textes = [
            intitule("Sources locales"),
            note("Textes officiels gardés sur ce Mac : ils s'ouvrent aussitôt, même hors connexion, et se mettent à jour chaque jour. Quand une source est là, Oculuris ne cherche ses textes sur internet que si tu cliques sur « Chercher sur internet »."),
            sourcesConstitutionnelles,
            source("Conseil constitutionnel", [.constit]),
            source("Normes de la CEDH", [.cedh]),
            source("Textes de l'Union européenne", [.traites, .ue]),
            source("Arrêts de la CJUE", [.cjue, .cjueTextes]),
            source("Arrêts de la CourEDH", [.edh, .edhTextes]),
            source("Dispositions légales", [.codes, .lois, .concorde]),
            source("Jurisprudence administrative", [.ce, .caa]),
            source("Jurisprudence judiciaire", [.cass, .inca]),
            boutonBase, barre, aCompleter, etatBase,
            intitule("Article cité sans code ni loi"), choixCode,
            intitule("Références gardées sur ce Mac"), delai, espace,
            intitule("Accès PISTE (facultatif)"),
            note("Il donne les arrêts récents. Sans lui, l'application utilise des copies libres. Les identifiants restent dans le trousseau de ce Mac."),
            ident, secret, boutons, etat,
        ]
        for f in Copie.Format.allCases { choixFormat.addItem(withTitle: f.nom) }
        for p in Copie.Place.allCases { choixPlace.addItem(withTitle: p.nom) }
        genreCopie.target = self
        genreCopie.action = #selector(changerGenreCopie)
        genreCopie.selectedSegment = 0
        for c in [choixFormat, choixPlace, choixNiveau, caseGuillemets, caseItalique, caseGras, caseLien, casePublication] as [NSControl] {
            c.target = self
            c.action = #selector(changerCopie)
        }
        for l in [apercuCopie, noteFormat] {
            l.preferredMaxLayoutWidth = Self.largeur
            l.font = .systemFont(ofSize: 11)
            l.textColor = .secondaryLabelColor
        }
        for c in Copie.Couleur.allCases {
            couleurEncadre.addItem(withTitle: c.nom)
            couleurEncadre.lastItem?.image = pastille(c)
        }
        couleurEncadre.target = self
        couleurEncadre.action = #selector(changerCopie)
        icone.alignment = .center
        icone.font = .systemFont(ofSize: 16)
        icone.delegate = self
        icone.widthAnchor.constraint(equalToConstant: 40).isActive = true
        let emojis = NSButton(title: "Emoji…", target: self, action: #selector(ouvrirEmojis))
        let encadre = ligne("Icône et couleur", [icone, emojis, couleurEncadre])
        ligneEncadre = encadre
        casePerso.target = self
        casePerso.action = #selector(changerCopie)
        remplacements.quandChange = { [weak self] _ in self?.changerCopie() }
        let ajoutRemplacement = NSButton(title: "+ Remplacer un élément", target: remplacements, action: #selector(TableRemplacements.ajouterVide))
        remplacements.quandAjout = { [weak self] in self?.montrerFin(ajoutRemplacement) }
        lignesRemplacements = [remplacements.vue, ajoutRemplacement]
        copiage = [
            intitule("Bouton Copier"), genreCopie,
            ligne("Format", [choixFormat]), encadre, ligne("Référence", [choixNiveau, casePerso]), remplacements.vue, ajoutRemplacement, ligne("Emplacement", [choixPlace]),
            caseGuillemets, caseItalique, caseGras, caseLien, casePublication, noteFormat,
            intitule("Ce qui sera copié"), apercuCopie,
        ]
        onglets.target = self
        onglets.action = #selector(changerOnglet)
        onglets.selectedSegment = 0
        let pile = NSStackView(views: general + apparence + detection + textes + copiage)
        pile.orientation = .vertical
        pile.alignment = .leading
        pile.spacing = 8
        for v in [genreCopie, noteFormat, choixCode, caseReactivite, actionsEncart, ouverture, systeme, etatBase, espace] as [NSView] { pile.setCustomSpacing(20, after: v) }
        pile.translatesAutoresizingMaskIntoConstraints = false
        // Les onglets restent en haut ; le reste défile quand il dépasse la hauteur permise.
        let vue = NSView(), page = PageReglages()
        page.translatesAutoresizingMaskIntoConstraints = false
        page.addSubview(pile)
        contenuPage = pile
        defilement.documentView = page
        defilement.drawsBackground = false
        defilement.hasVerticalScroller = true
        defilement.autohidesScrollers = true
        for v in [onglets, defilement] as [NSView] {
            v.translatesAutoresizingMaskIntoConstraints = false
            vue.addSubview(v)
        }
        fenetre.contentView = vue
        NSLayoutConstraint.activate([
            vue.widthAnchor.constraint(equalToConstant: Self.largeur + 48),
            onglets.leadingAnchor.constraint(equalTo: vue.leadingAnchor, constant: 24),
            onglets.topAnchor.constraint(equalTo: vue.topAnchor, constant: 20),
            defilement.topAnchor.constraint(equalTo: onglets.bottomAnchor, constant: 12),
            defilement.leadingAnchor.constraint(equalTo: vue.leadingAnchor), defilement.trailingAnchor.constraint(equalTo: vue.trailingAnchor),
            defilement.bottomAnchor.constraint(equalTo: vue.bottomAnchor),
            page.topAnchor.constraint(equalTo: defilement.contentView.topAnchor), page.leadingAnchor.constraint(equalTo: defilement.contentView.leadingAnchor),
            page.widthAnchor.constraint(equalToConstant: Self.largeur + 48),
            pile.leadingAnchor.constraint(equalTo: page.leadingAnchor, constant: 24),
            pile.topAnchor.constraint(equalTo: page.topAnchor, constant: 8),
            pile.bottomAnchor.constraint(equalTo: page.bottomAnchor, constant: -20),
            pile.widthAnchor.constraint(equalToConstant: Self.largeur),
            ident.widthAnchor.constraint(equalToConstant: Self.largeur),
            secret.widthAnchor.constraint(equalToConstant: Self.largeur),
            barre.widthAnchor.constraint(equalToConstant: Self.largeur),
        ])
    }

    /// « Oculuris 1.1.0 (3a8a55b) » : le numéro du commit est grisé et peut être copié.
    private func titreVersion() -> NSView {
        let nom = intitule("Oculuris \(MiseAJour.version)")
        guard let r = MiseAJour.revision else { return nom }
        let numero = NSTextField(labelWithString: "(\(r))")
        numero.font = .systemFont(ofSize: 13)
        numero.textColor = .secondaryLabelColor
        numero.isSelectable = true
        numero.toolTip = "Numéro précis de cette version : double-clic pour le sélectionner"
        let l = NSStackView(views: [nom, numero])
        l.spacing = 2
        return l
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
        l.preferredMaxLayoutWidth = Self.largeur
        return l
    }

    func montrer() {
        choixCode.selectItem(at: Self.codeParDefaut == Self.demander ? 1 : codes.firstIndex { $0.id == Self.codeParDefaut }.map { $0 + 2 } ?? 0)
        ouverture.state = SMAppService.mainApp.status == .enabled ? .on : .off
        choixStyle.selectItem(at: StyleLoupe.tous.firstIndex { $0.id == StyleLoupe.choisi.id } ?? 0)
        actualiserPerso()
        choixDelai.selectItem(at: Reserve.delais.firstIndex { $0.jours == Reserve.jours } ?? 2)
        actualiserBase()
        actualiserStockage()
        Task {
            await bibliotheque.purger()
            actualiserStockage()
        }
        ident.stringValue = Trousseau.lire("id")
        secret.stringValue = Trousseau.lire("secret")
        etat.stringValue = ""
        autorisation.stringValue = CGPreflightScreenCaptureAccess() ? "Autorisée." : "Pas encore autorisée : coche Oculuris dans Enregistrement de l'écran, puis relance l'application."
        caseReactivite.state = Reactivite.actif ? .on : .off
        caseEconomie.state = Rythme.econome ? .on : .off
        verifAuto.state = MiseAJour.automatique ? .on : .off
        actualiserMaj()
        changerOnglet()
        if !fenetre.isVisible { fenetre.center() }
        NSApp.activate(ignoringOtherApps: true)
        fenetre.makeKeyAndOrderFront(nil)
    }

    @objc private func changerCode() {
        let i = choixCode.indexOfSelectedItem
        Self.codeParDefaut = i > 1 ? codes[i - 2].id : i == 1 ? Self.demander : ""
        quandCodeChange?(Self.codeParDefaut)
    }

    /// Valide un champ encore en cours de saisie.
    func windowWillClose(_ notification: Notification) { _ = fenetre.makeFirstResponder(nil) }

    /// Ouvre directement l'onglet où l'on suit les téléchargements.
    func montrerTextes() {
        montrer()
        onglets.selectedSegment = Onglet.textes.rawValue
        changerOnglet()
    }

    @objc private func changerOnglet() {
        defer { defilement.contentView.scroll(to: .zero) }
        _ = fenetre.makeFirstResponder(nil)
        for v in general { v.isHidden = onglet != .general }
        for v in apparence { v.isHidden = onglet != .apparence }
        for v in detection { v.isHidden = onglet != .detection }
        for v in copiage { v.isHidden = onglet != .copiage }
        if !Verre.disponible { ligneChoixVerre?.isHidden = true }
        for v in lignesPerso { v.isHidden = onglet != .apparence || !StyleLoupe.personnalise }
        for v in textes { v.isHidden = onglet != .textes }
        switch onglet {
        case .general: actualiserMaj()
        case .apparence: break
        case .detection: abreviations.charger()
        case .textes: actualiserBase()
        case .copiage: actualiserCopie()
        }
        ajusterFenetre()
    }

    /// Rond de couleur proche du fond que donnera Notion.
    private func pastille(_ c: Copie.Couleur) -> NSImage {
        let t: Teinte
        switch c {
        case .aucune: t = .blanc
        case .gris: t = Teinte(r: 0.80, v: 0.80, b: 0.78)
        case .marron: t = Teinte(r: 0.80, v: 0.68, b: 0.60)
        case .orange: t = Teinte(r: 0.98, v: 0.73, b: 0.48)
        case .jaune: t = Teinte(r: 0.97, v: 0.85, b: 0.45)
        case .vert: t = Teinte(r: 0.58, v: 0.80, b: 0.62)
        case .bleu: t = Teinte(r: 0.55, v: 0.76, b: 0.92)
        case .violet: t = Teinte(r: 0.76, v: 0.65, b: 0.88)
        case .rose: t = Teinte(r: 0.95, v: 0.66, b: 0.80)
        case .rouge: t = Teinte(r: 0.96, v: 0.60, b: 0.56)
        }
        return NSImage(size: NSSize(width: 14, height: 14), flipped: false) { cadre in
            let rond = NSBezierPath(ovalIn: cadre.insetBy(dx: 1, dy: 1))
            t.couleur().setFill()
            rond.fill()
            NSColor.separatorColor.setStroke()
            rond.stroke()
            return true
        }
    }

    @objc private func ouvrirEmojis() {
        fenetre.makeFirstResponder(icone)
        NSApp.orderFrontCharacterPalette(nil)
    }

    /// Un seul emoji : le dernier saisi remplace le précédent.
    func controlTextDidChange(_ notification: Notification) {
        guard let champ = notification.object as? NSTextField, champ === icone else { return }
        let e = Copie.emoji(icone.stringValue) ?? ""
        if icone.stringValue != e { icone.stringValue = e }
        changerCopie()
    }

    private var pourArrets: Bool { genreCopie.selectedSegment == 1 }

    @objc private func changerGenreCopie() {
        actualiserCopie()
        ajusterFenetre()
    }

    @objc private func changerCopie() {
        var c = Copie()
        c.encadre = Copie.Encadre(icone: icone.stringValue, couleur: Copie.Couleur.allCases[max(0, couleurEncadre.indexOfSelectedItem)])
        c.format = Copie.Format.allCases[max(0, choixFormat.indexOfSelectedItem)]
        c.place = Copie.Place.allCases[max(0, choixPlace.indexOfSelectedItem)]
        c.niveau = Copie.Niveau.allCases[max(0, choixNiveau.indexOfSelectedItem)]
        c.guillemets = caseGuillemets.state == .on
        c.italique = caseItalique.state == .on
        c.gras = caseGras.state == .on
        c.lien = caseLien.state == .on
        c.publication = casePublication.state == .on
        let avant = Copie.reglages(arret: pourArrets)
        c.personnalise = casePerso.state == .on
        // En changeant d'onglet, le tableau montre encore l'autre genre : il n'est relu que s'il correspond à celui-ci.
        c.remplacements = remplacements.genre == pourArrets ? remplacements.valeurs : avant.remplacements
        c.enregistrer(arret: pourArrets)
        actualiserCopie()
        ajusterFenetre()
    }

    private func actualiserCopie() {
        let arret = pourArrets, c = Copie.reglages(arret: arret), visible = onglet == .copiage
        choixNiveau.removeAllItems()
        for n in Copie.Niveau.allCases { choixNiveau.addItem(withTitle: n.nom(arret: arret)) }
        choixFormat.selectItem(at: Copie.Format.allCases.firstIndex(of: c.format) ?? 0)
        choixPlace.selectItem(at: Copie.Place.allCases.firstIndex(of: c.place) ?? 0)
        choixNiveau.selectItem(at: Copie.Niveau.allCases.firstIndex(of: c.niveau) ?? 0)
        casePerso.state = c.personnalise ? .on : .off
        remplacements.charger(c.remplacements, parmi: Copie.elements(arret: arret, codes: codes + Traite.codes), genre: arret) { [codes] in Copie.usage($0, c.niveau, codes: codes + Traite.codes) }
        for v in lignesRemplacements { v.isHidden = !visible || !c.personnalise }
        couleurEncadre.selectItem(at: Copie.Couleur.allCases.firstIndex(of: c.encadre.couleur) ?? 0)
        if icone.stringValue != c.encadre.icone { icone.stringValue = c.encadre.icone }
        for (b, v) in [(caseGuillemets, c.guillemets), (caseItalique, c.italique), (caseGras, c.gras), (caseLien, c.lien), (casePublication, c.publication)] { b.state = v ? .on : .off }
        caseLien.title = arret ? "Faire de la référence un lien vers Judilibre" : "Faire de la référence un lien vers Légifrance"
        casePublication.isHidden = !visible || !arret
        ligneEncadre?.isHidden = !visible || c.format != .encadre
        switch c.format {
        case .simple: noteFormat.stringValue = ""
        case .citation: noteFormat.stringValue = "Notion en fera un bloc citation au collage. Ailleurs, les signes de mise en forme resteront visibles."
        case .encadre: noteFormat.stringValue = "Laisse l'emoji vide pour un encadré sans icône. Hors de Notion, c'est une citation qui sera collée."
        }
        noteFormat.isHidden = !visible || c.format == .simple

        // L'aperçu montre l'élément remplacé en dernier, pour qu'on voie l'effet de ce qu'on vient de taper.
        let exemple = Copie.exemple(c.personnalise ? c.remplacements.last { !$0.texte.isEmpty }?.element : nil, arret: arret, codes: codes + Traite.codes)
        // Même texte que la copie, avec sa mise en forme mais sans les signes destinés à Notion.
        let t = NSMutableAttributedString(string: "")
        if c.format == .encadre, !c.encadre.icone.isEmpty { t.append(NSAttributedString(string: c.encadre.icone + "  ")) }
        for m in c.morceaux(exemple) {
            var police = m.gras ? NSFont.boldSystemFont(ofSize: 12) : NSFont.systemFont(ofSize: 12)
            if m.italique { police = NSFontManager.shared.convert(police, toHaveTrait: .italicFontMask) }
            t.append(NSAttributedString(string: m.texte, attributes: [.font: police, .foregroundColor: NSColor.labelColor, .underlineStyle: m.lien == nil ? 0 : NSUnderlineStyle.single.rawValue]))
        }
        apercuCopie.isSelectable = false
        apercuCopie.attributedStringValue = t
    }

    /// Donne à la fenêtre la hauteur de l'onglet affiché, sans bouger sa barre de titre.
    private func ajusterFenetre() {
        guard let vue = fenetre.contentView else { return }
        vue.layoutSubtreeIfNeeded()
        let haut = fenetre.frame.maxY
        // 28 points pour la pile (8 en haut, 20 en bas), 32 au-dessus des onglets et en dessous.
        let voulue = (contenuPage?.fittingSize.height ?? 0) + 28 + onglets.fittingSize.height + 32
        let ecran = (fenetre.screen ?? NSScreen.main)?.visibleFrame ?? NSRect(x: 0, y: 0, width: 800, height: 800)
        let barreTitre = fenetre.frame.height - vue.frame.height
        fenetre.setContentSize(NSSize(width: Self.largeur + 48, height: min(voulue, Self.hauteurMax, ecran.height - barreTitre - 20)))
        // Ce qui dépasserait en bas remonte dans l'écran.
        let y = haut - fenetre.frame.height
        fenetre.setFrameOrigin(NSPoint(x: fenetre.frame.minX, y: min(max(y, ecran.minY + 10), max(ecran.minY + 10, ecran.maxY - fenetre.frame.height))))
    }

    /// Montre une ligne tout juste ajoutée, avec les boutons qui la suivent.
    private func montrerFin(_ v: NSView) {
        ajusterFenetre()
        fenetre.contentView?.layoutSubtreeIfNeeded()
        _ = v.scrollToVisible(NSRect(x: 0, y: 0, width: v.bounds.width, height: v.bounds.height))
    }

    private func actualiserMaj() {
        etatMaj.stringValue = miseAJour.message
        etatMaj.isHidden = miseAJour.message.isEmpty || onglet != .general
        boutonMaj.title = miseAJour.disponible.map { "Mettre à jour vers \($0.version)" } ?? "Rechercher une mise à jour"
        boutonMaj.isEnabled = !miseAJour.occupe
        if fenetre.isVisible { ajusterFenetre() }
    }

    @objc private func agirSurMaj() {
        if miseAJour.disponible != nil { miseAJour.proposer() } else { miseAJour.verifier(discret: false) }
    }

    @objc private func changerVerification() { MiseAJour.automatique = verifAuto.state == .on }

    private func actualiserBase() {
        // Un message d'échec reste affiché au-dessus du bilan jusqu'à la prochaine action.
        for (p, c) in casesSources {
            c.state = p.choisie ? .on : .off
            c.isEnabled = !gardien.enCours
        }
        etatBase.stringValue = (gardien.enCours ? [gardien.message] : [gardien.message, gardien.aFaire, gardien.bilan]).filter { !$0.isEmpty }.joined(separator: "\n")
        barre.isHidden = !gardien.enCours || gardien.progression == nil || onglet != .textes
        barre.doubleValue = gardien.progression ?? 0
        let manques = gardien.enCours ? [] : gardien.aCompleter
        aCompleter.setViews(lignesInfo(manques, avant: "À retélécharger une fois (1,2 Go) pour ", taille: 11, couleur: .secondaryLabelColor), in: .top)
        aCompleter.isHidden = manques.isEmpty || onglet != .textes
        boutonBase.title = gardien.enCours ? "Interrompre" : "Télécharger et mettre à jour"
        if fenetre.isVisible, onglet == .textes { ajusterFenetre() }
    }

    @objc private func agirSurBase() {
        if gardien.enCours { gardien.annuler() } else { gardien.lancer(complete: true) }
    }

    @objc private func changerSources(_ b: NSButton) {
        for (p, c) in casesSources where c === b {
            p.choisie = c.state == .on
            // Les textes d'une cour ne servent à rien sans sa liste.
            switch (p, p.choisie) {
            case (.cjueTextes, true): PartieLocale.cjue.choisie = true
            case (.edhTextes, true): PartieLocale.edh.choisie = true
            case (.cjue, false): PartieLocale.cjueTextes.choisie = false
            case (.edh, false): PartieLocale.edhTextes.choisie = false
            default: break
            }
        }
        actualiserBase()
    }

    @objc private func changerEconomie() { Rythme.econome = caseEconomie.state == .on }

    @objc private func changerReactivite() {
        Reactivite.actif = caseReactivite.state == .on
        quandReactiviteChange?()
    }

    @objc private func basculerPerso() {
        StyleLoupe.personnalise = personnaliser.state == .on
        // Fige le point de départ, pour que changer ensuite la liste ne modifie pas les réglages personnels.
        if StyleLoupe.personnalise { StyleLoupe.perso = StyleLoupe.perso } else { NSColorPanel.shared.orderOut(nil) }
        actualiserPerso()
        changerOnglet()
        quandStyleChange?()
    }

    @objc private func changerPerso() {
        func teinte(_ c: NSColorWell) -> Teinte? { c.color.usingColorSpace(.sRGB).map { Teinte(r: $0.redComponent, v: $0.greenComponent, b: $0.blueComponent) } }
        var s = StyleLoupe.perso
        s.trait = teinte(couleurLoupe) ?? s.trait
        s.pastille = teinte(couleurPastille) ?? s.pastille
        s.opaciteTrait = CGFloat(opaciteLoupe.doubleValue)
        s.opacitePastille = CGFloat(opacitePastille.doubleValue)
        StyleLoupe.perso = s
        legendes()
        quandStyleChange?()
    }

    private func actualiserPerso() {
        let s = StyleLoupe.perso
        personnaliser.state = StyleLoupe.personnalise ? .on : .off
        choixStyle.isEnabled = !StyleLoupe.personnalise
        couleurLoupe.color = s.trait.couleur()
        if let p = s.pastille { couleurPastille.color = p.couleur() }
        opaciteLoupe.doubleValue = Double(s.opaciteTrait)
        opacitePastille.doubleValue = Double(s.opacitePastille)
        largeurEncart.doubleValue = LimitesEncart.largeur
        hauteurEncart.doubleValue = LimitesEncart.hauteur
        choixVerre.selectedSegment = Verre.depoli ? 0 : 1
        translucidite.doubleValue = Double(Verre.translucidite)
        legendes()
    }

    private func legendes() {
        func pourcent(_ x: Double) -> String { "\(Int((x * 100).rounded())) %" }
        valeurLoupe.stringValue = pourcent(opaciteLoupe.doubleValue)
        valeurPastille.stringValue = pourcent(opacitePastille.doubleValue)
        valeurTranslucidite.stringValue = pourcent(translucidite.doubleValue)
        valeurLargeur.stringValue = pourcent(LimitesEncart.largeur) + " de l'écran"
        valeurHauteur.stringValue = pourcent(LimitesEncart.hauteur) + " de l'écran"
        exempleLoupe.image = StyleLoupe.perso.apercu
    }

    @objc private func changerLimites() {
        // Par pas de 5 %, pour retrouver facilement une valeur.
        func arrondi(_ x: Double) -> Double { (x * 20).rounded() / 20 }
        let l = arrondi(largeurEncart.doubleValue), h = arrondi(hauteurEncart.doubleValue)
        (largeurEncart.doubleValue, hauteurEncart.doubleValue) = (l, h)
        guard l != LimitesEncart.largeur || h != LimitesEncart.hauteur else { return }
        (LimitesEncart.largeur, LimitesEncart.hauteur) = (l, h)
        legendes()
        quandLimitesChangent?()
    }

    @objc private func remettreLimites() {
        (largeurEncart.doubleValue, hauteurEncart.doubleValue) = (LimitesEncart.largeurHabituelle, LimitesEncart.hauteurHabituelle)
        changerLimites()
    }

    @objc private func changerTranslucidite() {
        Verre.translucidite = CGFloat(translucidite.doubleValue)
        legendes()
        quandTransluciditeChange?()
    }

    @objc private func changerVerre() {
        Verre.depoli = choixVerre.selectedSegment == 0
        translucidite.doubleValue = Double(Verre.translucidite)
        legendes()
        quandTransluciditeChange?()
    }

    @objc private func montrerExemple() { quandExemple?(fenetre.frame) }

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
            etatMaj.stringValue = "Ouverture au démarrage impossible : \(error.localizedDescription)"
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

    @objc private func relancerApplication() { redemarrer() }
    @objc private func ouvrirKofi() { NSWorkspace.shared.open(URL(string: "https://ko-fi.com/osaaa")!) }
    @objc private func ouvrirPiste() { NSWorkspace.shared.open(URL(string: "https://piste.gouv.fr/registration")!) }
    @objc private func ouvrirAutorisations() { Self.ouvrirAutorisationEcran() }
    static func ouvrirAutorisationEcran() {
        NSWorkspace.shared.open(URL(string: "x-apple.systempreferences:com.apple.preference.security?Privacy_ScreenCapture")!)
    }
}

/// Page qui défile, lue de haut en bas.
private final class PageReglages: NSView {
    override var isFlipped: Bool { true }
}
