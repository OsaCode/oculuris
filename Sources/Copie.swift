import Foundation

/// De quoi composer ce que met le bouton Copier, quel que soit le format choisi ensuite.
struct Citation: Codable {
    var texte: String
    var lien: String?
    // Article
    var numero: String?
    var code: String?
    var nomCode: String?
    /// « version du 21 mars 1804 au 1er octobre 2016 »
    var precision: String?
    // Arrêt
    var formation: String?
    var date: String?
    var pourvoi: String?
    var publication: String?
    /// « CE », « TC », « CAA » ou « CC » ; rien pour la Cour de cassation.
    var juridiction: String?
    var ville: String?

    var estArret: Bool { numero == nil }

    func reference(_ n: Copie.Niveau) -> String {
        if let numero {
            // « article 37 de la loi n° … », « art. 37, L. n° … »
            if let nom = nomCode, let type = ["loi", "ordonnance", "décret", "Constitution"].first(where: { nom.hasPrefix($0) }) {
                let bref = ["loi": "L.", "ordonnance": "Ord.", "décret": "Décr.", "Constitution": "Const."][type]! + nom.dropFirst(type.count)
                let lien = ["ordonnance": "de l'", "décret": "du "][type] ?? "de la "
                let base = n == .entiere ? "article \(numero) \(lien)\(nom)" : "art. \(numero) " + (n == .courte ? String(bref) : nom)
                return ([base] + [precision].compactMap { $0 }).joined(separator: ", ")
            }
            let base: String
            switch n {
            case .courte: base = "art. \(numero) \(Copie.sigles[code ?? ""] ?? nomCode ?? "")"
            case .abregee: base = "art. \(numero) \(nomCode ?? "")"
            case .entiere: base = "article \(numero) du \(nomCode ?? "")"
            }
            return ([base.trimmingCharacters(in: .whitespaces)] + [precision].compactMap { $0 }).joined(separator: ", ")
        }
        if let j = juridiction {
            // « CE, ass., 30 oct. 2009, n° 298348 » ou « Conseil d'État, assemblée, 30 octobre 2009, n° 298348 »
            let sigle = ["CC": "Cons. const.", "TC": "T. confl."][j] ?? j
            let tete = n == .entiere ? (Reference.juridictions[j] ?? j) + (ville.map { " de \($0)" } ?? "") : sigle + (ville.map { " \($0)" } ?? "")
            let f = formation.flatMap { ["Assemblée": n == .entiere ? "assemblée" : "ass.", "Section": n == .entiere ? "section" : "sect."][$0] }
            return ([tete, f, date.flatMap { Copie.jour($0, court: n != .entiere) }, pourvoi.map { "n° \($0)" }].compactMap { $0 }).joined(separator: ", ")
        }
        let chambre = Copie.Chambre.trouver(formation)
        let p = pourvoi.map { "n° \($0)" }
        switch n {
        case .courte:
            // Usage des éditeurs : « Com. 8 mars 2017, n° 15-22.987 »
            let tete = [chambre.map { $0.court } ?? "Cass.", date.flatMap { Copie.jour($0, court: true) }].compactMap { $0 }.joined(separator: " ").trimmingCharacters(in: CharacterSet(charactersIn: ", "))
            return [tete, p].compactMap { $0 }.joined(separator: ", ")
        case .abregee:
            return ([chambre.map { "Cass. \($0.abrege)" } ?? "Cass."] + [date.flatMap { Copie.jour($0, court: true) }, p].compactMap { $0 }).joined(separator: ", ")
        case .entiere:
            return (["Cour de cassation"] + [chambre?.entier, date.flatMap { Copie.jour($0, court: false) }, p].compactMap { $0 }).joined(separator: ", ")
        }
    }
}

