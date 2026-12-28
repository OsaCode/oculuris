import Foundation
import JavaScriptCore

struct Reference: Codable, Hashable {
    var type: String
    var debut: Int
    var fin: Int
    var ancre: Int
    var extrait: String
    var numero: String?
    var code: String?
    var nomCode: String?
    var alinea: Int?
    var ancien: Bool?
    var etSuivants: Bool?
    /// « 1844 » dans « articles 1833 à 1844 ».
    var jusqua: String?
    /// Chapitre ou titre entier, ouvert depuis un de ses articles : sa place dans le plan du code, et son nom.
    var section: String?
    var nomSection: String?
    var codeSuppose: Bool?
    var formation: String?
    var date: String?
    var pourvoi: String?
    /// « CE », « TC », « CAA », « CC », « CJUE », « TUE » ou « CEDH » ; rien pour la Cour de cassation. `pourvoi` porte alors le numéro de la décision.
    var juridiction: String?
    /// « l'arrêt du 21 janvier 2021 » : rien ne dit qui l'a rendu.
    var jugeInconnu: Bool?
    /// « Paris », pour une cour administrative d'appel.
    var ville: String?
    /// « loi », « ordonnance », « decret », « constitution » ou « traite » pour l'article d'un texte non codifié, avec son numéro (« 91-647 »).
    var nature: String?
    var numTexte: String?
    /// Version précise d'un article (« LEGIARTI000006438819 »), quand on arrive d'une correspondance.
    var version: String?
    /// « Perruche », pour un grand arrêt cité par son nom.
    var nom: String?
    /// « Couderc c. France », lu à côté d'un arrêt européen.
    var parties: String?
    /// Ce qui a été lu autour de la mention, montré quand le code est supposé.
    var contexte: String?
    /// Paragraphe de la mention, puis texte plus large : sert à retrouver un arrêt sans numéro. Reste sur ce Mac.
    var voisinage: [String]?

    var estArticle: Bool { type == "article" }

    /// « L225-38 » devient « L. 225-38 ».
    var numeroLisible: String { Self.lisible(numero) }
    var finLisible: String { Self.lisible(jusqua) }
    private static func lisible(_ numero: String?) -> String {
        guard let n = numero else { return "" }
        guard let i = n.firstIndex(where: { $0.isNumber || $0 == "*" }), i != n.startIndex else { return n }
        return n[..<i] + ". " + n[i...]
    }

    /// Le Préambule de 1946 se cite par alinéa.
    var mot: String { code == "traite:preambule46" ? "Alinéa" : "Article" }

    var titre: String {
        if code == "traite:preambule46", jusqua == "18", numero == "1" { return nomCode ?? "" }
        if code == "traite:preambule46" { return "Alinéa \(numeroLisible), \(nomCode ?? "")" }
        if let nomSection { return nomSection + (nomCode.map { ", \($0)" } ?? "") }
        if estGroupe { return "Articles \(numeroLisible) " + (jusqua == nil ? "et suivants" : "à \(finLisible)") + (nomCode.map { ", \($0)" } ?? "") }
        if estArticle { return "Article \(numeroLisible)" + (nomCode.map { ", \($0)" } ?? "") }
        if jugeInconnu == true, let date { return "Arrêt du \(date)" }
        let ou = ville.map { "Cour administrative d'appel de \($0)" } ?? Self.juridictions[juridiction ?? ""] ?? "Cour de cassation"
        return ([ou, formation, date].compactMap { $0 } + (pourvoi.map { ["\(estUnion ? "aff." : "n°") \($0)"] } ?? [])).joined(separator: ", ")
    }

    static let juridictions = ["CE": "Conseil d'État", "TC": "Tribunal des conflits", "CAA": "Cour administrative d'appel", "CC": "Conseil constitutionnel",
                               "CJUE": "Cour de justice de l'Union européenne", "TUE": "Tribunal de l'Union européenne", "CEDH": "Cour européenne des droits de l'homme"]
    /// Arrêt de la Cour de justice ou du Tribunal de l'Union : ses affaires se citent « aff. C-279/13 ».
    var estUnion: Bool { juridiction == "CJUE" || juridiction == "TUE" }

    var cle: String { [type, juridiction, ville, code, numero, jusqua.map { "à " + $0 }, etSuivants == true ? "suivants" : nil, formation, date, pourvoi, parties, ancien == true ? "ancien" : nil, version, section].compactMap { $0 }.joined(separator: "|") }
}

struct CodeConnu: Codable {
    var id: String
    var nom: String
}

/// Fait tourner detecteur.js, le même fichier que la page d'essai.
final class Detecteur {
    private let contexte = JSContext()!
    let codes: [CodeConnu]

