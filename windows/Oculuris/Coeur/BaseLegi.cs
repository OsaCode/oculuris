using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;

namespace Oculuris;

/// <summary>Une version d'un article, avec ses dates (« 2016-10-01 »). <c>Fin</c> est le premier jour de la suivante.</summary>
public sealed record VersionArticle(string Id, string Debut, string Fin);

public sealed record ArticleLegi(string Id, string Num, string Etat, string Debut, string Fin, string Groupe, string Texte, string Code = "");

/// <summary>Une loi, une ordonnance, un décret ou la Constitution.</summary>
public sealed record TexteLegi(string Id, string Nature, string Num, string Date, string Titre)
{
    /// <summary>« loi n° 91-647 du 10 juillet 1991 »</summary>
    public string Nom
    {
        get
        {
            var type = Nature.StartsWith("LOI") ? "loi" : Nature.StartsWith("ORDONNANCE") ? "ordonnance" : Nature.StartsWith("DECRET") ? "décret" : "Constitution";
            return type + (Num.Length == 0 ? "" : " n° " + Num) + (Dates.DateLisible(Date) is { } d ? " du " + d : "");
        }
    }
}

/// <summary>Copie locale de la base LEGI, publiée chaque jour par la DILA : tous les codes, avec toutes leurs versions.</summary>
public sealed partial class BaseLegi : SourceOfficielle
{
    public static readonly BaseLegi Habituelle = new(Path.Combine(Dossiers.Racine, "Base officielle"), "https://echanges.dila.gouv.fr/OPENDATA/LEGI/");

    private readonly string dossier, source;
    public BaseLegi(string dossier, string source) { this.dossier = dossier; this.source = source; }
    public override string Dossier => dossier;
    public override string Source => source;
    public override string NomFichier => "legi.sqlite";

    private Sqlite? Ouvrir() { try { return Installee ? new Sqlite(Fichier, false) : null; } catch { return null; } }

    /// <summary>L'article en vigueur ce jour-là ou, à défaut, sa dernière version.</summary>
    public ArticleLegi? Article(string code, string numero, string jour)
    {
        var numeros = new List<string> { numero };
        if (numero == "1") numeros.Add("1er");
        if (numero.Length > 0 && char.IsLetter(numero[0])) numeros.Add(numero.Contains('*') ? numero.Replace("*", "") : $"{numero[0]}*{numero[1..]}");
        while (numeros.Count < 3) numeros.Add(numero);
        return Lire("WHERE code=? AND num IN (?,?,?) AND debut<fin ORDER BY (debut<=? AND fin>?) DESC, debut DESC LIMIT 1", new[] { code }.Concat(numeros).Concat(new[] { jour, jour }).ToArray()).FirstOrDefault()
            ?? (code.Contains("TEXT") ? Lire("WHERE code=? AND num IN (?,?,?) LIMIT 1", new[] { code }.Concat(numeros).ToArray()).FirstOrDefault() : null);
    }

    /// <summary>Avant la version 0.9, la base ne gardait que les codes et ne le précisait pas.</summary>
    public override HashSet<PartieLocale> Parties
    {
        get
        {
            using var db = Ouvrir();
            if (db == null) return new();
            return db.Parties ?? (db.ALaTable("textes") ? new() { PartieLocale.Codes, PartieLocale.Lois } : new() { PartieLocale.Codes });
        }
    }
    public bool ContientLois => Parties.Contains(PartieLocale.Lois);

    public List<TexteLegi> Textes(string nature, string? numero = null, string? date = null)
    {
        using var db = Ouvrir();
        if (db == null) return new();
        var (colonne, valeur) = numero != null ? ("num", numero) : date != null ? ("date", date) : (null, null);
        if (colonne == null) return new();
        return ChercherTextes(db, $"nature LIKE ? AND {colonne}=? ORDER BY num LIMIT 40", new[] { nature.ToUpperInvariant() + "%", valeur! });
    }

    public TexteLegi? Texte(string id)
    {
        using var db = Ouvrir();
        return db == null ? null : ChercherTextes(db, "id=?", new[] { id }).FirstOrDefault();
    }

    private static List<TexteLegi> ChercherTextes(Sqlite db, string filtre, string[] valeurs)
    {
        try { return db.Lignes("SELECT id,nature,num,date,titre FROM textes WHERE " + filtre, valeurs, l => new TexteLegi(l.Texte(0), l.Texte(1), l.Texte(2), l.Texte(3), l.Texte(4))); }
        catch { return new(); }
    }

