using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows;
using Microsoft.ClearScript.V8;

namespace Oculuris;

/// <summary>Une mention lue à l'écran ou saisie : article, groupe d'articles ou décision. Mêmes champs que detecteur.js.</summary>
public sealed record Reference
{
    public string Type { get; set; } = "article";
    public int Debut { get; set; }
    public int Fin { get; set; }
    public int Ancre { get; set; }
    public string Extrait { get; set; } = "";
    public string? Numero { get; set; }
    public string? Code { get; set; }
    public string? NomCode { get; set; }
    public int? Alinea { get; set; }
    public bool? Ancien { get; set; }
    public bool? EtSuivants { get; set; }
    /// <summary>« 1844 » dans « articles 1833 à 1844 ».</summary>
    public string? Jusqua { get; set; }
    /// <summary>Chapitre ou titre entier, ouvert depuis un de ses articles : sa place dans le plan du code, et son nom.</summary>
    public string? Section { get; set; }
    public string? NomSection { get; set; }
    public bool? CodeSuppose { get; set; }
    public string? Formation { get; set; }
    public string? Date { get; set; }
    public string? Pourvoi { get; set; }
    /// <summary>« CE », « TC », « CAA », « CC », « CJUE », « TUE » ou « CEDH » ; rien pour la Cour de cassation.</summary>
    public string? Juridiction { get; set; }
    public bool? JugeInconnu { get; set; }
    public string? Ville { get; set; }
    public string? Nature { get; set; }
    public string? NumTexte { get; set; }
    public string? Version { get; set; }
    public string? Nom { get; set; }
    /// <summary>« Couderc c. France », lu à côté d'un arrêt européen.</summary>
    public string? Parties { get; set; }
    public string? Contexte { get; set; }
    public List<string>? Voisinage { get; set; }

    [JsonIgnore] public bool EstArticle => Type == "article";
    [JsonIgnore] public bool EstGroupe => EstArticle && (Jusqua != null || EtSuivants == true || Section != null);

    /// <summary>« L225-38 » devient « L. 225-38 ».</summary>
    [JsonIgnore] public string NumeroLisible => Lisible(Numero);
    [JsonIgnore] public string FinLisible => Lisible(Jusqua);
    public static string Lisible(string? numero)
    {
        if (numero == null) return "";
        int i = numero.IndexOfAny("0123456789*".ToCharArray());
        if (i <= 0) return numero;
        return numero[..i] + ". " + numero[i..];
    }

    /// <summary>Le Préambule de 1946 se cite par alinéa.</summary>
    [JsonIgnore] public string Mot => Code == "traite:preambule46" ? "Alinéa" : "Article";

    public static readonly Dictionary<string, string> Juridictions = new()
    {
        ["CE"] = "Conseil d'État", ["TC"] = "Tribunal des conflits", ["CAA"] = "Cour administrative d'appel", ["CC"] = "Conseil constitutionnel",
        ["CJUE"] = "Cour de justice de l'Union européenne", ["TUE"] = "Tribunal de l'Union européenne", ["CEDH"] = "Cour européenne des droits de l'homme",
    };
    /// <summary>Arrêt de la Cour de justice ou du Tribunal de l'Union : ses affaires se citent « aff. C-279/13 ».</summary>
    [JsonIgnore] public bool EstUnion => Juridiction is "CJUE" or "TUE";
    [JsonIgnore] public bool EstEuropeen => Juridiction is "CJUE" or "TUE" or "CEDH";

    [JsonIgnore]
    public string Titre
    {
        get
        {
            string Du() => NomCode != null ? ", " + NomCode : "";
            if (Code == "traite:preambule46" && Jusqua == "18" && Numero == "1") return NomCode ?? "";
            if (Code == "traite:preambule46") return $"Alinéa {NumeroLisible}, {NomCode ?? ""}";
            if (NomSection != null) return NomSection + Du();
            if (EstGroupe) return $"Articles {NumeroLisible} " + (Jusqua == null ? "et suivants" : "à " + FinLisible) + Du();
            if (EstArticle) return $"Article {NumeroLisible}" + Du();
            if (JugeInconnu == true && Date != null) return "Arrêt du " + Date;
            var ou = Ville != null ? "Cour administrative d'appel de " + Ville : Juridictions.GetValueOrDefault(Juridiction ?? "") ?? "Cour de cassation";
            var morceaux = new List<string> { ou };
            if (Formation != null) morceaux.Add(Formation);
            if (Date != null) morceaux.Add(Date);
            if (Pourvoi != null) morceaux.Add((EstUnion ? "aff. " : "n° ") + Pourvoi);
            return string.Join(", ", morceaux);
        }
    }

    [JsonIgnore]
    public string Cle => string.Join("|", new[] { Type, Juridiction, Ville, Code, Numero, Jusqua != null ? "à " + Jusqua : null, EtSuivants == true ? "suivants" : null,
        Formation, Date, Pourvoi, Parties, Ancien == true ? "ancien" : null, Version, Section }.Where(x => x != null));

    public Reference Copie() => this with { Voisinage = Voisinage?.ToList() };
}