    init?(script: String) {
        contexte.evaluateScript(script)
        contexte.evaluateScript("""
        function _detecter(t, d) { return JSON.stringify(DetecteurJuridique.detecter(t, { codeParDefaut: d })); }
        function _configurer(l) { return JSON.stringify(DetecteurJuridique.configurer(JSON.parse(l))); }
        function _actes() { return JSON.stringify(DetecteurJuridique.ACTES); }
        function _codes() { return JSON.stringify(DetecteurJuridique.CODES); }
        """)
        guard let json = contexte.objectForKeyedSubscript("_codes")?.call(withArguments: [])?.toString(),
              let liste = try? JSONDecoder().decode([CodeConnu].self, from: Data(json.utf8)) else { return nil }
        codes = liste
        if let json = contexte.objectForKeyedSubscript("_actes")?.call(withArguments: [])?.toString() {
            BaseActes.principaux = (try? JSONDecoder().decode([CodeConnu].self, from: Data(json.utf8))) ?? []
        }
    }

    /// Ajoute les abréviations de l'utilisateur, et dit comment chacune a été comprise.
    func configurer(_ l: [Abreviation]) -> [Verdict] {
        guard let d = try? JSONEncoder().encode(l), let json = contexte.objectForKeyedSubscript("_configurer")?.call(withArguments: [String(decoding: d, as: UTF8.self)])?.toString() else { return [] }
        return (try? JSONDecoder().decode([Verdict].self, from: Data(json.utf8))) ?? []
    }

    /// « 2276 » et « cciv » donnent l'article 2276 du Code civil. Les abréviations de l'utilisateur comptent aussi.
    func completer(_ r: Reference, source: String) -> Reference? {
        for debut in ["", "loi ", "loi n° "] {
            let lues = detecter("art. \(r.numeroLisible) \(debut)\(source)", codeParDefaut: "")
            if var x = lues.first, x.estArticle, x.code != nil, x.numero == r.numero {
                x.extrait = r.extrait
                x.alinea = r.alinea ?? x.alinea
                x.ancien = x.ancien ?? r.ancien
                (x.jusqua, x.etSuivants) = (r.jusqua, r.etSuivants)
                return x
            }
        }
        return nil
    }

    func detecter(_ texte: String, codeParDefaut: String) -> [Reference] {
        guard let json = contexte.objectForKeyedSubscript("_detecter")?.call(withArguments: [texte, codeParDefaut])?.toString() else { return [] }
        return (try? JSONDecoder().decode([Reference].self, from: Data(json.utf8))) ?? []
    }
}

/// Une ligne lue à l'écran. Coordonnées entre 0 et 1, origine en bas à gauche.
struct Ligne {
    var texte: String
    var cadre: CGRect
}

/// Remet les lignes dans l'ordre de lecture : une référence coupée en fin de ligne reste entière,
/// et deux colonnes voisines ne se mélangent pas.
func ordonner(_ lignes: [Ligne], rapport: CGFloat) -> [(indice: Int, separateur: String)] {
    // 1. Recoller les morceaux d'une même ligne (gras, lien, emoji : la lecture les sépare souvent).
    // rapport = largeur / hauteur de l'écran, pour comparer les distances dans la même unité.
    struct Rang {
        var morceaux: [Int]
        var cadre: CGRect
        var hauteur: CGFloat
    }
    var rangs: [Rang] = []
    for i in lignes.indices.sorted(by: { lignes[$0].cadre.minX < lignes[$1].cadre.minX }) {
        let b = lignes[i].cadre
        var choisi: (rang: Int, ecart: CGFloat)?
        for (n, r) in rangs.enumerated() {
            let a = lignes[r.morceaux.last!].cadre
            let h = min(a.height, b.height)
            let ecart = (b.minX - a.maxX) * rapport
            guard abs(a.midY - b.midY) < h * 0.5, ecart > -h * 1.5, ecart < h * 1.5 else { continue }
            if abs(ecart) < abs(choisi?.ecart ?? .infinity) { choisi = (n, ecart) }
        }
        if let c = choisi {
            rangs[c.rang].morceaux.append(i)
            rangs[c.rang].cadre = rangs[c.rang].cadre.union(b)
            rangs[c.rang].hauteur = min(rangs[c.rang].hauteur, b.height)
        } else {
            rangs.append(Rang(morceaux: [i], cadre: b, hauteur: b.height))
        }
    }

    // 2. Suivre chaque paragraphe vers le bas, en se fiant à la ligne entière et non à son dernier morceau.
    let ordre = rangs.indices.sorted { rangs[$0].cadre.midY > rangs[$1].cadre.midY }
    var vus = Set<Int>()
    var resultat: [(indice: Int, separateur: String)] = []
    for depart in ordre where !vus.contains(depart) {
        var courant = depart
        var separateur = "\n¤\n"
        while true {
            vus.insert(courant)
            for (n, i) in rangs[courant].morceaux.enumerated() { resultat.append((i, n == 0 ? separateur : " ")) }
            let a = rangs[courant]
            let suivant = ordre.filter { j in
                let b = rangs[j]
                let pas = a.cadre.midY - b.cadre.midY
                let h = max(a.hauteur, b.hauteur)
                return !vus.contains(j) && pas > h * 0.6 && pas < h * 2.6 && b.cadre.minX < a.cadre.maxX && b.cadre.maxX > a.cadre.minX
                    && b.hauteur < a.hauteur * 1.7 && b.hauteur > a.hauteur * 0.55
            }.max { rangs[$0].cadre.midY < rangs[$1].cadre.midY }
            guard let s = suivant else { break }
            courant = s
            separateur = "\n"
        }
    }
    return resultat
}

