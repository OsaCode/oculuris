using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Oculuris;

public sealed class Contenu
{
    public string Titre { get; set; } = "";
    public List<string> Details { get; set; } = new();
    public string Corps { get; set; } = "";
    public string? Lien { get; set; }
    public string NomLien { get; set; } = "Ouvrir sur Légifrance";
    /// <summary>Vrai si le texte a été trouvé ; les messages d'échec ne sont pas gardés sur le disque.</summary>
    public bool Trouve { get; set; }
    /// <summary>Vrai si PISTE a échoué et que le texte vient d'une copie libre à la place.</summary>
    public bool Repli { get; set; }
    public Citation? Citation { get; set; }
    public bool? AVerifier { get; set; }
    public DateTime? ApplicableAu { get; set; }
    public string? Periode { get; set; }
    public List<VersionArticle>? Versions { get; set; }
    public int? Indice { get; set; }
    public bool? HorsVigueur { get; set; }
    public List<Candidat>? Candidats { get; set; }
    /// <summary>Vrai si ces autres arrêts portent le même numéro, et non la même date.</summary>
    public bool? MemeAffaire { get; set; }
    public List<ArticleGroupe>? Groupe { get; set; }
    public string? Suite { get; set; }
    public List<Correspondance>? Correspondances { get; set; }
    /// <summary>Le lien qui propose d'aller en ligne, quand la source locale aurait dû suffire : « Chercher sur internet » ou « Chercher aussi sur internet ».</summary>
    public string? EnLigne { get; set; }
    /// <summary>Intitulés des dispositions liées (correspondances) qui ne sont pas dans la base locale.</summary>
    public List<string>? Manquantes { get; set; }

    public Contenu Copie()
    {
        var c = (Contenu)MemberwiseClone();
        c.Details = Details.ToList();
        return c;
    }

    /// <summary>« (applicable au 21/09/2025) », et vrai si ce texte date de plus de 15 jours.</summary>
    public (string texte, bool perimee)? Fraicheur(DateTime? maintenant = null)
    {
        if (HorsVigueur == true) return ("(ce n'est pas la version en vigueur)", true);
        if (ApplicableAu is not { } d) return null;
        return ($"(applicable au {Dates.EnFrance(d):dd/MM/yyyy})", ((maintenant ?? DateTime.UtcNow) - d.ToUniversalTime()).TotalSeconds > 15 * 86400);
    }
}

/// <summary>Identifiants PISTE, gardés dans le Gestionnaire d'identification de Windows.</summary>
public static class Trousseau
{
    private static string Cible(string nom) => "fr.oculuris.piste:" + nom;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct CREDENTIAL
    {
        public int Flags, Type;
        public string TargetName, Comment;
        public System.Runtime.InteropServices.ComTypes.FILETIME LastWritten;
        public int CredentialBlobSize;
        public IntPtr CredentialBlob;
        public int Persist, AttributeCount;
        public IntPtr Attributes;
        public string? TargetAlias, UserName;
    }

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern bool CredReadW(string target, int type, int flags, out IntPtr cred);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern bool CredWriteW(ref CREDENTIAL cred, int flags);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern bool CredDeleteW(string target, int type, int flags);
    [DllImport("advapi32.dll")] private static extern void CredFree(IntPtr cred);

    public static string Lire(string nom)
    {
        if (!CredReadW(Cible(nom), 1, 0, out var p)) return "";
        try
        {
            var c = Marshal.PtrToStructure<CREDENTIAL>(p);
            if (c.CredentialBlobSize == 0) return "";
            var octets = new byte[c.CredentialBlobSize];
            Marshal.Copy(c.CredentialBlob, octets, 0, octets.Length);
            return Encoding.UTF8.GetString(octets);
        }
        finally { CredFree(p); }
    }

    public static void Ecrire(string nom, string valeur)
    {
        CredDeleteW(Cible(nom), 1, 0);
        if (valeur.Length == 0) return;
        var octets = Encoding.UTF8.GetBytes(valeur);
        var blob = Marshal.AllocHGlobal(octets.Length);
        try
        {
            Marshal.Copy(octets, 0, blob, octets.Length);
            var c = new CREDENTIAL { Type = 1, TargetName = Cible(nom), CredentialBlobSize = octets.Length, CredentialBlob = blob, Persist = 2, UserName = nom };
            CredWriteW(ref c, 0);
        }
        finally { Marshal.FreeHGlobal(blob); }
    }
}

/// <summary>Va chercher le texte des articles et des arrêts. Sûre entre plusieurs fils.</summary>
public sealed partial class Bibliotheque
{
    /// <summary>Jeux de données ouverts, un par code, tirés de la base LEGI (louisbrulenaudet sur Hugging Face).</summary>
    private static readonly Dictionary<string, string> jeux = new()
    {
        ["civ"] = "code-civil", ["cpc"] = "code-procedure-civile", ["cpp"] = "code-procedure-penale",
        ["cpce"] = "code-procedures-civiles-execution", ["ccp"] = "code-commande-publique", ["com"] = "code-commerce",
        ["cp"] = "code-penal", ["trav"] = "code-travail", ["cpi"] = "code-propriete-intellectuelle",
        ["conso"] = "code-consommation", ["assur"] = "code-assurances", ["mut"] = "code-mutualite",
        ["css"] = "code-securite-sociale", ["cmf"] = "code-monetaire-financier", ["cgi"] = "code-impots",
        ["lpf"] = "livre-procedures-fiscales", ["cibs"] = "code-impositions-biens-services",
        ["defense"] = "code-defense", ["douanes"] = "code-douanes", ["expro"] = "code-expropriation-utilite-publique", ["forest"] = "code-forestier-nouveau",
        ["cjf"] = "code-juridictions-financieres", ["cjm"] = "code-justice-militaire-nouveau", ["minier"] = "code-minier-nouveau", ["penit"] = "code-penitentiaire",
        ["cpcmr"] = "code-pensions-civiles-militaires-retraite", ["cpmivg"] = "code-pensions-militaires-invalidite-victimes-guerre",
        ["postes"] = "code-postes-communications-electroniques", ["rech"] = "code-recherche", ["servnat"] = "code-service-national", ["tour"] = "code-tourisme",
        ["voirie"] = "code-voirie-routiere", ["artis"] = "code-artisanat", ["avia"] = "code-aviation-civile", ["cine"] = "code-cinema-image-animee",
        ["legion"] = "code-legion-honneur-medaille-militaire-ordre-national-merite", ["ports"] = "code-ports-maritimes", ["dometat"] = "code-domaine-etat",
        ["domfluv"] = "code-domaine-public-fluvial-navigation-interieure", ["marins"] = "code-pensions-retraite-marins-francais-commerce-peche-plaisance",
        ["instmon"] = "code-instruments-monetaires-medailles", ["archi"] = "code-deontologie-architectes", ["cfas"] = "code-famille-aide-sociale",
        ["cdpmm"] = "code-disciplinaire-penal-marine-marchande", ["commnc"] = "code-communes-nouvelle-caledonie", ["communes"] = "code-communes", ["travmar"] = "code-travail-maritime",
        ["csp"] = "code-sante-publique", ["cch"] = "code-construction-habitation", ["urb"] = "code-urbanisme",
        ["env"] = "code-environnement", ["route"] = "code-route", ["cja"] = "code-justice-administrative",
        ["coj"] = "code-organisation-judiciaire", ["crpa"] = "code-relations-public-administration",
        ["cgct"] = "code-collectivites-territoriales", ["cgppp"] = "code-propriete-personnes-publiques",
        ["cgfp"] = "code-fonction-publique", ["casf"] = "code-action-sociale-familles",
        ["ceseda"] = "code-entree-sejour-etrangers-droit-asile", ["csi"] = "code-securite-interieure",
        ["cjpm"] = "code-justice-penale-mineurs", ["rur"] = "code-rural-peche-maritime", ["educ"] = "code-education",
        ["patr"] = "code-patrimoine", ["transp"] = "code-transports", ["energ"] = "code-energie",
        ["sport"] = "code-sport", ["elec"] = "code-electoral",
    };

    private readonly ConcurrentDictionary<string, ActeUE> actesLus = new();
    private readonly ConcurrentDictionary<string, Fiche> cache = new();
    private readonly Reserve reserve = Reserve.Habituelle;
    public readonly BaseLegi Base = BaseLegi.Habituelle;
    private readonly ConcurrentDictionary<string, DateTime> datesJeux = new();
    private (string valeur, DateTime expire)? jeton;
    private readonly SemaphoreSlim verrouJeton = new(1, 1);

    public void Oublier()
    {
        cache.Clear();
        jeton = null;
    }

    /// <summary>Ce que l'utilisateur a permis pour cette recherche, et ce qui lui a été refusé en route.</summary>
    private sealed class Permission { public bool Accordee; public bool Refusee; public bool SourceAbsente; }
    private static readonly AsyncLocal<Permission?> permission = new();
    private sealed class HorsLigne : Exception { }

    /// <summary>Local d'abord : rien ne part sur internet sans un clic sur « Chercher sur internet », que la source locale soit installée ou non.
    /// Hors d'une recherche (essais, tâches de fond), rien n'est retenu.</summary>
    private static void Autoriser(bool sourceLocale)
    {
        if (permission.Value is not { } p || p.Accordee) return;
        p.Refusee = true;
        if (!sourceLocale) p.SourceAbsente = true;
        throw new HorsLigne();
    }

    private static bool CodesLocaux => BaseLegi.Habituelle.Parties.Contains(PartieLocale.Codes);
    private static bool CassationLocale => BaseDecisions.Cassation.Installee || BaseDecisions.Inedits.Installee;

    /// <summary>Avec <paramref name="enLigne"/>, l'utilisateur a demandé d'aller en ligne : il en a l'accord pour toute cette recherche.</summary>
    /// <summary>Toute recherche, essais compris, s'arrête au bout de ce délai : le serveur de Hugging Face met parfois longtemps à se réveiller.</summary>
    public const int DelaiEnLigne = 30;
    private static readonly AsyncLocal<DateTime?> echeance = new();

