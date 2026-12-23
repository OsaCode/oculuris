import Foundation

/// Grands arrêts trop anciens pour les bases officielles, qui ne contiennent presque rien d'avant 1960.
/// Seul l'attendu de principe est gardé ici. Pour en ajouter un, vérifier son texte dans plusieurs sources.
struct ArretAncien {
    var nom: String
    var formation: String
    var date: String
    var parties: String
    var texte: String
    var source: String

    static let tous = [
        ArretAncien(nom: "Caquelard", formation: "Chambre des requêtes", date: "1834-02-13", parties: "Caquelard c. Lemoine",
                    texte: "Attendu, en droit, que les articles 544, 546 et 552 du Code civil sont déclaratifs du droit commun relativement à la nature et aux effets de la propriété, mais ne sont pas prohibitifs ; que ni ces articles, ni aucune autre loi, n'excluent les diverses modifications et décompositions dont le droit ordinaire de propriété est susceptible.",
                    source: "https://www.infn.fr/wp-content/uploads/2024/06/Support-conference-DJS.pdf"),
        ArretAncien(nom: "Canal de Craponne", formation: "Chambre civile", date: "1876-03-06", parties: "Commune de Pélissanne et marquis de Galliffet",
                    texte: "Dans aucun cas, il n'appartient aux tribunaux, quelque équitable que puisse apparaître leur décision, de prendre en considération le temps et les circonstances pour modifier les conventions des parties et substituer des clauses nouvelles à celles qui ont été librement acceptées par les contractants.",
                    source: "https://mafr.fr/IMG/pdf/canal_de_craponne.pdf"),
        ArretAncien(nom: "Jand'heur", formation: "Chambres réunies", date: "1930-02-13", parties: "Veuve Jand'heur c. Les Galeries belfortaises",
                    texte: "Attendu que la présomption de responsabilité établie par cet article à l'encontre de celui qui a sous sa garde la chose inanimée qui a causé un dommage à autrui ne peut être détruite que par la preuve d'un cas fortuit ou de force majeure ou d'une cause étrangère qui ne lui soit pas imputable ; qu'il ne suffit pas de prouver qu'il n'a commis aucune faute ou que la cause du fait dommageable est demeurée inconnue.",
                    source: "https://gdroit.fr/grands-arrets/arret-jand-heur/"),
        ArretAncien(nom: "Mercier", formation: "Chambre civile", date: "1936-05-20", parties: "Docteur Nicolas c. époux Mercier",
                    texte: "Mais attendu qu'il se forme entre le médecin et son client un véritable contrat comportant, pour le praticien, l'engagement, sinon, bien évidemment, de guérir le malade, ce qui n'a d'ailleurs jamais été allégué, du moins de lui donner des soins, non pas quelconques, ainsi que paraît l'énoncer le moyen du pourvoi, mais consciencieux, attentifs et, réserve faite de circonstances exceptionnelles, conformes aux données acquises de la science.",
                    source: "https://www.revuegeneraledudroit.eu/Blog/Decisions/Cour-de-Cassation-Civ-20-Mai-1936-Mercier"),
    ]

    /// Une chambre différente désigne un autre arrêt du même jour ; une chambre absente n'empêche rien.
    static func trouver(_ r: Reference) -> ArretAncien? {
        guard !r.estArticle, r.pourvoi == nil, let jour = r.date.flatMap(dateISO) else { return nil }
        return tous.first { $0.date == jour && (r.formation == nil || r.formation == $0.formation) }
    }

    var contenu: Contenu {
        var c = Contenu(titre: ["Cour de cassation", formation, dateLisible(date)].compactMap { $0 }.joined(separator: ", "),
                        details: ["Arrêt connu sous le nom de \(nom)", parties,
                                  "Extrait seulement : cet arrêt est trop ancien pour les bases officielles"],
                        corps: "ATTENDU DE PRINCIPE\n\(texte)", lien: URL(string: source), nomLien: "Voir la source", trouve: true)
        c.citation = Citation(texte: texte, lien: source, formation: formation, date: date)
        return c
    }
}
