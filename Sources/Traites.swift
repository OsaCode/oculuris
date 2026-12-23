import Foundation
import PDFKit

struct ArticleTraite: Equatable {
    var num: String
    var titre = ""
    /// « ex-article 81 TCE »
    var note = ""
    var texte = ""
}

/// Traités européens et textes constitutionnels que la base LEGI ne contient pas.
struct Traite {
    var id: String
    var nom: String
    /// Écriture très abrégée, pour la copie.
    var sigle: String
    /// Numéro du dernier article : sert à vérifier que le découpage est complet.
    var dernier: Int

    static let tous = [
        Traite(id: "convedh", nom: "Convention européenne des droits de l'homme", sigle: "Conv. EDH", dernier: 59),
        Traite(id: "p1", nom: "Protocole n° 1 à la Convention européenne des droits de l'homme", sigle: "Prot. n° 1 Conv. EDH", dernier: 6),
        Traite(id: "p4", nom: "Protocole n° 4 à la Convention européenne des droits de l'homme", sigle: "Prot. n° 4 Conv. EDH", dernier: 7),
        Traite(id: "p6", nom: "Protocole n° 6 à la Convention européenne des droits de l'homme", sigle: "Prot. n° 6 Conv. EDH", dernier: 9),
        Traite(id: "p7", nom: "Protocole n° 7 à la Convention européenne des droits de l'homme", sigle: "Prot. n° 7 Conv. EDH", dernier: 10),
        Traite(id: "p12", nom: "Protocole n° 12 à la Convention européenne des droits de l'homme", sigle: "Prot. n° 12 Conv. EDH", dernier: 6),
        Traite(id: "p13", nom: "Protocole n° 13 à la Convention européenne des droits de l'homme", sigle: "Prot. n° 13 Conv. EDH", dernier: 8),
        Traite(id: "p16", nom: "Protocole n° 16 à la Convention européenne des droits de l'homme", sigle: "Prot. n° 16 Conv. EDH", dernier: 11),
        Traite(id: "tue", nom: "TUE", sigle: "TUE", dernier: 55),
        Traite(id: "tfue", nom: "TFUE", sigle: "TFUE", dernier: 358),
        Traite(id: "charte", nom: "Charte des droits fondamentaux de l'Union européenne", sigle: "Charte UE", dernier: 54),
        Traite(id: "const46", nom: "Constitution du 27 octobre 1946", sigle: "Const. 1946", dernier: 106),
        Traite(id: "ddhc", nom: "Déclaration des droits de l'homme et du citoyen de 1789", sigle: "DDHC", dernier: 17),
        Traite(id: "preambule46", nom: "Préambule de la Constitution du 27 octobre 1946", sigle: "Préambule 1946", dernier: 18),
    ]
    /// À part : cette Constitution vient d'abord de la source « Lois », qui en garde les versions antérieures.
    static let const58 = Traite(id: "const58", nom: "Constitution du 4 octobre 1958", sigle: "Const.", dernier: 89)
    static func trouver(_ code: String?) -> Traite? { tous.first { "traite:" + $0.id == code } }
    /// Pour les listes des réglages, à la suite des codes.
    static var codes: [CodeConnu] { tous.map { CodeConnu(id: "traite:" + $0.id, nom: $0.nom) } }

    /// Livrés avec Oculuris : courts, définitifs et toujours utiles hors connexion. Texte vérifié sur le site du Sénat.
    static let integres: [String: [String]] = ["ddhc": ddhc, "preambule46": preambule46]

    /// Page à ouvrir pour cet article.
    func page(_ num: String) -> (lien: URL?, nom: String) {
        let n = String(repeating: "0", count: max(0, 3 - num.count)) + num
        switch id {
        case "tfue": return (URL(string: "https://eur-lex.europa.eu/legal-content/FR/TXT/?uri=CELEX:12016E\(n)"), "Ouvrir sur EUR-Lex")
        case "tue": return (URL(string: "https://eur-lex.europa.eu/legal-content/FR/TXT/?uri=CELEX:12016M\(n)"), "Ouvrir sur EUR-Lex")
        case "charte": return (URL(string: "https://eur-lex.europa.eu/legal-content/FR/TXT/?uri=CELEX:12016P\(n)"), "Ouvrir sur EUR-Lex")
        case "const58": return (URL(string: BaseTraites.adresse1958), "Ouvrir au Conseil constitutionnel")
        case "const46": return (URL(string: BaseTraites.adresse1946), "Ouvrir au Conseil constitutionnel")
        case "ddhc": return (URL(string: "https://www.senat.fr/reglement/reglement\((Int(num) ?? 1) < 7 ? 125 : 126).html"), "Ouvrir au Sénat")
        case "preambule46": return (URL(string: "https://www.senat.fr/reglement/reglement127.html"), "Ouvrir au Sénat")
        default: return (URL(string: BaseTraites.adresseEDH), "Ouvrir le texte de la Cour")
        }
    }
}