    public async Task<Contenu> Chercher(Reference r, bool enLigne = false)
    {
        echeance.Value = DateTime.UtcNow.AddSeconds(DelaiEnLigne);
        var p = permission.Value ??= new Permission();
        if (enLigne) p.Accordee = true;
        Contenu c;
        try { c = await Trouver(r); }
        catch (HorsLigne)
        {
            // Code ajouté à Oculuris après l'installation de la base : le numéro n'y est pour rien.
            return new Contenu { Titre = r.Titre, Corps = r.Code is { } code && BaseLegi.Habituelle.CodesAbsents.Contains(code) ? "Ta base a été installée avant l'ajout de ce code à Oculuris. Pour l'avoir sur ce PC, retélécharge les codes dans les réglages, onglet Textes et sources." : p.SourceAbsente ? "Absent de tes sources locales : cette source n'est pas encore sur ce PC. Tu peux l'ajouter dans les réglages, onglet Textes et sources." : "Absent de tes sources locales. Le numéro ou la date ont peut-être été mal lus.", Lien = SiteOfficiel(r).lien, NomLien = SiteOfficiel(r).nom, EnLigne = "Chercher sur internet" };
        }
        // Un résultat local, alors qu'une vérification en ligne a été retenue : l'utilisateur peut la demander.
        if (p.Refusee && !p.Accordee && c.EnLigne == null) { c = c.Copie(); c.EnLigne = "Chercher aussi sur internet"; }
        return c;
    }

    /// <summary>Les sites que la recherche en ligne de cette référence interrogera, ou null si elle ne se cherche que sur ce PC.
    /// Seuls partent les champs de la référence (numéro, code, date, formation), jamais le texte autour de la mention.</summary>
    public static string? Sites(Reference r)
    {
        if (r.Nature == "traite" && r.Code is { } ue && ue.StartsWith("ue:")) return "Office des publications de l'UE";
        if (r.Juridiction == "CEDH") return "HUDOC";
        // Les traités se téléchargent depuis leur site officiel ; la Déclaration de 1789 et le Préambule de 1946 sont livrés avec Oculuris.
        if (r.Nature == "traite" && Traite.Trouver(r.Code) is { } tr)
            return Traite.Integres.ContainsKey(tr.Id) ? null : tr.Id is "tue" or "tfue" or "charte" ? "Office des publications de l'UE" : "Fedlex, Cour européenne";
        if (r.Nature == "constitution" && !BaseLegi.Habituelle.ContientLois) return "Conseil constitutionnel";
        if (r.EstUnion) return "Office des publications de l'UE";
        // Lois, traités, Conseil d'État, Conseil constitutionnel… : rien en ligne.
        if (r.Nature != null || r.Juridiction != null) return null;
        if (r.EstArticle) return r.Code == null ? null : PisteConfigure ? "Légifrance, Hugging Face" : "Hugging Face";
        if (r.Pourvoi == null && (r.Date == null || Dates.DateISO(r.Date) == null)) return null;
        return PisteConfigure ? "Judilibre, Hugging Face" : "Hugging Face";
    }

    /// <summary>Textes lus sans que la liste soit installée : gardés jusqu'à la fermeture d'Oculuris.</summary>
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> arretsLus = new();

    /// <summary>Arrêt de la Cour de justice, du Tribunal de l'Union ou de la Cour européenne des droits de l'homme.
    /// La liste locale désigne l'arrêt ; son texte vient du site officiel, sur un clic, puis reste sur ce PC.</summary>
    private async Task<Contenu> ArretEuropeen(Reference r, BaseEurope b)
    {
        var jour = r.Date != null ? Dates.DateISO(r.Date) : null;
        var numero = r.Pourvoi;
        var site = SiteOfficiel(r);
        Contenu Echec(string m) => new() { Titre = r.Titre, Corps = m, Lien = site.lien, NomLien = site.nom };
        if (numero == null && jour == null) return Echec("Référence incomplète.");
        var remarques = new List<string>();
        bool douteux = false;
        var l = numero != null ? b.Arrets(numero) : new();
        var duJour = new List<ArretEurope>();
        if (l.Count == 0 && jour != null) duJour = b.ArretsDuJour(jour);
        if (l.Count == 0 && duJour.Count == 0)
        {
            Autoriser(b.Installee);
            // Seuls le numéro et la date partent, vers le site officiel de la cour.
            try
            {
                (l, duJour) = await Task.Run(() =>
                {
                    var x = numero != null ? SiteEurope.ParNumero(b.Juge, numero) : new();
                    return (x, x.Count == 0 && jour != null ? SiteEurope.Liste(b.Juge, jour, jour) : new List<ArretEurope>());
                });
            }
            catch (Exception e) when (e is not HorsLigne) { return Echec($"La recherche a échoué : {e.Message}."); }
        }
        bool parNumero = l.Count > 0;
        var autres = new List<ArretEurope>();
        if (parNumero)
        {
            l = l.OrderByDescending(a => a.Date, StringComparer.Ordinal).ToList();
            var choix = ChoixArrets.Lire(r) is { } n ? l.FirstOrDefault(a => a.Id == n) : null;
            if ((choix ?? (jour == null ? null : l.FirstOrDefault(a => a.Date == jour))) is { } a0) l = new[] { a0 }.Concat(l.Where(a => a.Id != a0.Id)).ToList();
            else if (jour != null)
            {
                remarques.Add($"Attention : ce numéro correspond à un arrêt du {Dates.DateLisible(l[0].Date) ?? "?"}");
                douteux = true;
            }
            autres = l.Skip(1).ToList();
        }
        else
        {
            if (duJour.Count == 0) return Echec("Aucun arrêt ne correspond. Les ordonnances, les décisions d'irrecevabilité et les conclusions des avocats généraux n'y sont pas. Vérifie la date et le numéro.");
            if (numero != null)
            {
                remarques.Add($"Attention : aucun arrêt sous le numéro {numero} ; recherche d'après la date");
                douteux = true;
            }
            l = duJour.Where(a => a.Juge == r.Juridiction).ToList();
            if (l.Count == 0) l = duJour;
            var nommes = r.Parties != null ? MemesParties(r.Parties, l) : new();
            if (ChoixArrets.Lire(r) is { } n && l.FirstOrDefault(a => a.Id == n) is { } choisi)
            {
                autres = l.Where(a => a.Id != n).ToList();
                l = new() { choisi };
                remarques.Insert(0, "Arrêt que tu as choisi pour cette mention");
            }
            else if (nommes.Count == 1)
            {
                autres = l.Where(a => a.Id != nommes[0].Id).ToList();
                l = nommes;
                remarques.Add("Retrouvé d'après sa date et son nom");
            }
            else if (l.Count == 1 && numero == null) remarques.Add("Retrouvé sans numéro : seul arrêt rendu ce jour-là");
            else
            {
                var v = r.Voisinage ?? new() { "", "" };
                var c0 = Contexte.Classer((r.Parties ?? "") + " " + v[0], v.Count > 1 ? v[1] : "", l.Select(a => (a.Parties, a.Objet, "")).ToList());
                var rang = nommes.Select(a => a.Id).ToHashSet();
                l = c0.Ordre.Select(i => l[i]).ToList();
                l = l.Where(a => rang.Contains(a.Id)).Concat(l.Where(a => !rang.Contains(a.Id))).ToList();
                if (c0.Net && rang.Count == 0)
                {
                    autres = l.Skip(1).ToList();
                    remarques.Add($"Retrouvé d'après tes notes ({string.Join(", ", c0.Mots)}) : vérifie que c'est le bon");
                    douteux = true;
                }
                else
                {
                    var x = Echec("");
                    x.Details = remarques.Append((numero == null ? "Pas de numéro : " : "") + (l.Count == 1 ? "un seul arrêt rendu ce jour-là" : $"{l.Count} arrêts possibles, les plus proches de tes notes en premier")).ToList();
                    x.Candidats = l.Select(CandidatEurope).ToList();
                    return x;
                }
            }
        }
        var a1 = l[0];
        var c = new Contenu
        {
            Titre = string.Join(", ", new[] { a1.NomJuge, a1.Formation.Length == 0 ? null : a1.Formation, Dates.DateLisible(a1.Date), a1.Num.Length == 0 ? null : a1.NumeroCite }.Where(x => x != null)),
            Lien = a1.Lien, NomLien = a1.NomLien, Trouve = true,
        };
        c.Details = (a1.Parties.Length == 0 ? new List<string>() : new List<string> { a1.Parties }).Concat(remarques).ToList();
        var objet = a1.Objet.Length == 0 ? "" : "OBJET\n" + a1.Objet + "\n\n";
        var texte = b.Texte(a1.Id) ?? arretsLus.GetValueOrDefault(a1.Id);
        if (texte == null && a1.Francais && permission.Value is not { Accordee: true })
        {
            // Rien ne part sans un clic : la liste locale donne déjà l'affaire, son objet et sa référence.
            if (permission.Value is { } p) p.Refusee = true;
            c.Corps = objet + "Le texte de cet arrêt n'est pas encore sur ce PC. « Chercher sur internet » le demande au site officiel, puis il est gardé ici.";
            c.EnLigne = "Chercher sur internet";
        }
        else if (texte == null && a1.Francais)
        {
            try
            {
                texte = await Task.Run(() =>
                {
                    var t = SiteEurope.Texte(a1);
                    if (b.Installee) try { b.Garder(new() { [a1.Id] = t }, true); } catch { }
                    return t;
                });
                arretsLus[a1.Id] = texte;
            }
            catch
            {
                c.Corps = objet + "Le texte n'a pas pu être téléchargé : le site officiel ne répond pas, ou n'a pas de texte français pour cet arrêt. Le globe, en haut de l'encart, ouvre sa page.";
            }
        }
        var decide = texte != null ? SiteEurope.Dispositif(texte) : null;
        if (texte != null)
        {
            c.Corps = string.Join("\n\n", new[] { a1.Objet.Length == 0 ? null : "OBJET\n" + a1.Objet, decide != null ? "DISPOSITIF\n" + decide : null, a1.Objet.Length == 0 && decide == null ? texte : "TEXTE INTÉGRAL\n" + texte }.Where(x => x != null));
            c.Details.Add(a1.Juge == "CEDH" ? "Source : HUDOC, © Conseil de l'Europe / Cour européenne des droits de l'homme" : "Source : Office des publications de l'Union européenne");
        }
        else if (!a1.Francais) c.Corps = "Cet arrêt n'a pas de texte français officiel. Le globe, en haut de l'encart, ouvre sa page, dans la langue où la Cour l'a publié.";
        if (douteux) c.AVerifier = true;
        if (autres.Count > 0) { c.Candidats = autres.Select(CandidatEurope).ToList(); c.MemeAffaire = parNumero; }
        c.Citation = new Citation { Texte = decide ?? a1.Parties, Lien = a1.Lien, Formation = a1.Formation.Length == 0 ? null : a1.Formation, Date = a1.Date, Pourvoi = a1.Num.Length == 0 ? null : a1.Num, Juridiction = a1.Juge, Parties = a1.PartiesCitees };
        return c;
    }

