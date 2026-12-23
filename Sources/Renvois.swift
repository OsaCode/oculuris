import Foundation

/// Les articles et arrêts cités dans le texte d'un encart, qui s'ouvrent d'un clic.
enum Renvois {
    private static func motif(_ s: String) -> NSRegularExpression { try! NSRegularExpression(pattern: s, options: [.caseInsensitive]) }

    /// « articles 5, 6 et 7 » : ce qui suit le dernier vaut pour tous.
    private static let liaison = motif("^\\s*(?:,|,?\\s*(?:et|ou|à|et à|et de|ainsi que))\\s*$")
    /// « dans sa rédaction antérieure à celle issue de l'ordonnance du 10 février 2016 », dans la même phrase.
    private static let redaction = motif("^[^;\\n]{0,90}rédaction\\s+(?:antérieure|applicable\\s+avant)[^;\\n]{0,60}(?:2016-131|10 février 2016|1er octobre 2016)")
    private static let devenu = motif("^[\\s,(]*(?:devenus?|désormais|aujourd['’]hui)\\s*(?:les?\\s|l['’])?\\s*(?:articles?\\s*)?$")
    /// « , paragraphe 1, point a), » entre le numéro et le nom du texte.
    private static let precision = motif("^(?:[\\s,]*(?:paragraphes?|points?|alinéas?|phrase|sous|§|[a-z]\\)|\\(?\\d+\\)?°?|[IVX]+\\b|premi(?:er|ère)s?|deuxième|seconde?|troisième|dernier|et\\b|ou\\b|à\\s))*[\\s,]*")
    private static let textes = "(code|loi|ordonnance|décret|règlement|directive|convention|traité|constitution|charte|protocole|arrêté|accord|décision|statuts?|annexe|livre|titre|chapitre|section|pacte|déclaration)s?\\b"
    private static let present = motif("^(?:du|de la|de l['’]|des)\\s+présente?s?\\s+" + textes)
    private static let autre = motif("^(?:du|de la|de l['’]|des)\\s*" + textes)
    private static let rappel = motif("^(?:du même|de la même|dudit|de ladite|de ce|de cet|de cette)\\s+" + textes)

    private static func trouver(_ m: NSRegularExpression, _ s: String) -> String? {
        let n = s as NSString
        guard let x = m.firstMatch(in: s, range: NSRange(location: 0, length: n.length)) else { return nil }
        return n.substring(with: x.numberOfRanges > 1 ? x.range(at: 1) : x.range).lowercased()
    }

    /// Dans le Code civil, « l'article 1231-1 » est celui du Code civil. Un renvoi dont le texte reste inconnu est laissé de côté.
    static func resoudre(_ lues: [Reference], dans texte: String, depuis source: Reference) -> [Reference] {
        let n = texte as NSString
        let refs = lues.filter { $0.debut >= 0 && $0.fin <= n.length && $0.debut < $0.fin }.sorted { $0.debut < $1.debut }
        let codifie = source.estArticle && source.nature == nil
        var dernier: Reference?
        var resultat: [Reference] = []

        /// Reprend le texte de `modele` : « article 12 » devient l'article 12 de ce texte.
        func rattacher(_ r: Reference, _ modele: Reference) -> Reference {
            var x = r
            (x.code, x.nomCode, x.nature, x.numTexte, x.ancien) = (modele.code, modele.nomCode, modele.nature, modele.numTexte, r.ancien ?? modele.ancien)
            return x
        }

        for (i, r) in refs.enumerated() {
            guard r.estArticle else {
                if r.pourvoi != nil || r.date != nil { resultat.append(r) }
                continue
            }
            if r.code != nil {
                dernier = r
                resultat.append(r)
                continue
            }
            // « 1382, devenu 1240, du code civil » : le premier numéro est celui d'avant la réforme.
            if i + 1 < refs.count, let d = refs[i + 1].code != nil ? refs[i + 1] : nil, d.debut >= r.fin,
               trouver(devenu, n.substring(with: NSRange(location: r.fin, length: d.debut - r.fin))) != nil {
                var x = rattacher(r, d)
                if d.code == "civ" { x.ancien = true }
                resultat.append(x)
                continue
            }
            var fin = r.fin
            for suivant in refs[(i + 1)...] {
                guard suivant.debut >= fin, trouver(liaison, n.substring(with: NSRange(location: fin, length: suivant.debut - fin))) != nil else { break }
                fin = suivant.fin
            }
            var suite = n.substring(with: NSRange(location: fin, length: min(120, n.length - fin)))
            if let p = trouver(precision, suite) { suite = String(suite.dropFirst(p.count)) }

            let sien = source.estArticle && source.code != nil ? source : nil
            var modele = sien
            if let genre = trouver(present, suite) {
                // « la présente loi », citée dans un code, n'est pas le code.
                let interne = ["livre", "titre", "chapitre", "section"].contains(genre)
                if !interne, (genre == "code") != codifie { modele = nil }
                if let sien, modele != nil { dernier = sien }
            } else if let genre = trouver(rappel, suite) {
                let interne = ["livre", "titre", "chapitre", "section"].contains(genre)
                if let d = dernier, (genre == "code") == (d.nature == nil), !interne { modele = d } else if !interne, !(genre == "code" && codifie) { modele = nil }
            } else if trouver(autre, suite) != nil {
                // Un texte est nommé, mais il n'a pas été reconnu : surtout pas celui de l'encart.
                modele = nil
            }
            // Un article « L. » ou « R. » appartient à un code, pas à une loi ni à un traité.
            if let m = modele, m.nature != nil, r.numero?.first?.isLetter == true { modele = nil }
            if let m = modele {
                resultat.append(rattacher(r, m))
            } else if !source.estArticle {
                // Dans un arrêt, l'encart demandera de quel texte il s'agit.
                resultat.append(r)
            }
        }
        // Avant la réforme du droit des contrats, « 1147 » n'est pas l'article 1147 d'aujourd'hui.
        let avantReforme = !source.estArticle && (source.date.map { $0 < "2016-10-01" } ?? false)
        for i in resultat.indices where resultat[i].code == "civ" && resultat[i].ancien != true {
            guard let principal = resultat[i].numero?.split(separator: "-").first.flatMap({ Int($0) }), (1100...1386).contains(principal) else { continue }
            let suite = n.substring(with: NSRange(location: resultat[i].fin, length: min(220, n.length - resultat[i].fin)))
            if avantReforme || trouver(redaction, suite) != nil { resultat[i].ancien = true }
        }
        // L'article qui se cite lui-même n'a rien à ouvrir.
        return resultat.filter { !($0.estArticle && $0.code != nil && $0.code == source.code && $0.numero == source.numero && !$0.estGroupe) }
    }

    /// Partie à souligner : « article 1231-1 » plutôt que le numéro seul.
    static func etendue(_ r: Reference, dans texte: NSString) -> NSRange {
        let debut = max(0, r.debut - 12)
        let avant = texte.substring(with: NSRange(location: debut, length: r.debut - debut)) as NSString
        let mot = avant.range(of: "\\b(?:articles?|art\\.)\\s+$", options: [.regularExpression, .caseInsensitive])
        let d = mot.location == NSNotFound ? r.debut : r.debut - mot.length
        return NSRange(location: d, length: r.fin - d)
    }
}
