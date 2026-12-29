import Foundation

/// Un arrêt de la Cour de justice de l'Union, de son Tribunal ou de la Cour européenne des droits de l'homme.
struct ArretEurope {
    /// Numéro CELEX (« 62013CJ0279 ») ou identifiant HUDOC (« 001-158855 »).
    var id: String
    /// « CJUE », « TUE » ou « CEDH »
    var juge: String
    var formation: String
    /// « C-279/13 », « C-397/01 à C-403/01 », « 40454/07 »
    var num: String
    var date: String
    var parties: String
    var objet: String
    /// Faux si l'arrêt n'a pas de texte français.
    var francais: Bool
    /// Tous les numéros sous lesquels on peut le chercher.
    var cles: [String] = []

    var nomJuge: String {
        if juge == "CEDH" { return "Cour européenne des droits de l'homme" }
        // Le traité de Lisbonne a rebaptisé la Cour et son Tribunal le 1er décembre 2009.
        let union = date >= "2009-12-01"
        if id.contains("FJ") { return "Tribunal de la fonction publique de l'Union européenne" }
        if juge == "TUE" { return union ? "Tribunal de l'Union européenne" : "Tribunal de première instance des Communautés européennes" }
        return union ? "Cour de justice de l'Union européenne" : "Cour de justice des Communautés européennes"
    }
    /// Pour une référence copiée : « Union royale belge… contre Jean-Marc Bosman e.a. » suffit quand l'affaire en réunit plusieurs.
    var partiesCitees: String? {
        guard !parties.isEmpty else { return nil }
        guard parties.count > 140, let c = parties.range(of: " contre "), let v = parties.range(of: ", ", range: c.upperBound..<parties.endIndex) else { return parties }
        return parties[..<v.lowerBound] + " e.a."
    }
    var numeroCite: String { num.isEmpty ? "" : (juge == "CEDH" ? "n° " : "aff. ") + num }
    var lien: URL? {
        if juge != "CEDH" { return URL(string: "https://eur-lex.europa.eu/legal-content/FR/TXT/?uri=CELEX:\(id)") }
        if francais { return URL(string: "https://hudoc.echr.coe.int/fre?i=\(id)") }
        // La fiche française est vide : la recherche par numéro montre les autres langues.
        let q = "{\"appno\":[\"\(cles.first ?? num.components(separatedBy: CharacterSet(charactersIn: ", "))[0])\"]}"
        return URL(string: "https://hudoc.echr.coe.int/fre#" + (q.addingPercentEncoding(withAllowedCharacters: .alphanumerics) ?? ""))
    }
    var nomLien: String { juge == "CEDH" ? "Ouvrir sur HUDOC" : "Ouvrir sur EUR-Lex" }
}

/// Les deux sites officiels, par les accès dont se servent leurs propres pages : pas de compte, pas de clé.
enum SiteEurope {
    private static let curl = ["-sSL", "-g", "--compressed", "--fail", "--max-time", "60", "-A", BaseTraites.agent]

    private static func lire(_ a: [String]) throws -> Data { try BaseEurope.cjue.executer("/usr/bin/curl", curl + ["--retry", "2"] + a) }

    private static func capture(_ motif: String, _ s: String) -> [[String]] {
        let n = s as NSString
        return (try? NSRegularExpression(pattern: motif))?.matches(in: s, range: NSRange(location: 0, length: n.length)).map { m in
            (0..<m.numberOfRanges).map { m.range(at: $0).location == NSNotFound ? "" : n.substring(with: m.range(at: $0)) }
        } ?? []
    }

    // MARK: Listes

    /// « C-279/13 », « c-0279/13 » et « 286/82 » deviennent « C279/13 » et « C286/82 » ; une requête garde son numéro.
    static func cle(_ numero: String, _ juge: String) -> String {
        let s = numero.uppercased().filter { !" -‑–".contains($0) }
        if juge == "CEDH" { return String(s.drop { $0 == "0" }) }
        let lettre = s.first.map { "CTF".contains($0) } == true ? String(s.first!) : "C"
        return lettre + s.drop { $0.isLetter || $0 == "0" }
    }

