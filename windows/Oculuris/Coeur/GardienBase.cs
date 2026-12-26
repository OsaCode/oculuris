using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace Oculuris;

/// <summary>Lance les téléchargements de la base officielle et raconte où ils en sont. Ses méthodes s'appellent depuis le fil de l'interface.</summary>
public sealed class GardienBase
{
    private sealed record Source(string Nom, string Poids, HashSet<PartieLocale> Parties, SourceOfficielle Base);

    /// <summary>Dans l'ordre des téléchargements : les plus légers d'abord.</summary>
    private readonly Source[] bases =
    {
        new("Conseil constitutionnel", "13 Mo", new() { PartieLocale.Constit }, BaseDecisions.Constit),
        new("Constitution de 1958", "moins de 1 Mo", new() { PartieLocale.Const58 }, BaseTraites.Constitution1958),
        new("Convention européenne des droits de l'homme", "1 Mo", new() { PartieLocale.Cedh }, BaseTraites.Cedh),
        new("Traités et Charte de l'Union", "2 Mo", new() { PartieLocale.Traites }, BaseTraites.Habituelle),
        new("Règlements et directives de l'Union", "30 Mo", new() { PartieLocale.Ue }, BaseActes.Habituelle),
        new("Cour de cassation, arrêts publiés", "250 Mo", new() { PartieLocale.Cass }, BaseDecisions.Cassation),
        new("Cour de cassation, arrêts inédits", "660 Mo", new() { PartieLocale.Inca }, BaseDecisions.Inedits),
        new("Codes et lois", "1,2 Go", new() { PartieLocale.Codes, PartieLocale.Lois, PartieLocale.Concorde }, BaseLegi.Habituelle),
        new("Jurisprudence administrative", "1,2 Go", new() { PartieLocale.Ce, PartieLocale.Caa }, BaseDecisions.Administratives),
    };

    private Task? tache;
    private CancellationTokenSource? annulation;
    private DispatcherTimer? minuterie;
    private readonly Dispatcher ui = Dispatcher.CurrentDispatcher;
    public string Message { get; private set; } = "";
    public double? Progression { get; private set; }
    public Action? QuandChange;

    public bool EnCours => tache != null;
    /// <summary>Ce qui est vraiment sur le PC, quelles que soient les cases cochées.</summary>
    public HashSet<PartieLocale> Presentes => bases.SelectMany(b => b.Base.Parties).ToHashSet();

    /// <summary>Vérifie au lancement, puis toutes les six heures. Ne touche à rien si la base n'est pas installée.</summary>
    public void Surveiller()
    {
        ActualiserEnFond();
        minuterie = new DispatcherTimer { Interval = TimeSpan.FromHours(6) };
        minuterie.Tick += (_, _) => ActualiserEnFond();
        minuterie.Start();
    }

    private void ActualiserEnFond() { if (bases.Any(b => b.Base.Installee)) Lancer(false); }

    /// <summary>Avec <paramref name="complete"/>, applique les cases cochées. Sinon, met seulement à jour ce qui est installé.</summary>
    public void Lancer(bool complete, bool codesSeuls = false)
    {
        if (tache != null) return;
        var legi = BaseLegi.Habituelle.Parties;
        var voulues = codesSeuls ? legi : Parties.Choisies;
        var aTraiter = codesSeuls ? bases.Where(b => b.Parties.Overlaps(legi)).ToList()
            : bases.Where(b => b.Base.Installee || (complete && voulues.Overlaps(b.Parties))).ToList();
        if (aTraiter.Count == 0) { Dire("Coche au moins une source à télécharger."); return; }
        enTete = "";
        Dire("Connexion au site officiel…");
        annulation = new CancellationTokenSource();
        var jeton = annulation.Token;
        tache = Task.Run(() =>
        {
            Annulation.Jeton = jeton;
            var echecs = new List<string>();
            try
            {
                foreach (var b in aTraiter)
                {
                    ui.Invoke(() => Commencer(b.Nom));
                    try
                    {
                        if (complete && !voulues.Overlaps(b.Parties)) b.Base.Supprimer();
                        else b.Base.Actualiser(complete, voulues.Intersect(b.Parties).ToHashSet(), e => ui.BeginInvoke(() => Suivre(e, b.Nom)));
                    }
                    catch (OperationCanceledException) when (jeton.IsCancellationRequested) { throw; }
                    catch (Exception e) { echecs.Add($"{b.Nom} : {e.Message.TrimEnd('.')}."); }
                }
                ui.BeginInvoke(() => Finir(string.Join("\n", echecs)));
            }
            catch (OperationCanceledException) { ui.BeginInvoke(() => Finir("Téléchargement interrompu ; il reprendra où il s'est arrêté.")); }
        });
    }

