using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;

namespace Oculuris;

/// <summary>Une décision du Conseil constitutionnel, du Conseil d'État, du Tribunal des conflits, d'une cour administrative d'appel ou de la Cour de cassation.</summary>
public sealed record DecisionLocale(string Id, string Juridiction, string NomJuridiction, string Formation, string Num, string Date, string Publication,
    string Titre, string Solution, string Themes, string Resume, string Texte)
{
    public string? MentionPublication => (Publication.Length > 0 ? Publication[..1] : "") switch
    {
        "A" => "Publié au recueil Lebon", "B" => "Mentionné aux tables du recueil Lebon", "C" => "Inédit au recueil Lebon", "P" => "Publié au Bulletin", "I" => "Inédit", _ => null,
    };
    public string Lien => $"https://www.legifrance.gouv.fr/{(Juridiction == "CC" ? "cons" : Juridiction == "CASS" ? "juri" : "ceta")}/id/{Id}";
}

/// <summary>Copie locale d'une des bases CONSTIT, JADE, CASS et INCA de la DILA.</summary>
public sealed class BaseDecisions : SourceOfficielle
{
    public static readonly BaseDecisions Constit = new("CONSTIT", Path.Combine(Dossiers.Racine, "Conseil constitutionnel"), "https://echanges.dila.gouv.fr/OPENDATA/CONSTIT/");
    public static readonly BaseDecisions Administratives = new("JADE", Path.Combine(Dossiers.Racine, "Juridictions administratives"), "https://echanges.dila.gouv.fr/OPENDATA/JADE/");
    public static readonly BaseDecisions Cassation = new("CASS", Path.Combine(Dossiers.Racine, "Cour de cassation"), "https://echanges.dila.gouv.fr/OPENDATA/CASS/");
    public static readonly BaseDecisions Inedits = new("INCA", Path.Combine(Dossiers.Racine, "Cour de cassation (inédits)"), "https://echanges.dila.gouv.fr/OPENDATA/INCA/");

    public static (BaseDecisions b, PartieLocale partie) Pour(string juridiction) =>
        juridiction == "CC" ? (Constit, PartieLocale.Constit) : (Administratives, juridiction == "CAA" ? PartieLocale.Caa : PartieLocale.Ce);

    public readonly string Fonds;
    private readonly string dossier, source;
    public BaseDecisions(string fonds, string dossier, string source) { Fonds = fonds; this.dossier = dossier; this.source = source; }
    public override string Dossier => dossier;
    public override string Source => source;
    public override string NomFichier => Fonds.ToLowerInvariant() + ".sqlite";

    private Sqlite? Ouvrir() { try { return Installee ? new Sqlite(Fichier, false) : null; } catch { return null; } }

    public override HashSet<PartieLocale> Parties
    {
        get
        {
            using var db = Ouvrir();
            return db?.Parties ?? new();
        }
    }

    private const string Colonnes = "SELECT d.id,juridiction,nom,formation,d.num,date,publication,titre,solution,themes,resume,compresse,texte FROM decisions d ";
    private static DecisionLocale LireLigne(Sqlite.Ligne l) => new(l.Texte(0), l.Texte(1), l.Texte(2), l.Texte(3), l.Texte(4), l.Texte(5), l.Texte(6),
        l.Texte(7), l.Texte(8), l.Texte(9), l.Texte(10), Encoding.UTF8.GetString(Compression.Decompresser(l.Donnees(12), l.Entier(11) == 1)));