    static func arretUE(_ celex: String, _ date: String, _ titre: String) -> ArretEurope? {
        guard let c = capture("^6(\\d{4})([CTF])J(\\d{4})(?:\\(\\d+\\))?$", celex).first else { return nil }
        let t = titre.replacingOccurrences(of: "\u{a0}", with: " ").components(separatedBy: "#").map { s -> String in let p = s.trimmingCharacters(in: .whitespacesAndNewlines); return p.hasSuffix(".") && p.range(of: "(?<=[ .]\\p{L})\\.\\p{L}\\.$", options: .regularExpression) == nil ? String(p.dropLast()) : p }.filter { !$0.isEmpty }
        let an = String(c[1].suffix(2)), principal = "\(Int(c[3]) ?? 0)/\(an)"
        var cles = [c[2] + principal], num = c[2] == "C" && c[1] < "1989" ? principal : "\(c[2])-\(principal)"
        var reste = Array(t.dropFirst())
        if let i = reste.lastIndex(where: { $0.range(of: "^Affaires? ", options: .regularExpression) != nil }) {
            let a = reste.remove(at: i)
            var precedent: (lettre: String, n: Int, an: String, fin: Int)?
            let tous = try? NSRegularExpression(pattern: "([CTF])?[ ‑–-]*(\\d{1,4}) ?[/-] ?(\\d\\d)(?!\\d)"), n = a as NSString
            for m in tous?.matches(in: a, range: NSRange(location: 0, length: n.length)) ?? [] {
                let lettre = m.range(at: 1).location == NSNotFound ? c[2] : n.substring(with: m.range(at: 1)), k = Int(n.substring(with: m.range(at: 2))) ?? 0, an = n.substring(with: m.range(at: 3))
                // « C-397/01 à C-403/01 » compte aussi C-398/01.
                if let p = precedent, p.lettre == lettre, p.an == an, k > p.n, k - p.n < 80, n.substring(with: NSRange(location: p.fin, length: max(0, m.range.location - p.fin))).contains("à") { cles += (p.n...k).map { "\(lettre)\($0)/\(an)" } }
                cles.append("\(lettre)\(k)/\(an)")
                precedent = (lettre, k, an, m.range.location + m.range.length)
            }
            if cles.dropFirst().contains(cles[0]) { num = a.replacingOccurrences(of: "^Affaires? (?:jointes )?", with: "", options: .regularExpression).replacingOccurrences(of: "‑", with: "-").replacingOccurrences(of: "(?<=\\d)-(?=\\d\\d(?!\\d))", with: "/", options: .regularExpression) }
        }
        var vues = Set<String>()
        cles = cles.filter { vues.insert($0).inserted }
        if num.count > 60 { num = "\(num.prefix { $0 != "," && $0 != " " }) et autres" }
        let formation = capture("\\(([^)]*(?:chambre|plénière)[^)]*)\\)", t.first ?? "").first?[1] ?? ""
        return ArretEurope(id: celex, juge: c[2] == "C" ? "CJUE" : "TUE", formation: formation, num: num, date: date, parties: reste.first ?? "",
                           objet: reste.dropFirst().joined(separator: ". "), francais: true, cles: cles)
    }

    /// « AFFAIRE COUDERC ET AUTRES c. FRANCE » se lit mieux « Couderc et autres c. France » ; un sigle garde ses majuscules.
    static func nomLisible(_ s: String) -> String {
        let petits: Set = ["ET", "AUTRES", "DE", "DU", "DES", "LA", "LE", "LES", "AUX", "AU", "EN", "ET/OU", "C.", "CONTRE"]
        let mots = s.replacingOccurrences(of: "^(?:AFFAIRE|ARRÊT)\\s+(?:DE\\s+)?", with: "", options: .regularExpression).split(separator: " ").map(String.init)
        return mots.enumerated().map { i, m -> String in
            guard m == m.uppercased(), m.contains(where: \.isLetter) else { return m }
            if i > 0, petits.contains(m) { return m.lowercased() }
            let sigle = m.filter { $0 == "." }.count > 1 || !m.folding(options: .diacriticInsensitive, locale: nil).contains { "AEIOUY".contains($0) }
            return sigle || m.hasPrefix("(") ? m : m.capitalized(with: Locale(identifier: "fr_FR"))
        }.joined(separator: " ")
    }

