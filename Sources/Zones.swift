import Foundation

/// Ce qui a changé à l'écran depuis la dernière lecture, par carreaux de quelques cases, pour ne relire que ces endroits.
struct Carreaux {
    static let cote = 8
    let largeur: Int, hauteur: Int
    let colonnes: Int, rangees: Int
    /// Nombre de cases changées depuis la dernière lecture, par carreau.
    var changees: [Int]
    /// Carreaux encore en mouvement entre les deux dernières vignettes.
    var mobiles: [Bool]

    init?(_ grille: [UInt8], lue: [UInt8], precedente: [UInt8], largeur: Int, seuil: Int = 14) {
        guard largeur > 0, !grille.isEmpty, grille.count == lue.count, grille.count % largeur == 0 else { return nil }
        self.largeur = largeur
        hauteur = grille.count / largeur
        colonnes = (largeur + Self.cote - 1) / Self.cote
        rangees = (hauteur + Self.cote - 1) / Self.cote
        var c = [Int](repeating: 0, count: colonnes * rangees), m = [Bool](repeating: false, count: colonnes * rangees)
        let comparable = precedente.count == grille.count
        for y in 0..<hauteur {
            for x in 0..<largeur {
                let i = y * largeur + x, k = y / Self.cote * colonnes + x / Self.cote
                if abs(Int(grille[i]) - Int(lue[i])) > seuil { c[k] += 1 }
                if comparable, abs(Int(grille[i]) - Int(precedente[i])) > seuil { m[k] = true }
            }
        }
        changees = c
        mobiles = m
    }

    /// Carreaux à relire maintenant. `agitation` : vignettes de suite où chaque carreau a bougé. Ce qui bouge depuis longtemps (une vidéo)
    /// attend, sauf si `mouvant` ; une page qui défile aussi. Une ligne en cours de frappe est lue tout de suite.
    func choisir(agitation: [Int], mouvant: Bool) -> Set<Int> {
        let defile = mobiles.filter { $0 }.count * 5 > mobiles.count
        // Pendant un grand mouvement, même les endroits immobiles un instant (un blanc entre deux paragraphes) ne valent pas une lecture.
        if defile && !mouvant { return [] }
        return Set(changees.indices.filter { k in changees[k] > 0 && (mouvant || !mobiles[k] || agitation[k] < 10) })
    }

    func carreau(_ case_: Int) -> Int { case_ / largeur / Self.cote * colonnes + case_ % largeur / Self.cote }

    /// Zones à relire, en fractions de l'écran comptées depuis le bas, comme Vision. Une zone ne coupe jamais une ligne connue.
    /// nil : il y a trop à relire, autant lire l'écran entier.
    func zones(_ choisis: Set<Int>, lignes: [CGRect]) -> [CGRect]? {
        var reste = choisis, zones: [CGRect] = []
        while let depart = reste.first {
            reste.remove(depart)
            var pile = [depart], x0 = Int.max, x1 = 0, y0 = Int.max, y1 = 0
            while let k = pile.popLast() {
                let x = k % colonnes, y = k / colonnes
                (x0, x1, y0, y1) = (min(x0, x), max(x1, x), min(y0, y), max(y1, y))
                for v in max(0, y - 1)...min(rangees - 1, y + 1) {
                    for u in max(0, x - 1)...min(colonnes - 1, x + 1) where reste.remove(v * colonnes + u) != nil { pile.append(v * colonnes + u) }
                }
            }
            // Un carreau de marge : le texte nouveau peut dépasser un peu.
            let l = CGFloat(largeur), h = CGFloat(hauteur), c = CGFloat(Self.cote)
            let gauche = max(0, CGFloat(x0 - 1) * c / l), droite = min(1, CGFloat(x1 + 2) * c / l)
            let haut = max(0, CGFloat(y0 - 1) * c / h), bas = min(1, CGFloat(y1 + 2) * c / h)
            zones.append(CGRect(x: gauche, y: 1 - bas, width: droite - gauche, height: bas - haut))
        }
        let ecran = CGRect(x: 0, y: 0, width: 1, height: 1)
        // Le bord d'une ligne voisine ne compte pas, sinon les zones s'étendraient de ligne en ligne.
        let coeurs = lignes.map { $0.insetBy(dx: 0, dy: $0.height * 0.25) }
        // Avec les arrondis, une zone agrandie jusqu'au bord d'une ligne peut sembler ne pas la contenir : sans marge, le calcul ne finirait jamais.
        func contient(_ z: CGRect, _ l: CGRect) -> Bool {
            let e = 1e-6
            return l.minX >= z.minX - e && l.minY >= z.minY - e && l.maxX <= z.maxX + e && l.maxY <= z.maxY + e
        }
        var bouge = true, tours = 0
        while bouge {
            bouge = false
            tours += 1
            // Par sécurité : au pire, l'écran entier est relu.
            if tours > 50 { return nil }
            for i in zones.indices {
                for (ligne, coeur) in zip(lignes, coeurs) where zones[i].intersects(coeur) {
                    let entiere = ligne.insetBy(dx: -ligne.height * 0.2, dy: -ligne.height * 0.2).intersection(ecran)
                    if !contient(zones[i], entiere) {
                        zones[i] = zones[i].union(entiere)
                        bouge = true
                    }
                }
            }
            var fusion: [CGRect] = []
            for z in zones {
                if let k = fusion.firstIndex(where: { $0.intersects(z) }) {
                    fusion[k] = fusion[k].union(z)
                    bouge = true
                } else { fusion.append(z) }
            }
            zones = fusion
            if zones.reduce(0, { $0 + $1.width * $1.height }) > 0.5 { return nil }
        }
        return zones.count > 8 ? nil : zones
    }

