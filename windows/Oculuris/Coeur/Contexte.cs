using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Oculuris;

/// <summary>Un arrêt possible pour une mention sans numéro de pourvoi.</summary>
/// <summary>`Titre` s'affiche à la place de « n° … ».</summary>
public sealed record Candidat(string Numero, string Publication, List<string> Themes, string Resume, string? Titre = null);

/// <summary>Classe les arrêts d'un même jour selon ce que disent les notes autour de la mention.</summary>
public static class Contexte
{
    public sealed record Resultat(List<int> Ordre, bool Net, List<string> Mots);

    private static readonly HashSet<string> vides = ("dans pour avec sans sous vers chez cette celui celle ceux celles leur leurs dont elle elles nous vous mais donc aussi ainsi alors comme quand lorsque selon entre "
        + "apres avant depuis pendant contre tout tous toute toutes autre autres meme memes plus moins tres bien etre avoir sont etait peut peuvent doit doivent fait faire "
        + "cela ceci lequel laquelle lesquels desquels duquel voir exemple notamment arret arrets cour cassation chambre civile commerciale sociale criminelle mixte pleniere "
        + "assemblee article articles alinea code civil pourvoi juge juges jurisprudence decision cours principe question solution faits espece droit loi partie chapitre "
        + "section titre paragraphe introduction janvier fevrier mars avril juin juillet aout septembre octobre novembre decembre").Split(' ').Select(Racine).ToHashSet();

    /// <summary>« échéances » et « Échéance » donnent la même racine.</summary>
    public static string Racine(string mot)
    {
        var m = Texte.Plie(mot);
        while (m.Length > 4 && "sxe".Contains(m[^1])) m = m[..^1];
        return m.Length > 7 ? m[..7] : m;
    }

    /// <summary>Racine → mot tel qu'écrit. Les numéros d'articles (1305, 225-38) comptent aussi.</summary>
    public static Dictionary<string, string> Mots(string texte)
    {
        var r = new Dictionary<string, string>();
        foreach (var brut in Regex.Split(texte, @"[^\p{L}\p{N}-]+"))
        {
            var s = brut.Trim('-');
            if (s.Length == 0) continue;
            if (s.All(c => char.IsDigit(c) || c == '-'))
            {
                bool annee = int.TryParse(s, out var n) && n >= 1950 && n <= 2049;
                if (s.Length >= 3 && !annee) r[s] = s;
            }
            else
            {
                foreach (var partie in s.Split('-', StringSplitOptions.RemoveEmptyEntries))
                {
                    if (partie.Length < 4 || !partie.All(char.IsLetter)) continue;
                    var k = Racine(partie);
                    if (!vides.Contains(k) && !r.ContainsKey(k)) r[k] = partie.ToLowerInvariant();
                }
            }
        }
        return r;
    }

    /// <summary><paramref name="proche"/> : le paragraphe de la mention. <paramref name="large"/> : ce qui l'entoure, titres compris.</summary>
    public static Resultat Classer(string proche, string large, List<(string themes, string resume, string texte)> arrets)
    {
        var pres = Mots(proche);
        var loin = Mots(large);
        var index = arrets.Select(a => (Mots(a.themes).Keys.ToHashSet(), Mots(a.resume).Keys.ToHashSet(), Mots(a.texte).Keys.ToHashSet())).ToList();
        double n = arrets.Count;
        var scores = new double[arrets.Count];
        var trouves = arrets.Select(_ => new List<(string mot, double poids)>()).ToList();
        var tous = new Dictionary<string, string>(loin);
        foreach (var kv in pres) tous[kv.Key] = kv.Value;
        foreach (var (k, mot) in tous)
        {
            bool chiffre = k.Length > 0 && char.IsDigit(k[0]);
            var poids = index.Select(i => i.Item1.Contains(k) ? 3 : i.Item2.Contains(k) ? 2 : i.Item3.Contains(k) ? (chiffre ? 2 : 0.3) : 0).ToArray();
            double porteurs = poids.Count(p => p >= 2);
            double rarete = Math.Log(1 + (n - porteurs + 0.5) / (porteurs + 0.5));
            for (int i = 0; i < arrets.Count; i++)
            {
                if (poids[i] <= 0) continue;
                var s = poids[i] * rarete * (pres.ContainsKey(k) ? 2 : 1);
                scores[i] += s;
                if (poids[i] >= 2) trouves[i].Add((mot, s));
            }
        }
        var ordre = Enumerable.Range(0, arrets.Count).OrderByDescending(i => scores[i]).ThenBy(i => i).ToList();
        if (ordre.Count == 0) return new Resultat(new(), false, new());
        int premier = ordre[0];
        double second = ordre.Count > 1 ? scores[ordre[1]] : 0;
        bool net = trouves[premier].Count >= 2 && scores[premier] >= second * 1.6;
        return new Resultat(ordre, net, trouves[premier].OrderByDescending(t => t.poids).ThenBy(t => t.mot, StringComparer.Ordinal).Take(4).Select(t => t.mot).ToList());
    }
}