/// Copie locale des traités, téléchargée sur les sites officiels et découpée en articles.
struct BaseTraites: SourceOfficielle {
    private static let racine = Reserve.habituelle.dossier.deletingLastPathComponent()
    static let habituelle = BaseTraites(dossier: racine.appendingPathComponent("Traités", isDirectory: true),
                                        source: "https://eur-lex.europa.eu/legal-content/FR/TXT/HTML/?uri=CELEX:", groupes: ["tue", "tfue", "charte", "convedh"], partie: .traites)
    /// Textes français, rangés à part des traités européens.
    static let constitution1958 = BaseTraites(dossier: racine.appendingPathComponent("Constitution de 1958", isDirectory: true), source: adresse1958, groupes: ["const58"], partie: .const58)
    static let constitution1946 = BaseTraites(dossier: racine.appendingPathComponent("Constitution de 1946", isDirectory: true), source: adresse1946, groupes: ["const46"], partie: .const46)
    static func pour(_ id: String) -> BaseTraites { ["const46": constitution1946, "const58": constitution1958][id] ?? habituelle }
    private static func contenu(_ groupe: String) -> [String] { groupe == "convedh" ? ["convedh", "p1", "p4", "p6", "p7", "p12", "p13", "p16"] : [groupe] }
    static let adresseEDH = "https://www.echr.coe.int/documents/d/echr/Convention_FRA"
    /// Texte du Bureau des traités, sans les protocoles additionnels.
    static let adresseSecours = "https://rm.coe.int/1680a2353e"
    static let adresse1958 = "https://www.conseil-constitutionnel.fr/le-bloc-de-constitutionnalite/texte-integral-de-la-constitution-du-4-octobre-1958-en-vigueur"
    static let adresse1946 = "https://www.conseil-constitutionnel.fr/les-constitutions-dans-l-histoire/constitution-de-1946-ive-republique"
    /// Oculuris se présente sous son nom : ces sites sont ouverts à la réutilisation.
    static let agent = "Oculuris (https://github.com/OsaCode/oculuris)"
    let dossier: URL
    let source: String
    /// Documents à télécharger ; celui de la Convention contient aussi ses protocoles.
    let groupes: [String]
    let partie: PartieLocale
    var nomFichier: String { "traites.sqlite" }
    var parties: Set<PartieLocale> { installee ? [partie] : [] }

    func article(_ traite: String, _ num: String) -> ArticleTraite? { articles(traite).first { $0.num == num } }
    func contient(_ traite: String) -> Bool { !articles(traite).isEmpty }

    private func articles(_ traite: String) -> [ArticleTraite] {
        guard installee, let db = try? Sqlite(fichier, creer: false) else { return [] }
        return (try? db.lignes("SELECT num,titre,note,texte FROM articles WHERE traite=?", [traite]) {
            ArticleTraite(num: $0.texte(0), titre: $0.texte(1), note: $0.texte(2), texte: $0.texte(3))
        }) ?? []
    }