    private static Candidat CandidatEurope(ArretEurope a) => new(a.Id, string.Join(", ", new[] { a.NumeroCite, Dates.DateLisible(a.Date) ?? "", a.Formation }.Where(x => x.Length > 0)), new(),
        a.Objet.Length == 0 ? (a.Francais ? "" : "Pas de texte français.") : a.Objet.Length > 260 ? a.Objet[..260] + "…" : a.Objet, a.Parties.Length == 0 ? a.NumeroCite : a.Parties);

    /// <summary>Les arrêts dont le nom partage le plus de mots avec celui qui a été lu.</summary>
    public static List<ArretEurope> MemesParties(string lu, List<ArretEurope> l)
    {
        var vides = new HashSet<string> { "contre", "autres", "commission", "conseil", "parlement", "france", "les", "des", "and", "the", "gmbh", "sarl", "ltd" };
        HashSet<string> Mots(string s) => System.Text.RegularExpressions.Regex.Split(Oculuris.Texte.Plie(s), @"[^\p{L}]+").Where(m => m.Length > 2 && !vides.Contains(m)).ToHashSet();
        var m = Mots(lu);
        var notes = l.Select(a => m.Intersect(Mots(a.Parties)).Count()).ToList();
        if (notes.Count == 0 || notes.Max() == 0) return new();
        var haut = notes.Max();
        return l.Where((a, i) => notes[i] == haut).ToList();
    }

    /// <summary>La page où chercher cette référence, et le nom du bouton qui l'ouvre.</summary>
    public static (string? lien, string nom) SiteOfficiel(Reference r)
    {
        if (r.Juridiction == "CEDH")
        {
            var q = r.Pourvoi != null ? "{\"appno\":[\"" + r.Pourvoi + "\"]}" : "{\"fulltext\":[\"" + (r.Parties ?? r.Date ?? "") + "\"]}";
            return ("https://hudoc.echr.coe.int/fre#" + Uri.EscapeDataString(q), "Chercher sur HUDOC");
        }
        if (r.EstUnion) return ("https://eur-lex.europa.eu/search.html?scope=EURLEX&lang=fr&text=" + Uri.EscapeDataString(r.Pourvoi ?? r.Parties ?? r.Date ?? ""), "Chercher sur EUR-Lex");
        return r.EstArticle || r.Juridiction != null ? (RechercheLegifrance(r), "Chercher sur Légifrance") : (RechercheJudilibre(r), "Chercher sur Judilibre");
    }

    private async Task<Contenu> Trouver(Reference r)
    {
        if (r.EstArticle && r.Code == null) return new Contenu { Titre = r.Titre, Corps = "Le texte d'où vient cet article n'est pas précisé." };
        if (r.EstGroupe) return await Groupe(r);
        if (r.Version is { } v && Base.Article(v) is { } av) return ContenuBase(av, r);
        if (ArretAncien.Trouver(r) is { } ancien) return ancien.Contenu();
        if (r.Nature == "traite") return await ArticleDeTraite(r);
        if (r.Nature != null) return await ArticleDeLoi(r);
        if (BaseEurope.Pour(r.Juridiction) is { } be) return await ArretEuropeen(r, be);
        if (r.Juridiction != null) return DecisionPublique(r);
        if (!r.EstArticle && r.Pourvoi is { } p && ArretLocal(r, p) is { } c0) return c0;
        if (!r.EstArticle && r.Pourvoi == null && r.Date != null && Dates.DateISO(r.Date) != null) return await ArretSansNumero(r);
        if (r.EstArticle && Base.Installee && r.Code is { } code && r.Numero is { } numero
            && Base.Article(code, numero, r.Ancien == true && code == "civ" ? "2016-09-30" : Dates.Aujourdhui()) is { } a)
            return ContenuBase(a, r);
        if (SansLettre(r) is { } sl) return sl;
        int jours = Reserve.Jours;
        if (cache.TryGetValue(r.Cle, out var f0) && Reserve.Valable(f0, Math.Max(jours, 1), DateTime.UtcNow)) return f0.Contenu;
        var gardee = jours > 0 ? reserve.Lire(r, jours) : null;
        if (gardee != null && (gardee.Officielle || !PisteConfigure) && gardee.Contenu.Citation != null
            && (!r.EstArticle || r.Ancien == true || gardee.Contenu.ApplicableAu != null))
        {
            cache[r.Cle] = gardee;
            return gardee.Contenu;
        }
        try
        {
            var c = r.EstArticle ? await Article(r) : await Arret(r);
            var f = new Fiche(r.Cle, DateTime.UtcNow, PisteConfigure && !c.Repli, c);
            if (!c.Repli) cache[r.Cle] = f;
            if (Reserve.Jours > 0 && c.Trouve && !c.Repli) try { reserve.Garder(f, r); } catch { }
            return c;
        }
        // Une copie gardée plus tôt passe avant internet, quand l'utilisateur n'a pas demandé d'y aller.
        catch (HorsLigne) when (gardee?.Contenu is { } g) { return g; }
        catch (Exception)
        {
            if (gardee?.Contenu is not { } c) throw;
            c = c.Copie();
            c.Details.Add("Copie gardée sur ce PC : la recherche en ligne a échoué");
            return c;
        }
    }

    /// <summary>« 1235-3 du code du travail », écrit sans sa lettre : l'article L. d'abord, puis R. et D.</summary>
    private Contenu? SansLettre(Reference r)
    {
        if (!r.EstArticle || r.Ancien == true || !Base.Installee || r.Code is not { } code || r.Numero is not { } numero || numero.Length == 0 || !char.IsDigit(numero[0]) || !numero.Contains('-')) return null;
        var jour = Dates.Aujourdhui();
        var trouves = new[] { "L", "R", "D" }.Select(l => (l, a: Base.Article(code, l + numero, jour))).Where(x => x.a != null).ToList();
        var actuels = trouves.Where(x => string.CompareOrdinal(x.a!.Fin, jour) > 0).ToList();
        var choix = actuels.Count > 0 ? actuels : trouves;
        if (choix.Count == 0) return null;
        var (lettre, a) = choix[0];
        var c = ContenuBase(a!, r with { Numero = lettre + numero });
        var autres = choix.Skip(1).Select(x => $"{x.l}. {numero}").ToList();
        c.Details.Insert(0, $"Numéro écrit sans lettre : article {lettre}. supposé" + (autres.Count == 0 ? "" : $" (il existe aussi un article {string.Join(" et un article ", autres)})"));
        return c;
    }

    /// <summary>Une autre version de l'article affiché.</summary>
    public async Task<Contenu> Version(VersionArticle v, List<VersionArticle> versions, Reference r)
    {
        if (Base.Article(v.Id) is { } a) return ContenuBase(a, r);
        if (!PisteConfigure) throw new Erreur("cette version n'est pas disponible");
        var c = ContenuArticle(await ArticlePiste(v.Id), r);
        Dater(c, v, versions, r);
        return c;
    }

    private Contenu ContenuBase(ArticleLegi a, Reference r)
    {
        var corps = Tableaux.Texte(a.Texte.Replace("\n", " "));
        var loi = a.Code.Contains("TEXT") ? Base.Texte(a.Code) : null;
        if (loi != null) r = r with { NomCode = loi.Nom };
        bool sansDates = string.CompareOrdinal(a.Debut, a.Fin) >= 0;
        var c = new Contenu
        {
            Titre = r.Titre, Corps = corps.Length == 0 ? "Cette version ne contient pas de texte." : corps,
            Lien = "https://www.legifrance.gouv.fr/" + (loi == null ? $"codes/article_lc/{a.Id}" : sansDates ? $"loda/id/{a.Code}" : $"loda/article_lc/{a.Id}"),
            Trouve = corps.Length > 0, ApplicableAu = Base.Date,
        };
        if (loi != null && loi.Titre.Length > loi.Nom.Length + 5) c.Details.Add(loi.Titre.Length > 220 ? loi.Titre[..220] + "…" : loi.Titre);
        if (sansDates)
        {
            c.Details.Add("Cet article ne fait que modifier d'autres textes");
            if (c.Trouve) c.Citation = new Citation { Texte = corps, Lien = c.Lien, Numero = r.NumeroLisible, Code = r.Code, NomCode = r.NomCode };
            return c;
        }
        Dater(c, new VersionArticle(a.Id, a.Debut, a.Fin), Base.Versions(a.Groupe), r);
        if (a.Etat.StartsWith("ABROGE") && string.CompareOrdinal(a.Fin, Dates.Aujourdhui()) <= 0 && Dates.DateLisible(a.Fin) is { } d) c.Details.Add($"Article abrogé depuis le {d}");
        var (liens, absents) = Base.Correspondances(a);
        if (absents.Count > 0) c.Manquantes = absents;
        if (liens.Count > 0) c.Correspondances = liens;
        return c;
    }

    /// <summary>Numéros des articles d'une plage, <paramref name="combien"/> au plus pour « et suivants ». Rien si le texte n'est pas sur ce PC.</summary>
    public async Task<List<string>?> Numeros(Reference r, int combien)
    {
        if (r.Numero is not { } de) return null;
        if (r.Nature == null)
        {
            if (r.Code is not { } code || !Base.Installee || !Base.Parties.Contains(PartieLocale.Codes)) return null;
            var l = Base.Numeros(code, de, r.Jusqua, r.Ancien == true && code == "civ" ? "2016-09-30" : Dates.Aujourdhui(), combien);
            return l.Count == 0 ? null : l;
        }
        if (r.Nature is "loi" or "ordonnance" or "decret" || (r.Nature == "constitution" && Base.ContientLois))
        {
            var jour = r.Date != null ? Dates.DateISO(r.Date) : null;
            var textes = r.NumTexte != null ? Base.Textes(r.Nature!, numero: r.NumTexte) : jour != null ? Base.Textes(r.Nature!, date: jour) : new();
            if (textes.Count != 1) return null;
            var l = Base.Numeros(textes[0].Id, de, r.Jusqua, Dates.Aujourdhui(), combien);
            return l.Count == 0 ? null : l;
        }
        try { await Chercher(r.Seul(de)); } catch { }
        List<string> tous;
        if (r.Code is { } c && c.StartsWith("ue:"))
        {
            var celex = c[3..];
            tous = (BaseActes.Habituelle.Acte(celex) ?? actesLus.GetValueOrDefault(celex))?.Articles.Select(a => a.Num).ToList() ?? new();
        }
        else
        {
            var t = r.Nature == "constitution" ? Traite.Const58 : Traite.Trouver(r.Code);
            if (t == null) return null;
            tous = Traite.Integres.TryGetValue(t.Id, out var integre) ? Enumerable.Range(1, integre.Length).Select(i => i.ToString()).ToList() : BaseTraites.Pour(t.Id).Numeros(t.Id);
        }
        if (CleArticle.Lire(de) is not { } debut) return null;
        var fin = CleArticle.Lire(r.Jusqua);
        tous = tous.Select(n => (k: CleArticle.Lire(n), n)).Where(x => x.k != null && x.k >= debut && (fin == null || x.k <= fin)).OrderBy(x => x.k).Select(x => x.n).ToList();
        return tous.Count == 0 ? null : fin == null ? tous.Take(combien).ToList() : tous;
    }

