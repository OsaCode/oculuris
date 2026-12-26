using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;

namespace Oculuris;

public static class Version
{
    /// <summary>Le numéro de l'Info.plist de l'application Mac, inscrit dans l'exe à la compilation.</summary>
    public static string Courante
    {
        get
        {
            var v = Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0";
            return v.Split('+')[0];
        }
    }

    /// <summary>« 0.10 » est plus récent que « 0.9 », et « 0.2 » équivaut à « 0.2.0 ».</summary>
    public static bool PlusRecente(string a, string que)
    {
        var x = a.Split('.').Select(s => int.TryParse(s, out var n) ? n : 0).ToArray();
        var y = que.Split('.').Select(s => int.TryParse(s, out var n) ? n : 0).ToArray();
        for (int i = 0; i < Math.Max(x.Length, y.Length); i++)
        {
            int m = i < x.Length ? x[i] : 0, n = i < y.Length ? y[i] : 0;
            if (m != n) return m > n;
        }
        return false;
    }
}

/// <summary>Une version publiée sur GitHub.</summary>
public sealed class Publication
{
    public string Tag_name { get; set; } = "";
    public string? Body { get; set; }
    public string? Html_url { get; set; }
    public List<FichierPublie>? Assets { get; set; }

    public sealed class FichierPublie
    {
        public string Name { get; set; } = "";
        /// <summary>« sha256:… »</summary>
        public string? Digest { get; set; }
        public string? Browser_download_url { get; set; }
    }

    /// <summary>L'application Windows prête à l'emploi. GitHub la fabrique après la publication : elle peut manquer quelques minutes.</summary>
    public FichierPublie? Exe => Assets?.FirstOrDefault(a => a.Name == Installateur.NomExe);
    public string Version => Tag_name.StartsWith("v") ? Tag_name[1..] : Tag_name;
    /// <summary>N'accepte que « v0.2 » ou « 0.2.1 » : l'étiquette sert à construire une adresse.</summary>
    public bool Valide => Regex.IsMatch(Version, @"^\d+(\.\d+){0,3}$");
}

/// <summary>Télécharge et installe les nouvelles versions publiées, avec l'accord de l'utilisateur.</summary>
public static class Installateur
{
    public const string Depot = "OsaCode/oculuris";
    public const string NomExe = "Oculuris.exe";
    private static readonly JsonSerializerOptions options = new() { PropertyNameCaseInsensitive = true };

    public static async Task<Publication?> Derniere()
    {
        using var q = new HttpRequestMessage(HttpMethod.Get, $"https://api.github.com/repos/{Depot}/releases/latest");
        q.Headers.TryAddWithoutValidation("Accept", "application/vnd.github+json");
        q.Headers.CacheControl = new System.Net.Http.Headers.CacheControlHeaderValue { NoCache = true };
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        using var r = await Reseau.Client.SendAsync(q, cts.Token);
        if ((int)r.StatusCode == 404) return null;
        if (!r.IsSuccessStatusCode) throw new Erreur($"GitHub a répondu par l'erreur {(int)r.StatusCode}");
        var p = JsonSerializer.Deserialize<Publication>(await r.Content.ReadAsStringAsync(cts.Token), options);
        return p is { Valide: true } ? p : null;
    }

    /// <summary>À appeler hors du fil de l'interface. En cas de succès, il reste à redémarrer l'application.</summary>
    public static void Installer(Publication p)
    {
        if (!p.Valide || p.Exe is not { } f) throw new Erreur("la version publiée n'a pas encore de fichier pour Windows");
        var dossier = Path.Combine(Dossiers.Caches, "MiseAJour");
        try { Directory.Delete(dossier, true); } catch { }
        Directory.CreateDirectory(dossier);
        var neuf = Path.Combine(dossier, NomExe);
        var d = Reseau.Lire($"https://github.com/{Depot}/releases/download/{p.Tag_name}/{NomExe}", 600, 3, Reseau.Agent);
        if (f.Digest is { } attendu && attendu.StartsWith("sha256:"))
        {
            var somme = Convert.ToHexString(SHA256.HashData(d)).ToLowerInvariant();
            if (somme != attendu[7..].ToLowerInvariant()) throw new Erreur("le fichier téléchargé est abîmé");
        }
        File.WriteAllBytes(neuf, d);
        // Le fichier reçu doit bien être Oculuris, dans la version annoncée.
        var infos = FileVersionInfo.GetVersionInfo(neuf);
        if (infos.ProductName != "Oculuris") throw new Erreur("le fichier téléchargé n'est pas Oculuris");
        var v = (infos.ProductVersion ?? "?").Split('+')[0];
        if (Version.PlusRecente(v, p.Version) || Version.PlusRecente(p.Version, v)) throw new Erreur($"la version publiée est mal numérotée ({v} au lieu de {p.Version})");
        Remplacer(neuf);
    }

