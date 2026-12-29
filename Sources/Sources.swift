import Foundation
import Security

struct Contenu: Codable {
    var titre: String
    var details: [String] = []
    var corps: String
    var lien: URL?
    var nomLien = "Ouvrir sur Légifrance"
    /// Vrai si le texte a été trouvé ; les messages d'échec ne sont pas gardés sur le disque.
    var trouve = false
    /// Vrai si PISTE a échoué et que le texte vient d'une copie libre à la place.
    var repli = false
    /// Matière du bouton Copier, mise en forme selon les réglages. Vide tant que le texte n'est pas trouvé.
    var citation: Citation?
    /// Vrai si l'arrêt est une déduction : à relire avant de le copier.
    var aVerifier: Bool?
    /// Jour auquel la source garantit le texte d'un article.
    var applicableAu: Date?
    /// « Version en vigueur depuis le … », affiché sur sa propre ligne avec les flèches.
    var periode: String?
    var versions: [VersionArticle]?
    var indice: Int?
    /// Vrai quand on consulte une version qui n'est pas celle d'aujourd'hui.
    var horsVigueur: Bool?
    /// Autres arrêts possibles quand la mention n'a pas de numéro.
    var candidats: [Candidat]?
    /// Vrai si ces autres arrêts portent le même numéro, et non la même date.
    var memeAffaire: Bool?
    /// Les articles d'une plage, montrés à la suite.
    var groupe: [ArticleGroupe]?
    /// « Voir la suite (24 articles) », quand la plage n'est pas montrée en entier.
    var suite: String?
    /// Vrai si la source locale n'a pas suffi : l'encart propose de chercher sur internet, ce qui n'arrive jamais sans un clic.
    var internet: Bool?
    /// Articles qui portaient, ou portent maintenant, ce texte sous un autre numéro.
    var correspondances: [Correspondance]?
    /// Textes liés que la base de ce Mac n'a pas, montrés au survol d'une icône.
    var manquantes: [String]?

    /// « (applicable au 21/09/2025) », et vrai si ce texte date de plus de 15 jours.
    func fraicheur(maintenant: Date = Date()) -> (texte: String, perimee: Bool)? {
        if horsVigueur == true { return ("(ce n'est pas la version en vigueur)", true) }
        guard let d = applicableAu else { return nil }
        let f = DateFormatter()
        f.calendar = Calendar(identifier: .gregorian)
        f.locale = Locale(identifier: "en_US_POSIX")
        f.timeZone = TimeZone(identifier: "Europe/Paris")
        f.dateFormat = "dd/MM/yyyy"
        return ("(applicable au \(f.string(from: d)))", maintenant.timeIntervalSince(d) > 15 * 86_400)
    }
}

struct Erreur: LocalizedError {
    var errorDescription: String?
    /// Réponse HTTP du serveur, s'il a répondu par une erreur.
    var statut: Int?
    init(_ message: String, statut: Int? = nil) { (errorDescription, self.statut) = (message, statut) }
}

/// La source locale est installée et n'a pas le texte : internet attend un clic.
struct SansInternet: Error {}

struct Rangs<T: Decodable>: Decodable {
    struct Rang: Decodable { var row: T }
    var rows: [Rang]
}

/// Liste de textes, quelle que soit la forme choisie par la source.
struct Souple: Decodable {
    var valeurs: [String]
    init(_ v: [String]) { valeurs = v }
    init(from d: Decoder) throws {
        let c = try d.singleValueContainer()
        valeurs = (try? c.decode([String].self)) ?? (try? c.decode(String.self)).map { [$0] } ?? []
    }
}

/// Identifiants PISTE, gardés dans le trousseau du Mac.
enum Trousseau {
    private static func base(_ nom: String) -> [String: Any] {
        [kSecClass as String: kSecClassGenericPassword,
         kSecAttrService as String: "fr.oculuris.piste",
         kSecAttrAccount as String: nom]
    }
    static func lire(_ nom: String) -> String {
        var q = base(nom)
        q[kSecReturnData as String] = true
        var r: CFTypeRef?
        guard SecItemCopyMatching(q as CFDictionary, &r) == errSecSuccess, let d = r as? Data else { return "" }
        return String(decoding: d, as: UTF8.self)
    }
    static func ecrire(_ nom: String, _ valeur: String) {
        SecItemDelete(base(nom) as CFDictionary)
        guard !valeur.isEmpty else { return }
        var q = base(nom)
        q[kSecValueData as String] = Data(valeur.utf8)
        SecItemAdd(q as CFDictionary, nil)
    }
}

