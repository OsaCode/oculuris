using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Xml;
using Microsoft.Data.Sqlite;

namespace Oculuris;

public sealed record ArticleTraite
{
    public string Num { get; set; } = "";
    public string Titre { get; set; } = "";
    /// <summary>« ex-article 81 TCE »</summary>
    public string Note { get; set; } = "";
    public string Texte { get; set; } = "";
}

/// <summary>Traités européens et textes constitutionnels que la base LEGI ne contient pas.</summary>
public sealed record Traite(string Id, string Nom, string Sigle, int Dernier)
{
    public static readonly Traite[] Tous =
    {
        new("convedh", "Convention européenne des droits de l'homme", "Conv. EDH", 59),
        new("p1", "Protocole n° 1 à la Convention européenne des droits de l'homme", "Prot. n° 1 Conv. EDH", 6),
        new("p4", "Protocole n° 4 à la Convention européenne des droits de l'homme", "Prot. n° 4 Conv. EDH", 7),
        new("p6", "Protocole n° 6 à la Convention européenne des droits de l'homme", "Prot. n° 6 Conv. EDH", 9),
        new("p7", "Protocole n° 7 à la Convention européenne des droits de l'homme", "Prot. n° 7 Conv. EDH", 10),
        new("p12", "Protocole n° 12 à la Convention européenne des droits de l'homme", "Prot. n° 12 Conv. EDH", 6),
        new("p13", "Protocole n° 13 à la Convention européenne des droits de l'homme", "Prot. n° 13 Conv. EDH", 8),
        new("p16", "Protocole n° 16 à la Convention européenne des droits de l'homme", "Prot. n° 16 Conv. EDH", 11),
        new("tue", "TUE", "TUE", 55),
        new("tfue", "TFUE", "TFUE", 358),
        new("charte", "Charte des droits fondamentaux de l'Union européenne", "Charte UE", 54),
        new("ddhc", "Déclaration des droits de l'homme et du citoyen de 1789", "DDHC", 17),
        new("preambule46", "Préambule de la Constitution du 27 octobre 1946", "Préambule 1946", 18),
    };
    /// <summary>À part : cette Constitution vient d'abord de la source « Lois », qui en garde les versions antérieures.</summary>
    public static readonly Traite Const58 = new("const58", "Constitution du 4 octobre 1958", "Const.", 89);
    public static Traite? Trouver(string? code) => Tous.FirstOrDefault(t => "traite:" + t.Id == code);
    public static List<CodeConnu> Codes => Tous.Select(t => new CodeConnu("traite:" + t.Id, t.Nom)).ToList();

    /// <summary>Livrés avec Oculuris : courts, définitifs et toujours utiles hors connexion.</summary>
    public static readonly Dictionary<string, string[]> Integres = new() { ["ddhc"] = TextesIntegres.Ddhc, ["preambule46"] = TextesIntegres.Preambule46 };

    /// <summary>Page à ouvrir pour cet article.</summary>
    public (string? lien, string nom) Page(string num)
    {
        var n = new string('0', Math.Max(0, 3 - num.Length)) + num;
        return Id switch
        {
            "tfue" => ($"https://eur-lex.europa.eu/legal-content/FR/TXT/?uri=CELEX:12016E{n}", "Ouvrir sur EUR-Lex"),
            "tue" => ($"https://eur-lex.europa.eu/legal-content/FR/TXT/?uri=CELEX:12016M{n}", "Ouvrir sur EUR-Lex"),
            "charte" => ($"https://eur-lex.europa.eu/legal-content/FR/TXT/?uri=CELEX:12016P{n}", "Ouvrir sur EUR-Lex"),
            "const58" => (BaseTraites.Adresse1958, "Ouvrir au Conseil constitutionnel"),
            "ddhc" => ($"https://www.senat.fr/reglement/reglement{((int.TryParse(num, out var k) ? k : 1) < 7 ? 125 : 126)}.html", "Ouvrir au Sénat"),
            "preambule46" => ("https://www.senat.fr/reglement/reglement127.html", "Ouvrir au Sénat"),
            _ => (BaseTraites.AdresseEDH, "Ouvrir le texte de la Cour"),
        };
    }
}

/// <summary>Copie locale des traités, téléchargée sur les sites officiels et découpée en articles.</summary>
public sealed class BaseTraites : SourceOfficielle
{
    public static readonly BaseTraites Habituelle = new(Path.Combine(Dossiers.Racine, "Traités"), "https://eur-lex.europa.eu/legal-content/FR/TXT/HTML/?uri=CELEX:", new[] { "tue", "tfue", "charte" }, PartieLocale.Traites);
    public static readonly BaseTraites Cedh = new(Path.Combine(Dossiers.Racine, "CEDH"), AdresseEDH, new[] { "convedh" }, PartieLocale.Cedh);
    public static readonly BaseTraites Constitution1958 = new(Path.Combine(Dossiers.Racine, "Constitution de 1958"), Adresse1958, new[] { "const58" }, PartieLocale.Const58);
    public static BaseTraites Pour(string id) => id == "const58" ? Constitution1958 : Contenu("convedh").Contains(id) ? Cedh : Habituelle;
    private static string[] Contenu(string groupe) => groupe == "convedh" ? new[] { "convedh", "p1", "p4", "p6", "p7", "p12", "p13", "p16" } : new[] { groupe };
    public const string AdresseEDH = "https://www.echr.coe.int/documents/d/echr/Convention_FRA";
    public const string AdresseSecours = "https://rm.coe.int/1680a2353e";
    public const string Adresse1958 = "https://www.conseil-constitutionnel.fr/le-bloc-de-constitutionnalite/texte-integral-de-la-constitution-du-4-octobre-1958-en-vigueur";

    private readonly string dossier, source;
    public readonly string[] Groupes;
    public readonly PartieLocale Partie;
    public BaseTraites(string dossier, string source, string[] groupes, PartieLocale partie) { this.dossier = dossier; this.source = source; Groupes = groupes; Partie = partie; }
    public override string Dossier => dossier;
    public override string Source => source;
    public override string NomFichier => "traites.sqlite";
    public override HashSet<PartieLocale> Parties => Installee ? new() { Partie } : new();

    public ArticleTraite? Article(string traite, string num) => Articles(traite).FirstOrDefault(a => a.Num == num);
    public List<string> Numeros(string traite) => Articles(traite).Select(a => a.Num).ToList();
    public bool Contient(string traite) => Articles(traite).Count > 0;

    private List<ArticleTraite> Articles(string traite)
    {
        if (!Installee) return new();
        try
        {
            using var db = new Sqlite(Fichier, false);
            return db.Lignes("SELECT num,titre,note,texte FROM articles WHERE traite=?", new[] { traite }, l => new ArticleTraite { Num = l.Texte(0), Titre = l.Texte(1), Note = l.Texte(2), Texte = l.Texte(3) });
        }
        catch { return new(); }
    }

