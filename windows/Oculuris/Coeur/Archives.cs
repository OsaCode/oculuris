using System;
using System.Collections.Generic;
using System.Formats.Tar;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Data.Sqlite;

namespace Oculuris;

/// <summary>Ce que l'on peut garder sur le PC, dans l'ordre de la hiérarchie des normes.</summary>
public enum PartieLocale { Constit, Const58, Cedh, Traites, Ue, Codes, Lois, Concorde, Cjue, CjueTextes, Edh, EdhTextes, Ce, Caa, Cass, Inca }

public static class Parties
{
    public static readonly PartieLocale[] Toutes = Enum.GetValues<PartieLocale>();

    public static string Id(this PartieLocale p) => p.ToString().ToLowerInvariant();
    public static PartieLocale? Lire(string s) => Toutes.Cast<PartieLocale?>().FirstOrDefault(p => p!.Value.Id() == s);

    public static string Nom(this PartieLocale p) => p switch
    {
        PartieLocale.Constit => "Conseil constitutionnel",
        PartieLocale.Const58 => "Constitution de 1958",
        PartieLocale.Cedh => "Convention européenne des droits de l'homme",
        PartieLocale.Traites => "traités et Charte de l'Union européenne",
        PartieLocale.Ue => "règlements et directives de l'Union européenne",
        PartieLocale.Codes => "codes",
        PartieLocale.Lois => "lois",
        PartieLocale.Concorde => "anciens numéros d'articles",
        PartieLocale.Ce => "Conseil d'État et Tribunal des conflits",
        PartieLocale.Caa => "cours administratives d'appel",
        PartieLocale.Cass => "arrêts publiés de la Cour de cassation",
        PartieLocale.Cjue => "liste des arrêts de la CJUE",
        PartieLocale.CjueTextes => "textes des arrêts de la CJUE",
        PartieLocale.Edh => "liste des arrêts de la CourEDH",
        PartieLocale.EdhTextes => "textes des arrêts de la CourEDH",
        _ => "arrêts inédits de la Cour de cassation",
    };

    private static readonly PartieLocale[] parDefaut = { PartieLocale.Constit, PartieLocale.Const58, PartieLocale.Cedh, PartieLocale.Traites, PartieLocale.Ue, PartieLocale.Codes, PartieLocale.Lois, PartieLocale.Concorde, PartieLocale.Cjue, PartieLocale.CjueTextes, PartieLocale.Edh, PartieLocale.EdhTextes, PartieLocale.Cass };

    /// <summary>Case cochée dans les réglages. Elle ne prend effet qu'au clic sur le bouton de téléchargement.</summary>
    public static bool Choisie(this PartieLocale p) => Preferences.Existe("source." + p.Id()) ? Preferences.Booleen("source." + p.Id()) : parDefaut.Contains(p);
    public static void Choisir(this PartieLocale p, bool v) => Preferences.Ecrire("source." + p.Id(), v);

    public static HashSet<PartieLocale> Choisies
    {
        get
        {
            var l = Toutes.Where(Choisie).ToHashSet();
            // Les textes se rangent d'après la liste.
            if (l.Contains(PartieLocale.CjueTextes)) l.Add(PartieLocale.Cjue);
            if (l.Contains(PartieLocale.EdhTextes)) l.Add(PartieLocale.Edh);
            if (!l.Contains(PartieLocale.Codes) && !l.Contains(PartieLocale.Lois)) l.Remove(PartieLocale.Concorde);
            return l;
        }
    }
}

public abstract record EtapeBase
{
    public sealed record Telechargement(long Recus, long? Total) : EtapeBase;
    /// <summary><c>Part</c> : portion de l'archive déjà lue, de 0 à 1.</summary>
    public sealed record Lecture(int Articles, double Part) : EtapeBase;
    public sealed record Finition : EtapeBase;
    public sealed record MisesAJour(int Faites, int Total) : EtapeBase;
}

/// <summary>Annulation d'une installation en cours, transmise au fil des appels.</summary>
public static class Annulation
{
    private static readonly AsyncLocal<CancellationToken> jeton = new();
    public static CancellationToken Jeton { get => jeton.Value; set => jeton.Value = value; }
    public static void Verifier() => jeton.Value.ThrowIfCancellationRequested();
}

