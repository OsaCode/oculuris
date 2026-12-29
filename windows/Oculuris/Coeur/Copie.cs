using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Oculuris;

/// <summary>De quoi composer ce que met le bouton Copier, quel que soit le format choisi ensuite.</summary>
public sealed record Citation
{
    public string Texte { get; set; } = "";
    public string? Lien { get; set; }
    public string? Numero { get; set; }
    public string? Code { get; set; }
    public string? NomCode { get; set; }
    public string? Precision { get; set; }
    public string? Formation { get; set; }
    public string? Date { get; set; }
    public string? Pourvoi { get; set; }
    public string? Publication { get; set; }
    /// <summary>« CE », « TC », « CAA », « CC », « CJUE », « TUE » ou « CEDH » ; rien pour la Cour de cassation.</summary>
    public string? Juridiction { get; set; }
    /// <summary>« Couderc c. France » : un arrêt européen se cite avec son nom.</summary>
    public string? Parties { get; set; }
    public string? Ville { get; set; }

    [System.Text.Json.Serialization.JsonIgnore] public bool EstArret => Numero == null;

    /// <summary><paramref name="perso"/> : remplacements choisis par l'utilisateur, par identifiant d'élément.</summary>
    public string Reference(Copie.Niveau n, IReadOnlyDictionary<string, string>? perso = null)
    {
        perso ??= new Dictionary<string, string>();
        string E(string id, string defaut) => perso.TryGetValue(id, out var v) ? v : defaut;
        var no = E("numero", "n°");
        if (Numero != null)
        {
            var mot = E("article", n == Copie.Niveau.Entiere ? (Numero.Contains(" à ") || Numero.EndsWith(" et suivants") ? "articles" : "article") : "art.");
            string base_;
            if (Traite.Trouver(Code) is { } t)
            {
                bool alinea = t.Id == "preambule46";
                var nom = E("code:" + (Code ?? ""), n == Copie.Niveau.Courte ? t.Sigle : t.Nom);
                var lien = new[] { "Convention", "Charte", "Déclaration", "Constitution" }.Any(x => t.Nom.StartsWith(x)) ? "de la " : "du ";
                base_ = $"{(alinea ? (n == Copie.Niveau.Entiere ? (Numero.Contains(" à ") ? "alinéas" : "alinéa") : "al.") : mot)} {Numero} " + (n == Copie.Niveau.Entiere ? lien : "") + nom;
            }
            else if (NomCode is { } nomUe && Code?.StartsWith("ue:") == true)
            {
                string? surnom = null;
                if (nomUe.EndsWith(")"))
                {
                    int k = nomUe.LastIndexOf(" (", StringComparison.Ordinal);
                    if (k >= 0) surnom = nomUe[(k + 2)..^1];
                }
                string? sigle = surnom;
                if (surnom != null && ((surnom.Contains(' ') && !new[] { "Rome", "Bruxelles", "NIS", "DSP", "MIF", "Data" }.Any(surnom.StartsWith)) || char.IsLower(surnom[0]))) sigle = null;
                var court = sigle ?? nomUe.Replace("règlement", "règl.").Replace("directive", "dir.").Replace("décision-cadre", "déc.-cadre")
                    .Replace(surnom != null ? $" ({surnom})" : "\0", "");
                base_ = $"{mot} {Numero} " + (n == Copie.Niveau.Entiere ? (nomUe.StartsWith("règlement") ? "du " : "de la ") : "") + (n == Copie.Niveau.Courte ? court : nomUe.Replace(" n° ", $" {no} "));
            }
            else if (NomCode is { } nomLoi && new[] { "loi", "ordonnance", "décret", "Constitution" }.FirstOrDefault(x => nomLoi.StartsWith(x)) is { } type)
            {
                var bref = new Dictionary<string, string> { ["loi"] = "L.", ["ordonnance"] = "Ord.", ["décret"] = "Décr.", ["Constitution"] = "Const." }[type];
                perso.TryGetValue(Texte_.Plie(type), out var choisi);
                var suite = nomLoi[type.Length..].Replace(" n° ", $" {no} ");
                var texte = type == "Constitution" && choisi != null ? choisi : (choisi ?? (n == Copie.Niveau.Courte ? bref : type)) + suite;
                var lien = type switch { "ordonnance" => "de l'", "décret" => "du ", _ => "de la " };
                base_ = $"{mot} {Numero} " + (n == Copie.Niveau.Entiere ? lien : "") + texte;
            }
            else
            {
                var nom = E("code:" + (Code ?? ""), n == Copie.Niveau.Courte ? Copie.Sigles.GetValueOrDefault(Code ?? "") ?? NomCode ?? "" : NomCode ?? "");
                base_ = $"{mot} {Numero} " + (n == Copie.Niveau.Entiere ? "du " : "") + nom;
            }
            var l = new List<string> { base_.Trim(' ') };
            if (Precision != null) l.Add(Precision);
            return string.Join(", ", l);
        }
        string? p = Pourvoi != null ? $"{no} {Pourvoi}" : null;
        if (Juridiction is "CJUE" or "TUE" or "CEDH")
        {
            // « CJUE, 26 mars 2015, C More Entertainment AB contre Linus Sandberg, aff. C-279/13 », « CEDH, gr. ch., 10 nov. 2015, Couderc c. France, n° 40454/07 »
            // Avant le traité de Lisbonne, la Cour s'appelait CJCE et son Tribunal, TPICE.
            var ju = Juridiction;
            bool ancienne = string.CompareOrdinal(Date ?? "9", "2009-12-01") < 0;
            var sigle = ju switch { "CJUE" => ancienne ? "CJCE" : "CJUE", "TUE" => ancienne ? "TPICE" : "Trib. UE", _ => ju };
            var entier = (ancienne ? ju switch { "CJUE" => "Cour de justice des Communautés européennes", "TUE" => "Tribunal de première instance des Communautés européennes", _ => null } : null)
                ?? global::Oculuris.Reference.Juridictions.GetValueOrDefault(ju);
            string? f = Formation != null && Formation.ToLowerInvariant().Contains("grande") ? (n == Copie.Niveau.Entiere ? "grande chambre" : "gr. ch.") : null;
            bool jointes = Pourvoi != null && new[] { " et ", " à ", ", " }.Any(Pourvoi.Contains);
            string? num = Pourvoi == null ? null : ju == "CEDH" ? $"{no} {Pourvoi}"
                : (n == Copie.Niveau.Entiere ? (jointes ? "affaires jointes" : "affaire") : (jointes ? "aff. jtes" : "aff.")) + " " + Pourvoi;
            return string.Join(", ", new[] { E(ju, n == Copie.Niveau.Entiere ? entier ?? ju : sigle), n == Copie.Niveau.Courte ? null : f,
                Date != null ? Copie.Jour(Date, n != Copie.Niveau.Entiere) : null, n == Copie.Niveau.Courte ? null : Parties, num }.Where(x => x != null));
        }
        if (Juridiction is { } j)
        {
            var sigle = j switch { "CC" => "Cons. const.", "TC" => "T. confl.", _ => j };
            var tete = E(j, n == Copie.Niveau.Entiere ? global::Oculuris.Reference.Juridictions.GetValueOrDefault(j) ?? j : sigle) + (Ville != null ? (n == Copie.Niveau.Entiere ? " de " : " ") + Ville : "");
            string? choisie = Formation switch { "Assemblée" => perso.GetValueOrDefault("assemblee"), "Section" => perso.GetValueOrDefault("section"), _ => null };
            string? f = choisie != null ? null : Formation switch
            {
                "Assemblée" => n == Copie.Niveau.Entiere ? "assemblée" : "ass.",
                "Section" => n == Copie.Niveau.Entiere ? "section" : "sect.",
                _ => null,
            };
            return string.Join(", ", new[] { choisie ?? tete, f, Date != null ? Copie.Jour(Date, n != Copie.Niveau.Entiere) : null, p }.Where(x => x != null));
        }
        var chambre = Copie.Chambre.Trouver(Formation);
        var cass = E("cass", n == Copie.Niveau.Entiere ? "Cour de cassation" : "Cass.");
        string? choix = chambre != null ? perso.GetValueOrDefault("ch:" + chambre.Abrege) : null;
        switch (n)
        {
            case Copie.Niveau.Courte:
                {
                    var nom = chambre?.Court ?? "Cass.";
                    if (choix != null) nom = choix + (nom.EndsWith(",") ? "," : "");
                    else if (nom.StartsWith("Cass.")) nom = cass + nom[5..];
                    var tete = string.Join(" ", new[] { nom, Date != null ? Copie.Jour(Date, true) : null }.Where(x => x != null)).Trim(',', ' ');
                    return string.Join(", ", new[] { tete, p }.Where(x => x != null));
                }
            case Copie.Niveau.Abregee:
                return string.Join(", ", new[] { choix ?? string.Join(" ", new[] { cass, chambre?.Abrege }.Where(x => x != null)), Date != null ? Copie.Jour(Date, true) : null, p }.Where(x => x != null));
            default:
                {
                    var l = choix != null ? new List<string?> { choix } : new List<string?> { cass, chambre?.Entier };
                    l.Add(Date != null ? Copie.Jour(Date, false) : null);
                    l.Add(p);
                    return string.Join(", ", l.Where(x => x != null));
                }
        }
    }
}