/// Va chercher le texte des articles et des arrêts.
actor Bibliotheque {
    /// Jeux de données ouverts, un par code, tirés de la base LEGI (louisbrulenaudet sur Hugging Face).
    private static let jeux: [String: String] = [
        "civ": "code-civil", "cpc": "code-procedure-civile", "cpp": "code-procedure-penale",
        "cpce": "code-procedures-civiles-execution", "ccp": "code-commande-publique", "com": "code-commerce",
        "cp": "code-penal", "trav": "code-travail", "cpi": "code-propriete-intellectuelle",
        "conso": "code-consommation", "assur": "code-assurances", "mut": "code-mutualite",
        "css": "code-securite-sociale", "cmf": "code-monetaire-financier", "cgi": "code-impots",
        "lpf": "livre-procedures-fiscales", "cibs": "code-impositions-biens-services",
        "defense": "code-defense", "douanes": "code-douanes", "expro": "code-expropriation-utilite-publique", "forest": "code-forestier-nouveau",
        "cjf": "code-juridictions-financieres", "cjm": "code-justice-militaire-nouveau", "minier": "code-minier-nouveau", "penit": "code-penitentiaire",
        "cpcmr": "code-pensions-civiles-militaires-retraite", "cpmivg": "code-pensions-militaires-invalidite-victimes-guerre",
        "postes": "code-postes-communications-electroniques", "rech": "code-recherche", "servnat": "code-service-national", "tour": "code-tourisme",
        "voirie": "code-voirie-routiere", "artis": "code-artisanat", "avia": "code-aviation-civile", "cine": "code-cinema-image-animee",
        "legion": "code-legion-honneur-medaille-militaire-ordre-national-merite", "ports": "code-ports-maritimes", "dometat": "code-domaine-etat",
        "domfluv": "code-domaine-public-fluvial-navigation-interieure", "marins": "code-pensions-retraite-marins-francais-commerce-peche-plaisance",
        "instmon": "code-instruments-monetaires-medailles", "archi": "code-deontologie-architectes", "cfas": "code-famille-aide-sociale",
        "cdpmm": "code-disciplinaire-penal-marine-marchande", "commnc": "code-communes-nouvelle-caledonie", "communes": "code-communes", "travmar": "code-travail-maritime",
        "csp": "code-sante-publique", "cch": "code-construction-habitation", "urb": "code-urbanisme",
        "env": "code-environnement", "route": "code-route", "cja": "code-justice-administrative",
        "coj": "code-organisation-judiciaire", "crpa": "code-relations-public-administration",
        "cgct": "code-collectivites-territoriales", "cgppp": "code-propriete-personnes-publiques",
        "cgfp": "code-fonction-publique", "casf": "code-action-sociale-familles",
        "ceseda": "code-entree-sejour-etrangers-droit-asile", "csi": "code-securite-interieure",
        "cjpm": "code-justice-penale-mineurs", "rur": "code-rural-peche-maritime", "educ": "code-education",
        "patr": "code-patrimoine", "transp": "code-transports", "energ": "code-energie",
        "sport": "code-sport", "elec": "code-electoral",
    ]

    private var actesLus: [String: ActeUE] = [:]
    private var cache: [String: Fiche] = [:]
    private let reserve = Reserve.habituelle
    let base = BaseLegi.habituelle
    private var datesJeux: [String: Date] = [:]
    private var jeton: (valeur: String, expire: Date)?

    func oublier() {
        cache = [:]
        jeton = nil
    }

    /// Fin de l'attente des copies ouvertes, pour toute une recherche : leur serveur est parfois endormi, et mieux vaut inviter à réessayer que faire attendre (30 secondes, choix de l'utilisateur).
    @TaskLocal private static var limite: Date?
    private static let attenteMaximale: TimeInterval = 30
    /// Vrai le temps d'une recherche demandée par un clic sur « Chercher sur internet ».
    @TaskLocal static var internetPermis = false

    /// Rien ne part sur internet sans `internet`, que la source soit installée ou non.
    func chercher(_ r: Reference, internet: Bool = false) async throws -> Contenu {
        try await Self.$limite.withValue(Self.limite ?? Date().addingTimeInterval(Self.attenteMaximale)) {
            try await Self.$internetPermis.withValue(internet || Self.internetPermis) {
                do { return try await trouver(r) } catch is SansInternet { return Self.absent(r) }
            }
        }
    }

    private func exigerInternet() throws {
        if !Self.internetPermis { throw SansInternet() }
    }

    private static var arretsInstalles: Bool { BaseDecisions.cassation.installee || BaseDecisions.inedits.installee }

    /// La source qui devrait contenir ce texte est-elle sur ce Mac ?
    private static func sourceInstallee(_ r: Reference) -> Bool {
        if r.code?.hasPrefix("ue:") == true { return BaseActes.habituelle.installee }
        if let t = traiteATelecharger(r) { return BaseTraites.pour(t.id).contient(t.id) }
        if let b = BaseEurope.pour(r.juridiction) { return b.installee }
        return r.estArticle ? BaseLegi.habituelle.parties.contains(.codes) : arretsInstalles
    }

    /// Le traité dont le texte viendrait d'un site officiel : ni ceux livrés avec Oculuris, ni la Constitution quand la base des lois la contient.
    private static func traiteATelecharger(_ r: Reference) -> Traite? {
        guard let t = r.nature == "constitution" ? (BaseLegi.habituelle.contientLois ? nil : Traite.const58) : r.nature == "traite" ? Traite.trouver(r.code) : nil else { return nil }
        return Traite.integres[t.id] == nil ? t : nil
    }

    private static func absent(_ r: Reference) -> Contenu {
        // Code ajouté à Oculuris après l'installation de la base : le numéro n'y est pour rien.
        let tropRecent = r.code.map(BaseLegi.habituelle.codesAbsents.contains) ?? false
        let corps = tropRecent ? "Ta base a été installée avant l'ajout de ce code à Oculuris. Pour l'avoir sur ce Mac, retélécharge les codes dans les réglages, onglet Textes et sources."
            : sourceInstallee(r) ? "Absent de tes sources locales. Le numéro ou la date ont peut-être été mal lus."
            : "Absent de tes sources locales : cette source n'est pas encore sur ce Mac. Tu peux l'ajouter dans les réglages, onglet Textes et sources."
        return Contenu(titre: r.titre, corps: corps,
                lien: siteOfficiel(r).lien, nomLien: siteOfficiel(r).nom, internet: true)
    }

    private func trouver(_ r: Reference) async throws -> Contenu {
        if r.estArticle, r.code == nil { return Contenu(titre: r.titre, corps: "Le texte d'où vient cet article n'est pas précisé.") }
        if r.estGroupe { return try await groupe(r) }
        if let v = r.version, let a = base.article(id: v) { return contenuBase(a, r) }
        if let a = ArretAncien.trouver(r) { return a.contenu }
        if r.nature == "traite" { return await articleDeTraite(r) }
        if r.nature != nil { return await articleDeLoi(r) }
        if let b = BaseEurope.pour(r.juridiction) { return try await arretEuropeen(r, b) }
        if r.juridiction != nil { return decision(r) }
        if !r.estArticle, let p = r.pourvoi, let c = arretLocal(r, p) { return c }
        if !r.estArticle, r.pourvoi == nil, r.date.flatMap(dateISO) != nil { return try await arretSansNumero(r) }
        // La base officielle locale passe avant tout : complète, à jour et immédiate.
        if r.estArticle, base.installee, let code = r.code, let numero = r.numero,
           let a = base.article(code: code, numero: numero, jour: r.ancien == true && code == "civ" ? "2016-09-30" : aujourdhui()) {
            return contenuBase(a, r)
        }
        if let c = sansLettre(r) { return c }
        let jours = Reserve.jours
        // Une application ouverte longtemps ne doit pas garder un vieux texte en mémoire.
        if let f = cache[r.cle], Reserve.valable(f, max(jours, 1), Date()) { return f.contenu }
        let gardee = jours > 0 ? reserve.lire(r, jours: jours) : nil
        // Avec PISTE, une copie libre gardée plus tôt cède la place au texte à jour.
        if let f = gardee, f.officielle || !pisteConfigure, f.contenu.citation != nil,
           !r.estArticle || r.ancien == true || f.contenu.applicableAu != nil {
            cache[r.cle] = f
            return f.contenu
        }
        do {
            let c = r.estArticle ? try await article(r) : try await arret(r)
            let f = Fiche(cle: r.cle, recupereeLe: Date(), officielle: pisteConfigure && !c.repli, contenu: c)
            // Après un échec de PISTE, on le réessaiera au prochain clic.
            if !c.repli { cache[r.cle] = f }
            if Reserve.jours > 0 && c.trouve && !c.repli { try? reserve.garder(f, r) }
            return c
        } catch {
            guard var c = gardee?.contenu else { throw error }
            if error is SansInternet {
                c.internet = true
                c.details.append("Copie gardée sur ce Mac")
            } else { c.details.append("Copie gardée sur ce Mac : la recherche en ligne a échoué") }
            return c
        }
    }

    /// « 1235-3 du code du travail », écrit sans sa lettre : l'article L. d'abord, puis R. et D. L'encart le précise.
    private func sansLettre(_ r: Reference) -> Contenu? {
        guard r.estArticle, r.ancien != true, base.installee, let code = r.code, let numero = r.numero, numero.first?.isNumber == true, numero.contains("-") else { return nil }
        let jour = aujourdhui()
        let trouves = ["L", "R", "D"].compactMap { l in base.article(code: code, numero: l + numero, jour: jour).map { (l, $0) } }
        let actuels = trouves.filter { $0.1.fin > jour }
        guard let (lettre, a) = actuels.first ?? trouves.first else { return nil }
        var r = r
        r.numero = lettre + numero
        var c = contenuBase(a, r)
        let autres = (actuels.isEmpty ? trouves : actuels).dropFirst().map { "\($0.0). \(numero)" }
        c.details.insert("Numéro écrit sans lettre : article \(lettre). supposé" + (autres.isEmpty ? "" : " (il existe aussi un article \(autres.joined(separator: " et un article ")))"), at: 0)
        return c
    }

    /// Une autre version de l'article affiché.
    func version(_ v: VersionArticle, parmi versions: [VersionArticle], _ r: Reference) async throws -> Contenu {
        if let a = base.article(id: v.id) { return contenuBase(a, r) }
        guard pisteConfigure else { throw Erreur("cette version n'est pas disponible") }
        var c = contenu(try await articlePiste(v.id), r)
        dater(&c, v, versions, r)
        return c
    }

    private func contenuBase(_ a: ArticleLegi, _ r: Reference) -> Contenu {
        // Dans le XML, un retour à la ligne n'est qu'une espace : seules les balises séparent les paragraphes.
        let corps = Tableaux.texte(a.texte.replacingOccurrences(of: "\n", with: " "))
        let loi = a.code.contains("TEXT") ? base.texte(id: a.code) : nil
        var r = r
        // « loi du 10 juillet 1965 » devient « loi n° 65-557 du 10 juillet 1965 ».
        if let loi { r.nomCode = loi.nom }
        let sansDates = a.debut >= a.fin
        var c = Contenu(titre: r.titre, corps: corps.isEmpty ? "Cette version ne contient pas de texte." : corps,
                        lien: URL(string: "https://www.legifrance.gouv.fr/" + (loi == nil ? "codes/article_lc/\(a.id)" : sansDates ? "loda/id/\(a.code)" : "loda/article_lc/\(a.id)")), trouve: !corps.isEmpty)
        c.applicableAu = base.date
        if let loi, loi.titre.count > loi.nom.count + 5 { c.details.append(loi.titre.count > 220 ? String(loi.titre.prefix(220)) + "…" : loi.titre) }
        if sansDates {
            c.details.append("Cet article ne fait que modifier d'autres textes")
            if c.trouve { c.citation = Citation(texte: corps, lien: c.lien?.absoluteString, numero: r.numeroLisible, code: r.code, nomCode: r.nomCode) }
            return c
        }
        dater(&c, VersionArticle(id: a.id, debut: a.debut, fin: a.fin), base.versions(groupe: a.groupe), r)
        if a.etat.hasPrefix("ABROGE"), a.fin <= aujourdhui(), let d = dateLisible(a.fin) { c.details.append("Article abrogé depuis le \(d)") }
        let (liens, absents) = base.correspondances(a)
        if !liens.isEmpty { c.correspondances = liens }
        if !absents.isEmpty { c.manquantes = absents }
        return c
    }

    /// Numéros des articles d'une plage, `combien` au plus pour « et suivants ». Rien si le texte n'est pas sur ce Mac.
    func numeros(_ r: Reference, _ combien: Int) async -> [String]? {
        guard let de = r.numero else { return nil }
        if r.nature == nil {
            guard let code = r.code, base.installee, base.parties.contains(.codes) else { return nil }
            let l = base.numeros(code: code, de: de, a: r.jusqua, jour: r.ancien == true && code == "civ" ? "2016-09-30" : aujourdhui(), limite: combien)
            return l.isEmpty ? nil : l
        }
        if ["loi", "ordonnance", "decret"].contains(r.nature) || (r.nature == "constitution" && base.contientLois) {
            // Le premier article dit de quel texte il s'agit quand plusieurs portent la même date.
            let jour = r.date.flatMap(dateISO)
            let textes = r.numTexte.map { base.textes(nature: r.nature!, numero: $0) } ?? jour.map { base.textes(nature: r.nature!, date: $0) } ?? []
            guard textes.count == 1 else { return nil }
            let l = base.numeros(code: textes[0].id, de: de, a: r.jusqua, jour: aujourdhui(), limite: combien)
            return l.isEmpty ? nil : l
        }
        // Traités et actes : la liste complète est petite, autant la lire en entier. Le premier article la télécharge s'il le faut.
        _ = try? await chercher(r.seul(de))
        var tous: [String]
        if let c = r.code, c.hasPrefix("ue:") {
            let celex = String(c.dropFirst(3))
            tous = (BaseActes.habituelle.acte(celex) ?? actesLus[celex])?.articles.map(\.num) ?? []
        } else {
            guard let t = r.nature == "constitution" ? .const58 : Traite.trouver(r.code) else { return nil }
            tous = Traite.integres[t.id].map { $0.indices.map { String($0 + 1) } } ?? BaseTraites.pour(t.id).numeros(t.id)
        }
        guard let debut = CleArticle(de) else { return nil }
        let fin = r.jusqua.flatMap { CleArticle($0) }
        tous = tous.compactMap { n in CleArticle(n).map { ($0, n) } }.filter { $0.0 >= debut && (fin == nil || $0.0 <= fin!) }.sorted { $0.0 < $1.0 }.map(\.1)
        return tous.isEmpty ? nil : fin == nil ? Array(tous.prefix(combien)) : tous
    }

    // MARK: Traités

    private func articleDActe(_ r: Reference, _ celex: String) async -> Contenu {
        let base = BaseActes.habituelle, lu = r.numero ?? "", page = URL(string: "https://eur-lex.europa.eu/legal-content/FR/TXT/?uri=CELEX:\(celex)")
        var acte = base.acte(celex) ?? actesLus[celex]
        if acte == nil {
            if !Self.internetPermis {
                var c = Self.absent(r)
                (c.lien, c.nomLien) = (page, "Ouvrir sur EUR-Lex")
                return c
            }
            do {
                acte = try await Task.detached {
                    guard let f = try OfficeUE.trouver([celex], aujourdhui: aujourdhui())[celex] else { throw Erreur("ce numéro n'existe pas, ou l'acte n'a pas de texte français en ligne") }
                    let a = try OfficeUE.telecharger(celex, f)
                    // Gardé pour de bon si la source est installée, sinon jusqu'à la fermeture d'Oculuris.
                    if base.installee { try? base.garder(a) }
                    return a
                }.value
            } catch { return Contenu(titre: r.titre, corps: "Le texte n'a pas pu être téléchargé : \(error.localizedDescription).", lien: page, nomLien: "Ouvrir sur EUR-Lex") }
        }
        guard let acte else { return Contenu(titre: r.titre, corps: "Texte introuvable.", lien: page, nomLien: "Ouvrir sur EUR-Lex") }
        actesLus[celex] = acte
        let lien = URL(string: "https://eur-lex.europa.eu/legal-content/FR/TXT/?uri=CELEX:\(acte.version)")
        // « art. 6-1 » s'écrit parfois pour « art. 6, § 1 ».
        let morceaux = lu.split(separator: "-").map(String.init), numero = acte.article(lu) != nil ? lu : morceaux.first ?? lu
        guard let a = acte.article(numero) else {
            return Contenu(titre: r.titre, corps: "Cet acte n'a pas d'article \(lu)" + (acte.articles.last.map { " : le dernier est l'article \($0.num)." } ?? "."), lien: lien, nomLien: "Ouvrir sur EUR-Lex")
        }
        var x = r
        x.numero = numero
        var c = Contenu(titre: x.titre, corps: a.texte, lien: lien, nomLien: "Ouvrir sur EUR-Lex", trouve: true)
        if !a.titre.isEmpty { c.details.append(a.titre) }
        if numero != lu, morceaux.count > 1 { c.details.append("Mention du paragraphe \(morceaux[1])") }
        if let ab = acte.abrogation {
            c.details.append("Acte abrogé" + (acte.abrogeLe.flatMap(dateLisible).map { " le \($0)" } ?? "") + (ab.par.isEmpty ? "" : ". Remplacé par : \(ab.par)"))
        }
        if !acte.titre.isEmpty { c.details.append(acte.titre) }
        c.details.append(acte.consolideAu.flatMap(dateLisible).map { (acte.abrogation == nil ? "Version consolidée au " : "Dernière version avant l'abrogation, consolidée au ") + $0 } ?? "Texte d'origine : aucune version consolidée en ligne")
        c.citation = Citation(texte: a.texte, lien: lien?.absoluteString, numero: numero, code: r.code, nomCode: r.nomCode)
        return c
    }

    private func articleDeTraite(_ r: Reference, _ impose: Traite? = nil) async -> Contenu {
        if let c = r.code, c.hasPrefix("ue:") { return await articleDActe(r, String(c.dropFirst(3))) }
        guard let t = impose ?? Traite.trouver(r.code), let lu = r.numero else { return Contenu(titre: r.titre, corps: "Référence incomplète.") }
        // « art. 6-1 CEDH » est une façon d'écrire « art. 6, § 1 ».
        let morceaux = lu.split(separator: "-").map(String.init), numero = t.id == "const58" ? lu : morceaux.first ?? lu
        let (lien, nomLien) = t.page(numero)
        var a: ArticleTraite?, date: Date?
        if let l = Traite.integres[t.id] {
            a = Int(numero).flatMap { l.indices.contains($0 - 1) ? ArticleTraite(num: numero, texte: l[$0 - 1]) : nil }
        } else {
            let base = BaseTraites.pour(t.id)
            if !base.contient(t.id) {
                guard Self.internetPermis else {
                    var c = Self.absent(r)
                    (c.lien, c.nomLien) = (lien, nomLien)
                    return c
                }
                // Trois mégaoctets : autant prendre tout le texte, il reste ensuite sur ce Mac.
                do { try await Task.detached { try base.actualiser(complete: true, voulues: [base.partie]) { _ in } }.value } catch where !base.contient(t.id) {
                    return Contenu(titre: r.titre, corps: "Le texte n'a pas pu être téléchargé : \(error.localizedDescription).", lien: lien, nomLien: nomLien)
                } catch {}
            }
            a = base.article(t.id, numero)
            date = base.date
        }
        guard let a else { return Contenu(titre: r.titre, corps: "Ce texte n'a pas d'article \(numero) : il s'arrête à l'article \(t.dernier).", lien: lien, nomLien: nomLien) }
        var x = r
        x.numero = numero
        var c = Contenu(titre: x.titre, corps: a.texte, lien: lien, nomLien: nomLien, trouve: true)
        if !a.titre.isEmpty { c.details.append(a.titre) }
        if !a.note.isEmpty { c.details.append("Ancien numéro : \(a.note)") }
        if numero != lu, morceaux.count > 1 { c.details.append("Mention du paragraphe \(morceaux[1])") }
        if ["tue", "tfue", "charte"].contains(t.id) { c.details.append("Version consolidée publiée au Journal officiel de l'UE le 7 juin 2016") }
        if t.id == "const58" { c.details.append("Texte en vigueur, publié par le Conseil constitutionnel") }
        if date != nil { c.applicableAu = date }
        c.citation = Citation(texte: a.texte, lien: lien?.absoluteString, numero: numero, code: r.code, nomCode: t.nom)
        return c
    }

    // MARK: Décisions des bases locales

    /// Les arrêts publiés d'abord, puis les inédits, s'ils sont installés.
    private func arretsLocaux(numero: String) -> [Decision] {
        [BaseDecisions.cassation, .inedits].flatMap { $0.decisions("CASS", numero: numero) }.map(decision)
    }

    private func decision(_ d: DecisionLocale) -> Decision {
        Decision(id: d.id, number: d.num.isEmpty ? nil : d.num, chamber: d.formation, decision_date: d.date, solution: d.solution.isEmpty ? nil : d.solution,
                 summary: d.resume.isEmpty ? nil : d.resume, text: d.texte, publication: d.mentionPublication.map { [$0] },
                 themes: d.themes.isEmpty ? nil : Souple(d.themes.components(separatedBy: "\n")))
    }

    private func arretLocal(_ r: Reference, _ pourvoi: String) -> Contenu? {
        let l = arretsLocaux(numero: pourvoi), jour = r.date.flatMap(dateISO)
        guard let d = l.first(where: { $0.decision_date == jour }) ?? l.first(where: { $0.summary != nil }) ?? l.first else { return nil }
        return contenu(d, r)
    }

    /// Décision du Conseil constitutionnel ou d'une juridiction administrative.
    private func decision(_ r: Reference) -> Contenu {
        let j = r.juridiction ?? "CE", nom = Reference.juridictions[j] ?? j
        let (base, partie) = BaseDecisions.pour(j)
        func echec(_ m: String) -> Contenu { Contenu(titre: r.titre, corps: m, lien: Self.rechercheLegifrance(r)) }
        guard base.parties.contains(partie) else {
            return echec("Pour lire cette décision dans Oculuris, ouvre les réglages, onglet Textes et sources, coche « \(partie == .constit ? "Conseil constitutionnel" : partie == .ce ? "CE et TC" : "CAA") », puis télécharge.")
        }
        let jour = r.date.flatMap(dateISO)
        var remarques: [String] = [], douteux = false
        var l = r.pourvoi.map { base.decisions(j, numero: $0) } ?? []
        if let jour, !l.isEmpty {
            let memes = l.filter { $0.date == jour }
            if memes.isEmpty {
                remarques.append("Attention : ce numéro correspond à une décision du \(dateLisible(l[0].date) ?? "?")")
                douteux = true
            } else { l = memes }
        }
        let parNumero = !l.isEmpty
        if l.isEmpty, let jour {
            l = base.decisions(j, date: jour)
            if let n = r.pourvoi, !l.isEmpty {
                remarques.append("Attention : aucune décision n° \(n) ; voici celles du même jour")
                douteux = true
            }
            func plie(_ s: String) -> String { s.folding(options: [.diacriticInsensitive, .caseInsensitive], locale: Locale(identifier: "fr_FR")).lowercased() }
            let bonnes = l.filter { d in
                let f = plie(d.formation)
                if let v = r.ville, !plie(d.nomJuridiction).contains(plie(v)) { return false }
                if r.formation == "Assemblée" { return f.contains("assemblee") }
                if r.formation == "Section" { return f.hasPrefix("section") }
                return true
            }
            if !bonnes.isEmpty { l = bonnes }
        }
        guard !l.isEmpty else {
            return echec("Décision absente de la base officielle." + (j == "CE" || j == "TC" ? " Elle ne contient pas toutes les décisions anciennes." : "") + " Vérifie la date et le numéro.")
        }
        func num(_ d: DecisionLocale) -> String { d.num.isEmpty ? d.id : d.num }
        // Une décision peut porter plusieurs numéros : on garde celui qui est cité.
        func numeroCite(_ d: DecisionLocale) -> String? {
            if d.num.isEmpty { return nil }
            return parNumero && j != "CC" && BaseDecisions.numeros(d.num).count > 1 ? r.pourvoi : d.num.replacingOccurrences(of: " ! ", with: ", ")
        }
        func candidats(_ l: [DecisionLocale]) -> [Candidat] {
            l.map { d in
                let s = (d.resume.isEmpty ? (j == "CC" ? d.titre : String(d.texte.prefix(400))) : d.resume).replacingOccurrences(of: "\n", with: " ")
                return Candidat(numero: num(d), publication: [d.formation, d.mentionPublication ?? ""].filter { !$0.isEmpty }.joined(separator: ", "),
                                themes: d.themes.isEmpty ? [] : [String(d.themes.replacingOccurrences(of: "\n", with: " ").prefix(180))], resume: s.count > 260 ? String(s.prefix(260)) + "…" : s)
            }
        }
        var choisie = l[0]
        if l.count > 1, !parNumero {
            let v = r.voisinage ?? ["", ""]
            let c = Contexte.classer(proche: v[0], large: v[1], l.map { ($0.themes + " " + $0.titre, $0.resume, $0.texte) })
            l = c.ordre.map { l[$0] }
            if let n = ChoixArrets.lire(r), let d = l.first(where: { num($0) == n }) {
                choisie = d
                remarques.insert("Décision que tu as choisie pour cette mention", at: 0)
            } else if c.net {
                choisie = l[0]
                remarques.append("Retrouvée d'après tes notes (\(c.mots.joined(separator: ", "))) : vérifie que c'est la bonne")
                douteux = true
            } else {
                var x = echec("")
                x.details = remarques + ["Pas de numéro : \(l.count) décisions possibles, les plus proches de tes notes en premier"]
                x.candidats = candidats(l)
                return x
            }
        } else if !parNumero { remarques.append("Retrouvée sans numéro : seule décision correspondante dans la base") }
        let d = choisie
        let ville = j == "CAA" ? r.ville ?? d.nomJuridiction.range(of: "(?<= de )\\S+$", options: .regularExpression).map { d.nomJuridiction[$0].capitalized } : nil
        var c = Contenu(titre: [ville.map { "Cour administrative d'appel de \($0)" } ?? nom, d.formation.isEmpty || j == "CC" ? nil : d.formation, dateLisible(d.date), numeroCite(d).map { "n° \($0)" }].compactMap { $0 }.joined(separator: ", "),
                        corps: "", lien: d.lien, trouve: true)
        c.details = (r.nom.map { ["Décision connue sous le nom de \($0)"] } ?? []) + remarques
        if j == "CC", !d.titre.isEmpty { c.details.append(d.titre) }
        if let m = d.mentionPublication { c.details.append(m) }
        if !d.solution.isEmpty { c.details.append("Solution : \(d.solution)") }
        c.corps = [d.resume.isEmpty ? (d.themes.isEmpty ? "" : "THÈMES\n" + d.themes) : "RÉSUMÉ\n" + d.resume, (d.resume + d.themes).isEmpty ? d.texte : "TEXTE INTÉGRAL\n" + d.texte]
            .filter { !$0.isEmpty }.joined(separator: "\n\n")
        if douteux { c.aVerifier = true }
        if l.count > 1, !parNumero { c.candidats = candidats(l.filter { $0.id != d.id }) }
        let f = d.formation.folding(options: [.diacriticInsensitive, .caseInsensitive], locale: nil).lowercased()
        c.citation = Citation(texte: d.resume.isEmpty && j == "CC" ? d.titre : d.resume, lien: d.lien?.absoluteString, formation: f.contains("assemblee") ? "Assemblée" : f.hasPrefix("section") ? "Section" : nil,
                              date: d.date, pourvoi: numeroCite(d), publication: d.mentionPublication, juridiction: j, ville: ville)
        return c
    }

    /// Textes lus sans que la liste soit installée : gardés jusqu'à la fermeture d'Oculuris.
    private var arretsLus: [String: String] = [:]

    /// Arrêt de la Cour de justice, du Tribunal de l'Union ou de la Cour européenne des droits de l'homme.
    /// La liste locale désigne l'arrêt ; son texte vient du site officiel, sur un clic, puis reste sur ce Mac.
    private func arretEuropeen(_ r: Reference, _ base: BaseEurope) async throws -> Contenu {
        let jour = r.date.flatMap(dateISO), numero = r.pourvoi, site = Self.siteOfficiel(r)
        func echec(_ m: String) -> Contenu { Contenu(titre: r.titre, corps: m, lien: site.lien, nomLien: site.nom) }
        guard numero != nil || jour != nil else { return echec("Référence incomplète.") }
        var remarques: [String] = [], douteux = false
        var l = numero.map { base.arrets(numero: $0) } ?? [], duJour: [ArretEurope] = []
        if l.isEmpty, let jour { duJour = base.arrets(date: jour) }
        if l.isEmpty, duJour.isEmpty {
            try exigerInternet()
            // Seuls le numéro et la date partent, vers le site officiel de la cour.
            (l, duJour) = try await Task.detached {
                let l = try numero.map { try SiteEurope.parNumero(base.juge, $0) } ?? []
                return (l, l.isEmpty ? try jour.map { try SiteEurope.liste(base.juge, $0, $0) } ?? [] : [])
            }.value
        }
        let parNumero = !l.isEmpty
        var autres: [ArretEurope] = []
        if parNumero {
            l.sort { $0.date > $1.date }
            let choix = ChoixArrets.lire(r).flatMap { n in l.first { $0.id == n } }
            if let a = choix ?? (jour == nil ? nil : l.first { $0.date == jour }) { l = [a] + l.filter { $0.id != a.id } } else if jour != nil {
                remarques.append("Attention : ce numéro correspond à un arrêt du \(dateLisible(l[0].date) ?? "?")")
                douteux = true
            }
            autres = Array(l.dropFirst())
        } else {
            guard !duJour.isEmpty else { return echec("Aucun arrêt ne correspond. Les ordonnances, les décisions d'irrecevabilité et les conclusions des avocats généraux n'y sont pas. Vérifie la date et le numéro.") }
            if let n = numero {
                remarques.append("Attention : aucun arrêt sous le numéro \(n) ; recherche d'après la date")
                douteux = true
            }
            l = duJour.filter { $0.juge == r.juridiction }
            if l.isEmpty { l = duJour }
            let nommes = r.parties.map { p in Self.memesParties(p, l) } ?? []
            if let n = ChoixArrets.lire(r), let a = l.first(where: { $0.id == n }) {
                autres = l.filter { $0.id != n }
                l = [a]
                remarques.insert("Arrêt que tu as choisi pour cette mention", at: 0)
            } else if nommes.count == 1 {
                autres = l.filter { $0.id != nommes[0].id }
                l = nommes
                remarques.append("Retrouvé d'après sa date et son nom")
            } else if l.count == 1, numero == nil { remarques.append("Retrouvé sans numéro : seul arrêt rendu ce jour-là") } else {
                let v = r.voisinage ?? ["", ""], c = Contexte.classer(proche: (r.parties ?? "") + " " + v[0], large: v[1], l.map { ($0.parties, $0.objet, "") })
                let rang = Set(nommes.map(\.id))
                l = c.ordre.map { l[$0] }
                l = l.filter { rang.contains($0.id) } + l.filter { !rang.contains($0.id) }
                if c.net, rang.isEmpty {
                    autres = Array(l.dropFirst())
                    remarques.append("Retrouvé d'après tes notes (\(c.mots.joined(separator: ", "))) : vérifie que c'est le bon")
                    douteux = true
                } else {
                    var x = echec("")
                    x.details = remarques + ["\(numero == nil ? "Pas de numéro : " : "")" + (l.count == 1 ? "un seul arrêt rendu ce jour-là" : "\(l.count) arrêts possibles, les plus proches de tes notes en premier")]
                    x.candidats = l.map(Self.candidat)
                    return x
                }
            }
        }
        let a = l[0]
        var c = Contenu(titre: [a.nomJuge, a.formation.isEmpty ? nil : a.formation, dateLisible(a.date), a.num.isEmpty ? nil : a.numeroCite].compactMap { $0 }.joined(separator: ", "), corps: "", lien: a.lien, nomLien: a.nomLien, trouve: true)
        c.details = (a.parties.isEmpty ? [] : [a.parties]) + remarques
        var texte = base.texte(a.id) ?? arretsLus[a.id]
        if texte == nil, a.francais, !Self.internetPermis {
            // Rien ne part sans un clic : la liste locale donne déjà l'affaire, son objet et sa référence.
            c.corps = (a.objet.isEmpty ? "" : "OBJET\n" + a.objet + "\n\n") + "Le texte de cet arrêt n'est pas encore sur ce Mac. « Chercher sur internet » le demande au site officiel, puis il est gardé ici."
            c.internet = true
        } else if texte == nil, a.francais {
            do {
                texte = try await Task.detached {
                    let t = try SiteEurope.texte(a)
                    if base.installee { try? base.garder([a.id: t], consulte: true) }
                    return t
                }.value
                arretsLus[a.id] = texte
            } catch {
                c.corps = (a.objet.isEmpty ? "" : "OBJET\n" + a.objet + "\n\n") + "Le texte n'a pas pu être téléchargé : le site officiel ne répond pas, ou n'a pas de texte français pour cet arrêt. Le globe, en haut de l'encart, ouvre sa page."
            }
        }
        let decide = texte.flatMap(SiteEurope.dispositif)
        if let texte {
            c.corps = [a.objet.isEmpty ? nil : "OBJET\n" + a.objet, decide.map { "DISPOSITIF\n" + $0 }, a.objet.isEmpty && decide == nil ? texte : "TEXTE INTÉGRAL\n" + texte].compactMap { $0 }.joined(separator: "\n\n")
            c.details.append(a.juge == "CEDH" ? "Source : HUDOC, © Conseil de l'Europe / Cour européenne des droits de l'homme" : "Source : Office des publications de l'Union européenne")
        } else if !a.francais { c.corps = "Cet arrêt n'a pas de texte français officiel. Le globe, en haut de l'encart, ouvre sa page, dans la langue où la Cour l'a publié." }
        if douteux { c.aVerifier = true }
        if !autres.isEmpty { (c.candidats, c.memeAffaire) = (autres.map(Self.candidat), parNumero) }
        c.citation = Citation(texte: decide ?? a.parties, lien: a.lien?.absoluteString, formation: a.formation.isEmpty ? nil : a.formation, date: a.date, pourvoi: a.num.isEmpty ? nil : a.num, juridiction: a.juge, parties: a.partiesCitees)
        return c
    }

    private static func candidat(_ a: ArretEurope) -> Candidat {
        Candidat(numero: a.id, publication: [a.numeroCite, dateLisible(a.date) ?? "", a.formation].filter { !$0.isEmpty }.joined(separator: ", "), themes: [],
                 resume: a.objet.isEmpty ? (a.francais ? "" : "Pas de texte français.") : a.objet.count > 260 ? String(a.objet.prefix(260)) + "…" : a.objet, titre: a.parties.isEmpty ? a.numeroCite : a.parties)
    }

    /// Les arrêts dont le nom partage le plus de mots avec celui qui a été lu.
    static func memesParties(_ lu: String, _ l: [ArretEurope]) -> [ArretEurope] {
        func mots(_ s: String) -> Set<String> {
            Set(s.folding(options: [.diacriticInsensitive, .caseInsensitive], locale: Locale(identifier: "fr_FR")).lowercased().split { !$0.isLetter }.map(String.init)
                .filter { $0.count > 2 && !["contre", "autres", "commission", "conseil", "parlement", "france", "les", "des", "and", "the", "gmbh", "sarl", "ltd"].contains($0) })
        }
        let m = mots(lu), notes = l.map { m.intersection(mots($0.parties)).count }
        guard let haut = notes.max(), haut > 0 else { return [] }
        return zip(l, notes).filter { $0.1 == haut }.map(\.0)
    }

    /// La page où chercher cette référence, et le nom du bouton qui l'ouvre.
    static func siteOfficiel(_ r: Reference) -> (lien: URL?, nom: String) {
        if r.juridiction == "CEDH" {
            let q = r.pourvoi.map { "{\"appno\":[\"\($0)\"]}" } ?? "{\"fulltext\":[\"\(r.parties ?? r.date ?? "")\"]}"
            return (URL(string: "https://hudoc.echr.coe.int/fre#" + (q.addingPercentEncoding(withAllowedCharacters: .alphanumerics) ?? "")), "Chercher sur HUDOC")
        }
        if r.estUnion {
            var u = URLComponents(string: "https://eur-lex.europa.eu/search.html")!
            u.queryItems = [.init(name: "scope", value: "EURLEX"), .init(name: "lang", value: "fr"), .init(name: "text", value: r.pourvoi ?? r.parties ?? r.date ?? "")]
            return (u.url, "Chercher sur EUR-Lex")
        }
        return r.estArticle || r.juridiction != nil ? (rechercheLegifrance(r), "Chercher sur Légifrance") : (rechercheJudilibre(r), "Chercher sur Judilibre")
    }

    /// Article d'une loi, d'une ordonnance, d'un décret ou de la Constitution : seule la base officielle locale les contient.
    private func articleDeLoi(_ r: Reference) async -> Contenu {
        func echec(_ message: String, _ lien: URL? = nil) -> Contenu { Contenu(titre: r.titre, corps: message, lien: lien ?? Self.rechercheLegifrance(r)) }
        guard let nature = r.nature, let numero = r.numero else { return echec("Référence incomplète.") }
        if nature == "constitution", !base.contientLois { return await articleDeTraite(r, .const58) }
        guard base.contientLois else {
            return echec(base.installee ? "Ta copie de la base officielle ne contient que les codes. Pour ajouter les lois, ouvre les réglages, onglet Textes et sources, coche « Lois », puis télécharge."
                : "Les lois, ordonnances et décrets demandent la base officielle. Elle se télécharge dans les réglages, onglet Textes et sources.")
        }
        let jour = r.date.flatMap(dateISO)
        var remarques: [String] = [], douteux = false
        var textes = r.numTexte.map { base.textes(nature: nature, numero: $0) } ?? []
        if let jour, !textes.isEmpty, !textes.contains(where: { $0.date == jour }) {
            // Numéro et date se contredisent, sans doute à cause d'un chiffre mal lu.
            remarques.append("Attention : la date indiquée n'est pas celle de ce texte. Vérifie que c'est le bon")
            douteux = true
        } else if let jour, textes.count > 1 { textes = textes.filter { $0.date == jour } }
        if textes.isEmpty, let jour {
            textes = base.textes(nature: nature, date: jour)
            if let n = r.numTexte, !textes.isEmpty {
                remarques.append("Attention : le n° \(n) est introuvable ; texte retrouvé par sa date")
                douteux = true
            }
        }
        guard !textes.isEmpty else {
            return echec("Ce texte n'est pas dans la base, qui garde les lois, ordonnances et décrets en vigueur. Il a peut-être été abrogé, ou son numéro a été mal lu.")
        }
        let trouves = textes.compactMap { t in base.article(code: t.id, numero: numero, jour: aujourdhui()).map { (t, $0) } }
        guard !trouves.isEmpty else {
            return echec("Je n'ai pas trouvé d'article \(r.numeroLisible) dans \(textes.count == 1 ? "ce texte : \(textes[0].titre)." : "les textes de cette date.")",
                         textes.count == 1 ? URL(string: "https://www.legifrance.gouv.fr/loda/id/\(textes[0].id)") : nil)
        }
        let choix = ChoixArrets.lire(r)
        func nom(_ t: TexteLegi) -> String { t.num.isEmpty ? t.id : t.num }
        func candidats(_ l: [(TexteLegi, ArticleLegi)]) -> [Candidat] {
            l.map { t, a in
                let s = texteBrut(a.texte.replacingOccurrences(of: "\n", with: " ")).replacingOccurrences(of: "\n", with: " ")
                return Candidat(numero: nom(t), publication: t.titre, themes: [], resume: s.count > 260 ? String(s.prefix(260)) + "…" : s)
            }
        }
        if let (t, a) = trouves.count == 1 ? trouves[0] : trouves.first(where: { nom($0.0) == choix }) {
            var c = contenuBase(a, r)
            c.details = remarques + c.details
            if douteux { c.aVerifier = true }
            if trouves.count > 1 {
                c.details.insert("Texte que tu as choisi pour cette mention", at: 0)
                c.candidats = candidats(trouves.filter { nom($0.0) != nom(t) })
            }
            return c
        }
        var c = echec("")
        c.details = remarques + ["Plusieurs textes portent cette date : choisis le bon"]
        c.candidats = candidats(trouves)
        return c
    }

    /// Remplit la période, la place parmi les versions et le texte à copier.
    private func dater(_ c: inout Contenu, _ v: VersionArticle, _ versions: [VersionArticle], _ r: Reference) {
        let jour = aujourdhui(), debut = dateLisible(v.debut) ?? v.debut, fin = dateLisible(v.fin) ?? v.fin
        let passee = v.fin <= jour, future = v.debut > jour
        c.periode = passee ? "Version en vigueur du \(debut) au \(fin)" : future ? "Version à venir, le \(debut)" : "Version en vigueur depuis le \(debut)"
        c.horsVigueur = passee || future
        c.versions = versions
        c.indice = versions.firstIndex { $0.id == v.id }
        c.citation = c.trouve ? Citation(texte: c.corps, lien: c.lien?.absoluteString, numero: r.numeroLisible, code: r.code, nomCode: r.nomCode,
                                         precision: passee ? "version du \(debut) au \(fin)" : future ? "version à venir le \(debut)" : nil) : nil
    }

    func purger() {
        reserve.purger(jours: Reserve.jours)
        cache = cache.filter { Reserve.valable($0.value, max(Reserve.jours, 1), Date()) }
    }

    func testerPiste() async throws {
        jeton = nil
        _ = try await jetonPiste()
    }

    private var pisteConfigure: Bool { !Trousseau.lire("id").isEmpty && !Trousseau.lire("secret").isEmpty }

    // MARK: Articles

    private func article(_ r: Reference) async throws -> Contenu {
        try exigerInternet()
        var erreurPiste: Error?
        if pisteConfigure {
            do { return try await articleLegifrance(r) } catch { erreurPiste = error }
        }
        // La base ouverte n'a que les versions en vigueur : le nouvel article 1382 n'est pas l'ancien.
        if r.ancien == true {
            return Contenu(titre: r.titre, details: ["Ancienne version"],
                           corps: "L'ancienne rédaction n'est pas disponible dans la base ouverte, qui ne contient que le droit en vigueur.",
                           lien: Self.rechercheLegifrance(r))
        }
        var c = try await articleOuvert(r)
        if let e = erreurPiste {
            c.repli = true
            c.details.append("Légifrance (PISTE) n'a pas répondu : \(e.localizedDescription)")
        }
        return c
    }

    private func articleOuvert(_ r: Reference) async throws -> Contenu {
        let introuvable = Contenu(titre: r.titre, corps: "Je n'ai pas trouvé cet article. Vérifie le numéro, ou cherche-le sur Légifrance.",
                                  lien: Self.rechercheLegifrance(r))
        guard let code = r.code, let numero = r.numero, let jeu = Self.jeux[code] else { return introuvable }
        // Seuls des caractères attendus entrent dans la requête.
        let propre = numero.filter { $0.isLetter || $0.isNumber || "-* ".contains($0) }
        var filtre = "\"num\"='\(propre)'"
        if propre == "1" { filtre += " OR \"num\"='1er'" }
        let articles: [Article] = try await filtrer("louisbrulenaudet/\(jeu)", "default", filtre, 20)
        let enVigueur = articles.filter { ($0.etat ?? "").hasPrefix("VIGUEUR") }
        guard let a = (enVigueur.isEmpty ? articles : enVigueur).max(by: { ($0.dateDebut ?? 0) < ($1.dateDebut ?? 0) }) else { return introuvable }
        var c = contenu(a, r)
        c.applicableAu = await dateDuJeu(jeu)
        if a.versionPrecedente != nil { c.details.append("Versions antérieures : télécharge la base officielle dans les réglages") }
        return c
    }

    private func dateDuJeu(_ jeu: String) async -> Date? {
        if let d = datesJeux[jeu] { return d }
        struct Infos: Decodable { var lastModified: String? }
        guard let u = URL(string: "https://huggingface.co/api/datasets/louisbrulenaudet/\(jeu)"),
              let d = try? await envoyer(URLRequest(url: u, timeoutInterval: 8)),
              let iso = try? JSONDecoder().decode(Infos.self, from: d).lastModified,
              let date = ISO8601DateFormatter().date(from: iso.prefix(19) + "Z") else { return nil }
        datesJeux[jeu] = date
        return date
    }

    private struct Article: Decodable {
        var id: String?
        var num: String?
        var texte: String?
        var texteHtml: String?
        var etat: String?
        var dateDebut: Double?
        var versionPrecedente: String?
        var articleVersions: [Version]?
        struct Version: Decodable {
            var id: String?
            var dateDebut: Double?
            var dateFin: Double?
        }
    }

    private func contenu(_ a: Article, _ r: Reference) -> Contenu {
        var details: [String] = []
        let periode = a.dateDebut.map { "Version en vigueur depuis le " + (dateLisible(jourISO($0)) ?? "?") }
        if (a.etat ?? "").hasPrefix("ABROGE") { details = ["Article abrogé"] }
        let corps = Tableaux.texte(a.texteHtml ?? a.texte ?? "")
        return Contenu(titre: r.titre, details: details, corps: corps.isEmpty ? "Texte vide dans la base." : corps,
                       lien: a.id.flatMap { URL(string: "https://www.legifrance.gouv.fr/codes/article_lc/\($0)") } ?? Self.rechercheLegifrance(r),
                       trouve: !corps.isEmpty,
                       citation: corps.isEmpty ? nil : Citation(texte: corps, lien: a.id.map { "https://www.legifrance.gouv.fr/codes/article_lc/\($0)" }, numero: r.numeroLisible,
                                                                code: r.code, nomCode: r.nomCode, precision: r.ancien == true ? "ancienne version" : nil),
                       periode: (a.etat ?? "").hasPrefix("ABROGE") ? nil : periode)
    }

    private func articleLegifrance(_ r: Reference) async throws -> Contenu {
        guard let numero = r.numero, let nom = r.nomCode else { throw Erreur("référence incomplète") }
        // « anc. art. 1382 C. civ. » : la veille de la réforme du droit des contrats.
        var date = Date()
        if r.ancien == true {
            guard r.code == "civ" else { throw Erreur("date de l'ancienne version inconnue") }
            date = ISO8601DateFormatter().date(from: "2016-09-30T00:00:00Z")!
        }
        let recherche: [String: Any] = ["fond": "CODE_DATE", "recherche": [
            "champs": [["typeChamp": "NUM_ARTICLE", "operateur": "ET",
                        "criteres": [["typeRecherche": "EXACTE", "valeur": numero, "operateur": "ET"]]]],
            "filtres": [["facette": "NOM_CODE", "valeurs": [nom]], ["facette": "DATE_VERSION", "singleDate": Int(date.timeIntervalSince1970 * 1000)]],
            "pageNumber": 1, "pageSize": 10, "operateur": "ET", "sort": "PERTINENCE", "typePagination": "ARTICLE",
        ] as [String: Any]]
        let trouve = try JSONSerialization.jsonObject(with: try await legifrance("search", recherche)) as? [String: Any]
        var ident: String?
        for resultat in trouve?["results"] as? [[String: Any]] ?? [] {
            for section in resultat["sections"] as? [[String: Any]] ?? [] {
                for x in section["extracts"] as? [[String: Any]] ?? [] where ident == nil {
                    let n = (x["num"] as? String ?? "").replacingOccurrences(of: ". ", with: "")
                    if n == numero { ident = x["id"] as? String }
                }
            }
        }
        guard let id = ident else { throw Erreur("article introuvable") }
        let a = try await articlePiste(id)
        var c = contenu(a, r)
        let versions = (a.articleVersions ?? []).compactMap { v -> VersionArticle? in
            guard let i = v.id, let d = v.dateDebut else { return nil }
            return VersionArticle(id: i, debut: jourISO(d), fin: v.dateFin.map(jourISO) ?? "2999-01-01")
        }.filter { $0.debut < $0.fin }.sorted { $0.debut < $1.debut }
        if r.ancien != true, let v = versions.first(where: { $0.id == id }) { dater(&c, v, versions, r) }
        if r.ancien == true { c.details = ["Rédaction antérieure au 1er octobre 2016"] } else { c.applicableAu = Date() }
        return c
    }

    private func articlePiste(_ id: String) async throws -> Article {
        struct Reponse: Decodable { var article: Article? }
        guard let a = try JSONDecoder().decode(Reponse.self, from: try await legifrance("consult/getArticle", ["id": id])).article else { throw Erreur("réponse vide") }
        return a
    }

    // MARK: Arrêts

    private struct Decision: Decodable {
        /// Quelques décisions anciennes ont « -. » pour numéro.
        var numeroVrai: String? { number.flatMap { $0.contains(where: \.isNumber) ? $0 : nil } }
        var id: String
        var number: String?
        var chamber: String?
        var decision_date: String?
        var solution: String?
        var summary: String?
        var text: String?
        var publication: [String]?
        var themes: Souple?

        /// « Publié au Bulletin », « Non publié »… L'API de PISTE peut renvoyer des codes d'une lettre.
        var mentionPublication: String {
            let codes = ["b": "Publié au Bulletin", "r": "Publié au Rapport", "l": "Publié aux Lettres de chambre",
                         "c": "Communiqué", "n": "Non publié"]
            let m = (publication ?? []).filter { !$0.isEmpty }.map { codes[$0.lowercased()] ?? $0 }
            return m.isEmpty ? "Publication non renseignée" : m.joined(separator: ", ")
        }
    }

    private func arret(_ r: Reference) async throws -> Contenu {
        try exigerInternet()
        var erreurPiste: Error?
        if pisteConfigure {
            do { return try await arretJudilibre(r) } catch { erreurPiste = error }
        }
        var c = try await arretOuvert(r)
        if let e = erreurPiste {
            c.repli = true
            c.details.append("Judilibre (PISTE) n'a pas répondu : \(e.localizedDescription)")
        }
        return c
    }

    /// Copie ouverte de Judilibre sur Hugging Face (antoinejeannot/jurisprudence).
    private func arretOuvert(_ r: Reference) async throws -> Contenu {
        let filtre: String
        // Numéro inconnu mais date connue : la fin ou le début du numéro suffit souvent à retrouver l'arrêt.
        // Tout part en une demande, car chacune peut attendre le réveil du serveur ; il refuse les parenthèses autour d'un OU.
        let exact = r.pourvoi.map { p in p.filter { $0.isNumber || "-.".contains($0) } }
        let fragments = exact.map { ["-\($0.suffix(6))", String($0.prefix(5))] } ?? []
        if let exact {
            filtre = (["\"number\"='\(exact)'"] + (r.date.flatMap(dateISO).map { jour in
                ["%\(fragments[0])", "\(fragments[1])%"].map { "\"decision_date\"='\(jour)' AND \"number\" LIKE '\($0)'" }
            } ?? [])).joined(separator: " OR ")
        } else if let f = filtreJour(r) {
            filtre = f
        } else { throw Erreur("référence incomplète") }
        var trouves: [Decision] = try await filtrer("antoinejeannot/jurisprudence", "cour_de_cassation", filtre, r.pourvoi == nil ? 2 : 40)
        if let exact {
            let recus = trouves
            trouves = recus.filter { $0.number == exact }
            for (n, f) in fragments.enumerated() where trouves.isEmpty {
                let proches = recus.filter { n == 0 ? $0.number?.hasSuffix(f) == true : $0.number?.hasPrefix(f) == true }
                if proches.count == 1 { trouves = proches }
            }
        }
        // Un même pourvoi peut avoir donné deux décisions, par exemple un renvoi puis l'arrêt d'assemblée plénière :
        // la date de la mention tranche, sinon celle qui a un résumé, puis la plus récente.
        let jour = r.date.flatMap(dateISO)
        func rang(_ d: Decision) -> (Int, Int, String) { (d.decision_date.map { String($0.prefix(10)) } == jour ? 1 : 0, (d.summary ?? "").isEmpty ? 0 : 1, d.decision_date ?? "") }
        if r.pourvoi != nil { trouves.sort { rang($0) > rang($1) } }
        guard let d = trouves.first, trouves.count == 1 || r.pourvoi != nil else {
            if trouves.isEmpty, let jour, jour < "1960" {
                return Contenu(titre: r.titre, corps: "Cet arrêt est trop ancien : les bases officielles ne contiennent presque rien d'avant 1960. Son texte se trouve surtout dans les recueils et sur des sites de cours.",
                               lien: Self.rechercheWeb(r), nomLien: "Chercher sur Google")
            }
            return Contenu(titre: r.titre,
                           corps: trouves.isEmpty ? "Arrêt absent de la base ouverte, qui s'arrête à mars 2025. \(Self.arretsInstalles ? "" : "Pour les arrêts récents, coche la Cour de cassation dans les réglages, onglet Textes et sources. ")La planète, en haut à droite, le cherche sur Google."
                               : "Plusieurs arrêts ont été rendus ce jour-là par cette formation. Ajoute le numéro de pourvoi, ou choisis sur Judilibre.",
                           lien: trouves.isEmpty ? Self.rechercheWeb(r) : Self.rechercheJudilibre(r), nomLien: trouves.isEmpty ? "Chercher sur Google" : "Chercher sur Judilibre")
        }
        return contenu(d, r)
    }

    private func contenu(_ d: Decision, _ r: Reference) -> Contenu {
        // La base complète ce que la mention ne dit pas : formation, date ou numéro.
        let autre = Formation.contredite(r.formation, d.chamber)
        let morceaux = ["Cour de cassation", autre ?? r.formation ?? d.chamber, r.date ?? d.decision_date.flatMap(dateLisible), (d.numeroVrai ?? r.pourvoi).map { "n° \($0)" }]
        var c = Contenu(titre: morceaux.compactMap { $0 }.joined(separator: ", "), corps: "",
                        lien: URL(string: d.id.hasPrefix("JURITEXT") ? "https://www.legifrance.gouv.fr/juri/id/\(d.id)" : "https://www.courdecassation.fr/decision/\(d.id)"),
                        nomLien: d.id.hasPrefix("JURITEXT") ? "Ouvrir sur Légifrance" : "Ouvrir sur Judilibre")
        if let autre, let lue = Formation.normaliser(r.formation) {
            c.details.append("Attention : cet arrêt a été rendu par \(Formation.avecArticle(autre)), et non par \(Formation.avecArticle(lue))")
            c.aVerifier = true
        }
        // Une date qui ne colle pas trahit une erreur de lecture ou de prise de notes.
        if let jour = r.date.flatMap(dateISO), let vrai = d.decision_date?.prefix(10), jour != vrai {
            c.details.append("Attention : ce pourvoi correspond à un arrêt du \(vrai.split(separator: "-").reversed().joined(separator: "/"))")
            c.aVerifier = true
        }
        if let p = r.pourvoi, let n = d.number, !n.split(separator: " ").contains(where: { $0.filter(\.isNumber) == p.filter(\.isNumber) }) {
            c.details.append("Attention : aucun arrêt n° \(p) ; voici celui du même jour au numéro le plus proche")
            c.aVerifier = true
        }
        if let n = r.nom { c.details.insert("Arrêt connu sous le nom de \(n)", at: 0) }
        c.details.append(d.mentionPublication)
        if let s = d.solution { c.details.append("Solution : \(s)") }
        let sommaire = texteBrut(d.summary ?? "")
        c.corps = (sommaire.isEmpty ? "" : "SOMMAIRE\n\(sommaire)\n\nTEXTE INTÉGRAL\n") + texteBrut(d.text ?? "")
        c.trouve = !c.corps.isEmpty
        c.citation = Citation(texte: sommaire, lien: c.lien?.absoluteString, formation: d.chamber ?? r.formation, date: d.decision_date,
                              pourvoi: d.numeroVrai ?? r.pourvoi, publication: d.publication == nil ? nil : d.mentionPublication)
        return c
    }

    /// Retrouve l'arrêt par sa date et sa chambre, puis départage avec le texte des notes.
    private func arretSansNumero(_ r: Reference) async throws -> Contenu {
        if let n = ChoixArrets.lire(r) {
            let precise = preciser(r, n)
            var c = try await chercher(precise)
            c.details.insert("Arrêt que tu as choisi pour cette mention", at: 0)
            c.candidats = (try? await arretsPossibles(r))?.arrets.map(candidat).filter { $0.numero != n }
            return c
        }
        let p = try await arretsPossibles(r)
        let arrets = p.arrets, elargie = p.elargie
        // Un arrêt d'une autre chambre que les notes ne confirment pas : PISTE a peut-être celui de la bonne, plus récent.
        if elargie, !p.confirme, pisteConfigure, Self.internetPermis, let c = try? await arretJudilibre(r), c.trouve { return c }
        // Ce que la base n'a pas pu confirmer : l'encart propose d'aller voir en ligne, ou dit que c'est fait.
        func completer(_ c: inout Contenu) {
            if p.internet { c.internet = true }
            if let n = p.note { c.details.append(n) }
        }
        guard !arrets.isEmpty else {
            var c = try await arret(r)
            if !c.trouve, r.formation != nil { c.details.append("Cherché aussi dans les autres formations, à la même date") }
            return c
        }
        let absent = Formation.normaliser(r.formation).map { "Aucun arrêt trouvé pour \(Formation.avecArticle($0)) ce jour-là" } ?? "Aucun arrêt trouvé pour cette formation ce jour-là"
        if arrets.count == 1 || p.net, r.jugeInconnu == true, let n = arrets[0].number, Self.numeroDuCE(n) {
            // Une décision du Conseil d'État a sa propre présentation.
            var trouve = decision(preciser(r, n))
            trouve.details.insert(p.net ? "Retrouvé d'après tes notes (\(p.mots.joined(separator: ", "))) : vérifie que c'est le bon" : "Retrouvé sans numéro : seul arrêt de cette date dans la base", at: 0)
            trouve.aVerifier = true
            trouve.candidats = arrets.dropFirst().prefix(40).map(candidat)
            completer(&trouve)
            return trouve
        }
        if arrets.count == 1 || p.net {
            var trouve = contenu(arrets[0], r)
            trouve.details.insert(arrets.count == 1 && elargie ? "Retrouvé sans numéro : seul arrêt de cette date dans la base"
                : arrets.count == 1 ? "Retrouvé sans numéro : seul arrêt correspondant à cette date\(r.formation == nil ? "" : " et cette chambre") dans la base"
                : "Retrouvé d'après tes notes (\(p.mots.joined(separator: ", "))) : vérifie que c'est le bon", at: 0)
            trouve.aVerifier = arrets.count > 1 || elargie
            trouve.candidats = arrets.dropFirst().prefix(40).map(candidat)
            completer(&trouve)
            return trouve
        }
        var liste = Contenu(titre: r.titre, details: [elargie ? "\(absent) : voici les \(arrets.count) arrêts des autres formations, les plus proches de tes notes en premier"
                           : (r.jugeInconnu == true ? "Ni juridiction ni numéro" : "Pas de numéro de pourvoi") + " : \(arrets.count) arrêts possibles, les plus proches de tes notes en premier"],
                       corps: "", lien: Self.rechercheJudilibre(r), nomLien: "Chercher sur Judilibre", candidats: arrets.prefix(40).map(candidat))
        completer(&liste)
        return liste
    }

    /// La mention, une fois son numéro connu : « 439674 » vient du Conseil d'État, « 98-11.381 » de la Cour de cassation.
    private func preciser(_ r: Reference, _ numero: String) -> Reference {
        var p = r
        p.pourvoi = numero
        if r.jugeInconnu == true {
            p.jugeInconnu = nil
            if Self.numeroDuCE(numero) { p.juridiction = "CE" }
        }
        return p
    }
    private static func numeroDuCE(_ n: String) -> Bool { n.range(of: "^[0-9]{4,6}( |$)", options: .regularExpression) != nil }

    /// Arrêts possibles pour une mention sans numéro, déjà classés d'après les notes.
    private struct Possibles {
        var arrets: [Decision] = []
        /// Trouvés dans une autre formation que celle de la mention.
        var elargie = false
        /// Vrai si les notes désignent nettement le premier.
        var net = false
        var mots: [String] = []
        /// Vrai si internet pourrait avoir mieux ; `note` dit ce qu'il a donné, une fois interrogé.
        var internet = false
        var note: String?
        /// Un arrêt d'une autre chambre doit partager au moins deux mots avec les notes.
        var confirme: Bool { arrets.count == 1 ? mots.count >= 2 : net }
    }

    private func classer(_ l: [Decision], _ r: Reference, elargie: Bool) -> Possibles {
        guard !l.isEmpty else { return Possibles() }
        let v = r.voisinage ?? ["", ""]
        let c = Contexte.classer(proche: v[0], large: v[1], l.map { ($0.themes?.valeurs.joined(separator: " ") ?? "", $0.summary ?? "", $0.text ?? "") })
        return Possibles(arrets: c.ordre.map { l[$0] }, elargie: elargie, net: c.net, mots: c.mots)
    }

    /// La base de ce Mac d'abord, toutes formations comprises, car une chambre est vite mal notée ou mal lue ; internet ensuite, sur un clic.
    private func arretsPossibles(_ r: Reference) async throws -> Possibles {
        var toutes = r
        toutes.formation = nil
        // Juridiction inconnue : le Conseil d'État est une possibilité comme la Cour de cassation.
        let administratifs = r.jugeInconnu == true ? r.date.flatMap(dateISO).map { BaseDecisions.pour("CE").0.decisions("CE", date: $0).map(decision) } ?? [] : []
        let exacts = classer(arretsDeLaBase(r) + administratifs, r, elargie: false)
        if r.jugeInconnu == true, !exacts.arrets.isEmpty { return exacts }
        // Un arrêt publié, ou que les notes confirment : c'est lui.
        if exacts.confirme || exacts.arrets.contains(where: { $0.summary != nil }) { return exacts }
        var autres = r.formation == nil ? Possibles() : classer(arretsDeLaBase(toutes), r, elargie: true)
        // Les notes confirment l'arrêt d'une autre chambre : inutile d'aller plus loin.
        if autres.confirme { return autres }
        if !exacts.arrets.isEmpty { return exacts }
        // Rien de sûr dans la base : la chambre citée a peut-être un arrêt inédit ou récent en ligne.
        let aMontrer = !autres.arrets.isEmpty
        do {
            let l = try await arretsEnLigne(r)
            if !l.isEmpty { return classer(l, r, elargie: false) }
            autres.note = "Cherché aussi sur internet : rien de plus précis"
        } catch {
            guard aMontrer else { throw error }
            if error is SansInternet { autres.internet = true } else { autres.note = "La recherche sur internet a échoué : \(error.localizedDescription)" }
        }
        if aMontrer { return autres }
        guard r.formation != nil else { return Possibles() }
        return classer(try await arretsEnLigne(toutes), r, elargie: true)
    }

    private var jours: [String: [Decision]] = [:]

    /// Les inédits ne servent qu'à défaut d'arrêt publié.
    private func arretsDeLaBase(_ r: Reference) -> [Decision] {
        guard let jour = r.date.flatMap(dateISO) else { return [] }
        let v = r.voisinage ?? ["", ""]
        for base in [BaseDecisions.cassation, .inedits] {
            let (l, complet) = base.arretsDuJour(jour, formation: r.formation, proche: v[0], large: v[1])
            // Toutes chambres confondues, un tri au hasard parmi des centaines d'inédits n'aiderait personne.
            if !l.isEmpty, complet || r.formation != nil { return l.map(decision) }
        }
        return []
    }

    private func arretsEnLigne(_ r: Reference) async throws -> [Decision] {
        if let j = jours[r.cle] { return j }
        try exigerInternet()
        guard let base = filtreJour(r) else { return [] }
        var l: [Decision] = try await filtrer("antoinejeannot/jurisprudence", "cour_de_cassation", base + " AND \"summary\" IS NOT NULL", 60)
        l.removeAll { ($0.summary ?? "").trimmingCharacters(in: .whitespacesAndNewlines).isEmpty }
        if l.isEmpty { l = try await filtrer("antoinejeannot/jurisprudence", "cour_de_cassation", base, 60) }
        l.removeAll { $0.number == nil }
        jours[r.cle] = l
        return l
    }

    private func candidat(_ d: Decision) -> Candidat {
        let ce = Self.numeroDuCE(d.number ?? "")
        let s = texteBrut(d.summary ?? (ce ? String((d.text ?? "").prefix(400)) : "")).replacingOccurrences(of: "\n", with: " ")
        return Candidat(numero: d.number ?? "", publication: [ce ? "Conseil d'État" : nil, ce ? d.chamber : Formation.normaliser(d.chamber) ?? d.chamber, d.mentionPublication].compactMap { $0 }.joined(separator: ", "), themes: d.themes?.valeurs ?? [], resume: s.count > 260 ? String(s.prefix(260)) + "…" : s)
    }

    private func filtreJour(_ r: Reference) -> String? {
        guard let jour = r.date.flatMap(dateISO) else { return nil }
        let mots = ["1re chambre civile": "Première%civile", "2e chambre civile": "Deuxi%civile", "3e chambre civile": "Troisi%civile",
                    "Chambre civile": "%civile", "Chambre commerciale": "%commerciale%", "Chambre sociale": "%sociale%",
                    "Chambre criminelle": "%criminelle%", "Assemblée plénière": "Assemblée%", "Chambre mixte": "%mixte%", "Chambres réunies": "%unies%"]
        return "\"decision_date\"='\(jour)' AND \"chamber\" LIKE '\(mots[r.formation ?? ""] ?? "%")'"
    }

    private func arretJudilibre(_ r: Reference) async throws -> Contenu {
        var u = URLComponents(string: "https://api.piste.gouv.fr/cassation/judilibre/v1.0/search")!
        var q: [URLQueryItem] = [.init(name: "jurisdiction", value: "cc"), .init(name: "page_size", value: "10")]
        if let p = r.pourvoi {
            q.append(.init(name: "query", value: p))
        } else if let jour = r.date.flatMap(dateISO) {
            q += [.init(name: "query", value: "cassation"), .init(name: "date_start", value: jour), .init(name: "date_end", value: jour)]
            if let ch = chambre(r.formation) { q.append(.init(name: "chamber", value: ch)) }
        }
        u.queryItems = q
        struct Reponse: Decodable { var results: [Decision] }
        var trouves = try JSONDecoder().decode(Reponse.self, from: try await judilibre(u.url!)).results
        if let p = r.pourvoi {
            let chiffres = p.filter(\.isNumber)
            trouves = trouves.filter { ($0.number ?? "").filter(\.isNumber) == chiffres }
        }
        guard let d = trouves.first, trouves.count == 1 || r.pourvoi != nil else { throw Erreur("pas de résultat unique") }
        var v = URLComponents(string: "https://api.piste.gouv.fr/cassation/judilibre/v1.0/decision")!
        v.queryItems = [.init(name: "id", value: d.id), .init(name: "resolve_references", value: "true")]
        return contenu(try JSONDecoder().decode(Decision.self, from: try await judilibre(v.url!)), r)
    }

    /// Interroge un jeu de données ouvert. Le serveur se réveille parfois lentement : on insiste un peu.
    private func filtrer<T: Decodable>(_ jeu: String, _ partie: String, _ filtre: String, _ nombre: Int) async throws -> [T] {
        var u = URLComponents(string: "https://datasets-server.huggingface.co/filter")!
        u.queryItems = [.init(name: "dataset", value: jeu), .init(name: "config", value: partie), .init(name: "split", value: "train"),
                        .init(name: "where", value: filtre), .init(name: "length", value: String(nombre))]
        let fin = Self.limite ?? Date().addingTimeInterval(Self.attenteMaximale)
        for essai in 0... {
            let reste = fin.timeIntervalSinceNow
            guard reste > 1 else { throw Erreur("Hugging Face n'a pas répondu en 30 secondes. Son serveur se réveille peut-être : réessaie dans un instant") }
            do {
                let d = try await envoyer(URLRequest(url: u.url!, timeoutInterval: reste))
                return try JSONDecoder().decode(Rangs<T>.self, from: d).rows.map(\.row)
            } catch let e where !(e is DecodingError) && (essai < 3 || (e as? Erreur)?.statut == 503 || fin.timeIntervalSinceNow <= 1) {
                // 503 : l'index se charge encore, on insiste jusqu'à la limite.
                try await Task.sleep(nanoseconds: 1_500_000_000)
            }
        }
        return []
    }

    private func chambre(_ f: String?) -> String? {
        ["1re chambre civile": "civ1", "2e chambre civile": "civ2", "3e chambre civile": "civ3", "Chambre commerciale": "comm",
         "Chambre sociale": "soc", "Chambre criminelle": "cr", "Assemblée plénière": "pl", "Chambre mixte": "mi"][f ?? ""]
    }

    // MARK: Réseau

    private func jetonPiste() async throws -> String {
        if let j = jeton, j.expire > Date() { return j.valeur }
        var q = URLRequest(url: URL(string: "https://oauth.piste.gouv.fr/api/oauth/token")!, timeoutInterval: 20)
        q.httpMethod = "POST"
        q.setValue("application/x-www-form-urlencoded", forHTTPHeaderField: "Content-Type")
        let permis = CharacterSet.alphanumerics.union(CharacterSet(charactersIn: "-._~"))
        let champs = ["grant_type": "client_credentials", "scope": "openid", "client_id": Trousseau.lire("id"), "client_secret": Trousseau.lire("secret")]
        q.httpBody = Data(champs.map { "\($0.key)=\($0.value.addingPercentEncoding(withAllowedCharacters: permis) ?? "")" }.joined(separator: "&").utf8)
        struct Reponse: Decodable {
            var access_token: String
            var expires_in: Double?
        }
        let r = try JSONDecoder().decode(Reponse.self, from: try await envoyer(q))
        jeton = (r.access_token, Date().addingTimeInterval((r.expires_in ?? 600) - 60))
        return r.access_token
    }

    private func legifrance(_ chemin: String, _ corps: [String: Any]) async throws -> Data {
        var q = URLRequest(url: URL(string: "https://api.piste.gouv.fr/dila/legifrance/lf-engine-app/\(chemin)")!, timeoutInterval: 25)
        q.httpMethod = "POST"
        q.setValue("application/json", forHTTPHeaderField: "Content-Type")
        q.setValue("application/json", forHTTPHeaderField: "Accept")
        q.setValue("Bearer \(try await jetonPiste())", forHTTPHeaderField: "Authorization")
        q.httpBody = try JSONSerialization.data(withJSONObject: corps)
        return try await envoyer(q)
    }

    private func judilibre(_ url: URL) async throws -> Data {
        var q = URLRequest(url: url, timeoutInterval: 25)
        q.setValue("application/json", forHTTPHeaderField: "Accept")
        q.setValue("Bearer \(try await jetonPiste())", forHTTPHeaderField: "Authorization")
        return try await envoyer(q)
    }

    private func envoyer(_ q: URLRequest) async throws -> Data {
        let (d, r) = try await URLSession.shared.data(for: q)
        let statut = (r as? HTTPURLResponse)?.statusCode ?? 0
        guard (200..<300).contains(statut) else {
            throw Erreur(statut == 401 || statut == 403 ? "accès refusé (identifiants ou conditions d'utilisation à valider sur PISTE)" : "le serveur a répondu par l'erreur \(statut)", statut: statut)
        }
        return d
    }

    /// Sites que « Chercher sur internet » interrogerait, dans l'ordre. Vide pour un texte qui ne se cherche que sur ce Mac.
    static func sourcesInternet(_ r: Reference) -> [String] {
        if r.code?.hasPrefix("ue:") == true { return ["Office des publications de l'UE"] }
        if r.juridiction == "CEDH" { return ["HUDOC"] }
        if r.estUnion { return ["Office des publications de l'UE"] }
        if let t = traiteATelecharger(r), !BaseTraites.pour(t.id).contient(t.id) {
            return t.id == "const58" ? ["Conseil constitutionnel"] : BaseTraites.pour(t.id).partie == .cedh ? ["Fedlex", "Cour européenne"] : ["Office des publications de l'UE"]
        }
        guard r.nature == nil, r.juridiction == nil else { return [] }
        let piste = !Trousseau.lire("id").isEmpty && !Trousseau.lire("secret").isEmpty
        return (piste ? [r.estArticle ? "Légifrance" : "Judilibre"] : []) + ["Hugging Face"]
    }

    // MARK: Liens

    static func rechercheLegifrance(_ r: Reference) -> URL? {
        var u = URLComponents(string: "https://www.legifrance.gouv.fr/search/all")!
        u.queryItems = [.init(name: "tab_selection", value: "all"), .init(name: "searchField", value: "ALL"),
                        .init(name: "query", value: r.estArticle ? "article \(r.numeroLisible) \(r.nomCode ?? "")" : r.pourvoi ?? r.titre), .init(name: "page", value: "1"), .init(name: "init", value: "true")]
        return u.url
    }
    static func rechercheWeb(_ r: Reference) -> URL? {
        var u = URLComponents(string: "https://www.google.com/search")!
        u.queryItems = [.init(name: "q", value: "arrêt " + (r.nom.map { $0 + " " } ?? "") + r.titre.replacingOccurrences(of: ",", with: ""))]
        return u.url
    }
    static func rechercheJudilibre(_ r: Reference) -> URL? {
        var u = URLComponents(string: "https://www.courdecassation.fr/recherche-judilibre")!
        u.queryItems = [.init(name: "search_api_fulltext", value: r.pourvoi ?? "")]
        if let jour = r.date.flatMap(dateISO) { u.queryItems! += [.init(name: "date_du", value: jour), .init(name: "date_au", value: jour)] }
        return u.url
    }
}