/// <summary>Les sources ne nomment pas toutes les formations de la même façon.</summary>
public static class Formation
{
    private static readonly (string nom, string[] signes)[] noms =
    {
        ("1re chambre civile", new[] { "premiere chambre civile", "1re chambre civile", "civ1" }),
        ("2e chambre civile", new[] { "deuxieme chambre civile", "seconde chambre civile", "2e chambre civile", "civ2" }),
        ("3e chambre civile", new[] { "troisieme chambre civile", "3e chambre civile", "civ3" }),
        ("Chambre commerciale", new[] { "commerciale", "comm" }), ("Chambre sociale", new[] { "sociale", "soc" }),
        ("Chambre criminelle", new[] { "criminelle", "cr" }), ("Assemblée plénière", new[] { "pleniere", "pl" }), ("Chambre mixte", new[] { "mixte", "mi" }),
        ("Chambres réunies", new[] { "reunies" }),
    };

    /// <summary>Le nom courant, ou null si la formation n'est pas précise (« Chambre civile ») ou pas reconnue.</summary>
    public static string? Normaliser(string? s)
    {
        if (s == null) return null;
        var f = Texte.Plie(s).Trim(' ');
        foreach (var (nom, signes) in noms) if (signes.Any(x => f == x || (x.Length > 4 && f.Contains(x)))) return nom;
        return null;
    }

    public static string? Contredite(string? lue, string? vraie)
    {
        var a = Normaliser(lue);
        var b = Normaliser(vraie);
        return a != null && b != null && a != b ? b : null;
    }

    /// <summary>« 3e chambre civile » donne « la 3e chambre civile ».</summary>
    public static string AvecArticle(string f) => f == "Assemblée plénière" ? "l'assemblée plénière" : f == "Chambres réunies" ? "les chambres réunies" : "la " + Texte.Minuscule(f);
}

/// <summary>Retient les arrêts que l'utilisateur a désignés : la même mention les rouvre directement.</summary>
public static class ChoixArrets
{
    private const string Cle = "choixArrets";
    public static string? Lire(Reference r) => Preferences.Objet<Dictionary<string, string>>(Cle)?.GetValueOrDefault(r.Cle);
    public static void Garder(string? numero, Reference r)
    {
        var d = Preferences.Objet<Dictionary<string, string>>(Cle) ?? new();
        if (numero == null) d.Remove(r.Cle); else d[r.Cle] = numero;
        Preferences.Ecrire(Cle, d);
    }
}

/// <summary>Une référence déjà consultée, avec le jour où son texte a été récupéré.</summary>
public sealed record Fiche(string Cle, DateTime RecupereeLe, bool Officielle, Contenu Contenu);

/// <summary>Garde les fiches sur le disque, un fichier lisible par référence.</summary>
public sealed class Reserve
{
    public static readonly (string nom, int jours)[] Delais = { ("Jusqu'à la fermeture", 0), ("1 semaine", 7), ("2 semaines", 14), ("1 mois", 30), ("3 mois", 90), ("1 an", 365) };
    public static int Jours
    {
        get => (int)(Preferences.Nombre("joursReserve") ?? 14);
        set => Preferences.Ecrire("joursReserve", value);
    }
    public static readonly Reserve Habituelle = new(Path.Combine(Dossiers.Racine, "Références"));

    public readonly string Dossier;
    public Reserve(string dossier) { Dossier = dossier; }

    private static readonly JsonSerializerOptions options = new(Json.Options) { WriteIndented = true };

