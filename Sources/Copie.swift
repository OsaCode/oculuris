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
    /// « CE », « TC », « CAA », « CC », « CJUE », « TUE » ou « CEDH » ; rien pour la Cour de cassation.
    var juridiction: String?
    /// « Couderc c. France » : un arrêt européen se cite avec son nom.
    var parties: String?
    var ville: String?

    var estArret: Bool { numero == nil }

    /// `perso` : remplacements choisis par l'utilisateur, par identifiant d'élément ; ils l'emportent sur les abréviations du niveau.
    func reference(_ n: Copie.Niveau, _ perso: [String: String] = [:]) -> String {
        func e(_ id: String, _ defaut: String) -> String { perso[id] ?? defaut }
        let no = e("numero", "n°")
        if let numero {
            let mot = e("article", n == .entiere ? (numero.contains(" à ") || numero.hasSuffix(" et suivants") ? "articles" : "article") : "art.")
            let base: String
            // « article 37 de la loi n° … », « art. 37 L. n° … »
            if let t = Traite.trouver(code) {
                let alinea = t.id == "preambule46", nom = e("code:" + (code ?? ""), n == .courte ? t.sigle : t.nom)
                // « du TFUE », « de la Charte » : l'article suit le nom d'origine, même remplacé.
                let lien = ["Convention", "Charte", "Déclaration", "Constitution"].contains { t.nom.hasPrefix($0) } ? "de la " : "du "
                base = "\(alinea ? (n == .entiere ? (numero.contains(" à ") ? "alinéas" : "alinéa") : "al.") : mot) \(numero) " + (n == .entiere ? lien : "") + nom
            } else if let nom = nomCode, code?.hasPrefix("ue:") == true {
                // « règlement (UE) 2016/679 (RGPD) » ; en très abrégé, « RGPD » ou « règl. (UE) 2016/679 »
                let surnom = nom.hasSuffix(")") ? nom.range(of: " (", options: .backwards).map { String(nom[$0.upperBound...].dropLast()) } : nil
                let sigle = surnom.flatMap { s in s.contains(" ") && !["Rome", "Bruxelles", "NIS", "DSP", "MIF", "Data"].contains { s.hasPrefix($0) } || s.first?.isLowercase == true ? nil : s }
                let court = sigle ?? nom.replacingOccurrences(of: "règlement", with: "règl.").replacingOccurrences(of: "directive", with: "dir.").replacingOccurrences(of: "décision-cadre", with: "déc.-cadre")
                    .replacingOccurrences(of: surnom.map { " (\($0))" } ?? "\u{0}", with: "")
                base = "\(mot) \(numero) " + (n == .entiere ? (nom.hasPrefix("règlement") ? "du " : "de la ") : "") + (n == .courte ? court : nom.replacingOccurrences(of: " n° ", with: " \(no) "))
            } else if let nom = nomCode, let type = ["loi", "ordonnance", "décret", "Constitution"].first(where: { nom.hasPrefix($0) }) {
                let bref = ["loi": "L.", "ordonnance": "Ord.", "décret": "Décr.", "Constitution": "Const."][type]!
                let choisi = perso[type.folding(options: [.diacriticInsensitive, .caseInsensitive], locale: nil).lowercased()]
                let suite = nom.dropFirst(type.count).replacingOccurrences(of: " n° ", with: " \(no) ")
                let texte = type == "Constitution" && choisi != nil ? choisi! : (choisi ?? (n == .courte ? bref : type)) + suite
                let lien = ["ordonnance": "de l'", "décret": "du "][type] ?? "de la "
                base = "\(mot) \(numero) " + (n == .entiere ? lien : "") + texte
            } else {
                let nom = e("code:" + (code ?? ""), n == .courte ? Copie.sigles[code ?? ""] ?? nomCode ?? "" : nomCode ?? "")
                base = "\(mot) \(numero) " + (n == .entiere ? "du " : "") + nom
            }
            return ([base.trimmingCharacters(in: .whitespaces)] + [precision].compactMap { $0 }).joined(separator: ", ")
        }
        let p = pourvoi.map { "\(no) \($0)" }
        if let j = juridiction, ["CJUE", "TUE", "CEDH"].contains(j) {
            // « CJUE, 26 mars 2015, C More Entertainment AB contre Linus Sandberg, aff. C-279/13 », « CEDH, gr. ch., 10 nov. 2015, Couderc c. France, n° 40454/07 »
            // Avant le traité de Lisbonne, la Cour s'appelait CJCE et son Tribunal, TPICE.
            let ancienne = (date ?? "9") < "2009-12-01", sigle = ["CJUE": ancienne ? "CJCE" : "CJUE", "TUE": ancienne ? "TPICE" : "Trib. UE"][j] ?? j
            let entier = (ancienne ? ["CJUE": "Cour de justice des Communautés européennes", "TUE": "Tribunal de première instance des Communautés européennes"][j] : nil) ?? Reference.juridictions[j]
            let f = formation.flatMap { $0.lowercased().contains("grande") ? (n == .entiere ? "grande chambre" : "gr. ch.") : nil }
            let jointes = pourvoi.map { p in [" et ", " à ", ", "].contains { p.contains($0) } } ?? false
            let num = pourvoi.map { j == "CEDH" ? "\(no) \($0)" : (n == .entiere ? (jointes ? "affaires jointes" : "affaire") : (jointes ? "aff. jtes" : "aff.")) + " \($0)" }
            return [e(j, n == .entiere ? entier ?? j : sigle), n == .courte ? nil : f, date.flatMap { Copie.jour($0, court: n != .entiere) }, n == .courte ? nil : parties, num].compactMap { $0 }.joined(separator: ", ")
        }
        if let j = juridiction {
            // « CE, ass., 30 oct. 2009, n° 298348 » ou « Conseil d'État, assemblée, 30 octobre 2009, n° 298348 »
            let sigle = ["CC": "Cons. const.", "TC": "T. confl."][j] ?? j
            let tete = e(j, n == .entiere ? Reference.juridictions[j] ?? j : sigle) + (ville.map { (n == .entiere ? " de " : " ") + $0 } ?? "")
            // Une formation remplacée l'est avec sa juridiction : « CE Ass. » s'affiche tel quel.
            let choisie = formation.flatMap { ["Assemblée": perso["assemblee"], "Section": perso["section"]][$0] ?? nil }
            let f = choisie != nil ? nil : formation.flatMap { ["Assemblée": n == .entiere ? "assemblée" : "ass.", "Section": n == .entiere ? "section" : "sect."][$0] }
            return ([choisie ?? tete, f, date.flatMap { Copie.jour($0, court: n != .entiere) }, p].compactMap { $0 }).joined(separator: ", ")
        }
        let chambre = Copie.Chambre.trouver(formation)
        let cass = e("cass", n == .entiere ? "Cour de cassation" : "Cass.")
        // Ce que l'utilisateur écrit pour une formation remplace tout ce qui précède la date, « Cass. » compris.
        let choisie = chambre.flatMap { perso["ch:" + $0.abrege] }
        switch n {
        case .courte:
            // Usage des éditeurs : « Com. 8 mars 2017, n° 15-22.987 »
            var nom = chambre?.court ?? "Cass."
            if let c = choisie { nom = c + (nom.hasSuffix(",") ? "," : "") } else if nom.hasPrefix("Cass.") { nom = cass + nom.dropFirst(5) }
            let tete = [nom, date.flatMap { Copie.jour($0, court: true) }].compactMap { $0 }.joined(separator: " ").trimmingCharacters(in: CharacterSet(charactersIn: ", "))
            return [tete, p].compactMap { $0 }.joined(separator: ", ")
        case .abregee:
            return ([choisie ?? [cass, chambre?.abrege].compactMap { $0 }.joined(separator: " ")] + [date.flatMap { Copie.jour($0, court: true) }, p].compactMap { $0 }).joined(separator: ", ")
        case .entiere:
            return ((choisie.map { [$0] } ?? [cass, chambre?.entier].compactMap { $0 }) + [date.flatMap { Copie.jour($0, court: false) }, p].compactMap { $0 }).joined(separator: ", ")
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

    /// Un morceau de référence que l'utilisateur peut écrire à sa façon.
    struct Element: Equatable {
        var id: String
        var nom: String
    }
    struct Remplacement: Codable, Equatable {
        var element: String
        var texte: String
    }

    static func elements(arret: Bool, codes: [CodeConnu]) -> [Element] {
        if !arret {
            return [Element(id: "article", nom: "Le mot « article »"), Element(id: "constitution", nom: "Constitution"), Element(id: "loi", nom: "Le mot « loi »"),
                    Element(id: "ordonnance", nom: "Le mot « ordonnance »"), Element(id: "decret", nom: "Le mot « décret »"), Element(id: "numero", nom: "Le signe « n° »")]
                + codes.map { Element(id: "code:" + $0.id, nom: $0.nom) }
        }
        return [Element(id: "cass", nom: "Cour de cassation")]
            + Chambre.toutes.map { Element(id: "ch:" + $0.abrege, nom: $0.entier.prefix(1).uppercased() + $0.entier.dropFirst()) }
            + ["CC", "CE", "TC", "CAA", "CJUE", "TUE", "CEDH"].map { Element(id: $0, nom: Reference.juridictions[$0] ?? $0) }
            + [Element(id: "assemblee", nom: "Assemblée (Conseil d'État)"), Element(id: "section", nom: "Section (Conseil d'État)"), Element(id: "numero", nom: "Le signe « n° »")]
    }

    /// Ce qui s'affiche pour cet élément sans remplacement : point de départ proposé dans le champ.
    static func usage(_ element: String, _ n: Niveau, codes: [CodeConnu]) -> String {
        let entier = n == .entiere, court = n == .courte
        if element.hasPrefix("code:") {
            let id = String(element.dropFirst(5)), nom = codes.first { $0.id == id }?.nom ?? ""
            return court ? Traite.trouver(id)?.sigle ?? sigles[id] ?? nom : nom
        }
        if let c = Chambre.toutes.first(where: { "ch:" + $0.abrege == element }) {
            return court ? c.court.trimmingCharacters(in: CharacterSet(charactersIn: ",")) : entier ? "Cour de cassation, " + c.entier : "Cass. " + c.abrege
        }
        switch element {
        case "article": return entier ? "article" : "art."
        case "constitution": return (court ? "Const." : "Constitution") + " du 4 octobre 1958"
        case "loi": return court ? "L." : "loi"
        case "ordonnance": return court ? "Ord." : "ordonnance"
        case "decret": return court ? "Décr." : "décret"
        case "numero": return "n°"
        case "cass": return entier ? "Cour de cassation" : "Cass."
        case "assemblee": return entier ? "Conseil d'État, assemblée" : "CE, ass."
        case "section": return entier ? "Conseil d'État, section" : "CE, sect."
        default: return entier ? Reference.juridictions[element] ?? element : ["CC": "Cons. const.", "TC": "T. confl.", "TUE": "Trib. UE"][element] ?? element
        }
    }

    /// Une référence qui contient cet élément, pour l'aperçu des réglages.
    static func exemple(_ element: String?, arret: Bool, codes: [CodeConnu]) -> Citation {
        let e = element ?? ""
        if !arret {
            let texte = "Une servitude est une charge imposée sur un héritage pour l'usage et l'utilité d'un héritage appartenant à un autre propriétaire."
            var c = Citation(texte: texte, lien: "https://www.legifrance.gouv.fr/…", numero: "637", code: "civ", nomCode: "Code civil")
            switch e {
            case "constitution": (c.texte, c.numero, c.nomCode) = ("Texte de l'article…", "55", "Constitution du 4 octobre 1958")
            case "loi", "numero": (c.texte, c.numero, c.nomCode) = ("Texte de l'article…", "37", "loi n° 91-647 du 10 juillet 1991")
            case "ordonnance": (c.texte, c.numero, c.nomCode) = ("Texte de l'article…", "9", "ordonnance n° 2016-131 du 10 février 2016")
            case "decret": (c.texte, c.numero, c.nomCode) = ("Texte de l'article…", "12", "décret n° 67-223 du 17 mars 1967")
            default:
                if e.hasPrefix("code:"), e != "code:civ", let k = codes.first(where: { "code:" + $0.id == e }) { (c.texte, c.numero, c.code, c.nomCode) = ("Texte de l'article…", Traite.trouver(k.id) == nil ? "L. 111-1" : "6", k.id, k.nom) }
            }
            return c
        }
        var c = Citation(texte: "Résumé de la décision…", lien: "https://www.legifrance.gouv.fr/…", formation: "Assemblée plénière", date: "2006-10-06", pourvoi: "05-13.255", publication: "Publié au Bulletin")
        if let ch = Chambre.toutes.first(where: { "ch:" + $0.abrege == e }), ch.abrege != "ass. plén." { (c.formation, c.date, c.pourvoi) = (ch.entier, "2017-03-08", "15-22.987") }
        if e == "CE" || e == "assemblee" || e == "section" {
            c = Citation(texte: c.texte, lien: c.lien, formation: e == "section" ? "Section" : "Assemblée", date: "1989-10-20", pourvoi: "108243", publication: "Publié au recueil Lebon", juridiction: "CE")
        }
        if e == "CJUE" || e == "TUE" || e == "CEDH" {
            let x = ["CJUE": ("2015-03-26", "C-279/13", "C More Entertainment"), "TUE": ("2014-12-17", "T-201/11", "Si.mobil contre Commission"), "CEDH": ("2015-11-10", "40454/07", "Couderc c. France")][e]!
            c = Citation(texte: "Dispositif de l'arrêt…", lien: e == "CEDH" ? "https://hudoc.echr.coe.int/…" : "https://eur-lex.europa.eu/…", date: x.0, pourvoi: x.1, juridiction: e, parties: x.2)
        }
        if e == "TC" || e == "CC" || e == "CAA" {
            c = Citation(texte: c.texte, lien: c.lien, date: e == "CC" ? "1971-07-16" : "2003-07-07", pourvoi: ["CC": "71-44 DC", "TC": "3350", "CAA": "01PA03752"][e], juridiction: e, ville: e == "CAA" ? "Paris" : nil)
        }
        return c
    }

    var personnalise = false
    var remplacements: [Remplacement] = []
    /// Remplacements en vigueur ; une ligne laissée vide ne change rien.
    private var perso: [String: String] {
        guard personnalise else { return [:] }
        return Dictionary(remplacements.compactMap { r in
            // La virgule avant la date est ajoutée toute seule.
            let t = r.texte.trimmingCharacters(in: CharacterSet(charactersIn: " ,"))
            return t.isEmpty ? nil : (r.element, t)
        }, uniquingKeysWith: { _, b in b })
    }
    func reference(_ c: Citation) -> String { c.reference(niveau, perso) }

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
        let remplacements = d.data(forKey: prefixe + "remplacements").flatMap { try? JSONDecoder().decode([Remplacement].self, from: $0) } ?? []
        return Copie(personnalise: d.bool(forKey: prefixe + "personnalise"), remplacements: remplacements, encadre: Encadre(icone: d.string(forKey: prefixe + "icone") ?? (arret ? "⚖️" : "📖"), couleur: Couleur(rawValue: texte("couleur")) ?? .gris),
                     niveau: Niveau(rawValue: texte("niveau")) ?? .abregee, place: Place(rawValue: texte("place")) ?? .fin, format: Format(rawValue: texte("format")) ?? .simple,
                     guillemets: coche("guillemets"), italique: coche("italique"), gras: coche("gras"), lien: coche("lien"), publication: coche("publication"))
    }

    func enregistrer(arret: Bool) {
        let d = UserDefaults.standard, prefixe = arret ? "copie.arret." : "copie.article."
        for (c, v) in [("niveau", niveau.rawValue), ("place", place.rawValue), ("format", format.rawValue), ("icone", encadre.icone), ("couleur", encadre.couleur.rawValue)] {
            d.set(v, forKey: prefixe + c)
        }
        d.set(personnalise, forKey: prefixe + "personnalise")
        d.set(try? JSONEncoder().encode(remplacements), forKey: prefixe + "remplacements")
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
        var ref = reference(c)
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
            guard m.contains(where: \.enrichi) || brut.contains("\t") else { return Depot(texte: brut) }
            let html = Self.rendre(m) { t, x in
                var h = Self.echapper(t)
                if let l = x.lien { h = "<a href=\"\(Self.echapper(l))\">\(h)</a>" }
                if x.italique { h = "<i>\(h)</i>" }
                return x.gras ? "<b>\(h)</b>" : h
            }
            var corps = ""
            for p in Tableaux.parties(html.joined(separator: "\n")) {
                if p.tableau { corps += Tableaux.html(p.lignes) } else { for l in p.lignes { corps += "<p>\(l)</p>" } }
            }
            return Depot(texte: brut, html: "<meta charset=\"utf-8\">" + corps)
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
        let citation = markdown.map { "> " + Tableaux.enLigne($0) }.joined(separator: "  \n")
        // Le bloc Notion garde les alinéas dans une seule citation ; s'il était refusé, il resterait le Markdown.
        return Depot(texte: citation, notion: Notion.bloc(m, format == .encadre ? encadre : nil))
    }

    /// Applique `f` à chaque bout, sans jamais faire courir une balise d'un paragraphe à l'autre.
    private static func rendre(_ m: [Morceau], _ f: (String, Morceau) -> String) -> [String] {
        m.map { x in x.texte.components(separatedBy: "\n").map { ligne in
            // Case par case : une balise ne peut pas courir sur deux cases.
            ligne.components(separatedBy: "\t").map { $0.isEmpty ? "" : f($0, x) }.joined(separator: "\t")
        }.joined(separator: "\n") }.joined()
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
        "cpi": "CPI", "conso": "C. consom.", "assur": "C. assur.", "mut": "C. mut.", "css": "CSS", "cmf": "C. mon. fin.", "cgi": "CGI", "lpf": "LPF", "cibs": "CIBS", "defense": "C. défense", "douanes": "C. douanes", "expro": "C. expr.", "forest": "C. for.",
        "cjf": "CJF", "cjm": "CJM", "minier": "C. minier", "penit": "C. pénit.", "cpcmr": "C. pens. retr.", "cpmivg": "C. pens. mil.", "postes": "CPCE", "rech": "C. rech.",
        "servnat": "C. serv. nat.", "tour": "C. tourisme", "voirie": "C. voirie routière", "artis": "C. artisanat", "avia": "C. aviation", "cine": "CCIA", "legion": "C. légion d'honneur",
        "ports": "C. ports mar.", "dometat": "C. dom. État", "domfluv": "C. dom. publ. fluv.", "marins": "C. pens. retr. marins", "instmon": "C. inst. mon.", "archi": "C. déont. arch.",
        "cfas": "CFAS", "cdpmm": "CDPMM", "commnc": "C. communes Nouvelle-Calédonie", "communes": "C. communes", "travmar": "C. trav. mar.",
        "csp": "CSP",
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
            let texte = Tableaux.enLigne(x.texte)
            var styles: [[String]] = []
            if x.gras { styles.append(["b"]) }
            if x.italique { styles.append(["i"]) }
            if let l = x.lien { styles.append(["a", l]) }
            return styles.isEmpty ? [texte] : [texte, styles]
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
