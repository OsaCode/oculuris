import Foundation
#if canImport(FoundationXML)
import FoundationXML
#endif

/// Recueil officiel suisse : la Convention européenne des droits de l'homme y est publiée en français, en XML structuré et à jour.
/// La Suisse n'a pas ratifié les Protocoles n° 1, 4, 12 et 16 : ils n'y sont pas.
enum Fedlex {
    static let textes = ["0.101": "convedh", "0.101.06": "p6", "0.101.07": "p7", "0.101.093": "p13"]

    static func lire(_ curl: ([String]) -> Data?) -> [String: [ArticleTraite]] {
        let liste = textes.keys.sorted().map { "\"\($0)\"" }.joined(separator: ", ")
        let q = "PREFIX jolux: <http://data.legilux.public.lu/resource/ontology/jolux#> PREFIX skos: <http://www.w3.org/2004/02/skos/core#> "
            + "SELECT DISTINCT (STR(?n) AS ?rs) (STR(?d) AS ?jour) (STR(?u) AS ?adresse) WHERE { ?ca a jolux:ConsolidationAbstract ; jolux:classifiedByTaxonomyEntry/skos:notation ?n . FILTER(STR(?n) IN (\(liste))) "
            + "?c jolux:isMemberOf ?ca ; jolux:dateApplicability ?d ; jolux:isRealizedBy ?e . ?e jolux:language <http://publications.europa.eu/resource/authority/language/FRA> ; jolux:isEmbodiedBy ?m . "
            + "?m jolux:userFormat <https://fedlex.data.admin.ch/vocabulary/user-format/xml> ; jolux:isExemplifiedBy ?u }"
        guard let d = curl(["--data-urlencode", "query=" + q, "--data-urlencode", "format=text/csv", "https://fedlex.data.admin.ch/sparqlendpoint"]) else { return [:] }
        var choix: [String: (jour: String, adresse: String)] = [:]
        for l in OfficeUE.csv(String(decoding: d, as: UTF8.self)).dropFirst() where l.count == 3 {
            guard let id = textes[l[0]], l[1] <= aujourdhui(), l[2].hasPrefix("https://fedlex.data.admin.ch/"), l[1] > choix[id]?.jour ?? "" else { continue }
            choix[id] = (l[1], l[2])
        }
        var r: [String: [ArticleTraite]] = [:]
        for (id, c) in choix {
            guard let t = Traite.trouver("traite:" + id), let x = curl([c.adresse]), let a = articles(x, dernier: t.dernier) else { continue }
            if id == "convedh", !a[5].titre.lowercased().contains("procès équitable") { continue }
            r[id] = a
        }
        return r
    }

    static func articles(_ xml: Data, dernier: Int) -> [ArticleTraite]? {
        let l = LecteurAkoma()
        let p = XMLParser(data: xml)
        p.delegate = l
        guard p.parse() else { return nil }
        let r = (1...dernier).compactMap { n in l.articles.first { $0.num == String(n) } }
        return r.count == dernier && r.allSatisfy { !$0.texte.isEmpty } ? r : nil
    }
}

/// Akoma Ntoso, la norme XML des textes de loi : <article eId="art_6"><num/><heading/><paragraph><num/><content><p/>…
private final class LecteurAkoma: NSObject, XMLParserDelegate {
    private(set) var articles: [ArticleTraite] = []
    private var pile: [String] = [], tampon = "", repere = "", blocs: [String] = [], num: String?, titre = "", ignore = 0

    private func nom(_ s: String) -> String { s.split(separator: ":").last.map(String.init) ?? s }
    private func vider() -> String {
        defer { tampon = "" }
        return tampon.replacingOccurrences(of: "[\\s\u{a0}\u{202f}]+", with: " ", options: .regularExpression).trimmingCharacters(in: .whitespaces)
    }
    private func deposer() {
        let t = vider()
        if !t.isEmpty { blocs.append(repere + t); repere = "" }
    }

    func parser(_ parser: XMLParser, didStartElement e: String, namespaceURI: String?, qualifiedName: String?, attributes a: [String: String]) {
        let n = nom(e)
        pile.append(n)
        // Notes de bas de page
        if n == "authorialNote" || n == "noteRef" { ignore += 1; return }
        if ignore > 0 { return }
        if n == "article", num == nil {
            (num, titre, blocs, repere, tampon) = ("", "", [], "", "")
            if let id = a["eId"], let m = id.range(of: "^art_\\d+$", options: .regularExpression) { num = String(id[m].dropFirst(4)) }
        } else if num != nil, ["p", "num", "heading", "listIntroduction", "listWrapUp", "item", "blockList"].contains(n) { deposer() } else if n == "br" { tampon += " " }
    }

    func parser(_ parser: XMLParser, foundCharacters s: String) { if ignore == 0, num != nil { tampon += s } }

    func parser(_ parser: XMLParser, didEndElement e: String, namespaceURI: String?, qualifiedName: String?) {
        let n = nom(e)
        pile.removeLast()
        if n == "authorialNote" || n == "noteRef" { ignore -= 1; return }
        guard ignore == 0, num != nil else { return }
        switch n {
        case "num":
            let t = vider()
            // Sous <article>, c'est « Art. 6 » ; ailleurs, « 1. » ou « a) ».
            if pile.last == "article" {
                if num == "", let m = t.range(of: "\\d+$", options: .regularExpression) { num = String(t[m]) }
            } else if !t.isEmpty { repere += t + " " }
        case "heading":
            let t = vider()
            if pile.last == "article" { titre = t } else if !t.isEmpty { blocs.append(t) }
        case "p", "listIntroduction", "listWrapUp", "content", "paragraph", "item": deposer()
        case "article":
            deposer()
            if let x = num, !x.isEmpty, !articles.contains(where: { $0.num == x }) { articles.append(ArticleTraite(num: x, titre: titre, texte: blocs.joined(separator: "\n\n"))) }
            num = nil
        default: break
        }
    }
}