    /// Ces textes changent très rarement : une vérification par mois suffit en arrière-plan.
    func actualiser(complete: Bool, voulues: Set<PartieLocale>, progres: @escaping (EtapeBase) -> Void) throws {
        // S'il manque un texte, on retente dès le lendemain, ou tout de suite à la demande.
        let manque = groupes.flatMap(Self.contenu).contains { !contient($0) }
        if let d = date, Date().timeIntervalSince(d) < (manque ? (complete ? 0 : 1) : complete ? 1 : 30) * 86_400 { return }
        try FileManager.default.createDirectory(at: dossier, withIntermediateDirectories: true)
        var tous: [(String, [ArticleTraite])] = [], echecs: [String] = []
        for (i, id) in groupes.enumerated() {
            try verifierAnnulation()
            progres(.misesAJour(faites: i, total: groupes.count))
            // Un site indisponible ne prive pas des autres textes ; la copie précédente de celui-ci est gardée.
            let attendus = Self.contenu(id)
            var lus: [(String, [ArticleTraite])] = []
            do {
                lus = try telechargerTraite(id)
                let absents = attendus.filter { a in !lus.contains { $0.0 == a } }
                if !absents.isEmpty { echecs.append("textes non découpés : " + absents.compactMap { Traite.trouver("traite:" + $0)?.sigle }.joined(separator: ", ")) }
            } catch { echecs.append(error.localizedDescription) }
            tous += lus
            for a in attendus where contient(a) && !lus.contains(where: { $0.0 == a }) { tous.append((a, articles(a))) }
        }
        try verifierAnnulation()
        guard !tous.isEmpty else { throw Erreur(echecs.joined(separator: " ; ")) }
        let neuve = dossier.appendingPathComponent("nouvelle-\(UUID().uuidString).sqlite")
        defer { try? FileManager.default.removeItem(at: neuve) }
        do {
            let db = try Sqlite(neuve, creer: true)
            try db.executer("CREATE TABLE articles(traite TEXT, num TEXT, titre TEXT, note TEXT, texte TEXT, PRIMARY KEY(traite,num)); CREATE TABLE infos(cle TEXT PRIMARY KEY, valeur TEXT); BEGIN;")
            for (id, l) in tous { for a in l { try db.modifier("INSERT INTO articles VALUES(?,?,?,?,?)", [.texte(id), .texte(a.num), .texte(a.titre), .texte(a.note), .texte(a.texte)]) } }
            let f = DateFormatter()
            f.calendar = Calendar(identifier: .gregorian)
            f.locale = Locale(identifier: "en_US_POSIX")
            f.timeZone = TimeZone(identifier: "Europe/Paris")
            f.dateFormat = "yyyyMMdd-HHmmss"
            try db.modifier("INSERT INTO infos VALUES('archive',?)", [.texte(f.string(from: Date()))])
            try db.executer("COMMIT")
        }
        if installee { try FileManager.default.removeItem(at: fichier) }
        try FileManager.default.moveItem(at: neuve, to: fichier)
        if !echecs.isEmpty { throw Erreur(echecs.joined(separator: " ; ")) }
    }

    private func telechargerTraite(_ id: String) throws -> [(String, [ArticleTraite])] {
        func lire(_ u: String) -> Data? {
            try? executer("/usr/bin/curl", ["-sSL", "--fail", "--retry", "2", "--max-time", "90", "-A", Self.agent, u])
        }
        let nom = Traite.trouver("traite:" + id)?.nom ?? id
        if id == "const58" {
            guard let d = lire(Self.adresse1958) else { throw Erreur("la Constitution de 1958 n'a pas pu être téléchargée") }
            guard let l = Self.decouper1958(Self.lignes(html: d)) else { throw Erreur("la Constitution de 1958 n'a pas pu être découpée en articles") }
            return [(id, l)]
        }
        guard let t = Traite.trouver("traite:" + id) else { return [] }
        switch id {
        case "convedh":
            let livret = lire(Self.adresseEDH).map(Self.lecturesPDF) ?? []
            var lu = Self.decouperEDH(livret: livret), secours: [String] = []
            if !lu.textes.contains(where: { $0.0 == "convedh" }) {
                secours = lire(Self.adresseSecours).map(Self.lecturesPDF) ?? []
                for x in secours where !lu.textes.contains(where: { $0.0 == "convedh" }) { lu = Self.decouperEDH(livret: livret, convention: x) }
            }
            guard !livret.isEmpty || !secours.isEmpty else { throw Erreur("la Convention européenne des droits de l'homme n'a pas pu être téléchargée") }
            // En cas d'échec, ce qui a été lu est gardé à côté de la base, pour comprendre pourquoi.
            let trace = dossier.appendingPathComponent("convention-lue.txt")
            if lu.manque == nil { try? FileManager.default.removeItem(at: trace) } else { try? (livret + secours).joined(separator: "\n\n########## LECTURE SUIVANTE ##########\n\n").write(to: trace, atomically: true, encoding: .utf8) }
            if lu.textes.isEmpty { throw Erreur("textes non découpés : \(lu.manque ?? "")") }
            return lu.textes
        case "const46":
            guard let d = lire(Self.adresse1946) else { throw Erreur("la Constitution de 1946 n'a pas pu être téléchargée") }
            guard let l = Self.decouper(Self.lignes(html: d), t) else { throw Erreur("la Constitution de 1946 n'a pas pu être découpée en articles") }
            return [(id, l)]
        default:
            let celex = ["tue": "12016M", "tfue": "12016E", "charte": "12016P"][id]!
            // L'Office des publications d'abord, prévu pour les programmes ; la page d'EUR-Lex s'il ne répond pas.
            let essais: [() -> [String]?] = [{ (try? OfficeUE.trouver([celex + "/TXT"], aujourdhui: aujourdhui()))?.values.first.flatMap { try? OfficeUE.lignes($0) } },
                                             { lire(source + celex + "/TXT").map(Self.lignes(html:)) }]
            for e in essais { if let x = e(), let l = Self.decouper(x, t) { return [(id, l)] } }
            throw Erreur("\(nom) : le site de l'Union européenne ne répond pas comme prévu, réessaie plus tard")
        }
    }