    private static func sparql(_ filtre: String) throws -> [ArretEurope] {
        let q = "PREFIX xsd: <http://www.w3.org/2001/XMLSchema#> PREFIX cdm: <http://publications.europa.eu/ontology/cdm#> SELECT DISTINCT ?c ?d ?t WHERE { \(filtre) ?w cdm:work_has_resource-type <http://publications.europa.eu/resource/authority/resource-type/JUDG> ; cdm:work_date_document ?d ; cdm:resource_legal_id_celex ?c . ?e cdm:expression_belongs_to_work ?w ; cdm:expression_uses_language <http://publications.europa.eu/resource/authority/language/FRA> ; cdm:expression_title ?t }"
        let l = OfficeUE.csv(String(decoding: try lire(["--data-urlencode", "query=" + q, "--data-urlencode", "format=text/csv", "https://publications.europa.eu/webapi/rdf/sparql"]), as: UTF8.self))
        guard l.first?.first == "c" else { throw Erreur("l'Office des publications de l'Union ne répond pas comme prévu") }
        var vus = Set<String>()
        return l.dropFirst().filter { $0.count == 3 && vus.insert($0[0]).inserted }.compactMap { arretUE($0[0], String($0[1].prefix(10)), $0[2]) }
    }

    private struct Page: Decodable {
        struct Resultat: Decodable { var columns: [String: String?] }
        var resultcount: Int
        var results: [Resultat]
    }

    private static func hudoc(_ filtre: String) throws -> [ArretEurope] {
        var r: [ArretEurope] = [], debut = 0, total = 1
        while debut < total {
            // Au-delà de 10 000 réponses, le site s'arrête : chaque appel ne porte que sur une année au plus.
            let d = try lire(["-G", "--data-urlencode", "query=contentsitename:ECHR AND (NOT (doctype=PR OR doctype=HFCOMOLD OR doctype=HECOMOLD)) AND documentcollectionid2:\"JUDGMENTS\" AND languageisocode:\"FRE\" AND " + filtre,
                              "--data-urlencode", "select=itemid,docname,appno,kpdate,isplaceholder,originatingbody", "--data-urlencode", "sort=itemid Ascending",
                              "--data-urlencode", "start=\(debut)", "--data-urlencode", "length=500", "https://hudoc.echr.coe.int/app/query/results"])
            guard let p = try? JSONDecoder().decode(Page.self, from: d) else { throw Erreur("le site HUDOC ne répond pas comme prévu") }
            total = p.resultcount
            debut += 500
            for x in p.results.map(\.columns) {
                guard let id = x["itemid"] ?? nil, id.range(of: "^[0-9-]+$", options: .regularExpression) != nil, let date = x["kpdate"] ?? nil else { continue }
                let nums = ((x["appno"] ?? nil) ?? "").split(separator: ";").map(String.init)
                r.append(ArretEurope(id: id, juge: "CEDH", formation: x["originatingbody"] == "8" ? "Grande chambre" : "", num: nums.count > 3 ? "\(nums[0]) et \(nums.count - 1) autres" : nums.joined(separator: ", "),
                                     date: String(date.prefix(10)), parties: nomLisible((x["docname"] ?? nil) ?? ""), objet: "", francais: x["isplaceholder"] != "True", cles: nums.map { cle($0, "CEDH") }))
            }
        }
        return r
    }

    /// Les arrêts rendus entre deux jours compris.
    static func liste(_ juge: String, _ de: String, _ a: String) throws -> [ArretEurope] {
        juge == "CEDH" ? try hudoc("(kpdate>=\"\(de)T00:00:00.0Z\" AND kpdate<=\"\(a)T23:59:59.0Z\")")
            : try sparql("FILTER(?d >= \"\(de)\"^^xsd:date && ?d <= \"\(a)\"^^xsd:date)")
    }

    /// Un numéro vient du texte lu à l'écran : il est vérifié avant d'entrer dans la requête.
    static func parNumero(_ juge: String, _ numero: String) throws -> [ArretEurope] {
        let k = cle(numero, juge)
        if juge == "CEDH" { return k.range(of: "^\\d{1,5}/\\d\\d$", options: .regularExpression) == nil ? [] : try hudoc("(appno:\"\(k)\")").filter { $0.cles.contains(k) } }
        guard let m = capture("^([CTF])(\\d{1,4})/(\\d\\d)$", k).first else { return [] }
        let celex = "6\(m[3] > "50" ? "19" : "20")\(m[3])\(m[1])J" + String(repeating: "0", count: 4 - m[2].count) + m[2]
        return try sparql("VALUES ?c { \"\(celex)\"^^xsd:string }")
    }

