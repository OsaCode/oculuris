using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Oculuris;

/// <summary>Essais lancés à la main, hors de l'interface.</summary>
public static class Essais
{
    /// <summary>Durée des captures par duplication du bureau et par GDI, et mémoire utilisée.</summary>
    public static void Capture_(string sortie)
    {
        var w = new StringWriter();
        var e = System.Windows.Forms.Screen.PrimaryScreen!.Bounds;
        int h = 320 * e.Height / e.Width;
        void Mesure(string nom, Func<object?> f, int fois)
        {
            var c = Stopwatch.StartNew();
            object? r = null;
            for (int i = 0; i < fois; i++) { r = f(); Thread.Sleep(200); }
            w.WriteLine($"{nom} : {(c.Elapsed.TotalMilliseconds - 200 * fois) / fois:0.0} ms {(r == null ? "(null)" : "")}");
        }
        Mesure("grille, premiere", () => Oculuris.Capture.Grille(e, 320, h), 1);
        Mesure("grille, suivantes", () => Oculuris.Capture.Grille(e, 320, h), 20);
        Mesure("zone 1200x300", () => Oculuris.Capture.Prendre(new System.Drawing.Rectangle(e.Left + 200, e.Top + 200, 1200, 300), 1200, 300), 20);
        Mesure("ecran entier", () => Oculuris.Capture.Prendre(e, e.Width, e.Height), 5);
        Mesure("verre 800x300 /8", () => Oculuris.Capture.Prendre(new System.Drawing.Rectangle(e.Left + 300, e.Top + 300, 800, 300), 100, 37), 20);
        var g = Oculuris.Capture.Grille(e, 320, h);
        if (Oculuris.Capture.Prendre(new System.Drawing.Rectangle(e.Left + 1000, e.Top + 500, 4, 1), 4, 1) is { } px) w.WriteLine(string.Join(",", px.Pixels));
        { var z = new System.Drawing.Rectangle(e.Left + 20, e.Top + 560, 600, 200); var a = Oculuris.Capture.Prendre(z, 600, 200)!; var b = Oculuris.Capture.PrendreGdi(z, 600, 200)!; int d = 0; for (int i = 0; i < a.Pixels.Length; i++) if ((i & 3) != 3 && Math.Abs(a.Pixels[i] - b.Pixels[i]) > 8) d++; w.WriteLine($"ecarts miroir/GDI : {d} sur {a.Pixels.Length * 3 / 4}"); foreach (var (im, n) in new[] { (a, "a"), (b, "b") }) try { var bs = System.Windows.Media.Imaging.BitmapSource.Create(600, 200, 96, 96, System.Windows.Media.PixelFormats.Bgr32, null, im.Pixels, 2400); var enc = new System.Windows.Media.Imaging.PngBitmapEncoder(); enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bs)); using var fs = File.Create(sortie + n + ".png"); enc.Save(fs); } catch (Exception x) { w.WriteLine(x.Message); } var ga = Oculuris.Capture.Grille(e, 320, h)!; var gb = Oculuris.Capture.Gris(Oculuris.Capture.PrendreGdi(e, 320, h)!); w.WriteLine($"grille : ecart moyen {ga.Zip(gb, (x, y) => Math.Abs(x - y)).Average():0.00}, max {ga.Zip(gb, (x, y) => Math.Abs(x - y)).Max()}"); }
        w.WriteLine($"miroir : {(Miroir.Pour(e) != null ? "oui" : "non")}, grille moyenne {(g == null ? -1 : g.Average(x => (double)x)):0.0}");
        GC.Collect();
        w.WriteLine($"memoire geree {GC.GetTotalMemory(true) / 1048576} Mo, privee {Process.GetCurrentProcess().PrivateMemorySize64 / 1048576} Mo");
        File.WriteAllText(sortie, w.ToString());
    }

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

/// <summary>tests/detecteur.test.js, exécuté dans le moteur V8 de Windows, avec ce qu'il attend de Node.</summary>
/// <summary>Le texte d'un arrêt européen, lu sur le site officiel, ou l'erreur rencontrée.</summary>
public static class EssaisEurope
{
    /// <summary>Une mise à jour ordinaire de la base CJUE, comme au lancement (à lancer avec OCULURIS_DONNEES vers une copie).</summary>
    public static void Actualiser(string juge, string sortie)
    {
        var w = new StringWriter();
        var debut = DateTime.Now;
        try { (juge == "CEDH" ? Oculuris.BaseEurope.Edh : Oculuris.BaseEurope.Cjue).Actualiser(false, new(), e => { }); w.WriteLine("fini"); }
        catch (Exception e) { w.WriteLine("ERREUR " + e); }
        w.WriteLine($"{(DateTime.Now - debut).TotalSeconds:0} s");
        File.WriteAllText(sortie, w.ToString());
    }

    /// <summary>Pour les essais sur une copie : date les échecs de l'an 2000, pour qu'ils soient redemandés.</summary>
    public static void VieillirEchecs(string fichier, string sortie)
    {
        using var c = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={fichier}");
        c.Open();
        using var k = c.CreateCommand(); k.CommandText = "UPDATE echecs SET jour='2000-01-01'";
        File.WriteAllText(sortie, k.ExecuteNonQuery() + " échecs vieillis");
    }

    /// <summary>Vide la liste des échecs d'une base européenne, et elle seule : ses textes seront redemandés au prochain passage.</summary>
    public static void OublierEchecs(string fichier, string sortie)
    {
        using var c = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={fichier}");
        c.Open();
        using var k = c.CreateCommand(); k.CommandText = "DELETE FROM echecs";
        File.WriteAllText(sortie, k.ExecuteNonQuery() + " échecs oubliés");
    }

    /// <summary>Compte, en lecture seule, les arrêts et les textes gardés d'une base européenne.</summary>
    public static void Compter(string fichier, string sortie)
    {
        using var c = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={fichier};Mode=ReadOnly");
        c.Open();
        var w = new StringWriter();
        foreach (var q in new[] { "SELECT group_concat(cle || '=' || valeur, ' ; ') FROM infos", "SELECT count(*) FROM textes WHERE id LIKE '%(%'", "SELECT count(*) FROM echecs WHERE id LIKE '%(%'", "SELECT group_concat(id, ' ') FROM (SELECT id FROM echecs WHERE id NOT LIKE '%(%' ORDER BY random() LIMIT 25)", "SELECT group_concat(id, ' ') FROM (SELECT id FROM echecs WHERE id LIKE '%(%' LIMIT 10)", "SELECT group_concat(jour || ':' || n, ' ') FROM (SELECT jour, count(*) n FROM echecs GROUP BY jour)", "SELECT count(*) FROM arrets", "SELECT count(*) FROM arrets WHERE francais=1", "SELECT count(*) FROM textes", "SELECT count(*) FROM echecs", "SELECT coalesce(sum(length(texte)),0) FROM textes" })
        {
            using var k = c.CreateCommand(); k.CommandText = q;
            w.WriteLine(q + " = " + k.ExecuteScalar());
        }
        File.WriteAllText(sortie, w.ToString());
    }

    public static void Texte(string id, string juge, string sortie)
    {
        string r;
        try { r = Oculuris.SiteEurope.Texte(new Oculuris.ArretEurope { Id = id, Juge = juge }); }
        catch (Exception e) { r = "ERREUR " + e; }
        File.WriteAllText(sortie, r);
    }

