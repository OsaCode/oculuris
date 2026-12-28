using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Oculuris;

/// <summary>Un article parmi ceux d'une plage : « 1833 à 1844 ».</summary>
public sealed record ArticleGroupe
{
    public string Numero { get; set; } = "";
    public string Texte { get; set; } = "";
    /// <summary>Titres, chapitres et sections qui commencent avec cet article.</summary>
    public List<SousTitre>? SousTitres { get; set; }
}

public sealed record SousTitre(int Niveau, string Texte);

/// <summary>Numéro d'article découpé pour être rangé dans l'ordre du code : 1843, 1843-1, 1843-4, 1844.</summary>
public sealed class CleArticle : IComparable<CleArticle>, IEquatable<CleArticle>
{
    public string Lettres;
    public List<int[]> Jetons;

    private static readonly string[] rangs = { "bis", "ter", "quater", "quinquies", "sexies", "septies", "octies", "nonies", "decies", "undecies", "duodecies", "terdecies", "quaterdecies",
        "quindecies", "sexdecies", "septdecies", "octodecies", "novodecies", "vicies" };
    public static readonly int[] Fin = { 9 };
    private static readonly Regex morceau = new("[0-9]+|[A-Za-zà-ÿ]+", RegexOptions.CultureInvariant);

    public CleArticle(string lettres, List<int[]> jetons) { Lettres = lettres; Jetons = jetons; }

    public static CleArticle? Lire(string? numero)
    {
        if (numero == null) return null;
        var n = numero.Replace("*", "").Replace(".", "").Trim(' ');
        var lettres = new string(n.TakeWhile(char.IsUpper).ToArray());
        var jetons = new List<int[]>();
        foreach (Match m in morceau.Matches(n[lettres.Length..]))
        {
            var s = m.Value;
            if (int.TryParse(s, out var i)) jetons.Add(new[] { 2, i });
            else if (s is "er" or "ER") continue;
            else if (Array.IndexOf(rangs, s.ToLowerInvariant()) is var k and >= 0) jetons.Add(new[] { 0, k });
            else jetons.Add(new[] { 1 }.Concat(s.ToUpperInvariant().EnumerateRunes().Select(r => r.Value)).ToArray());
        }
        if (jetons.Count == 0 || jetons[0][0] != 2) return null;
        return new CleArticle(lettres, jetons);
    }

    private static int Comparer(int[] x, int[] y)
    {
        for (int i = 0; i < Math.Min(x.Length, y.Length); i++) if (x[i] != y[i]) return x[i].CompareTo(y[i]);
        return x.Length.CompareTo(y.Length);
    }

    public int CompareTo(CleArticle? b)
    {
        if (b == null) return 1;
        if (Lettres != b.Lettres) return string.CompareOrdinal(Lettres, b.Lettres);
        for (int i = 0; i < Math.Min(Jetons.Count, b.Jetons.Count); i++)
        {
            int c = Comparer(Jetons[i], b.Jetons[i]);
            if (c != 0) return c;
        }
        return Jetons.Count.CompareTo(b.Jetons.Count);
    }

    public bool Equals(CleArticle? b) => b != null && CompareTo(b) == 0;
    public override bool Equals(object? o) => o is CleArticle c && Equals(c);
    public override int GetHashCode() => Lettres.GetHashCode() ^ Jetons.Count;
    public static bool operator <(CleArticle a, CleArticle b) => a.CompareTo(b) < 0;
    public static bool operator >(CleArticle a, CleArticle b) => a.CompareTo(b) > 0;
    public static bool operator <=(CleArticle a, CleArticle b) => a.CompareTo(b) <= 0;
    public static bool operator >=(CleArticle a, CleArticle b) => a.CompareTo(b) >= 0;