    public ArticleLegi? Article(string id) => Lire("WHERE id=?", new[] { id }).FirstOrDefault();

    /// <summary>Toutes les versions, de la plus ancienne à la plus récente. Celles qui n'ont jamais été appliquées sont écartées.</summary>
    public List<VersionArticle> Versions(string groupe)
    {
        using var db = Ouvrir();
        if (db == null) return new();
        try { return db.Lignes("SELECT id,debut,fin FROM articles WHERE groupe=? AND debut<fin ORDER BY debut,id", new[] { groupe }, l => new VersionArticle(l.Texte(0), l.Texte(1), l.Texte(2))); }
        catch { return new(); }
    }

    private List<ArticleLegi> Lire(string suite, string[] valeurs)
    {
        using var db = Ouvrir();
        if (db == null) return new();
        try
        {
            return db.Lignes("SELECT id,num,etat,debut,fin,groupe,compresse,texte,code FROM articles " + suite, valeurs, l =>
                new ArticleLegi(l.Texte(0), l.Texte(1), l.Texte(2), l.Texte(3), l.Texte(4), l.Texte(5),
                    Encoding.UTF8.GetString(Compression.Decompresser(l.Donnees(7), l.Entier(6) == 1)), l.Texte(8)));
        }
        catch { return new(); }
    }

    // Installation et mises à jour

    /// <summary>Installe la base, ou lui applique les mises à jour parues depuis. Avec <paramref name="complete"/> à faux, ne télécharge jamais la grosse archive.</summary>
    public override void Actualiser(bool complete, HashSet<PartieLocale> voulues, Action<EtapeBase> progres)
    {
        Directory.CreateDirectory(Dossier);
        var presentes = Parties;
        var aGarder = complete ? voulues.Where(p => p is PartieLocale.Codes or PartieLocale.Lois or PartieLocale.Concorde).ToHashSet() : presentes;
        if (!presentes.IsSubsetOf(aGarder) && presentes.Overlaps(aGarder)) Retirer(presentes.Except(aGarder).ToHashSet());
        var (globale, quotidiennes) = ListerArchives("LEGI");

        var depuis = Horodatage;
        if (!aGarder.IsSubsetOf(presentes) || (complete && Manques.Count > 0)) depuis = null;
        if (depuis != null && quotidiennes.FirstOrDefault(q => string.CompareOrdinal(q, depuis) > 0) is { } premiere && EcartEnJours(depuis, premiere) > 4) depuis = null;
        if (depuis == null)
        {
            if (!complete) throw new Erreur("la base est trop ancienne pour être mise à jour : retélécharge-la dans les réglages");
            Installer(globale, aGarder, progres);
            depuis = globale;
        }
        var restantes = quotidiennes.Where(q => string.CompareOrdinal(q, depuis) > 0).ToList();
        for (int i = 0; i < restantes.Count; i++)
        {
            Annulation.Verifier();
            progres(new EtapeBase.MisesAJour(i, restantes.Count));
            var f = Telecharger($"LEGI_{restantes[i]}.tar.gz", (_, _) => { });
            Appliquer(f, restantes[i]);
            try { File.Delete(f); } catch { }
        }
    }

    private void Retirer(HashSet<PartieLocale> p)
    {
        using (var db = new Sqlite(Fichier, false, true))
        {
            if (p.Contains(PartieLocale.Lois)) db.Executer("DELETE FROM articles WHERE code LIKE '%TEXT%'; DROP TABLE IF EXISTS textes;");
            if (p.Contains(PartieLocale.Codes)) db.Executer("DELETE FROM articles WHERE code NOT LIKE '%TEXT%';");
            if (p.Contains(PartieLocale.Concorde)) db.Executer("DROP TABLE IF EXISTS concordances;");
            if (db.ALaTable("plans")) db.Executer("DELETE FROM plans WHERE id NOT IN (SELECT id FROM articles);");
            db.Noter(Parties.Except(p));
            db.Executer("VACUUM");
        }
    }