/// <summary>Accès au réseau, partagé par toute l'application.</summary>
/// <summary>Compte chaque requête partie sur internet : les essais vérifient ainsi que rien ne part sans un clic.</summary>
public sealed class Compteur : DelegatingHandler
{
    public static readonly System.Collections.Concurrent.ConcurrentQueue<string> Adresses = new();
    protected override HttpResponseMessage Send(HttpRequestMessage q, CancellationToken j) { Adresses.Enqueue(q.RequestUri?.ToString() ?? ""); return base.Send(q, j); }
    protected override System.Threading.Tasks.Task<HttpResponseMessage> SendAsync(HttpRequestMessage q, CancellationToken j) { Adresses.Enqueue(q.RequestUri?.ToString() ?? ""); return base.SendAsync(q, j); }
}

public static class Reseau
{
    /// <summary>Oculuris se présente sous son nom : les sites officiels sont ouverts à la réutilisation.</summary>
    public const string Agent = "Oculuris (https://github.com/OsaCode/oculuris)";

    public static readonly HttpClient Client = Creer();

    private static HttpClient Creer()
    {
        var h = new SocketsHttpHandler { AutomaticDecompression = DecompressionMethods.All, PooledConnectionLifetime = TimeSpan.FromMinutes(5), ConnectTimeout = TimeSpan.FromSeconds(30) };
        var c = new HttpClient(new Compteur { InnerHandler = h }) { Timeout = Timeout.InfiniteTimeSpan };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("Oculuris/" + Version.Courante);
        return c;
    }

    /// <summary>Message lisible pour une réponse en erreur.</summary>
    public static string Statut(int statut) => statut is 401 or 403 ? "accès refusé (identifiants ou conditions d'utilisation à valider sur PISTE)" : $"le serveur a répondu par l'erreur {statut}";

    /// <summary>Lecture synchrone, pour les tâches de fond. Réessaie <paramref name="essais"/> fois.</summary>
    public static byte[] Lire(string url, int secondes = 90, int essais = 3, string? agent = null, IEnumerable<(string, string)>? entetes = null)
    {
        Exception? derniere = null;
        for (int i = 0; i < essais; i++)
        {
            Annulation.Verifier();
            try
            {
                using var q = new HttpRequestMessage(HttpMethod.Get, url);
                if (agent != null) { q.Headers.UserAgent.Clear(); q.Headers.TryAddWithoutValidation("User-Agent", agent); }
                foreach (var (k, v) in entetes ?? Array.Empty<(string, string)>()) q.Headers.TryAddWithoutValidation(k, v);
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(Annulation.Jeton);
                cts.CancelAfter(TimeSpan.FromSeconds(secondes));
                using var r = Client.Send(q, HttpCompletionOption.ResponseContentRead, cts.Token);
                if (!r.IsSuccessStatusCode) throw new Erreur(Statut((int)r.StatusCode));
                using var flux = r.Content.ReadAsStream(cts.Token);
                var m = new MemoryStream();
                flux.CopyTo(m);
                return m.ToArray();
            }
            catch (OperationCanceledException) when (Annulation.Jeton.IsCancellationRequested) { throw; }
            catch (Exception e)
            {
                derniere = e;
                if (e is Erreur er && er.Message.Contains("erreur 4")) break;
                if (i + 1 < essais) Thread.Sleep(1500);
            }
        }
        throw derniere is Erreur ? derniere : new Erreur("le site officiel ne répond pas");
    }

    public static string LireTexte(string url, int secondes = 90, int essais = 3, string? agent = null) => Encoding.UTF8.GetString(Lire(url, secondes, essais, agent));
}

/// <summary>Une base tirée des archives publiées par la DILA : téléchargement, lecture et rangement dans un fichier SQLite.</summary>
public abstract class SourceOfficielle
{
    public abstract string Dossier { get; }
    public abstract string Source { get; }
    public abstract string NomFichier { get; }
    public abstract HashSet<PartieLocale> Parties { get; }
    public abstract void Actualiser(bool complete, HashSet<PartieLocale> voulues, Action<EtapeBase> progres);

    public string Fichier => Path.Combine(Dossier, NomFichier);
    public bool Installee => File.Exists(Fichier);
    public long Octets => Taille(Fichier);
    /// <summary>Jour de la dernière archive intégrée.</summary>
    public DateTime? Date => Horodatage is { } h ? Dates.LireHorodatage(h) : null;