/// « 12 janv. 2022 » ou « 12/01/2022 » devient « 2022-01-12 ».
func dateISO(_ s: String) -> String? {
    let t = s.lowercased().folding(options: .diacriticInsensitive, locale: Locale(identifier: "fr_FR"))
    let p = t.split(whereSeparator: { " /.".contains($0) || $0.isWhitespace }).map(String.init)
    guard p.count == 3, let j = Int(p[0].prefix(while: \.isNumber)), let a = Int(p[2]) else { return nil }
    let mois = ["janv", "fev", "mars", "avr", "mai", "juin", "juil", "aout", "sept", "oct", "nov", "dec"]
    guard let m = Int(p[1]) ?? mois.firstIndex(where: { p[1].hasPrefix($0) }).map({ $0 + 1 }) else { return nil }
    return String(format: "%04d-%02d-%02d", a, m, j)
}

func jourISO(_ d: Date) -> String {
    let f = DateFormatter()
    f.calendar = Calendar(identifier: .gregorian)
    f.locale = Locale(identifier: "en_US_POSIX")
    f.timeZone = TimeZone(identifier: "Europe/Paris")
    f.dateFormat = "yyyy-MM-dd"
    return f.string(from: d)
}
func jourISO(_ millisecondes: Double) -> String { jourISO(Date(timeIntervalSince1970: millisecondes / 1000)) }
func aujourdhui() -> String { jourISO(Date()) }