    private void Installer(string archive, HashSet<PartieLocale> voulues, Action<EtapeBase> progres)
    {
        VerifierPlace(5);
        var f = Telecharger($"Freemium_legi_global_{archive}.tar.gz", (r, t) => progres(new EtapeBase.Telechargement(r, t)));
        var neuve = Path.Combine(Dossier, "legi.nouvelle.sqlite");
        try { File.Delete(neuve); } catch { }
        using (var db = new Sqlite(neuve, true))
        {
            db.Executer("PRAGMA journal_mode=OFF; PRAGMA synchronous=OFF; BEGIN;"
                + "CREATE TABLE articles(id TEXT PRIMARY KEY, code TEXT, num TEXT, etat TEXT, debut TEXT, fin TEXT, groupe TEXT, compresse INTEGER, texte BLOB) WITHOUT ROWID;"
                + "CREATE TABLE textes(id TEXT PRIMARY KEY, nature TEXT, num TEXT, date TEXT, titre TEXT) WITHOUT ROWID;"
                + TablePlans
                + "CREATE TABLE infos(cle TEXT PRIMARY KEY, valeur TEXT);" + (voulues.Contains(PartieLocale.Concorde) ? TableConcordances : ""));
            db.Noter(voulues);
            int n = Integrer(f, db, (a, p) => progres(new EtapeBase.Lecture(a, p)));
            if (n == 0)
            {
                try { File.Delete(f); } catch { }
                throw new Erreur("aucun article trouvé dans l'archive officielle");
            }
            progres(new EtapeBase.Finition());
            db.Executer("CREATE INDEX parNumero ON articles(code,num); CREATE INDEX parGroupe ON articles(groupe);"
                + "CREATE INDEX texteParNumero ON textes(num); CREATE INDEX texteParDate ON textes(date);" + IndexPlans);
            db.Modifier("INSERT INTO infos VALUES('archive',?)", archive);
            if (voulues.Contains(PartieLocale.Codes)) db.Modifier("INSERT INTO infos VALUES('codes',?)", string.Join(",", Codes.Values.Distinct().OrderBy(c => c, StringComparer.Ordinal)));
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
            var liste = Encoding.UTF8.GetString(octets.ToArray());
            bool concorde = db.ALaTable("concordances"), plans = db.ALaTable("plans");
            foreach (Match m in Regex.Matches(liste, @"LEGIARTI\d{12}"))
            {
                db.Modifier("DELETE FROM articles WHERE id=?", m.Value);
                if (concorde) db.Modifier("DELETE FROM concordances WHERE id=?", m.Value);
                if (plans) db.Modifier("DELETE FROM plans WHERE id=?", m.Value);
            }
            Integrer(f, db, (_, _) => { });
            db.Modifier("REPLACE INTO infos VALUES('archive',?)", archive);
            db.Executer("COMMIT");
        }
        catch
        {
            try { db.Executer("ROLLBACK"); } catch { }
            throw;
        }
    }

    private int Integrer(string archive, Sqlite db, Action<int, double> progres)
    {
        int total = 0;
        double part = 0;
        var dernier = DateTime.UtcNow;
        var connus = new HashSet<string>();
        var voulues = db.Parties ?? (db.ALaTable("textes") ? new() { PartieLocale.Codes, PartieLocale.Lois } : new HashSet<PartieLocale> { PartieLocale.Codes });
        bool concorde = voulues.Contains(PartieLocale.Concorde) && db.ALaTable("concordances");
        bool plans = db.ALaTable("sections");
        var jour = Dates.Aujourdhui();
        var titresConnus = new HashSet<string>();
        var motifs = new List<string>();
        if (voulues.Contains(PartieLocale.Codes)) motifs.Add("*/code_en_vigueur/*/LEGIARTI*.xml");
        if (voulues.Contains(PartieLocale.Lois)) motifs.Add("*/TNC_en_vigueur/*/LEGIARTI*.xml");
        Parcourir(archive, motifs.ToArray(), "</ARTICLE>", p => part = p, octets =>
        {
            var p = new Document(octets);
            if (Analyser(p) is not { } x) return;
            var (code, a, loi) = x;
            if (loi != null && connus.Add(loi.Id)) db.Modifier("REPLACE INTO textes VALUES(?,?,?,?,?)", loi.Id, loi.Nature, loi.Num, loi.Date, loi.Titre);
            var (texte, compresse) = Compression.Compresser(a.Texte);
            db.Modifier("REPLACE INTO articles VALUES(?,?,?,?,?,?,?,?,?)", a.Id, code, a.Num, a.Etat, a.Debut, a.Fin, a.Groupe, compresse ? 1L : 0L, texte);
            if (concorde) GarderConcordances(a.Id, Concordances(p), db);
            if (plans) GarderPlan(a, p, jour, titresConnus, db);
            total++;
            if (total % 100 == 0 && (DateTime.UtcNow - dernier).TotalSeconds > 0.5)
            {
                dernier = DateTime.UtcNow;
                progres(total, part);
            }
        });
        return total;
    }