    public void Supprimer()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(Dossier)) Directory.Delete(Dossier, true);
    }

    public string? Horodatage
    {
        get
        {
            if (!Installee) return null;
            try { using var db = new Sqlite(Fichier, false); return db.Lignes("SELECT valeur FROM infos WHERE cle='archive'", Array.Empty<string>(), l => l.Texte(0)).FirstOrDefault(); }
            catch { return null; }
        }
    }

    public double EcartEnJours(string a, string b)
    {
        if (Dates.LireHorodatage(a) is not { } x || Dates.LireHorodatage(b) is not { } y) return double.PositiveInfinity;
        return (y - x).TotalDays;
    }

    /// <summary>Horodatages de l'archive complète la plus récente et des mises à jour.</summary>
    public (string globale, List<string> quotidiennes) ListerArchives(string fonds)
    {
        var page = Reseau.LireTexte(Source, 60);
        List<string> Archives(string prefixe) => Regex.Matches(page, prefixe + @"_(\d{8}-\d{6})\.tar\.gz").Select(m => m.Groups[1].Value).Distinct().OrderBy(x => x, StringComparer.Ordinal).ToList();
        var globale = Archives($"Freemium_{fonds.ToLowerInvariant()}_global").LastOrDefault() ?? throw new Erreur("la liste des archives officielles est illisible");
        return (globale, Archives("(?<![a-zA-Z_])" + fonds));
    }

    public void VerifierPlace(long go)
    {
        try
        {
            Directory.CreateDirectory(Dossier);
            var d = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(Dossier))!);
            if (d.AvailableFreeSpace < go * 1_000_000_000) throw new Erreur($"il faut au moins {go} Go libres sur le disque pendant l'installation");
        }
        catch (Erreur) { throw; }
        catch { }
    }

    /// <summary>Lit l'archive au fil de l'eau, sans rien décompresser sur le disque, et appelle <paramref name="f"/> pour chaque document terminé par <paramref name="balise"/>.</summary>
    public void Parcourir(string archive, string[] motifs, string balise, Action<double>? avance, Action<byte[]> f)
    {
        var fin = Encoding.UTF8.GetBytes(balise);
        var tampon = new MemoryStream();
        Extraire(archive, motifs, avance, bloc =>
        {
            tampon.Write(bloc, 0, bloc.Length);
            var p = tampon.GetBuffer();
            int n = (int)tampon.Length, debut = 0;
            while (true)
            {
                int i = Octets_.Position(p, fin, debut, n);
                if (i < 0) break;
                f(p.AsSpan(debut, i - debut).ToArray());
                debut = i + fin.Length;
            }
            if (debut > 0)
            {
                var reste = p.AsSpan(debut, n - debut).ToArray();
                tampon.SetLength(0);
                tampon.Write(reste, 0, reste.Length);
            }
        });
    }

    private static Regex Motif(string glob) => new("^" + Regex.Escape(glob).Replace(@"\*", ".*").Replace(@"\?", ".") + "$", RegexOptions.CultureInvariant);

    /// <summary>Envoie bout à bout le contenu des fichiers de l'archive qui correspondent à l'un des motifs ; aucun est un résultat normal.</summary>
    public void Extraire(string archive, string[] motifs, Action<double>? avance, Action<byte[]> f)
    {
        var filtres = motifs.Select(Motif).ToArray();
        var poids = Math.Max(Taille(archive), 1);
        try
        {
            using var fichier = new FileStream(archive, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20);
            using var gz = new GZipStream(fichier, CompressionMode.Decompress);
            using var tar = new TarReader(gz);
            var tampon = new byte[1 << 20];
            DateTime dernier = DateTime.MinValue;
            while (tar.GetNextEntry() is { } e)
            {
                Annulation.Verifier();
                if (e.EntryType is not (TarEntryType.RegularFile or TarEntryType.V7RegularFile) || e.DataStream == null) continue;
                if (!filtres.Any(m => m.IsMatch(e.Name))) continue;
                int lus;
                while ((lus = e.DataStream.Read(tampon, 0, tampon.Length)) > 0) f(tampon.AsSpan(0, lus).ToArray());
                if (avance != null && (DateTime.UtcNow - dernier).TotalMilliseconds > 200)
                {
                    dernier = DateTime.UtcNow;
                    avance(Math.Min(1, (double)fichier.Position / poids));
                }
            }
        }
        catch (OperationCanceledException) { throw; }
        catch (Erreur) { throw; }
        catch (Exception e) when (e is InvalidDataException or EndOfStreamException or FormatException or IOException)
        {
            // Archive abîmée : on la retéléchargera la prochaine fois.
            try { File.Delete(archive); } catch { }
            throw new Erreur("une archive officielle est incomplète, réessaie");
        }
    }

    /// <summary>Télécharge un fichier en reprenant là où une tentative précédente s'est arrêtée.</summary>
    public string Telecharger(string nom, Action<long, long?> progres)
    {
        Directory.CreateDirectory(Dossier);
        string fini = Path.Combine(Dossier, nom), partiel = fini + ".partiel";
        if (File.Exists(fini)) return fini;
        foreach (var x in Directory.GetFiles(Dossier, "*.partiel"))
            if (!string.Equals(Path.GetFileName(x), Path.GetFileName(partiel), StringComparison.OrdinalIgnoreCase)) try { File.Delete(x); } catch { }
        long? total = null;
        try
        {
            using var q = new HttpRequestMessage(HttpMethod.Head, Source + nom);
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            using var r = Reseau.Client.Send(q, cts.Token);
            total = r.Content.Headers.ContentLength;
        }
        catch { }
        if (total == null || Taille(partiel) != total)
        {
            int echecs = 0;
            while (true)
            {
                Annulation.Verifier();
                try
                {
                    TelechargerMorceau(Source + nom, partiel, total, progres);
                    break;
                }
                catch (OperationCanceledException) when (Annulation.Jeton.IsCancellationRequested) { throw; }
                catch (Exception)
                {
                    if (++echecs > 5) throw new Erreur("le téléchargement s'est interrompu ; il reprendra où il s'est arrêté");
                    Thread.Sleep(5000);
                }
            }
        }
        if (total is { } t && Taille(partiel) != t)
        {
            try { File.Delete(partiel); } catch { }
            throw new Erreur("le fichier téléchargé est incomplet, réessaie");
        }
        File.Move(partiel, fini, true);
        return fini;
    }

    private static void TelechargerMorceau(string url, string partiel, long? total, Action<long, long?> progres)
    {
        long deja = File.Exists(partiel) ? new FileInfo(partiel).Length : 0;
        using var q = new HttpRequestMessage(HttpMethod.Get, url);
        if (deja > 0) q.Headers.Range = new RangeHeaderValue(deja, null);
        using var r = Reseau.Client.Send(q, HttpCompletionOption.ResponseHeadersRead, Annulation.Jeton);
        if (r.StatusCode == HttpStatusCode.RequestedRangeNotSatisfiable)
        {
            // Le serveur refuse la reprise : il faudra repartir de zéro.
            File.Delete(partiel);
            throw new IOException("reprise refusée");
        }
        if (!r.IsSuccessStatusCode) throw new Erreur(Reseau.Statut((int)r.StatusCode));
        bool reprise = deja > 0 && r.StatusCode == HttpStatusCode.PartialContent;
        using var sortie = new FileStream(partiel, reprise ? FileMode.Append : FileMode.Create, FileAccess.Write, FileShare.Read, 1 << 20);
        using var entree = r.Content.ReadAsStream();
        var tampon = new byte[1 << 18];
        long recus = reprise ? deja : 0;
        var dernier = DateTime.MinValue;
        // Moins de 1 ko/s pendant une minute : la connexion est perdue.
        var lent = DateTime.UtcNow;
        while (true)
        {
            Annulation.Verifier();
            using var delai = CancellationTokenSource.CreateLinkedTokenSource(Annulation.Jeton);
            delai.CancelAfter(TimeSpan.FromSeconds(60));
            int n = entree.ReadAsync(tampon, 0, tampon.Length, delai.Token).GetAwaiter().GetResult();
            if (n == 0) break;
            sortie.Write(tampon, 0, n);
            recus += n;
            if ((DateTime.UtcNow - dernier).TotalMilliseconds > 300)
            {
                dernier = DateTime.UtcNow;
                progres(recus, total);
            }
        }
        progres(recus, total);
    }

    public static long Taille(string chemin) { try { return File.Exists(chemin) ? new FileInfo(chemin).Length : 0; } catch { return 0; } }
}