    // MARK: Découpage

    static func lignes(html: Data) -> [String] {
        var s = String(decoding: html, as: UTF8.self)
        for b in ["head", "script", "style", "nav", "aside", "footer"] { s = s.replacingOccurrences(of: "(?is)<\(b)[\\s>].*?</\(b)>", with: "\n", options: .regularExpression) }
        // Seules les balises séparent les lignes ; les retours du fichier ne comptent pas.
        s = s.replacingOccurrences(of: "\\s+", with: " ", options: .regularExpression)
        s = s.replacingOccurrences(of: "(?i)</(p|div|li|tr|td|h[1-6]|table)>|<br\\s*/?>|<hr[^>]*>|<(p|div|h[1-6]|li|td)(\\s[^>]*)?>", with: "\n", options: .regularExpression)
        s = s.replacingOccurrences(of: "&#(\\d+);", with: "\u{1}$1\u{2}", options: .regularExpression)
        s = texteBrut(s)
        let re = try! NSRegularExpression(pattern: "\u{1}(\\d+)\u{2}")
        for m in re.matches(in: s, range: NSRange(location: 0, length: (s as NSString).length)).reversed() {
            let c = UInt32((s as NSString).substring(with: m.range(at: 1))).flatMap(Unicode.Scalar.init).map(String.init) ?? ""
            s = (s as NSString).replacingCharacters(in: m.range, with: c)
        }
        return nettoyer(s.components(separatedBy: "\n"))
    }

    private static func nettoyer(_ l: [String]) -> [String] {
        l.map { $0.replacingOccurrences(of: "[\\s\u{a0}\u{202f}]+", with: " ", options: .regularExpression).trimmingCharacters(in: .whitespaces) }.filter { !$0.isEmpty }
    }

    private static func correspond(_ s: String, _ motif: String) -> [String]? {
        guard let m = try? NSRegularExpression(pattern: motif).firstMatch(in: s, range: NSRange(location: 0, length: (s as NSString).length)) else { return nil }
        return (0..<m.numberOfRanges).map { m.range(at: $0).location == NSNotFound ? "" : (s as NSString).substring(with: m.range(at: $0)) }
    }

    /// Coupe le document à chaque article premier : une page contient parfois un sommaire, des protocoles et des annexes numérotés aussi à partir de 1.
    private static func suites(_ lignes: [String], dernier: Int) -> [[Int: [String]]] {
        // Un intitulé (« TITRE II ») ou une fin de texte suspend la lecture jusqu'au prochain article.
        let coupure = "^(?:(?:PREMIÈRE|DEUXIÈME|TROISIÈME|QUATRIÈME|CINQUIÈME|SIXIÈME|SEPTIÈME) PARTIE|(?:TITRE|Titre) [IVXL]+\\b|(?:CHAPITRE|Chapitre|SECTION|Section|SOUS-SECTION|Sous-section) [\\dIVX]+\\b|PROTOCOLES?\\b|ANNEXES?\\b|DÉCLARATIONS?\\b|Protocole (?:additionnel|n[o°])|Loi constitutionnelle du |Inscription aux lettres d|En foi de quoi|EN FOI DE QUOI|Fait à )"
        var r: [[Int: [String]]] = [], actuel: Int?
        for l in lignes {
            var numero: Int?, reste = ""
            if let m = correspond(l, "^(?:Article|ARTICLE) (?:(premier|PREMIER|1er)|(\\d{1,3}))(?: ?\\( ?\\d+ ?\\))*(?:\\.? ?[-–—] ?(.*)|\\.)?$") {
                numero = m[1].isEmpty ? Int(m[2]) : 1
                reste = m[3]
            }
            if let n = numero {
                if n == 1 { r.append([:]) }
                actuel = nil
                if !r.isEmpty, n <= dernier, r[r.count - 1][n] == nil {
                    r[r.count - 1][n] = reste.isEmpty ? [] : [reste]
                    actuel = n
                }
            } else if correspond(l, coupure) != nil { actuel = nil } else if let n = actuel { r[r.count - 1][n]!.append(l) }
        }
        return r
    }

    private static func complete(_ s: [Int: [String]], _ dernier: Int) -> Bool { (1...dernier).allSatisfy { s[$0]?.isEmpty == false } }

