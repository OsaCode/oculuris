import AppKit
import ScreenCaptureKit
import Vision

struct Trouvaille {
    var reference: Reference
    /// Coin haut droit de la mention, en coordonnées d'écran AppKit.
    var point: CGPoint
    /// Cases de la vignette couvertes par la mention.
    var cases: [Int]
    /// Petite image de la mention, gardée en mémoire tant que la loupe est affichée.
    var vignette: CGImage?
    /// Nombre de lectures de suite qui ne l'ont pas retrouvée, alors que l'image n'a pas changé à cet endroit.
    var absences = 0
}

/// Deux lectures d'un même texte immobile donnent des cadres un peu différents. Une loupe déjà posée garde alors sa place, pour ne pas
/// trembler. `anciennes` : mentions dont l'image n'a pas changé depuis.
func stabiliser(_ nouvelles: [Trouvaille], _ anciennes: [Trouvaille]) -> [Trouvaille] {
    var libres = anciennes
    return nouvelles.map { n in
        func ecart(_ a: Trouvaille) -> CGFloat { abs(a.point.x - n.point.x) + abs(a.point.y - n.point.y) }
        let proches = libres.indices.filter { i in
            let a = libres[i]
            return a.reference.cle == n.reference.cle && abs(a.point.x - n.point.x) < 12 && abs(a.point.y - n.point.y) < 7
        }
        guard let i = proches.min(by: { ecart(libres[$0]) < ecart(libres[$1]) }) else { return n }
        var t = n
        (t.point, t.cases) = (libres[i].point, libres[i].cases)
        libres.remove(at: i)
        return t
    }
}

/// Une ligne de texte lue à l'écran. Elle est gardée tant que l'image n'y change pas.
struct LigneLue {
    var texte: VNRecognizedText
    /// Partie de l'écran où elle a été lue, et son cadre : en fractions de l'écran, depuis le bas.
    var zone: CGRect
    var cadre: CGRect

    init(_ t: VNRecognizedText, _ boite: CGRect, zone: CGRect) {
        texte = t
        self.zone = zone
        cadre = Self.placer(boite, zone)
    }
    static func placer(_ b: CGRect, _ z: CGRect) -> CGRect {
        CGRect(x: z.minX + b.minX * z.width, y: z.minY + b.minY * z.height, width: b.width * z.width, height: b.height * z.height)
    }
    func cadre(de plage: Range<String.Index>) -> CGRect? { (try? texte.boundingBox(for: plage)).flatMap { $0 }.map { Self.placer($0.boundingBox, zone) } }
}

/// Regarde les écrans, repère les références et signale où poser les loupes.
@MainActor
final class Guetteur {
    private struct Etat {
        var precedente: [UInt8] = []
        var lue: [UInt8] = []
        var derniereLecture = Date.distantPast
        var trouvailles: [Trouvaille] = []
        var lignes: [LigneLue] = []
        var lectureMouvante = Date.distantPast
        var lectureEntiere = Date.distantPast
        /// Lectures de suite qui n'ont rien changé aux loupes.
        var inutiles = 0
        var duree = 0.0
        /// Vignettes de suite où chaque carreau a bougé.
        var agitation: [Int] = []
    }

    private let detecteur: Detecteur
    private var etats: [CGDirectDisplayID: Etat] = [:]
    private var filtres: [(ecran: SCDisplay, filtre: SCContentFilter)] = []
    private var filtresDu = Date.distantPast
    private var tache: Task<Void, Never>?
    private let largeur = 320

    var codeParDefaut = ""
    var quandChange: (([Trouvaille]) -> Void)?
    var quandErreur: ((Error) -> Void)?

    init(detecteur: Detecteur) { self.detecteur = detecteur }

    var actif: Bool { tache != nil }