    private IEnumerable<string> FichiersApp => Directory.Exists(Dossier) ? Directory.GetFiles(Dossier).Where(f => f.EndsWith(").oculuris.json")) : Array.Empty<string>();

    private string Chemin(Reference r)
    {
        uint h = 2166136261;
        foreach (var o in Encoding.UTF8.GetBytes(r.Cle)) h = unchecked((h ^ o) * 16777619);
        var nom = new string(r.Titre.Select(c => "/:\\\n<>\"|?*".Contains(c) ? '-' : c).Take(90).ToArray()).TrimEnd(' ', '.');
        return Path.Combine(Dossier, $"{nom} ({h:x}).oculuris.json");
    }

    private static Fiche? LireFichier(string u)
    {
        try { return JsonSerializer.Deserialize<Fiche>(File.ReadAllText(u), options); } catch { return null; }
    }

    public Fiche? Lire(Reference r, int jours, DateTime? maintenant = null)
    {
        var f = LireFichier(Chemin(r));
        return f != null && f.Cle == r.Cle && Valable(f, jours, maintenant ?? DateTime.UtcNow) ? f : null;
    }

    public void Garder(Fiche f, Reference r)
    {
        Directory.CreateDirectory(Dossier);
        var chemin = Chemin(r);
        var tmp = chemin + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(f, options));
        File.Move(tmp, chemin, true);
    }

    public static bool Valable(Fiche f, int jours, DateTime maintenant) => (maintenant - f.RecupereeLe.ToUniversalTime()).TotalSeconds < jours * 86400.0;

    /// <summary>Supprime les fiches trop anciennes, ou illisibles.</summary>
    public void Purger(int jours)
    {
        foreach (var u in FichiersApp.ToList())
        {
            if (LireFichier(u) is { } f && Valable(f, jours, DateTime.UtcNow)) continue;
            try { File.Delete(u); } catch { }
        }
    }

    public (int nombre, long octets) Bilan()
    {
        var l = FichiersApp.ToList();
        return (l.Count, l.Sum(SourceOfficielle.Taille));
    }
}

/// <summary>Grands arrêts trop anciens pour les bases officielles. Seul l'attendu de principe est gardé ici.</summary>
public sealed record ArretAncien(string Nom, string Formation, string Date, string Parties, string Texte, string Source)
{
    public static readonly ArretAncien[] Tous =
    {
        new("Caquelard", "Chambre des requêtes", "1834-02-13", "Caquelard c. Lemoine",
            "Attendu, en droit, que les articles 544, 546 et 552 du Code civil sont déclaratifs du droit commun relativement à la nature et aux effets de la propriété, mais ne sont pas prohibitifs ; que ni ces articles, ni aucune autre loi, n'excluent les diverses modifications et décompositions dont le droit ordinaire de propriété est susceptible.",
            "https://www.infn.fr/wp-content/uploads/2024/06/Support-conference-DJS.pdf"),
        new("Canal de Craponne", "Chambre civile", "1876-03-06", "Commune de Pélissanne et marquis de Galliffet",
            "Dans aucun cas, il n'appartient aux tribunaux, quelque équitable que puisse apparaître leur décision, de prendre en considération le temps et les circonstances pour modifier les conventions des parties et substituer des clauses nouvelles à celles qui ont été librement acceptées par les contractants.",
            "https://mafr.fr/IMG/pdf/canal_de_craponne.pdf"),
        new("Jand'heur", "Chambres réunies", "1930-02-13", "Veuve Jand'heur c. Les Galeries belfortaises",
            "Attendu que la présomption de responsabilité établie par cet article à l'encontre de celui qui a sous sa garde la chose inanimée qui a causé un dommage à autrui ne peut être détruite que par la preuve d'un cas fortuit ou de force majeure ou d'une cause étrangère qui ne lui soit pas imputable ; qu'il ne suffit pas de prouver qu'il n'a commis aucune faute ou que la cause du fait dommageable est demeurée inconnue.",
            "https://gdroit.fr/grands-arrets/arret-jand-heur/"),
        new("Mercier", "Chambre civile", "1936-05-20", "Docteur Nicolas c. époux Mercier",
            "Mais attendu qu'il se forme entre le médecin et son client un véritable contrat comportant, pour le praticien, l'engagement, sinon, bien évidemment, de guérir le malade, ce qui n'a d'ailleurs jamais été allégué, du moins de lui donner des soins, non pas quelconques, ainsi que paraît l'énoncer le moyen du pourvoi, mais consciencieux, attentifs et, réserve faite de circonstances exceptionnelles, conformes aux données acquises de la science.",
            "https://www.revuegeneraledudroit.eu/Blog/Decisions/Cour-de-Cassation-Civ-20-Mai-1936-Mercier"),
    };