    /// <summary>Windows laisse renommer un programme en cours d'exécution : l'ancien est écarté, puis effacé au prochain lancement.</summary>
    private static void Remplacer(string neuf)
    {
        var actuel = Environment.ProcessPath ?? throw new Erreur("emplacement d'Oculuris inconnu");
        var ancien = actuel + ".old";
        try { File.Delete(ancien); } catch { }
        File.Move(actuel, ancien);
        try { File.Copy(neuf, actuel); }
        catch (Exception e)
        {
            try { File.Move(ancien, actuel); } catch { }
            throw new Erreur($"remplacement impossible ({e.Message})");
        }
    }

    /// <summary>Au lancement : efface la version écartée par la dernière mise à jour.</summary>
    public static void Nettoyer()
    {
        if (Environment.ProcessPath is { } p) try { File.Delete(p + ".old"); } catch { }
    }
}

/// <summary>Vérifie les nouvelles versions. Ses méthodes s'appellent depuis le fil de l'interface.</summary>
public sealed class MiseAJour
{
    public Publication? Disponible { get; private set; }
    public string Message { get; private set; } = "";
    public bool Occupe { get; private set; }
    private DispatcherTimer? minuterie;
    public Action? QuandChange;
    public Action? Redemarrer;

    public static bool Automatique
    {
        get => Preferences.Booleen("verifierMisesAJour", true);
        set => Preferences.Ecrire("verifierMisesAJour", value);
    }

    /// <summary>Une vérification au lancement, puis une par jour. Rien n'est installé sans clic.</summary>
    public void Surveiller()
    {
        if (Automatique) Verifier(true);
        minuterie = new DispatcherTimer { Interval = TimeSpan.FromHours(24) };
        minuterie.Tick += (_, _) => { if (Automatique) Verifier(true); };
        minuterie.Start();
    }

    public async void Verifier(bool discret)
    {
        if (Occupe) return;
        if (!discret) Dire("Recherche…");
        try
        {
            var p = await Installateur.Derniere();
            var nouvelle = p != null && Version.PlusRecente(p.Version, Version.Courante) ? p : null;
            if (nouvelle != null && nouvelle.Exe == null)
            {
                Disponible = null;
                Dire(discret ? "" : $"La version {nouvelle.Version} est en préparation : réessaie dans quelques minutes.");
                return;
            }
            Disponible = nouvelle;
            Dire(Disponible != null ? $"La version {Disponible.Version} est disponible." : discret ? "" : "Oculuris est à jour.");
        }
        catch (Exception e) { if (!discret) Dire($"Vérification impossible : {e.Message}."); }
    }

    public async void Proposer()
    {
        if (Disponible is not { } p || Occupe) return;
        var notes = (p.Body ?? "").Trim();
        var texte = $"Tu utilises la version {Version.Courante}. Oculuris va télécharger la nouvelle version depuis GitHub, puis redémarrer."
            + (notes.Length == 0 ? "" : "\n\nNouveautés :\n" + (notes.Length > 600 ? notes[..600] + "…" : notes));
        if (Dialogue.Demander($"Installer Oculuris {p.Version} ?", texte, "Mettre à jour", "Plus tard") != true) return;
        Occupe = true;
        Dire($"Préparation de la version {p.Version}… Oculuris redémarrera tout seul.");
        try
        {
            await Task.Run(() => Installateur.Installer(p));
            Occupe = false;
            Disponible = null;
            Dire($"Version {p.Version} installée, redémarrage…");
            Redemarrer?.Invoke();
        }
        catch (Exception e)
        {
            Occupe = false;
            Dire($"Mise à jour impossible : {e.Message}");
            if (Dialogue.Demander("La mise à jour a échoué", $"{e.Message}\n\nTa version actuelle est toujours là et continue de fonctionner.", "OK", "Voir sur GitHub") == false)
                Liens.Ouvrir($"https://github.com/{Installateur.Depot}/releases/latest");
        }
    }

    private void Dire(string m)
    {
        Message = m;
        QuandChange?.Invoke();
    }
}