    /// <summary>Début commun à tous les numéros compris entre deux bornes, pour ne pas parcourir tout un code.</summary>
    public static string Commun(CleArticle a, CleArticle b)
    {
        var p = "";
        for (int i = 0; i < Math.Min(a.Jetons.Count, b.Jetons.Count); i++)
        {
            var x = a.Jetons[i]; var y = b.Jetons[i];
            if (x.Length != 2 || y.Length != 2 || x[0] != 2 || y[0] != 2) break;
            string s = x[1].ToString(), t = y[1].ToString();
            if (i > 0) p += "-";
            if (s == t) { p += s; continue; }
            if (s.Length == t.Length)
            {
                int k = 0;
                while (k < s.Length && s[k] == t[k]) k++;
                p += s[..k];
            }
            else if (i > 0) p = p[..^1];
            break;
        }
        return p;
    }

    /// <summary>Bornes de plus en plus lointaines pour « 1101 et suivants » : 1109, 1199, 1999, puis tout le code.</summary>
    public List<CleArticle> Horizons
    {
        get
        {
            var l = new List<CleArticle>();
            for (int i = Jetons.Count - 1; i >= 0; i--)
            {
                if (!(Jetons[i].Length == 2 && Jetons[i][0] == 2)) continue;
                int n = Jetons[i][1];
                for (long dizaine = 10; dizaine <= Math.Max(10, (long)n * 10); dizaine *= 10)
                    l.Add(new CleArticle(Lettres, Jetons.Take(i).Concat(new[] { new[] { 2, (int)((n / dizaine + 1) * dizaine - 1) }, Fin }).ToList()));
            }
            l.Add(new CleArticle(Lettres, new List<int[]> { Fin }));
            return l;
        }
    }
}

public static class ReferencePlages
{
    /// <summary>Le même texte, pour un seul article.</summary>
    public static Reference Seul(this Reference r, string n) => r with { Numero = n, Jusqua = null, EtSuivants = null, Alinea = null, Version = null, Section = null, NomSection = null };
}

/// <summary>Une subdivision d'un code ou d'une loi : « Chapitre Ier : La responsabilité extracontractuelle en général ».</summary>
public sealed record Etage(string Chemin, string Titre);

public sealed partial class BaseLegi
{
    /// <summary>Numéros en vigueur ce jour-là, de <paramref name="de"/> à <paramref name="a"/> compris, dans l'ordre du code.</summary>
    public List<string> Numeros(string code, string de, string? a, string jour, int limite)
    {
        if (CleArticle.Lire(de) is not { } debut) return new();
        if (a != null)
        {
            if (CleArticle.Lire(a) is not { } fin) return new();
            return Numeros(code, debut, fin, jour);
        }
        var l = new List<string>();
        foreach (var h in debut.Horizons)
        {
            l = Numeros(code, debut, h, jour);
            if (l.Count >= limite) break;
        }
        return l.Take(limite).ToList();
    }

    private List<string> Numeros(string code, CleArticle de, CleArticle a, string jour)
    {
        using var db = Ouvrir();
        if (db == null) return new();
        var commun = CleArticle.Commun(de, a);
        var vus = new List<(CleArticle, string)>();
        foreach (var p in new HashSet<string> { de.Lettres + commun, de.Lettres.Length == 0 ? commun : de.Lettres + "*" + commun })
        {
            List<string> l;
            try { l = db.Lignes("SELECT DISTINCT num FROM articles WHERE code=? AND num>=? AND num<? AND debut<=? AND fin>?", new[] { code, p, p + "\U0010FFFF", jour, jour }, x => x.Texte(0)); }
            catch { l = new(); }
            foreach (var n in l)
            {
                if (CleArticle.Lire(n) is not { } c || c.Lettres != de.Lettres || c < de || c > a || vus.Any(v => v.Item1.Equals(c))) continue;
                vus.Add((c, n));
            }
        }
        return vus.OrderBy(v => v.Item1).Select(v => v.Item2).ToList();
    }

    public const string TablePlans = "CREATE TABLE plans(id TEXT PRIMARY KEY, chemin TEXT) WITHOUT ROWID; CREATE TABLE sections(id TEXT PRIMARY KEY, titre TEXT) WITHOUT ROWID;";
    public const string IndexPlans = "CREATE INDEX parChemin ON plans(chemin);";

    /// <summary>Base installée avant que le plan soit gardé : seul un nouveau téléchargement peut l'ajouter.</summary>
    public bool SansPlans
    {
        get
        {
            using var db = Ouvrir();
            return db != null && !db.ALaTable("sections");
        }
    }