    /// Renvoie nil si un seul article manque : mieux vaut une erreur qu'un traité incomplet.
    static func decouper(_ lignes: [String], _ t: Traite) -> [ArticleTraite]? {
        guard let s = suites(lignes, dernier: t.dernier).first(where: { complete($0, t.dernier) }) else { return nil }
        return (1...t.dernier).map { n in
            var l = s[n]!.filter { correspond($0, "^(?:C \\d+/\\d+|\\d+\\.\\d+\\.\\d{4}|FR|Journal officiel de l.Union européenne)$") == nil }
            var a = ArticleTraite(num: String(n))
            if let p = l.first, let m = correspond(p, "^\\((ex-articles? .*?)\\)(?: ?\\( ?\\d+ ?\\))*$") { a.note = m[1]; l.removeFirst() }
            // Dans la Charte, chaque article a un titre.
            if t.id == "charte", l.count > 1 { a.titre = l.removeFirst() }
            a.texte = recollerListes(l).joined(separator: "\n\n")
            return a
        }
    }

    /// « a) » et son texte sont dans deux cases d'un tableau.
    static func recollerListes(_ l: [String]) -> [String] {
        var p: [String] = [], attente = ""
        for x in l {
            if correspond(x, "^(?:\\(?(?:[a-z]{1,4}|\\d{1,3})(?: (?:bis|ter|quater|quinquies|sexies))?\\)|[—–•-]|\\d{1,3}(?: (?:bis|ter))?\\.)$") != nil { attente += x + " "; continue }
            p.append(attente + x)
            attente = ""
        }
        if !attente.isEmpty { p.append(attente) }
        return p
    }

    /// « ARTICLE 34-1. » : numéros composés, et trous laissés par les articles abrogés.
    static func decouper1958(_ lignes: [String]) -> [ArticleTraite]? {
        var r: [ArticleTraite] = [], textes: [[String]] = [], ouvert = false
        for l in lignes {
            if let m = correspond(l, "^(?:ARTICLE|Article) (PREMIER|premier|1er|\\d{1,2}(?:-\\d{1,2})?) ?\\.?$") {
                let num = m[1].first?.isNumber == true && m[1] != "1er" ? m[1] : "1"
                ouvert = !r.contains { $0.num == num }
                if ouvert { r.append(ArticleTraite(num: num)); textes.append([]) }
            } else if correspond(l, "^(?:Titre|TITRE) (?:premier|PREMIER|[IVX]+)\\b|^Inscription aux lettres d") != nil { ouvert = false } else if ouvert { textes[textes.count - 1].append(l) }
        }
        for i in r.indices { r[i].texte = textes[i].joined(separator: "\n\n") }
        // Un texte incomplet vaut moins qu'une erreur.
        guard r.count >= 90, !textes.contains(where: \.isEmpty), ["1", "11", "16", "34", "49", "55", "61-1", "66-1", "72-2", "88-1", "89"].allSatisfy({ n in r.contains { $0.num == n } }) else { return nil }
        return r
    }

    /// Lit une convention du Conseil de l'Europe. `livret` : « ARTICLE 6 » puis le titre dessous ; sinon « Article 6 – Droit à un procès équitable ».
    /// Chaque « article 1 » ouvre un nouveau texte : la Convention, puis ses protocoles.
    private static func suitesEDH(_ texte: String, livret: Bool) -> [[Int: [String]]] {
        var lignes: [String] = []
        for l in nettoyer(texte.components(separatedBy: .newlines)) {
            // « ARTICLE » et son numéro sont parfois lus séparément.
            if lignes.last == "ARTICLE", correspond(l, "^\\d{1,2}$") != nil { lignes[lignes.count - 1] += " " + l } else { lignes.append(l) }
        }
        let parasite = "^(?:\\d{1,3}(?: \\d{1,3})?|_{3,}|STC?E (?:n[°o] ?)?\\d+ [–-].*|\\d ?Texte amendé conformément.*|vigueur le 1er août 2021\\.?|\\*.*)$"
        let coupure = "^(?:TITRE [IVX]+\\b|Protocole (?:additionnel|n[°o])|PROTOCOLE|Fait à |EN FOI DE QUOI|En foi de quoi)"
        let entete = livret ? "^ARTICLE (\\d{1,2})(?:er)?(?: ?[–—:.-])?(?: (.+))?$" : "^Article (\\d{1,2}) ?[–—-] ?(.+?)(?: ?\\d)?$"
        var r: [[Int: [String]]] = [], actuel: Int?
        for l in lignes where correspond(l, parasite) == nil {
            if let m = correspond(l, entete), let n = Int(m[1]) {
                if n == 1 { r.append([:]) }
                actuel = nil
                if !r.isEmpty, r[r.count - 1][n] == nil {
                    r[r.count - 1][n] = m[2].isEmpty ? [] : [m[2]]
                    actuel = n
                }
            } else if correspond(l, coupure) != nil, actuel.flatMap({ r[r.count - 1][$0]?.last?.last }).map({ ".;»".contains($0) }) != false {
                // « Protocole additionnel » peut aussi commencer une ligne au milieu d'une phrase.
                actuel = nil
            } else if let n = actuel { r[r.count - 1][n]!.append(l) }
        }
        return r
    }