    /// <summary>Par numéro ou par date. Une même décision a parfois été publiée deux fois : on garde la plus récente.</summary>
    public List<DecisionLocale> Decisions(string juridiction, string? numero = null, string? date = null)
    {
        using var db = Ouvrir();
        if (db == null) return new();
        var r = new List<DecisionLocale>();
        try
        {
            if (numero != null)
            {
                var cle = Numeros(numero).FirstOrDefault() ?? numero;
                r = db.Lignes(Colonnes + "JOIN numeros n ON n.id=d.id WHERE n.num=? AND juridiction=? ORDER BY d.id DESC LIMIT 20", new[] { cle, juridiction }, LireLigne);
                var mots = numero.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (mots.Length > 1)
                {
                    var nature = mots[^1];
                    if (r.Any(x => x.Num.EndsWith(" " + nature))) r.RemoveAll(x => !x.Num.EndsWith(" " + nature));
                }
            }
            else if (date != null)
            {
                var filtres = juridiction is "CC" or "CASS" ? new[] { "" } : new[] { "AND publication='A' ", "AND publication='B' ", "" };
                foreach (var filtre in filtres)
                {
                    if (r.Count > 0) break;
                    r = db.Lignes(Colonnes + $"WHERE date=? AND juridiction=? {filtre}ORDER BY d.id DESC LIMIT 60", new[] { date, juridiction }, LireLigne);
                }
            }
        }
        catch { return new(); }
        var vus = new HashSet<string>();
        return r.Where(x => vus.Add(x.Num.Length == 0 ? x.Id : x.Num + x.Date + x.Formation)).ToList();
    }

    /// <summary>Les arrêts de la Cour de cassation d'un jour, <paramref name="limite"/> au plus.</summary>
    public (List<DecisionLocale> arrets, bool complet) ArretsDuJour(string date, string? formation, string proche, string large, int limite = 60)
    {
        using var db = Ouvrir();
        if (db == null) return (new(), true);
        var condition = "WHERE date=? AND juridiction='CASS' ";
        var valeurs = new List<string> { date };
        if (formation is { } f && f != "Chambre des requêtes")
        {
            condition += f == "Chambre civile" ? "AND formation LIKE ? " : "AND formation=? ";
            valeurs.Add(f == "Chambre civile" ? "%chambre civile" : f);
        }
        List<(string id, string num, string formation, string themes, string resume)> l;
        try { l = db.Lignes($"SELECT id,num,formation,themes,resume FROM decisions {condition}ORDER BY id DESC LIMIT 1000", valeurs, x => (x.Texte(0), x.Texte(1), x.Texte(2), x.Texte(3), x.Texte(4))); }
        catch { return (new(), true); }
        if (l.Any(x => x.resume.Length > 0)) l.RemoveAll(x => x.resume.Length == 0);
        if (l.Count > 1) l.RemoveAll(x => x.num.Length == 0);
        var vus = new HashSet<string>();
        l = l.Where(x => vus.Add(x.num + x.formation)).ToList();
        bool complet = true;
        if (l.Count > limite)
        {
            complet = l.Any(x => x.resume.Length > 0);
            if (complet) l = Contexte.Classer(proche, large, l.Select(x => (x.themes, x.resume, "")).ToList()).Ordre.Select(i => l[i]).ToList();
            l = l.Take(limite).ToList();
        }
        if (l.Count == 0) return (new(), true);
        List<DecisionLocale> lus;
        try { lus = db.Lignes($"{Colonnes}WHERE d.id IN ({string.Join(",", l.Select(_ => "?"))})", l.Select(x => x.id).ToList(), LireLigne); }
        catch { lus = new(); }
        var parId = new Dictionary<string, DecisionLocale>();
        foreach (var d in lus) parId.TryAdd(d.Id, d);
        return (l.Where(x => parId.ContainsKey(x.id)).Select(x => parId[x.id]).ToList(), complet);
    }

    /// <summary>Le numéro tel qu'on le cherche. « 63099 ! 58711 » en donne deux, « 2010-14/22 QPC » aussi, « 00012 » devient « 12 ».</summary>
    public static List<string> Numeros(string s)
    {
        var annee = "";
        var r = new List<string>();
        var morceaux = Regex.Split(s.ToUpperInvariant().Replace(".", ""), @"[^\p{L}\p{N}-]+").Where(m => m.Length > 0);
        foreach (var m in morceaux)
        {
            if (!m.Any(char.IsDigit)) continue;
            int t = m.IndexOf('-');
            if (t > 0) { annee = m[..t]; r.Add(m); }
            else if (annee.Length > 0) r.Add(annee + "-" + m);
            else
            {
                var court = m.TrimStart('0');
                r.Add(court.Length == 0 ? m : court);
            }
        }
        return r;
    }

