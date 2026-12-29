using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Oculuris;

/// <summary>Un arrêt de la Cour de justice de l'Union, de son Tribunal ou de la Cour européenne des droits de l'homme.</summary>
public sealed class ArretEurope
{
    /// <summary>Numéro CELEX (« 62013CJ0279 ») ou identifiant HUDOC (« 001-158855 »).</summary>
    public string Id = "";
    /// <summary>« CJUE », « TUE » ou « CEDH »</summary>
    public string Juge = "";
    public string Formation = "";
    /// <summary>« C-279/13 », « C-397/01 à C-403/01 », « 40454/07 »</summary>
    public string Num = "";
    public string Date = "";
    public string Parties = "";
    public string Objet = "";
    /// <summary>Faux si l'arrêt n'a pas de texte français.</summary>
    public bool Francais = true;
    /// <summary>Tous les numéros sous lesquels on peut le chercher.</summary>
    public List<string> Cles = new();

    public string NomJuge
    {
        get
        {
            if (Juge == "CEDH") return "Cour européenne des droits de l'homme";
            // Le traité de Lisbonne a rebaptisé la Cour et son Tribunal le 1er décembre 2009.
            var union = string.CompareOrdinal(Date, "2009-12-01") >= 0;
            if (Id.Contains("FJ")) return "Tribunal de la fonction publique de l'Union européenne";
            if (Juge == "TUE") return union ? "Tribunal de l'Union européenne" : "Tribunal de première instance des Communautés européennes";
            return union ? "Cour de justice de l'Union européenne" : "Cour de justice des Communautés européennes";
        }
    }

    /// <summary>Pour une référence copiée : « Union royale belge… contre Jean-Marc Bosman e.a. » suffit quand l'affaire en réunit plusieurs.</summary>
    public string? PartiesCitees
    {
        get
        {
            if (Parties.Length == 0) return null;
            var c = Parties.IndexOf(" contre ", StringComparison.Ordinal);
            if (Parties.Length <= 140 || c < 0) return Parties;
            var v = Parties.IndexOf(", ", c + 8, StringComparison.Ordinal);
            return v < 0 ? Parties : Parties[..v] + " e.a.";
        }
    }

    public string NumeroCite => Num.Length == 0 ? "" : (Juge == "CEDH" ? "n° " : "aff. ") + Num;

    public string Lien
    {
        get
        {
            if (Juge != "CEDH") return "https://eur-lex.europa.eu/legal-content/FR/TXT/?uri=CELEX:" + Id;
            if (Francais) return "https://hudoc.echr.coe.int/fre?i=" + Id;
            // La fiche française est vide : la recherche par numéro montre les autres langues.
            var q = "{\"appno\":[\"" + (Cles.FirstOrDefault() ?? Num.Split(',', ' ')[0]) + "\"]}";
            return "https://hudoc.echr.coe.int/fre#" + Uri.EscapeDataString(q);
        }
    }

    public string NomLien => Juge == "CEDH" ? "Ouvrir sur HUDOC" : "Ouvrir sur EUR-Lex";
}

/// <summary>Les deux sites officiels, par les accès dont se servent leurs propres pages : pas de compte, pas de clé.</summary>
public static class SiteEurope
{
    private static readonly (string, string)[] entetes = { ("Accept", "application/xhtml+xml, text/html"), ("Accept-Language", "fra") };

    /// <summary>Sans suivre les renvois : l'Office des publications renvoie les anciens arrêts vers une adresse http, que l'on reprend en https.</summary>
    private static readonly System.Net.Http.HttpClient client = new(new Compteur { InnerHandler = new System.Net.Http.SocketsHttpHandler
    {
        AllowAutoRedirect = false, AutomaticDecompression = System.Net.DecompressionMethods.All, PooledConnectionLifetime = TimeSpan.FromMinutes(5), ConnectTimeout = TimeSpan.FromSeconds(30),
    } }) { Timeout = System.Threading.Timeout.InfiniteTimeSpan };