    // MARK: Textes

    static func adresse(_ a: ArretEurope) -> String { a.juge == "CEDH" ? "https://hudoc.echr.coe.int/app/conversion/docx/html/body?library=ECHR&id=\(a.id)" : "https://publications.europa.eu/resource/celex/" + a.id.replacingOccurrences(of: "(", with: "%28").replacingOccurrences(of: ")", with: "%29") }
    static let entetes = ["-H", "Accept: application/xhtml+xml, text/html", "-H", "Accept-Language: fra"]

    /// Pour certains arrêts, l'Office des publications répond par une page qui propose plusieurs documents (« 300 Multiple-Choice »).
    private static func choix(_ d: Data) -> [String] {
        guard d.prefix(200).range(of: Data("300 Multiple-Choice".utf8)) != nil else { return [] }
        return capture("href=\"https?://publications\\.europa\\.eu/(resource/cellar/[0-9a-f.-]+/DOC_\\d+)\"", String(decoding: d, as: UTF8.self)).prefix(6).map { "https://publications.europa.eu/" + $0[1] }
    }

    static func texte(_ a: ArretEurope) throws -> String {
        let d = try lire(entetes + [adresse(a)]), documents = choix(d)
        var t = documents.isEmpty ? miseEnForme(d, a.juge) : nil
        if !documents.isEmpty {
            // Deux copies de l'arrêt, ou l'arrêt et le rapport d'audience : seul l'arrêt a un dispositif. Entre deux copies, la plus complète.
            let l = try documents.compactMap { miseEnForme(try lire(entetes + [$0]), a.juge) }
            let arrets = l.filter { dispositif($0) != nil }
            t = (arrets.isEmpty ? l : arrets).max { $0.count < $1.count }
        }
        guard let t else { throw Erreur("le site officiel n'a pas donné le texte de cet arrêt") }
        return t
    }

    /// Plusieurs textes à la fois ; ceux qui manquent sont absents du résultat. `panne` : rien n'est venu, et le site n'a pas dit que ces arrêts lui manquent.
    static func textes(_ l: [ArretEurope], dans dossier: URL) throws -> (lus: [String: String], panne: Bool) {
        let tmp = dossier.appendingPathComponent("textes.partiel", isDirectory: true), f = FileManager.default
        try? f.removeItem(at: tmp)
        try f.createDirectory(at: tmp, withIntermediateDirectories: true)
        defer { try? f.removeItem(at: tmp) }
        let config = tmp.appendingPathComponent("liste.txt"), reponses = tmp.appendingPathComponent("reponses.txt")
        f.createFile(atPath: reponses.path, contents: nil)
        try l.enumerated().map { "url = \"\(adresse($1))\"\noutput = \"\(tmp.appendingPathComponent("\($0)").path)\"" }.joined(separator: "\n").write(to: config, atomically: true, encoding: .utf8)
        let p = Process()
        p.executableURL = URL(fileURLWithPath: "/usr/bin/curl")
        // En HTTP/2, le curl de macOS se fige parfois quand un document du lot répond par une erreur (constaté sur HUDOC) : HTTP/1.1 l'évite. Les manquants sont redemandés un à un.
        p.arguments = curl + entetes + ["--http1.1", "--parallel", "--parallel-max", "4", "-w", "%{urlnum} %{http_code}\\n", "-K", config.path]
        (p.standardOutput, p.standardError) = (try FileHandle(forWritingTo: reponses), FileHandle.nullDevice)
        try p.run()
        defer { if p.isRunning { p.terminate() } }
        let limite = Date().addingTimeInterval(180)
        while p.isRunning, Date() < limite {
            if Task.isCancelled { throw CancellationError() }
            Thread.sleep(forTimeInterval: 0.05)
        }
        nonisolated(unsafe) var lus = [String?](repeating: nil, count: l.count)
        nonisolated(unsafe) var aChoisir = false
        let verrou = NSLock()
        DispatchQueue.concurrentPerform(iterations: l.count) { i in
            // Sans cela, la mémoire de chaque lecture s'accumule pendant tout le téléchargement.
            enLiberant {
                guard let d = try? Data(contentsOf: tmp.appendingPathComponent("\(i)")) else { return }
                guard choix(d).isEmpty else { return verrou.withLock { aChoisir = true } }
                guard let t = miseEnForme(d, l[i].juge) else { return }
                verrou.withLock { lus[i] = t }
            }
        }
        var statuts: [Int: Int] = [:]
        for x in ((try? String(contentsOf: reponses, encoding: .utf8)) ?? "").split(separator: "\n").map({ $0.split(separator: " ").compactMap { Int($0) } }) where x.count == 2 && x[1] > 0 { statuts[x[0]] = x[1] }
        // 404 : l'Office des publications n'a pas ce texte. Tout un lot peut être dans ce cas, surtout quand les anciens échecs sont redemandés.
        func absent(_ i: Int) -> Bool { [404, 410].contains(statuts[i] ?? 0) }
        let repond = aChoisir || l.indices.contains { lus[$0] != nil || absent($0) || (200..<300).contains(statuts[$0] ?? 0) }
        // Aucune vraie réponse : inutile d'insister document par document.
        if repond {
            for i in l.indices where lus[i] == nil && !absent(i) {
                if Task.isCancelled { throw CancellationError() }
                lus[i] = try? texte(l[i])
            }
        }
        // HUDOC répond 500 pour un texte qu'il n'a pas : quelques erreurs de ce genre ne sont pas une panne.
        return (Dictionary(zip(l, lus).compactMap { a, t in t.map { (a.id, $0) } }, uniquingKeysWith: { a, _ in a }), !repond && (l.count > 5 || statuts.isEmpty))
    }