/// <summary>Raccourci vers Texte, que le nom de la propriété Citation.Texte masque.</summary>
internal static class Texte_
{
    public static string Plie(string s) => Texte.Plie(s);
}

/// <summary>Réglages de l'onglet « Copiage » et mise en forme.</summary>
public sealed class Copie
{
    public enum Niveau { Courte, Abregee, Entiere }
    public static string Id(Niveau n) => n switch { Niveau.Courte => "courte", Niveau.Abregee => "abregee", _ => "entiere" };
    public static string Nom(Niveau n, bool arret) => n switch
    {
        Niveau.Courte => arret ? "Très abrégée (Com. 8 mars 2017)" : "Très abrégée (art. 1240 C. civ.)",
        Niveau.Abregee => arret ? "Abrégée (Cass. com., 8 mars 2017)" : "Abrégée (art. 1240 Code civil)",
        _ => arret ? "En entier (Cour de cassation, chambre…)" : "En entier (article 1240 du Code civil)",
    };

    public enum Place { Fin, Debut, Dessous, Aucune }
    public static readonly (Place place, string id, string nom)[] Places =
    {
        (Place.Fin, "fin", "À la fin, entre parenthèses"), (Place.Debut, "debut", "Au début, suivie de « : »"),
        (Place.Dessous, "dessous", "En dessous, après un tiret"), (Place.Aucune, "aucune", "Ne pas la mettre"),
    };