    // Installation et mises à jour

    public override void Actualiser(bool complete, HashSet<PartieLocale> voulues, Action<EtapeBase> progres)
    {
        Directory.CreateDirectory(Dossier);
        var presentes = Parties;
        var aGarder = complete ? voulues : presentes;
        if (!presentes.IsSubsetOf(aGarder) && presentes.Overlaps(aGarder)) Retirer(presentes.Except(aGarder).ToHashSet(), aGarder.Intersect(presentes).ToHashSet());
        var (globale, quotidiennes) = ListerArchives(Fonds);
        var depuis = aGarder.IsSubsetOf(presentes) ? Horodatage : null;
        if (depuis != null && string.CompareOrdinal(globale, depuis) > 0 && string.CompareOrdinal(quotidiennes.FirstOrDefault() ?? globale, depuis) > 0) depuis = null;
        if (depuis == null)
        {
            if (!complete && Fonds != "CONSTIT") throw new Erreur("la base est trop ancienne pour être mise à jour : clique sur le bouton dans les réglages");
            Installer(globale, aGarder, progres);
            depuis = globale;
        }
        var restantes = quotidiennes.Where(q => string.CompareOrdinal(q, depuis) > 0).ToList();
        for (int i = 0; i < restantes.Count; i++)
        {
            Annulation.Verifier();
            progres(new EtapeBase.MisesAJour(i, restantes.Count));
            var f = Telecharger($"{Fonds}_{restantes[i]}.tar.gz", (_, _) => { });
            Appliquer(f, restantes[i]);
            try { File.Delete(f); } catch { }
        }
    }

    private void Retirer(HashSet<PartieLocale> p, HashSet<PartieLocale> restantes)
    {
        using var db = new Sqlite(Fichier, false, true);
        foreach (var x in p) db.Executer("DELETE FROM decisions WHERE juridiction " + (x == PartieLocale.Caa ? "= 'CAA'" : "IN ('CE','TC')"));
        db.Executer("DELETE FROM numeros WHERE id NOT IN (SELECT id FROM decisions)");
        db.Noter(restantes);
        db.Executer("VACUUM");
    }

    private void Installer(string archive, HashSet<PartieLocale> voulues, Action<EtapeBase> progres)
    {
        VerifierPlace(Fonds switch { "CONSTIT" => 1, "CASS" => 2, "INCA" => 3, _ => 5 });
        var f = Telecharger($"Freemium_{Fonds.ToLowerInvariant()}_global_{archive}.tar.gz", (r, t) => progres(new EtapeBase.Telechargement(r, t)));
        var neuve = Path.Combine(Dossier, "nouvelle.sqlite");
        try { File.Delete(neuve); } catch { }
        using (var db = new Sqlite(neuve, true))
        {
            db.Executer("PRAGMA journal_mode=OFF; PRAGMA synchronous=OFF; BEGIN;"
                + "CREATE TABLE decisions(id TEXT PRIMARY KEY, juridiction TEXT, nom TEXT, formation TEXT, num TEXT, date TEXT, publication TEXT, titre TEXT, solution TEXT, themes TEXT, resume TEXT, compresse INTEGER, texte BLOB);"
                + "CREATE TABLE numeros(num TEXT, id TEXT, PRIMARY KEY(num,id)) WITHOUT ROWID;"
                + "CREATE TABLE infos(cle TEXT PRIMARY KEY, valeur TEXT);");
            db.Noter(voulues);
            if (Integrer(f, db, true, (a, p) => progres(new EtapeBase.Lecture(a, p))) == 0)
            {
                try { File.Delete(f); } catch { }
                throw new Erreur("aucune décision trouvée dans l'archive officielle");
            }
            progres(new EtapeBase.Finition());
            db.Executer("CREATE INDEX parDate ON decisions(date,juridiction,publication); CREATE INDEX numeroParId ON numeros(id);");
            db.Modifier("INSERT INTO infos VALUES('archive',?)", archive);
            db.Executer("COMMIT");
        }
        SqliteConnection.ClearAllPools();
        File.Move(neuve, Fichier, true);
        try { File.Delete(f); } catch { }
    }