    /// <summary>Codes qu'Oculuris reconnaît mais que la base n'a pas reçus, car elle a été installée avant leur ajout.</summary>
    public List<string> CodesAbsents
    {
        get
        {
            if (!Parties.Contains(PartieLocale.Codes)) return new();
            using var db = Ouvrir();
            if (db == null) return new();
            string? notes = null;
            try { notes = db.Lignes("SELECT valeur FROM infos WHERE cle='codes'", Array.Empty<string>(), l => l.Texte(0)).FirstOrDefault(); } catch { }
            // Avant la 1.2.8, la base ne disait pas quels codes elle contenait.
            var recus = notes?.Split(',').ToHashSet() ?? Anciens;
            return Codes.Values.Distinct().Where(c => !recus.Contains(c)).OrderBy(c => c, StringComparer.Ordinal).ToList();
        }
    }
    private static readonly HashSet<string> Anciens = new() { "assur", "casf", "cch", "ccp", "ceseda", "cgct", "cgfp", "cgi", "cgppp", "civ", "cja", "cjpm", "cmf", "coj", "com", "conso", "cp", "cpc", "cpce", "cpi", "cpp", "crpa", "csi", "csp", "css", "educ", "elec", "energ", "env", "lpf", "mut", "patr", "route", "rur", "sport", "transp", "trav", "urb" };

    /// <summary>Ce qu'apporterait un nouveau téléchargement, une phrase courte par nouveauté, et son détail ; vide s'il n'y a rien à compléter.</summary>
    public List<(string texte, List<string> detail)> Manques
    {
        get
        {
            var fr = System.Globalization.CultureInfo.GetCultureInfo("fr-FR").CompareInfo;
            var absents = CodesAbsents.Select(c => Noms.GetValueOrDefault(c)).OfType<string>().ToList();
            absents.Sort((a, b) => fr.Compare(a, b, System.Globalization.CompareOptions.IgnoreCase | System.Globalization.CompareOptions.IgnoreNonSpace));
            var l = new List<(string, List<string>)>();
            if (SansPlans) l.Add(("remonter d'un article à son chapitre", new List<string> { "La pyramide remonte d'un article à son chapitre, puis au titre et au livre.", "Le lien vers Légifrance ouvre la page qui contient toute une plage d'articles." }));
            if (absents.Count > 0) l.Add(("consulter " + (absents.Count == 1 ? "un code de plus" : $"{absents.Count} codes de plus"), new List<string> { string.Join("\n", absents) }));
            return l;
        }
    }

    /// <summary>Identifiant raccourci : « LEGISCTA000032040794 » devient « 32040794 » et « JORFTEXT000000376606 », « J376606 ».</summary>
    private static string? Court(string id)
    {
        var chiffres = new string(id.SkipWhile(c => !char.IsDigit(c)).ToArray());
        if (!long.TryParse(chiffres, out var n)) return null;
        return (id.StartsWith("LEGI") ? "" : "J") + n;
    }

    /// <summary>Place d'un article d'après son XML, avec le titre de chaque subdivision.</summary>
    public static (string chemin, List<(string id, int debut, int fin)> titres)? Plan(Document p, string jour)
    {
        string? Attribut(string n, int de, int a)
        {
            var cle = $" {n}=\"";
            int x = p.Chercher(cle, de, a);
            if (x < 0) return null;
            int l = System.Text.Encoding.UTF8.GetByteCount(cle);
            int y = p.Chercher("\"", x + l, a);
            return y < 0 ? null : p.Texte(x + l, y);
        }
        int debut = p.Chercher("<TEXTE ", 0, p.Longueur);
        if (debut < 0) return null;
        int finTexte = p.Chercher("</TEXTE>", debut, p.Longueur);
        if (finTexte < 0) return null;
        var code = Attribut("cid", debut, finTexte) is { } cid ? Court(cid) : null;
        if (code == null) return null;
        int fin = p.Chercher("</TM>", debut, finTexte);
        if (fin < 0) fin = debut;
        var niveaux = new List<(string id, int debut, int fin, bool actuel)>();
        int i = debut;
        while (true)
        {
            int t = p.Chercher("<TITRE_TM ", i, fin);
            if (t < 0) break;
            int bout = p.Chercher(">", t, fin);
            if (bout < 0) return null;
            bool nouveau = p.Chercher("<TM", i, t) >= 0;
            int ferme = p.Chercher("</TITRE_TM>", bout, fin);
            if (ferme < 0) ferme = bout + 1;
            i = bout;
            var id = Attribut("id", t, bout) is { } x ? Court(x) : null;
            var de = Attribut("debut", t, bout);
            var a = Attribut("fin", t, bout);
            if (id == null || de == null || a == null) return null;
            var n = (id, bout + 1, Math.Max(ferme, bout + 1), string.CompareOrdinal(de, jour) <= 0 && string.CompareOrdinal(a, jour) > 0);
            if (nouveau) niveaux.Add(n);
            else if (niveaux.Count > 0 && !niveaux[^1].actuel) niveaux[^1] = n;
        }
        return (string.Join(" ", new[] { code }.Concat(niveaux.Select(x => x.id))), niveaux.Select(x => (x.id, x.debut, x.fin)).ToList());
    }