/// « 2006-10-06 » devient « 6 octobre 2006 ».
func dateLisible(_ iso: String) -> String? {
    let p = iso.prefix(10).split(separator: "-").compactMap { Int($0) }
    let mois = ["janvier", "février", "mars", "avril", "mai", "juin", "juillet", "août", "septembre", "octobre", "novembre", "décembre"]
    guard p.count == 3, (1...12).contains(p[1]) else { return nil }
    return "\(p[2] == 1 ? "1er" : String(p[2])) \(mois[p[1] - 1]) \(p[0])"
}

/// Retire les balises HTML en gardant les paragraphes.
func texteBrut(_ html: String) -> String { String(decoding: Nettoyage.brut(Array(html.utf8)), as: UTF8.self) }

/// Nettoyage des textes officiels, octet par octet : il passe sur des centaines de milliers de documents pendant le rangement.
enum Nettoyage {
    private static let entites: [([UInt8], [UInt8])] = [("&nbsp;", " "), ("&#160;", " "), ("&lt;", "<"), ("&gt;", ">"), ("&quot;", "\""), ("&#39;", "'"), ("&apos;", "'"), ("&amp;", "&")]
        .map { (Array($0.0.utf8), Array($0.1.utf8)) }
    /// Balises qui terminent une ligne ; les autres disparaissent sans laisser de trace.
    private static let coupures = ["/p", "/div", "/li", "/tr"].map { Array($0.utf8) }