    func demarrer() {
        guard tache == nil else { return }
        etats = [:]
        filtresDu = .distantPast
        tache = Task { [weak self] in
            var dernier = Date.distantPast
            while !Task.isCancelled {
                guard let self else { return }
                // Tout ce qui serait lu pendant un défilement serait déjà faux : les loupes sont cachées, il suffit d'attendre.
                // L'heure vient des défilements reçus : sur macOS 27, le compteur du système ne descend pas sous 0,55 s (voir `depuis`).
                if Reactivite.actif, Date() < self.masqueJusqua {
                    try? await Task.sleep(nanoseconds: 150_000_000)
                    continue
                }
                let geste = Self.depuis([.keyDown, .leftMouseDown, .rightMouseDown, .scrollWheel]), rythme = Rythme.actuel
                // Sans geste récent, l'écran est regardé moins souvent ; le premier geste rend aussitôt la cadence normale.
                let attente = rythme.vignettes(geste)
                guard geste < 0.5 || Date().timeIntervalSince(dernier) >= attente - 0.05 else {
                    try? await Task.sleep(nanoseconds: 400_000_000)
                    continue
                }
                dernier = Date()
                do { try await self.tour(geste, rythme) } catch {
                    if !Task.isCancelled { self.quandErreur?(error) }
                    self.filtresDu = .distantPast
                    try? await Task.sleep(nanoseconds: 3_000_000_000)
                }
                try? await Task.sleep(nanoseconds: rythme.econome ? 800_000_000 : 400_000_000)
            }
        }
    }

    /// Secondes depuis le dernier de ces gestes. Sur macOS 27, jamais moins de 0,55 environ : ne pas s'en servir pour des délais plus courts.
    static func depuis(_ gestes: [CGEventType]) -> Double {
        gestes.map { CGEventSource.secondsSinceLastEventType(.combinedSessionState, eventType: $0) }.min() ?? 0
    }

    /// Un écran a été branché, retiré ou redimensionné.
    func ecransChanges() { filtresDu = .distantPast }

    func arreter() {
        tache?.cancel()
        tache = nil
        etats = [:]
        quandChange?([])
    }

    // MARK: Masquage immédiat (voir Reactivite.swift)

    private var masqueJusqua = Date.distantPast
    private var zoneMasquee: NSRect?
    private var dernierMouvement = Date.distantPast
    private var aReafficher = false

    /// Un défilement vient d'avoir lieu, et ses loupes sont encore cachées.
    var masquageEnCours: Bool { aReafficher && Date() < masqueJusqua }

    /// Cache les loupes de cette zone, ou toutes, jusqu'à ce que le mouvement s'arrête.
    func masquer(_ zone: NSRect?) {
        guard actif else { return }
        zoneMasquee = zone.map { $0.insetBy(dx: -4, dy: -4) }
        prolongerMasquage()
        aReafficher = true
        publier()
    }

    func prolongerMasquage() {
        dernierMouvement = Date()
        masqueJusqua = dernierMouvement.addingTimeInterval(0.25)
    }

    /// Compare l'écran sans attendre le prochain tour, et retire les loupes dont le texte a bougé.
    func verifierVite() {
        guard actif else { return }
        Task {
            for pause in [60_000_000, 200_000_000] as [UInt64] {
                try? await Task.sleep(nanoseconds: pause)
                for (ecran, filtre) in filtres {
                    let hauteur = max(1, largeur * ecran.height / max(1, ecran.width))
                    guard let image = try? await capturer(filtre, largeur, hauteur), let grille = gris(image, largeur, hauteur), actif,
                          var e = etats[ecran.displayID], e.lue.count == grille.count else { continue }
                    let avant = e.trouvailles.count
                    retirer(&e, grille)
                    guard e.trouvailles.count != avant else { continue }
                    etats[ecran.displayID] = e
                    publier()
                }
            }
        }
    }

    /// Une loupe disparaît dès que le texte sous elle a bougé.
    private func retirer(_ e: inout Etat, _ grille: [UInt8]) {
        // L'écran a changé de taille : les anciennes cases ne correspondent plus à rien.
        guard e.lue.count == grille.count else {
            e.trouvailles = []
            return
        }
        e.trouvailles.removeAll { t in
            let bougees = t.cases.filter { abs(Int(grille[$0]) - Int(e.lue[$0])) > 14 }.count
            return bougees * 3 > t.cases.count
        }
    }