    /// <summary>Ces textes changent très rarement : une vérification par mois suffit en arrière-plan.</summary>
    public override void Actualiser(bool complete, HashSet<PartieLocale> voulues, Action<EtapeBase> progres)
    {
        bool manque = Groupes.SelectMany(Contenu).Any(x => !Contient(x));
        if (Date is { } d && (DateTime.UtcNow - d).TotalDays < (manque ? (complete ? 0 : 1) : complete ? 1 : 30)) return;
        Directory.CreateDirectory(Dossier);
        var tous = new List<(string, List<ArticleTraite>)>();
        var echecs = new List<string>();
        for (int i = 0; i < Groupes.Length; i++)
        {
            Annulation.Verifier();
            progres(new EtapeBase.MisesAJour(i, Groupes.Length));
            var id = Groupes[i];
            var attendus = Contenu(id);
            var lus = new List<(string, List<ArticleTraite>)>();
            try
            {
                lus = TelechargerTraite(id);
                var absents = attendus.Where(a => !lus.Any(l => l.Item1 == a)).ToList();
                if (absents.Count > 0) echecs.Add("textes non découpés : " + string.Join(", ", absents.Select(a => Traite.Trouver("traite:" + a)?.Sigle).Where(x => x != null)));
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception e) { echecs.Add(e.Message); }
            tous.AddRange(lus);
            foreach (var a in attendus) if (Contient(a) && !lus.Any(l => l.Item1 == a)) tous.Add((a, Articles(a)));
        }
        Annulation.Verifier();
        if (tous.Count == 0) throw new Erreur(string.Join(" ; ", echecs));
        var neuve = Path.Combine(Dossier, $"nouvelle-{Guid.NewGuid()}.sqlite");
        try
        {
            using (var db = new Sqlite(neuve, true))
            {
                db.Executer("CREATE TABLE articles(traite TEXT, num TEXT, titre TEXT, note TEXT, texte TEXT, PRIMARY KEY(traite,num)); CREATE TABLE infos(cle TEXT PRIMARY KEY, valeur TEXT); BEGIN;");
                foreach (var (id, l) in tous) foreach (var a in l) db.Modifier("INSERT INTO articles VALUES(?,?,?,?,?)", id, a.Num, a.Titre, a.Note, a.Texte);
                db.Modifier("INSERT INTO infos VALUES('archive',?)", Dates.Horodatage(DateTime.UtcNow));
                db.Executer("COMMIT");
            }
            SqliteConnection.ClearAllPools();
            File.Move(neuve, Fichier, true);
        }
        finally { try { File.Delete(neuve); } catch { } }
        if (echecs.Count > 0) throw new Erreur(string.Join(" ; ", echecs));
    }

    private static byte[]? Lire(string u) { try { return Reseau.Lire(u, 90, 3, Reseau.Agent); } catch (OperationCanceledException) { throw; } catch { return null; } }

    private List<(string, List<ArticleTraite>)> TelechargerTraite(string id)
    {
        var nom = Traite.Trouver("traite:" + id)?.Nom ?? id;
        if (id == "const58")
        {
            var d = Lire(Adresse1958) ?? throw new Erreur("la Constitution de 1958 n'a pas pu être téléchargée");
            var l = Decouper1958(Lignes(d)) ?? throw new Erreur("la Constitution de 1958 n'a pas pu être découpée en articles");
            return new() { (id, l) };
        }
        if (Traite.Trouver("traite:" + id) is not { } t) return new();
        if (id == "convedh")
        {
            var acquis = Fedlex.Lire();
            var attendus = Contenu(id);
            string? manque = null;
            if (acquis.Count < attendus.Length)
            {
                var livret = Lire(AdresseEDH) is { } pdf ? LecturesPDF(pdf) : new List<string>();
                var lu = DecouperEDH(livret);
                var secours = new List<string>();
                if (!acquis.ContainsKey("convedh") && !lu.textes.Any(x => x.Item1 == "convedh"))
                {
                    secours = Lire(AdresseSecours) is { } pdf2 ? LecturesPDF(pdf2) : new List<string>();
                    foreach (var x in secours) if (!lu.textes.Any(y => y.Item1 == "convedh")) lu = DecouperEDH(livret, x);
                }
                foreach (var (a, l) in lu.textes) acquis.TryAdd(a, l);
                if (acquis.Count == 0 && livret.Count == 0 && secours.Count == 0) throw new Erreur("la Convention européenne des droits de l'homme n'a pas pu être téléchargée");
                manque = lu.manque;
                var trace = Path.Combine(Dossier, "convention-lue.txt");
                try
                {
                    if (acquis.Count == attendus.Length) File.Delete(trace);
                    else File.WriteAllText(trace, string.Join("\n\n########## LECTURE SUIVANTE ##########\n\n", livret.Concat(secours)));
                }
                catch { }
            }
            if (acquis.Count == 0) throw new Erreur("textes non découpés : " + (manque ?? ""));
            return attendus.Where(acquis.ContainsKey).Select(a => (a, acquis[a])).ToList();
        }
        var celex = id switch { "tue" => "12016M", "tfue" => "12016E", _ => "12016P" };
        var essais = new Func<List<string>?>[]
        {
            () => { try { return OfficeUE.Trouver(new[] { celex + "/TXT" }, Dates.Aujourdhui()).Values.FirstOrDefault() is { } f ? OfficeUE.Lignes(f) : null; } catch (OperationCanceledException) { throw; } catch { return null; } },
            () => Lire(Source + celex + "/TXT") is { } h ? Lignes(h) : null,
        };
        foreach (var e in essais) if (e() is { } x && Decouper(x, t) is { } l) return new() { (id, l) };
        throw new Erreur($"{nom} : le site de l'Union européenne ne répond pas comme prévu, réessaie plus tard");
    }

    // Découpage

    public static List<string> Lignes(byte[] html)
    {
        var s = Encoding.UTF8.GetString(html);
        foreach (var b in new[] { "head", "script", "style", "nav", "aside", "footer" }) s = Regex.Replace(s, $@"(?is)<{b}[\s>].*?</{b}>", "\n");
        s = Regex.Replace(s, @"\s+", " ");
        s = Regex.Replace(s, @"(?i)</(p|div|li|tr|td|h[1-6]|table)>|<br\s*/?>|<hr[^>]*>|<(p|div|h[1-6]|li|td)(\s[^>]*)?>", "\n");
        s = Regex.Replace(s, @"&#(\d+);", "\u0001$1\u0002");
        s = Nettoyage.Brut(s);
        s = Regex.Replace(s, "\u0001(\\d+)\u0002", m => int.TryParse(m.Groups[1].Value, out var c) && c <= 0x10FFFF && (c < 0xD800 || c > 0xDFFF) ? char.ConvertFromUtf32(c) : "");
        return Nettoyer(s.Split('\n'));
    }