    // Traités

    private async Task<Contenu> ArticleDActe(Reference r, string celex)
    {
        var b = BaseActes.Habituelle;
        var lu = r.Numero ?? "";
        var page = $"https://eur-lex.europa.eu/legal-content/FR/TXT/?uri=CELEX:{celex}";
        var acte = b.Acte(celex) ?? actesLus.GetValueOrDefault(celex);
        if (acte == null)
        {
            Autoriser(b.Installee);
            try
            {
                acte = await Task.Run(() =>
                {
                    var f = OfficeUE.Trouver(new[] { celex }, Dates.Aujourdhui()).GetValueOrDefault(celex) ?? throw new Erreur("ce numéro n'existe pas, ou l'acte n'a pas de texte français en ligne");
                    var a = OfficeUE.Telecharger(celex, f);
                    if (b.Installee) try { b.Garder(a); } catch { }
                    return a;
                });
            }
            catch (Exception e) when (e is not HorsLigne) { return new Contenu { Titre = r.Titre, Corps = $"Le texte n'a pas pu être téléchargé : {e.Message}.", Lien = page, NomLien = "Ouvrir sur EUR-Lex" }; }
        }
        actesLus[celex] = acte;
        var lien = $"https://eur-lex.europa.eu/legal-content/FR/TXT/?uri=CELEX:{acte.Version}";
        var morceaux = lu.Split('-', StringSplitOptions.RemoveEmptyEntries);
        var numero = acte.Article(lu) != null ? lu : morceaux.FirstOrDefault() ?? lu;
        if (acte.Article(numero) is not { } art)
            return new Contenu { Titre = r.Titre, Corps = $"Cet acte n'a pas d'article {lu}" + (acte.Articles.LastOrDefault() is { } der ? $" : le dernier est l'article {der.Num}." : "."), Lien = lien, NomLien = "Ouvrir sur EUR-Lex" };
        var x = r with { Numero = numero };
        var c = new Contenu { Titre = x.Titre, Corps = art.Texte, Lien = lien, NomLien = "Ouvrir sur EUR-Lex", Trouve = true };
        if (art.Titre.Length > 0) c.Details.Add(art.Titre);
        if (numero != lu && morceaux.Length > 1) c.Details.Add($"Mention du paragraphe {morceaux[1]}");
        if (acte.Abrogation is { } ab)
            c.Details.Add("Acte abrogé" + (acte.AbrogeLe is { } al && Dates.DateLisible(al) is { } dl ? $" le {dl}" : "") + (ab.par.Length == 0 ? "" : $". Remplacé par : {ab.par}"));
        if (acte.Titre.Length > 0) c.Details.Add(acte.Titre);
        c.Details.Add(acte.ConsolideAu is { } ca && Dates.DateLisible(ca) is { } cl
            ? (acte.Abrogation == null ? "Version consolidée au " : "Dernière version avant l'abrogation, consolidée au ") + cl
            : "Texte d'origine : aucune version consolidée en ligne");
        c.Citation = new Citation { Texte = art.Texte, Lien = lien, Numero = numero, Code = r.Code, NomCode = r.NomCode };
        return c;
    }

    private async Task<Contenu> ArticleDeTraite(Reference r, Traite? impose = null)
    {
        if (r.Code is { } code && code.StartsWith("ue:")) return await ArticleDActe(r, code[3..]);
        var t = impose ?? Traite.Trouver(r.Code);
        if (t == null || r.Numero is not { } lu) return new Contenu { Titre = r.Titre, Corps = "Référence incomplète." };
        var morceaux = lu.Split('-', StringSplitOptions.RemoveEmptyEntries);
        var numero = t.Id == "const58" ? lu : morceaux.FirstOrDefault() ?? lu;
        var (lien, nomLien) = t.Page(numero);
        ArticleTraite? a = null;
        DateTime? date = null;
        if (Traite.Integres.TryGetValue(t.Id, out var l))
        {
            if (int.TryParse(numero, out var k) && k >= 1 && k <= l.Length) a = new ArticleTraite { Num = numero, Texte = l[k - 1] };
        }
        else
        {
            var b = BaseTraites.Pour(t.Id);
            if (!b.Contient(t.Id))
            {
                // Local d'abord : le texte ne se télécharge que sur un clic sur « Chercher sur internet ».
                Autoriser(false);
                try { await Task.Run(() => b.Actualiser(true, new() { b.Partie }, _ => { })); }
                catch (Exception e) when (!b.Contient(t.Id)) { return new Contenu { Titre = r.Titre, Corps = $"Le texte n'a pas pu être téléchargé : {e.Message}.", Lien = lien, NomLien = nomLien }; }
                catch { }
            }
            a = b.Article(t.Id, numero);
            date = b.Date;
        }
        if (a == null) return new Contenu { Titre = r.Titre, Corps = $"Ce texte n'a pas d'article {numero} : il s'arrête à l'article {t.Dernier}.", Lien = lien, NomLien = nomLien };
        var x = r with { Numero = numero };
        var c = new Contenu { Titre = x.Titre, Corps = a.Texte, Lien = lien, NomLien = nomLien, Trouve = true };
        if (a.Titre.Length > 0) c.Details.Add(a.Titre);
        if (a.Note.Length > 0) c.Details.Add($"Ancien numéro : {a.Note}");
        if (numero != lu && morceaux.Length > 1) c.Details.Add($"Mention du paragraphe {morceaux[1]}");
        if (t.Id is "tue" or "tfue" or "charte") c.Details.Add("Version consolidée publiée au Journal officiel de l'UE le 7 juin 2016");
        if (t.Id == "const58") c.Details.Add("Texte en vigueur, publié par le Conseil constitutionnel");
        if (date != null) c.ApplicableAu = date;
        c.Citation = new Citation { Texte = a.Texte, Lien = lien, Numero = numero, Code = r.Code, NomCode = t.Nom };
        return c;
    }

    // Décisions des bases locales

    private List<Decision> ArretsLocaux(string numero) =>
        new[] { BaseDecisions.Cassation, BaseDecisions.Inedits }.SelectMany(b => b.Decisions("CASS", numero: numero)).Select(VersDecision).ToList();

    private static Decision VersDecision(DecisionLocale d) => new()
    {
        Id = d.Id, Number = d.Num.Length == 0 ? null : d.Num, Chamber = d.Formation, Decision_date = d.Date, Solution = d.Solution.Length == 0 ? null : d.Solution,
        Summary = d.Resume.Length == 0 ? null : d.Resume, Text = d.Texte, Publication = d.MentionPublication is { } m ? new() { m } : null,
        Themes = d.Themes.Length == 0 ? null : d.Themes.Split('\n').ToList(),
    };

    private Contenu? ArretLocal(Reference r, string pourvoi)
    {
        var l = ArretsLocaux(pourvoi);
        var jour = r.Date != null ? Dates.DateISO(r.Date) : null;
        var d = l.FirstOrDefault(x => x.Decision_date == jour) ?? l.FirstOrDefault(x => x.Summary != null) ?? l.FirstOrDefault();
        return d == null ? null : ContenuDecision(d, r);
    }