    private static func commence(_ s: UnsafeBufferPointer<UInt8>, _ i: Int, _ m: [UInt8]) -> Bool {
        guard i + m.count <= s.count else { return false }
        for k in m.indices where s[i + k] != m[k] { return false }
        return true
    }

    /// Longueur du caractère d'espacement placé en `i`, ou 0. Compte l'espace insécable et les espaces typographiques.
    private static func espace(_ s: UnsafeBufferPointer<UInt8>, _ i: Int) -> Int {
        switch s[i] {
        case 0x20, 0x09, 0x0A, 0x0C, 0x0D: return 1
        case 0xC2: return i + 1 < s.count && s[i + 1] == 0xA0 ? 2 : 0
        case 0xE1: return i + 2 < s.count && s[i + 1] == 0x9A && s[i + 2] == 0x80 ? 3 : 0
        case 0xE2:
            guard i + 2 < s.count else { return 0 }
            let (a, b) = (s[i + 1], s[i + 2])
            return a == 0x80 && ((0x80...0x8A).contains(b) || b == 0xA8 || b == 0xA9 || b == 0xAF) || a == 0x81 && b == 0x9F ? 3 : 0
        case 0xE3: return i + 2 < s.count && s[i + 1] == 0x80 && s[i + 2] == 0x80 ? 3 : 0
        default: return 0
        }
    }