    private static let latin = "nbsp iexcl cent pound curren yen brvbar sect uml copy ordf laquo not shy reg macr deg plusmn sup2 sup3 acute micro para middot cedil sup1 ordm raquo frac14 frac12 frac34 iquest Agrave Aacute Acirc Atilde Auml Aring AElig Ccedil Egrave Eacute Ecirc Euml Igrave Iacute Icirc Iuml ETH Ntilde Ograve Oacute Ocirc Otilde Ouml times Oslash Ugrave Uacute Ucirc Uuml Yacute THORN szlig agrave aacute acirc atilde auml aring aelig ccedil egrave eacute ecirc euml igrave iacute icirc iuml eth ntilde ograve oacute ocirc otilde ouml divide oslash ugrave uacute ucirc uuml yacute thorn yuml"
        .split(separator: " ").enumerated().map { (String($1), 160 + $0) } + [("OElig", 338), ("oelig", 339), ("hellip", 8230), ("ndash", 8211), ("mdash", 8212), ("lsquo", 8216), ("rsquo", 8217), ("ldquo", 8220), ("rdquo", 8221), ("bdquo", 8222), ("euro", 8364)]
    private static let codes = Dictionary(uniqueKeysWithValues: latin)

    /// Lit d'un seul passage « &ecirc; », « &#39; » et « &#xa0; » : un long arrêt en compte des milliers. `<`, `>` et `&` restent codés pour `lignes`.
    private static func accentuer(_ html: Data) -> Data {
        let s = String(decoding: html, as: UTF8.self), n = s as NSString
        guard let re = try? NSRegularExpression(pattern: "&(?:#[xX]([0-9a-fA-F]{1,6})|#(\\d{1,7})|([A-Za-z]{2,8}\\d{0,2}));") else { return html }
        var r = "", fin = 0
        for m in re.matches(in: s, range: NSRange(location: 0, length: n.length)) {
            func groupe(_ i: Int) -> String? { m.range(at: i).location == NSNotFound ? nil : n.substring(with: m.range(at: i)) }
            guard let code = groupe(1).flatMap({ UInt32($0, radix: 16) }) ?? groupe(2).flatMap({ UInt32($0) }) ?? groupe(3).flatMap({ codes[$0].map(UInt32.init) }), let c = Unicode.Scalar(code) else { continue }
            r += n.substring(with: NSRange(location: fin, length: m.range.location - fin))
            r += [38: "&amp;", 60: "&lt;", 62: "&gt;"][code] ?? String(c)
            fin = m.range.location + m.range.length
        }
        return Data((r + n.substring(from: fin)).utf8)
    }