    private static byte[] Lire(string url, int essais = 3)
    {
        Exception? derniere = null;
        for (int i = 0; i < essais; i++)
        {
            Annulation.Verifier();
            try
            {
                var u = url;
                for (int saut = 0; ; saut++)
                {
                    using var q = new System.Net.Http.HttpRequestMessage(System.Net.Http.HttpMethod.Get, u);
                    q.Headers.TryAddWithoutValidation("User-Agent", Reseau.Agent);
                    foreach (var (k, v) in entetes) q.Headers.TryAddWithoutValidation(k, v);
                    using var cts = System.Threading.CancellationTokenSource.CreateLinkedTokenSource(Annulation.Jeton);
                    cts.CancelAfter(TimeSpan.FromSeconds(60));
                    using var r = client.Send(q, System.Net.Http.HttpCompletionOption.ResponseContentRead, cts.Token);
                    var code = (int)r.StatusCode;
                    if (code is >= 300 and < 400 && r.Headers.Location is { } l && saut < 6)
                    {
                        var suite = l.IsAbsoluteUri ? l : new Uri(new Uri(u), l);
                        u = suite.Scheme == "http" ? "https" + suite.AbsoluteUri[4..] : suite.AbsoluteUri;
                        continue;
                    }
                    // « 300 » : l'Office des publications propose plusieurs documents, sans renvoi. Texte les lit tous et garde l'arrêt.
                    if (code == 300)
                    {
                        var liens = System.Text.RegularExpressions.Regex.Matches(r.Content.ReadAsStringAsync(cts.Token).Result, "href=\"https?://(publications\\.europa\\.eu/resource/cellar/[^\"]+/DOC_\\d+)\"")
                            .Select(m => "https://" + m.Groups[1].Value).Distinct().Take(6).ToList();
                        if (liens.Count > 0) throw new Exemplaires(liens);
                    }
                    if (!r.IsSuccessStatusCode) throw new Erreur(Reseau.Statut(code));
                    using var flux = r.Content.ReadAsStream(cts.Token);
                    var m = new MemoryStream();
                    flux.CopyTo(m);
                    return m.ToArray();
                }
            }
            catch (OperationCanceledException) when (Annulation.Jeton.IsCancellationRequested) { throw; }
            catch (Exemplaires) { throw; }
            catch (Exception e)
            {
                derniere = e;
                if (e is Erreur er && er.Message.Contains("erreur 4")) break;
                if (i + 1 < essais) System.Threading.Thread.Sleep(1500);
            }
        }
        throw derniere is Erreur ? derniere : new Erreur("le site officiel ne répond pas");
    }

    // Listes

    /// <summary>« C-279/13 », « c-0279/13 » et « 286/82 » deviennent « C279/13 » et « C286/82 » ; une requête garde son numéro.</summary>
    public static string Cle(string numero, string juge)
    {
        var s = new string(numero.ToUpperInvariant().Where(c => !" -‑–".Contains(c)).ToArray());
        if (juge == "CEDH") return s.TrimStart('0');
        var lettre = s.Length > 0 && "CTF".Contains(s[0]) ? s[0].ToString() : "C";
        return lettre + new string(s.SkipWhile(c => char.IsLetter(c) || c == '0').ToArray());
    }