public static class Octets_
{
    public static int Position(byte[] p, byte[] motif, int de, int a)
    {
        if (de >= a || de < 0) return -1;
        int i = p.AsSpan(de, a - de).IndexOf(motif);
        return i < 0 ? -1 : de + i;
    }
}

/// <summary>Un document XML en octets, que l'on fouille sans le décoder en entier.</summary>
public sealed class Document
{
    public readonly byte[] P;
    public Document(byte[] p) { P = p; }
    public int Longueur => P.Length;

    public int Chercher(string s, int de, int a) => Octets_.Position(P, Encoding.UTF8.GetBytes(s), de, a);

    /// <summary>Contenu entre <paramref name="a"/> et <paramref name="b"/>, ou null.</summary>
    public (int debut, int fin)? Entre(string a, string b, int de = 0, int? fin = null)
    {
        int f = fin ?? P.Length;
        var x = Encoding.UTF8.GetBytes(a);
        int i = Octets_.Position(P, x, de, f);
        if (i < 0) return null;
        int j = Octets_.Position(P, Encoding.UTF8.GetBytes(b), i + x.Length, f);
        if (j < 0) return null;
        return (i + x.Length, j);
    }

    public string? Texte((int debut, int fin)? r) => r is { } z ? Encoding.UTF8.GetString(P, z.debut, z.fin - z.debut) : null;
    public string Texte(int debut, int fin) => Encoding.UTF8.GetString(P, debut, Math.Max(0, fin - debut));
}