    public enum Format { Simple, Citation, Encadre }
    public static readonly (Format format, string id, string nom)[] Formats =
    {
        (Format.Simple, "simple", "Texte simple"), (Format.Citation, "citation", "Citation Notion"), (Format.Encadre, "encadre", "Encadré Notion"),
    };

    /// <summary>Couleurs de fond des encadrés. Notion nomme son vert « teal » en interne.</summary>
    public static readonly (string id, string nom)[] Couleurs =
    {
        ("default", "Sans couleur"), ("gray_background", "Gris"), ("brown_background", "Marron"), ("orange_background", "Orange"), ("yellow_background", "Jaune"),
        ("teal_background", "Vert"), ("blue_background", "Bleu"), ("purple_background", "Violet"), ("pink_background", "Rose"), ("red_background", "Rouge"),
    };

    public sealed record Encadre(string Icone, string Couleur = "gray_background");

    /// <summary>Le dernier emoji saisi, ou null s'il n'y en a pas : le champ n'en garde qu'un.</summary>
    public static string? Emoji(string s)
    {
        var e = StringInfo.GetTextElementEnumerator(s);
        string? dernier = null;
        while (e.MoveNext())
        {
            var g = (string)e.Current;
            foreach (var r in g.EnumerateRunes())
                if (r.Value == 0xFE0F || r.Value > 0x238C && (r.Value >= 0x2600 || r.Value is >= 0x2300 and < 0x2400) || r.Value >= 0x1F000) { dernier = g; break; }
        }
        return dernier;
    }

    public sealed record Element(string Id, string Nom);
    public sealed record Remplacement(string Element, string Texte);

    public static List<Element> Elements(bool arret, IEnumerable<CodeConnu> codes)
    {
        if (!arret)
            return new List<Element>
            {
                new("article", "Le mot « article »"), new("constitution", "Constitution"), new("loi", "Le mot « loi »"),
                new("ordonnance", "Le mot « ordonnance »"), new("decret", "Le mot « décret »"), new("numero", "Le signe « n° »"),
            }.Concat(codes.Select(c => new Element("code:" + c.Id, c.Nom))).ToList();
        return new List<Element> { new("cass", "Cour de cassation") }
            .Concat(Chambre.Toutes.Select(c => new Element("ch:" + c.Abrege, Texte.Capitale(c.Entier))))
            .Concat(new[] { "CC", "CE", "TC", "CAA", "CJUE", "TUE", "CEDH" }.Select(x => new Element(x, Oculuris.Reference.Juridictions.GetValueOrDefault(x) ?? x)))
            .Concat(new[] { new Element("assemblee", "Assemblée (Conseil d'État)"), new Element("section", "Section (Conseil d'État)"), new Element("numero", "Le signe « n° »") }).ToList();
    }