    /// Force une nouvelle lecture, par exemple après un changement de réglage.
    func relire() { etats = [:] }

    private func tour(_ geste: Double, _ rythme: Rythme) async throws {
        let debutTour = Date()
        if Date().timeIntervalSince(filtresDu) > 60 { try await actualiserFiltres() }
        for (ecran, filtre) in filtres {
            let hauteur = max(1, largeur * ecran.height / max(1, ecran.width))
            let petite = try await capturer(filtre, largeur, hauteur)
            guard let grille = gris(petite, largeur, hauteur), !Task.isCancelled else { continue }
            var e = etats[ecran.displayID] ?? Etat()
            let avant = e.trouvailles.count

            retirer(&e, grille)
            let carreaux = Carreaux(grille, lue: e.lue, precedente: e.precedente, largeur: largeur)
            e.precedente = grille
            let maintenant = Date()
            var choisis = Set<Int>(), cases = 0, mouvant = false
            if let c = carreaux {
                if e.agitation.count != c.mobiles.count { e.agitation = c.mobiles.map { _ in 0 } }
                for k in c.mobiles.indices { e.agitation[k] = c.mobiles[k] ? e.agitation[k] + 1 : 0 }
                mouvant = maintenant.timeIntervalSince(e.lectureMouvante) > rythme.mouvant(geste)
                choisis = c.choisir(agitation: e.agitation, mouvant: mouvant)
                cases = choisis.reduce(0) { $0 + c.changees[$1] }
                // Une mention gardée de mémoire est vite relue, pour être confirmée ou abandonnée.
                for t in e.trouvailles where t.absences > 0 {
                    choisis.formUnion(t.cases.map(c.carreau))
                    cases += 8
                }
            }
            etats[ecran.displayID] = e
            if e.trouvailles.count != avant { publier() }

            let part = carreaux.map { Double(choisis.count) / Double(max(1, $0.changees.count)) } ?? 1
            let nouveau = carreaux == nil || cases >= rythme.minimum(geste) || (e.trouvailles.count != avant && !choisis.isEmpty)
            if nouveau && maintenant.timeIntervalSince(e.derniereLecture) > rythme.attente(geste, inutiles: e.inutiles, part: part, duree: e.duree) {
                // Une lecture entière de temps en temps, pour ne pas laisser durer une erreur.
                let entiere = maintenant.timeIntervalSince(e.lectureEntiere) > 300
                let zones = entiere ? nil : carreaux?.zones(choisis, lignes: e.lignes.map(\.cadre))
                let debut = Date()
                let (lues, lignes) = try await lire(ecran, filtre, hauteur, zones: zones, connues: e.lignes)
                guard !Task.isCancelled else { return }
                // Un défilement pendant la lecture la rend fausse : on recommencera une fois l'écran calme.
                if dernierMouvement > debut { continue }
                func marques(_ l: [Trouvaille]) -> Set<String> { Set(l.map { "\($0.reference.cle) \($0.cases.first ?? 0)" }) }
                let avantLecture = marques(e.trouvailles)
                e.trouvailles = stabiliser(fusionner(e.trouvailles, lues, cases: \.cases, reference: \.reference, absences: \.absences), e.trouvailles)
                e.inutiles = marques(e.trouvailles) == avantLecture && geste >= 3 ? e.inutiles + 1 : 0
                e.lignes = lignes
                if let zones, let c = carreaux {
                    // Seul ce qui vient d'être relu est à jour ; le reste sera relu à son tour.
                    for i in grille.indices where c.dansZone(i, zones) { e.lue[i] = grille[i] }
                } else {
                    e.lue = grille
                    e.lectureEntiere = Date()
                }
                // Une ligne gardée de mémoire a pu changer sans être relue : pas de loupe dessus en attendant.
                retirer(&e, grille)
                e.derniereLecture = Date()
                e.duree = Date().timeIntervalSince(debut)
                if let c = carreaux, mouvant, choisis.contains(where: { c.mobiles[$0] }) { e.lectureMouvante = Date() }
                etats[ecran.displayID] = e
                publier()
            }
        }
        // Le mouvement était fini avant ce tour, donc l'écran a été comparé depuis : ce qui n'a pas bougé revient.
        if aReafficher && masqueJusqua <= debutTour {
            aReafficher = false
            publier()
        }
    }