    public static ArretEurope? ArretUE(string celex, string date, string titre)
    {
        var c = Regex.Match(celex, @"^6(\d{4})([CTF])J(\d{4})(?:\(\d+\))?$");
        if (!c.Success) return null;
        var t = titre.Replace('\u00a0', ' ').Split('#').Select(s =>
        {
            var p = s.Trim();
            return p.EndsWith('.') && !Regex.IsMatch(p, @"(?<=[ .]\p{L})\.\p{L}\.$") ? p[..^1] : p;
        }).Where(s => s.Length > 0).ToList();
        string annee = c.Groups[1].Value, l = c.Groups[2].Value, an = annee[^2..];
        var principal = $"{int.Parse(c.Groups[3].Value)}/{an}";
        var cles = new List<string> { l + principal };
        var num = l == "C" && string.CompareOrdinal(annee, "1989") < 0 ? principal : $"{l}-{principal}";
        var reste = t.Skip(1).ToList();
        var i = reste.FindLastIndex(x => Regex.IsMatch(x, "^Affaires? "));
        if (i >= 0)
        {
            var a = reste[i];
            reste.RemoveAt(i);
            (string lettre, int n, string an, int fin)? precedent = null;
            foreach (Match m in Regex.Matches(a, @"([CTF])?[ ‑–-]*(\d{1,4}) ?[/-] ?(\d\d)(?!\d)"))
            {
                var lettre = m.Groups[1].Success ? m.Groups[1].Value : l;
                int k = int.Parse(m.Groups[2].Value);
                var a2 = m.Groups[3].Value;
                // « C-397/01 à C-403/01 » compte aussi C-398/01.
                if (precedent is { } p && p.lettre == lettre && p.an == a2 && k > p.n && k - p.n < 80 && a.Substring(p.fin, Math.Max(0, m.Index - p.fin)).Contains('à'))
                    for (int x = p.n; x <= k; x++) cles.Add($"{lettre}{x}/{a2}");
                cles.Add($"{lettre}{k}/{a2}");
                precedent = (lettre, k, a2, m.Index + m.Length);
            }
            if (cles.Skip(1).Contains(cles[0]))
                num = Regex.Replace(Regex.Replace(a, "^Affaires? (?:jointes )?", "").Replace('‑', '-'), @"(?<=\d)-(?=\d\d(?!\d))", "/");
        }
        cles = cles.Distinct().ToList();
        if (num.Length > 60) num = new string(num.TakeWhile(x => x != ',' && x != ' ').ToArray()) + " et autres";
        var f = Regex.Match(t.FirstOrDefault() ?? "", @"\(([^)]*(?:chambre|plénière)[^)]*)\)");
        return new ArretEurope
        {
            Id = celex, Juge = l == "C" ? "CJUE" : "TUE", Formation = f.Success ? f.Groups[1].Value : "", Num = num, Date = date,
            Parties = reste.FirstOrDefault() ?? "", Objet = string.Join(". ", reste.Skip(1)), Francais = true, Cles = cles,
        };
    }