    private static func articlesEDH(_ s: [Int: [String]], _ dernier: Int) -> [ArticleTraite] {
        (1...dernier).map { n in
            var l = s[n]!, titre = ""
            // Le Protocole n° 16 n'a pas d'intitulés. Ailleurs, un titre peut tenir sur deux lignes : la seconde commence par une minuscule, ou reste très courte.
            if l.count > 1, correspond(l[0], "^\\d") == nil, !l[0].hasSuffix(".") {
                titre = l.removeFirst()
                while l.count > 1, let p = l.first, let c = p.first, correspond(p, "^(?:[a-z][.)]|\\d)") == nil, c.isLowercase || (p.count < 28 && !".:;,".contains(p.last!) && l[1].first?.isLowercase != true) { titre += " " + l.removeFirst() }
            }
            return ArticleTraite(num: String(n), titre: titre, texte: recoller(l).joined(separator: "\n\n"))
        }
    }

    /// Essaie chaque lecture du document et garde, pour chaque texte, la première qui est complète.
    static func decouperEDH(livret: [String], convention: String? = nil) -> (textes: [(String, [ArticleTraite])], manque: String?) {
        var r: [String: [ArticleTraite]] = [:], meilleur: [Int: [String]] = [:]
        // Mots de l'article 1 ou 2 qui identifient chaque texte.
        func quel(_ s: [Int: [String]]) -> String? {
            let un = (s[1] ?? []).prefix(8).joined(separator: " ").lowercased()
            if un.contains("respecter les droits de l") { return "convedh" }
            if un.contains("protection de la propriété") { return "p1" }
            if un.contains("emprisonnement pour dette") { return "p4" }
            if un.contains("expulsion d") { return "p7" }
            if un.contains("interdiction générale de la discrimination") { return "p12" }
            if un.contains("hautes juridictions") { return "p16" }
            // Les Protocoles n° 6 et n° 13 commencent de la même façon : seul le n° 6 réserve le temps de guerre.
            if un.contains("abolition de la peine de mort") { return (s[2] ?? []).joined(separator: " ").lowercased().contains("temps de guerre") ? "p6" : "p13" }
            return nil
        }
        let lectures = livret.map { ($0, true) } + [convention].compactMap { $0 }.map { ($0, false) }
        for (texte, estLivret) in lectures {
            for s in suitesEDH(texte, livret: estLivret) {
                guard let id = quel(s), let t = Traite.trouver("traite:" + id) else { continue }
                if id == "convedh", s.count > meilleur.count { meilleur = s }
                guard r[id] == nil, complete(s, t.dernier) else { continue }
                let l = articlesEDH(s, t.dernier)
                // Repères sûrs : si l'un manque, c'est que la mise en page a changé.
                if id == "convedh", !l[5].titre.lowercased().contains("procès équitable") || !l[7].titre.lowercased().contains("vie privée") { continue }
                r[id] = l
            }
        }
        let ids = ["convedh", "p1", "p4", "p6", "p7", "p12", "p13", "p16"], absents = ids.filter { r[$0] == nil }
        var manque: String?
        if !absents.isEmpty {
            manque = absents.compactMap { a in Traite.trouver("traite:" + a)?.sigle }.joined(separator: ", ")
            if absents.contains("convedh") { manque! += meilleur.isEmpty ? " (aucun article reconnu)" : " (articles illisibles : " + (1...59).filter { meilleur[$0]?.isEmpty != false }.prefix(6).map(String.init).joined(separator: ", ") + ")" }
        }
        return (ids.compactMap { id in r[id].map { (id, $0) } }, manque)
    }