    /// La reconnaissance se fait sur ce Mac, hors du fil principal pour ne pas bloquer le menu.
    /// `presse` : quelqu'un attend le résultat. Sinon, la priorité basse confie le travail aux cœurs économes : environ quatre fois moins
    /// d'énergie, pour une durée à peu près doublée. Une file, et non une tâche : attendre une tâche remonterait sa priorité.
    private static func reconnaitre(_ image: CGImage, presse: Bool) async throws -> [VNRecognizedTextObservation] {
        try await withCheckedThrowingContinuation { suite in
            DispatchQueue.global(qos: presse ? .userInitiated : .background).async { suite.resume(with: Result { try lireTexte(image) }) }
        }
    }

    private nonisolated static func lireTexte(_ image: CGImage) throws -> [VNRecognizedTextObservation] {
        let demande = VNRecognizeTextRequest()
        demande.recognitionLevel = .accurate
        demande.recognitionLanguages = ["fr-FR"]
        demande.usesLanguageCorrection = false
        try VNImageRequestHandler(cgImage: image, options: [:]).perform([demande])
        return demande.results ?? []
    }

    /// Relit la mention deux fois en l'agrandissant, pour rattraper un chiffre mal lu.
    func verifier(_ t: Trouvaille) async -> Reference {
        guard let image = t.vignette else { return t.reference }
        var relectures: [[Reference]] = []
        for zoom in [2, 3] {
            let l = image.width * zoom, h = image.height * zoom
            guard let grande = Self.dessiner(image, l, h), let lus = try? await Self.reconnaitre(grande, presse: true) else { continue }
            let lignes = lus.compactMap { o in o.topCandidates(1).first.map { Ligne(texte: $0.string, cadre: o.boundingBox) } }
            let texte = ordonner(lignes, rapport: CGFloat(l) / CGFloat(h)).map { $0.separateur + lignes[$0.indice].texte }.joined()
            relectures.append(detecteur.detecter(texte, codeParDefaut: codeParDefaut))
        }
        var r = departager(t.reference, relectures)
        r.contexte = r.contexte ?? t.reference.contexte
        r.nom = r.nom ?? t.reference.nom
        r.voisinage = t.reference.voisinage ?? r.voisinage
        return r
    }

    /// Copie agrandie.
    private static func dessiner(_ image: CGImage, _ l: Int, _ h: Int) -> CGImage? {
        guard let c = CGContext(data: nil, width: l, height: h, bitsPerComponent: 8, bytesPerRow: 0, space: CGColorSpaceCreateDeviceRGB(),
                                bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue) else { return nil }
        c.interpolationQuality = .high
        c.draw(image, in: CGRect(x: 0, y: 0, width: l, height: h))
        return c.makeImage()
    }

    /// Découpe les lignes de la mention, plus une au-dessus et une en dessous pour le contexte.
    private func decouper(_ image: CGImage, _ cadres: [CGRect]) -> CGImage? {
        guard let premier = cadres.first else { return nil }
        let u = cadres.dropFirst().reduce(premier) { $0.union($1) }
        let marge = premier.height * 1.6
        let l = CGFloat(image.width), h = CGFloat(image.height)
        let zone = CGRect(x: u.minX * l - marge * h, y: (1 - u.maxY - marge) * h, width: u.width * l + 2 * marge * h, height: (u.height + 2 * marge) * h)
            .intersection(CGRect(x: 0, y: 0, width: l, height: h)).integral
        guard !zone.isEmpty, let morceau = image.cropping(to: zone) else { return nil }
        // Redessinée pour ne pas retenir l'image de l'écran entier en mémoire.
        return Self.dessiner(morceau, morceau.width, morceau.height)
    }