    /// <summary>Ce qui s'affiche pour cet élément sans remplacement : point de départ proposé dans le champ.</summary>
    public static string Usage(string element, Niveau n, IEnumerable<CodeConnu> codes)
    {
        bool entier = n == Niveau.Entiere, court = n == Niveau.Courte;
        if (element.StartsWith("code:"))
        {
            var id = element[5..];
            var nom = codes.FirstOrDefault(c => c.Id == id)?.Nom ?? "";
            return court ? Traite.Trouver(id)?.Sigle ?? Sigles.GetValueOrDefault(id) ?? nom : nom;
        }
        if (Chambre.Toutes.FirstOrDefault(c => "ch:" + c.Abrege == element) is { } ch)
            return court ? ch.Court.Trim(',') : entier ? "Cour de cassation, " + ch.Entier : "Cass. " + ch.Abrege;
        return element switch
        {
            "article" => entier ? "article" : "art.",
            "constitution" => (court ? "Const." : "Constitution") + " du 4 octobre 1958",
            "loi" => court ? "L." : "loi",
            "ordonnance" => court ? "Ord." : "ordonnance",
            "decret" => court ? "Décr." : "décret",
            "numero" => "n°",
            "cass" => entier ? "Cour de cassation" : "Cass.",
            "assemblee" => entier ? "Conseil d'État, assemblée" : "CE, ass.",
            "section" => entier ? "Conseil d'État, section" : "CE, sect.",
            _ => entier ? Oculuris.Reference.Juridictions.GetValueOrDefault(element) ?? element : element switch { "CC" => "Cons. const.", "TC" => "T. confl.", "TUE" => "Trib. UE", _ => element },
        };
    }

    /// <summary>Une référence qui contient cet élément, pour l'aperçu des réglages.</summary>
    public static Citation Exemple(string? element, bool arret, IEnumerable<CodeConnu> codes)
    {
        var e = element ?? "";
        if (!arret)
        {
            var c = new Citation { Texte = "Une servitude est une charge imposée sur un héritage pour l'usage et l'utilité d'un héritage appartenant à un autre propriétaire.", Lien = "https://www.legifrance.gouv.fr/…", Numero = "637", Code = "civ", NomCode = "Code civil" };
            switch (e)
            {
                case "constitution": c = c with { Texte = "Texte de l'article…", Numero = "55", NomCode = "Constitution du 4 octobre 1958" }; break;
                case "loi": case "numero": c = c with { Texte = "Texte de l'article…", Numero = "37", NomCode = "loi n° 91-647 du 10 juillet 1991" }; break;
                case "ordonnance": c = c with { Texte = "Texte de l'article…", Numero = "9", NomCode = "ordonnance n° 2016-131 du 10 février 2016" }; break;
                case "decret": c = c with { Texte = "Texte de l'article…", Numero = "12", NomCode = "décret n° 67-223 du 17 mars 1967" }; break;
                default:
                    if (e.StartsWith("code:") && e != "code:civ" && codes.FirstOrDefault(k => "code:" + k.Id == e) is { } k)
                        c = c with { Texte = "Texte de l'article…", Numero = Traite.Trouver(k.Id) == null ? "L. 111-1" : "6", Code = k.Id, NomCode = k.Nom };
                    break;
            }
            return c;
        }
        var a = new Citation { Texte = "Résumé de la décision…", Lien = "https://www.legifrance.gouv.fr/…", Formation = "Assemblée plénière", Date = "2006-10-06", Pourvoi = "05-13.255", Publication = "Publié au Bulletin" };
        if (Chambre.Toutes.FirstOrDefault(c => "ch:" + c.Abrege == e) is { } ch && ch.Abrege != "ass. plén.") a = a with { Formation = ch.Entier, Date = "2017-03-08", Pourvoi = "15-22.987" };
        if (e is "CE" or "assemblee" or "section")
            a = new Citation { Texte = a.Texte, Lien = a.Lien, Formation = e == "section" ? "Section" : "Assemblée", Date = "1989-10-20", Pourvoi = "108243", Publication = "Publié au recueil Lebon", Juridiction = "CE" };
        if (e is "CJUE" or "TUE" or "CEDH")
        {
            var (d, num, parties) = e switch { "CJUE" => ("2015-03-26", "C-279/13", "C More Entertainment"), "TUE" => ("2014-12-17", "T-201/11", "Si.mobil contre Commission"), _ => ("2015-11-10", "40454/07", "Couderc c. France") };
            a = new Citation { Texte = "Dispositif de l'arrêt…", Lien = e == "CEDH" ? "https://hudoc.echr.coe.int/…" : "https://eur-lex.europa.eu/…", Date = d, Pourvoi = num, Juridiction = e, Parties = parties };
        }
        if (e is "TC" or "CC" or "CAA")
            a = new Citation { Texte = a.Texte, Lien = a.Lien, Date = e == "CC" ? "1971-07-16" : "2003-07-07", Pourvoi = e switch { "CC" => "71-44 DC", "TC" => "3350", _ => "01PA03752" }, Juridiction = e, Ville = e == "CAA" ? "Paris" : null };
        return a;
    }