    /// Un PDF coupe chaque ligne : on recolle celles d'un même paragraphe.
    private static func recoller(_ l: [String]) -> [String] {
        let traits = ["celui", "celle", "ceux", "celles", "peut", "lui", "elle", "même", "au", "non", "ci", "est", "vis", "doit", "sous", "contre"]
        var r: [String] = []
        for x in l {
            let nouveau = correspond(x, "^(?:\\d{1,2}\\.|[a-z][.)]|[ivx]+[.)]) ?") != nil
            guard let d = r.last, !nouveau, d.last.map({ !".;:".contains($0) }) == true else { r.append(x); continue }
            if d.hasSuffix("-"), x.first?.isLowercase == true {
                let mot = d.dropLast().split(whereSeparator: { !$0.isLetter }).last.map { $0.lowercased() } ?? ""
                r[r.count - 1] = (traits.contains(mot) ? d : String(d.dropLast())) + x
            } else { r[r.count - 1] = d + " " + x }
        }
        return r
    }

    /// Trois lectures du même PDF : dans l'ordre du fichier, par demi-page (le livret est composé par doubles pages), et ligne par ligne de haut en bas.
    static func lecturesPDF(_ d: Data) -> [String] {
        guard let pdf = PDFDocument(data: d) else { return [] }
        var ordre: [String] = [], moities: [String] = [], positions: [String] = []
        for i in 0..<pdf.pageCount {
            guard let page = pdf.page(at: i) else { continue }
            ordre.append(page.string ?? "")
            let b = page.bounds(for: .cropBox)
            let zones = b.width > b.height ? [CGRect(x: b.minX, y: b.minY, width: b.width / 2, height: b.height), CGRect(x: b.midX, y: b.minY, width: b.width / 2, height: b.height)] : [b]
            for z in zones {
                guard let choix = page.selection(for: z) else { continue }
                moities.append(choix.string ?? "")
                let l = choix.selectionsByLine().map { (texte: $0.string ?? "", cadre: $0.bounds(for: page)) }
                positions += l.sorted { $0.cadre.midY > $1.cadre.midY }.map(\.texte)
            }
        }
        return [ordre, moities, positions].map { $0.joined(separator: "\n") }
    }
}

private let ddhc = [
    "Les hommes naissent et demeurent libres et égaux en droits. Les distinctions sociales ne peuvent être fondées que sur l'utilité commune.",
    "Le but de toute association politique est la conservation des droits naturels et imprescriptibles de l'Homme. Ces droits sont la liberté, la propriété, la sûreté et la résistance à l'oppression.",
    "Le principe de toute Souveraineté réside essentiellement dans la Nation. Nul corps, nul individu ne peut exercer d'autorité qui n'en émane expressément.",
    "La liberté consiste à pouvoir faire tout ce qui ne nuit pas à autrui : ainsi, l'exercice des droits naturels de chaque homme n'a de bornes que celles qui assurent aux autres Membres de la Société la jouissance de ces mêmes droits. Ces bornes ne peuvent être déterminées que par la Loi.",
    "La Loi n'a le droit de défendre que les actions nuisibles à la Société. Tout ce qui n'est pas défendu par la Loi ne peut être empêché, et nul ne peut être contraint à faire ce qu'elle n'ordonne pas.",
    "La Loi est l'expression de la volonté générale. Tous les Citoyens ont droit de concourir personnellement, ou par leurs Représentants, à sa formation. Elle doit être la même pour tous, soit qu'elle protège, soit qu'elle punisse. Tous les Citoyens étant égaux à ses yeux, sont également admissibles à toutes dignités, places et emplois publics, selon leur capacité, et sans autre distinction que celle de leurs vertus et de leurs talents.",
    "Nul homme ne peut être accusé, arrêté, ni détenu que dans les cas déterminés par la Loi, et selon les formes qu'elle a prescrites. Ceux qui sollicitent, expédient, exécutent ou font exécuter des ordres arbitraires, doivent être punis ; mais tout Citoyen appelé ou saisi en vertu de la Loi doit obéir à l'instant : il se rend coupable par la résistance.",
    "La Loi ne doit établir que des peines strictement et évidemment nécessaires, et nul ne peut être puni qu'en vertu d'une Loi établie et promulguée antérieurement au délit, et légalement appliquée.",
    "Tout homme étant présumé innocent jusqu'à ce qu'il ait été déclaré coupable, s'il est jugé indispensable de l'arrêter, toute rigueur qui ne serait pas nécessaire pour s'assurer de sa personne doit être sévèrement réprimée par la Loi.",
    "Nul ne doit être inquiété pour ses opinions, même religieuses, pourvu que leur manifestation ne trouble pas l'ordre public établi par la Loi.",
    "La libre communication des pensées et des opinions est un des droits les plus précieux de l'Homme : tout Citoyen peut donc parler, écrire, imprimer librement, sauf à répondre de l'abus de cette liberté dans les cas déterminés par la Loi.",
    "La garantie des droits de l'Homme et du Citoyen nécessite une force publique : cette force est donc instituée pour l'avantage de tous, et non pour l'utilité particulière de ceux auxquels elle est confiée.",
    "Pour l'entretien de la force publique, et pour les dépenses d'administration, une contribution commune est indispensable : elle doit être également répartie entre tous les citoyens, en raison de leurs facultés.",
    "Tous les Citoyens ont le droit de constater, par eux-mêmes ou par leurs représentants, la nécessité de la contribution publique, de la consentir librement, d'en suivre l'emploi et d'en déterminer la quotité, l'assiette, le recouvrement et la durée.",
    "La Société a le droit de demander compte à tout Agent public de son administration.",
    "Toute Société dans laquelle la garantie des Droits n'est pas assurée, ni la séparation des Pouvoirs déterminée, n'a point de Constitution.",
    "La propriété étant un droit inviolable et sacré, nul ne peut en être privé, si ce n'est lorsque la nécessité publique, légalement constatée, l'exige évidemment, et sous la condition d'une juste et préalable indemnité.",
]