/// Départage plusieurs lectures d'une même mention : le numéro lu le plus souvent l'emporte,
/// puis la lecture la plus complète (code, formation, date).
func departager(_ origine: Reference, _ relectures: [[Reference]]) -> Reference {
    func numero(_ r: Reference) -> String { r.numero.map { "\($0) \(r.jusqua ?? "") \(r.numTexte ?? r.date ?? "")" } ?? r.pourvoi ?? r.date ?? "" }
    func ressemblance(_ a: Reference, _ b: Reference) -> Double {
        let x = Array(numero(a).filter(\.isNumber)), y = Array(numero(b).filter(\.isNumber))
        guard a.type == b.type, a.juridiction == b.juridiction, !x.isEmpty, x.count == y.count else { return 0 }
        return Double(zip(x, y).filter { $0 == $1 }.count) / Double(x.count)
    }
    func richesse(_ r: Reference) -> Int {
        (r.code != nil && r.codeSuppose != true ? 2 : 0) + (r.formation != nil ? 1 : 0) + (r.date != nil ? 1 : 0) + (r.pourvoi != nil ? 1 : 0)
    }
    let voix = [origine] + relectures.compactMap { l in
        l.filter { ressemblance(origine, $0) >= 0.6 }.max { (ressemblance(origine, $0), richesse($0)) < (ressemblance(origine, $1), richesse($1)) }
    }
    let compte = Dictionary(grouping: voix, by: numero)
    let meilleur = compte.max { $0.value.count < $1.value.count }!
    // Sans majorité nette, on garde la première lecture.
    let gagnants = meilleur.value.count > 1 ? meilleur.value : [origine]
    return gagnants.enumerated().max { (richesse($0.element), -$0.offset) < (richesse($1.element), -$1.offset) }!.element
}

/// Compare deux vignettes grises de l'écran, case par case.
func casesChangees(_ a: [UInt8], _ b: [UInt8], seuil: Int = 14) -> Int {
    guard a.count == b.count else { return Int.max }
    var n = 0
    for i in a.indices where abs(Int(a[i]) - Int(b[i])) > seuil { n += 1 }
    return n
}

/// Réunit deux lectures successives. `anciens` ne contient que des mentions dont l'image n'a pas changé : si la nouvelle lecture en manque une,
/// c'est le plus souvent un caractère mal reconnu. Elle est donc gardée, sauf si `patience` lectures de suite la manquent.
func fusionner<T>(_ anciens: [T], _ nouveaux: [T], cases: (T) -> [Int], reference: (T) -> Reference, absences: WritableKeyPath<T, Int>, patience: Int = 4) -> [T] {
    var resultat = nouveaux
    for a in anciens {
        let zone = Set(cases(a)), ra = reference(a)
        let dessus = resultat.indices.filter { i in
            let c = cases(resultat[i])
            return zone.intersection(c).count * 2 > min(zone.count, c.count)
        }
        // La nouvelle lecture l'emporte, sauf si elle a seulement perdu le code ou la loi du même article.
        let appauvrie = dessus.count == 1 && ra.code != nil && ra.codeSuppose != true && ra.numero == reference(resultat[dessus[0]]).numero
            && (reference(resultat[dessus[0]]).code == nil || reference(resultat[dessus[0]]).codeSuppose == true)
        guard dessus.isEmpty || appauvrie, a[keyPath: absences] + 1 < patience else { continue }
        var gardee = a
        gardee[keyPath: absences] += 1
        if appauvrie { resultat[dessus[0]] = gardee } else { resultat.append(gardee) }
    }
    return resultat
}