    /// « ¤ » sépare les paragraphes dans le texte recomposé.
    private func voisinage(_ texte: String, _ debut: Int, _ fin: Int) -> [String] {
        let u = Array(texte.utf16)
        guard debut <= fin, fin <= u.count else { return ["", ""] }
        func morceau(_ a: Int, _ b: Int) -> String { String(decoding: u[max(0, a)..<min(u.count, b)], as: UTF16.self) }
        let avant = morceau(debut - 2000, debut), apres = morceau(fin, fin + 800)
        let proche = (avant.components(separatedBy: "¤").last ?? "").suffix(700) + " " + (apres.components(separatedBy: "¤").first ?? "").prefix(400)
        return [String(proche), avant + " " + apres]
    }

    private func extrait(_ texte: String, _ a: Int, _ b: Int) -> String {
        let u = Array(texte.utf16)
        let debut = max(0, a), fin = min(u.count, b)
        guard debut < fin else { return "" }
        return String(decoding: u[debut..<fin], as: UTF16.self).replacingOccurrences(of: "\n", with: " ")
            .replacingOccurrences(of: " +", with: " ", options: .regularExpression)
    }

    private func publier() {
        var l = etats.values.flatMap(\.trouvailles)
        if aReafficher { l.removeAll { zoneMasquee?.contains($0.point) ?? true } }
        quandChange?(l)
    }

    private func actualiserFiltres() async throws {
        let contenu = try await SCShareableContent.excludingDesktopWindows(false, onScreenWindowsOnly: true)
        let moi = contenu.applications.filter { $0.processID == ProcessInfo.processInfo.processIdentifier }
        filtres = contenu.displays.map { ($0, SCContentFilter(display: $0, excludingApplications: moi, exceptingWindows: [])) }
        let presents = Set(contenu.displays.map(\.displayID))
        etats = etats.filter { presents.contains($0.key) }
        filtresDu = Date()
    }

    private func capturer(_ filtre: SCContentFilter, _ l: Int, _ h: Int) async throws -> CGImage {
        let c = SCStreamConfiguration()
        c.width = l
        c.height = h
        c.showsCursor = false
        return try await SCScreenshotManager.captureImage(contentFilter: filtre, configuration: c)
    }

    private func gris(_ image: CGImage, _ l: Int, _ h: Int) -> [UInt8]? {
        var pixels = [UInt8](repeating: 0, count: l * h)
        let ok = pixels.withUnsafeMutableBytes { p -> Bool in
            guard let c = CGContext(data: p.baseAddress, width: l, height: h, bitsPerComponent: 8, bytesPerRow: l,
                                    space: CGColorSpaceCreateDeviceGray(), bitmapInfo: CGImageAlphaInfo.none.rawValue) else { return false }
            c.draw(image, in: CGRect(x: 0, y: 0, width: l, height: h))
            return true
        }
        return ok ? pixels : nil
    }

