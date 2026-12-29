using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading;

namespace Oculuris;

/// <summary>Une erreur dont le message s'affiche tel quel (« le serveur a répondu par l'erreur 503 »).</summary>
public sealed class Erreur : Exception
{
    public Erreur(string message) : base(message) { }
}

/// <summary>Dossiers d'Oculuris sur ce PC.</summary>
public static class Dossiers
{
    /// <summary>%LOCALAPPDATA%\Oculuris : les bases officielles pèsent plusieurs gigaoctets, elles n'ont pas à suivre un profil itinérant.</summary>
    /// <summary>OCULURIS_DONNEES : un autre dossier, pour les essais qui partent d'un PC sans aucune source.</summary>
    public static string Racine { get; } = Environment.GetEnvironmentVariable("OCULURIS_DONNEES") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Oculuris");
    public static string Programme { get; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Oculuris");
    public static string Caches => Path.Combine(Racine, "Caches");
}

/// <summary>Les réglages, gardés dans un fichier JSON : l'équivalent des préférences du Mac (mêmes noms de clés).</summary>
public static class Preferences
{
    private static readonly object verrou = new();
    /// <summary>OCULURIS_REGLAGES : un autre fichier, pour les essais qui ne doivent pas lire ni toucher les réglages de l'utilisateur.</summary>
    private static readonly string fichier = Environment.GetEnvironmentVariable("OCULURIS_REGLAGES") ?? Path.Combine(Dossiers.Racine, "reglages.json");
    private static JsonObject? valeurs;
    private static Timer? ecriture;

    private static JsonObject Valeurs
    {
        get
        {
            if (valeurs != null) return valeurs;
            try { valeurs = JsonNode.Parse(File.ReadAllText(fichier)) as JsonObject; } catch { }
            return valeurs ??= new JsonObject();
        }
    }

    public static bool Existe(string cle) { lock (verrou) return Valeurs.ContainsKey(cle) && Valeurs[cle] != null; }

    public static JsonNode? Brut(string cle) { lock (verrou) return Valeurs.TryGetPropertyValue(cle, out var n) ? n?.DeepClone() : null; }

    public static bool Booleen(string cle, bool defaut = false)
    {
        lock (verrou)
        {
            try { return Valeurs[cle] is JsonValue v && v.TryGetValue(out bool b) ? b : defaut; } catch { return defaut; }
        }
    }

    public static double Nombre(string cle, double defaut) => Nombre(cle) ?? defaut;

    public static double? Nombre(string cle)
    {
        lock (verrou)
        {
            if (Valeurs[cle] is not JsonValue v) return null;
            if (v.TryGetValue(out double d)) return d;
            if (v.TryGetValue(out int i)) return i;
            if (v.TryGetValue(out long l)) return l;
            return null;
        }
    }

    public static string? Texte(string cle) { lock (verrou) return Valeurs[cle] is JsonValue v && v.TryGetValue(out string? s) ? s : null; }

    public static T? Objet<T>(string cle)
    {
        lock (verrou)
        {
            var n = Valeurs[cle];
            if (n == null) return default;
            try { return n.Deserialize<T>(Json.Options); } catch { return default; }
        }
    }

    public static void Ecrire(string cle, object? valeur)
    {
        lock (verrou)
        {
            Valeurs[cle] = valeur == null ? null : JsonSerializer.SerializeToNode(valeur, valeur.GetType(), Json.Options);
            if (valeur == null) Valeurs.Remove(cle);
            Programmer();
        }
    }

    /// <summary>Plusieurs réglages changés d'un coup ne font qu'une écriture sur le disque.</summary>
    private static void Programmer()
    {
        ecriture ??= new Timer(_ => Enregistrer(), null, Timeout.Infinite, Timeout.Infinite);
        ecriture.Change(300, Timeout.Infinite);
    }

    public static void Enregistrer()
    {
        lock (verrou)
        {
            if (valeurs == null) return;
            try
            {
                Directory.CreateDirectory(Dossiers.Racine);
                var provisoire = fichier + ".tmp";
                File.WriteAllText(provisoire, valeurs.ToJsonString(new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
                File.Move(provisoire, fichier, true);
            }
            catch { }
        }
    }
}

public static class Json
{
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        PropertyNameCaseInsensitive = true,
        NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowReadingFromString,
    };
}

/// <summary>Dates et textes, comme dans Sources.swift.</summary>
public static class Dates
{
    private static readonly TimeZoneInfo paris = TrouverParis();
    private static TimeZoneInfo TrouverParis()
    {
        foreach (var id in new[] { "Romance Standard Time", "Europe/Paris" })
            try { return TimeZoneInfo.FindSystemTimeZoneById(id); } catch { }
        return TimeZoneInfo.Local;
    }