    /// <summary>Décision du Conseil constitutionnel ou d'une juridiction administrative.</summary>
    private Contenu DecisionPublique(Reference r)
    {
        var j = r.Juridiction ?? "CE";
        var nom = Reference.Juridictions.GetValueOrDefault(j) ?? j;
        var (b, partie) = BaseDecisions.Pour(j);
        Contenu Echec(string m) => new() { Titre = r.Titre, Corps = m, Lien = RechercheLegifrance(r) };
        if (!b.Parties.Contains(partie))
            return Echec($"Pour lire cette décision dans Oculuris, ouvre les réglages, onglet Textes et sources, coche « {(partie == PartieLocale.Constit ? "Conseil constitutionnel" : partie == PartieLocale.Ce ? "CE et TC" : "CAA")} », puis télécharge.");
        var jour = r.Date != null ? Dates.DateISO(r.Date) : null;
        var remarques = new List<string>();
        bool douteux = false;
        var l = r.Pourvoi != null ? b.Decisions(j, numero: r.Pourvoi) : new();
        if (jour != null && l.Count > 0)
        {
            var memes = l.Where(x => x.Date == jour).ToList();
            if (memes.Count == 0)
            {
                remarques.Add($"Attention : ce numéro correspond à une décision du {Dates.DateLisible(l[0].Date) ?? "?"}");
                douteux = true;
            }
            else l = memes;
        }
        bool parNumero = l.Count > 0;
        if (l.Count == 0 && jour != null)
        {
            l = b.Decisions(j, date: jour);
            if (r.Pourvoi is { } n && l.Count > 0)
            {
                remarques.Add($"Attention : aucune décision n° {n} ; voici celles du même jour");
                douteux = true;
            }
            var bonnes = l.Where(d =>
            {
                var f = Texte.Plie(d.Formation);
                if (r.Ville is { } v && !Texte.Plie(d.NomJuridiction).Contains(Texte.Plie(v))) return false;
                if (r.Formation == "Assemblée") return f.Contains("assemblee");
                if (r.Formation == "Section") return f.StartsWith("section");
                return true;
            }).ToList();
            if (bonnes.Count > 0) l = bonnes;
        }
        if (l.Count == 0)
            return Echec("Décision absente de la base officielle." + (j is "CE" or "TC" ? " Elle ne contient pas toutes les décisions anciennes." : "") + " Vérifie la date et le numéro.");
        string Num(DecisionLocale d) => d.Num.Length == 0 ? d.Id : d.Num;
        string? NumeroCite(DecisionLocale d)
        {
            if (d.Num.Length == 0) return null;
            return parNumero && j != "CC" && BaseDecisions.Numeros(d.Num).Count > 1 ? r.Pourvoi : d.Num.Replace(" ! ", ", ");
        }
        List<Candidat> Candidats(IEnumerable<DecisionLocale> liste) => liste.Select(d =>
        {
            var s = (d.Resume.Length == 0 ? (j == "CC" ? d.Titre : Texte.Tronquer(d.Texte, 400)) : d.Resume).Replace("\n", " ");
            return new Candidat(Num(d), string.Join(", ", new[] { d.Formation, d.MentionPublication ?? "" }.Where(x => x.Length > 0)),
                d.Themes.Length == 0 ? new() : new() { Texte.Tronquer(d.Themes.Replace("\n", " "), 180) }, s.Length > 260 ? s[..260] + "…" : s);
        }).ToList();
        var choisie = l[0];
        if (l.Count > 1 && !parNumero)
        {
            var v = r.Voisinage ?? new() { "", "" };
            var c0 = Contexte.Classer(v[0], v.Count > 1 ? v[1] : "", l.Select(d => (d.Themes + " " + d.Titre, d.Resume, d.Texte)).ToList());
            l = c0.Ordre.Select(i => l[i]).ToList();
            if (ChoixArrets.Lire(r) is { } n && l.FirstOrDefault(d => Num(d) == n) is { } dc)
            {
                choisie = dc;
                remarques.Insert(0, "Décision que tu as choisie pour cette mention");
            }
            else if (c0.Net)
            {
                choisie = l[0];
                remarques.Add($"Retrouvée d'après tes notes ({string.Join(", ", c0.Mots)}) : vérifie que c'est la bonne");
                douteux = true;
            }
            else
            {
                var x = Echec("");
                x.Details = remarques.Concat(new[] { $"Pas de numéro : {l.Count} décisions possibles, les plus proches de tes notes en premier" }).ToList();
                x.Candidats = Candidats(l);
                return x;
            }
        }
        else if (!parNumero) remarques.Add("Retrouvée sans numéro : seule décision correspondante dans la base");
        var dd = choisie;
        string? ville = null;
        if (j == "CAA")
        {
            ville = r.Ville;
            if (ville == null && Regex.Match(dd.NomJuridiction, @"(?<= de )\S+$") is { Success: true } m) ville = CultureInfo.GetCultureInfo("fr-FR").TextInfo.ToTitleCase(m.Value.ToLowerInvariant());
        }
        var c = new Contenu
        {
            Titre = string.Join(", ", new[] { ville != null ? "Cour administrative d'appel de " + ville : nom, dd.Formation.Length == 0 || j == "CC" ? null : dd.Formation, Dates.DateLisible(dd.Date), NumeroCite(dd) is { } nc ? "n° " + nc : null }.Where(x => x != null)),
            Lien = dd.Lien, Trouve = true,
        };
        c.Details = (r.Nom != null ? new List<string> { $"Décision connue sous le nom de {r.Nom}" } : new List<string>()).Concat(remarques).ToList();
        if (j == "CC" && dd.Titre.Length > 0) c.Details.Add(dd.Titre);
        if (dd.MentionPublication is { } mp) c.Details.Add(mp);
        if (dd.Solution.Length > 0) c.Details.Add($"Solution : {dd.Solution}");
        c.Corps = string.Join("\n\n", new[] { dd.Resume.Length == 0 ? (dd.Themes.Length == 0 ? "" : "THÈMES\n" + dd.Themes) : "RÉSUMÉ\n" + dd.Resume, (dd.Resume + dd.Themes).Length == 0 ? dd.Texte : "TEXTE INTÉGRAL\n" + dd.Texte }.Where(x => x.Length > 0));
        if (douteux) c.AVerifier = true;
        if (l.Count > 1 && !parNumero) c.Candidats = Candidats(l.Where(x => x.Id != dd.Id));
        var fp = Texte.Plie(dd.Formation);
        c.Citation = new Citation
        {
            Texte = dd.Resume.Length == 0 && j == "CC" ? dd.Titre : dd.Resume, Lien = dd.Lien, Formation = fp.Contains("assemblee") ? "Assemblée" : fp.StartsWith("section") ? "Section" : null,
            Date = dd.Date, Pourvoi = NumeroCite(dd), Publication = dd.MentionPublication, Juridiction = j, Ville = ville,
        };
        return c;
    }

    /// <summary>Article d'une loi, d'une ordonnance, d'un décret ou de la Constitution : seule la base officielle locale les contient.</summary>
    private async Task<Contenu> ArticleDeLoi(Reference r)
    {
        Contenu Echec(string message, string? lien = null) => new() { Titre = r.Titre, Corps = message, Lien = lien ?? RechercheLegifrance(r) };
        if (r.Nature is not { } nature || r.Numero is not { } numero) return Echec("Référence incomplète.");
        if (nature == "constitution" && !Base.ContientLois) return await ArticleDeTraite(r, Traite.Const58);
        if (!Base.ContientLois)
            return Echec(Base.Installee ? "Ta copie de la base officielle ne contient que les codes. Pour ajouter les lois, ouvre les réglages, onglet Textes et sources, coche « Lois », puis télécharge."
                : "Les lois, ordonnances et décrets demandent la base officielle. Elle se télécharge dans les réglages, onglet Textes et sources.");
        var jour = r.Date != null ? Dates.DateISO(r.Date) : null;
        var remarques = new List<string>();
        bool douteux = false;
        var textes = r.NumTexte != null ? Base.Textes(nature, numero: r.NumTexte) : new();
        if (jour != null && textes.Count > 0 && !textes.Any(t => t.Date == jour))
        {
            remarques.Add("Attention : la date indiquée n'est pas celle de ce texte. Vérifie que c'est le bon");
            douteux = true;
        }
        else if (jour != null && textes.Count > 1) textes = textes.Where(t => t.Date == jour).ToList();
        if (textes.Count == 0 && jour != null)
        {
            textes = Base.Textes(nature, date: jour);
            if (r.NumTexte is { } n && textes.Count > 0)
            {
                remarques.Add($"Attention : le n° {n} est introuvable ; texte retrouvé par sa date");
                douteux = true;
            }
        }
        if (textes.Count == 0) return Echec("Ce texte n'est pas dans la base, qui garde les lois, ordonnances et décrets en vigueur. Il a peut-être été abrogé, ou son numéro a été mal lu.");
        var trouves = textes.Select(t => (t, a: Base.Article(t.Id, numero, Dates.Aujourdhui()))).Where(x => x.a != null).Select(x => (x.t, a: x.a!)).ToList();
        if (trouves.Count == 0)
            return Echec($"Je n'ai pas trouvé d'article {r.NumeroLisible} dans {(textes.Count == 1 ? $"ce texte : {textes[0].Titre}." : "les textes de cette date.")}",
                textes.Count == 1 ? $"https://www.legifrance.gouv.fr/loda/id/{textes[0].Id}" : null);
        var choix = ChoixArrets.Lire(r);
        string Nom(TexteLegi t) => t.Num.Length == 0 ? t.Id : t.Num;
        List<Candidat> Candidats(IEnumerable<(TexteLegi t, ArticleLegi a)> l) => l.Select(x =>
        {
            var s = Nettoyage.Brut(x.a.Texte.Replace("\n", " ")).Replace("\n", " ");
            return new Candidat(Nom(x.t), x.t.Titre, new(), s.Length > 260 ? s[..260] + "…" : s);
        }).ToList();
        var retenu = trouves.Count == 1 ? trouves[0] : trouves.FirstOrDefault(x => Nom(x.t) == choix);
        if (retenu.a != null)
        {
            var c = ContenuBase(retenu.a, r);
            c.Details = remarques.Concat(c.Details).ToList();
            if (douteux) c.AVerifier = true;
            if (trouves.Count > 1)
            {
                c.Details.Insert(0, "Texte que tu as choisi pour cette mention");
                c.Candidats = Candidats(trouves.Where(x => Nom(x.t) != Nom(retenu.t)));
            }
            return c;
        }
        var e = Echec("");
        e.Details = remarques.Concat(new[] { "Plusieurs textes portent cette date : choisis le bon" }).ToList();
        e.Candidats = Candidats(trouves);
        return e;
    }

    /// <summary>Remplit la période, la place parmi les versions et le texte à copier.</summary>
    private static void Dater(Contenu c, VersionArticle v, List<VersionArticle> versions, Reference r)
    {
        var jour = Dates.Aujourdhui();
        var debut = Dates.DateLisible(v.Debut) ?? v.Debut;
        var fin = Dates.DateLisible(v.Fin) ?? v.Fin;
        bool passee = string.CompareOrdinal(v.Fin, jour) <= 0, future = string.CompareOrdinal(v.Debut, jour) > 0;
        c.Periode = passee ? $"Version en vigueur du {debut} au {fin}" : future ? $"Version à venir, le {debut}" : $"Version en vigueur depuis le {debut}";
        c.HorsVigueur = passee || future;
        c.Versions = versions;
        int i = versions.FindIndex(x => x.Id == v.Id);
        c.Indice = i >= 0 ? i : null;
        c.Citation = c.Trouve ? new Citation
        {
            Texte = c.Corps, Lien = c.Lien, Numero = r.NumeroLisible, Code = r.Code, NomCode = r.NomCode,
            Precision = passee ? $"version du {debut} au {fin}" : future ? $"version à venir le {debut}" : null,
        } : null;
    }

    public void Purger()
    {
        reserve.Purger(Reserve.Jours);
        foreach (var kv in cache) if (!Reserve.Valable(kv.Value, Math.Max(Reserve.Jours, 1), DateTime.UtcNow)) cache.TryRemove(kv.Key, out _);
    }

    public async Task TesterPiste()
    {
        jeton = null;
        await JetonPiste();
    }

    private static bool PisteConfigure => Trousseau.Lire("id").Length > 0 && Trousseau.Lire("secret").Length > 0;

    // Articles

    private async Task<Contenu> Article(Reference r)
    {
        Autoriser(CodesLocaux);
        Exception? erreurPiste = null;
        if (PisteConfigure)
        {
            try { return await ArticleLegifrance(r); } catch (Exception e) { erreurPiste = e; }
        }
        if (r.Ancien == true)
            return new Contenu { Titre = r.Titre, Details = new() { "Ancienne version" }, Corps = "L'ancienne rédaction n'est pas disponible dans la base ouverte, qui ne contient que le droit en vigueur.", Lien = RechercheLegifrance(r) };
        var c = await ArticleOuvert(r);
        if (erreurPiste != null)
        {
            c.Repli = true;
            c.Details.Add($"Légifrance (PISTE) n'a pas répondu : {erreurPiste.Message}");
        }
        return c;
    }