    /// <summary>Télécharge la liste d'une cour dans un dossier d'essai, puis y cherche un numéro.</summary>
    public static void Liste(string juge, string dossier, string numero, string sortie)
    {
        var w = new StringWriter();
        var chrono = Stopwatch.StartNew();
        try
        {
            var b = (Oculuris.BaseEurope)Activator.CreateInstance(typeof(Oculuris.BaseEurope), System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance, null, new object[] { juge, dossier, "" }, null)!;
            b.Actualiser(true, new() { b.PartieListe }, e => { if (e is EtapeBase.MisesAJour m && m.Faites % 10 == 0) w.WriteLine($"{chrono.Elapsed.TotalSeconds:0} s : tranche {m.Faites}/{m.Total}"); });
            w.WriteLine($"fini en {chrono.Elapsed.TotalSeconds:0} s, {new FileInfo(b.Fichier).Length / 1024} Ko, parties {string.Join(",", b.Parties)}");
            foreach (var a in b.Arrets(numero)) w.WriteLine($"{a.Id} {a.Date} {a.Num} {a.Parties} francais={a.Francais}");
            var jour = b.ArretsDuJour(juge == "CEDH" ? "2015-11-10" : "2015-03-26");
            var t0 = chrono.Elapsed.TotalSeconds;
            var lus = Oculuris.SiteEurope.Textes(jour);
            foreach (var a in jour.Where(a => !lus.ContainsKey(a.Id))) w.WriteLine("manque " + a.Id + " francais=" + a.Francais);
            w.WriteLine($"du jour : {jour.Count}, textes reçus {lus.Count} en {chrono.Elapsed.TotalSeconds - t0:0.0} s ; dispositifs {lus.Values.Count(x => Oculuris.SiteEurope.Dispositif(x) != null)}");
        }
        catch (Exception e) { w.WriteLine("ERREUR " + e); }
        File.WriteAllText(sortie, w.ToString());
    }
}

/// <summary>Une image de chaque sorte d'encart, pour le README : apparence claire, réglages d'origine, encart seul à l'échelle 2.
/// Relançable : `Oculuris.exe --essai-captures <dossier>`.</summary>
public static class EssaiCaptures
{
    private static readonly (string fichier, string mention, string geste)[] liste =
    {
        ("article", "art. 1240 C. civ.", ""),
        ("version", "art. L. 1132-1 C. trav.", "avant"),
        ("versions", "art. 37 de la loi n° 91-647", "comparer"),
        ("correspondance", "art. 1240 C. civ.", "comparer"),
        ("plage", "art. 1103 à 1105 C. civ.", ""),
        ("partie", "art. 1240 C. civ.", "pyramide"),
        ("loi", "art. 37 de la loi n° 91-647", ""),
        ("convention", "art. 8 CEDH", ""),
        ("question", "article 1240", ""),
        // Hors de la liste du README : la même question, étirée comme à la souris.
        ("question-etiree", "article 1240", "etirer"),
        ("cassation", "Ass. plén., 6 oct. 2006, n° 05-13.255", ""),
        ("etat", "CE, ass., 20 oct. 1989, Nicolo, n° 108243", ""),
        ("constit", "Cons. const., n° 71-44 DC", ""),
        ("choix", "Civ. 1re, 12 janv. 2022", ""),
        ("introuvable", "art. 9999 C. civ.", ""),
        ("cjue", "CJUE, 13 mai 2014, Google Spain, C-131/12", ""),
        ("cedh", "CEDH, 9 oct. 1979, Airey c. Irlande, n° 6289/73", ""),
        // Avec OCULURIS_DONNEES vers un dossier vide : le PC sans aucune source.
        ("absente", "art. 1240 C. civ.", ""),
    };

    private static object? Champ(object o, string nom) => o.GetType().GetField(nom, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)?.GetValue(o);