    public void GarderPlan(ArticleLegi a, Document p, string jour, HashSet<string> connus, Sqlite db)
    {
        if (string.CompareOrdinal(a.Fin, jour) <= 0 || Plan(p, jour) is not { } plan)
        {
            db.Modifier("DELETE FROM plans WHERE id=?", a.Id);
            return;
        }
        db.Modifier("REPLACE INTO plans VALUES(?,?)", a.Id, plan.chemin);
        foreach (var t in plan.titres)
        {
            if (!connus.Add(t.id)) continue;
            var brut = Regex.Replace(p.Texte(t.debut, t.fin), "&#1[03];", " ");
            var nom = string.Join(" ", Nettoyage.Brut(brut).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            db.Modifier("REPLACE INTO sections VALUES(?,?)", t.id, nom.EndsWith(".") ? nom[..^1] : nom);
        }
    }

    private static string[] Chemin(string id, Sqlite db)
    {
        try { return (db.Lignes("SELECT chemin FROM plans WHERE id=?", new[] { id }, l => l.Texte(0)).FirstOrDefault() ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries); }
        catch { return Array.Empty<string>(); }
    }

    private static string? TitreSection(Sqlite db, string id)
    {
        try { return db.Lignes("SELECT titre FROM sections WHERE id=?", new[] { id }, l => l.Texte(0)).FirstOrDefault(); } catch { return null; }
    }

    /// <summary>Subdivisions où se trouve cette version d'un article, de la plus étroite à la plus large.</summary>
    public List<Etage> Etages(string id)
    {
        using var db = Ouvrir();
        if (db == null || !db.ALaTable("sections")) return new();
        var c = Chemin(id, db);
        var r = new List<Etage>();
        for (int i = c.Length - 1; i >= 1; i--)
            if (TitreSection(db, c[i]) is { } t) r.Add(new Etage(string.Join(" ", c.Take(i + 1)), t));
        return r;
    }

    /// <summary>Pour chaque article d'une suite, les subdivisions qui commencent avec lui.</summary>
    public List<List<SousTitre>> SousTitres(List<(string numero, string? id)> articles, string? sous)
    {
        using var db = Ouvrir();
        if (db == null || !db.ALaTable("sections")) return articles.Select(_ => new List<SousTitre>()).ToList();
        int connu = sous?.Split(' ').Length ?? 1;
        string[]? precedent = null;
        var r = new List<List<SousTitre>>();
        foreach (var a in articles)
        {
            if (a.id == null) { r.Add(new()); continue; }
            var c = Chemin(a.id, db);
            if (c.Length <= 1) { r.Add(new()); continue; }
            int debut = c.Length;
            if (precedent != null) debut = precedent.Zip(c).TakeWhile(z => z.First == z.Second).Count();
            else
            {
                var jour = Dates.Aujourdhui();
                while (debut > 1 && NumerosSection(string.Join(" ", c.Take(debut)), jour, db).FirstOrDefault() == a.numero) debut--;
            }
            precedent = c;
            var l = new List<SousTitre>();
            for (int i = Math.Max(Math.Max(debut, connu), 1); i < c.Length; i++)
                if (TitreSection(db, c[i]) is { } t) l.Add(new SousTitre(i, t));
            r.Add(l);
        }
        return r;
    }

    /// <summary>Numéros des articles en vigueur d'une subdivision, dans l'ordre.</summary>
    public List<string> Numeros(string section, string jour)
    {
        using var db = Ouvrir();
        return db == null ? new() : NumerosSection(section, jour, db);
    }

    private static List<string> NumerosSection(string section, string jour, Sqlite db)
    {
        List<string> l;
        try
        {
            l = db.Lignes("SELECT DISTINCT a.num FROM plans p JOIN articles a ON a.id=p.id WHERE (p.chemin=? OR (p.chemin>? AND p.chemin<?)) AND a.debut<=? AND a.fin>?",
                new[] { section, section + " ", section + "!", jour, jour }, x => x.Texte(0));
        }
        catch { return new(); }
        var ranges = l.Select(n => (c: CleArticle.Lire(n), n)).Where(x => x.c != null).ToList();
        ranges.Sort((a, b) =>
        {
            var x = new CleArticle("", a.c!.Jetons);
            var y = new CleArticle("", b.c!.Jetons);
            int k = x.CompareTo(y);
            return k != 0 ? k : string.CompareOrdinal(a.c.Lettres, b.c.Lettres);
        });
        return ranges.Select(x => x.n).Concat(l.Where(n => n.Length > 0 && CleArticle.Lire(n) == null).OrderBy(n => n, StringComparer.Ordinal)).ToList();
    }

    /// <summary>Page de Légifrance d'une subdivision, d'un code ou d'une loi entière.</summary>
    public static string? Page(string[] chemin, string? article)
    {
        if (chemin.Length == 0) return null;
        string texte = chemin[0], section = chemin[^1];
        const string site = "https://www.legifrance.gouv.fr/";
        string Long(string s, string sorte) => (s.StartsWith("J") ? "JORF" : "LEGI") + sorte + (long.TryParse(new string(s.SkipWhile(c => !char.IsDigit(c)).ToArray()), out var n) ? n : 0).ToString("D12");
        if (texte.StartsWith("J")) return site + "loda/id/" + Long(texte, "TEXT");
        return site + (chemin.Length == 1 ? $"codes/texte_lc/{Long(texte, "TEXT")}/" : $"codes/section_lc/{Long(texte, "TEXT")}/{Long(section, "SCTA")}/") + (article != null ? "#" + article : "");
    }

    /// <summary>Page de Légifrance qui contient tous les articles d'une plage.</summary>
    public string? LienPlage(string premier, string dernier)
    {
        if (Article(premier) is not { } a) return null;
        if (a.Code.Contains("TEXT")) return "https://www.legifrance.gouv.fr/loda/id/" + a.Code;
        if (Article(a.Code, dernier, Dates.Aujourdhui()) is not { } z) return null;
        using var db = Ouvrir();
        if (db == null || !db.ALaTable("plans")) return null;
        return Page(Chemin(a.Id, db).Zip(Chemin(z.Id, db)).TakeWhile(x => x.First == x.Second).Select(x => x.First).ToArray(), a.Id);
    }
}

public sealed partial class Bibliotheque
{
    /// <summary>Articles montrés d'abord, puis ajoutés à chaque « Voir la suite ».</summary>
    public static readonly (int plage, int suivants, int ajout) Premiers = (40, 5, 20);