    private async Task<Contenu> ArticleOuvert(Reference r)
    {
        var introuvable = new Contenu { Titre = r.Titre, Corps = "Je n'ai pas trouvé cet article. Vérifie le numéro, ou cherche-le sur Légifrance.", Lien = RechercheLegifrance(r) };
        if (r.Code is not { } code || r.Numero is not { } numero || !jeux.TryGetValue(code, out var jeu)) return introuvable;
        var propre = new string(numero.Where(ch => char.IsLetterOrDigit(ch) || "-* ".Contains(ch)).ToArray());
        var filtre = $"\"num\"='{propre}'";
        if (propre == "1") filtre += " OR \"num\"='1er'";
        var articles = await Filtrer<ArticleEnLigne>($"louisbrulenaudet/{jeu}", "default", filtre, 20);
        var enVigueur = articles.Where(a => (a.Etat ?? "").StartsWith("VIGUEUR")).ToList();
        var a = (enVigueur.Count == 0 ? articles : enVigueur).OrderBy(x => x.DateDebut ?? 0).LastOrDefault();
        if (a == null) return introuvable;
        var c = ContenuArticle(a, r);
        c.ApplicableAu = await DateDuJeu(jeu);
        if (a.VersionPrecedente != null) c.Details.Add("Versions antérieures : télécharge la base officielle dans les réglages");
        return c;
    }

    private async Task<DateTime?> DateDuJeu(string jeu)
    {
        if (datesJeux.TryGetValue(jeu, out var d)) return d;
        try
        {
            var o = JsonNode.Parse(await Envoyer(new HttpRequestMessage(HttpMethod.Get, $"https://huggingface.co/api/datasets/louisbrulenaudet/{jeu}"), 8));
            var iso = o?["lastModified"]?.GetValue<string>();
            if (iso == null || iso.Length < 19 || !DateTime.TryParse(iso[..19] + "Z", CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var date)) return null;
            datesJeux[jeu] = date;
            return date;
        }
        catch { return null; }
    }

    private sealed class ArticleEnLigne
    {
        public string? Id { get; set; }
        public string? Num { get; set; }
        public string? Texte { get; set; }
        public string? TexteHtml { get; set; }
        public string? Etat { get; set; }
        public double? DateDebut { get; set; }
        public string? VersionPrecedente { get; set; }
        public List<VersionEnLigne>? ArticleVersions { get; set; }
    }
    private sealed class VersionEnLigne
    {
        public string? Id { get; set; }
        public double? DateDebut { get; set; }
        public double? DateFin { get; set; }
    }

    private static Contenu ContenuArticle(ArticleEnLigne a, Reference r)
    {
        var details = new List<string>();
        var periode = a.DateDebut is { } dd ? "Version en vigueur depuis le " + (Dates.DateLisible(Dates.JourISO(dd)) ?? "?") : null;
        bool abroge = (a.Etat ?? "").StartsWith("ABROGE");
        if (abroge) details.Add("Article abrogé");
        var corps = Tableaux.Texte(a.TexteHtml ?? a.Texte ?? "");
        string? lienArticle = a.Id != null ? $"https://www.legifrance.gouv.fr/codes/article_lc/{a.Id}" : null;
        return new Contenu
        {
            Titre = r.Titre, Details = details, Corps = corps.Length == 0 ? "Texte vide dans la base." : corps, Lien = lienArticle ?? RechercheLegifrance(r), Trouve = corps.Length > 0,
            Citation = corps.Length == 0 ? null : new Citation { Texte = corps, Lien = lienArticle, Numero = r.NumeroLisible, Code = r.Code, NomCode = r.NomCode, Precision = r.Ancien == true ? "ancienne version" : null },
            Periode = abroge ? null : periode,
        };
    }

    private async Task<Contenu> ArticleLegifrance(Reference r)
    {
        if (r.Numero is not { } numero || r.NomCode is not { } nom) throw new Erreur("référence incomplète");
        var date = DateTime.UtcNow;
        if (r.Ancien == true)
        {
            if (r.Code != "civ") throw new Erreur("date de l'ancienne version inconnue");
            date = new DateTime(2016, 9, 30, 0, 0, 0, DateTimeKind.Utc);
        }
        var recherche = new JsonObject
        {
            ["fond"] = "CODE_DATE",
            ["recherche"] = new JsonObject
            {
                ["champs"] = new JsonArray(new JsonObject { ["typeChamp"] = "NUM_ARTICLE", ["operateur"] = "ET", ["criteres"] = new JsonArray(new JsonObject { ["typeRecherche"] = "EXACTE", ["valeur"] = numero, ["operateur"] = "ET" }) }),
                ["filtres"] = new JsonArray(new JsonObject { ["facette"] = "NOM_CODE", ["valeurs"] = new JsonArray(nom) }, new JsonObject { ["facette"] = "DATE_VERSION", ["singleDate"] = new DateTimeOffset(date).ToUnixTimeMilliseconds() }),
                ["pageNumber"] = 1, ["pageSize"] = 10, ["operateur"] = "ET", ["sort"] = "PERTINENCE", ["typePagination"] = "ARTICLE",
            },
        };
        var trouve = JsonNode.Parse(await Legifrance("search", recherche));
        string? ident = null;
        foreach (var resultat in trouve?["results"]?.AsArray() ?? new JsonArray())
            foreach (var section in resultat?["sections"]?.AsArray() ?? new JsonArray())
                foreach (var x in section?["extracts"]?.AsArray() ?? new JsonArray())
                {
                    if (ident != null) break;
                    var n = (x?["num"]?.GetValue<string>() ?? "").Replace(". ", "");
                    if (n == numero) ident = x?["id"]?.GetValue<string>();
                }
        if (ident == null) throw new Erreur("article introuvable");
        var a = await ArticlePiste(ident);
        var c = ContenuArticle(a, r);
        var versions = (a.ArticleVersions ?? new()).Where(v => v.Id != null && v.DateDebut != null)
            .Select(v => new VersionArticle(v.Id!, Dates.JourISO(v.DateDebut!.Value), v.DateFin is { } f ? Dates.JourISO(f) : "2999-01-01"))
            .Where(v => string.CompareOrdinal(v.Debut, v.Fin) < 0).OrderBy(v => v.Debut, StringComparer.Ordinal).ToList();
        if (r.Ancien != true && versions.FirstOrDefault(v => v.Id == ident) is { } ve) Dater(c, ve, versions, r);
        if (r.Ancien == true) c.Details = new() { "Rédaction antérieure au 1er octobre 2016" }; else c.ApplicableAu = DateTime.UtcNow;
        return c;
    }

    private async Task<ArticleEnLigne> ArticlePiste(string id)
    {
        var o = JsonNode.Parse(await Legifrance("consult/getArticle", new JsonObject { ["id"] = id }));
        return o?["article"]?.Deserialize<ArticleEnLigne>(Json.Options) ?? throw new Erreur("réponse vide");
    }

    // Arrêts

    private sealed class Decision
    {
        public string Id { get; set; } = "";
        public string? Number { get; set; }
        public string? Chamber { get; set; }
        [JsonPropertyName("decision_date")] public string? Decision_date { get; set; }
        public string? Solution { get; set; }
        public string? Summary { get; set; }
        public string? Text { get; set; }
        public List<string>? Publication { get; set; }
        [JsonConverter(typeof(Souple))] public List<string>? Themes { get; set; }

        public string? NumeroVrai => Number != null && Number.Any(char.IsDigit) ? Number : null;

        public string MentionPublication
        {
            get
            {
                var codes = new Dictionary<string, string> { ["b"] = "Publié au Bulletin", ["r"] = "Publié au Rapport", ["l"] = "Publié aux Lettres de chambre", ["c"] = "Communiqué", ["n"] = "Non publié" };
                var m = (Publication ?? new()).Where(x => x.Length > 0).Select(x => codes.GetValueOrDefault(x.ToLowerInvariant()) ?? x).ToList();
                return m.Count == 0 ? "Publication non renseignée" : string.Join(", ", m);
            }
        }
    }

    /// <summary>Liste de textes, quelle que soit la forme choisie par la source.</summary>
    private sealed class Souple : JsonConverter<List<string>?>
    {
        public override List<string>? Read(ref Utf8JsonReader r, Type t, JsonSerializerOptions o)
        {
            if (r.TokenType == JsonTokenType.String) return new() { r.GetString() ?? "" };
            if (r.TokenType == JsonTokenType.StartArray)
            {
                var l = new List<string>();
                while (r.Read() && r.TokenType != JsonTokenType.EndArray)
                {
                    if (r.TokenType == JsonTokenType.String) l.Add(r.GetString() ?? "");
                    else r.Skip();
                }
                return l;
            }
            r.Skip();
            return new();
        }
        public override void Write(Utf8JsonWriter w, List<string>? v, JsonSerializerOptions o) => JsonSerializer.Serialize(w, v);
    }

    private async Task<Contenu> Arret(Reference r)
    {
        Autoriser(CassationLocale);
        Exception? erreurPiste = null;
        if (PisteConfigure)
        {
            try { return await ArretJudilibre(r); } catch (Exception e) { erreurPiste = e; }
        }
        var c = await ArretOuvert(r);
        if (erreurPiste != null)
        {
            c.Repli = true;
            c.Details.Add($"Judilibre (PISTE) n'a pas répondu : {erreurPiste.Message}");
        }
        return c;
    }

