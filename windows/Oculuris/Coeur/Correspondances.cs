using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Oculuris;

/// <summary>Un article qui a changé de numéro : l'ancien 1382 du Code civil est devenu le 1240.</summary>
public sealed record Correspondance
{
    public string Id { get; set; } = "";
    public string Numero { get; set; } = "";
    public string? Precision { get; set; }
    public string Code { get; set; } = "";
    public string? NomCode { get; set; }
    public bool Ancien { get; set; }
    public bool? Croisee { get; set; }

    /// <summary>« 1382 », « 1110, alinéa 2 », « L. 122-14-4, Code du travail »</summary>
    public string Nom => string.Join(", ", new[] { Oculuris.Reference.Lisible(Numero), Precision, NomCode }.Where(x => x != null));
    public string Phrase => (Ancien ? "Ancien article " : "Nouvel article ") + Nom;

    public string Explication(string sien) => Croisee != true
        ? (Ancien ? "D'où vient la règle affichée" : "Où se trouve maintenant la règle affichée")
        : (Ancien ? $"D'où vient la règle qui porte ensuite le numéro {sien}" : $"Où se trouve maintenant la règle qui portait avant le numéro {sien}");

    /// <summary>L'autre article, dans la version concernée, vu depuis celui de l'encart.</summary>
    public Reference Reference(Reference r, BaseLegi b)
    {
        var x = r.Seul(Numero) with { Version = Id, Ancien = null };
        if (Code != r.Code) x = x with { Code = Code, NomCode = b.NomDuTexte(Code), Nature = Code.Contains("TEXT") ? "loi" : null, NumTexte = null, Date = null };
        return x;
    }
}

public sealed partial class BaseLegi
{
    /// <summary>Noms des codes, par identifiant, remplis au lancement.</summary>
    public static Dictionary<string, string> Noms = new();

    public string NomDuTexte(string code) => Noms.GetValueOrDefault(code) ?? Texte(code)?.Nom ?? "autre texte";

    /// <summary>Liens « concordance » d'un article dans son XML : identifiant et intitulé de l'autre article.</summary>
    public static List<(string autre, string libelle)> Concordances(Document p)
    {
        var l = new List<(string, string)>();
        int debut = p.Chercher("<LIENS>", 0, p.Longueur);
        if (debut < 0) return l;
        int fin = p.Chercher("</LIENS>", debut, p.Longueur);
        if (fin < 0) return l;
        int i = debut;
        while (true)
        {
            int a = p.Chercher("<LIEN ", i, fin);
            if (a < 0) break;
            int b = p.Chercher("</LIEN>", a, fin);
            if (b < 0) b = fin;
            i = b;
            var s = p.Texte(a, b);
            int ouvrant = s.IndexOf('>');
            if (ouvrant < 0) continue;
            string Attribut(string n)
            {
                var cle = $" {n}=\"";
                int x = s.IndexOf(cle, 0, ouvrant, StringComparison.Ordinal);
                if (x < 0) return "";
                int y = s.IndexOf('"', x + cle.Length);
                return y < 0 ? "" : s[(x + cle.Length)..y];
            }
            if (!Attribut("typelien").ToUpperInvariant().StartsWith("CONCORD")) continue;
            l.Add((Attribut("id"), Nettoyage.Brut(s[(ouvrant + 1)..])));
        }
        return l;
    }

    public void GarderConcordances(string id, List<(string autre, string libelle)> liens, Sqlite db)
    {
        db.Modifier("DELETE FROM concordances WHERE id=?", id);
        foreach (var l in liens) if (l.autre != id) db.Modifier("REPLACE INTO concordances VALUES(?,?,?)", id, l.autre, l.libelle);
    }

    public const string TableConcordances = "CREATE TABLE IF NOT EXISTS concordances(id TEXT, autre TEXT, libelle TEXT, PRIMARY KEY(id,autre,libelle)) WITHOUT ROWID;"
        + "CREATE INDEX IF NOT EXISTS concordanceInverse ON concordances(autre);";

    private sealed record FicheLegi(string Id, string Num, string Code, string Debut, string Fin, string Groupe);

