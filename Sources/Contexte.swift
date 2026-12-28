import Foundation

/// Un arrêt possible pour une mention sans numéro de pourvoi.
struct Candidat: Codable, Hashable {
    var numero: String
    var publication: String
    var themes: [String]
    var resume: String
    /// Ce qui s'affiche à la place de « n° … ».
    var titre: String?
}

/// Classe les arrêts d'un même jour selon ce que disent les notes autour de la mention.
enum Contexte {
    struct Resultat {
        var ordre: [Int]
        /// Vrai si le premier se détache nettement.
        var net: Bool
        /// Mots des notes retrouvés dans le premier.
        var mots: [String]
    }

    private static let vides: Set<String> = Set("""
    dans pour avec sans sous vers chez cette celui celle ceux celles leur leurs dont elle elles nous vous mais donc aussi ainsi alors comme quand lorsque selon entre \
    apres avant depuis pendant contre tout tous toute toutes autre autres meme memes plus moins tres bien etre avoir sont etait peut peuvent doit doivent fait faire \
    cela ceci lequel laquelle lesquels desquels duquel voir exemple notamment arret arrets cour cassation chambre civile commerciale sociale criminelle mixte pleniere \
    assemblee article articles alinea code civil pourvoi juge juges jurisprudence decision cours principe question solution faits espece droit loi partie chapitre \
    section titre paragraphe introduction janvier fevrier mars avril juin juillet aout septembre octobre novembre decembre
    """.split(separator: " ").map { racine(String($0)) })

    /// « échéances » et « Échéance » donnent la même racine.
    static func racine(_ mot: String) -> String {
        var m = mot.folding(options: [.diacriticInsensitive, .caseInsensitive], locale: Locale(identifier: "fr_FR")).lowercased()
        while m.count > 4, let f = m.last, "sxe".contains(f) { m.removeLast() }
        return String(m.prefix(7))
    }

    /// Racine -> mot tel qu'écrit. Les numéros d'articles (1305, 225-38) comptent aussi.
    static func mots(_ texte: String) -> [String: String] {
        var r: [String: String] = [:]
        for m in texte.split(whereSeparator: { !($0.isLetter || $0.isNumber || $0 == "-") }) {
            let s = String(m).trimmingCharacters(in: CharacterSet(charactersIn: "-"))
            if s.allSatisfy({ $0.isNumber || $0 == "-" }) {
                // Une année n'est pas un article ; au-delà de 1949, seuls 2000 et plus du Code civil seraient perdus.
                let annee = Int(s).map { (1950...2049).contains($0) } ?? false
                if s.count >= 3, !annee { r[s] = s }
            } else {
                for partie in s.split(separator: "-") where partie.count >= 4 && partie.allSatisfy(\.isLetter) {
                    let k = racine(String(partie))
                    if !vides.contains(k), r[k] == nil { r[k] = partie.lowercased() }
                }
            }
        }
        return r
    }

    /// `proche` : le paragraphe de la mention. `large` : ce qui l'entoure, titres compris.
    static func classer(proche: String, large: String, _ arrets: [(themes: String, resume: String, texte: String)]) -> Resultat {
        let pres = mots(proche), loin = mots(large)
        let index = arrets.map { (Set(mots($0.themes).keys), Set(mots($0.resume).keys), Set(mots($0.texte).keys)) }
        let n = Double(arrets.count)
        var scores = [Double](repeating: 0, count: arrets.count)
        var trouves = [[(mot: String, poids: Double)]](repeating: [], count: arrets.count)
        for (k, mot) in loin.merging(pres, uniquingKeysWith: { _, b in b }) {
            let chiffre = k.first?.isNumber == true
            // Le texte intégral contient de tout : un mot n'y compte que faiblement, sauf un numéro d'article.
            let poids = index.map { i -> Double in i.0.contains(k) ? 3 : i.1.contains(k) ? 2 : i.2.contains(k) ? (chiffre ? 2 : 0.3) : 0 }
            let porteurs = Double(poids.filter { $0 >= 2 }.count)
            let rarete = log(1 + (n - porteurs + 0.5) / (porteurs + 0.5))
            for i in arrets.indices where poids[i] > 0 {
                let s = poids[i] * rarete * (pres[k] != nil ? 2 : 1)
                scores[i] += s
                if poids[i] >= 2 { trouves[i].append((mot, s)) }
            }
        }
        let ordre = arrets.indices.sorted { (scores[$0], -$0) > (scores[$1], -$1) }
        guard let premier = ordre.first else { return Resultat(ordre: [], net: false, mots: []) }
        let second = ordre.count > 1 ? scores[ordre[1]] : 0
        // Deux mots en commun au moins, et une avance franche : un seul mot peut être un hasard.
        let net = trouves[premier].count >= 2 && scores[premier] >= second * 1.6
        return Resultat(ordre: ordre, net: net, mots: trouves[premier].sorted { ($0.poids, $1.mot) > ($1.poids, $0.mot) }.prefix(4).map(\.mot))
    }
}

/// Les sources ne nomment pas toutes les formations de la même façon : « Troisième chambre civile », « civ3 », « 3e chambre civile ».
enum Formation {
    private static let noms = ["1re chambre civile": ["premiere chambre civile", "1re chambre civile", "civ1"], "2e chambre civile": ["deuxieme chambre civile", "seconde chambre civile", "2e chambre civile", "civ2"],
                               "3e chambre civile": ["troisieme chambre civile", "3e chambre civile", "civ3"], "Chambre commerciale": ["commerciale", "comm"], "Chambre sociale": ["sociale", "soc"],
                               "Chambre criminelle": ["criminelle", "cr"], "Assemblée plénière": ["pleniere", "pl"], "Chambre mixte": ["mixte", "mi"], "Chambres réunies": ["reunies"]]

    /// Le nom courant, ou nil si la formation n'est pas précise (« Chambre civile ») ou pas reconnue.
    static func normaliser(_ s: String?) -> String? {
        guard let f = s?.folding(options: [.diacriticInsensitive, .caseInsensitive], locale: Locale(identifier: "fr_FR")).lowercased().trimmingCharacters(in: .whitespaces) else { return nil }
        // Les codes courts (« cr », « mi ») ne comptent que seuls.
        return noms.first { $0.value.contains { f == $0 || ($0.count > 4 && f.contains($0)) } }?.key
    }

    /// La vraie formation, si elle contredit celle de la mention.
    static func contredite(_ lue: String?, _ vraie: String?) -> String? {
        guard let a = normaliser(lue), let b = normaliser(vraie), a != b else { return nil }
        return b
    }

    /// « 3e chambre civile » donne « la 3e chambre civile ».
    static func avecArticle(_ f: String) -> String {
        f == "Assemblée plénière" ? "l'assemblée plénière" : f == "Chambres réunies" ? "les chambres réunies" : "la " + f.prefix(1).lowercased() + f.dropFirst()
    }
}

/// Retient les arrêts que l'utilisateur a désignés : la même mention les rouvre directement.
enum ChoixArrets {
    private static let cle = "choixArrets"
    static func lire(_ r: Reference) -> String? { (UserDefaults.standard.dictionary(forKey: cle) as? [String: String])?[r.cle] }
    static func garder(_ numero: String?, _ r: Reference) {
        var d = UserDefaults.standard.dictionary(forKey: cle) as? [String: String] ?? [:]
        d[r.cle] = numero
        UserDefaults.standard.set(d, forKey: cle)
    }
}