    public static ArretAncien? Trouver(Reference r)
    {
        if (r.EstArticle || r.Pourvoi != null || r.Date == null || Dates.DateISO(r.Date) is not { } jour) return null;
        return Tous.FirstOrDefault(a => a.Date == jour && (r.Formation == null || r.Formation == a.Formation));
    }

    public Contenu Contenu() => new()
    {
        Titre = string.Join(", ", new[] { "Cour de cassation", Formation, Dates.DateLisible(Date) }.Where(x => x != null)),
        Details = new() { $"Arrêt connu sous le nom de {Nom}", Parties, "Extrait seulement : cet arrêt est trop ancien pour les bases officielles" },
        Corps = "ATTENDU DE PRINCIPE\n" + Texte, Lien = Source, NomLien = "Voir la source", Trouve = true,
        Citation = new Citation { Texte = Texte, Lien = Source, Formation = Formation, Date = Date },
    };
}

/// <summary>Tableaux des textes officiels. Dans le texte, une rangée tient sur une ligne et ses cases sont séparées par une tabulation.</summary>
public static class Tableaux
{
    /// <summary>Comme Nettoyage.Brut, mais garde les tableaux.</summary>
    public static string Texte(string html)
    {
        html = html.Replace("\t", " ");
        if (html.IndexOf("<table", StringComparison.OrdinalIgnoreCase) < 0) return Nettoyage.Brut(html);
        var s = html;
        var faits = new List<string>();
        while (faits.Count < 500)
        {
            int fin = s.IndexOf("</table>", StringComparison.OrdinalIgnoreCase);
            if (fin < 0) break;
            int debut = s.LastIndexOf("<table", fin, StringComparison.OrdinalIgnoreCase);
            if (debut < 0) break;
            var t = Rangees(s[debut..fin], faits);
            faits.Add(t);
            s = s[..debut] + (t.Length == 0 ? "<br/>" : $"<br/>{Marque(faits.Count - 1)}<br/>") + s[(fin + "</table>".Length)..];
        }
        var r = Nettoyage.Brut(s);
        for (int i = faits.Count - 1; i >= 0; i--) r = r.Replace(Marque(i), faits[i]);
        return r;
    }

    private static string Marque(int i) => $"{i}";

    private static int Entier(string balise, string nom)
    {
        var m = Regex.Match(balise, nom + @"\s*=\s*[""']?\s*[0-9]+", RegexOptions.IgnoreCase);
        if (!m.Success) return 1;
        return Math.Min(50, Math.Max(1, int.TryParse(new string(m.Value.Where(char.IsDigit).ToArray()), out var n) ? n : 1));
    }

    private static List<(string balise, string contenu)> Morceaux(string s, string motif)
    {
        var zones = Regex.Matches(s, motif, RegexOptions.IgnoreCase).Cast<Match>().ToList();
        return zones.Select((z, k) => (z.Value, s[(z.Index + z.Length)..(k + 1 < zones.Count ? zones[k + 1].Index : s.Length)])).ToList();
    }