    private static List<FicheLegi> Fiches(Sqlite db, string filtre, string v)
    {
        try { return db.Lignes($"SELECT id,num,code,debut,fin,groupe FROM articles WHERE {filtre} ORDER BY debut,id", new[] { v }, l => new FicheLegi(l.Texte(0), l.Texte(1), l.Texte(2), l.Texte(3), l.Texte(4), l.Texte(5))); }
        catch { return new(); }
    }

    private static int C(string a, string b) => string.CompareOrdinal(a, b);

    /// <summary>Articles d'avant et d'après, pour la version affichée. <c>absents</c> : intitulés de ceux qui ne sont pas dans la base.</summary>
    public (List<Correspondance> articles, List<string> absents) Correspondances(ArticleLegi a)
    {
        using var db = Ouvrir();
        if (db == null || !db.ALaTable("concordances")) return (new(), new());
        var siens = Fiches(db, "groupe=? AND debut<fin", a.Groupe);
        var ids = siens.Select(s => s.Id).ToList();
        if (ids.Count == 0) return (new(), new());
        var trous = string.Join(",", ids.Select(_ => "?"));
        List<(string, string, string)> liens;
        try { liens = db.Lignes($"SELECT id,autre,libelle FROM concordances WHERE id IN ({trous}) OR autre IN ({trous})", ids.Concat(ids).ToList(), l => (l.Texte(0), l.Texte(1), l.Texte(2))); }
        catch { liens = new(); }

        (FicheLegi vieux, FicheLegi neuf)? Passage(FicheLegi sien, List<FicheLegi> siennes, FicheLegi cite, List<FicheLegi> famille)
        {
            (FicheLegi, FicheLegi)? Anciens(IEnumerable<FicheLegi> l)
            {
                foreach (var c in l) { var s = siennes.FirstOrDefault(x => x.Debut == c.Fin); if (s != null) return (c, s); }
                return null;
            }
            (FicheLegi, FicheLegi)? Nouveaux(IEnumerable<FicheLegi> l)
            {
                foreach (var c in l) { var s = siennes.LastOrDefault(x => x.Fin == c.Debut); if (s != null) return (s, c); }
                return null;
            }
            var an = Anciens(new[] { cite });
            var no = Nouveaux(new[] { cite });
            if (an != null && no == null) return an;
            if (an == null && no != null) return no;
            if (an != null && no != null) return C(cite.Debut, sien.Fin) >= 0 ? no : an;
            var suite = Anciens(famille.Where(f => C(f.Debut, cite.Debut) >= 0));
            var origine = Nouveaux(famille.Where(f => C(f.Debut, cite.Debut) <= 0).Reverse());
            var x2 = cite.Fin.StartsWith("2999") ? origine ?? suite : suite ?? origine;
            if (x2 != null) return x2;
            if (C(cite.Fin, sien.Debut) <= 0) return (cite, sien);
            return C(cite.Debut, sien.Fin) >= 0 ? (sien, cite) : null;
        }

        var passages = new List<(FicheLegi vieux, FicheLegi neuf, Dictionary<string, string> precision)>();
        var absents = new List<string>();
        foreach (var (id, autre, libelle) in liens)
        {
            bool direct = ids.Contains(id);
            if (direct && ids.Contains(autre)) continue;
            var sien = direct ? siens.FirstOrDefault(s => s.Id == id) : Fiches(db, "id=?", id).FirstOrDefault();
            if (sien == null) continue;
            FicheLegi cite; List<FicheLegi> siennes, famille;
            if (direct)
            {
                var c = Fiches(db, "id=?", autre).FirstOrDefault();
                if (c == null)
                {
                    if (id == a.Id && libelle.Length > 0 && !absents.Contains(libelle)) absents.Add(libelle);
                    continue;
                }
                (cite, siennes, famille) = (c, siens, Fiches(db, "groupe=? AND debut<fin", c.Groupe));
            }
            else
            {
                var c = siens.FirstOrDefault(s => s.Id == autre);
                if (c == null) continue;
                (cite, siennes, famille) = (c, Fiches(db, "groupe=? AND debut<fin", sien.Groupe), siens);
            }
            if (Passage(sien, siennes, cite, famille) is not { } pa) continue;
            var precision = new Dictionary<string, string>();
            var v = famille.Any(f => f.Id == pa.vieux.Id) ? pa.vieux : pa.neuf;
            var m = Regex.Match(libelle, @"art\. [^,(]+, [^(]+");
            if (m.Success)
            {
                int virgule = m.Value.IndexOf(", ", StringComparison.Ordinal);
                if (virgule >= 0) precision[v.Id] = m.Value[(virgule + 2)..].Trim(' ');
            }
            int k = passages.FindIndex(x => x.vieux.Id == pa.vieux.Id && x.neuf.Id == pa.neuf.Id);
            if (k >= 0) { foreach (var kv in precision) passages[k].precision.TryAdd(kv.Key, kv.Value); }
            else passages.Add((pa.vieux, pa.neuf, precision));
        }

        var entrees = passages.Where(p => ids.Contains(p.neuf.Id) && C(p.neuf.Debut, a.Debut) <= 0 && !passages.Any(q => ids.Contains(q.vieux.Id) && C(q.vieux.Debut, p.neuf.Debut) >= 0 && C(q.vieux.Debut, a.Debut) < 0)).ToList();
        var sorties = passages.Where(p => ids.Contains(p.vieux.Id) && C(p.vieux.Debut, a.Debut) >= 0 && !passages.Any(q => ids.Contains(q.neuf.Id) && C(q.neuf.Debut, a.Debut) > 0 && C(q.neuf.Debut, p.vieux.Debut) <= 0)).ToList();
        var entree = entrees.Select(p => p.neuf.Debut).OrderBy(x => x, StringComparer.Ordinal).LastOrDefault();
        var sortie = sorties.Select(p => p.vieux.Debut).OrderBy(x => x, StringComparer.Ordinal).FirstOrDefault();
        var avant = passages.Where(p => ids.Contains(p.vieux.Id) && C(p.vieux.Fin, a.Debut) <= 0 && !passages.Any(q => ids.Contains(q.neuf.Id) && C(q.neuf.Debut, p.vieux.Fin) > 0 && C(q.neuf.Debut, a.Debut) <= 0)).ToList();
        var apres = passages.Where(p => ids.Contains(p.neuf.Id) && C(p.neuf.Debut, a.Fin) >= 0 && !passages.Any(q => ids.Contains(q.vieux.Id) && C(q.vieux.Fin, p.neuf.Debut) < 0 && C(q.vieux.Fin, a.Fin) >= 0)).ToList();
        var depart = avant.Select(p => p.vieux.Fin).OrderBy(x => x, StringComparer.Ordinal).LastOrDefault();
        var arrivee = apres.Select(p => p.neuf.Debut).OrderBy(x => x, StringComparer.Ordinal).FirstOrDefault();
        Correspondance Vers(FicheLegi f, Dictionary<string, string> precision, bool ancien, bool? croisee = null) => new()
        {
            Id = f.Id, Numero = f.Num, Precision = precision.GetValueOrDefault(f.Id), Code = f.Code, NomCode = f.Code == a.Code ? null : NomDuTexte(f.Code), Ancien = ancien, Croisee = croisee,
        };
        List<Correspondance> Ranger(IEnumerable<Correspondance> l)
        {
            var liste = l.ToList();
            liste.Sort((x, y) =>
            {
                var u = CleArticle.Lire(x.Numero); var w = CleArticle.Lire(y.Numero);
                return u != null && w != null ? u.CompareTo(w) : string.CompareOrdinal(x.Numero, y.Numero);
            });
            return liste;
        }
        var droites = Ranger(entrees.Where(p => p.neuf.Debut == entree).Select(p => Vers(p.vieux, p.precision, true)))
            .Concat(Ranger(sorties.Where(p => p.vieux.Debut == sortie).Select(p => Vers(p.neuf, p.precision, false)))).ToList();
        var croisees = Ranger(apres.Where(p => p.neuf.Debut == arrivee).Select(p => Vers(p.vieux, p.precision, true, true)))
            .Concat(Ranger(avant.Where(p => p.vieux.Fin == depart).Select(p => Vers(p.neuf, p.precision, false, true))));
        return (droites.Concat(croisees.Where(x => !droites.Any(d => d.Id == x.Id))).ToList(), absents);
    }
}