/// Réglages de l'onglet « Copiage » et mise en forme.
struct Copie {
    enum Niveau: String, CaseIterable {
        case courte, abregee, entiere
func nom(arret: Bool) -> String {
            switch self {
            case .courte: return arret ? "Très abrégée (Com. 8 mars 2017)" : "Très abrégée (art. 1240 C. civ.)"
            case .abregee: return arret ? "Abrégée (Cass. com., 8 mars 2017)" : "Abrégée (art. 1240 Code civil)"
            case .entiere: return arret ? "En entier (Cour de cassation, chambre…)" : "En entier (article 1240 du Code civil)"
            }
        }
    }
    enum Place: String, CaseIterable {
        case fin, debut, dessous, aucune
        var nom: String { ["fin": "À la fin, entre parenthèses", "debut": "Au début, suivie de « : »", "dessous": "En dessous, après un tiret", "aucune": "Ne pas la mettre"][rawValue]! }
    }
    enum Format: String, CaseIterable {
        case simple, citation, encadre
        var nom: String { ["simple": "Texte simple", "citation": "Citation Notion", "encadre": "Encadré Notion"][rawValue]! }
    }

    /// Couleurs de fond des encadrés. Notion nomme son vert « teal » en interne.
    enum Couleur: String, CaseIterable {
        case aucune = "default", gris = "gray_background", marron = "brown_background", orange = "orange_background", jaune = "yellow_background",
             vert = "teal_background", bleu = "blue_background", violet = "purple_background", rose = "pink_background", rouge = "red_background"
        var nom: String {
            switch self {
            case .aucune: return "Sans couleur"
            case .gris: return "Gris"
            case .marron: return "Marron"
            case .orange: return "Orange"
            case .jaune: return "Jaune"
            case .vert: return "Vert"
            case .bleu: return "Bleu"
            case .violet: return "Violet"
            case .rose: return "Rose"
            case .rouge: return "Rouge"
            }
        }
    }

    /// Icône et couleur d'un encadré ; une icône vide donne un encadré sans icône.
    struct Encadre: Equatable {
        var icone: String
        var couleur = Couleur.gris
    }

    /// Le dernier emoji saisi, ou nil s'il n'y en a pas : le champ n'en garde qu'un.
    static func emoji(_ s: String) -> String? {
        s.last { c in
            c.unicodeScalars.contains { $0.properties.isEmojiPresentation || $0.value == 0xFE0F || ($0.properties.isEmoji && $0.value > 0x238C) }
        }.map(String.init)
    }

    var encadre = Encadre(icone: "📖")
    var niveau = Niveau.abregee
    var place = Place.fin
    var format = Format.simple
    var guillemets = false
    var italique = false
    var gras = false
    var lien = false
    var publication = false

    /// Articles et arrêts ont chacun leurs réglages.
    static func reglages(arret: Bool) -> Copie {
        let d = UserDefaults.standard, prefixe = arret ? "copie.arret." : "copie.article."
        // Avant la 0.7, les réglages étaient communs : ils servent de point de départ.
        func valeur(_ c: String) -> Any? { d.object(forKey: prefixe + c) ?? d.object(forKey: "copie." + c) }
        func texte(_ c: String) -> String { valeur(c) as? String ?? "" }
        func coche(_ c: String) -> Bool { valeur(c) as? Bool ?? false }
        return Copie(encadre: Encadre(icone: d.string(forKey: prefixe + "icone") ?? (arret ? "⚖️" : "📖"), couleur: Couleur(rawValue: texte("couleur")) ?? .gris),
                     niveau: Niveau(rawValue: texte("niveau")) ?? .abregee, place: Place(rawValue: texte("place")) ?? .fin, format: Format(rawValue: texte("format")) ?? .simple,
                     guillemets: coche("guillemets"), italique: coche("italique"), gras: coche("gras"), lien: coche("lien"), publication: coche("publication"))
    }