    private void Appliquer(string f, string archive)
    {
        using var db = new Sqlite(Fichier, false, true);
        db.Executer("BEGIN IMMEDIATE");
        try
        {
            var octets = new MemoryStream();
            Extraire(f, new[] { "*liste_suppression*" }, null, b => octets.Write(b, 0, b.Length));
            foreach (Match m in Regex.Matches(Encoding.UTF8.GetString(octets.ToArray()), @"(CETA|CONS|JURI)TEXT\d{12}"))
            {
                db.Modifier("DELETE FROM decisions WHERE id=?", m.Value);
                db.Modifier("DELETE FROM numeros WHERE id=?", m.Value);
            }
            Integrer(f, db, false, (_, _) => { });
            db.Modifier("REPLACE INTO infos VALUES('archive',?)", archive);
            db.Executer("COMMIT");
        }
        catch
        {
            try { db.Executer("ROLLBACK"); } catch { }
            throw;
        }
    }

    private int Integrer(string archive, Sqlite db, bool neuve, Action<int, double> progres)
    {
        var voulues = db.Parties ?? new();
        int total = 0;
        double part = 0;
        var dernier = DateTime.UtcNow;
        var (prefixe, racine) = Fonds switch { "CONSTIT" => ("CONSTEXT", "CONSTIT"), "JADE" => ("CETATEXT", "ADMIN"), _ => ("JURITEXT", "JUDI") };
        Parcourir(archive, new[] { $"*/{prefixe}*.xml" }, $"</TEXTE_JURI_{racine}>", p => part = p, octets =>
        {
            if (Analyser(new Document(octets), voulues, Fonds) is not { } d) return;
            var (texte, compresse) = Compression.Compresser(d.Texte);
            if (!neuve) db.Modifier("DELETE FROM numeros WHERE id=? AND EXISTS(SELECT 1 FROM decisions WHERE id=?)", d.Id, d.Id);
            db.Modifier("REPLACE INTO decisions VALUES(?,?,?,?,?,?,?,?,?,?,?,?,?)", d.Id, d.Juridiction, d.NomJuridiction, d.Formation, d.Num, d.Date, d.Publication, d.Titre,
                d.Solution, d.Themes, d.Resume, compresse ? 1L : 0L, texte);
            foreach (var n in Numeros(d.Num).ToHashSet()) db.Modifier("INSERT OR IGNORE INTO numeros VALUES(?,?)", n, d.Id);
            total++;
            if (total % 100 == 0 && (DateTime.UtcNow - dernier).TotalSeconds > 0.5)
            {
                dernier = DateTime.UtcNow;
                progres(total, part);
            }
        });
        return total;
    }

    public static string? Juridiction(string nom)
    {
        var n = Texte.Plie(nom);
        if (n.StartsWith("conseil constitutionnel")) return "CC";
        if (n.StartsWith("conseil d")) return "CE";
        if (n.Contains("conflits")) return "TC";
        if (n.StartsWith("caa") || n.StartsWith("cour administrative d'appel")) return "CAA";
        return null;
    }