    /// Des paragraphes séparés par une ligne vide, chacun avec son numéro.
    static func miseEnForme(_ html: Data, _ juge: String) -> String? {
        guard html.count > 200 else { return nil }
        var l = BaseTraites.lignes(html: accentuer(html)).filter { $0 != "|" && !$0.hasPrefix("<?xml") }
        if juge == "CEDH" {
            // La page de garde répète le titre de l'encart.
            if let i = l.prefix(60).firstIndex(where: { $0.range(of: "^En l.affaire ", options: .regularExpression) != nil }) { l.removeFirst(i) }
        } else {
            // Anciens arrêts : un sommaire de liens précède le texte.
            if let i = l.prefix(40).firstIndex(of: "Mots clés") { l.removeFirst(i) }
            var r: [String] = [], attente = "", i = 0
            while i < l.count {
                // Appels de note : « ( », « *1 », « ) » sur trois lignes.
                if l[i].hasSuffix("("), i + 2 < l.count, l[i + 1].range(of: "^\\*?\\d{1,3}$", options: .regularExpression) != nil, l[i + 2].hasPrefix(")") {
                    let avant = l[i].dropLast().trimmingCharacters(in: .whitespaces), apres = l[i + 2].dropFirst().trimmingCharacters(in: .whitespaces)
                    l[i + 2] = [avant, apres].filter { !$0.isEmpty }.joined(separator: " ")
                    i += 2
                    if l[i].isEmpty { i += 1 }
                    continue
                }
                if l[i].range(of: "^\\d{1,4}$", options: .regularExpression) != nil { attente += l[i] + ". " } else {
                    r.append(attente + l[i])
                    attente = ""
                }
                i += 1
            }
            l = r
        }
        l = BaseTraites.recollerListes(l)
        let t = l.joined(separator: "\n\n")
        return t.count < 200 ? nil : t
    }

    /// Ce que la cour décide, qui tient lieu de résumé.
    static func dispositif(_ texte: String) -> String? {
        let l = texte.components(separatedBy: "\n\n")
        guard let i = l.lastIndex(where: { $0.range(of: "^(?:\\d+\\. )?par ces motifs", options: [.regularExpression, .caseInsensitive]) != nil }) else { return nil }
        let fin = l[(i + 1)...].firstIndex { $0.range(of: "^(?:Fait en |Fait et |Signatures?$|\\(? ?\\*|Langue de procédure|Ainsi (?:fait|prononcé|jugé)|En application |Au présent arrêt)", options: .regularExpression) != nil } ?? l.count
        let d = l[i..<fin].filter { $0 != "Dispositif" }.joined(separator: "\n\n")
        return d.count > 6000 || d.count < 40 ? nil : d
    }
}

/// Copie locale de la liste des arrêts d'une cour, des textes consultés et, sur demande, de tous les textes.
struct BaseEurope: SourceOfficielle {
    private static let racine = BaseTraites.habituelle.dossier.deletingLastPathComponent()
    static let cjue = BaseEurope(juge: "CJUE", dossier: racine.appendingPathComponent("Cour de justice de l'Union", isDirectory: true), source: "https://publications.europa.eu/")
    static let edh = BaseEurope(juge: "CEDH", dossier: racine.appendingPathComponent("Cour européenne des droits de l'homme", isDirectory: true), source: "https://hudoc.echr.coe.int/")
    static func pour(_ juridiction: String?) -> BaseEurope? { ["CJUE": cjue, "TUE": cjue, "CEDH": edh][juridiction ?? ""] }

    let juge: String
    let dossier: URL
    let source: String
    var nomFichier: String { "arrets.sqlite" }
    var partieListe: PartieLocale { juge == "CEDH" ? .edh : .cjue }
    var partieTextes: PartieLocale { juge == "CEDH" ? .edhTextes : .cjueTextes }
    var parties: Set<PartieLocale> {
        guard installee, let db = try? Sqlite(fichier, creer: false) else { return [] }
        return db.parties ?? []
    }

    // MARK: Consultation

    private static let colonnes = "SELECT a.id,a.juge,a.formation,a.num,a.date,a.parties,a.objet,a.francais FROM arrets a "
    private static func lire(_ l: Sqlite.Ligne) -> ArretEurope {
        ArretEurope(id: l.texte(0), juge: l.texte(1), formation: l.texte(2), num: l.texte(3), date: l.texte(4), parties: l.texte(5), objet: l.texte(6), francais: l.entier(7) == 1)
    }