    func enregistrer(arret: Bool) {
        let d = UserDefaults.standard, prefixe = arret ? "copie.arret." : "copie.article."
        for (c, v) in [("niveau", niveau.rawValue), ("place", place.rawValue), ("format", format.rawValue), ("icone", encadre.icone), ("couleur", encadre.couleur.rawValue)] {
            d.set(v, forKey: prefixe + c)
        }
        for (c, v) in [("guillemets", guillemets), ("italique", italique), ("gras", gras), ("lien", lien), ("publication", publication)] { d.set(v, forKey: prefixe + c) }
    }

    /// Un bout de texte avec sa mise en forme.
    struct Morceau: Equatable {
        var texte: String
        var gras = false
        var italique = false
        var lien: String?
        var enrichi: Bool { gras || italique || lien != nil }
    }

    /// Ce qu'on dépose dans le presse-papiers ; chaque application prend le format le plus riche qu'elle comprend.
    struct Depot {
        var texte: String
        var html: String?
        var notion: Data?
    }

    /// Texte et référence dans l'ordre choisi, avant toute mise en forme propre à une application.
    func morceaux(_ c: Citation) -> [Morceau] {
        var ref = c.reference(niveau)
        if publication, c.estArret, let p = c.publication { ref += ", " + p.prefix(1).lowercased() + p.dropFirst() }
        // Sans résumé, il reste au moins la référence, même si on a choisi de ne pas la mettre.
        let seule = c.texte.isEmpty
        if seule || place == .debut || place == .dessous { ref = ref.prefix(1).uppercased() + ref.dropFirst() }
        let r = Morceau(texte: ref, gras: gras, lien: lien ? c.lien : nil)
        if seule { return [r] }
        var corps = [Morceau(texte: Self.insecables(c.texte), italique: italique)]
        if guillemets { corps = [Morceau(texte: "«\u{A0}")] + corps + [Morceau(texte: "\u{A0}»")] }
        switch place {
        case .fin: return corps + [Morceau(texte: " ("), r, Morceau(texte: ")")]
        case .debut: return [r, Morceau(texte: "\u{A0}: ")] + corps
        case .dessous: return corps + [Morceau(texte: "\n— "), r]
        case .aucune: return corps
        }
    }

    func composer(_ c: Citation) -> Depot {
        let m = morceaux(c)
        if format == .simple {
            let brut = m.map(\.texte).joined()
            guard m.contains(where: \.enrichi) else { return Depot(texte: brut) }
            let html = Self.rendre(m) { t, x in
                var h = Self.echapper(t)
                if let l = x.lien { h = "<a href=\"\(Self.echapper(l))\">\(h)</a>" }
                if x.italique { h = "<i>\(h)</i>" }
                return x.gras ? "<b>\(h)</b>" : h
            }
            return Depot(texte: brut, html: "<meta charset=\"utf-8\">" + html.map { "<p>\($0)</p>" }.joined())
        }
        // Notion lit le Markdown au collage : « > » y devient un bloc citation.
        let markdown = Self.rendre(m) { t, x in
            // Les espaces du bord restent hors des étoiles, sinon la mise en forme n'est pas reconnue.
            let coeur = t.trimmingCharacters(in: .whitespaces)
            guard !coeur.isEmpty, let ou = t.range(of: coeur) else { return t }
            var h = coeur.replacingOccurrences(of: "*", with: "\\*")
            if let l = x.lien { h = "[\(h)](\(l))" }
            if x.italique { h = "*\(h)*" }
            if x.gras { h = "**\(h)**" }
            return t[..<ou.lowerBound] + h + t[ou.upperBound...]
        }
        // Deux espaces en fin de ligne : un retour à la ligne en Markdown, sans quoi les alinéas se colleraient.
        let citation = markdown.map { "> " + $0 }.joined(separator: "  \n")
        // Le bloc Notion garde les alinéas dans une seule citation ; s'il était refusé, il resterait le Markdown.
        return Depot(texte: citation, notion: Notion.bloc(m, format == .encadre ? encadre : nil))
    }