    /// <summary>Au-delà, l'encart serait trop lent à s'ouvrir.</summary>
    public const int Maximum = 200;

    /// <summary>Plusieurs articles à la suite dans un même encart.</summary>
    public async Task<Contenu> Groupe(Reference demandee, int? limite = null, string? voir = null)
    {
        var r = demandee;
        List<string>? connus;
        bool ouverte = r.Jusqua == null && r.Section == null;
        int combien = limite ?? (ouverte ? Premiers.suivants : Premiers.plage);
        if (r.Section is { } s)
        {
            var l = Base.Numeros(s, Dates.Aujourdhui());
            if (l.Count == 0) throw new Erreur("aucun article en vigueur dans cette partie");
            r = r with { Numero = l[0], Jusqua = l.Count > 1 ? l[^1] : null };
            connus = l;
        }
        else connus = await Numeros(r, combien + 1);
        var n = r.Numero ?? "";
        int? place = null;
        if (voir != null && connus != null)
        {
            int k = connus.FindIndex(x => x == voir || (CleArticle.Lire(x) is { } c && c.Equals(CleArticle.Lire(voir))));
            if (k >= 0) place = k;
        }
        if (place is { } pl && pl < Maximum) combien = Math.Max(combien, pl + 5);
        var tous = connus ?? new List<string> { n }.Concat(r.Jusqua != null ? new[] { r.Jusqua } : Array.Empty<string>()).ToList();
        if (tous.Count == 0) return await Chercher(r.Seul(n));
        var identifiants = new List<string?>();
        var liste = new List<ArticleGroupe>();
        Contenu? premier = null;
        var manque = new List<string>();
        foreach (var x in tous.Take(combien))
        {
            var c = await Chercher(r.Seul(x));
            if (!c.Trouve) { manque.Add(x); continue; }
            premier ??= c;
            liste.Add(new ArticleGroupe { Numero = x, Texte = c.Corps });
            var dernierMorceau = c.Lien?.Split('/').LastOrDefault();
            identifiants.Add(dernierMorceau != null && dernierMorceau.StartsWith("LEGIARTI") ? dernierMorceau : null);
        }
        var titres = Base.SousTitres(liste.Zip(identifiants).Select(z => (z.First.Numero, z.Second)).ToList(), r.Section);
        for (int i = 0; i < titres.Count; i++) if (titres[i].Count > 0) liste[i].SousTitres = titres[i];
        if (premier == null) return await Chercher(r.Seul(n));
        if (ouverte && liste.Count == 1) return await Chercher(r.Seul(n));
        var co = premier.Copie();
        co.Titre = r.Titre;
        co.Periode = null; co.Versions = null; co.Indice = null; co.Candidats = null; co.Correspondances = null;
        co.Groupe = liste;
        int reste = tous.Count - Math.Min(combien, tous.Count);
        co.Suite = reste == 0 ? null : ouverte ? "Voir les articles suivants" : $"Voir la suite ({reste} article{(reste > 1 ? "s" : "")})";
        var mot = r.Mot.ToLowerInvariant();
        co.Details = connus == null ? new List<string> { "Seulement les deux articles cités : pour voir ceux d'entre les deux, télécharge les textes dans les réglages, onglet Textes et sources" }
            : new List<string> { ouverte ? $"{liste.Count} premiers {mot}s" : reste > 0 ? $"{liste.Count} premiers {mot}s sur {tous.Count}" : $"{liste.Count} {mot}{(liste.Count > 1 ? "s" : "")}" };
        if (place is { } p2 && voir != null && p2 >= combien) co.Details.Add($"L'article {r.Seul(voir).NumeroLisible} est plus loin : ouvre une partie plus petite pour le voir");
        if (manque.Count > 0) co.Details.Add("Introuvable : " + string.Join(", ", manque.Select(m => r.Seul(m).NumeroLisible)));
        co.Corps = string.Join("\n\n", liste.Select(a => $"{r.Mot} {r.Seul(a.Numero).NumeroLisible}\n{a.Texte}"));
        var bout = ouverte ? liste.LastOrDefault()?.Numero : tous.Last();
        var id = co.Lien?.Split('/').LastOrDefault();
        if (id != null && id.StartsWith("LEGIARTI") && bout != null)
        {
            var page = r.Section != null ? BaseLegi.Page(r.Section.Split(' '), null) : Base.LienPlage(id, bout);
            if (page != null)
            {
                co.Lien = page;
                if (co.Citation != null) co.Citation = co.Citation with { Lien = page };
            }
        }
        if (co.Citation is { } cit)
            co.Citation = cit with { Texte = co.Corps, Numero = r.NumeroLisible + (r.Jusqua != null ? " à " + r.FinLisible : ouverte ? " et suivants" : "") };
        return co;
    }
}