    private static string Rangees(string html, List<string> faits)
    {
        var grille = new List<List<string>>();
        var retenues = new Dictionary<int, int>();
        foreach (var tr in Morceaux(html, @"<tr\b[^>]*>"))
        {
            var l = new List<string>();
            void Sauter()
            {
                while (retenues.TryGetValue(l.Count, out var n) && n > 0) { retenues[l.Count] = n - 1; l.Add(""); }
            }
            foreach (var td in Morceaux(tr.contenu, @"<t[dh]\b[^>]*>"))
            {
                Sauter();
                int bas = Entier(td.balise, "rowspan") - 1;
                for (int k = 0; k < Entier(td.balise, "colspan"); k++)
                {
                    if (bas > 0) retenues[l.Count] = bas;
                    l.Add(k == 0 ? Regex.Replace(Nettoyage.Brut(td.contenu), "\n+", "\n") : "");
                }
            }
            Sauter();
            if (l.Any(x => x.Length > 0)) grille.Add(l);
        }
        int largeur = grille.Count == 0 ? 0 : grille.Max(g => g.Count);
        foreach (var g in grille) while (g.Count < largeur) g.Add("");
        var utiles = Enumerable.Range(0, largeur).Where(c => grille.Any(g => g[c].Length > 0)).ToList();
        if (utiles.Count < 2) return Regex.Replace(string.Join("\n\n", grille.Select(g => string.Concat(utiles.Select(c => g[c])))), "\n+", "\n\n");
        return string.Join("\n", grille.Select(g => string.Join("\t", utiles.Select(c =>
        {
            var x = g[c];
            for (int i = faits.Count - 1; i >= 0; i--) x = x.Replace(Marque(i), faits[i]);
            return Regex.Replace(x, @"\s+", " ");
        }))));
    }

    /// <summary>Le texte découpé en suites de lignes ordinaires et en tableaux.</summary>
    public static List<(bool tableau, List<string> lignes)> Parties(string s)
    {
        var r = new List<(bool, List<string>)>();
        foreach (var l in s.Split('\n'))
        {
            bool t = l.Contains('\t');
            if (r.Count > 0 && r[^1].Item1 == t) r[^1].Item2.Add(l); else r.Add((t, new List<string> { l }));
        }
        return r;
    }

    /// <summary>Là où un tableau est impossible (citation Notion, Markdown, comparaison) : « 2 | 3 | 3,5 ».</summary>
    public static string EnLigne(string s) => s.Replace("\t", " | ");

    /// <summary>Un tableau HTML, pour Word ou un courriel. Les cases sont déjà mises en forme.</summary>
    public static string Html(List<string> lignes)
    {
        var h = new StringBuilder("<table border=\"1\">");
        foreach (var l in lignes)
        {
            h.Append("<tr>");
            foreach (var c in l.Split('\t')) h.Append("<td>").Append(c).Append("</td>");
            h.Append("</tr>");
        }
        return h.Append("</table>").ToString();
    }
}