    /// <summary>« AFFAIRE COUDERC ET AUTRES c. FRANCE » se lit mieux « Couderc et autres c. France » ; un sigle garde ses majuscules.</summary>
    public static string NomLisible(string s)
    {
        var petits = new HashSet<string> { "ET", "AUTRES", "DE", "DU", "DES", "LA", "LE", "LES", "AUX", "AU", "EN", "ET/OU", "C.", "CONTRE" };
        var fr = CultureInfo.GetCultureInfo("fr-FR");
        var mots = Regex.Replace(s, @"^(?:AFFAIRE|ARRÊT)\s+(?:DE\s+)?", "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return string.Join(" ", mots.Select((m, i) =>
        {
            if (m != m.ToUpperInvariant() || !m.Any(char.IsLetter)) return m;
            if (i > 0 && petits.Contains(m)) return m.ToLowerInvariant();
            var sigle = m.Count(x => x == '.') > 1 || !Oculuris.Texte.Plie(m).ToUpperInvariant().Any(x => "AEIOUY".Contains(x));
            return sigle || m.StartsWith('(') ? m : fr.TextInfo.ToTitleCase(m.ToLower(fr));
        }));
    }

    private static List<ArretEurope> Sparql(string filtre)
    {
        var q = "PREFIX xsd: <http://www.w3.org/2001/XMLSchema#> PREFIX cdm: <http://publications.europa.eu/ontology/cdm#> SELECT DISTINCT ?c ?d ?t WHERE { " + filtre
            + " ?w cdm:work_has_resource-type <http://publications.europa.eu/resource/authority/resource-type/JUDG> ; cdm:work_date_document ?d ; cdm:resource_legal_id_celex ?c . ?e cdm:expression_belongs_to_work ?w ; cdm:expression_uses_language <http://publications.europa.eu/resource/authority/language/FRA> ; cdm:expression_title ?t }";
        var l = OfficeUE.Csv(Oculuris.Sparql.Demander("https://publications.europa.eu/webapi/rdf/sparql", q));
        if (l.FirstOrDefault()?.FirstOrDefault() != "c") throw new Erreur("l'Office des publications de l'Union ne répond pas comme prévu");
        var vus = new HashSet<string>();
        return l.Skip(1).Where(x => x.Count == 3 && vus.Add(x[0])).Select(x => ArretUE(x[0], x[1].Length >= 10 ? x[1][..10] : x[1], x[2])).OfType<ArretEurope>().ToList();
    }

    private static string? Champ(JsonElement o, string nom) => o.TryGetProperty(nom, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static List<ArretEurope> Hudoc(string filtre)
    {
        var r = new List<ArretEurope>();
        int debut = 0, total = 1;
        while (debut < total)
        {
            // Au-delà de 10 000 réponses, le site s'arrête : chaque appel ne porte que sur une année au plus.
            var p = new[]
            {
                ("query", "contentsitename:ECHR AND (NOT (doctype=PR OR doctype=HFCOMOLD OR doctype=HECOMOLD)) AND documentcollectionid2:\"JUDGMENTS\" AND languageisocode:\"FRE\" AND " + filtre),
                ("select", "itemid,docname,appno,kpdate,isplaceholder,originatingbody"), ("sort", "itemid Ascending"), ("start", debut.ToString()), ("length", "500"),
            };
            var url = "https://hudoc.echr.coe.int/app/query/results?" + string.Join("&", p.Select(x => x.Item1 + "=" + Uri.EscapeDataString(x.Item2)));
            JsonElement page;
            try { page = JsonDocument.Parse(Lire(url)).RootElement; }
            catch (Exception e) when (e is JsonException) { throw new Erreur("le site HUDOC ne répond pas comme prévu"); }
            if (!page.TryGetProperty("resultcount", out var n) || !page.TryGetProperty("results", out var res)) throw new Erreur("le site HUDOC ne répond pas comme prévu");
            total = n.GetInt32();
            debut += 500;
            foreach (var x0 in res.EnumerateArray())
            {
                if (!x0.TryGetProperty("columns", out var x)) continue;
                var id = Champ(x, "itemid");
                var date = Champ(x, "kpdate");
                if (id == null || !Regex.IsMatch(id, "^[0-9-]+$") || date == null) continue;
                var nums = (Champ(x, "appno") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries).ToList();
                r.Add(new ArretEurope
                {
                    Id = id, Juge = "CEDH", Formation = Champ(x, "originatingbody") == "8" ? "Grande chambre" : "",
                    Num = nums.Count > 3 ? $"{nums[0]} et {nums.Count - 1} autres" : string.Join(", ", nums),
                    Date = date.Length >= 10 ? date[..10] : date, Parties = NomLisible(Champ(x, "docname") ?? ""), Objet = "",
                    Francais = Champ(x, "isplaceholder") != "True", Cles = nums.Select(k => Cle(k, "CEDH")).ToList(),
                });
            }
        }
        return r;
    }

    /// <summary>Les arrêts rendus entre deux jours compris.</summary>
    public static List<ArretEurope> Liste(string juge, string de, string a) =>
        juge == "CEDH" ? Hudoc($"(kpdate>=\"{de}T00:00:00.0Z\" AND kpdate<=\"{a}T23:59:59.0Z\")")
            : Sparql($"FILTER(?d >= \"{de}\"^^xsd:date && ?d <= \"{a}\"^^xsd:date)");

    /// <summary>Un numéro vient du texte lu à l'écran : il est vérifié avant d'entrer dans la requête.</summary>
    public static List<ArretEurope> ParNumero(string juge, string numero)
    {
        var k = Cle(numero, juge);
        if (juge == "CEDH") return !Regex.IsMatch(k, @"^\d{1,5}/\d\d$") ? new() : Hudoc($"(appno:\"{k}\")").Where(a => a.Cles.Contains(k)).ToList();
        var m = Regex.Match(k, @"^([CTF])(\d{1,4})/(\d\d)$");
        if (!m.Success) return new();
        var an = m.Groups[3].Value;
        var celex = $"6{(string.CompareOrdinal(an, "50") > 0 ? "19" : "20")}{an}{m.Groups[1].Value}J" + m.Groups[2].Value.PadLeft(4, '0');
        return Sparql($"VALUES ?c {{ \"{celex}\"^^xsd:string }}");
    }

    // Textes

    public static string Adresse(ArretEurope a) => a.Juge == "CEDH" ? "https://hudoc.echr.coe.int/app/conversion/docx/html/body?library=ECHR&id=" + a.Id
        : "https://publications.europa.eu/resource/celex/" + a.Id.Replace("(", "%28").Replace(")", "%29");

    public static string Texte(ArretEurope a) => LireTexte(a, 3) ?? throw new Erreur("le site officiel n'a pas donné le texte de cet arrêt");

    /// <summary>Plusieurs documents pour un même arrêt (réponse « 300 »).</summary>
    private sealed class Exemplaires(List<string> liens) : Exception("plusieurs documents") { public List<string> Liens { get; } = liens; }

    /// <summary>
    /// Comme sur Mac : devant plusieurs documents, les lire tous (un seul qui manque, et c'est un échec),
    /// garder ceux qui ont un dispositif (tous si aucun n'en a), puis le plus long. Le premier est parfois
    /// le rapport d'audience ou la décision d'ouvrir un réexamen.
    /// </summary>
    private static string? LireTexte(ArretEurope a, int essais)
    {
        try { return MiseEnForme(Lire(Adresse(a), essais), a.Juge); }
        catch (Exemplaires e)
        {
            var lus = e.Liens.Select(u => MiseEnForme(Lire(u, essais), a.Juge)).ToList();
            var textes = lus.OfType<string>().ToList();
            if (textes.Count == 0) return null;
            var decides = textes.Where(t => Dispositif(t) != null).ToList();
            return (decides.Count > 0 ? decides : textes).MaxBy(t => t.Length);
        }
    }

    /// <summary>Plusieurs textes à la fois, quatre en parallèle ; ceux qui manquent sont absents du résultat.</summary>
    public static Dictionary<string, string> Textes(List<ArretEurope> l) => Textes(l, out _, out _);

    /// <summary>
    /// <paramref name="reponses"/> : les documents dont le site a vraiment répondu, texte ou absence (« 404 »).
    /// Un lot d'arrêts absents du site n'est pas une panne.
    /// </summary>
    public static Dictionary<string, string> Textes(List<ArretEurope> l, out int reponses, out int http)
    {
        var lus = new string?[l.Count];
        var jeton = Annulation.Jeton;
        int n = 0, h = 0;
        Parallel.For(0, l.Count, new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = jeton }, i =>
        {
            Annulation.Jeton = jeton;
            try { lus[i] = LireTexte(l[i], 2); System.Threading.Interlocked.Increment(ref n); System.Threading.Interlocked.Increment(ref h); }
            catch (OperationCanceledException) { throw; }
            catch (Erreur e) when (e.Message.Contains("erreur 404") || e.Message.Contains("erreur 410")) { System.Threading.Interlocked.Increment(ref n); System.Threading.Interlocked.Increment(ref h); }
            // Une autre réponse du serveur (HUDOC répond 500 pour un texte qu'il n'a pas) : le site est joignable.
            catch (Erreur e) when (e.Message.Contains("répondu par l'erreur")) { System.Threading.Interlocked.Increment(ref h); }
            catch { }
        });
        reponses = n;
        http = h;
        return l.Select((a, i) => (a.Id, t: lus[i])).Where(x => x.t != null).GroupBy(x => x.Id).ToDictionary(g => g.Key, g => g.First().t!);
    }

    /// <summary>Des paragraphes séparés par une ligne vide, chacun avec son numéro.</summary>
    public static string? MiseEnForme(byte[] html, string juge)
    {
        if (html.Length <= 200) return null;
        // Les codes hexadécimaux (« &#xa0; ») deviennent décimaux, que le découpage sait lire.
        var s = Regex.Replace(Encoding.UTF8.GetString(html), "&#[xX]([0-9a-fA-F]{1,6});", m => "&#" + Convert.ToInt32(m.Groups[1].Value, 16) + ";");
        var l = BaseTraites.Lignes(Encoding.UTF8.GetBytes(s)).Where(x => x != "|" && !x.StartsWith("<?xml")).ToList();
        if (juge == "CEDH")
        {
            // La page de garde répète le titre de l'encart.
            var i = l.Take(60).ToList().FindIndex(x => Regex.IsMatch(x, "^En l.affaire "));
            if (i > 0) l.RemoveRange(0, i);
        }
        else
        {
            // Anciens arrêts : un sommaire de liens précède le texte.
            var i0 = l.Take(40).ToList().IndexOf("Mots clés");
            if (i0 > 0) l.RemoveRange(0, i0);
            var r = new List<string>();
            var attente = "";
            for (int i = 0; i < l.Count; i++)
            {
                // Appels de note : « ( », « *1 », « ) » sur trois lignes.
                if (l[i].EndsWith('(') && i + 2 < l.Count && Regex.IsMatch(l[i + 1], @"^\*?\d{1,3}$") && l[i + 2].StartsWith(')'))
                {
                    var avant = l[i][..^1].Trim();
                    var apres = l[i + 2][1..].Trim();
                    l[i + 2] = string.Join(" ", new[] { avant, apres }.Where(x => x.Length > 0));
                    i += 1;
                    continue;
                }
                if (Regex.IsMatch(l[i], @"^\d{1,4}$")) attente += l[i] + ". ";
                else
                {
                    r.Add(attente + l[i]);
                    attente = "";
                }
            }
            l = r.Where(x => x.Length > 0).ToList();
        }
        var t = string.Join("\n\n", BaseTraites.RecollerListes(l));
        return t.Length < 200 ? null : t;
    }

    /// <summary>Ce que la cour décide, qui tient lieu de résumé.</summary>
    public static string? Dispositif(string texte)
    {
        var l = texte.Split("\n\n");
        var i = Array.FindLastIndex(l, x => Regex.IsMatch(x, @"^(?:\d+\. )?par ces motifs", RegexOptions.IgnoreCase));
        if (i < 0) return null;
        var fin = Array.FindIndex(l, i + 1, x => Regex.IsMatch(x, @"^(?:Fait en |Fait et |Signatures?$|\(? ?\*|Langue de procédure|Ainsi (?:fait|prononcé|jugé)|En application |Au présent arrêt)"));
        if (fin < 0) fin = l.Length;
        var d = string.Join("\n\n", l[i..fin].Where(x => x != "Dispositif"));
        return d.Length > 6000 || d.Length < 40 ? null : d;
    }
}