    private static func estCoupure(_ s: UnsafeBufferPointer<UInt8>, _ a: Int, _ b: Int) -> Bool {
        func bas(_ k: Int) -> UInt8 { (0x41...0x5A).contains(s[k]) ? s[k] + 32 : s[k] }
        for c in coupures where b - a == c.count && c.indices.allSatisfy({ bas(a + $0) == c[$0] }) { return true }
        guard b - a >= 2, bas(a) == 0x62, bas(a + 1) == 0x72 else { return false }
        // « <br> », « <br /> »
        var k = a + 2
        while k < b, espace(s, k) > 0 { k += espace(s, k) }
        if k < b, s[k] == 0x2F { k += 1 }
        return k == b
    }

    static func brut(_ html: [UInt8]) -> [UInt8] {
        // 1. Fins de ligne d'abord : un « < » isolé dans le texte ne doit pas avaler la balise qui le suit.
        var u: [UInt8] = []
        u.reserveCapacity(html.count)
        html.withUnsafeBufferPointer { s in
            var i = 0
            while i < s.count {
                if s[i] == 0x0D { i += 1; continue }
                if s[i] == 0x3C, i + 1 < s.count, s[i + 1] == 0x2F || s[i + 1] == 0x62 || s[i + 1] == 0x42 {
                    var fin = i + 1
                    while fin < s.count, s[fin] != 0x3E, s[fin] != 0x3C { fin += 1 }
                    if fin < s.count, s[fin] == 0x3E, estCoupure(s, i + 1, fin) {
                        u.append(0x0A)
                        i = fin + 1
                        continue
                    }
                }
                u.append(s[i])
                i += 1
            }
        }
        // 2. Autres balises et caractères codés.
        var t: [UInt8] = []
        t.reserveCapacity(u.count)
        u.withUnsafeBufferPointer { s in
            var i = 0
            while i < s.count {
                let c = s[i]
                if c == 0x3C, i + 1 < s.count, (0x41...0x5A).contains(s[i + 1]) || (0x61...0x7A).contains(s[i + 1]) || s[i + 1] == 0x2F || s[i + 1] == 0x21 {
                    var fin = i + 1
                    while fin < s.count, s[fin] != 0x3E { fin += 1 }
                    if fin < s.count {
                        i = fin + 1
                        continue
                    }
                }
                if c == 0x26, let e = entites.first(where: { commence(s, i, $0.0) }) {
                    t.append(contentsOf: e.1)
                    i += e.0.count
                    continue
                }
                t.append(c)
                i += 1
            }
        }
        // 3. Une ligne vide entre les alinéas, quels que soient les blancs du fichier.
        var r: [UInt8] = []
        r.reserveCapacity(t.count + 16)
        t.withUnsafeBufferPointer { s in
            var i = 0
            while i < s.count {
                guard s[i] == 0x0A else { r.append(s[i]); i += 1; continue }
                while let d = r.last, d == 0x20 || d == 0x09 { r.removeLast() }
                r.append(0x0A)
                r.append(0x0A)
                i += 1
                while i < s.count, case let n = espace(s, i), n > 0 { i += n }
            }
        }
        return rogner(r)
    }