    /// <summary>Extrait un article de son XML. Renvoie null pour un code que le détecteur ne connaît pas, et pour les arrêtés, trop nombreux.</summary>
    public static (string code, ArticleLegi article, TexteLegi? loi)? Analyser(Document p)
    {
        var contexte = p.Entre("<TEXTE ", ">");
        if (contexte is not { } ctx) return null;
        var nature = p.Texte(p.Entre(" nature=\"", "\"", ctx.debut, ctx.fin));
        if (nature == null) return null;
        bool estLoi = new[] { "LOI", "ORDONNANCE", "DECRET", "CONSTITUTION" }.Any(nature.StartsWith);
        if (!estLoi && nature != "CODE") return null;
        var id = p.Texte(p.Entre("<ID>", "</ID>"));
        var num = p.Texte(p.Entre("<NUM>", "</NUM>"));
        var debut = p.Texte(p.Entre("<DATE_DEBUT>", "</DATE_DEBUT>"));
        var fin = p.Texte(p.Entre("<DATE_FIN>", "</DATE_FIN>"));
        var titre = p.Texte(p.Entre("c_titre_court=\"", "\""));
        if (id == null || num == null || debut == null || fin == null || titre == null) return null;
        var etat = p.Texte(p.Entre("<ETAT>", "</ETAT>")) ?? "";
        TexteLegi? loi = null;
        if (estLoi)
        {
            string Attribut(string n) => p.Texte(p.Entre($" {n}=\"", "\"", ctx.debut - 1, ctx.fin + 1)) ?? "";
            var complet = titre;
            int i = ctx.fin;
            for (int k = 0; k < 2; k++)
            {
                if (p.Entre("<TITRE_TXT", "</TITRE_TXT>", i) is not { } t || p.Entre(">", "</TITRE_TXT>", t.debut) is not { } d) break;
                complet = p.Texte(d) ?? complet;
                i = t.fin;
            }
            if (Attribut("cid").Length == 0) return null;
            loi = new TexteLegi(Attribut("cid"), nature, Attribut("num").Trim(), Attribut("date_signature"), Nettoyage.Brut(complet));
        }
        var code = loi?.Id ?? CodePourTitre(titre);
        if (code == null) return null;
        var groupe = id;
        if (p.Entre("<VERSIONS>", "</VERSIONS>") is { } v)
        {
            int i = v.debut;
            while (p.Entre("<LIEN_ART", "/>", i, v.fin) is { } l)
            {
                if (p.Texte(p.Entre(" id=\"", "\"", l.debut, l.fin)) is { } n && string.CompareOrdinal(n, groupe) < 0) groupe = n;
                i = l.fin;
            }
        }
        var contenu = "";
        if (p.Entre("<BLOC_TEXTUEL>", "</BLOC_TEXTUEL>") is { } b) contenu = p.Texte(p.Entre("<CONTENU>", "</CONTENU>", b.debut, b.fin)) ?? "";
        if (estLoi && string.CompareOrdinal(debut, fin) >= 0 && p.Entre("<LIENS>", "</LIENS>") is { } liens)
        {
            int i = liens.debut;
            while (p.Entre("<LIEN ", "</LIEN>", i, liens.fin) is { } l)
            {
                if (p.Texte(p.Entre(" sens=\"", "\"", l.debut - 1, l.fin)) == "cible" && p.Entre(">", "</LIEN>", l.debut) is { } d && p.Texte(d) is { } t) contenu += $"<p>{t}</p>";
                i = l.fin;
            }
        }
        return (code, new ArticleLegi(id, num.Trim().Replace(". ", ""), etat, debut, fin, groupe, contenu, code), loi);
    }

    /// <summary>Noms des codes dans detecteur.js, remplis au lancement.</summary>
    public static Dictionary<string, string> Codes = new();

    public static string? CodePourTitre(string titre)
    {
        var t = Cle(titre);
        if (t.Contains("annexe")) return null;
        return Codes.GetValueOrDefault(t) ?? Codes.GetValueOrDefault(Cle(titre.Split(',')[0]));
    }

    public static string Cle(string s) => new(Oculuris.Texte.Plie(s).Replace("&apos;", "'").Replace("’", "'").Where(c => char.IsLetter(c) || c == '\'').ToArray());
}