/// <summary>Copie locale de la liste des arrêts d'une cour, des textes consultés et, sur demande, de tous les textes.</summary>
public sealed class BaseEurope : SourceOfficielle
{
    public static readonly BaseEurope Cjue = new("CJUE", Path.Combine(Dossiers.Racine, "Cour de justice de l'Union"), "https://publications.europa.eu/");
    public static readonly BaseEurope Edh = new("CEDH", Path.Combine(Dossiers.Racine, "Cour européenne des droits de l'homme"), "https://hudoc.echr.coe.int/");
    public static BaseEurope? Pour(string? juridiction) => juridiction switch { "CJUE" or "TUE" => Cjue, "CEDH" => Edh, _ => null };

    public readonly string Juge;
    private readonly string dossier, source;
    private readonly object verrou = new();
    private BaseEurope(string juge, string dossier, string source) { Juge = juge; this.dossier = dossier; this.source = source; }
    public override string Dossier => dossier;
    public override string Source => source;
    public override string NomFichier => "arrets.sqlite";
    public PartieLocale PartieListe => Juge == "CEDH" ? PartieLocale.Edh : PartieLocale.Cjue;
    public PartieLocale PartieTextes => Juge == "CEDH" ? PartieLocale.EdhTextes : PartieLocale.CjueTextes;
    public override HashSet<PartieLocale> Parties
    {
        get
        {
            if (!Installee) return new();
            try { using var db = new Sqlite(Fichier, false); return db.Parties ?? new(); } catch { return new(); }
        }
    }