    private static List<string> Nettoyer(IEnumerable<string> l) =>
        l.Select(x => Regex.Replace(x, "[\\s  ]+", " ").Trim(' ')).Where(x => x.Length > 0).ToList();

    private static string[]? Correspond(string s, string motif)
    {
        var m = Regex.Match(s, motif);
        return m.Success ? m.Groups.Cast<Group>().Select(g => g.Success ? g.Value : "").ToArray() : null;
    }

    private static List<Dictionary<int, List<string>>> Suites(List<string> lignes, int dernier)
    {
        const string coupure = @"^(?:(?:PREMIÈRE|DEUXIÈME|TROISIÈME|QUATRIÈME|CINQUIÈME|SIXIÈME|SEPTIÈME) PARTIE|(?:TITRE|Titre) [IVXL]+\b|(?:CHAPITRE|Chapitre|SECTION|Section|SOUS-SECTION|Sous-section) [\dIVX]+\b|PROTOCOLES?\b|ANNEXES?\b|DÉCLARATIONS?\b|Protocole (?:additionnel|n[o°])|En foi de quoi|EN FOI DE QUOI|Fait à )";
        var r = new List<Dictionary<int, List<string>>>();
        int? actuel = null;
        foreach (var l in lignes)
        {
            int? numero = null;
            var reste = "";
            if (Correspond(l, @"^(?:Article|ARTICLE) (?:(premier|PREMIER|1er)|(\d{1,3}))(?: ?\( ?\d+ ?\))*(?:\.? ?[-–—] ?(.*)|\.)?$") is { } m)
            {
                numero = m[1].Length == 0 ? int.Parse(m[2]) : 1;
                reste = m[3];
            }
            if (numero is { } n)
            {
                if (n == 1) r.Add(new());
                actuel = null;
                if (r.Count > 0 && n <= dernier && !r[^1].ContainsKey(n))
                {
                    r[^1][n] = reste.Length == 0 ? new() : new() { reste };
                    actuel = n;
                }
            }
            else if (Correspond(l, coupure) != null) actuel = null;
            else if (actuel is { } a) r[^1][a].Add(l);
        }
        return r;
    }

    private static bool Complete(Dictionary<int, List<string>> s, int dernier) => Enumerable.Range(1, dernier).All(n => s.TryGetValue(n, out var l) && l.Count > 0);

    /// <summary>Renvoie null si un seul article manque : mieux vaut une erreur qu'un traité incomplet.</summary>
    public static List<ArticleTraite>? Decouper(List<string> lignes, Traite t)
    {
        var s = Suites(lignes, t.Dernier).FirstOrDefault(x => Complete(x, t.Dernier));
        if (s == null) return null;
        return Enumerable.Range(1, t.Dernier).Select(n =>
        {
            var l = s[n].Where(x => Correspond(x, @"^(?:C \d+/\d+|\d+\.\d+\.\d{4}|FR|Journal officiel de l.Union européenne)$") == null).ToList();
            var a = new ArticleTraite { Num = n.ToString() };
            if (l.Count > 0 && Correspond(l[0], @"^\((ex-articles? .*?)\)(?: ?\( ?\d+ ?\))*$") is { } m) { a.Note = m[1]; l.RemoveAt(0); }
            if (t.Id == "charte" && l.Count > 1) { a.Titre = l[0]; l.RemoveAt(0); }
            a.Texte = string.Join("\n\n", RecollerListes(l));
            return a;
        }).ToList();
    }

    /// <summary>« a) » et son texte sont dans deux cases d'un tableau.</summary>
    public static List<string> RecollerListes(List<string> l)
    {
        var p = new List<string>();
        var attente = "";
        foreach (var x in l)
        {
            if (Correspond(x, @"^(?:\(?(?:[a-z]{1,4}|\d{1,3})(?: (?:bis|ter|quater|quinquies|sexies))?\)|[—–•-]|\d{1,3}(?: (?:bis|ter))?\.)$") != null) { attente += x + " "; continue; }
            p.Add(attente + x);
            attente = "";
        }
        if (attente.Length > 0) p.Add(attente);
        return p;
    }

    /// <summary>« ARTICLE 34-1. » : numéros composés, et trous laissés par les articles abrogés.</summary>
    public static List<ArticleTraite>? Decouper1958(List<string> lignes)
    {
        var r = new List<ArticleTraite>();
        var textes = new List<List<string>>();
        bool ouvert = false;
        foreach (var l in lignes)
        {
            if (Correspond(l, @"^(?:ARTICLE|Article) (PREMIER|premier|1er|\d{1,2}(?:-\d{1,2})?) ?\.?$") is { } m)
            {
                var num = m[1].Length > 0 && char.IsDigit(m[1][0]) && m[1] != "1er" ? m[1] : "1";
                ouvert = !r.Any(a => a.Num == num);
                if (ouvert) { r.Add(new ArticleTraite { Num = num }); textes.Add(new()); }
            }
            else if (Correspond(l, @"^(?:Titre|TITRE) (?:premier|PREMIER|[IVX]+)\b|^Inscription aux lettres d") != null) ouvert = false;
            else if (ouvert) textes[^1].Add(l);
        }
        for (int i = 0; i < r.Count; i++) r[i].Texte = string.Join("\n\n", textes[i]);
        if (r.Count < 90 || textes.Any(t => t.Count == 0) || !new[] { "1", "11", "16", "34", "49", "55", "61-1", "66-1", "72-2", "88-1", "89" }.All(n => r.Any(a => a.Num == n))) return null;
        return r;
    }

    private static List<Dictionary<int, List<string>>> SuitesEDH(string texte, bool livret)
    {
        var lignes = new List<string>();
        foreach (var l in Nettoyer(Regex.Split(texte, "\r\n|\r|\n")))
        {
            if (lignes.Count > 0 && lignes[^1] == "ARTICLE" && Correspond(l, @"^\d{1,2}$") != null) lignes[^1] += " " + l; else lignes.Add(l);
        }
        const string parasite = @"^(?:\d{1,3}(?: \d{1,3})?|_{3,}|STC?E (?:n[°o] ?)?\d+ [–-].*|\d ?Texte amendé conformément.*|vigueur le 1er août 2021\.?|\*.*)$";
        const string coupure = @"^(?:TITRE [IVX]+\b|Protocole (?:additionnel|n[°o])|PROTOCOLE|Fait à |EN FOI DE QUOI|En foi de quoi)";
        var entete = livret ? @"^ARTICLE (\d{1,2})(?:er)?(?: ?[–—:.-])?(?: (.+))?$" : @"^Article (\d{1,2}) ?[–—-] ?(.+?)(?: ?\d)?$";
        var r = new List<Dictionary<int, List<string>>>();
        int? actuel = null;
        foreach (var l in lignes)
        {
            if (Correspond(l, parasite) != null) continue;
            if (Correspond(l, entete) is { } m && int.TryParse(m[1], out var n))
            {
                if (n == 1) r.Add(new());
                actuel = null;
                if (r.Count > 0 && !r[^1].ContainsKey(n))
                {
                    r[^1][n] = m[2].Length == 0 ? new() : new() { m[2] };
                    actuel = n;
                }
            }
            else if (Correspond(l, coupure) != null && (actuel is not { } a || r[^1][a].Count == 0 || r[^1][a][^1].Length == 0 || ".;»".Contains(r[^1][a][^1][^1]))) actuel = null;
            else if (actuel is { } b) r[^1][b].Add(l);
        }
        return r;
    }