    private static func rogner(_ r: [UInt8]) -> [UInt8] {
        r.withUnsafeBufferPointer { s in
            func blanc(_ i: Int) -> Int { s[i] == 0x0B ? 1 : i + 1 < s.count && s[i] == 0xC2 && s[i + 1] == 0x85 ? 2 : espace(s, i) }
            var a = 0, b = s.count
            while a < b, case let n = blanc(a), n > 0 { a += n }
            fin: while b > a {
                for n in 1...3 where b - n >= a && blanc(b - n) == n { b -= n; continue fin }
                break
            }
            return Array(s[a..<max(a, b)])
        }
    }

    /// Pour les décisions : les blancs du fichier ne comptent pas, et les entités y sont parfois codées deux fois (« &amp;nbsp; »).
    static func decision(_ html: String) -> String {
        let amp = Array("&amp;".utf8)
        var t: [UInt8] = []
        t.reserveCapacity(html.utf8.count)
        Array(html.utf8).withUnsafeBufferPointer { s in
            var i = 0
            while i < s.count {
                if s[i] == 0x26, commence(s, i, amp) { t.append(0x26); i += amp.count; continue }
                t.append(s[i] == 0x0A || s[i] == 0x09 ? 0x20 : s[i])
                i += 1
            }
        }
        var r: [UInt8] = []
        let b = brut(t)
        r.reserveCapacity(b.count)
        b.withUnsafeBufferPointer { s in
            var i = 0
            while i < s.count {
                let insecable = s[i] == 0xC2 && i + 1 < s.count && s[i + 1] == 0xA0
                if s[i] == 0x20 || insecable {
                    if let d = r.last, d != 0x20, d != 0x0A { r.append(0x20) } else if r.isEmpty { r.append(0x20) }
                    i += insecable ? 2 : 1
                } else { r.append(s[i]); i += 1 }
            }
        }
        return String(decoding: r, as: UTF8.self)
    }
}
