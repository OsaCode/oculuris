import AppKit

/// Tableaux des textes officiels (barème de l'article L. 1235-3 du code du travail…). Dans le texte, une rangée tient sur une ligne et ses
/// cases sont séparées par une tabulation ; l'encart et la copie en refont un vrai tableau.
enum Tableaux {
    /// Comme `texteBrut`, mais garde les tableaux.
    static func texte(_ html: String) -> String {
        let html = html.replacingOccurrences(of: "\t", with: " ")
        guard html.range(of: "<table", options: .caseInsensitive) != nil else { return texteBrut(html) }
        // Chaque tableau laisse une marque à sa place pendant le nettoyage. Le plus à l'intérieur d'abord : certains en contiennent d'autres.
        var s = html, faits: [String] = []
        while faits.count < 500, let fin = s.range(of: "</table>", options: .caseInsensitive),
              let debut = s.range(of: "<table", options: [.caseInsensitive, .backwards], range: s.startIndex..<fin.lowerBound) {
            let t = rangees(String(s[debut.lowerBound..<fin.lowerBound]), faits)
            faits.append(t)
            s.replaceSubrange(debut.lowerBound..<fin.upperBound, with: t.isEmpty ? "<br/>" : "<br/>\(marque(faits.count - 1))<br/>")
        }
        var r = texteBrut(s)
        for (i, t) in faits.enumerated().reversed() { r = r.replacingOccurrences(of: marque(i), with: t) }
        return r
    }

    private static func marque(_ i: Int) -> String { "\u{E000}\(i)\u{E001}" }

    private static func entier(_ balise: String, _ nom: String) -> Int {
        guard let r = balise.range(of: nom + "\\s*=\\s*[\"']?\\s*[0-9]+", options: [.regularExpression, .caseInsensitive]) else { return 1 }
        return min(50, max(1, Int(balise[r].filter(\.isNumber)) ?? 1))
    }

    /// Le contenu de chaque balise ouvrante trouvée par `motif`, jusqu'à la suivante.
    private static func morceaux(_ s: String, _ motif: String) -> [(balise: String, contenu: String)] {
        var zones: [Range<String.Index>] = [], i = s.startIndex
        while let r = s.range(of: motif, options: [.regularExpression, .caseInsensitive], range: i..<s.endIndex) {
            zones.append(r)
            i = r.upperBound
        }
        return zones.indices.map { k in (String(s[zones[k]]), String(s[zones[k].upperBound..<(k + 1 < zones.count ? zones[k + 1].lowerBound : s.endIndex)])) }
    }

    private static func rangees(_ html: String, _ faits: [String]) -> String {
        var grille: [[String]] = [], retenues: [Int: Int] = [:]
        for tr in morceaux(html, "<tr\\b[^>]*>") {
            var l: [String] = []
            // Une case étirée sur plusieurs rangées laisse sa place vide dans les suivantes.
            func sauter() { while let n = retenues[l.count], n > 0 { retenues[l.count] = n - 1; l.append("") } }
            for td in morceaux(tr.contenu, "<t[dh]\\b[^>]*>") {
                sauter()
                let bas = entier(td.balise, "rowspan") - 1
                for k in 0..<entier(td.balise, "colspan") {
                    if bas > 0 { retenues[l.count] = bas }
                    l.append(k == 0 ? texteBrut(td.contenu).replacingOccurrences(of: "\n+", with: "\n", options: .regularExpression) : "")
                }
            }
            sauter()
            if l.contains(where: { !$0.isEmpty }) { grille.append(l) }
        }
        let largeur = grille.map(\.count).max() ?? 0
        for i in grille.indices { grille[i] += Array(repeating: "", count: largeur - grille[i].count) }
        let utiles = (0..<largeur).filter { c in grille.contains { !$0[c].isEmpty } }
        // Une seule colonne : le tableau ne servait qu'à la mise en page.
        if utiles.count < 2 { return grille.map { l in utiles.map { l[$0] }.joined() }.joined(separator: "\n\n").replacingOccurrences(of: "\n+", with: "\n\n", options: .regularExpression) }
        return grille.map { l in
            utiles.map { c in
                var x = l[c]
                for (i, t) in faits.enumerated().reversed() { x = x.replacingOccurrences(of: marque(i), with: t) }
                return x.replacingOccurrences(of: "\\s+", with: " ", options: .regularExpression)
            }.joined(separator: "\t")
        }.joined(separator: "\n")
    }

    /// Le texte découpé en suites de lignes ordinaires et en tableaux.
    static func parties(_ s: String) -> [(tableau: Bool, lignes: [String])] {
        var r: [(tableau: Bool, lignes: [String])] = []
        for l in s.components(separatedBy: "\n") {
            let t = l.contains("\t")
            if r.last?.tableau == t { r[r.count - 1].lignes.append(l) } else { r.append((t, [l])) }
        }
        return r
    }

    /// Là où un tableau est impossible (citation Notion, Markdown, comparaison) : « 2 | 3 | 3,5 ».
    static func enLigne(_ s: String) -> String { s.replacingOccurrences(of: "\t", with: " | ") }

    /// Un tableau HTML, pour Word, Pages ou un courriel. Les cases sont déjà mises en forme.
    static func html(_ lignes: [String]) -> String {
        var h = "<table border=\"1\">"
        for l in lignes {
            h += "<tr>"
            for c in l.components(separatedBy: "\t") { h += "<td>\(c)</td>" }
            h += "</tr>"
        }
        return h + "</table>"
    }

    /// Le texte prêt à afficher, avec de vrais tableaux.
    static func misEnForme(_ s: String, _ attributs: [NSAttributedString.Key: Any]) -> NSAttributedString {
        guard s.contains("\t") else { return NSAttributedString(string: s, attributes: attributs) }
        let r = NSMutableAttributedString(string: ""), p = parties(s)
        for (i, x) in p.enumerated() {
            guard x.tableau else {
                r.append(NSAttributedString(string: x.lignes.joined(separator: "\n") + (i + 1 < p.count ? "\n" : ""), attributes: attributs))
                continue
            }
            let grille = x.lignes.map { $0.components(separatedBy: "\t") }
            let table = NSTextTable()
            table.numberOfColumns = grille.map(\.count).max() ?? 1
            table.collapsesBorders = true
            table.setContentWidth(100, type: .percentageValueType)
            for (rang, l) in grille.enumerated() {
                for (colonne, texte) in l.enumerated() {
                    let b = NSTextTableBlock(table: table, startingRow: rang, rowSpan: 1, startingColumn: colonne, columnSpan: 1)
                    b.setWidth(1, type: .absoluteValueType, for: .border)
                    b.setWidth(4, type: .absoluteValueType, for: .padding)
                    b.setBorderColor(.separatorColor)
                    let style = NSMutableParagraphStyle()
                    style.textBlocks = [b]
                    // Des nombres et des mots courts se lisent mieux centrés.
                    if grille.allSatisfy({ colonne < $0.count && $0[colonne].count < 80 }) { style.alignment = .center }
                    var a = attributs
                    a[.paragraphStyle] = style
                    r.append(NSAttributedString(string: texte + "\n", attributes: a))
                }
            }
        }
        return r
    }
}