    private static List<ArticleTraite> ArticlesEDH(Dictionary<int, List<string>> s, int dernier) =>
        Enumerable.Range(1, dernier).Select(n =>
        {
            var l = s[n].ToList();
            var titre = "";
            if (l.Count > 1 && Correspond(l[0], @"^\d") == null && !l[0].EndsWith("."))
            {
                titre = l[0]; l.RemoveAt(0);
                while (l.Count > 1 && l[0].Length > 0 && Correspond(l[0], @"^(?:[a-z][.)]|\d)") == null
                       && (char.IsLower(l[0][0]) || (l[0].Length < 28 && !".:;,".Contains(l[0][^1]) && !(l[1].Length > 0 && char.IsLower(l[1][0])))))
                {
                    titre += " " + l[0]; l.RemoveAt(0);
                }
            }
            return new ArticleTraite { Num = n.ToString(), Titre = titre, Texte = string.Join("\n\n", Recoller(l)) };
        }).ToList();

    /// <summary>Essaie chaque lecture du document et garde, pour chaque texte, la première qui est complète.</summary>
    public static (List<(string, List<ArticleTraite>)> textes, string? manque) DecouperEDH(List<string> livret, string? convention = null)
    {
        var r = new Dictionary<string, List<ArticleTraite>>();
        var meilleur = new Dictionary<int, List<string>>();
        string? Quel(Dictionary<int, List<string>> s)
        {
            var un = string.Join(" ", (s.GetValueOrDefault(1) ?? new()).Take(8)).ToLowerInvariant();
            if (un.Contains("respecter les droits de l")) return "convedh";
            if (un.Contains("protection de la propriété")) return "p1";
            if (un.Contains("emprisonnement pour dette")) return "p4";
            if (un.Contains("expulsion d")) return "p7";
            if (un.Contains("interdiction générale de la discrimination")) return "p12";
            if (un.Contains("hautes juridictions")) return "p16";
            if (un.Contains("abolition de la peine de mort")) return string.Join(" ", s.GetValueOrDefault(2) ?? new()).ToLowerInvariant().Contains("temps de guerre") ? "p6" : "p13";
            return null;
        }
        var lectures = livret.Select(x => (x, true)).Concat(convention != null ? new[] { (convention, false) } : Array.Empty<(string, bool)>());
        foreach (var (texte, estLivret) in lectures)
        {
            foreach (var s in SuitesEDH(texte, estLivret))
            {
                if (Quel(s) is not { } id || Traite.Trouver("traite:" + id) is not { } t) continue;
                if (id == "convedh" && s.Count > meilleur.Count) meilleur = s;
                if (r.ContainsKey(id) || !Complete(s, t.Dernier)) continue;
                var l = ArticlesEDH(s, t.Dernier);
                if (id == "convedh" && (!l[5].Titre.ToLowerInvariant().Contains("procès équitable") || !l[7].Titre.ToLowerInvariant().Contains("vie privée"))) continue;
                r[id] = l;
            }
        }
        var ids = new[] { "convedh", "p1", "p4", "p6", "p7", "p12", "p13", "p16" };
        var absents = ids.Where(i => !r.ContainsKey(i)).ToList();
        string? manque = null;
        if (absents.Count > 0)
        {
            manque = string.Join(", ", absents.Select(a => Traite.Trouver("traite:" + a)?.Sigle).Where(x => x != null));
            if (absents.Contains("convedh"))
                manque += meilleur.Count == 0 ? " (aucun article reconnu)" : " (articles illisibles : " + string.Join(", ", Enumerable.Range(1, 59).Where(k => !meilleur.TryGetValue(k, out var x) || x.Count == 0).Take(6)) + ")";
        }
        return (ids.Where(r.ContainsKey).Select(i => (i, r[i])).ToList(), manque);
    }

    /// <summary>Un PDF coupe chaque ligne : on recolle celles d'un même paragraphe.</summary>
    private static List<string> Recoller(List<string> l)
    {
        var traits = new[] { "celui", "celle", "ceux", "celles", "peut", "lui", "elle", "même", "au", "non", "ci", "est", "vis", "doit", "sous", "contre" };
        var r = new List<string>();
        foreach (var x in l)
        {
            bool nouveau = Correspond(x, @"^(?:\d{1,2}\.|[a-z][.)]|[ivx]+[.)]) ?") != null;
            if (r.Count == 0 || nouveau || r[^1].Length == 0 || ".;:".Contains(r[^1][^1])) { r.Add(x); continue; }
            var d = r[^1];
            if (d.EndsWith("-") && x.Length > 0 && char.IsLower(x[0]))
            {
                var mot = Regex.Split(d[..^1], @"[^\p{L}]+").LastOrDefault(w => w.Length > 0)?.ToLowerInvariant() ?? "";
                r[^1] = (traits.Contains(mot) ? d : d[..^1]) + x;
            }
            else r[^1] = d + " " + x;
        }
        return r;
    }

    /// <summary>Trois lectures du même PDF : dans l'ordre du fichier, par demi-page, et ligne par ligne de haut en bas.</summary>
    public static List<string> LecturesPDF(byte[] d)
    {
        try
        {
            using var pdf = UglyToad.PdfPig.PdfDocument.Open(d);
            var ordre = new List<string>();
            var moities = new List<string>();
            var positions = new List<string>();
            foreach (var page in pdf.GetPages())
            {
                ordre.Add(UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor.ContentOrderTextExtractor.GetText(page));
                var mots = page.GetWords().ToList();
                double w = page.Width, h = page.Height;
                var zones = w > h ? new[] { (0.0, w / 2), (w / 2, w) } : new[] { (0.0, w) };
                foreach (var (x0, x1) in zones)
                {
                    var dedans = mots.Where(m => { var c = (m.BoundingBox.Left + m.BoundingBox.Right) / 2; return c >= x0 && c < x1; }).ToList();
                    var lignes = new List<(double y, List<UglyToad.PdfPig.Content.Word> mots)>();
                    foreach (var m in dedans.OrderByDescending(m => m.BoundingBox.Bottom))
                    {
                        var hauteur = Math.Max(2, m.BoundingBox.Height);
                        int k = lignes.FindIndex(l => Math.Abs(l.y - m.BoundingBox.Bottom) < hauteur * 0.5);
                        if (k >= 0) lignes[k].mots.Add(m); else lignes.Add((m.BoundingBox.Bottom, new() { m }));
                    }
                    var texte = lignes.OrderByDescending(l => l.y).Select(l => string.Join(" ", l.mots.OrderBy(m => m.BoundingBox.Left).Select(m => m.Text))).ToList();
                    moities.Add(string.Join("\n", texte));
                    positions.AddRange(texte);
                }
            }
            return new() { string.Join("\n", ordre), string.Join("\n", moities), string.Join("\n", positions) };
        }
        catch { return new(); }
    }
}