private let preambule46 = [
    "Au lendemain de la victoire remportée par les peuples libres sur les régimes qui ont tenté d'asservir et de dégrader la personne humaine, le peuple français proclame à nouveau que tout être humain, sans distinction de race, de religion ni de croyance, possède des droits inaliénables et sacrés. Il réaffirme solennellement les droits et libertés de l'homme et du citoyen consacrés par la Déclaration des droits de 1789 et les principes fondamentaux reconnus par les lois de la République.",
    "Il proclame, en outre, comme particulièrement nécessaires à notre temps, les principes politiques, économiques et sociaux ci-après :",
    "La loi garantit à la femme, dans tous les domaines, des droits égaux à ceux de l'homme.",
    "Tout homme persécuté en raison de son action en faveur de la liberté a droit d'asile sur les territoires de la République.",
    "Chacun a le devoir de travailler et le droit d'obtenir un emploi. Nul ne peut être lésé, dans son travail ou son emploi, en raison de ses origines, de ses opinions ou de ses croyances.",
    "Tout homme peut défendre ses droits et ses intérêts par l'action syndicale et adhérer au syndicat de son choix.",
    "Le droit de grève s'exerce dans le cadre des lois qui le réglementent.",
    "Tout travailleur participe, par l'intermédiaire de ses délégués, à la détermination collective des conditions de travail ainsi qu'à la gestion des entreprises.",
    "Tout bien, toute entreprise, dont l'exploitation a ou acquiert les caractères d'un service public national ou d'un monopole de fait, doit devenir la propriété de la collectivité.",
    "La Nation assure à l'individu et à la famille les conditions nécessaires à leur développement.",
    "Elle garantit à tous, notamment à l'enfant, à la mère et aux vieux travailleurs, la protection de la santé, la sécurité matérielle, le repos et les loisirs. Tout être humain qui, en raison de son âge, de son état physique ou mental, de la situation économique, se trouve dans l'incapacité de travailler a le droit d'obtenir de la collectivité des moyens convenables d'existence.",
    "La Nation proclame la solidarité et l'égalité de tous les Français devant les charges qui résultent des calamités nationales.",
    "La Nation garantit l'égal accès de l'enfant et de l'adulte à l'instruction, à la formation professionnelle et à la culture. L'organisation de l'enseignement public gratuit et laïque à tous les degrés est un devoir de l'État.",
    "La République française, fidèle à ses traditions, se conforme aux règles du droit public international. Elle n'entreprendra aucune guerre dans des vues de conquête et n'emploiera jamais ses forces contre la liberté d'aucun peuple.",
    "Sous réserve de réciprocité, la France consent aux limitations de souveraineté nécessaires à l'organisation et à la défense de la paix.",
    "La France forme avec les peuples d'outre-mer une Union fondée sur l'égalité des droits et des devoirs, sans distinction de race ni de religion.",
    "L'Union française est composée de nations et de peuples qui mettent en commun ou coordonnent leurs ressources et leurs efforts pour développer leurs civilisations respectives, accroître leur bien-être et assurer leur sécurité.",
    "Fidèle à sa mission traditionnelle, la France entend conduire les peuples dont elle a pris la charge à la liberté de s'administrer eux-mêmes et de gérer démocratiquement leurs propres affaires ; écartant tout système de colonisation fondé sur l'arbitraire, elle garantit à tous l'égal accès aux fonctions publiques et l'exercice individuel ou collectif des droits et libertés proclamés ou confirmés ci-dessus.",
]