    /// <summary>« 12 janv. 2022 » ou « 12/01/2022 » devient « 2022-01-12 ».</summary>
    public static string? DateISO(string s)
    {
        var t = Texte.SansAccents(s.ToLowerInvariant());
        var p = t.Split(new[] { ' ', '/', '.', '\t', '\n', '\r', ' ' }, StringSplitOptions.RemoveEmptyEntries);
        if (p.Length != 3) return null;
        var chiffres = new string(p[0].TakeWhile(char.IsDigit).ToArray());
        if (!int.TryParse(chiffres, out int j) || !int.TryParse(p[2], out int a)) return null;
        var mois = new[] { "janv", "fev", "mars", "avr", "mai", "juin", "juil", "aout", "sept", "oct", "nov", "dec" };
        int m;
        if (!int.TryParse(p[1], out m))
        {
            var i = Array.FindIndex(mois, x => p[1].StartsWith(x));
            if (i < 0) return null;
            m = i + 1;
        }
        return $"{a:D4}-{m:D2}-{j:D2}";
    }

    public static DateTime EnFrance(DateTime d) => TimeZoneInfo.ConvertTimeFromUtc(d.ToUniversalTime(), paris);

    public static string JourISO(DateTime d) => EnFrance(d).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    public static string JourISO(double millisecondes) => JourISO(DateTimeOffset.FromUnixTimeMilliseconds((long)millisecondes).UtcDateTime);
    public static string Aujourdhui() => JourISO(DateTime.UtcNow);

    /// <summary>« 2006-10-06 » devient « 6 octobre 2006 ».</summary>
    public static string? DateLisible(string iso)
    {
        var morceaux = (iso.Length > 10 ? iso[..10] : iso).Split('-');
        var p = morceaux.Select(x => int.TryParse(x, out var n) ? (int?)n : null).Where(x => x != null).Select(x => x!.Value).ToArray();
        var mois = new[] { "janvier", "février", "mars", "avril", "mai", "juin", "juillet", "août", "septembre", "octobre", "novembre", "décembre" };
        if (p.Length != 3 || p[1] < 1 || p[1] > 12) return null;
        return $"{(p[2] == 1 ? "1er" : p[2].ToString())} {mois[p[1] - 1]} {p[0]}";
    }

    /// <summary>Horodatage des archives de la DILA : « 20261218-213045 », heure de Paris.</summary>
    public static DateTime? LireHorodatage(string s)
    {
        if (!DateTime.TryParseExact(s, "yyyyMMdd-HHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)) return null;
        return TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(d, DateTimeKind.Unspecified), paris);
    }

    public static string Horodatage(DateTime d) => EnFrance(d).ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
}

public static class Texte
{
    /// <summary>Comme folding(.diacriticInsensitive) de Foundation.</summary>
    public static string SansAccents(string s)
    {
        var d = s.Normalize(NormalizationForm.FormD);
        var b = new StringBuilder(d.Length);
        foreach (var c in d)
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) b.Append(c);
        return b.ToString().Normalize(NormalizationForm.FormC);
    }

    /// <summary>Sans accents et en minuscules.</summary>
    public static string Plie(string s) => SansAccents(s).ToLowerInvariant();

    public static string Tronquer(string s, int n) => s.Length > n ? s[..n] : s;

    /// <summary>Première lettre en majuscule.</summary>
    public static string Capitale(string s) => s.Length == 0 ? s : char.ToUpper(s[0]) + s[1..];
    public static string Minuscule(string s) => s.Length == 0 ? s : char.ToLower(s[0]) + s[1..];

    /// <summary>« 1,2 Go », comme ByteCountFormatter (base 1000).</summary>
    public static string Taille(long octets)
    {
        var fr = CultureInfo.GetCultureInfo("fr-FR");
        if (octets < 1000) return octets == 0 ? "Zéro ko" : $"{octets} octets";
        string[] unites = { "ko", "Mo", "Go", "To" };
        double v = octets / 1000.0;
        int i = 0;
        while (v >= 1000 && i < unites.Length - 1) { v /= 1000; i++; }
        return (v >= 100 || i == 0 ? Math.Round(v).ToString("0", fr) : v.ToString(i == 1 ? "0.#" : "0.##", fr)) + " " + unites[i];
    }

    public static string Nombre(int n) => n.ToString("N0", CultureInfo.GetCultureInfo("fr-FR"));

    /// <summary>Retire les blancs (espaces, retours, insécables) au début et à la fin.</summary>
    public static string Rogner(string s) => s.Trim(' ', '\t', '\n', '\r', ' ', ' ', '\v', '\f', '\u2028', '\u2029');