/// <summary>Recueil officiel suisse : la Convention européenne des droits de l'homme y est publiée en français, en XML structuré et à jour.</summary>
public static class Fedlex
{
    public static readonly Dictionary<string, string> Textes = new() { ["0.101"] = "convedh", ["0.101.06"] = "p6", ["0.101.07"] = "p7", ["0.101.093"] = "p13" };

    public static Dictionary<string, List<ArticleTraite>> Lire()
    {
        var liste = string.Join(", ", Textes.Keys.OrderBy(k => k, StringComparer.Ordinal).Select(k => $"\"{k}\""));
        var q = "PREFIX jolux: <http://data.legilux.public.lu/resource/ontology/jolux#> PREFIX skos: <http://www.w3.org/2004/02/skos/core#> "
            + $"SELECT DISTINCT (STR(?n) AS ?rs) (STR(?d) AS ?jour) (STR(?u) AS ?adresse) WHERE {{ ?ca a jolux:ConsolidationAbstract ; jolux:classifiedByTaxonomyEntry/skos:notation ?n . FILTER(STR(?n) IN ({liste})) "
            + "?c jolux:isMemberOf ?ca ; jolux:dateApplicability ?d ; jolux:isRealizedBy ?e . ?e jolux:language <http://publications.europa.eu/resource/authority/language/FRA> ; jolux:isEmbodiedBy ?m . "
            + "?m jolux:userFormat <https://fedlex.data.admin.ch/vocabulary/user-format/xml> ; jolux:isExemplifiedBy ?u }";
        string csv;
        try { csv = Sparql.Demander("https://fedlex.data.admin.ch/sparqlendpoint", q); }
        catch (OperationCanceledException) { throw; }
        catch { return new(); }
        var choix = new Dictionary<string, (string jour, string adresse)>();
        var aujourdhui = Dates.Aujourdhui();
        foreach (var l in OfficeUE.Csv(csv).Skip(1))
        {
            if (l.Count != 3 || !Textes.TryGetValue(l[0], out var id)) continue;
            if (string.CompareOrdinal(l[1], aujourdhui) > 0 || !l[2].StartsWith("https://fedlex.data.admin.ch/")) continue;
            if (string.CompareOrdinal(l[1], choix.TryGetValue(id, out var c) ? c.jour : "") <= 0) continue;
            choix[id] = (l[1], l[2]);
        }
        var r = new Dictionary<string, List<ArticleTraite>>();
        foreach (var (id, c) in choix)
        {
            if (Traite.Trouver("traite:" + id) is not { } t) continue;
            byte[] x;
            try { x = Reseau.Lire(c.adresse, 90, 3, Reseau.Agent); } catch (OperationCanceledException) { throw; } catch { continue; }
            if (Articles(x, t.Dernier) is not { } a) continue;
            if (id == "convedh" && !a[5].Titre.ToLowerInvariant().Contains("procès équitable")) continue;
            r[id] = a;
        }
        return r;
    }

    /// <summary>Akoma Ntoso, la norme XML des textes de loi : &lt;article eId="art_6"&gt;&lt;num/&gt;&lt;heading/&gt;&lt;paragraph&gt;…</summary>
    public static List<ArticleTraite>? Articles(byte[] xml, int dernier)
    {
        var articles = new List<ArticleTraite>();
        var pile = new List<string>();
        var tampon = new StringBuilder();
        string repere = "", titre = "";
        var blocs = new List<string>();
        string? num = null;
        int ignore = 0;
        string Vider()
        {
            var t = Regex.Replace(tampon.ToString(), "[\\s  ]+", " ").Trim(' ');
            tampon.Clear();
            return t;
        }
        void Deposer()
        {
            var t = Vider();
            if (t.Length > 0) { blocs.Add(repere + t); repere = ""; }
        }
        try
        {
            using var lecteur = XmlReader.Create(new MemoryStream(xml), new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null });
            while (lecteur.Read())
            {
                switch (lecteur.NodeType)
                {
                    case XmlNodeType.Element:
                        {
                            var n = lecteur.LocalName;
                            bool vide = lecteur.IsEmptyElement;
                            pile.Add(n);
                            if (n is "authorialNote" or "noteRef") ignore++;
                            else if (ignore == 0)
                            {
                                if (n == "article" && num == null)
                                {
                                    (num, titre, repere) = ("", "", "");
                                    blocs = new();
                                    tampon.Clear();
                                    var id = lecteur.GetAttribute("eId");
                                    if (id != null && Regex.IsMatch(id, @"^art_\d+$")) num = id[4..];
                                }
                                else if (num != null && n is "p" or "num" or "heading" or "listIntroduction" or "listWrapUp" or "item" or "blockList") Deposer();
                                else if (n == "br") tampon.Append(' ');
                            }
                            if (vide) Fermer(n);
                            break;
                        }
                    case XmlNodeType.Text:
                    case XmlNodeType.CDATA:
                    case XmlNodeType.Whitespace:
                    case XmlNodeType.SignificantWhitespace:
                        if (ignore == 0 && num != null) tampon.Append(lecteur.Value);
                        break;
                    case XmlNodeType.EndElement:
                        Fermer(lecteur.LocalName);
                        break;
                }
            }
        }
        catch { return null; }

        void Fermer(string n)
        {
            if (pile.Count > 0) pile.RemoveAt(pile.Count - 1);
            if (n is "authorialNote" or "noteRef") { ignore--; return; }
            if (ignore != 0 || num == null) return;
            switch (n)
            {
                case "num":
                    {
                        var t = Vider();
                        if (pile.Count > 0 && pile[^1] == "article")
                        {
                            if (num == "" && Regex.Match(t, @"\d+$") is { Success: true } m) num = m.Value;
                        }
                        else if (t.Length > 0) repere += t + " ";
                        break;
                    }
                case "heading":
                    {
                        var t = Vider();
                        if (pile.Count > 0 && pile[^1] == "article") titre = t; else if (t.Length > 0) blocs.Add(t);
                        break;
                    }
                case "p": case "listIntroduction": case "listWrapUp": case "content": case "paragraph": case "item": Deposer(); break;
                case "article":
                    Deposer();
                    if (num is { Length: > 0 } x && !articles.Any(a => a.Num == x)) articles.Add(new ArticleTraite { Num = x, Titre = titre, Texte = string.Join("\n\n", blocs) });
                    num = null;
                    break;
            }
        }