    /// Applique `f` à chaque bout, sans jamais faire courir une balise d'un paragraphe à l'autre.
    private static func rendre(_ m: [Morceau], _ f: (String, Morceau) -> String) -> [String] {
        m.map { x in x.texte.components(separatedBy: "\n").map { $0.isEmpty ? "" : f($0, x) }.joined(separator: "\n") }.joined()
            .components(separatedBy: "\n").filter { !$0.trimmingCharacters(in: .whitespaces).isEmpty }
    }

    /// Évite qu'un « ; » se retrouve seul en début de ligne.
    static func insecables(_ s: String) -> String {
        s.replacingOccurrences(of: " ([;:!?»])", with: "\u{A0}$1", options: .regularExpression).replacingOccurrences(of: "« ", with: "«\u{A0}")
    }

    private static func echapper(_ s: String) -> String {
        s.replacingOccurrences(of: "&", with: "&amp;").replacingOccurrences(of: "<", with: "&lt;").replacingOccurrences(of: ">", with: "&gt;").replacingOccurrences(of: "\"", with: "&quot;")
    }

    /// « 2017-03-08 » devient « 8 mars 2017 », avec le mois abrégé si `court`.
    static func jour(_ iso: String, court: Bool) -> String? {
        let p = iso.prefix(10).split(separator: "-").compactMap { Int($0) }
        guard p.count == 3, (1...12).contains(p[1]) else { return nil }
        let mois = court ? ["janv.", "févr.", "mars", "avr.", "mai", "juin", "juill.", "août", "sept.", "oct.", "nov.", "déc."]
            : ["janvier", "février", "mars", "avril", "mai", "juin", "juillet", "août", "septembre", "octobre", "novembre", "décembre"]
        return "\(p[2] == 1 ? "1er" : String(p[2])) \(mois[p[1] - 1]) \(p[0])"
    }

    struct Chambre {
        /// Libellés de la base, écritures du détecteur et codes courts de l'API.
        let signes: [String]
        let court: String
        let abrege: String
        let entier: String

        static let toutes = [
            Chambre(signes: ["pleniere", "pl"], court: "Cass., ass. plén.,", abrege: "ass. plén.", entier: "assemblée plénière"),
            Chambre(signes: ["reunies"], court: "Cass., ch. réun.,", abrege: "ch. réun.", entier: "chambres réunies"),
            Chambre(signes: ["mixte", "mi"], court: "Cass., ch. mixte,", abrege: "ch. mixte", entier: "chambre mixte"),
            Chambre(signes: ["premiere chambre civile", "1re chambre civile", "civ1"], court: "Civ. 1re,", abrege: "civ. 1re", entier: "première chambre civile"),
            Chambre(signes: ["deuxieme chambre civile", "2e chambre civile", "civ2"], court: "Civ. 2e,", abrege: "civ. 2e", entier: "deuxième chambre civile"),
            Chambre(signes: ["troisieme chambre civile", "3e chambre civile", "civ3"], court: "Civ. 3e,", abrege: "civ. 3e", entier: "troisième chambre civile"),
            Chambre(signes: ["commerciale", "comm"], court: "Com.", abrege: "com.", entier: "chambre commerciale"),
            Chambre(signes: ["sociale", "soc"], court: "Soc.", abrege: "soc.", entier: "chambre sociale"),
            Chambre(signes: ["criminelle", "cr"], court: "Crim.", abrege: "crim.", entier: "chambre criminelle"),
            Chambre(signes: ["requetes"], court: "Req.", abrege: "req.", entier: "chambre des requêtes"),
            Chambre(signes: ["civile"], court: "Civ.", abrege: "civ.", entier: "chambre civile"),
        ]
        static func trouver(_ formation: String?) -> Chambre? {
            let f = (formation ?? "").lowercased().folding(options: .diacriticInsensitive, locale: Locale(identifier: "fr_FR"))
            // Les codes courts doivent correspondre exactement ; les libellés peuvent être plus longs.
            return toutes.first { $0.signes.contains { $0 == f || ($0.count > 4 && f.contains($0)) } }
        }
    }