    // Consultation

    private const string Colonnes = "SELECT a.id,a.juge,a.formation,a.num,a.date,a.parties,a.objet,a.francais FROM arrets a ";
    private static ArretEurope LireLigne(Sqlite.Ligne l) => new()
    {
        Id = l.Texte(0), Juge = l.Texte(1), Formation = l.Texte(2), Num = l.Texte(3), Date = l.Texte(4), Parties = l.Texte(5), Objet = l.Texte(6), Francais = l.Entier(7) == 1,
    };

    public List<ArretEurope> Arrets(string numero)
    {
        if (!Installee) return new();
        var k = SiteEurope.Cle(numero, Juge);
        try
        {
            using var db = new Sqlite(Fichier, false);
            var l = db.Lignes(Colonnes + "JOIN numeros n ON n.id=a.id WHERE n.num=? ORDER BY a.date DESC LIMIT 20", new[] { k }, LireLigne);
            foreach (var a in l) a.Cles = new() { k };
            return l;
        }
        catch { return new(); }
    }

    public List<ArretEurope> ArretsDuJour(string date)
    {
        if (!Installee) return new();
        try { using var db = new Sqlite(Fichier, false); return db.Lignes(Colonnes + "WHERE a.date=? ORDER BY a.id LIMIT 200", new[] { date }, LireLigne); }
        catch { return new(); }
    }

