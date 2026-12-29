// Photographie les encarts de l'application, sans rien montrer à l'écran. Compilé avec les sources par captures.sh.
import AppKit

/// Définie dans main.swift, que ce programme remplace.
func redemarrer() {}

@MainActor func attendre(_ s: Double) {
    // Les fenêtres restent transparentes et laissent passer les clics.
    let fin = Date().addingTimeInterval(s)
    while Date() < fin {
        for w in NSApp.windows { w.alphaValue = 0; w.ignoresMouseEvents = true }
        RunLoop.main.run(until: Date().addingTimeInterval(0.05))
    }
}

@MainActor func bouton(_ v: NSView, _ action: String) -> NSButton? {
    if let b = v as? NSButton, b.action == Selector(action) { return b }
    return v.subviews.lazy.compactMap { bouton($0, action) }.first
}

@MainActor func photographier(_ v: NSView, _ fichier: String) {
    v.layoutSubtreeIfNeeded()
    let l = Int(v.bounds.width * 2), h = Int(v.bounds.height * 2)
    guard let vue = v.bitmapImageRepForCachingDisplay(in: v.bounds),
          let image = NSBitmapImageRep(bitmapDataPlanes: nil, pixelsWide: l, pixelsHigh: h, bitsPerSample: 8, samplesPerPixel: 4, hasAlpha: true, isPlanar: false,
                                       colorSpaceName: .deviceRGB, bytesPerRow: 0, bitsPerPixel: 0) else { return print("vide :", fichier) }
    image.size = v.bounds.size
    v.cacheDisplay(in: v.bounds, to: vue)
    NSGraphicsContext.saveGraphicsState()
    NSGraphicsContext.current = NSGraphicsContext(bitmapImageRep: image)
    NSBezierPath(roundedRect: v.bounds, xRadius: 14, yRadius: 14).addClip()
    NSColor.windowBackgroundColor.setFill()
    v.bounds.fill()
    vue.draw(in: v.bounds)
    NSGraphicsContext.restoreGraphicsState()
    try! image.representation(using: .png, properties: [:])!.write(to: URL(fileURLWithPath: fichier))
    print(fichier, v.bounds.size)
}

MainActor.assumeIsolated {
    // Deux passages : avec les sources, puis « vide », pour les encarts d'une source absente.
    let dossier = CommandLine.arguments[1], vide = CommandLine.arguments.contains("vide"), app = NSApplication.shared
    app.setActivationPolicy(.prohibited)
    app.appearance = NSAppearance(named: .aqua)
    // Mêmes dimensions quel que soit l'écran, et des lignes assez courtes pour rester lisibles dans une colonne du README.
    let ecran = NSScreen.main!.visibleFrame
    UserDefaults.standard.register(defaults: ["largeurMaxEncart": 640 / ecran.width, "hauteurMaxEncart": 420 / ecran.height])
    let detecteur = Detecteur(script: try! String(contentsOfFile: "detecteur.js", encoding: .utf8))!
    for ligne in try! String(contentsOfFile: "images/encarts/liste.txt", encoding: .utf8).split(separator: "\n") where !ligne.hasPrefix("#") {
        let c = ligne.split(separator: "|").map { $0.trimmingCharacters(in: .whitespaces) }
        if c.count == 4, (c[3] == "sans source") != vide { continue }
        guard c.count == 4, let r = detecteur.detecter(c[2], codeParDefaut: "").first else { print("pas reconnu :", ligne); continue }
        let encarts = Encarts(bibliotheque: Bibliotheque(), codes: detecteur.codes)
        encarts.citer = { t, r in t.utf16.count > 200_000 ? [] : Renvois.resoudre(detecteur.detecter(t, codeParDefaut: ""), dans: t, depuis: r) }
        encarts.relire = { detecteur.detecter($0, codeParDefaut: "").first }
        encarts.montrer(r, pres: NSRect(x: 500, y: 900, width: 10, height: 10))
        attendre(1.5)
        guard let f = app.windows.first(where: { $0.isVisible && $0 is FenetreEncart }), let v = f.contentView else { print("pas d'encart :", c[0]); continue }
        if let action = ["partie": "monter", "avant": "versionAvant", "comparer": "basculerComparaison"][c[3]] {
            guard let b = bouton(v, action), !b.isHidden else { print("pas de bouton :", c[0]); f.orderOut(nil); continue }
            b.performClick(nil)
            attendre(1.5)
        }
        photographier(v, dossier + "/" + c[0] + ".png")
        f.orderOut(nil)
    }
    exit(0)
}