        var r = Enumerable.Range(1, dernier).Select(n => articles.FirstOrDefault(a => a.Num == n.ToString())).Where(a => a != null).Select(a => a!).ToList();
        return r.Count == dernier && r.All(a => a.Texte.Length > 0) ? r : null;
    }
}

/// <summary>Requêtes SPARQL, envoyées comme le ferait curl --data-urlencode.</summary>
public static class Sparql
{
    public static string Demander(string point, string requete, int secondes = 120)
    {
        Exception? derniere = null;
        for (int i = 0; i < 3; i++)
        {
            Annulation.Verifier();
            try
            {
                using var q = new HttpRequestMessage(HttpMethod.Post, point)
                {
                    Content = new FormUrlEncodedContent(new Dictionary<string, string> { ["query"] = requete, ["format"] = "text/csv" }),
                };
                q.Headers.UserAgent.Clear();
                q.Headers.TryAddWithoutValidation("User-Agent", Reseau.Agent);
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(Annulation.Jeton);
                cts.CancelAfter(TimeSpan.FromSeconds(secondes));
                using var r = Reseau.Client.Send(q, cts.Token);
                if (!r.IsSuccessStatusCode) throw new Erreur(Reseau.Statut((int)r.StatusCode));
                using var s = new StreamReader(r.Content.ReadAsStream(cts.Token), Encoding.UTF8);
                return s.ReadToEnd();
            }
            catch (OperationCanceledException) when (Annulation.Jeton.IsCancellationRequested) { throw; }
            catch (Exception e) { derniere = e; Thread.Sleep(1500); }
        }
        throw derniere as Erreur ?? new Erreur("le site officiel ne répond pas");
    }
}

/// <summary>Règlement, directive ou décision de l'Union, tel que publié par son Office des publications.</summary>
public sealed class ActeUE
{
    public string Celex = "";
    public string Version = "";
    public string Titre = "";
    public List<ArticleTraite> Articles = new();
    public (string version, string par)? Abrogation;

    private static string? Jour(string version)
    {
        if (!version.StartsWith("0")) return null;
        var j = version.Split('-').Last();
        return j.Length == 8 ? $"{j[..4]}-{j[4..6]}-{j[6..]}" : null;
    }
    public string? AbrogeLe => Abrogation is { } a ? Jour(a.version) : null;
    public string VersionEcrite => Abrogation is { } a ? $"{Version};{a.version};{a.par}" : Version;
    public void LireVersion(string s)
    {
        var p = s.Split(';', 3);
        Version = p[0];
        Abrogation = p.Length == 3 ? (p[1], p[2]) : null;
    }
    public string? ConsolideAu => Jour(Version);
    public ArticleTraite? Article(string num) => Articles.FirstOrDefault(a => a.Num == num);
}

/// <summary>Accès de l'Office des publications (Cellar) prévu pour les programmes : pas de compte, pas de clé.</summary>
public static class OfficeUE
{
    public sealed class Fichier
    {
        public string Version = "";
        public string Titre = "";
        public List<string> Adresses = new();
        public List<Fichier> Anterieures = new();
    }

    private static List<List<string>> Demander(string select)
    {
        var q = "PREFIX xsd: <http://www.w3.org/2001/XMLSchema#> PREFIX cdm: <http://publications.europa.eu/ontology/cdm#> " + select;
        return Csv(Sparql.Demander("https://publications.europa.eu/webapi/rdf/sparql", q)).Skip(1).ToList();
    }

    public static List<List<string>> Csv(string s)
    {
        var lignes = new List<List<string>>();
        var ligne = new List<string>();
        var champ = new StringBuilder();
        bool guillemets = false;
        for (int i = 0; i < s.Length; i++)
        {
            char x = s[i];
            if (guillemets)
            {
                if (x != '"') champ.Append(x);
                else if (i + 1 < s.Length && s[i + 1] == '"') { champ.Append('"'); i++; }
                else guillemets = false;
            }
            else if (x == '"') guillemets = true;
            else if (x == ',') { ligne.Add(champ.ToString()); champ.Clear(); }
            else if (x == '\n')
            {
                ligne.Add(champ.ToString());
                lignes.Add(ligne);
                ligne = new();
                champ.Clear();
            }
            else if (x != '\r') champ.Append(x);
        }
        if (champ.Length > 0 || ligne.Count > 0) { ligne.Add(champ.ToString()); lignes.Add(ligne); }
        return lignes;
    }

    private static string Valeurs(IEnumerable<string> l) => string.Join(" ", l.Select(x => $"\"{x}\"^^xsd:string"));

    /// <summary>Pour chaque acte, la dernière version consolidée déjà applicable, ou à défaut le texte d'origine.</summary>
    public static Dictionary<string, Fichier> Trouver(IEnumerable<string> celex, string aujourdhui)
    {
        var surs = celex.Where(c => Regex.IsMatch(c, "^[0-9A-Z/]+$")).ToList();
        if (surs.Count == 0) return new();
        var candidats = new Dictionary<string, List<string>>();
        var actes = surs.Where(c => c.StartsWith("3")).ToList();
        if (actes.Count > 0)
        {
            var jour = aujourdhui.Replace("-", "");
            foreach (var l in Demander($"SELECT DISTINCT ?a ?c WHERE {{ VALUES ?a {{ {Valeurs(actes)} }} ?x cdm:resource_legal_id_celex ?a . ?w cdm:act_consolidated_consolidates_resource_legal ?x ; cdm:resource_legal_id_celex ?c }}"))
            {
                if (l.Count != 2) continue;
                var p = l[1].Split('-');
                if (p.Length != 2 || p[0] != "0" + l[0][1..] || p[1].Length != 8 || string.CompareOrdinal(p[1], jour) > 0) continue;
                if (!candidats.TryGetValue(l[0], out var c)) candidats[l[0]] = c = new();
                c.Add(l[1]);
            }
        }
        var choix = surs.Distinct().ToDictionary(c => c, c => (candidats.GetValueOrDefault(c) ?? new()).OrderByDescending(x => x, StringComparer.Ordinal).Take(2).Append(c).ToList());
        var fichiers = new Dictionary<string, Fichier>();
        foreach (var l in Demander($"SELECT DISTINCT ?c ?i ?u WHERE {{ VALUES ?c {{ {Valeurs(choix.Values.SelectMany(x => x))} }} ?w cdm:resource_legal_id_celex ?c . ?e cdm:expression_belongs_to_work ?w ; cdm:expression_uses_language <http://publications.europa.eu/resource/authority/language/FRA> . OPTIONAL {{ ?e cdm:expression_title ?u }} ?m cdm:manifestation_manifests_expression ?e ; cdm:manifestation_type ?t . ?i cdm:item_belongs_to_manifestation ?m FILTER(CONTAINS(STR(?t), \"html\")) }}"))
        {
            if (l.Count != 3) continue;
            if (!fichiers.TryGetValue(l[0], out var f)) fichiers[l[0]] = f = new Fichier { Version = l[0], Titre = l[2] };
            if ((l[1].StartsWith("http://publications.europa.eu/") || l[1].StartsWith("https://publications.europa.eu/")) && !f.Adresses.Contains(l[1])) f.Adresses.Add(l[1]);
        }
        var r = new Dictionary<string, Fichier>();
        foreach (var (c, versions) in choix)
        {
            var l = versions.Where(fichiers.ContainsKey).Select(v => fichiers[v]).Where(f => f.Adresses.Count > 0).ToList();
            foreach (var f in l) f.Adresses.Sort(StringComparer.Ordinal);
            if (l.Count == 0) continue;
            var premier = new Fichier { Version = l[0].Version, Titre = l[0].Titre, Adresses = l[0].Adresses, Anterieures = l.Skip(1).ToList() };
            if (fichiers.TryGetValue(c, out var o) && o.Titre.Length > 0) premier.Titre = o.Titre;
            r[c] = premier;
        }
        return r;
    }