    public string? Texte(string id)
    {
        if (!Installee) return null;
        try
        {
            using var db = new Sqlite(Fichier, false);
            return db.Lignes("SELECT compresse,texte FROM textes WHERE id=?", new[] { id }, l => Encoding.UTF8.GetString(Compression.Decompresser(l.Donnees(1), l.Entier(0) == 1))).FirstOrDefault();
        }
        catch { return null; }
    }

    /// <summary><paramref name="consulte"/> : ouvert par l'utilisateur, donc gardé même s'il renonce ensuite à la copie de tous les textes.</summary>
    public void Garder(Dictionary<string, string> textes, bool consulte, Sqlite? existante = null)
    {
        lock (verrou)
        {
            var db = existante ?? new Sqlite(Fichier, false, true);
            try
            {
                db.Executer("BEGIN IMMEDIATE");
                try
                {
                    foreach (var (id, t) in textes)
                    {
                        var (d, c) = Compression.Compresser(t);
                        db.Modifier("REPLACE INTO textes VALUES(?,?,?,?)", id, consulte ? 1 : 0, c ? 1 : 0, d);
                    }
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

    // Installation et mises à jour

    private static string? Note(string cle, Sqlite db) => db.Lignes("SELECT valeur FROM infos WHERE cle=?", new[] { cle }, l => l.Texte(0)).FirstOrDefault();

    public override void Actualiser(bool complete, HashSet<PartieLocale> voulues, Action<EtapeBase> progres)
    {
        // Une mise à jour ordinaire garde ce qui est installé, quelles que soient les cases cochées depuis.
        var presentes = Parties;
        var cibles = (complete ? voulues : presentes).Append(PartieListe).ToHashSet();
        Directory.CreateDirectory(Dossier);
        using var db = new Sqlite(Fichier, true);
        db.Executer("CREATE TABLE IF NOT EXISTS arrets(id TEXT PRIMARY KEY, juge TEXT, formation TEXT, num TEXT, date TEXT, parties TEXT, objet TEXT, francais INTEGER);"
            + "CREATE TABLE IF NOT EXISTS numeros(num TEXT, id TEXT, PRIMARY KEY(num,id)) WITHOUT ROWID;"
            + "CREATE TABLE IF NOT EXISTS textes(id TEXT PRIMARY KEY, consulte INTEGER, compresse INTEGER, texte BLOB);"
            + "CREATE TABLE IF NOT EXISTS echecs(id TEXT PRIMARY KEY, jour TEXT);"
            + "CREATE TABLE IF NOT EXISTS infos(cle TEXT PRIMARY KEY, valeur TEXT); CREATE INDEX IF NOT EXISTS parDate ON arrets(date);");
        ListerArrets(db, progres);
        var restes = db.Lignes("SELECT count(*) FROM textes WHERE consulte=0", Array.Empty<string>(), l => l.Entier(0)).FirstOrDefault();
        if (complete && !cibles.Contains(PartieTextes) && (presentes.Contains(PartieTextes) || restes > 0))
        {
            db.Executer("DELETE FROM textes WHERE consulte=0");
            db.Noter(cibles);
            db.Executer("VACUUM");
        }
        else if (cibles.Contains(PartieTextes))
        {
            ChargerTextes(db, progres);
            db.Noter(cibles);
        }
    }

    private void ListerArrets(Sqlite db, Action<EtapeBase> progres)
    {
        var jour = Dates.Aujourdhui();
        var dernier = Note("liste", db);
        if (dernier == jour) return;
        var tranches = new List<(string, string)>();
        if (dernier != null && Dates.LireHorodatage(dernier.Replace("-", "") + "-120000") is { } d)
            // Un texte français arrive parfois des mois après l'arrêt : on relit les quatre derniers.
            tranches.Add((Dates.JourISO(d.AddDays(-120)), jour));
        else
        {
            var an = int.TryParse(jour[..4], out var x) ? x : 2026;
            if (Juge == "CEDH") tranches.Add(("1959-01-01", "1995-12-31"));
            else { tranches.Add(("1954-01-01", "1975-12-31")); tranches.Add(("1976-01-01", "1985-12-31")); }
            for (int y = Juge == "CEDH" ? 1996 : 1986; y <= an; y++) tranches.Add(($"{y}-01-01", $"{y}-12-31"));
        }
        int n = 0;
        for (int i = 0; i < tranches.Count; i++)
        {
            Annulation.Verifier();
            progres(new EtapeBase.MisesAJour(i, tranches.Count));
            var l = SiteEurope.Liste(Juge, tranches[i].Item1, tranches[i].Item2);
            n += l.Count;
            db.Executer("BEGIN IMMEDIATE");
            try
            {
                foreach (var a in l)
                {
                    db.Modifier("REPLACE INTO arrets VALUES(?,?,?,?,?,?,?,?)", a.Id, a.Juge, a.Formation, a.Num, a.Date, a.Parties, a.Objet, a.Francais ? 1 : 0);
                    foreach (var k in a.Cles) db.Modifier("INSERT OR IGNORE INTO numeros VALUES(?,?)", k, a.Id);
                }
                db.Executer("COMMIT");
            }
            catch
            {
                try { db.Executer("ROLLBACK"); } catch { }
                throw;
            }
        }
        // Une première liste trop courte cache une panne du site : mieux vaut recommencer que la croire complète.
        if (dernier == null && n <= 20_000) throw new Erreur("la liste des arrêts reçue est incomplète, réessaie");
        db.Modifier("REPLACE INTO infos VALUES('archive',?)", Dates.EnFrance(DateTime.UtcNow).ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture));
        db.Modifier("REPLACE INTO infos VALUES('liste',?)", jour);
        if (db.Parties == null) db.Noter(new[] { PartieListe });
    }

    /// <summary>Du plus récent au plus ancien. Interrompu, il reprend là où il en était.</summary>
    private void ChargerTextes(Sqlite db, Action<EtapeBase> progres)
    {
        var l = db.Lignes(Colonnes + "WHERE a.francais=1 AND a.id NOT IN (SELECT id FROM textes) AND a.id NOT IN (SELECT id FROM echecs WHERE jour>?) ORDER BY a.date DESC",
            new[] { Dates.JourISO(DateTime.UtcNow.AddDays(-30)) }, LireLigne);
        if (l.Count == 0) return;
        double total = Math.Max(1, db.Lignes("SELECT count(*) FROM arrets WHERE francais=1", Array.Empty<string>(), x => x.Entier(0)).FirstOrDefault());
        for (int i = 0; i < l.Count; i += 40)
        {
            Annulation.Verifier();
            progres(new EtapeBase.Lecture((int)total - l.Count + i, (total - (l.Count - i)) / total));
            var lot = l.GetRange(i, Math.Min(40, l.Count - i));
            var recus = SiteEurope.Textes(lot, out int reponses, out int http);
            // Les absents sont redemandés un à un, sauf si le site n'a rien répondu : il est alors en panne.
            if (reponses > 0)
                foreach (var a in lot.Where(a => !recus.ContainsKey(a.Id)))
                {
                    Annulation.Verifier();
                    try { recus[a.Id] = SiteEurope.Texte(a); } catch (OperationCanceledException) { throw; } catch { }
                }
            Garder(recus, false, db);
            // Un site en panne, ou qui demande d'attendre : inutile d'insister.
            // Comme sur Mac : sans texte ni absence franche, panne si le lot est grand, ou si aucune réponse n'est arrivée.
            if (reponses == 0 && (lot.Count > 5 || http == 0)) throw new Erreur("le site officiel ne répond plus ; le téléchargement reprendra où il s'est arrêté");
            // Un document illisible n'est redemandé qu'un mois plus tard.
            foreach (var a in lot.Where(a => !recus.ContainsKey(a.Id))) db.Modifier("REPLACE INTO echecs VALUES(?,?)", a.Id, Dates.Aujourdhui());
        }
    }
}