/// <summary>Compression des textes rangés dans les bases (DEFLATE brut, comme sur Mac).</summary>
public static class Compression
{
    public static (byte[] donnees, bool compresse) Compresser(string s)
    {
        var d = Encoding.UTF8.GetBytes(s);
        if (d.Length <= 200) return (d, false);
        var m = new MemoryStream();
        using (var z = new DeflateStream(m, CompressionLevel.Fastest, true)) z.Write(d, 0, d.Length);
        var c = m.ToArray();
        return c.Length < d.Length ? (c, true) : (d, false);
    }

    public static byte[] Decompresser(byte[] d, bool compresse)
    {
        if (!compresse) return d;
        try
        {
            using var z = new DeflateStream(new MemoryStream(d), CompressionMode.Decompress);
            var m = new MemoryStream();
            z.CopyTo(m);
            return m.ToArray();
        }
        catch { return Array.Empty<byte>(); }
    }
}

/// <summary>Le strict nécessaire pour parler à SQLite.</summary>
public sealed class Sqlite : IDisposable
{
    public readonly struct Ligne
    {
        private readonly SqliteDataReader l;
        public Ligne(SqliteDataReader l) { this.l = l; }
        public string Texte(int i) => l.IsDBNull(i) ? "" : l.GetValue(i) is byte[] b ? Encoding.UTF8.GetString(b) : Convert.ToString(l.GetValue(i), System.Globalization.CultureInfo.InvariantCulture) ?? "";
        public long Entier(int i) => l.IsDBNull(i) ? 0 : l.GetInt64(i);
        public byte[] Donnees(int i) => l.IsDBNull(i) ? Array.Empty<byte>() : l.GetValue(i) is byte[] b ? b : Encoding.UTF8.GetBytes(l.GetString(i));
    }

    private readonly SqliteConnection db;
    private readonly Dictionary<string, SqliteCommand> prets = new();
    private SqliteTransaction? transaction;

    public Sqlite(string chemin, bool creer, bool ecriture = false)
    {
        if (!creer && !File.Exists(chemin)) throw new Erreur("base locale : fichier absent");
        var cs = new SqliteConnectionStringBuilder
        {
            DataSource = chemin,
            Mode = creer ? SqliteOpenMode.ReadWriteCreate : ecriture ? SqliteOpenMode.ReadWrite : SqliteOpenMode.ReadOnly,
            Pooling = false,
            DefaultTimeout = 5,
        };
        db = new SqliteConnection(cs.ToString());
        try { db.Open(); }
        catch (SqliteException e) { throw new Erreur("base locale : " + e.Message); }
        using var c = db.CreateCommand();
        c.CommandText = "PRAGMA busy_timeout=5000";
        c.ExecuteNonQuery();
    }