public sealed record CodeConnu(string Id, string Nom);

/// <summary>Fait tourner detecteur.js, le même fichier que la page d'essai et que l'app Mac, dans V8.</summary>
public sealed class Detecteur
{
    private readonly V8ScriptEngine moteur;
    private readonly object verrou = new();
    public IReadOnlyList<CodeConnu> Codes { get; }

    private Detecteur(V8ScriptEngine m, List<CodeConnu> codes) { moteur = m; Codes = codes; }

    public static string Script()
    {
        using var flux = Assembly.GetExecutingAssembly().GetManifestResourceStream("detecteur.js") ?? throw new Erreur("detecteur.js manque");
        using var lecteur = new StreamReader(flux);
        return lecteur.ReadToEnd();
    }

    public static Detecteur? Creer(string script)
    {
        try
        {
            var m = new V8ScriptEngine(V8ScriptEngineFlags.DisableGlobalMembers);
            m.Execute(script);
            m.Execute("""
                function _detecter(t, d) { return JSON.stringify(DetecteurJuridique.detecter(t, { codeParDefaut: d })); }
                function _configurer(l) { return JSON.stringify(DetecteurJuridique.configurer(JSON.parse(l))); }
                function _actes() { return JSON.stringify(DetecteurJuridique.ACTES); }
                function _codes() { return JSON.stringify(DetecteurJuridique.CODES); }
                """);
            var codes = JsonSerializer.Deserialize<List<CodeConnu>>((string)m.Invoke("_codes"), Json.Options);
            if (codes == null) return null;
            try { BaseActes.Principaux = JsonSerializer.Deserialize<List<CodeConnu>>((string)m.Invoke("_actes"), Json.Options) ?? new(); } catch { }
            return new Detecteur(m, codes);
        }
        catch { return null; }
    }

    /// <summary>Ajoute les abréviations de l'utilisateur, et dit comment chacune a été comprise.</summary>
    public List<Verdict> Configurer(IEnumerable<Abreviation> liste)
    {
        try
        {
            string json;
            lock (verrou) json = (string)moteur.Invoke("_configurer", JsonSerializer.Serialize(liste, Json.Options));
            return JsonSerializer.Deserialize<List<Verdict>>(json, Json.Options) ?? new();
        }
        catch { return new(); }
    }

    /// <summary>« 2276 » et « cciv » donnent l'article 2276 du Code civil. Les abréviations de l'utilisateur comptent aussi.</summary>
    public Reference? Completer(Reference r, string source)
    {
        foreach (var debut in new[] { "", "loi ", "loi n° " })
        {
            var lues = Detecter($"art. {r.NumeroLisible} {debut}{source}", "");
            if (lues.Count > 0 && lues[0] is { EstArticle: true, Code: not null } x && x.Numero == r.Numero)
            {
                return x with { Extrait = r.Extrait, Alinea = r.Alinea ?? x.Alinea, Ancien = x.Ancien ?? r.Ancien, Jusqua = r.Jusqua, EtSuivants = r.EtSuivants };
            }
        }
        return null;
    }

    public List<Reference> Detecter(string texte, string codeParDefaut)
    {
        try
        {
            string json;
            lock (verrou) json = (string)moteur.Invoke("_detecter", texte, codeParDefaut);
            return JsonSerializer.Deserialize<List<Reference>>(json, Json.Options) ?? new();
        }
        catch { return new(); }
    }
}

/// <summary>Une ligne lue à l'écran. Coordonnées entre 0 et 1, origine en bas à gauche (comme sur Mac).</summary>
public struct Ligne
{
    public string Texte;
    public Rect Cadre;
    public Ligne(string t, Rect c) { Texte = t; Cadre = c; }
}

public static class Modele
{
    private static double MidY(Rect r) => r.Y + r.Height / 2;
    private static double MaxX(Rect r) => r.X + r.Width;