    public bool Personnalise;
    public List<Remplacement> Remplacements = new();

    /// <summary>Remplacements en vigueur ; une ligne laissée vide ne change rien.</summary>
    private Dictionary<string, string> Perso
    {
        get
        {
            var d = new Dictionary<string, string>();
            if (!Personnalise) return d;
            foreach (var r in Remplacements)
            {
                var t = r.Texte.Trim(' ', ',');
                if (t.Length > 0) d[r.Element] = t;
            }
            return d;
        }
    }
    public string Reference(Citation c) => c.Reference(Niveau_, Perso);

    public Encadre Cadre = new("📖");
    public Niveau Niveau_ = Niveau.Abregee;
    public Place Place_ = Place.Fin;
    public Format Format_ = Format.Simple;
    public bool Guillemets, Italique, Gras, Lien, Publication;

    /// <summary>Articles et arrêts ont chacun leurs réglages.</summary>
    public static Copie Reglages(bool arret)
    {
        var prefixe = arret ? "copie.arret." : "copie.article.";
        string Texte_(string c) => Preferences.Texte(prefixe + c) ?? Preferences.Texte("copie." + c) ?? "";
        bool Coche(string c) => Preferences.Existe(prefixe + c) ? Preferences.Booleen(prefixe + c) : Preferences.Booleen("copie." + c);
        var niveau = Texte_("niveau");
        return new Copie
        {
            Personnalise = Preferences.Booleen(prefixe + "personnalise"),
            Remplacements = Preferences.Objet<List<Remplacement>>(prefixe + "remplacements") ?? new(),
            Cadre = new Encadre(Preferences.Texte(prefixe + "icone") ?? (arret ? "⚖️" : "📖"), Couleurs.Any(x => x.id == Texte_("couleur")) ? Texte_("couleur") : "gray_background"),
            Niveau_ = niveau == "courte" ? Niveau.Courte : niveau == "entiere" ? Niveau.Entiere : Niveau.Abregee,
            Place_ = Places.FirstOrDefault(p => p.id == Texte_("place")).id != null ? Places.First(p => p.id == Texte_("place")).place : Place.Fin,
            Format_ = Formats.FirstOrDefault(p => p.id == Texte_("format")).id != null ? Formats.First(p => p.id == Texte_("format")).format : Format.Simple,
            Guillemets = Coche("guillemets"), Italique = Coche("italique"), Gras = Coche("gras"), Lien = Coche("lien"), Publication = Coche("publication"),
        };
    }

    public void Enregistrer(bool arret)
    {
        var prefixe = arret ? "copie.arret." : "copie.article.";
        Preferences.Ecrire(prefixe + "niveau", Id(Niveau_));
        Preferences.Ecrire(prefixe + "place", Places.First(p => p.place == Place_).id);
        Preferences.Ecrire(prefixe + "format", Formats.First(p => p.format == Format_).id);
        Preferences.Ecrire(prefixe + "icone", Cadre.Icone);
        Preferences.Ecrire(prefixe + "couleur", Cadre.Couleur);
        Preferences.Ecrire(prefixe + "personnalise", Personnalise);
        Preferences.Ecrire(prefixe + "remplacements", Remplacements);
        Preferences.Ecrire(prefixe + "guillemets", Guillemets);
        Preferences.Ecrire(prefixe + "italique", Italique);
        Preferences.Ecrire(prefixe + "gras", Gras);
        Preferences.Ecrire(prefixe + "lien", Lien);
        Preferences.Ecrire(prefixe + "publication", Publication);
    }

