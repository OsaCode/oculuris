using System;
using System.Diagnostics;
using System.IO;

namespace Oculuris;

/// <summary>Essais lancés à la main, hors de l'interface.</summary>
public static class Essais
{
    public static void Detecteur(string tests, string sortie)
    {
        var w = new StringWriter();
        using var m = new Microsoft.ClearScript.V8.V8ScriptEngine();
        m.AddHostObject("_ecrire", new Action<string>(x => w.WriteLine(x)));
        m.Execute(Oculuris.Detecteur.Script());
        m.Execute("""
            var console = { log: function() { _ecrire(Array.prototype.slice.call(arguments).map(String).join(' ')); }, error: function() { _ecrire('ERREUR ' + Array.prototype.slice.call(arguments).map(String).join(' ')); } };
            function _eq(a, b) { return JSON.stringify(a) === JSON.stringify(b); }
            var _assert = { strictEqual: function(a, b, m) { if (a !== b) throw new Error('attendu ' + JSON.stringify(b) + ', obtenu ' + JSON.stringify(a) + ' : ' + m); },
                deepStrictEqual: function(a, b, m) { if (!_eq(a, b)) throw new Error('attendu ' + JSON.stringify(b) + ', obtenu ' + JSON.stringify(a) + ' : ' + m); },
                ok: function(a, m) { if (!a) throw new Error('faux : ' + m); } };
            _assert.equal = _assert.strictEqual;
            function require(p) { return p === 'assert' ? _assert : DetecteurJuridique; }
            var process = { exit: function(c) { throw new Error('__fin ' + c); } };
            """);
        try { m.Execute(File.ReadAllText(tests)); }
        catch (Exception e) { w.WriteLine(e.Message.Contains("__fin") ? "fin : " + e.Message : "EXCEPTION " + e.Message); }
        File.WriteAllText(sortie, w.ToString());
    }

    public static void Ocr(string sortie)
    {
        var w = new StringWriter();
        w.WriteLine($"Langue : {Oculuris.Ocr.Moteur?.RecognizerLanguage.LanguageTag}, max {Windows.Media.Ocr.OcrEngine.MaxImageDimension}");
        foreach (var e in System.Windows.Forms.Screen.AllScreens)
        {
            var b = e.Bounds;
            var chrono = Stopwatch.StartNew();
            var petite = Capture.Prendre(b, 320, Math.Max(1, 320 * b.Height / b.Width));
            var t1 = chrono.ElapsedMilliseconds;
            var image = Capture.Prendre(b, b.Width, b.Height)!;
            var t2 = chrono.ElapsedMilliseconds;
            var lignes = Oculuris.Ocr.Lire(image).GetAwaiter().GetResult();
            var t3 = chrono.ElapsedMilliseconds;
            w.WriteLine($"== {e.DeviceName} {b} échelle {Natif.Echelle(e)} : vignette {t1} ms, capture {t2 - t1} ms, OCR {t3 - t2} ms, {lignes.Count} lignes");
        }
        File.WriteAllText(sortie, w.ToString());
    }
}

public static class EssaisRecherche
{
    public static void Chercher(string texte, string sortie)
    {
        var w = new StringWriter();
        try
        {
            var d = Oculuris.Detecteur.Creer(Oculuris.Detecteur.Script())!;
            d.Configurer(Abreviation.Toutes);
            var refs = d.Detecter(texte, "");
            w.WriteLine($"{refs.Count} références");
            var b = new Bibliotheque();
            foreach (var r in refs)
            {
                var chrono = Stopwatch.StartNew();
                w.WriteLine($"== {r.Titre} ({r.Cle})");
                var t = b.Chercher(r);
                if (!t.Wait(TimeSpan.FromSeconds(60))) { w.WriteLine("BLOQUÉ après 60 s"); continue; }
                var c = t.Result;
                w.WriteLine($"{chrono.ElapsedMilliseconds} ms trouvé={c.Trouve} titre={c.Titre} periode={c.Periode} lien={c.Lien}");
                w.WriteLine(string.Join(" | ", c.Details));
                w.WriteLine(c.Corps.Length > 300 ? c.Corps[..300] : c.Corps);
            }
        }
        catch (Exception e) { w.WriteLine("EXCEPTION " + e); }
        File.WriteAllText(sortie, w.ToString());
    }
}

public static class EssaiVerre
{
    public static void Montrer()
    {
        var app = new System.Windows.Application { ShutdownMode = System.Windows.ShutdownMode.OnExplicitShutdown };
        app.Startup += (_, _) =>
        {
            var f = new FenetreVerre();
            f.Fond.Child = new System.Windows.Controls.TextBlock { Text = "Essai du verre — Article 1240, Code civil", FontSize = 20, Margin = new System.Windows.Thickness(20), Foreground = Theme.Texte };
            f.Montrer();
            f.Placer(new System.Windows.Rect(2950, 250, 800, 300));
            var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(20) };
            t.Tick += (_, _) => app.Shutdown();
            t.Start();
        };
        app.Run();
    }
}