    public static List<string> Lignes(Fichier f)
    {
        static string Forme(string u) => string.Join("/", u.Split('/').SkipLast(1));
        var forme = Forme(f.Adresses[0]);
        return f.Adresses.Where(u => Forme(u) == forme).SelectMany(u => BaseTraites.Lignes(Reseau.Lire(u.Replace("http://", "https://"), 120, 3, Reseau.Agent))).ToList();
    }

    public static ActeUE Telecharger(string celex, Fichier f)
    {
        var texte = Lignes(f);
        if (Decouper(texte) is { } l) return new ActeUE { Celex = celex, Version = f.Version, Titre = f.Titre, Articles = l };
        int annonce = texte.FindIndex(x => Regex.IsMatch(x, "^abrogée? par ?:?$", RegexOptions.IgnoreCase));
        string? par = annonce < 0 ? null : texte.Skip(annonce).FirstOrDefault(x => Regex.IsMatch(x, "^(?:Règlement|Directive|Décision)", RegexOptions.IgnoreCase));
        foreach (var a in f.Anterieures)
        {
            if (Decouper(Lignes(a)) is not { } l2) continue;
            return new ActeUE { Celex = celex, Version = a.Version, Titre = f.Titre, Articles = l2, Abrogation = annonce < 0 ? null : (f.Version, par ?? "") };
        }
        throw new Erreur("texte non découpé");
    }

    /// <summary>Le nombre d'articles n'est pas connu d'avance : on suit leur numérotation.</summary>
    public static List<ArticleTraite>? Decouper(List<string> brutes)
    {
        const string suffixe = "(?: (?:bis|ter|quater|quinquies|sexies|septies|octies|nonies|decies|undecies|duodecies|[a-z]))";
        var entete = new Regex($@"^(?:Article|ARTICLE) (premier|PREMIER|1er|\d{{1,3}})({suffixe}?)(?: ?\( ?\d+ ?\))*\.?$");
        var colle = new Regex(@"^(.*[.;»]) (Article \d{1,3})$");
        var fin = new Regex(@"^(?:ANNEXES?\b|Annexe [IVX\d]|Fait à |En foi de quoi|TABLEAU DE CORRESPONDANCE|\( ?\*?\d+ ?\) .)");
        var division = new Regex(@"^(?:(?:TITRE|CHAPITRE|PARTIE|SECTION|SOUS-SECTION|Titre|Chapitre|Partie|Section|Sous-section) (?:[IVXL\d]+|PREMIER|PREMIÈRE|premier|première)(?: ?(?:bis|ter|quater))?\b(?!.*[.;:,]$)|(?:PREMIÈRE|DEUXIÈME|TROISIÈME|QUATRIÈME) PARTIE)");
        var l = brutes.SelectMany(x =>
        {
            var s = Regex.Replace(x, @"[▼►][A-Z]+\d*\s?|\s?◄|\s*\( \d+ \)", "").Trim(' ');
            if (s.Length == 0) return Array.Empty<string>();
            var c = colle.Match(s);
            return c.Success ? new[] { c.Groups[1].Value, c.Groups[2].Value } : new[] { s };
        }).ToList();
        var entetes = new List<(int ligne, int n, string suffixe)>();
        for (int i = 0; i < l.Count; i++)
        {
            var m = entete.Match(l[i]);
            if (m.Success) entetes.Add((i, int.TryParse(m.Groups[1].Value, out var k) ? k : 1, m.Groups[2].Value.Trim(' ')));
        }
        var suites = new List<List<(string num, List<string> texte)>>();
        int prochain = 0, precedent = 0;
        bool ouvert = false;
        for (int i = 0; i < l.Count; i++)
        {
            if (prochain < entetes.Count && entetes[prochain].ligne == i)
            {
                var e = entetes[prochain];
                prochain++;
                bool premier = e.n == 1 && e.suffixe.Length == 0;
                bool bond = e.n > precedent + 1 && entetes.Skip(prochain).TakeWhile(x => !(x.n == 1 && x.suffixe.Length == 0)).Any(x => x.n == precedent + 1 && x.suffixe.Length == 0);
                if (premier || (suites.Count > 0 && (e.suffixe.Length == 0 ? e.n > precedent && !bond : e.n == precedent)))
                {
                    if (premier) suites.Add(new());
                    var num = e.suffixe.Length == 0 ? $"{e.n}" : $"{e.n} {e.suffixe}";
                    if (suites[^1].Any(x => x.num == num)) { ouvert = false; continue; }
                    suites[^1].Add((num, new()));
                    precedent = e.n;
                    ouvert = true;
                    continue;
                }
            }
            if (fin.IsMatch(l[i]) || division.IsMatch(l[i])) { ouvert = false; continue; }
            if (ouvert) suites[^1][^1].texte.Add(l[i]);
        }
        var poids = suites.Select(s => s.Sum(a => a.texte.Sum(t => t.Length))).ToList();
        if (poids.Count == 0) return null;
        int plusGros = poids.Max();
        if (plusGros <= 0) return null;
        int k2 = poids.FindIndex(p => p * 4 >= plusGros);
        return suites[k2].Select(a =>
        {
            var t = a.texte.Where(x => !Regex.IsMatch(x, "^[—–_-]{3,}$")).ToList();
            var r = new ArticleTraite { Num = a.num };
            if (t.Count > 1 && t[0].Length < 260 && !".;:,»".Contains(t[0][^1]) && char.IsUpper(t[0][0])) { r.Titre = t[0]; t.RemoveAt(0); }
            r.Texte = t.Count == 0 ? "(Cet article n'a plus de texte dans la version consolidée.)" : string.Join("\n\n", BaseTraites.RecollerListes(t));
            return r;
        }).ToList();
    }
}