    public void Annuler() => annulation?.Cancel();

    /// <summary>Retélécharge les codes et les lois pour y ajouter leur plan, une fois finie la mise à jour en cours.</summary>
    public async void CompleterCodes()
    {
        while (tache != null) await Task.Delay(500);
        if (BaseLegi.Habituelle.SansPlans) Lancer(true, true);
    }

    /// <summary>Ce que fera le bouton, d'après les cases cochées.</summary>
    public string AFaire
    {
        get
        {
            var voulues = Parties.Choisies;
            var presentes = Presentes;
            var nouvelles = bases.Where(b => !voulues.Intersect(b.Parties).ToHashSet().IsSubsetOf(presentes)).ToList();
            var retirees = Oculuris.Parties.Toutes.Where(p => presentes.Contains(p) && !voulues.Contains(p)).ToList();
            var l = new List<string>();
            if (nouvelles.Count > 0)
                l.Add("À télécharger : " + string.Join(", ", nouvelles.Select(b =>
                {
                    if (!b.Parties.Overlaps(presentes)) return $"{b.Nom} ({b.Poids})";
                    var manque = string.Join(" et ", Oculuris.Parties.Toutes.Where(p => b.Parties.Contains(p) && voulues.Contains(p) && !presentes.Contains(p)).Select(p => p.Nom()));
                    return $"{manque} ({b.Poids} : l'archive officielle est d'un seul bloc, avec ce que tu as déjà)";
                })) + ".");
            if (BaseLegi.Habituelle.SansPlans && (voulues.Contains(PartieLocale.Codes) || voulues.Contains(PartieLocale.Lois)) && !nouvelles.Any(b => b.Parties.Contains(PartieLocale.Codes)))
                l.Add("Codes et lois (1,2 Go) : à retélécharger une fois, pour obtenir les dernières fonctionnalités : remonter d'un article à son chapitre et ouvrir Légifrance au bon endroit.");
            if (retirees.Count > 0) l.Add("À retirer de ce PC : " + string.Join(", ", retirees.Select(p => p.Nom())) + ". Il faudra les retélécharger pour les retrouver.");
            return string.Join("\n", l);
        }
    }

    /// <summary>Place prise, au total et par source.</summary>
    public string Bilan
    {
        get
        {
            var l = bases.Where(b => b.Base.Installee).ToList();
            if (l.Count == 0) return "Rien sur ce PC pour l'instant : les textes sont cherchés en ligne, avec du retard.";
            return $"Place prise sur ce PC : {Texte.Taille(l.Sum(b => b.Base.Octets))}\n" + string.Join("\n", l.Select(b =>
                $"• {b.Nom} : {Texte.Taille(b.Base.Octets)}, à jour au {(b.Base.Date is { } d ? Dates.DateLisible(Dates.JourISO(d)) : null) ?? "date inconnue"}"));
        }
    }

    private string enTete = "";
    private DateTime? debutLecture;

    private void Commencer(string nom)
    {
        enTete = nom;
        debutLecture = null;
        Progression = null;
        Dire($"{nom} : recherche des mises à jour…");
    }

    private void Suivre(EtapeBase e, string nom)
    {
        if (!EnCours || nom != enTete) return;
        switch (e)
        {
            case EtapeBase.Telechargement t:
                Progression = t.Total is { } tot ? (double)t.Recus / Math.Max(tot, 1) : null;
                Dire($"{nom} : {Texte.Taille(t.Recus)}" + (t.Total is { } x ? $" sur {Texte.Taille(x)}" : ""));
                break;
            case EtapeBase.Lecture l:
                {
                    Progression = l.Part;
                    var debut = debutLecture ??= DateTime.UtcNow;
                    var passe = (DateTime.UtcNow - debut).TotalSeconds;
                    double? reste = l.Part > 0.03 && passe > 8 ? passe * (1 - l.Part) / l.Part : null;
                    var attente = reste is { } r ? (r < 60 ? ", encore moins d'une minute" : $", encore {(int)Math.Ceiling(r / 60)} min environ") : "";
                    Dire($"{nom} : rangement, {(int)(l.Part * 100)} %, {Texte.Nombre(l.Articles)} textes lus{attente}");
                    break;
                }
            case EtapeBase.Finition:
                Progression = 1;
                Dire($"{nom} : dernière étape, création de l'index…");
                break;
            case EtapeBase.MisesAJour m:
                Progression = (double)m.Faites / Math.Max(m.Total, 1);
                Dire($"{nom} : mise à jour {m.Faites + 1} sur {m.Total}");
                break;
        }
    }

    private void Finir(string m)
    {
        tache = null;
        Progression = null;
        Dire(m);
    }

    private void Dire(string m)
    {
        Message = m;
        QuandChange?.Invoke();
    }
}