    /// <summary>Remet les lignes dans l'ordre de lecture : une référence coupée en fin de ligne reste entière, et deux colonnes voisines ne se mélangent pas.</summary>
    public static List<(int indice, string separateur)> Ordonner(IReadOnlyList<Ligne> lignes, double rapport)
    {
        var rangs = new List<(List<int> morceaux, Rect cadre, double hauteur)>();
        foreach (var i in Enumerable.Range(0, lignes.Count).OrderBy(i => lignes[i].Cadre.X))
        {
            var b = lignes[i].Cadre;
            (int rang, double ecart)? choisi = null;
            for (int n = 0; n < rangs.Count; n++)
            {
                var a = lignes[rangs[n].morceaux[^1]].Cadre;
                var h = Math.Min(a.Height, b.Height);
                var ecart = (b.X - MaxX(a)) * rapport;
                if (!(Math.Abs(MidY(a) - MidY(b)) < h * 0.5 && ecart > -h * 1.5 && ecart < h * 1.5)) continue;
                if (Math.Abs(ecart) < Math.Abs(choisi?.ecart ?? double.PositiveInfinity)) choisi = (n, ecart);
            }
            if (choisi is { } c)
            {
                var r = rangs[c.rang];
                r.morceaux.Add(i);
                r.cadre.Union(b);
                rangs[c.rang] = (r.morceaux, r.cadre, Math.Min(r.hauteur, b.Height));
            }
            else rangs.Add((new List<int> { i }, b, b.Height));
        }

        var ordre = Enumerable.Range(0, rangs.Count).OrderByDescending(i => MidY(rangs[i].cadre)).ToList();
        var vus = new HashSet<int>();
        var resultat = new List<(int, string)>();
        foreach (var depart in ordre)
        {
            if (vus.Contains(depart)) continue;
            int courant = depart;
            var separateur = "\n¤\n";
            while (true)
            {
                vus.Add(courant);
                var m = rangs[courant].morceaux;
                for (int n = 0; n < m.Count; n++) resultat.Add((m[n], n == 0 ? separateur : " "));
                var a = rangs[courant];
                int? suivant = null;
                foreach (var j in ordre)
                {
                    var b = rangs[j];
                    var pas = MidY(a.cadre) - MidY(b.cadre);
                    var h = Math.Max(a.hauteur, b.hauteur);
                    if (!vus.Contains(j) && pas > h * 0.6 && pas < h * 2.6 && b.cadre.X < MaxX(a.cadre) && MaxX(b.cadre) > a.cadre.X
                        && b.hauteur < a.hauteur * 1.7 && b.hauteur > a.hauteur * 0.55)
                        if (suivant == null || MidY(rangs[j].cadre) > MidY(rangs[suivant.Value].cadre)) suivant = j;
                }
                if (suivant == null) break;
                courant = suivant.Value;
                separateur = "\n";
            }
        }
        return resultat;
    }

    /// <summary>Départage plusieurs lectures d'une même mention : le numéro lu le plus souvent l'emporte, puis la lecture la plus complète.</summary>
    public static Reference Departager(Reference origine, IEnumerable<List<Reference>> relectures)
    {
        static string Numero(Reference r) => r.Numero != null ? $"{r.Numero} {r.Jusqua ?? ""} {r.NumTexte ?? r.Date ?? ""}" : r.Pourvoi ?? r.Date ?? "";
        static double Ressemblance(Reference a, Reference b)
        {
            var x = Numero(a).Where(char.IsDigit).ToArray();
            var y = Numero(b).Where(char.IsDigit).ToArray();
            if (a.Type != b.Type || a.Juridiction != b.Juridiction || x.Length == 0 || x.Length != y.Length) return 0;
            return (double)x.Zip(y).Count(p => p.First == p.Second) / x.Length;
        }
        static int Richesse(Reference r) => (r.Code != null && r.CodeSuppose != true ? 2 : 0) + (r.Formation != null ? 1 : 0) + (r.Date != null ? 1 : 0) + (r.Pourvoi != null ? 1 : 0);

        var voix = new List<Reference> { origine };
        foreach (var l in relectures)
        {
            var proches = l.Where(x => Ressemblance(origine, x) >= 0.6).ToList();
            if (proches.Count == 0) continue;
            voix.Add(proches.OrderByDescending(x => Ressemblance(origine, x)).ThenByDescending(Richesse).First());
        }
        var meilleur = voix.GroupBy(Numero).OrderByDescending(g => g.Count()).First().ToList();
        var gagnants = meilleur.Count > 1 ? meilleur : new List<Reference> { origine };
        return gagnants.Select((r, i) => (r, i)).OrderByDescending(p => Richesse(p.r)).ThenBy(p => p.i).First().r;
    }

    /// <summary>Compare deux vignettes grises de l'écran, case par case.</summary>
    public static int CasesChangees(byte[] a, byte[] b, int seuil = 14)
    {
        if (a.Length != b.Length) return int.MaxValue;
        int n = 0;
        for (int i = 0; i < a.Length; i++) if (Math.Abs(a[i] - b[i]) > seuil) n++;
        return n;
    }

    /// <summary>Réunit deux lectures successives (voir l'équivalent Swift).</summary>
    public static List<T> Fusionner<T>(List<T> anciens, List<T> nouveaux, Func<T, List<int>> cases, Func<T, Reference> reference, Func<T, int> absences, Func<T, int, T> avecAbsences, int patience = 4)
    {
        var resultat = nouveaux.ToList();
        foreach (var a in anciens)
        {
            var zone = new HashSet<int>(cases(a));
            var ra = reference(a);
            var dessus = Enumerable.Range(0, resultat.Count).Where(i =>
            {
                var c = cases(resultat[i]);
                return zone.Intersect(c).Count() * 2 > Math.Min(zone.Count, c.Count);
            }).ToList();
            bool appauvrie = dessus.Count == 1 && ra.Code != null && ra.CodeSuppose != true && ra.Numero == reference(resultat[dessus[0]]).Numero
                && (reference(resultat[dessus[0]]).Code == null || reference(resultat[dessus[0]]).CodeSuppose == true);
            if (!((dessus.Count == 0 || appauvrie) && absences(a) + 1 < patience)) continue;
            var gardee = avecAbsences(a, absences(a) + 1);
            if (appauvrie) resultat[dessus[0]] = gardee; else resultat.Add(gardee);
        }
        return resultat;
    }
}