/// <summary>Les articles et arrêts cités dans le texte d'un encart, qui s'ouvrent d'un clic.</summary>
public static class Renvois
{
    private static Regex Motif(string s) => new(s, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex liaison = Motif(@"^\s*(?:,|,?\s*(?:et|ou|à|et à|et de|ainsi que))\s*$");
    private static readonly Regex redaction = Motif(@"^[^;\n]{0,90}rédaction\s+(?:antérieure|applicable\s+avant)[^;\n]{0,60}(?:2016-131|10 février 2016|1er octobre 2016)");
    private static readonly Regex devenu = Motif(@"^[\s,(]*(?:devenus?|désormais|aujourd['’]hui)\s*(?:les?\s|l['’])?\s*(?:articles?\s*)?$");
    private static readonly Regex precision = Motif(@"^(?:[\s,]*(?:paragraphes?|points?|alinéas?|phrase|sous|§|[a-z]\)|\(?\d+\)?°?|[IVX]+\b|premi(?:er|ère)s?|deuxième|seconde?|troisième|dernier|et\b|ou\b|à\s))*[\s,]*");
    private const string Textes = @"(code|loi|ordonnance|décret|règlement|directive|convention|traité|constitution|charte|protocole|arrêté|accord|décision|statuts?|annexe|livre|titre|chapitre|section|pacte|déclaration)s?\b";
    private static readonly Regex present = Motif(@"^(?:du|de la|de l['’]|des)\s+présente?s?\s+" + Textes);
    private static readonly Regex autre = Motif(@"^(?:du|de la|de l['’]|des)\s*" + Textes);
    private static readonly Regex rappel = Motif(@"^(?:du même|de la même|dudit|de ladite|de ce|de cet|de cette)\s+" + Textes);

    private static string? Trouver(Regex m, string s)
    {
        var x = m.Match(s);
        if (!x.Success) return null;
        return (x.Groups.Count > 1 ? x.Groups[1].Value : x.Value).ToLowerInvariant();
    }

    /// <summary>Dans le Code civil, « l'article 1231-1 » est celui du Code civil. Un renvoi dont le texte reste inconnu est laissé de côté.</summary>
    public static List<Reference> Resoudre(List<Reference> lues, string texte, Reference source)
    {
        int n = texte.Length;
        var refs = lues.Where(r => r.Debut >= 0 && r.Fin <= n && r.Debut < r.Fin).OrderBy(r => r.Debut).ToList();
        bool codifie = source.EstArticle && source.Nature == null;
        Reference? dernier = null;
        var resultat = new List<Reference>();

        Reference Rattacher(Reference r, Reference modele) => r with { Code = modele.Code, NomCode = modele.NomCode, Nature = modele.Nature, NumTexte = modele.NumTexte, Ancien = r.Ancien ?? modele.Ancien };

        for (int i = 0; i < refs.Count; i++)
        {
            var r = refs[i];
            if (!r.EstArticle)
            {
                if (r.Pourvoi != null || r.Date != null) resultat.Add(r);
                continue;
            }
            if (r.Code != null)
            {
                dernier = r;
                resultat.Add(r);
                continue;
            }
            if (i + 1 < refs.Count && refs[i + 1].Code != null && refs[i + 1].Debut >= r.Fin && Trouver(devenu, texte[r.Fin..refs[i + 1].Debut]) != null)
            {
                var x = Rattacher(r, refs[i + 1]);
                if (refs[i + 1].Code == "civ") x = x with { Ancien = true };
                resultat.Add(x);
                continue;
            }
            int fin = r.Fin;
            for (int k = i + 1; k < refs.Count; k++)
            {
                var suivant = refs[k];
                if (suivant.Debut < fin || Trouver(liaison, texte[fin..suivant.Debut]) == null) break;
                fin = suivant.Fin;
            }
            var suite = texte.Substring(fin, Math.Min(120, n - fin));
            if (Trouver(precision, suite) is { } p) suite = suite[Math.Min(p.Length, suite.Length)..];

            var sien = source.EstArticle && source.Code != null ? source : null;
            var modele = sien;
            if (Trouver(present, suite) is { } genre)
            {
                bool interne = genre is "livre" or "titre" or "chapitre" or "section";
                if (!interne && (genre == "code") != codifie) modele = null;
                if (sien != null && modele != null) dernier = sien;
            }
            else if (Trouver(rappel, suite) is { } genre2)
            {
                bool interne = genre2 is "livre" or "titre" or "chapitre" or "section";
                if (dernier != null && (genre2 == "code") == (dernier.Nature == null) && !interne) modele = dernier;
                else if (!interne && !(genre2 == "code" && codifie)) modele = null;
            }
            else if (Trouver(autre, suite) != null) modele = null;
            if (modele != null && modele.Nature != null && r.Numero is { Length: > 0 } num && char.IsLetter(num[0])) modele = null;
            if (modele != null) resultat.Add(Rattacher(r, modele));
            else if (!source.EstArticle) resultat.Add(r);
        }
        bool avantReforme = !source.EstArticle && source.Date != null && string.CompareOrdinal(source.Date, "2016-10-01") < 0;
        for (int i = 0; i < resultat.Count; i++)
        {
            if (resultat[i].Code != "civ" || resultat[i].Ancien == true) continue;
            var premier = resultat[i].Numero?.Split('-')[0];
            if (!int.TryParse(premier, out var principal) || principal < 1100 || principal > 1386) continue;
            var suite = texte.Substring(resultat[i].Fin, Math.Min(220, n - resultat[i].Fin));
            if (avantReforme || Trouver(redaction, suite) != null) resultat[i] = resultat[i] with { Ancien = true };
        }
        return resultat.Where(x => !(x.EstArticle && x.Code != null && x.Code == source.Code && x.Numero == source.Numero && !x.EstGroupe)).ToList();
    }

    /// <summary>Partie à souligner : « article 1231-1 » plutôt que le numéro seul.</summary>
    public static (int debut, int longueur) Etendue(Reference r, string texte)
    {
        int debut = Math.Max(0, r.Debut - 12);
        var avant = texte[debut..r.Debut];
        var m = Regex.Match(avant, @"\b(?:articles?|art\.)\s+$", RegexOptions.IgnoreCase);
        int d = m.Success ? r.Debut - m.Length : r.Debut;
        return (d, r.Fin - d);
    }
}