    /// <summary>Copie ouverte de Judilibre sur Hugging Face (antoinejeannot/jurisprudence).</summary>
    private async Task<Contenu> ArretOuvert(Reference r)
    {
        var jour = r.Date != null ? Dates.DateISO(r.Date) : null;
        List<Decision> trouves;
        if (r.Pourvoi is { } p0)
        {
            var p = new string(p0.Where(c => char.IsDigit(c) || c is '-' or '.').ToArray());
            string fin = p.Length > 6 ? p[^6..] : p, debut = p.Length > 5 ? p[..5] : p;
            // Une seule demande : le numéro exact, ou, ce jour-là, un numéro mal lu au début ou à la fin.
            // Pas de parenthèses autour du OU : le serveur les refuse.
            var filtre = $"\"number\"='{p}'" + (jour == null ? ""
                : $" OR \"decision_date\"='{jour}' AND \"number\" LIKE '%-{fin}' OR \"decision_date\"='{jour}' AND \"number\" LIKE '{debut}%'");
            var l = await Filtrer<Decision>("antoinejeannot/jurisprudence", "cour_de_cassation", filtre, 40);
            var exacts = l.Where(d => d.Number == p).ToList();
            var parFin = l.Where(d => d.Number?.EndsWith("-" + fin) == true).ToList();
            var parDebut = l.Where(d => d.Number?.StartsWith(debut) == true).ToList();
            trouves = exacts.Count > 0 ? exacts : parFin.Count == 1 ? parFin : parDebut.Count == 1 ? parDebut : new();
        }
        else if (FiltreJour(r) is { } f) trouves = await Filtrer<Decision>("antoinejeannot/jurisprudence", "cour_de_cassation", f, 2);
        else throw new Erreur("référence incomplète");
        if (r.Pourvoi != null)
            trouves = trouves.OrderByDescending(d => d.Decision_date != null && Texte.Tronquer(d.Decision_date, 10) == jour ? 1 : 0)
                .ThenByDescending(d => string.IsNullOrEmpty(d.Summary) ? 0 : 1).ThenByDescending(d => d.Decision_date ?? "", StringComparer.Ordinal).ToList();
        if (trouves.Count == 0 || (trouves.Count != 1 && r.Pourvoi == null))
        {
            if (trouves.Count == 0 && jour != null && string.CompareOrdinal(jour, "1960") < 0)
                return new Contenu { Titre = r.Titre, Corps = "Cet arrêt est trop ancien : les bases officielles ne contiennent presque rien d'avant 1960. Son texte se trouve surtout dans les recueils et sur des sites de cours.", Lien = RechercheWeb(r), NomLien = "Chercher sur Google" };
            return new Contenu
            {
                Titre = r.Titre,
                Corps = trouves.Count == 0 ? "Arrêt absent de la base ouverte, qui s'arrête à mars 2025. " + (CassationLocale ? "" : "Pour les arrêts récents, coche la Cour de cassation dans les réglages, onglet Textes et sources. ") + "La planète, en haut à droite, le cherche sur Google."
                    : "Plusieurs arrêts ont été rendus ce jour-là par cette formation. Ajoute le numéro de pourvoi, ou choisis sur Judilibre.",
                Lien = trouves.Count == 0 ? RechercheWeb(r) : RechercheJudilibre(r), NomLien = trouves.Count == 0 ? "Chercher sur Google" : "Chercher sur Judilibre",
            };
        }
        return ContenuDecision(trouves[0], r);
    }

    private static Contenu ContenuDecision(Decision d, Reference r)
    {
        var autre = Formation.Contredite(r.Formation, d.Chamber);
        var morceaux = new[] { "Cour de cassation", autre ?? r.Formation ?? d.Chamber, r.Date ?? (d.Decision_date != null ? Dates.DateLisible(d.Decision_date) : null), (d.NumeroVrai ?? r.Pourvoi) is { } n ? "n° " + n : null };
        var c = new Contenu
        {
            Titre = string.Join(", ", morceaux.Where(x => x != null)),
            Lien = d.Id.StartsWith("JURITEXT") ? $"https://www.legifrance.gouv.fr/juri/id/{d.Id}" : $"https://www.courdecassation.fr/decision/{d.Id}",
            NomLien = d.Id.StartsWith("JURITEXT") ? "Ouvrir sur Légifrance" : "Ouvrir sur Judilibre",
        };
        if (autre != null && Formation.Normaliser(r.Formation) is { } lue)
        {
            c.Details.Add($"Attention : cet arrêt a été rendu par {Formation.AvecArticle(autre)}, et non par {Formation.AvecArticle(lue)}");
            c.AVerifier = true;
        }
        if (r.Date != null && Dates.DateISO(r.Date) is { } jour && d.Decision_date != null && Texte.Tronquer(d.Decision_date, 10) is var vrai && jour != vrai)
        {
            c.Details.Add($"Attention : ce pourvoi correspond à un arrêt du {string.Join("/", vrai.Split('-').Reverse())}");
            c.AVerifier = true;
        }
        if (r.Pourvoi is { } p && d.Number is { } num && !num.Split(' ').Any(x => new string(x.Where(char.IsDigit).ToArray()) == new string(p.Where(char.IsDigit).ToArray())))
        {
            c.Details.Add($"Attention : aucun arrêt n° {p} ; voici celui du même jour au numéro le plus proche");
            c.AVerifier = true;
        }
        if (r.Nom != null) c.Details.Insert(0, $"Arrêt connu sous le nom de {r.Nom}");
        c.Details.Add(d.MentionPublication);
        if (d.Solution != null) c.Details.Add($"Solution : {d.Solution}");
        var sommaire = Nettoyage.Brut(d.Summary ?? "");
        c.Corps = (sommaire.Length == 0 ? "" : $"SOMMAIRE\n{sommaire}\n\nTEXTE INTÉGRAL\n") + Nettoyage.Brut(d.Text ?? "");
        c.Trouve = c.Corps.Length > 0;
        c.Citation = new Citation { Texte = sommaire, Lien = c.Lien, Formation = d.Chamber ?? r.Formation, Date = d.Decision_date, Pourvoi = d.NumeroVrai ?? r.Pourvoi, Publication = d.Publication == null ? null : d.MentionPublication };
        return c;
    }

    /// <summary>Retrouve l'arrêt par sa date et sa chambre, puis départage avec le texte des notes.</summary>
    private async Task<Contenu> ArretSansNumero(Reference r)
    {
        if (ChoixArrets.Lire(r) is { } n0)
        {
            var c0 = (await Chercher(Preciser(r, n0))).Copie();
            c0.Details.Insert(0, "Arrêt que tu as choisi pour cette mention");
            try { c0.Candidats = (await ArretsPossibles(r)).Arrets.Select(CandidatDe).Where(x => x.Numero != n0).ToList(); } catch { c0.Candidats = null; }
            return c0;
        }
        var p = await ArretsPossibles(r);
        var arrets = p.Arrets;
        bool elargie = p.Elargie;
        if (elargie && !p.Confirme && PisteConfigure)
        {
            try { var cj = await ArretJudilibre(r); if (cj.Trouve) return cj; } catch { }
        }
        if (arrets.Count == 0)
        {
            var c = await Arret(r);
            if (!c.Trouve && r.Formation != null) c.Details.Add("Cherché aussi dans les autres formations, à la même date");
            return c;
        }
        var absent = Formation.Normaliser(r.Formation) is { } fn ? $"Aucun arrêt trouvé pour {Formation.AvecArticle(fn)} ce jour-là" : "Aucun arrêt trouvé pour cette formation ce jour-là";
        if ((arrets.Count == 1 || p.Net) && r.JugeInconnu == true && arrets[0].Number is { } nce && NumeroDuCE(nce))
        {
            var trouve = DecisionPublique(Preciser(r, nce));
            trouve.Details.Insert(0, p.Net ? $"Retrouvé d'après tes notes ({string.Join(", ", p.Mots)}) : vérifie que c'est le bon" : "Retrouvé sans numéro : seul arrêt de cette date dans la base");
            trouve.AVerifier = true;
            trouve.Candidats = arrets.Skip(1).Take(40).Select(CandidatDe).ToList();
            return trouve;
        }
        if (arrets.Count == 1 || p.Net)
        {
            var trouve = ContenuDecision(arrets[0], r);
            trouve.Details.Insert(0, arrets.Count == 1 && elargie ? "Retrouvé sans numéro : seul arrêt de cette date dans la base"
                : arrets.Count == 1 ? $"Retrouvé sans numéro : seul arrêt correspondant à cette date{(r.Formation == null ? "" : " et cette chambre")} dans la base"
                : $"Retrouvé d'après tes notes ({string.Join(", ", p.Mots)}) : vérifie que c'est le bon");
            trouve.AVerifier = arrets.Count > 1 || elargie;
            trouve.Candidats = arrets.Skip(1).Take(40).Select(CandidatDe).ToList();
            return trouve;
        }
        return new Contenu
        {
            Titre = r.Titre,
            Details = new() { elargie ? $"{absent} : voici les {arrets.Count} arrêts des autres formations, les plus proches de tes notes en premier"
                : (r.JugeInconnu == true ? "Ni juridiction ni numéro" : "Pas de numéro de pourvoi") + $" : {arrets.Count} arrêts possibles, les plus proches de tes notes en premier" },
            Lien = RechercheJudilibre(r), NomLien = "Chercher sur Judilibre", Candidats = arrets.Take(40).Select(CandidatDe).ToList(),
        };
    }

    /// <summary>La mention, une fois son numéro connu.</summary>
    private static Reference Preciser(Reference r, string numero)
    {
        var p = r with { Pourvoi = numero };
        if (r.JugeInconnu == true)
        {
            p = p with { JugeInconnu = null };
            if (NumeroDuCE(numero)) p = p with { Juridiction = "CE" };
        }
        return p;
    }
    private static bool NumeroDuCE(string n) => Regex.IsMatch(n, "^[0-9]{4,6}( |$)");

    private sealed class Possibles
    {
        public List<Decision> Arrets = new();
        public bool Elargie, Net;
        public List<string> Mots = new();
        public bool Confirme => Arrets.Count == 1 ? Mots.Count >= 2 : Net;
    }

    private static Possibles Classer(List<Decision> l, Reference r, bool elargie)
    {
        if (l.Count == 0) return new Possibles();
        var v = r.Voisinage ?? new() { "", "" };
        var c = Contexte.Classer(v[0], v.Count > 1 ? v[1] : "", l.Select(d => (string.Join(" ", d.Themes ?? new()), d.Summary ?? "", d.Text ?? "")).ToList());
        return new Possibles { Arrets = c.Ordre.Select(i => l[i]).ToList(), Elargie = elargie, Net = c.Net, Mots = c.Mots };
    }

    /// <summary>La base de ce PC d'abord, toutes formations comprises ; internet ensuite.</summary>
    private async Task<Possibles> ArretsPossibles(Reference r)
    {
        var toutes = r with { Formation = null };
        var jour = r.Date != null ? Dates.DateISO(r.Date) : null;
        var administratifs = r.JugeInconnu == true && jour != null ? BaseDecisions.Pour("CE").b.Decisions("CE", date: jour).Select(VersDecision).ToList() : new();
        var exacts = Classer(ArretsDeLaBase(r).Concat(administratifs).ToList(), r, false);
        if (r.JugeInconnu == true && exacts.Arrets.Count > 0) return exacts;
        if (exacts.Confirme || exacts.Arrets.Any(a => a.Summary != null)) return exacts;
        var autres = r.Formation == null ? new Possibles() : Classer(ArretsDeLaBase(toutes), r, true);
        if (autres.Confirme) return autres;
        if (exacts.Arrets.Count > 0) return exacts;
        bool rapide = autres.Arrets.Count > 0;
        if (rapide && BaseDecisions.Inedits.Installee) return autres;
        try
        {
            var l = await ArretsEnLigne(r, rapide);
            if (l.Count > 0) return Classer(l, r, false);
        }
        catch { if (!rapide) throw; }
        if (rapide) return autres;
        if (r.Formation == null) return new Possibles();
        return Classer(await ArretsEnLigne(toutes), r, true);
    }