    static let sigles = [
        "civ": "C. civ.", "cpc": "C. pr. civ.", "cpp": "C. pr. pén.", "cpce": "C. pr. exéc.", "ccp": "CCP", "com": "C. com.", "cp": "C. pén.", "trav": "C. trav.",
        "cpi": "CPI", "conso": "C. consom.", "assur": "C. assur.", "mut": "C. mut.", "css": "CSS", "cmf": "C. mon. fin.", "cgi": "CGI", "lpf": "LPF", "csp": "CSP",
        "cch": "CCH", "urb": "C. urb.", "env": "C. envir.", "route": "C. route", "cja": "CJA", "coj": "COJ", "crpa": "CRPA", "cgct": "CGCT", "cgppp": "CGPPP",
        "cgfp": "CGFP", "casf": "CASF", "ceseda": "CESEDA", "csi": "CSI", "cjpm": "CJPM", "rur": "C. rur.", "educ": "C. éduc.", "patr": "C. patr.",
        "transp": "C. transp.", "energ": "C. énergie", "sport": "C. sport", "elec": "C. élect.",
    ]
}

/// Blocs Notion déposés comme le ferait Notion lui-même dans un navigateur. Format interne, non documenté : il peut changer.
enum Notion {
    static let type = "text/_notion-blocks-v3-production"

    /// Un encadré si `e` est donné, une citation sinon.
    static func bloc(_ m: [Copie.Morceau], _ e: Copie.Encadre?) -> Data? {
        var format: [String: String] = [:]
        if let e {
            if !e.icone.isEmpty { format["page_icon"] = e.icone }
            if e.couleur != .aucune { format["block_color"] = e.couleur.rawValue }
        }
        let id = UUID().uuidString.lowercased(), parent = UUID().uuidString.lowercased(), espace = UUID().uuidString.lowercased(), auteur = UUID().uuidString.lowercased()
        let titre: [[Any]] = m.map { x in
            var styles: [[String]] = []
            if x.gras { styles.append(["b"]) }
            if x.italique { styles.append(["i"]) }
            if let l = x.lien { styles.append(["a", l]) }
            return styles.isEmpty ? [x.texte] : [x.texte, styles]
        }
        let maintenant = Int(Date().timeIntervalSince1970 * 1000)
        let bloc: [String: Any] = [
            "id": id, "space_id": espace, "version": 1, "type": e == nil ? "quote" : "callout", "properties": ["title": titre],
            "format": format,
            "created_time": maintenant, "last_edited_time": maintenant, "parent_id": parent, "parent_table": "block", "alive": true,
            "created_by_table": "notion_user", "created_by_id": auteur, "last_edited_by_table": "notion_user", "last_edited_by_id": auteur,
        ]
        let racine: [String: Any] = [
            "blocks": [["blockId": id, "blockSubtree": ["__version__": 3, "block": [id: ["value": bloc]]] as [String: Any]] as [String: Any]],
            "action": "copy", "wasContiguousSelection": true,
        ]
        guard let d = try? JSONSerialization.data(withJSONObject: racine) else { return nil }
        return conteneur([(type, String(decoding: d, as: UTF8.self))])
    }

    /// Conteneur des formats propres au web dans Chromium : taille, nombre d'entrées, puis des chaînes UTF-16 alignées sur 4 octets.
    static func conteneur(_ entrees: [(String, String)]) -> Data {
        var corps = Data()
        func entier(_ n: Int, _ d: inout Data) { withUnsafeBytes(of: UInt32(n).littleEndian) { d.append(contentsOf: $0) } }
        entier(entrees.count, &corps)
        for (cle, valeur) in entrees {
            for s in [cle, valeur] {
                let u = Array(s.utf16)
                entier(u.count, &corps)
                for x in u { corps.append(UInt8(x & 255)); corps.append(UInt8(x >> 8)) }
                while corps.count % 4 != 0 { corps.append(0) }
            }
        }
        var d = Data()
        entier(corps.count, &d)
        return d + corps
    }
}