    /// <summary>Un bout de texte avec sa mise en forme.</summary>
    public sealed record Morceau(string Texte, bool Gras = false, bool Italique = false, string? Lien = null)
    {
        public bool Enrichi => Gras || Italique || Lien != null;
    }

    /// <summary>Ce qu'on dépose dans le presse-papiers ; chaque application prend le format le plus riche qu'elle comprend.</summary>
    public sealed record Depot(string Texte, string? Html = null, byte[]? Notion = null);

    /// <summary>Texte et référence dans l'ordre choisi, avant toute mise en forme propre à une application.</summary>
    public List<Morceau> Morceaux(Citation c)
    {
        var refe = Reference(c);
        if (Publication && c.EstArret && c.Publication is { } p) refe += ", " + Texte.Minuscule(p);
        bool seule = c.Texte.Length == 0;
        if (seule || Place_ == Place.Debut || Place_ == Place.Dessous) refe = Texte.Capitale(refe);
        var r = new Morceau(refe, Gras, false, Lien ? c.Lien : null);
        if (seule) return new List<Morceau> { r };
        var corps = new List<Morceau> { new(Insecables(c.Texte), false, Italique) };
        if (Guillemets) corps = new List<Morceau> { new("« ") }.Concat(corps).Append(new Morceau(" »")).ToList();
        return Place_ switch
        {
            Place.Fin => corps.Concat(new[] { new Morceau(" ("), r, new Morceau(")") }).ToList(),
            Place.Debut => new[] { r, new Morceau(" : ") }.Concat(corps).ToList(),
            Place.Dessous => corps.Concat(new[] { new Morceau("\n— "), r }).ToList(),
            _ => corps,
        };
    }

    public Depot Composer(Citation c)
    {
        var m = Morceaux(c);
        if (Format_ == Format.Simple)
        {
            var brut = string.Concat(m.Select(x => x.Texte));
            if (!m.Any(x => x.Enrichi) && !brut.Contains('\t')) return new Depot(brut);
            var html = Rendre(m, (t, x) =>
            {
                var h = Echapper(t);
                if (x.Lien != null) h = $"<a href=\"{Echapper(x.Lien)}\">{h}</a>";
                if (x.Italique) h = $"<i>{h}</i>";
                return x.Gras ? $"<b>{h}</b>" : h;
            });
            var corps = new StringBuilder();
            foreach (var p in Tableaux.Parties(string.Join("\n", html)))
            {
                if (p.tableau) corps.Append(Tableaux.Html(p.lignes));
                else foreach (var l in p.lignes) corps.Append("<p>").Append(l).Append("</p>");
            }
            return new Depot(brut, "<meta charset=\"utf-8\">" + corps);
        }
        var markdown = Rendre(m, (t, x) =>
        {
            var coeur = t.Trim(' ');
            if (coeur.Length == 0) return t;
            int ou = t.IndexOf(coeur, StringComparison.Ordinal);
            var h = coeur.Replace("*", "\\*");
            if (x.Lien != null) h = $"[{h}]({x.Lien})";
            if (x.Italique) h = $"*{h}*";
            if (x.Gras) h = $"**{h}**";
            return t[..ou] + h + t[(ou + coeur.Length)..];
        });
        var citation = string.Join("  \n", markdown.Select(l => "> " + Tableaux.EnLigne(l)));
        return new Depot(citation, null, Notion.Bloc(m, Format_ == Format.Encadre ? Cadre : null));
    }

    /// <summary>Applique <paramref name="f"/> à chaque bout, sans jamais faire courir une balise d'un paragraphe à l'autre.</summary>
    private static List<string> Rendre(List<Morceau> m, Func<string, Morceau, string> f)
    {
        var tout = string.Concat(m.Select(x => string.Join("\n", x.Texte.Split('\n').Select(ligne =>
            string.Join("\t", ligne.Split('\t').Select(c => c.Length == 0 ? "" : f(c, x)))))));
        return tout.Split('\n').Where(l => l.Trim(' ', '\t').Length > 0).ToList();
    }