/// <summary>Copie locale des principaux actes de l'Union, et de ceux que l'utilisateur a consultés.</summary>
public sealed class BaseActes : SourceOfficielle
{
    public static readonly BaseActes Habituelle = new(Path.Combine(Dossiers.Racine, "Union européenne"), "https://publications.europa.eu/");
    /// <summary>Liste de detecteur.js, remplie au lancement.</summary>
    public static List<CodeConnu> Principaux = new();
    private readonly string dossier, source;
    private static readonly object verrou = new();
    public BaseActes(string dossier, string source) { this.dossier = dossier; this.source = source; }
    public override string Dossier => dossier;
    public override string Source => source;
    public override string NomFichier => "actes.sqlite";
    public override HashSet<PartieLocale> Parties => Installee ? new() { PartieLocale.Ue } : new();

    private Sqlite Ouvrir()
    {
        Directory.CreateDirectory(Dossier);
        var db = new Sqlite(Fichier, true);
        db.Executer("CREATE TABLE IF NOT EXISTS actes(celex TEXT PRIMARY KEY, version TEXT, titre TEXT); CREATE TABLE IF NOT EXISTS articles(celex TEXT, rang INTEGER, num TEXT, titre TEXT, texte TEXT, PRIMARY KEY(celex,num)); CREATE TABLE IF NOT EXISTS infos(cle TEXT PRIMARY KEY, valeur TEXT);");
        return db;
    }

    private Dictionary<string, string> Versions()
    {
        var r = new Dictionary<string, string>();
        if (!Installee) return r;
        try
        {
            using var db = new Sqlite(Fichier, false);
            foreach (var (c, v) in db.Lignes("SELECT celex,version FROM actes", Array.Empty<string>(), l => (l.Texte(0), l.Texte(1))))
            {
                var p = v.Split(';');
                r[c] = p.Length > 1 ? p[1] : p[0];
            }
        }
        catch { }
        return r;
    }

    public ActeUE? Acte(string celex)
    {
        if (!Installee) return null;
        try
        {
            using var db = new Sqlite(Fichier, false);
            var a = db.Lignes("SELECT version,titre FROM actes WHERE celex=?", new[] { celex }, l => new ActeUE { Celex = celex, Version = l.Texte(0), Titre = l.Texte(1) }).FirstOrDefault();
            if (a == null) return null;
            a.LireVersion(a.Version);
            a.Articles = db.Lignes("SELECT num,titre,texte FROM articles WHERE celex=? ORDER BY rang", new[] { celex }, l => new ArticleTraite { Num = l.Texte(0), Titre = l.Texte(1), Texte = l.Texte(2) });
            return a.Articles.Count == 0 ? null : a;
        }
        catch { return null; }
    }

    public void Garder(ActeUE a, Sqlite? existante = null)
    {
        lock (verrou)
        {
            var db = existante ?? Ouvrir();
            try
            {
                db.Executer("BEGIN IMMEDIATE");
                try
                {
                    db.Modifier("DELETE FROM articles WHERE celex=?", a.Celex);
                    for (int i = 0; i < a.Articles.Count; i++) db.Modifier("REPLACE INTO articles VALUES(?,?,?,?,?)", a.Celex, (long)i, a.Articles[i].Num, a.Articles[i].Titre, a.Articles[i].Texte);
                    db.Modifier("REPLACE INTO actes VALUES(?,?,?)", a.Celex, a.VersionEcrite, a.Titre);
                    db.Executer("COMMIT");
                }
                catch
                {
                    try { db.Executer("ROLLBACK"); } catch { }
                    throw;
                }
            }
            finally { if (existante == null) db.Dispose(); }
        }
    }

    /// <summary>Une vérification par semaine : seuls les actes qui ont une nouvelle version consolidée sont retéléchargés.</summary>
    public override void Actualiser(bool complete, HashSet<PartieLocale> voulues, Action<EtapeBase> progres)
    {
        var presents = Versions();
        var ids = Principaux.Select(c => c.Id[3..]).Concat(presents.Keys).Distinct().OrderBy(x => x, StringComparer.Ordinal).ToList();
        bool manque = ids.Any(i => !presents.ContainsKey(i));
        if (Date is { } d && (DateTime.UtcNow - d).TotalDays < (complete ? (manque ? 0 : 1) : 7)) return;
        var trouves = new Dictionary<string, OfficeUE.Fichier>();
        for (int i = 0; i < ids.Count; i += 25)
        {
            Annulation.Verifier();
            foreach (var kv in OfficeUE.Trouver(ids.Skip(i).Take(25), Dates.Aujourdhui())) trouves[kv.Key] = kv.Value;
        }
        if (trouves.Count == 0) throw new Erreur("l'Office des publications de l'Union ne répond pas comme prévu");
        var aLire = ids.Where(c => !trouves.ContainsKey(c) ? !presents.ContainsKey(c) : trouves[c].Version != presents.GetValueOrDefault(c)).ToList();
        var echecs = new List<string>();
        Sqlite? db = null;
        try
        {
            for (int i = 0; i < aLire.Count; i++)
            {
                Annulation.Verifier();
                progres(new EtapeBase.MisesAJour(i, aLire.Count));
                var c = aLire[i];
                try
                {
                    if (!trouves.TryGetValue(c, out var f)) throw new Erreur("introuvable");
                    var a = OfficeUE.Telecharger(c, f);
                    db ??= Ouvrir();
                    Garder(a, db);
                }
                catch (OperationCanceledException) { throw; }
                catch { echecs.Add(Principaux.FirstOrDefault(p => p.Id == "ue:" + c)?.Nom ?? c); }
            }
            if (!Installee) throw new Erreur("aucun texte n'a pu être téléchargé");
            db ??= Ouvrir();
            db.Modifier("REPLACE INTO infos VALUES('archive',?)", Dates.Horodatage(DateTime.UtcNow));
        }
        finally { db?.Dispose(); }
        if (echecs.Count > 0)
            throw new Erreur($"{echecs.Count} acte{(echecs.Count > 1 ? "s" : "")} non installé{(echecs.Count > 1 ? "s" : "")} (" + string.Join(", ", echecs.Take(4)) + (echecs.Count > 4 ? "…" : "") + ")");
    }
}