    private readonly ConcurrentDictionary<string, List<Decision>> joursEnLigne = new();

    private List<Decision> ArretsDeLaBase(Reference r)
    {
        if (r.Date == null || Dates.DateISO(r.Date) is not { } jour) return new();
        var v = r.Voisinage ?? new() { "", "" };
        foreach (var b in new[] { BaseDecisions.Cassation, BaseDecisions.Inedits })
        {
            var (l, complet) = b.ArretsDuJour(jour, r.Formation, v[0], v.Count > 1 ? v[1] : "");
            if (l.Count > 0 && (complet || r.Formation != null)) return l.Select(VersDecision).ToList();
        }
        return new();
    }

    private async Task<List<Decision>> ArretsEnLigne(Reference r, bool rapide = false)
    {
        if (joursEnLigne.TryGetValue(r.Cle, out var j)) return j;
        Autoriser(CassationLocale);
        if (FiltreJour(r) is not { } b) return new();
        var l = rapide ? new List<Decision>() : await Filtrer<Decision>("antoinejeannot/jurisprudence", "cour_de_cassation", b + " AND \"summary\" IS NOT NULL", 60);
        l.RemoveAll(d => (d.Summary ?? "").Trim().Length == 0);
        if (l.Count == 0) l = await Filtrer<Decision>("antoinejeannot/jurisprudence", "cour_de_cassation", b, 60, rapide);
        l.RemoveAll(d => d.Number == null);
        joursEnLigne[r.Cle] = l;
        return l;
    }

    private static Candidat CandidatDe(Decision d)
    {
        bool ce = NumeroDuCE(d.Number ?? "");
        var s = Nettoyage.Brut(d.Summary ?? (ce ? Texte.Tronquer(d.Text ?? "", 400) : "")).Replace("\n", " ");
        return new Candidat(d.Number ?? "", string.Join(", ", new[] { ce ? "Conseil d'État" : null, ce ? d.Chamber : Formation.Normaliser(d.Chamber) ?? d.Chamber, d.MentionPublication }.Where(x => x != null)),
            d.Themes ?? new(), s.Length > 260 ? s[..260] + "…" : s);
    }

    private static string? FiltreJour(Reference r)
    {
        if (r.Date == null || Dates.DateISO(r.Date) is not { } jour) return null;
        var mots = new Dictionary<string, string>
        {
            ["1re chambre civile"] = "Première%civile", ["2e chambre civile"] = "Deuxi%civile", ["3e chambre civile"] = "Troisi%civile",
            ["Chambre civile"] = "%civile", ["Chambre commerciale"] = "%commerciale%", ["Chambre sociale"] = "%sociale%",
            ["Chambre criminelle"] = "%criminelle%", ["Assemblée plénière"] = "Assemblée%", ["Chambre mixte"] = "%mixte%", ["Chambres réunies"] = "%unies%",
        };
        return $"\"decision_date\"='{jour}' AND \"chamber\" LIKE '{mots.GetValueOrDefault(r.Formation ?? "") ?? "%"}'";
    }

    private async Task<Contenu> ArretJudilibre(Reference r)
    {
        Autoriser(CassationLocale);
        var q = new List<(string, string)> { ("jurisdiction", "cc"), ("page_size", "10") };
        if (r.Pourvoi is { } p) q.Add(("query", p));
        else if (r.Date != null && Dates.DateISO(r.Date) is { } jour)
        {
            q.AddRange(new[] { ("query", "cassation"), ("date_start", jour), ("date_end", jour) });
            if (Chambre(r.Formation) is { } ch) q.Add(("chamber", ch));
        }
        var url = "https://api.piste.gouv.fr/cassation/judilibre/v1.0/search?" + string.Join("&", q.Select(x => x.Item1 + "=" + Uri.EscapeDataString(x.Item2)));
        var reponse = JsonNode.Parse(await Judilibre(url));
        var trouves = reponse?["results"]?.Deserialize<List<Decision>>(Json.Options) ?? new();
        if (r.Pourvoi is { } p2)
        {
            var chiffres = new string(p2.Where(char.IsDigit).ToArray());
            trouves = trouves.Where(d => new string((d.Number ?? "").Where(char.IsDigit).ToArray()) == chiffres).ToList();
        }
        if (trouves.Count == 0 || (trouves.Count != 1 && r.Pourvoi == null)) throw new Erreur("pas de résultat unique");
        var v = $"https://api.piste.gouv.fr/cassation/judilibre/v1.0/decision?id={Uri.EscapeDataString(trouves[0].Id)}&resolve_references=true";
        return ContenuDecision(JsonSerializer.Deserialize<Decision>(await Judilibre(v), Json.Options) ?? throw new Erreur("réponse vide"), r);
    }

    private sealed class Rangs<T> { public List<Rang<T>> Rows { get; set; } = new(); }
    private sealed class Rang<T> { public T? Row { get; set; } }

    /// <summary>Interroge un jeu de données ouvert. Le serveur se réveille parfois lentement : on insiste un peu.</summary>
    private async Task<List<T>> Filtrer<T>(string jeu, string partie, string filtre, int nombre, bool rapide = false)
    {
        var url = "https://datasets-server.huggingface.co/filter?" + string.Join("&", new[] { ("dataset", jeu), ("config", partie), ("split", "train"), ("where", filtre), ("length", nombre.ToString()) }
            .Select(x => x.Item1 + "=" + Uri.EscapeDataString(x.Item2)));
        // Un serveur qui se réveille (503, délai dépassé) se retente jusqu'à l'échéance de la recherche.
        var limite = echeance.Value ?? DateTime.UtcNow.AddSeconds(DelaiEnLigne);
        while (true)
        {
            var reste = (limite - DateTime.UtcNow).TotalSeconds;
            if (reste < 1) throw new Erreur($"Hugging Face n'a pas répondu en {DelaiEnLigne} secondes. Son serveur se réveille peut-être : réessaie dans un instant");
            try
            {
                var d = await Envoyer(new HttpRequestMessage(HttpMethod.Get, url), (int)Math.Ceiling(Math.Min(rapide ? 6 : DelaiEnLigne, reste)));
                return JsonSerializer.Deserialize<Rangs<T>>(d, Json.Options)?.Rows.Where(x => x.Row != null).Select(x => x.Row!).ToList() ?? new();
            }
            // Une demande refusée (4xx, sauf « trop de demandes ») ne réussira pas mieux en la répétant.
            catch (Exception e) when (!rapide && e is not JsonException && !(e.Data["statut"] is int s && s is >= 400 and < 500 && s != 429))
            {
                if ((limite - DateTime.UtcNow).TotalSeconds > 2.5) await Task.Delay(1500);
            }
        }
    }

    private static string? Chambre(string? f) => f switch
    {
        "1re chambre civile" => "civ1", "2e chambre civile" => "civ2", "3e chambre civile" => "civ3", "Chambre commerciale" => "comm",
        "Chambre sociale" => "soc", "Chambre criminelle" => "cr", "Assemblée plénière" => "pl", "Chambre mixte" => "mi", _ => null,
    };

    // Réseau

    private async Task<string> JetonPiste()
    {
        await verrouJeton.WaitAsync();
        try
        {
            if (jeton is { } j && j.expire > DateTime.UtcNow) return j.valeur;
            var q = new HttpRequestMessage(HttpMethod.Post, "https://oauth.piste.gouv.fr/api/oauth/token")
            {
                Content = new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["grant_type"] = "client_credentials", ["scope"] = "openid", ["client_id"] = Trousseau.Lire("id"), ["client_secret"] = Trousseau.Lire("secret"),
                }),
            };
            var r = JsonNode.Parse(await Envoyer(q, 20));
            var valeur = r?["access_token"]?.GetValue<string>() ?? throw new Erreur("réponse vide");
            double duree = r?["expires_in"] is JsonValue v && v.TryGetValue(out double x) ? x : 600;
            jeton = (valeur, DateTime.UtcNow.AddSeconds(duree - 60));
            return valeur;
        }
        finally { verrouJeton.Release(); }
    }

    private async Task<string> Legifrance(string chemin, JsonObject corps)
    {
        var q = new HttpRequestMessage(HttpMethod.Post, $"https://api.piste.gouv.fr/dila/legifrance/lf-engine-app/{chemin}")
        {
            Content = new StringContent(corps.ToJsonString(), Encoding.UTF8, "application/json"),
        };
        q.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        q.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await JetonPiste());
        return await Envoyer(q, 25);
    }

    private async Task<string> Judilibre(string url)
    {
        var q = new HttpRequestMessage(HttpMethod.Get, url);
        q.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        q.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await JetonPiste());
        return await Envoyer(q, 25);
    }

    private static async Task<string> Envoyer(HttpRequestMessage q, int secondes)
    {
        using (q)
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(secondes));
            using var r = await Reseau.Client.SendAsync(q, cts.Token);
            if (!r.IsSuccessStatusCode)
            {
                var e = new Erreur(Reseau.Statut((int)r.StatusCode));
                e.Data["statut"] = (int)r.StatusCode;
                throw e;
            }
            return await r.Content.ReadAsStringAsync(cts.Token);
        }
    }

    // Liens

    public static string RechercheLegifrance(Reference r) =>
        "https://www.legifrance.gouv.fr/search/all?" + string.Join("&", new[] { ("tab_selection", "all"), ("searchField", "ALL"),
            ("query", r.EstArticle ? $"article {r.NumeroLisible} {r.NomCode ?? ""}" : r.Pourvoi ?? r.Titre), ("page", "1"), ("init", "true") }
            .Select(x => x.Item1 + "=" + Uri.EscapeDataString(x.Item2)));

    public static string RechercheWeb(Reference r) =>
        "https://www.google.com/search?q=" + Uri.EscapeDataString("arrêt " + (r.Nom != null ? r.Nom + " " : "") + r.Titre.Replace(",", ""));

    public static string RechercheJudilibre(Reference r)
    {
        var u = "https://www.courdecassation.fr/recherche-judilibre?search_api_fulltext=" + Uri.EscapeDataString(r.Pourvoi ?? "");
        if (r.Date != null && Dates.DateISO(r.Date) is { } jour) u += $"&date_du={jour}&date_au={jour}";
        return u;
    }
}