    /// <summary>Évite qu'un « ; » se retrouve seul en début de ligne.</summary>
    public static string Insecables(string s) => Regex.Replace(s, " ([;:!?»])", " $1").Replace("« ", "« ");

    private static string Echapper(string s) => s.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;");

    /// <summary>« 2017-03-08 » devient « 8 mars 2017 », avec le mois abrégé si <paramref name="court"/>.</summary>
    public static string? Jour(string iso, bool court)
    {
        var p = (iso.Length > 10 ? iso[..10] : iso).Split('-').Select(x => int.TryParse(x, out var v) ? (int?)v : null).Where(x => x != null).Select(x => x!.Value).ToArray();
        if (p.Length != 3 || p[1] < 1 || p[1] > 12) return null;
        var mois = court ? new[] { "janv.", "févr.", "mars", "avr.", "mai", "juin", "juill.", "août", "sept.", "oct.", "nov.", "déc." }
            : new[] { "janvier", "février", "mars", "avril", "mai", "juin", "juillet", "août", "septembre", "octobre", "novembre", "décembre" };
        return $"{(p[2] == 1 ? "1er" : p[2].ToString())} {mois[p[1] - 1]} {p[0]}";
    }

    public sealed record Chambre(string[] Signes, string Court, string Abrege, string Entier)
    {
        public static readonly Chambre[] Toutes =
        {
            new(new[] { "pleniere", "pl" }, "Cass., ass. plén.,", "ass. plén.", "assemblée plénière"),
            new(new[] { "reunies" }, "Cass., ch. réun.,", "ch. réun.", "chambres réunies"),
            new(new[] { "mixte", "mi" }, "Cass., ch. mixte,", "ch. mixte", "chambre mixte"),
            new(new[] { "premiere chambre civile", "1re chambre civile", "civ1" }, "Civ. 1re,", "civ. 1re", "première chambre civile"),
            new(new[] { "deuxieme chambre civile", "2e chambre civile", "civ2" }, "Civ. 2e,", "civ. 2e", "deuxième chambre civile"),
            new(new[] { "troisieme chambre civile", "3e chambre civile", "civ3" }, "Civ. 3e,", "civ. 3e", "troisième chambre civile"),
            new(new[] { "commerciale", "comm" }, "Com.", "com.", "chambre commerciale"),
            new(new[] { "sociale", "soc" }, "Soc.", "soc.", "chambre sociale"),
            new(new[] { "criminelle", "cr" }, "Crim.", "crim.", "chambre criminelle"),
            new(new[] { "requetes" }, "Req.", "req.", "chambre des requêtes"),
            new(new[] { "civile" }, "Civ.", "civ.", "chambre civile"),
        };

        public static Chambre? Trouver(string? formation)
        {
            var f = Texte.Plie(formation ?? "");
            return Toutes.FirstOrDefault(c => c.Signes.Any(s => s == f || (s.Length > 4 && f.Contains(s))));
        }
    }

    public static readonly Dictionary<string, string> Sigles = new()
    {
        ["civ"] = "C. civ.", ["cpc"] = "C. pr. civ.", ["cpp"] = "C. pr. pén.", ["cpce"] = "C. pr. exéc.", ["ccp"] = "CCP", ["com"] = "C. com.", ["cp"] = "C. pén.", ["trav"] = "C. trav.",
        ["cpi"] = "CPI", ["conso"] = "C. consom.", ["assur"] = "C. assur.", ["mut"] = "C. mut.", ["css"] = "CSS", ["cmf"] = "C. mon. fin.", ["cgi"] = "CGI", ["lpf"] = "LPF", ["cibs"] = "CIBS", ["defense"] = "C. défense", ["douanes"] = "C. douanes", ["expro"] = "C. expr.", ["forest"] = "C. for.",
        ["cjf"] = "CJF", ["cjm"] = "CJM", ["minier"] = "C. minier", ["penit"] = "C. pénit.", ["cpcmr"] = "C. pens. retr.", ["cpmivg"] = "C. pens. mil.", ["postes"] = "CPCE", ["rech"] = "C. rech.",
        ["servnat"] = "C. serv. nat.", ["tour"] = "C. tourisme", ["voirie"] = "C. voirie routière", ["artis"] = "C. artisanat", ["avia"] = "C. aviation", ["cine"] = "CCIA", ["legion"] = "C. légion d'honneur",
        ["ports"] = "C. ports mar.", ["dometat"] = "C. dom. État", ["domfluv"] = "C. dom. publ. fluv.", ["marins"] = "C. pens. retr. marins", ["instmon"] = "C. inst. mon.", ["archi"] = "C. déont. arch.",
        ["cfas"] = "CFAS", ["cdpmm"] = "CDPMM", ["commnc"] = "C. communes Nouvelle-Calédonie", ["communes"] = "C. communes", ["travmar"] = "C. trav. mar.",
        ["csp"] = "CSP",
        ["cch"] = "CCH", ["urb"] = "C. urb.", ["env"] = "C. envir.", ["route"] = "C. route", ["cja"] = "CJA", ["coj"] = "COJ", ["crpa"] = "CRPA", ["cgct"] = "CGCT", ["cgppp"] = "CGPPP",
        ["cgfp"] = "CGFP", ["casf"] = "CASF", ["ceseda"] = "CESEDA", ["csi"] = "CSI", ["cjpm"] = "CJPM", ["rur"] = "C. rur.", ["educ"] = "C. éduc.", ["patr"] = "C. patr.",
        ["transp"] = "C. transp.", ["energ"] = "C. énergie", ["sport"] = "C. sport", ["elec"] = "C. élect.",
    };
}