    func arrets(numero: String) -> [ArretEurope] {
        guard installee, let db = try? Sqlite(fichier, creer: false) else { return [] }
        let k = SiteEurope.cle(numero, juge)
        return ((try? db.lignes(Self.colonnes + "JOIN numeros n ON n.id=a.id WHERE n.num=? ORDER BY a.date DESC LIMIT 20", [k], Self.lire)) ?? []).map { var a = $0; a.cles = [k]; return a }
    }

    func arrets(date: String) -> [ArretEurope] {
        guard installee, let db = try? Sqlite(fichier, creer: false) else { return [] }
        return (try? db.lignes(Self.colonnes + "WHERE a.date=? ORDER BY a.id LIMIT 200", [date], Self.lire)) ?? []
    }

    func texte(_ id: String) -> String? {
        guard installee, let db = try? Sqlite(fichier, creer: false) else { return nil }
        return (try? db.lignes("SELECT compresse,texte FROM textes WHERE id=?", [id]) { String(decoding: decompresser($0.donnees(1), $0.entier(0) == 1), as: UTF8.self) })?.first
    }

    /// `consulte` : ouvert par l'utilisateur, donc gardé même s'il renonce ensuite à la copie de tous les textes.
    func garder(_ textes: [String: String], consulte: Bool, _ db: Sqlite? = nil) throws {
        let db = try db ?? Sqlite(fichier, creer: false, ecriture: true)
        try db.executer("BEGIN IMMEDIATE")
        do {
            for (id, t) in textes {
                let (d, c) = compresser(t)
                try db.modifier("REPLACE INTO textes VALUES(?,?,?,?)", [.texte(id), .entier(consulte ? 1 : 0), .entier(c ? 1 : 0), .donnees(d)])
            }
            try db.executer("COMMIT")
        } catch {
            try? db.executer("ROLLBACK")
            throw error
        }
    }

    // MARK: Installation et mises à jour

    private func note(_ cle: String, _ db: Sqlite) -> String? { (try? db.lignes("SELECT valeur FROM infos WHERE cle=?", [cle]) { $0.texte(0) })?.first }

    func actualiser(complete: Bool, voulues: Set<PartieLocale>, progres: @escaping (EtapeBase) -> Void) throws {
        // Une mise à jour ordinaire garde ce qui est installé, quelles que soient les cases cochées depuis.
        let presentes = parties, cibles = complete ? voulues.union([partieListe]) : presentes.union([partieListe])
        try FileManager.default.createDirectory(at: dossier, withIntermediateDirectories: true)
        let db = try Sqlite(fichier, creer: true)
        try db.executer("CREATE TABLE IF NOT EXISTS arrets(id TEXT PRIMARY KEY, juge TEXT, formation TEXT, num TEXT, date TEXT, parties TEXT, objet TEXT, francais INTEGER);"
            + "CREATE TABLE IF NOT EXISTS numeros(num TEXT, id TEXT, PRIMARY KEY(num,id)) WITHOUT ROWID;"
            + "CREATE TABLE IF NOT EXISTS textes(id TEXT PRIMARY KEY, consulte INTEGER, compresse INTEGER, texte BLOB);"
            + "CREATE TABLE IF NOT EXISTS echecs(id TEXT PRIMARY KEY, jour TEXT);"
            + "CREATE TABLE IF NOT EXISTS infos(cle TEXT PRIMARY KEY, valeur TEXT); CREATE INDEX IF NOT EXISTS parDate ON arrets(date);")
        try listerArrets(db, progres)
        let restes = try db.lignes("SELECT count(*) FROM textes WHERE consulte=0", []) { $0.entier(0) }.first ?? 0
        if complete, !cibles.contains(partieTextes), presentes.contains(partieTextes) || restes > 0 {
            try db.executer("DELETE FROM textes WHERE consulte=0")
            try db.noter(cibles)
            try db.executer("VACUUM")
        } else if cibles.contains(partieTextes) {
            try chargerTextes(db, progres)
            try db.noter(cibles)
        }
    }