    public void Dispose()
    {
        foreach (var c in prets.Values) c.Dispose();
        transaction?.Dispose();
        db.Dispose();
    }

    public void Executer(string sql)
    {
        // Les transactions écrites en SQL sont reprises par l'objet Transaction de Microsoft.Data.Sqlite, qui l'exige.
        foreach (var morceau in Decouper(sql))
        {
            var m = morceau.Trim().TrimEnd(';').Trim();
            var haut = m.ToUpperInvariant();
            if (haut is "BEGIN" or "BEGIN IMMEDIATE" or "BEGIN TRANSACTION")
            {
                transaction = db.BeginTransaction(haut == "BEGIN IMMEDIATE" ? System.Data.IsolationLevel.Serializable : System.Data.IsolationLevel.Serializable, haut != "BEGIN IMMEDIATE");
                Rattacher();
                continue;
            }
            if (haut is "COMMIT" or "END")
            {
                transaction?.Commit();
                transaction?.Dispose();
                transaction = null;
                Rattacher();
                continue;
            }
            if (haut == "ROLLBACK")
            {
                transaction?.Rollback();
                transaction?.Dispose();
                transaction = null;
                Rattacher();
                continue;
            }
            if (m.Length == 0) continue;
            using var c = db.CreateCommand();
            c.Transaction = transaction;
            c.CommandText = m;
            try { c.ExecuteNonQuery(); }
            catch (SqliteException e) { throw new Erreur("base locale : " + e.Message); }
        }
    }

    private void Rattacher() { foreach (var c in prets.Values) c.Transaction = transaction; }

    /// <summary>Sépare les instructions sur « ; » (les textes SQL d'Oculuris n'en contiennent jamais entre guillemets).</summary>
    private static IEnumerable<string> Decouper(string sql) => sql.Split(';');

    public bool ALaTable(string nom)
    {
        try { return Lignes("SELECT 1 FROM sqlite_master WHERE type='table' AND name=?", new[] { nom }, _ => true).Count > 0; } catch { return false; }
    }

    /// <summary>Parties contenues dans la base ; null si elle ne le précise pas.</summary>
    public HashSet<PartieLocale>? Parties
    {
        get
        {
            try
            {
                var v = Lignes("SELECT valeur FROM infos WHERE cle='parties'", Array.Empty<string>(), l => l.Texte(0)).FirstOrDefault();
                return v?.Split(',').Select(Oculuris.Parties.Lire).Where(x => x != null).Select(x => x!.Value).ToHashSet();
            }
            catch { return null; }
        }
    }

    public void Noter(IEnumerable<PartieLocale> p) => Modifier("REPLACE INTO infos VALUES('parties',?)", string.Join(",", p.Select(x => x.Id()).OrderBy(x => x, StringComparer.Ordinal)));

    private SqliteCommand Preparer(string sql, object?[] valeurs)
    {
        // Les « ? » deviennent des paramètres numérotés, comme dans l'API C de SQLite.
        if (!prets.TryGetValue(sql, out var c))
        {
            c = db.CreateCommand();
            int n = 0;
            var sb = new StringBuilder();
            foreach (var ch in sql) { if (ch == '?') sb.Append("$p").Append(++n); else sb.Append(ch); }
            c.CommandText = sb.ToString();
            for (int i = 1; i <= n; i++) c.Parameters.Add(new SqliteParameter("$p" + i, null));
            c.Transaction = transaction;
            prets[sql] = c;
        }
        for (int i = 0; i < c.Parameters.Count; i++)
            c.Parameters[i].Value = i < valeurs.Length ? valeurs[i] ?? DBNull.Value : DBNull.Value;
        return c;
    }

    public void Modifier(string sql, params object?[] valeurs)
    {
        try { Preparer(sql, valeurs).ExecuteNonQuery(); }
        catch (SqliteException e) { throw new Erreur("base locale : " + e.Message); }
    }

    public List<T> Lignes<T>(string sql, IReadOnlyList<string> valeurs, Func<Ligne, T> f)
    {
        var r = new List<T>();
        try
        {
            using var l = Preparer(sql, valeurs.Cast<object?>().ToArray()).ExecuteReader();
            while (l.Read()) r.Add(f(new Ligne(l)));
        }
        catch (SqliteException e) { throw new Erreur("base locale : " + e.Message); }
        return r;
    }
}