/// <summary>Blocs Notion déposés comme le ferait Notion lui-même dans un navigateur. Format interne, non documenté : il peut changer.</summary>
public static class Notion
{
    public const string Type = "text/_notion-blocks-v3-production";

    public static byte[]? Bloc(List<Copie.Morceau> m, Copie.Encadre? e)
    {
        var format = new JsonObject();
        if (e != null)
        {
            if (e.Icone.Length > 0) format["page_icon"] = e.Icone;
            if (e.Couleur != "default") format["block_color"] = e.Couleur;
        }
        string Id() => Guid.NewGuid().ToString().ToLowerInvariant();
        string id = Id(), parent = Id(), espace = Id(), auteur = Id();
        var titre = new JsonArray();
        foreach (var x in m)
        {
            var styles = new JsonArray();
            if (x.Gras) styles.Add(new JsonArray("b"));
            if (x.Italique) styles.Add(new JsonArray("i"));
            if (x.Lien != null) styles.Add(new JsonArray("a", x.Lien));
            titre.Add(styles.Count == 0 ? new JsonArray(Tableaux.EnLigne(x.Texte)) : new JsonArray(Tableaux.EnLigne(x.Texte), styles));
        }
        long maintenant = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var bloc = new JsonObject
        {
            ["id"] = id, ["space_id"] = espace, ["version"] = 1, ["type"] = e == null ? "quote" : "callout", ["properties"] = new JsonObject { ["title"] = titre },
            ["format"] = format, ["created_time"] = maintenant, ["last_edited_time"] = maintenant, ["parent_id"] = parent, ["parent_table"] = "block", ["alive"] = true,
            ["created_by_table"] = "notion_user", ["created_by_id"] = auteur, ["last_edited_by_table"] = "notion_user", ["last_edited_by_id"] = auteur,
        };
        var racine = new JsonObject
        {
            ["blocks"] = new JsonArray(new JsonObject
            {
                ["blockId"] = id,
                ["blockSubtree"] = new JsonObject { ["__version__"] = 3, ["block"] = new JsonObject { [id] = new JsonObject { ["value"] = bloc } } },
            }),
            ["action"] = "copy", ["wasContiguousSelection"] = true,
        };
        return Conteneur(new[] { (Type, racine.ToJsonString()) });
    }

    /// <summary>Conteneur des formats propres au web dans Chromium : taille, nombre d'entrées, puis des chaînes UTF-16 alignées sur 4 octets.</summary>
    public static byte[] Conteneur(IEnumerable<(string cle, string valeur)> entrees)
    {
        var liste = entrees.ToList();
        var corps = new MemoryStream();
        var w = new BinaryWriter(corps);
        w.Write((uint)liste.Count);
        foreach (var (cle, valeur) in liste)
            foreach (var s in new[] { cle, valeur })
            {
                w.Write((uint)s.Length);
                w.Write(Encoding.Unicode.GetBytes(s));
                while (corps.Length % 4 != 0) w.Write((byte)0);
            }
        w.Flush();
        var resultat = new MemoryStream();
        var e = new BinaryWriter(resultat);
        e.Write((uint)corps.Length);
        e.Write(corps.ToArray());
        e.Flush();
        return resultat.ToArray();
    }
}
