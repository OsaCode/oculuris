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

    var estArret: Bool { numero == nil }

    func reference(_ n: Copie.Niveau) -> String {
        if let numero {
            let base: String
            switch n {
            case .courte: base = "art. \(numero) \(Copie.sigles[code ?? ""] ?? nomCode ?? "")"
            case .abregee: base = "art. \(numero) \(nomCode ?? "")"
            case .entiere: base = "article \(numero) du \(nomCode ?? "")"
            }
            return ([base.trimmingCharacters(in: .whitespaces)] + [precision].compactMap { $0 }).joined(separator: ", ")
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
        var nom: String { ["courte": "Très abrégée (art. 1240 C. civ.)", "abregee": "Abrégée (art. 1240 Code civil)", "entiere": "En entier (article 1240 du Code civil)"][rawValue]! }
    }
    enum Place: String, CaseIterable {
        case fin, debut, dessous, aucune
        var nom: String { ["fin": "À la fin, entre parenthèses", "debut": "Au début, suivie de « : »", "dessous": "En dessous, après un tiret", "aucune": "Ne pas la mettre"][rawValue]! }
    }
    enum Format: String, CaseIterable {
        case simple, citation, encadre
        var nom: String { ["simple": "Texte simple", "citation": "Citation Notion", "encadre": "Encadré Notion (à l'essai)"][rawValue]! }
    }

    var niveau = Niveau.abregee
    var place = Place.fin
    var format = Format.simple
    var guillemets = false
    var gras = false
    var lien = false
    var publication = false

    static var reglages: Copie {
        get {
            let d = UserDefaults.standard
            func texte(_ c: String) -> String { d.string(forKey: "copie." + c) ?? "" }
            return Copie(niveau: Niveau(rawValue: texte("niveau")) ?? .abregee, place: Place(rawValue: texte("place")) ?? .fin, format: Format(rawValue: texte("format")) ?? .simple,
                         guillemets: d.bool(forKey: "copie.guillemets"), gras: d.bool(forKey: "copie.gras"), lien: d.bool(forKey: "copie.lien"), publication: d.bool(forKey: "copie.publication"))
        }
        set {
            let d = UserDefaults.standard
            for (c, v) in [("niveau", newValue.niveau.rawValue), ("place", newValue.place.rawValue), ("format", newValue.format.rawValue)] { d.set(v, forKey: "copie." + c) }
            for (c, v) in [("guillemets", newValue.guillemets), ("gras", newValue.gras), ("lien", newValue.lien), ("publication", newValue.publication)] { d.set(v, forKey: "copie." + c) }
        }
    }

    /// `texte` pour toutes les applications ; `html` seulement si le texte simple a besoin de gras ou d'un lien.
    func composer(_ c: Citation) -> (texte: String, html: String?) {
        var ref = c.reference(niveau)
        if publication, c.estArret, let p = c.publication { ref += ", " + p.prefix(1).lowercased() + p.dropFirst() }
        // Sans résumé, il reste au moins la référence, même si on a choisi de ne pas la mettre.
        let seule = c.texte.isEmpty
        if seule || place == .debut || place == .dessous { ref = ref.prefix(1).uppercased() + ref.dropFirst() }
        let corps = guillemets && !seule ? "« \(c.texte) »" : c.texte

        func assembler(_ texte: String, _ r: String) -> String {
            if seule { return r }
            switch place {
            case .fin: return "\(texte) (\(r))"
            case .debut: return "\(r) : \(texte)"
            case .dessous: return "\(texte)\n— \(r)"
            case .aucune: return texte
            }
        }

        if format == .simple {
            let brut = assembler(corps, ref)
            guard gras || (lien && c.lien != nil), seule || place != .aucune else { return (brut, nil) }
            var r = Self.echapper(ref)
            if lien, let l = c.lien { r = "<a href=\"\(Self.echapper(l))\">\(r)</a>" }
            if gras { r = "<b>\(r)</b>" }
            let html = assembler(Self.echapper(corps), r).components(separatedBy: "\n").filter { !$0.isEmpty }.map { "<p>\($0)</p>" }.joined()
            return (brut, "<meta charset=\"utf-8\">" + html)
        }

        // Notion lit le Markdown au collage.
        var r = ref
        if lien, let l = c.lien { r = "[\(r)](\(l))" }
        if gras { r = "**\(r)**" }
        let lignes = assembler(corps, r).components(separatedBy: "\n").filter { !$0.trimmingCharacters(in: .whitespaces).isEmpty }
        if format == .citation { return (lignes.map { "> " + $0 }.joined(separator: "\n"), nil) }
        return ("<aside>\n\(c.estArret ? "⚖️" : "📖") " + lignes.joined(separator: "\n\n") + "\n</aside>", nil)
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