    public static void Lancer(string dossier, string? seulement)
    {
        Directory.CreateDirectory(dossier);
        // Réglages d'origine, dans un fichier à part : ceux de l'utilisateur ne sont ni lus ni modifiés.
        var reglages = Path.Combine(Path.GetTempPath(), "oculuris-captures-reglages.json");
        var zone = System.Windows.SystemParameters.WorkArea;
        // La même zone que celle d'où l'encart tire ses limites : la barre des tâches masquée y compte.
        var principal = System.Windows.Forms.Screen.PrimaryScreen!;
        var utile = Ecrans.ZoneUtile(principal);
        double echelle = Natif.Echelle(principal);
        File.WriteAllText(reglages, System.Text.Json.JsonSerializer.Serialize(new System.Collections.Generic.Dictionary<string, object>
        {
            ["largeurMaxEncart"] = 640 / (utile.Width / echelle), ["hauteurMaxEncart"] = 420 / (utile.Height / echelle), ["sourcesProposees"] = true, ["europePropose"] = true,
        }));
        Environment.SetEnvironmentVariable("OCULURIS_REGLAGES", reglages);
        Environment.SetEnvironmentVariable("OCULURIS_SOMBRE", "0");
        var app = new System.Windows.Application { ShutdownMode = System.Windows.ShutdownMode.OnExplicitShutdown };
#pragma warning disable WPF0001
        app.ThemeMode = System.Windows.ThemeMode.Light;
#pragma warning restore WPF0001
        var journal = new StringWriter();
        app.Startup += async (_, _) =>
        {
            try
            {
                var d = Oculuris.Detecteur.Creer(Oculuris.Detecteur.Script())!;
                d.Configurer(new System.Collections.Generic.List<Abreviation>());
                BaseLegi.Codes = d.Codes.GroupBy(c => BaseLegi.Cle(c.Nom)).ToDictionary(g => g.Key, g => g.First().Id);
                BaseLegi.Noms = d.Codes.GroupBy(c => c.Id).ToDictionary(g => g.Key, g => g.First().Nom);
                Souris.Demarrer();
                var encarts = new Encarts(new Bibliotheque(), d.Codes);
                encarts.Completer = (r, s) => d.Completer(r, s);
                encarts.Lire = s => d.Detecter(s, "").FirstOrDefault(x => !x.EstArticle || x.Code != null);
                encarts.Citer = (t, r) => t.Length > 200_000 ? new() : Renvois.Resoudre(d.Detecter(t, ""), t, r);
                foreach (var (fichier, mention, geste) in liste)
                {
                    if (seulement != null && !seulement.Split(',').Contains(fichier)) continue;
                    // « absente » demande un dossier de données vide ; les autres, les sources installées.
                    if ((fichier == "absente") != (Environment.GetEnvironmentVariable("OCULURIS_DONNEES") != null)) continue;
                    if (fichier == "question-etiree" && seulement == null) continue;
                    var r = d.Detecter(mention, "").FirstOrDefault();
                    if (r == null) { journal.WriteLine($"{fichier} : « {mention} » non lu"); continue; }
                    encarts.Montrer(r, new System.Windows.Rect(zone.Left + 200, zone.Top + 120, 40, 40));
                    var e = (Encart)Champ(encarts, "courant")!;
                    await Attendre(e);
                    if (geste == "etirer")
                    {
                        typeof(Encart).GetField("etiree", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.SetValue(e, ((double, double)?)(560.0, 90.0));
                        typeof(Encart).GetMethod("Placer", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(e, new object[] { false });
                        await Task.Delay(400);
                    }
                    else if (geste.Length > 0 && Champ(e, geste) is System.Windows.Controls.Button b)
                    {
                        b.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                        await Task.Delay(400);
                        await Attendre(e);
                    }
                    await Task.Delay(700);
                    var f = (FenetreVerre)Champ(e, "fenetre")!;
                    var (l, h) = Photographier(f, Path.Combine(dossier, fichier + ".png"));
                    journal.WriteLine($"{fichier} : {l}×{h} — {((Contenu?)Champ(e, "contenu"))?.Titre}");
                    if (Environment.GetEnvironmentVariable("OCULURIS_MESURES") != null) { var me = typeof(Encart).GetMethod("Mesurer", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!; var tr = (TexteRiche)Champ(e, "texteRiche")!; journal.WriteLine("   naturelle=" + tr.LargeurNaturelle(1) + " " + string.Join(" ", new[] { 465.0, 467, 469, 471, 473, 475, 477, 479 }.Select(x => x + ":" + me.Invoke(e, new object[] { x })))); }
                    if (Environment.GetEnvironmentVariable("OCULURIS_MESURES") != null && Champ(e, "pile") is System.Windows.Controls.Panel pl) foreach (var v in pl.Children.OfType<System.Windows.FrameworkElement>().Where(v => v.Visibility == System.Windows.Visibility.Visible)) journal.WriteLine($"   {v.GetType().Name} haut={v.ActualHeight:0.#} voulu={v.DesiredSize.Height:0.#} marge={v.Margin.Bottom}" + (v is System.Windows.Controls.RichTextBox rt ? " [" + new System.Windows.Documents.TextRange(rt.Document.ContentStart, rt.Document.ContentEnd).Text.Replace("\r", "\\r").Replace("\n", "\\n") + "] blocs=" + rt.Document.Blocks.Count + " pad=" + rt.Padding + " bord=" + rt.BorderThickness : ""));
                    e.Cacher();
                    await Task.Delay(300);
                }
            }
            catch (Exception x) { journal.WriteLine("ERREUR " + x); }
            File.WriteAllText(Path.Combine(dossier, "captures.txt"), journal.ToString());
            app.Shutdown();
        };
        app.Run();
    }

    /// <summary>Jusqu'à ce que l'encart ne dise plus « Recherche en cours… ».</summary>
    private static async Task Attendre(Encart e)
    {
        for (int i = 0; i < 300; i++)
        {
            var c = (Contenu?)Champ(e, "contenu");
            if (c != null && !c.Corps.StartsWith("Recherche ")) return;
            await Task.Delay(200);
        }
    }

    /// <summary>L'encart seul, sur son fond clair et opaque, coins arrondis transparents, à l'échelle 2.</summary>
    private static (int, int) Photographier(FenetreVerre f, string chemin)
    {
        var racine = (System.Windows.FrameworkElement)f.Content;
        var derriere = racine is System.Windows.Controls.Panel p ? p.Children.OfType<System.Windows.Controls.Image>().FirstOrDefault() : null;
        var ancienFond = f.Fond.Background;
        if (derriere != null) derriere.Visibility = System.Windows.Visibility.Hidden;
        f.Fond.Background = new System.Windows.Media.SolidColorBrush(Theme.Fond);
        racine.UpdateLayout();
        double w = racine.ActualWidth, h = racine.ActualHeight;
        int lp = (int)Math.Round(w * 2), hp = (int)Math.Round(h * 2);
        var brut = new System.Windows.Media.Imaging.RenderTargetBitmap(lp, hp, 192, 192, System.Windows.Media.PixelFormats.Pbgra32);
        brut.Render(racine);
        var v = new System.Windows.Media.DrawingVisual();
        using (var dc = v.RenderOpen())
        {
            dc.PushClip(new System.Windows.Media.RectangleGeometry(new System.Windows.Rect(0, 0, w, h), FenetreVerre.RayonCoins, FenetreVerre.RayonCoins));
            dc.DrawImage(brut, new System.Windows.Rect(0, 0, w, h));
        }
        var fin = new System.Windows.Media.Imaging.RenderTargetBitmap(lp, hp, 192, 192, System.Windows.Media.PixelFormats.Pbgra32);
        fin.Render(v);
        var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
        enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(fin));
        using (var s = File.Create(chemin)) enc.Save(s);
        f.Fond.Background = ancienFond;
        if (derriere != null) derriere.Visibility = System.Windows.Visibility.Visible;
        return (lp, hp);
    }
}

public static class EssaisDetecteur
{
    public static void Lancer(string harnais, string detecteur, string tests, string sortie)
    {
        using var m = new Microsoft.ClearScript.V8.V8ScriptEngine();
        var script = File.ReadAllText(harnais).Replace("__DETECTEUR__", File.ReadAllText(detecteur))
            + "\ntry {\n" + File.ReadAllText(tests) + "\n} catch (e) { if (e && e.__fin !== undefined) __sortie.push('FIN ' + e.__fin); else __sortie.push('ERREUR ' + (e && e.stack || e)); }";
        m.Execute(script);
        File.WriteAllText(sortie, (string)m.Evaluate("__sortie.join('\\n')"));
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
            BaseLegi.Codes = d.Codes.GroupBy(c => BaseLegi.Cle(c.Nom)).ToDictionary(g => g.Key, g => g.First().Id);
            BaseLegi.Noms = d.Codes.GroupBy(c => c.Id).ToDictionary(g => g.Key, g => g.First().Nom);
            w.WriteLine("Absents : " + BaseLegi.Habituelle.CodesAbsents.Count + " ; " + string.Join(" / ", BaseLegi.Habituelle.Manques.Select(m => m.texte + " = " + m.detail[0].Replace("\n", " | "))));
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
                if (c.Manquantes != null) w.WriteLine("BULLE\n" + typeof(Encart).GetMethod("Manquantes", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.Invoke(null, new object[] { c.Manquantes }));
                if (c.Citation is { } ci) w.WriteLine("CITATION " + ci.Reference(Copie.Niveau.Courte) + " /// " + ci.Reference(Copie.Niveau.Entiere));
                if (c.Candidats is { } ca) w.WriteLine("CANDIDATS " + string.Join(" ; ", ca.Take(4).Select(x => (x.Titre ?? x.Numero) + " [" + x.Publication + "]")) + (c.MemeAffaire == true ? " (même affaire)" : ""));
                w.WriteLine(c.Corps.Length > 300 ? c.Corps[..300] : c.Corps);
            }
        }
        catch (Exception e) { w.WriteLine("EXCEPTION " + e); }
        w.WriteLine($"RESEAU {Oculuris.Compteur.Adresses.Count} requêtes" + string.Concat(Oculuris.Compteur.Adresses.Select(a => "\n  " + a)));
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

/// <summary>Le texte d'essai rendu à toutes les tailles et dans plusieurs polices, lu comme un écran : ce que l'application en détecte.</summary>
public static class EssaiTailles
{
    public static void Lancer(string sortie, string polices, double echelle)
    {
        var w = new StringWriter();
        var d = Oculuris.Detecteur.Creer(Oculuris.Detecteur.Script())!;
        var g = new Guetteur(d) { CodeParDefaut = Reglages.CodeParDefaut };
        var phrase = Environment.GetEnvironmentVariable("OCULURIS_PHRASE") ?? "Selon l'article 1240 du code civil, tout fait quelconque de l'homme qui cause à autrui un dommage oblige celui par la faute duquel il est arrivé à le réparer.";
        var attendu = Environment.GetEnvironmentVariable("OCULURIS_ATTENDU") ?? "1240";
        int ok = 0, total = 0;
        foreach (var police in polices.Split(','))
        {
            for (double taille = 7; taille <= 40; taille += 0.5)
            {
                // Une taille en points à 100 %, affichée sur un écran à cette échelle.
                double px = taille * 96 / 72 * echelle;
                var image = Rendre(phrase, police, px, 2400, 400);
                var (trouvees, lignes) = g.LireImage(image, echelle).GetAwaiter().GetResult();
                var noms = trouvees.Select(t => t.Reference.Titre).ToList();
                bool bon = attendu.Split(',').All(a => noms.Any(n => n.Contains(a)));
                total++;
                if (bon) ok++;
                else
                {
                    var lu = string.Join(" | ", lignes.Select(l => l.Texte));
                    w.WriteLine($"ÉCHEC {police} {taille:0.0} pt ({px:0.0} px) : [{string.Join("; ", noms)}] lu : {(lu.Length > 140 ? lu[..140] : lu)}");
                }
            }
        }
        w.WriteLine($"{ok}/{total} bons, échelle {echelle}");
        File.WriteAllText(sortie, w.ToString());
    }

    private static Image Rendre(string texte, string police, double px, int l, int h)
    {
        var v = new System.Windows.Media.DrawingVisual();
        using (var c = v.RenderOpen())
        {
            c.DrawRectangle(System.Windows.Media.Brushes.White, null, new System.Windows.Rect(0, 0, l, h));
            var t = new System.Windows.Media.FormattedText(texte, System.Globalization.CultureInfo.GetCultureInfo("fr-FR"), System.Windows.FlowDirection.LeftToRight,
                new System.Windows.Media.Typeface(police), px, System.Windows.Media.Brushes.Black, 1) { MaxTextWidth = l - 80 };
            c.DrawText(t, new System.Windows.Point(40, 40));
        }
        var r = new System.Windows.Media.Imaging.RenderTargetBitmap(l, h, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
        r.Render(v);
        var p = new byte[l * h * 4];
        r.CopyPixels(p, l * 4, 0);
        return new Image(l, h, p);
    }
}

/// <summary>L'écran principal lu tel quel, comme le fait l'application : ce qu'elle en détecte.</summary>
public static class EssaiEcran
{
    public static void Lancer(string sortie, string etiquette)
    {
        var d = Oculuris.Detecteur.Creer(Oculuris.Detecteur.Script())!;
        var g = new Guetteur(d) { CodeParDefaut = Reglages.CodeParDefaut };
        var e = System.Windows.Forms.Screen.PrimaryScreen!;
        var image = Oculuris.Capture.Prendre(e.Bounds, e.Bounds.Width, e.Bounds.Height)!;
        var (trouvees, lignes) = g.LireImage(image, Natif.Echelle(e)).GetAwaiter().GetResult();
        var l = Environment.GetEnvironmentVariable("OCULURIS_LIGNES") != null ? "\n  " + string.Join("\n  ", lignes.Select(x => $"{x.Cadre.X:0.000},{1 - x.Cadre.Bottom:0.000} {x.Texte}")) : lignes.Where(x => x.Texte.Contains("124") || x.Texte.Contains("Selon")).Select(x => x.Texte).FirstOrDefault() ?? "";
        File.AppendAllText(sortie, $"{etiquette} : {string.Join("; ", trouvees.Select(t => t.Reference.Titre))} || {(l.Length > 60 && !l.StartsWith("\n") ? l[..60] : l)}\n");
    }
}

/// <summary>Chaque ligne « lu => attendu » du fichier passe par CorrectionsOcr.Corriger.</summary>
public static class EssaiCorrections
{
    public static void Lancer(string fichier, string sortie)
    {
        var w = new StringWriter();
        int ok = 0, n = 0;
        foreach (var l in File.ReadAllLines(fichier).Where(x => x.Contains(" => ")))
        {
            var p = l.Split(" => ");
            var r = Oculuris.CorrectionsOcr.Corriger(p[0]);
            n++;
            if (r == p[1]) ok++; else w.WriteLine($"ÉCHEC « {p[0]} » → « {r} », attendu « {p[1]} »");
        }
        w.WriteLine($"{ok}/{n}");
        File.WriteAllText(sortie, w.ToString());
    }
}

/// <summary>Lit une capture d'écran enregistrée comme si c'était l'écran : les lignes reconnues et les références trouvées.</summary>
public static class EssaiImage
{
    public static void Lancer(string fichier, double echelle, string sortie)
    {
        var d = Oculuris.Detecteur.Creer(Oculuris.Detecteur.Script())!;
        var g = new Guetteur(d) { CodeParDefaut = Reglages.CodeParDefaut };
        using var b = new System.Drawing.Bitmap(fichier);
        var r = b.LockBits(new System.Drawing.Rectangle(0, 0, b.Width, b.Height), System.Drawing.Imaging.ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        var p = new byte[b.Width * b.Height * 4];
        for (int y = 0; y < b.Height; y++) System.Runtime.InteropServices.Marshal.Copy(r.Scan0 + y * r.Stride, p, y * b.Width * 4, b.Width * 4);
        b.UnlockBits(r);
        var image = new Oculuris.Image(b.Width, b.Height, p);
        // OCULURIS_ZOOM : la même page, plus grande ou plus petite, comme au zoom du navigateur.
        if (double.TryParse(Environment.GetEnvironmentVariable("OCULURIS_ZOOM"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var z) && z != 1)
            image = image.Redimensionner((int)(b.Width * z), (int)(b.Height * z));
        var (trouvees, lignes) = g.LireImage(image, echelle).GetAwaiter().GetResult();
        var w = new StringWriter();
        foreach (var l in lignes) w.WriteLine($"LU {1 - l.Cadre.Bottom:0.000} {l.Texte}");
        foreach (var t in trouvees) w.WriteLine($"TROUVÉ {t.Reference.Titre}");
        File.WriteAllText(sortie, w.ToString());
    }
}

/// <summary>Un encart sans code, en bas de l'écran : sa liste de codes déborde sous lui.</summary>
public static class EssaiEncart
{
    private static object? Champ(object o, string nom) => o.GetType().GetField(nom, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)?.GetValue(o);

    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool GetWindowDisplayAffinity(IntPtr h, out uint a);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern void mouse_event(uint f, int x, int y, uint d, IntPtr i);

    private static async Task Clic(System.Windows.Point p)
    {
        SetCursorPos((int)p.X, (int)p.Y);
        await Task.Delay(100);
        mouse_event(2, 0, 0, 0, IntPtr.Zero);
        await Task.Delay(60);
        mouse_event(4, 0, 0, 0, IntPtr.Zero);
        await Task.Delay(800);
    }

    private static double Ecart(Oculuris.Image? a, Oculuris.Image? b)
    {
        if (a == null || b == null) return -1;
        long s = 0;
        for (int i = 0; i < a.Pixels.Length; i++) s += Math.Abs(a.Pixels[i] - b.Pixels[i]);
        return s / (double)a.Pixels.Length;
    }

    /// <summary>Attrape l'encart par son titre, le déplace, le tient, puis le lâche ; note son cadre et le photographie au fil du geste.</summary>
    /// <summary>Tient l'encart et le promène en rond pendant six secondes : temps de calcul du processus et plus longue attente du fil de l'interface.
    /// Avec OCULURIS_CONCURRENCE=1, une lecture de l'écran simulée tourne à côté.</summary>
    private static async Task MesurerGlisser(FenetreVerre f, System.Windows.Rect c0, string dossier)
    {
        var prise = new System.Windows.Point(c0.X + c0.Width / 2, c0.Y + 18);
        SetCursorPos((int)prise.X, (int)prise.Y);
        await Task.Delay(300);
        var p = System.Diagnostics.Process.GetCurrentProcess();
        mouse_event(2, 0, 0, 0, IntPtr.Zero);
        await Task.Delay(300);
        // Comme dans l'app : la lecture de l'écran tourne à côté et se sert du même miroir.
        var arret = new System.Threading.CancellationTokenSource();
        if (Environment.GetEnvironmentVariable("OCULURIS_CONCURRENCE") == "1")
            _ = Task.Run(async () => { var b = System.Windows.Forms.Screen.PrimaryScreen!.Bounds; while (!arret.IsCancellationRequested) { Oculuris.Capture.Prendre(b, b.Width, b.Height); Oculuris.Capture.Grille(b, 320, 180); await Task.Delay(20); } });
        double gel = 0; var tic = DateTime.UtcNow;
        var veille = new System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(5) };
        veille.Tick += (_, _) => { var m = DateTime.UtcNow; gel = Math.Max(gel, (m - tic).TotalMilliseconds); tic = m; };
        veille.Start();
        p.Refresh(); var cpu0 = p.TotalProcessorTime; var t0 = DateTime.UtcNow;
        int pas = 0, retards = 0;
        while ((DateTime.UtcNow - t0).TotalSeconds < 6)
        {
            double a = pas++ * 0.12;
            SetCursorPos((int)(prise.X - 400 + 400 * Math.Cos(a)), (int)(prise.Y + 220 * Math.Sin(a)));
            var avant = DateTime.UtcNow;
            await Task.Delay(16);
            if ((DateTime.UtcNow - avant).TotalMilliseconds > 50) retards++;
        }
        p.Refresh(); var cpu = (p.TotalProcessorTime - cpu0).TotalMilliseconds; var duree = (DateTime.UtcNow - t0).TotalMilliseconds;
        veille.Stop(); arret.Cancel();
        mouse_event(4, 0, 0, 0, IntPtr.Zero);
        await Task.Delay(600);
        System.IO.File.WriteAllText(Path.Combine(dossier, "mesure.txt"), $"calcul {cpu / duree * 100:0} % d'un cœur, pire attente du fil {gel:0} ms, pas en retard {retards}/{pas}\n");
    }

    private static async Task Glisser(Encarts encarts, string dossier)
    {
        await Task.Delay(2500);
        var e = (Encart)Champ(encarts, "courant")!;
        var f = (FenetreVerre)Champ(e, "fenetre")!;
        var c0 = f.Cadre;
        if (Environment.GetEnvironmentVariable("OCULURIS_MESURE") == "1") { await MesurerGlisser(f, c0, dossier); return; }
        if (Environment.GetEnvironmentVariable("OCULURIS_ETIRER") == "1")
        {
            // Saisit le coin bas droit, le long du bord droit (la pointe est arrondie), et l'étire de 120 × 80 pixels.
            SetCursorPos((int)c0.Right - 3, (int)c0.Bottom - 14);
            await Task.Delay(200);
            mouse_event(2, 0, 0, 0, IntPtr.Zero);
            await Task.Delay(150);
            for (int i = 1; i <= 20; i++) { SetCursorPos((int)c0.Right - 3 + i * 6, (int)c0.Bottom - 14 + i * 4); await Task.Delay(25); }
            await Task.Delay(150);
            mouse_event(4, 0, 0, 0, IntPtr.Zero);
            await Task.Delay(1500);
            var c1 = f.Cadre;
            System.IO.File.WriteAllText(Path.Combine(dossier, "etirer.txt"), $"avant {c0.Width:0}x{c0.Height:0}, après {c1.Width:0}x{c1.Height:0}, visible {f.IsVisible}, à {c1.X:0},{c1.Y:0}\n");
            var zone = new System.Drawing.Rectangle((int)c1.X - 40, (int)c1.Y - 40, (int)c1.Width + 80, (int)c1.Height + 80);
            if (Oculuris.Capture.Prendre(zone, zone.Width, zone.Height) is { } im) Enregistrer(im, Path.Combine(dossier, "etire.png"));
            System.Windows.Application.Current.Shutdown();
            return;
        }
        if (Environment.GetEnvironmentVariable("OCULURIS_ANCIENNE") == "1") { await Ancienne(f, c0, dossier); return; }
        if (Environment.GetEnvironmentVariable("OCULURIS_LACHER") == "1") { await Lacher(f, c0, dossier); return; }
        if (Environment.GetEnvironmentVariable("OCULURIS_DOUBLE") is { } ecart) { await DoubleClic(f, c0, int.Parse(ecart), dossier); return; }
        var w = new StringWriter();
        var debut = DateTime.UtcNow;
        int n = 0;
        async Task Noter(string quoi, int fois)
        {
            for (int i = 0; i < fois; i++)
            {
                var c = f.Cadre;
                w.WriteLine($"{(DateTime.UtcNow - debut).TotalMilliseconds,6:0} ms {quoi,-8} {c.X:0},{c.Y:0} {c.Width:0}x{c.Height:0}");
                if (i % 3 == 0)
                {
                    var zone = new System.Drawing.Rectangle((int)c.X - 80, (int)c.Y - 80, (int)c.Width + 160, (int)c.Height + 160);
                    var im = Oculuris.Capture.Prendre(zone, zone.Width, zone.Height);
                    if (im != null) Enregistrer(im, Path.Combine(dossier, $"{n++:00}-{quoi}.png"));
                }
                await Task.Delay(40);
            }
        }
        var prise = new System.Windows.Point(c0.X + c0.Width / 2, c0.Y + 18);
        SetCursorPos((int)prise.X, (int)prise.Y);
        await Task.Delay(100);
        mouse_event(2, 0, 0, 0, IntPtr.Zero);
        await Noter("prise", 8);
        for (int i = 1; i <= 20; i++) { SetCursorPos((int)prise.X + i * 10, (int)prise.Y + i * 5); await Task.Delay(30); }
        await Noter("tenu", 12);
        mouse_event(4, 0, 0, 0, IntPtr.Zero);
        await Noter("lache", 14);
        File.WriteAllText(Path.Combine(dossier, "cadres.txt"), w.ToString());
        System.Windows.Application.Current.Shutdown();
    }

    private static void Enregistrer(Oculuris.Image im, string chemin)
    {
        var b = System.Windows.Media.Imaging.BitmapSource.Create(im.Largeur, im.Hauteur, 96, 96, System.Windows.Media.PixelFormats.Bgr32, null, im.Pixels, im.Largeur * 4);
        var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
        enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(b));
        using var s = File.Create(chemin);
        enc.Save(s);
    }

    /// <summary>Ce que fait une capture d'écran de l'utilisateur : l'encart paraît dans l'image, un clic dans l'outil ne le ferme pas, puis il se cache à nouveau.</summary>
    /// <summary>Photo de l'encart et de ce qui l'entoure, pour comparer l'allure du verre.</summary>
    /// <summary>Double clic sur le haut de l'encart, les deux clics séparés de « ecart » ms : l'encart doit revenir au repos, visible.</summary>
    [System.Runtime.InteropServices.DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr h, int a, out int v, int t);
    private static async Task DoubleClic(FenetreVerre f, System.Windows.Rect c0, int ecart, string dossier)
    {
        SetCursorPos((int)(c0.X + c0.Width / 2), (int)c0.Y + 18);
        await Task.Delay(150);
        for (int i = 0; i < 2; i++) { mouse_event(2, 0, 0, 0, IntPtr.Zero); mouse_event(4, 0, 0, 0, IntPtr.Zero); if (i == 0) Thread.Sleep(ecart); }
        await Task.Delay(1500);
        var fantome = Champ(f, "fantome") as Flottante;
        DwmGetWindowAttribute(f.Poignee, 14 /* DWMWA_CLOAKED */, out int cape, 4);
        File.WriteAllText(Path.Combine(dossier, "double.txt"), $"écart {ecart} ms : phase {Champ(f, "phase")}, encart voilé {cape != 0}, copie visible {fantome?.IsVisible}, état {f.WindowState}, cadre {f.Cadre}\n");
        System.Windows.Application.Current.Shutdown();
    }

    /// <summary>Pose l'encart sur un fond rouge, l'en éloigne, puis le lâche : le rouge du point de départ ne doit pas reparaître sous l'encart.</summary>
    /// <summary>Teinte rouge moyenne de l'image : rouge moins la moyenne du vert et du bleu.</summary>
    private static double Rouge(Oculuris.Image? im)
    {
        if (im == null) return -1;
        double r = 0;
        for (int i = 0; i + 2 < im.Pixels.Length; i += 4) r += im.Pixels[i + 2] - (im.Pixels[i + 1] + im.Pixels[i]) / 2.0;
        return r * 4 / im.Pixels.Length;
    }

    private static async Task Lacher(FenetreVerre f, System.Windows.Rect c0, string dossier)
    {
        double s0 = f.Echelle;
        var rouge = new System.Windows.Window { WindowStyle = System.Windows.WindowStyle.None, ResizeMode = System.Windows.ResizeMode.NoResize, ShowActivated = false, ShowInTaskbar = false, Background = System.Windows.Media.Brushes.Red, Left = (c0.X - 40) / s0, Top = (c0.Y - 40) / s0, Width = (c0.Width + 80) / s0, Height = (c0.Height + 80) / s0 };
        rouge.Show();
        var garde = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(20) };
        var hr = new System.Windows.Interop.WindowInteropHelper(rouge).Handle;
        garde.Tick += (_, _) => Natif.SetWindowDisplayAffinity(hr, 0);
        garde.Start();
        await Task.Delay(1500);
        f.Placer(new System.Windows.Rect(c0.X, c0.Y + 1, c0.Width, c0.Height));
        await Task.Delay(1500);
        var z0 = new System.Drawing.Rectangle((int)c0.X + 20, (int)c0.Y + 41, (int)c0.Width - 40, (int)c0.Height - 60);
        double depart = Rouge(Oculuris.Capture.PrendreGdi(z0, z0.Width, z0.Height));
        var prise = new System.Windows.Point(c0.X + c0.Width / 2, c0.Y + 18);
        SetCursorPos((int)prise.X, (int)prise.Y);
        await Task.Delay(100);
        mouse_event(2, 0, 0, 0, IntPtr.Zero);
        await Task.Delay(100);
        int pas = (int)(c0.Width + 120) / 20;
        for (int i = 1; i <= 20; i++) { SetCursorPos((int)prise.X + i * pas, (int)prise.Y); await Task.Delay(30); }
        await Task.Delay(600);
        var zone = new System.Drawing.Rectangle((int)prise.X + 20 * pas - (int)c0.Width / 2 + 20, (int)c0.Y + 40, (int)c0.Width - 40, (int)c0.Height - 60);
        // Les vues sont prises à côté, le lâcher aussi : le fil de l'interface reste libre.
        var (pire, vues) = await Task.Run(() =>
        {
            mouse_event(4, 0, 0, 0, IntPtr.Zero);
            double p = 0; int n = 0;
            var fin = DateTime.UtcNow.AddMilliseconds(600);
            while (DateTime.UtcNow < fin)
            {
                p = Math.Max(p, Rouge(Oculuris.Capture.PrendreGdi(zone, zone.Width, zone.Height))); n++;
            }
            return (p, n);
        });
        await Task.Delay(500);
        File.WriteAllText(Path.Combine(dossier, "lacher.txt"), $"rouge sous l'encart au départ {depart:0.0}, au lâcher {pire:0.0} au pire, ensuite {Rouge(Oculuris.Capture.PrendreGdi(zone, zone.Width, zone.Height)):0.0}, sur {vues} vues, cadre {f.Cadre}\n");
        garde.Stop();
        rouge.Close();
        System.Windows.Application.Current.Shutdown();
    }

    /// <summary>Déplace l'encart, change son contenu, puis le saisit de nouveau : la copie ne doit jamais montrer l'ancien contenu.</summary>
    private static async Task Ancienne(FenetreVerre f, System.Windows.Rect c0, string dossier)
    {
        var prise = new System.Windows.Point(c0.X + c0.Width / 2, c0.Y + 18);
        async Task Tenir(int ms) { SetCursorPos((int)prise.X, (int)prise.Y); await Task.Delay(100); mouse_event(2, 0, 0, 0, IntPtr.Zero); await Task.Delay(ms); mouse_event(4, 0, 0, 0, IntPtr.Zero); await Task.Delay(800); }
        await Tenir(600);
        // Le contenu presque effacé : l'ancienne copie, elle, le montre en entier.
        ((System.Windows.FrameworkElement)f.Fond.Child).Opacity = 0.05;
        await Task.Delay(800);
        var c = f.Cadre;
        var zone = new System.Drawing.Rectangle((int)(c.X + c.Width * 0.25), (int)(c.Y + c.Height * 0.3), (int)(c.Width * 0.5), (int)(c.Height * 0.4));
        double Clarte(Oculuris.Image? i) => i == null ? -1 : i.Pixels.Select(p => (double)p).Average();
        double reference = Clarte(Oculuris.Capture.PrendreGdi(zone, zone.Width, zone.Height));
        SetCursorPos((int)prise.X, (int)prise.Y);
        await Task.Delay(100);
        mouse_event(2, 0, 0, 0, IntPtr.Zero);
        // Les vues sont prises à côté : pendant le geste, Windows tient le fil de l'interface.
        var (pire, vues) = await Task.Run(() =>
        {
            double p = 0; int n = 0;
            var fin = DateTime.UtcNow.AddMilliseconds(400);
            while (DateTime.UtcNow < fin) { p = Math.Max(p, Math.Abs(Clarte(Oculuris.Capture.PrendreGdi(zone, zone.Width, zone.Height)) - reference)); n++; }
            return (p, n);
        });
        mouse_event(4, 0, 0, 0, IntPtr.Zero);
        await Task.Delay(800);
        File.WriteAllText(Path.Combine(dossier, "ancienne.txt"), $"plus grand écart de clarté à la saisie {pire:0.0} sur {vues} vues\n");
        System.Windows.Application.Current.Shutdown();
    }

    private delegate bool Enumeration(IntPtr h, IntPtr l);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool EnumThreadWindows(uint fil, Enumeration e, IntPtr l);
    [System.Runtime.InteropServices.DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();

    /// <summary>Ferme et rouvre l'encart, épinglé ou non : aucune fenêtre ne doit rester, et l'ouverture doit rester rapide.</summary>
    private static async Task Rouvrir(Encarts encarts, Oculuris.Reference r, double x, double y, string fichier)
    {
        int Fenetres() { int n = 0; EnumThreadWindows(GetCurrentThreadId(), (_, _) => { n++; return true; }, IntPtr.Zero); return n; }
        var w = new StringWriter();
        await Task.Delay(2500);
        int depart = Fenetres();
        for (int i = 0; i < 6; i++)
        {
            var e = (Encart)Champ(encarts, "courant")!;
            if (i % 2 == 1) e.GetType().GetMethod("Epingler", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(e, null);
            if (i % 2 == 1) encarts.FermerEpingles(); else encarts.Cacher();
            await Task.Delay(500);
            int fermees = Fenetres();
            var chrono = Stopwatch.StartNew();
            encarts.Montrer(r, new System.Windows.Rect(x, y, 40, 40));
            double appel = chrono.Elapsed.TotalMilliseconds;
            var f = (FenetreVerre)Champ((Encart)Champ(encarts, "courant")!, "fenetre")!;
            while (!f.IsVisible && chrono.ElapsedMilliseconds < 2000) await Task.Delay(1);
            w.WriteLine($"{(i % 2 == 1 ? "épinglé" : "simple "),-8} fenêtres : ouvert {depart}, fermé {fermees} ; réouverture : appel {appel:0} ms, affichée après {chrono.Elapsed.TotalMilliseconds:0} ms, cadre {f.Cadre}");
            await Task.Delay(400);
            w.WriteLine($"         400 ms après : cadre {f.Cadre}, visible {f.IsVisible}");
            await Task.Delay(1500);
            depart = Fenetres();
        }
        File.WriteAllText(fichier, w.ToString());
        System.Windows.Application.Current.Shutdown();
    }

    /// <summary>Pendant une capture par l'utilisateur, seules les fenêtres affichées redeviennent visibles des captures ; les masquées restent exclues.</summary>
    /// <summary>Une mention absente des sources locales : le cadre de recherche en ligne, ce qu'il enverra, puis le clic.</summary>
    private static async Task EnLigne(Encarts encarts, string fichier)
    {
        var w = new StringWriter();
        await Task.Delay(3000);
        var e = (Encart)Champ(encarts, "courant")!;
        string Etat()
        {
            var c = (Oculuris.Contenu?)Champ(e, "contenu");
            var cadre = (System.Windows.FrameworkElement)Champ(e, "cadreEnLigne")!;
            var champ = (System.Windows.Controls.TextBox)Champ(e, "champEnLigne")!;
                        var bouton = (System.Windows.Controls.Button)Champ(e, "boutonEnLigne")!;
            var pile = (System.Windows.FrameworkElement)Champ(e, "pile")!; var tx = (System.Windows.FrameworkElement)Champ(e, "texte")!;
            var fen = (System.Windows.Window)Champ(e, "fenetre")!;
            File.AppendAllText(fichier + ".tailles", $"fenêtre {fen.ActualHeight:0}, pile {pile.ActualHeight:0} (marges {pile.Margin}), texte {tx.ActualHeight:0}, cadre {cadre.ActualHeight:0} ; " + string.Join(", ", ((System.Windows.Controls.Panel)pile).Children.OfType<System.Windows.FrameworkElement>().Where(x => x.Visibility == System.Windows.Visibility.Visible).Select(x => $"{x.GetType().Name} {x.ActualHeight:0}+{x.Margin.Bottom}")) + "\n");
            return $"corps « {c?.Corps} », lien {c?.EnLigne}, cadre {cadre.Visibility}, champ « {champ.Text} », bouton « {bouton.Content} » {(bouton.IsEnabled ? "actif" : "inactif")}";
        }
        w.WriteLine("ouvert : " + Etat());
        var champ = (System.Windows.Controls.TextBox)Champ(e, "champEnLigne")!;
        var avant = champ.Text;
        champ.Text = "blabla";
        w.WriteLine("saisie illisible : " + Etat());
        champ.Text = "art. 2 C. civ.";
        w.WriteLine("saisie corrigée : " + Etat());
        var reessayer = Environment.GetEnvironmentVariable("OCULURIS_REESSAYER") != null;
        champ.Text = reessayer ? "art. 2 C. civ." : avant;
        e.GetType().GetMethod(reessayer ? "Reessayer" : "ChercherEnLigne", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(e, null);
        await Task.Delay(int.TryParse(Environment.GetEnvironmentVariable("OCULURIS_ATTENTE"), out var ms) ? ms : 8000);
        w.WriteLine("après le clic : " + Etat());
        File.WriteAllText(fichier, w.ToString());
        System.Windows.Application.Current.Shutdown();
    }

    private static async Task Outil(Encarts encarts, string fichier)
    {
        await Task.Delay(2500);
        CaptureUtilisateur.Commencer();
        var w = new StringWriter();
        EnumThreadWindows(GetCurrentThreadId(), (h, _) =>
        {
            if (!Natif.GetWindowRect(h, out var rc)) return true;
            GetWindowDisplayAffinity(h, out var a);
            w.WriteLine($"{(Natif.IsWindowVisible(h) ? "affichée" : "masquée "),-8} {rc.Width}x{rc.Height} : {(a == 0 ? "visible des captures" : "exclue")}");
            return true;
        }, IntPtr.Zero);
        File.WriteAllText(fichier, w.ToString());
        System.Windows.Application.Current.Shutdown();
    }

    private static async Task Photo(Encarts encarts, string fichier)
    {
        await Task.Delay(3000);
        var f = (FenetreVerre)Champ((Encart)Champ(encarts, "courant")!, "fenetre")!;
        // Visible des captures pendant la photo, malgré les retraits de l'encart pour photographier son fond.
        var garde = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(20) };
        garde.Tick += (_, _) => Natif.SetWindowDisplayAffinity(f.Poignee, 0);
        garde.Start();
        await Task.Delay(300);
        var c = f.Cadre;
        var zone = new System.Drawing.Rectangle((int)c.X - 40, (int)c.Y - 40, (int)c.Width + 80, (int)c.Height + 80);
        if (Oculuris.Capture.Prendre(zone, zone.Width, zone.Height) is { } im) Enregistrer(im, fichier);
        System.Windows.Application.Current.Shutdown();
    }

    /// <summary>Ombre de l'encart : écart moyen des pixels sur une bande de 24 pixels sous lui (et à droite), entre l'encart affiché et masqué.
    /// L'encart reste visible des captures pendant la mesure.</summary>
    private static async Task MesurerOmbre(Encarts encarts, string fichier)
    {
        await Task.Delay(2500);
        var f = (FenetreVerre)Champ((Encart)Champ(encarts, "courant")!, "fenetre")!;
        var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(20) };
        t.Tick += (_, _) => Natif.SetWindowDisplayAffinity(f.Poignee, 0);
        t.Start();
        var w = new StringWriter();
        async Task Mesurer(string etape)
        {
            var c = f.Cadre;
            var bas = new System.Drawing.Rectangle((int)c.X + 20, (int)c.Bottom + 1, (int)c.Width - 40, 60);
            var droite = new System.Drawing.Rectangle((int)c.Right + 1, (int)c.Y + 20, 40, (int)c.Height - 40);
            await Task.Delay(400);
            // Par GDI : la duplication du bureau ne voit presque pas les ombres.
            var a = Oculuris.Capture.PrendreGdi(bas, bas.Width, bas.Height); var ad = Oculuris.Capture.PrendreGdi(droite, droite.Width, droite.Height);
            f.Voilee = true;
            await Task.Delay(400);
            var b = Oculuris.Capture.PrendreGdi(bas, bas.Width, bas.Height); var bd = Oculuris.Capture.PrendreGdi(droite, droite.Width, droite.Height);
            f.Voilee = false;
            w.WriteLine($"{etape,-22} dessous {Ecart(a, b):0.00}, à droite {Ecart(ad, bd):0.00}");
        }
        await Mesurer("ouvert");
        var c0 = f.Cadre;
        // Un clic dans le corps de l'encart, puis un déplacement par son titre, comme à la main.
        await Clic(new System.Windows.Point(c0.X + c0.Width / 2, c0.Bottom - 30));
        await Mesurer("après un clic dedans");
        SetCursorPos((int)(c0.X + c0.Width / 2), (int)c0.Y + 18);
        await Task.Delay(150);
        mouse_event(2, 0, 0, 0, IntPtr.Zero);
        for (int i = 1; i <= 15; i++) { SetCursorPos((int)(c0.X + c0.Width / 2) - i * 6, (int)c0.Y + 18 + i * 4); await Task.Delay(30); }
        mouse_event(4, 0, 0, 0, IntPtr.Zero);
        await Task.Delay(800);
        await Mesurer("après un déplacement");
        Natif.SetForegroundWindow(f.Poignee);
        await Task.Delay(300);
        await Mesurer("au premier plan");
        t.Stop();
        System.IO.File.WriteAllText(fichier, w.ToString());
        System.Windows.Application.Current.Shutdown();
    }

    private static async Task Capturer(Encarts encarts, string sortie)
    {
        await Task.Delay(2500);
        var e = (Encart)Champ(encarts, "courant")!;
        var f = (FenetreVerre)Champ(e, "fenetre")!;
        var c = f.Cadre;
        var zone = new System.Drawing.Rectangle((int)c.X, (int)c.Y, (int)c.Width, (int)c.Height);
        var w = new StringWriter();
        var avant = Oculuris.Capture.Prendre(zone, zone.Width, zone.Height);
        CaptureUtilisateur.Commencer();
        CaptureUtilisateur.Surveiller();
        await Task.Delay(300);
        var pendant = Oculuris.Capture.Prendre(zone, zone.Width, zone.Height);
        w.WriteLine($"en cours {CaptureUtilisateur.EnCours} ; l'encart change la capture de {Ecart(avant, pendant):0.0} (0 : invisible)");
        await Clic(new System.Windows.Point(c.Left - 300, Math.Max(50, c.Top - 300)));
        w.WriteLine($"clic ailleurs pendant la capture : encart visible {f.IsVisible}");
        await Task.Delay(3500);
        var apres = Oculuris.Capture.Prendre(zone, zone.Width, zone.Height);
        w.WriteLine($"3,5 s plus tard, sans outil de capture : en cours {CaptureUtilisateur.EnCours} ; écart avec avant {Ecart(avant, apres):0.0}");
        await Clic(new System.Windows.Point(c.Left - 300, Math.Max(50, c.Top - 300)));
        w.WriteLine($"clic ailleurs ensuite : encart visible {f.IsVisible}");
        File.WriteAllText(sortie, w.ToString());
        System.Windows.Application.Current.Shutdown();
    }

    /// <summary>Ouvre la liste des codes, clique un code sous l'encart, puis clique ailleurs : l'encart doit rester, puis se fermer.</summary>
    private static async Task Cliquer(Encarts encarts, string sortie)
    {
        await Task.Delay(2500);
        var e = (Encart)Champ(encarts, "courant")!;
        var f = (FenetreVerre)Champ(e, "fenetre")!;
        var liste = (System.Windows.Controls.ComboBox)Champ(e, "champSource")!;
        var w = new StringWriter();
        w.WriteLine($"encart {f.Cadre}, visible {f.IsVisible}, liste visible {liste.IsVisible}");
        liste.IsDropDownOpen = true;
        await Task.Delay(800);
        var popup = (System.Windows.Controls.Primitives.Popup)liste.Template.FindName("PART_Popup", liste);
        var enfant = (System.Windows.FrameworkElement)popup.Child;
        var haut = enfant.PointToScreen(new System.Windows.Point(0, 0));
        var bas = enfant.PointToScreen(new System.Windows.Point(enfant.ActualWidth, enfant.ActualHeight));
        w.WriteLine($"liste {haut} -> {bas}");
        if (System.Windows.PresentationSource.FromVisual(enfant) is System.Windows.Interop.HwndSource hs && GetWindowDisplayAffinity(hs.Handle, out var aff)) w.WriteLine($"liste cachée à la lecture de l'écran : {aff == 0x11}");
        // Un point de la liste sous l'encart, sinon le dernier de la liste.
        double y = Math.Max(f.Cadre.Bottom + 15, haut.Y + 15);
        if (y > bas.Y - 5) y = bas.Y - 10;
        var point = new System.Windows.Point((haut.X + bas.X) / 2, y);
        w.WriteLine($"clic dans la liste en {point}, sous l'encart : {point.Y > f.Cadre.Bottom}");
        await Clic(point);
        w.WriteLine($"après le choix : encart visible {f.IsVisible}, liste ouverte {liste.IsDropDownOpen}, texte « {liste.Text} »");
        await Clic(new System.Windows.Point(f.Cadre.Left - 300, Math.Max(50, f.Cadre.Top - 300)));
        w.WriteLine($"après un clic ailleurs : encart visible {f.IsVisible}");
        File.WriteAllText(sortie, w.ToString());
        System.Windows.Application.Current.Shutdown();
    }

    public static void Montrer(double x, double y)
    {
        var app = new System.Windows.Application { ShutdownMode = System.Windows.ShutdownMode.OnExplicitShutdown };
#pragma warning disable WPF0001
        // Le même thème que l'app : il change l'allure des fenêtres.
        app.ThemeMode = Environment.GetEnvironmentVariable("OCULURIS_SOMBRE") is { } force ? (force == "1" ? System.Windows.ThemeMode.Dark : System.Windows.ThemeMode.Light) : System.Windows.ThemeMode.System;
#pragma warning restore WPF0001
        app.Startup += (_, _) =>
        {
            var d = Oculuris.Detecteur.Creer(Oculuris.Detecteur.Script())!;
            Souris.Demarrer();
            CaptureUtilisateur.SurveillerSurgissantes();
            var encarts = new Encarts(new Bibliotheque(), d.Codes);
            encarts.Completer = (r, s) => d.Completer(r, s);
            encarts.Lire = s => d.Detecter(s, "").FirstOrDefault(x => !x.EstArticle || x.Code != null);
            if (Environment.GetEnvironmentVariable("OCULURIS_RENVOIS") != null) encarts.Citer = (t, r) => t.Length > 200_000 ? new() : Renvois.Resoudre(d.Detecter(t, ""), t, r);
            var r = d.Detecter(Environment.GetEnvironmentVariable("OCULURIS_MENTION") ?? "Selon l'article 1240, tout fait quelconque", "").First();
            encarts.Montrer(r, new System.Windows.Rect(x, y, 40, 40));
            if (Environment.GetEnvironmentVariable("OCULURIS_SORTIE") is { } sortie) _ = Cliquer(encarts, sortie);
            if (Environment.GetEnvironmentVariable("OCULURIS_CAPTURE") is { } fichier) _ = Capturer(encarts, fichier);
            if (Environment.GetEnvironmentVariable("OCULURIS_GLISSER") is { } dossier) _ = Glisser(encarts, dossier);
            if (Environment.GetEnvironmentVariable("OCULURIS_PHOTO") is { } photo) _ = Photo(encarts, photo);
            if (Environment.GetEnvironmentVariable("OCULURIS_OMBRE") is { } ombre) _ = MesurerOmbre(encarts, ombre);
            if (Environment.GetEnvironmentVariable("OCULURIS_ROUVRIR") is { } rouvrir) _ = Rouvrir(encarts, r, x, y, rouvrir);
            if (Environment.GetEnvironmentVariable("OCULURIS_OUTIL") is { } outil) _ = Outil(encarts, outil);
            if (Environment.GetEnvironmentVariable("OCULURIS_ENLIGNE") is { } enLigne) _ = EnLigne(encarts, enLigne);
            var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(90) };
            t.Tick += (_, _) => app.Shutdown();
            t.Start();
        };
        app.Run();
    }
}