    private func lire(_ ecran: SCDisplay, _ filtre: SCContentFilter, _ hauteurGrille: Int, zones: [CGRect]?, connues: [LigneLue]) async throws -> ([Trouvaille], [LigneLue]) {
        let cle = NSDeviceDescriptionKey("NSScreenNumber")
        guard let nsEcran = NSScreen.screens.first(where: { ($0.deviceDescription[cle] as? NSNumber)?.uint32Value == ecran.displayID }) else { return ([], []) }
        let echelle = nsEcran.backingScaleFactor
        let image = try await capturer(filtre, Int(CGFloat(ecran.width) * echelle), Int(CGFloat(ecran.height) * echelle))

        // La reconnaissance du texte est de loin ce qui coûte le plus : elle ne porte que sur les zones changées.
        var candidats = zones.map { z in connues.filter { l in !z.contains { $0.contains(CGPoint(x: l.cadre.midX, y: l.cadre.midY)) } } } ?? []
        let gardees = candidats
        let l = CGFloat(image.width), h = CGFloat(image.height)
        for z in zones ?? [CGRect(x: 0, y: 0, width: 1, height: 1)] {
            let pixels = CGRect(x: z.minX * l, y: (1 - z.maxY) * h, width: z.width * l, height: z.height * h).integral.intersection(CGRect(x: 0, y: 0, width: l, height: h))
            // Vision refuse les images minuscules.
            guard pixels.width > 8, pixels.height > 8, let morceau = zones == nil ? image : image.cropping(to: pixels) else { continue }
            let zone = CGRect(x: pixels.minX / l, y: 1 - pixels.maxY / h, width: pixels.width / l, height: pixels.height / h)
            for o in try await Self.reconnaitre(morceau, presse: false) {
                guard let t = o.topCandidates(1).first else { continue }
                let lue = LigneLue(t, o.boundingBox, zone: zone)
                // Un bout de ligne voisine aperçu au bord : elle est déjà connue en entier.
                let deja = gardees.contains { g in
                    let i = g.cadre.intersection(lue.cadre)
                    return !i.isNull && i.width * i.height > lue.cadre.width * lue.cadre.height * 0.3
                }
                if !deja { candidats.append(lue) }
            }
        }
        let lignes = candidats.map { Ligne(texte: $0.texte.string, cadre: $0.cadre) }
        var texte = ""
        var debuts: [(indice: Int, debut: Int, fin: Int)] = []
        for (i, separateur) in ordonner(lignes, rapport: CGFloat(ecran.width) / CGFloat(ecran.height)) {
            texte += separateur
            let debut = texte.utf16.count
            texte += lignes[i].texte
            debuts.append((i, debut, texte.utf16.count))
        }

        let f = nsEcran.frame
        let trouvees: [Trouvaille] = detecteur.detecter(texte, codeParDefaut: codeParDefaut).compactMap { trouvee in
            var r = trouvee
            if !r.estArticle && r.pourvoi == nil { r.voisinage = voisinage(texte, r.debut, r.fin) }
            if r.codeSuppose == true { r.contexte = extrait(texte, r.debut - 25, r.ancre + 30) }
            if r.estArticle && r.code == nil && codeParDefaut != Reglages.demander { return nil }
            // La loupe va à la fin de la mention, sur la ligne où elle se termine.
            guard let l = debuts.last(where: { $0.debut < r.ancre }) else { return nil }
            let debut = max(r.debut, l.debut) - l.debut
            let fin = min(r.ancre, l.fin) - l.debut
            guard fin > debut else { return nil }
            let candidat = candidats[l.indice]
            var b = candidat.cadre
            if let plage = Range(NSRange(location: debut, length: fin - debut), in: candidat.texte.string),
               let precis = candidat.cadre(de: plage) { b = precis }
            let x0 = max(0, Int(b.minX * CGFloat(largeur))), x1 = min(largeur - 1, Int(b.maxX * CGFloat(largeur)))
            let y0 = max(0, Int((1 - b.maxY) * CGFloat(hauteurGrille))), y1 = min(hauteurGrille - 1, Int((1 - b.minY) * CGFloat(hauteurGrille)))
            guard x0 <= x1, y0 <= y1 else { return nil }
            var cases: [Int] = []
            for y in y0...y1 { for x in x0...x1 { cases.append(y * largeur + x) } }
            return Trouvaille(reference: r, point: CGPoint(x: f.minX + b.maxX * f.width, y: f.minY + b.maxY * f.height), cases: cases,
                              vignette: decouper(image, debuts.filter { $0.debut < r.ancre && $0.fin > r.debut }.map { candidats[$0.indice].cadre }))
        }
        return (trouvees, candidats)
    }
}