    /// Cases de la vignette couvertes par ces zones, avec la même origine que la vignette, en haut.
    func dansZone(_ case_: Int, _ zones: [CGRect]) -> Bool {
        let p = CGPoint(x: (CGFloat(case_ % largeur) + 0.5) / CGFloat(largeur), y: 1 - (CGFloat(case_ / largeur) + 0.5) / CGFloat(hauteur))
        return zones.contains { $0.contains(p) }
    }
}

/// À quelle vitesse regarder l'écran, selon que l'on s'en sert ou non. `geste` : secondes depuis la dernière touche, le dernier clic ou défilement.
struct Rythme {
    var econome: Bool

    static var econome: Bool {
        get { UserDefaults.standard.bool(forKey: "economieEnergie") }
        set { UserDefaults.standard.set(newValue, forKey: "economieEnergie") }
    }
    /// Suit aussi le mode économie d'énergie de macOS.
    static var actuel: Rythme { Rythme(econome: econome || ProcessInfo.processInfo.isLowPowerModeEnabled) }

    /// Secondes entre deux vignettes.
    func vignettes(_ geste: Double) -> Double {
        if econome { return geste < 10 ? 0.8 : 3 }
        return geste < 10 ? 0.4 : geste < 60 ? 1 : 2
    }
    /// Secondes au moins entre deux lectures. `inutiles` : lectures de suite qui n'ont rien changé aux loupes.
    func lectures(_ geste: Double, inutiles: Int) -> Double {
        let base: Double = econome ? 2.5 : 1
        // Pendant la frappe, la ligne modifiée est lue presque en direct : c'est une toute petite partie de l'écran.
        return geste < 3 ? (econome ? 2 : 0.35) : min(econome ? 30 : 16, base * Double(1 << min(inutiles, 5)))
    }
    /// Secondes au moins entre deux lectures de l'écran entier.
    var entieres: Double { econome ? 2.5 : 1 }
    /// Attente avant la prochaine lecture. Plus il y a à lire, plus elle est longue ; relire de grandes parties n'occupe jamais plus d'un tiers du temps.
    /// `part` : fraction de l'écran à relire. `duree` : durée de la dernière lecture.
    func attente(_ geste: Double, inutiles: Int, part: Double, duree: Double) -> Double {
        if part > 0.2 { return max(entieres, min(duree * 2, 4)) }
        return max(lectures(geste, inutiles: inutiles), min(entieres, 0.35 + part * 3))
    }
    /// Cases changées à partir desquelles une lecture vaut la peine. Un chiffre tapé n'en change que quelques-unes.
    func minimum(_ geste: Double) -> Int { geste < 5 ? 2 : 8 }
    /// Secondes au moins entre deux lectures d'un endroit qui bouge sans arrêt, comme une vidéo.
    func mouvant(_ geste: Double) -> Double { econome ? 20 : 8 }
}