    private func listerArrets(_ db: Sqlite, _ progres: (EtapeBase) -> Void) throws {
        let jour = aujourdhui(), dernier = note("liste", db)
        guard dernier != jour else { return }
        var tranches: [(String, String)] = []
        if let dernier, let d = lireHorodatage(dernier.replacingOccurrences(of: "-", with: "") + "-120000") {
            // Un texte français arrive parfois des mois après l'arrêt : on relit les quatre derniers.
            tranches = [(jourISO(d.addingTimeInterval(-120 * 86_400)), jour)]
        } else {
            let an = Int(jour.prefix(4)) ?? 2026
            if juge == "CEDH" { tranches = [("1959-01-01", "1995-12-31")] + (1996...an).map { ("\($0)-01-01", "\($0)-12-31") } } else {
                tranches = [("1954-01-01", "1975-12-31"), ("1976-01-01", "1985-12-31")] + (1986...an).map { ("\($0)-01-01", "\($0)-12-31") }
            }
        }
        var n = 0
        for (i, t) in tranches.enumerated() {
            try verifierAnnulation()
            progres(.misesAJour(faites: i, total: tranches.count))
            let l = try SiteEurope.liste(juge, t.0, t.1)
            n += l.count
            try db.executer("BEGIN IMMEDIATE")
            do {
                for a in l {
                    try db.modifier("REPLACE INTO arrets VALUES(?,?,?,?,?,?,?,?)", [.texte(a.id), .texte(a.juge), .texte(a.formation), .texte(a.num), .texte(a.date), .texte(a.parties), .texte(a.objet), .entier(a.francais ? 1 : 0)])
                    for k in a.cles { try db.modifier("INSERT OR IGNORE INTO numeros VALUES(?,?)", [.texte(k), .texte(a.id)]) }
                }
                try db.executer("COMMIT")
            } catch {
                try? db.executer("ROLLBACK")
                throw error
            }
        }
        // Une première liste trop courte cache une panne du site : mieux vaut recommencer que la croire complète.
        guard dernier != nil || n > 20_000 else { throw Erreur("la liste des arrêts reçue est incomplète, réessaie") }
        let f = DateFormatter()
        f.calendar = Calendar(identifier: .gregorian)
        f.locale = Locale(identifier: "en_US_POSIX")
        f.timeZone = TimeZone(identifier: "Europe/Paris")
        f.dateFormat = "yyyyMMdd-HHmmss"
        try db.modifier("REPLACE INTO infos VALUES('archive',?)", [.texte(f.string(from: Date()))])
        try db.modifier("REPLACE INTO infos VALUES('liste',?)", [.texte(jour)])
        if db.parties == nil { try db.noter([partieListe]) }
    }

    /// Du plus récent au plus ancien. Interrompu, il reprend là où il en était.
    private func chargerTextes(_ db: Sqlite, _ progres: (EtapeBase) -> Void) throws {
        let l = try db.lignes(Self.colonnes + "WHERE a.francais=1 AND a.id NOT IN (SELECT id FROM textes) AND a.id NOT IN (SELECT id FROM echecs WHERE jour>?) ORDER BY a.date DESC", [jourISO(Date().addingTimeInterval(-30 * 86_400))], Self.lire)
        guard !l.isEmpty else { return }
        let total = Double(try db.lignes("SELECT count(*) FROM arrets WHERE francais=1", []) { $0.entier(0) }.first ?? 1)
        for i in stride(from: 0, to: l.count, by: 40) {
            try verifierAnnulation()
            progres(.lecture(articles: Int(total) - l.count + i, part: (total - Double(l.count - i)) / total))
            let lot = Array(l[i..<min(i + 40, l.count)])
            var recus: [String: String] = [:], panne = false
            try enLiberant { (recus, panne) = try SiteEurope.textes(lot, dans: dossier) }
            try garder(recus, consulte: false, db)
            // Un site en panne, ou qui demande d'attendre : inutile d'insister.
            if panne { throw Erreur("le site officiel ne répond plus ; le téléchargement reprendra où il s'est arrêté") }
            // Un document illisible n'est redemandé qu'un mois plus tard.
            for a in lot where recus[a.id] == nil { try db.modifier("REPLACE INTO echecs VALUES(?,?)", [.texte(a.id), .texte(aujourdhui())]) }
        }
    }
}