    private static readonly Dictionary<string, string> formations = new()
    {
        ["CHAMBRE_CIVILE_1"] = "1re chambre civile", ["CHAMBRE_CIVILE_2"] = "2e chambre civile", ["CHAMBRE_CIVILE_3"] = "3e chambre civile", ["CHAMBRE_COMMERCIALE"] = "Chambre commerciale",
        ["CHAMBRE_SOCIALE"] = "Chambre sociale", ["CHAMBRE_CRIMINELLE"] = "Chambre criminelle", ["ASSEMBLEE_PLENIERE"] = "Assemblée plénière", ["CHAMBRE_MIXTE"] = "Chambre mixte",
        ["CHAMBRES_REUNIES"] = "Chambres réunies", ["AVIS"] = "Avis",
    };

    /// <summary>Renvoie null pour une juridiction que l'on ne garde pas.</summary>
    public static DecisionLocale? Analyser(Document p, HashSet<PartieLocale> voulues, string fonds)
    {
        string Champ(string b) => Texte.Rogner(Nettoyage.Brut(p.Texte(p.Entre($"<{b}>", $"</{b}>")) ?? ""));
        List<string> Tous(string b)
        {
            var r = new List<string>();
            int i = 0;
            while (p.Entre($"<{b} ", $"</{b}>", i) is { } o)
            {
                var t = p.Texte(o.debut, o.fin);
                int f = t.IndexOf('>');
                if (f >= 0) r.Add(Propre(t[(f + 1)..]));
                i = o.fin;
            }
            return r.Where(x => x.Length > 0).ToList();
        }
        var nom = Champ("JURIDICTION");
        if (fonds is "CASS" or "INCA")
        {
            if (!nom.ToLowerInvariant().StartsWith("cour de cassation") || Champ("ID").Length == 0) return null;
            var pourvois = new List<string>();
            int i = 0;
            while (p.Entre("<NUMERO_AFFAIRE>", "</NUMERO_AFFAIRE>", i) is { } o)
            {
                var n = Texte.Rogner(p.Texte(o.debut, o.fin)).Replace(".", "");
                pourvois.Add(Regex.IsMatch(n, @"^\d{2}-\d{5}$") ? n[..^3] + "." + n[^3..] : n);
                i = o.fin;
            }
            var bloc = p.Texte(p.Entre("<BLOC_TEXTUEL>", "</BLOC_TEXTUEL>")) ?? "";
            var f = Champ("FORMATION");
            return new DecisionLocale(Champ("ID"), "CASS", nom, formations.GetValueOrDefault(f) ?? CultureInfo.GetCultureInfo("fr-FR").TextInfo.ToTitleCase(f.Replace("_", " ").ToLowerInvariant()),
                string.Join(" ", pourvois), Champ("DATE_DEC"), fonds == "CASS" ? "P" : "I", Propre(Champ("TITRE")), Champ("SOLUTION"),
                string.Join("\n", Tous("SCT")), string.Join("\n\n", Tous("ANA")), Propre(bloc));
        }
        if (Juridiction(nom) is not { } j || !voulues.Contains(Pour(j).partie) || Champ("ID").Length == 0) return null;
        var num = Champ("NUMERO");
        if (j == "CC") num = num.Trim(' ', '/') + " " + Champ("NATURE");
        var date = Champ("DATE_DEC");
        var b2 = p.Texte(p.Entre("<BLOC_TEXTUEL>", "</BLOC_TEXTUEL>")) ?? "";
        return new DecisionLocale(Champ("ID"), j, nom, Champ("FORMATION"), num, date == "2999-01-01" ? "" : date, Champ("PUBLI_RECUEIL"), Propre(Champ("TITRE")), Champ("SOLUTION"),
            string.Join("\n", Tous("SCT").Select(SansCode)), string.Join("\n\n", Tous("ANA").Select(SansCode)), Propre(b2));
    }

    /// <summary>Les résumés administratifs commencent par un code de classement : « 37-04-04-01 En vertu… ».</summary>
    private static string SansCode(string s) => Regex.Replace(s, @"^(?:z?\d{2}(?:-[0-9A-Z]{2,})*z?[,;\s]+)+(?=\S)", "");

    private static string Propre(string s) => Nettoyage.Decision(s);
}