    public static Regex Re(string motif, RegexOptions o = RegexOptions.None) => new(motif, o | RegexOptions.CultureInvariant);
}

/// <summary>Retire les balises HTML en gardant les paragraphes : port fidèle de Nettoyage (Sources.swift).</summary>
public static class Nettoyage
{
    private static readonly (string, string)[] entites = { ("&nbsp;", " "), ("&#160;", " "), ("&lt;", "<"), ("&gt;", ">"), ("&quot;", "\""), ("&#39;", "'"), ("&apos;", "'"), ("&amp;", "&") };
    private static readonly string[] coupures = { "/p", "/div", "/li", "/tr" };

    private static bool EstEspace(char c) => c is ' ' or '\t' or '\n' or '\f' or '\r' or ' ' or ' ' or (>= ' ' and <= ' ') or '\u2028' or '\u2029' or ' ' or ' ' or '　';

    private static bool EstCoupure(string s, int a, int b)
    {
        var x = s.Substring(a, b - a).ToLowerInvariant();
        if (coupures.Contains(x)) return true;
        if (x.Length < 2 || !x.StartsWith("br")) return false;
        int k = 2;
        while (k < x.Length && EstEspace(x[k])) k++;
        if (k < x.Length && x[k] == '/') k++;
        return k == x.Length;
    }

    public static string Brut(string html)
    {
        // 1. Fins de ligne d'abord : un « < » isolé dans le texte ne doit pas avaler la balise qui le suit.
        var u = new StringBuilder(html.Length);
        for (int i = 0; i < html.Length; i++)
        {
            char c = html[i];
            if (c == '\r') continue;
            if (c == '<' && i + 1 < html.Length && (html[i + 1] == '/' || html[i + 1] == 'b' || html[i + 1] == 'B'))
            {
                int fin = i + 1;
                while (fin < html.Length && html[fin] != '>' && html[fin] != '<') fin++;
                if (fin < html.Length && html[fin] == '>' && EstCoupure(html, i + 1, fin))
                {
                    u.Append('\n');
                    i = fin;
                    continue;
                }
            }
            u.Append(c);
        }
        // 2. Autres balises et caractères codés.
        var s = u.ToString();
        var t = new StringBuilder(s.Length);
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            if (c == '<' && i + 1 < s.Length && ((s[i + 1] >= 'A' && s[i + 1] <= 'Z') || (s[i + 1] >= 'a' && s[i + 1] <= 'z') || s[i + 1] == '/' || s[i + 1] == '!'))
            {
                int fin = i + 1;
                while (fin < s.Length && s[fin] != '>') fin++;
                if (fin < s.Length) { i = fin; continue; }
            }
            if (c == '&')
            {
                bool fait = false;
                foreach (var (code, valeur) in entites)
                    if (string.CompareOrdinal(s, i, code, 0, code.Length) == 0) { t.Append(valeur); i += code.Length - 1; fait = true; break; }
                if (fait) continue;
            }
            t.Append(c);
        }
        // 3. Une ligne vide entre les alinéas, quels que soient les blancs du fichier.
        s = t.ToString();
        var r = new StringBuilder(s.Length + 16);
        for (int i = 0; i < s.Length;)
        {
            if (s[i] != '\n') { r.Append(s[i]); i++; continue; }
            while (r.Length > 0 && (r[^1] == ' ' || r[^1] == '\t')) r.Length--;
            r.Append("\n\n");
            i++;
            while (i < s.Length && EstEspace(s[i])) i++;
        }
        return Rogner(r.ToString());
    }

    private static string Rogner(string s)
    {
        int a = 0, b = s.Length;
        bool Blanc(char c) => c == '\v' || c == '\u0085' || EstEspace(c);
        while (a < b && Blanc(s[a])) a++;
        while (b > a && Blanc(s[b - 1])) b--;
        return s[a..b];
    }

    /// <summary>Pour les décisions : les blancs du fichier ne comptent pas, et les entités y sont parfois codées deux fois (« &amp;amp;nbsp; »).</summary>
    public static string Decision(string html)
    {
        var t = new StringBuilder(html.Length);
        for (int i = 0; i < html.Length; i++)
        {
            if (html[i] == '&' && string.CompareOrdinal(html, i, "&amp;", 0, 5) == 0) { t.Append('&'); i += 4; continue; }
            t.Append(html[i] is '\n' or '\t' ? ' ' : html[i]);
        }
        var b = Brut(t.ToString());
        var r = new StringBuilder(b.Length);
        foreach (var c in b)
        {
            if (c == ' ' || c == ' ')
            {
                if (r.Length > 0 && r[^1] != ' ' && r[^1] != '\n') r.Append(' ');
                else if (r.Length == 0) r.Append(' ');
            }
            else r.Append(c);
        }
        return r.ToString();
    }
}

public static class Html
{
    public static string TexteBrut(string html) => Nettoyage.Brut(html);
}
