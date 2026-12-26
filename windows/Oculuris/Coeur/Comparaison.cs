using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Oculuris;

/// <summary>Une façon d'écrire propre à l'utilisateur : « C° » pour la Constitution.</summary>
public sealed record Abreviation(string Abr, string Cible)
{
    private const string Cle = "abreviations";
    public static List<Abreviation> Toutes
    {
        get => Preferences.Objet<List<Abreviation>>(Cle) ?? new();
        set => Preferences.Ecrire(Cle, value);
    }
    public bool Complete => Abr.Trim().Length > 0 && Cible.Trim().Length > 0;
}

/// <summary>Ce que le détecteur a compris d'une abréviation.</summary>
public sealed record Verdict(bool Ok, string Message);

/// <summary>Ce qui a changé entre deux versions d'un texte, mot à mot.</summary>
public sealed class Comparaison
{
    public sealed record Morceau(string Texte, bool Change);
    /// <summary>Deux alinéas en face l'un de l'autre ; null si l'alinéa n'existe que d'un côté.</summary>
    public sealed record Ligne(List<Morceau>? Gauche, List<Morceau>? Droite);
    public List<Ligne> Lignes = new();
    public bool Identique => !Lignes.Any(l => (l.Gauche ?? new()).Any(m => m.Change) || (l.Droite ?? new()).Any(m => m.Change));

    /// <summary>Les titres ajoutés entre plusieurs articles réunis ne sont ni des ajouts ni des suppressions.</summary>
    public void Neutraliser(HashSet<string> titres)
    {
        List<Morceau>? Blanchir(List<Morceau>? l) => l == null || !titres.Contains(string.Concat(l.Select(m => m.Texte))) ? l : l.Select(m => m with { Change = false }).ToList();
        for (int i = 0; i < Lignes.Count; i++) Lignes[i] = new Ligne(Blanchir(Lignes[i].Gauche), Blanchir(Lignes[i].Droite));
    }

    private sealed class Mot
    {
        public string Texte = "", Cle = "";
        public bool Espace, Change;
        /// <summary>Lettres gardées au début et à la fin d'un mot seulement retouché.</summary>
        public int Debut, Fin;
    }

    private static List<List<Mot>> Couper(string s) =>
        s.Split(new[] { "\r\n", "\n", "\r", "\u2028", "\u2029" }, StringSplitOptions.None).Select(x => x.Trim(' ', '\t')).Where(x => x.Length > 0).Select(alinea =>
        {
            var r = new List<Mot>();
            var mot = new StringBuilder();
            void Finir()
            {
                if (mot.Length > 0) r.Add(new Mot { Texte = mot.ToString(), Cle = mot.ToString().Normalize(NormalizationForm.FormC) });
                mot.Clear();
            }
            foreach (var c in alinea)
            {
                if (char.IsLetterOrDigit(c)) { mot.Append(c); continue; }
                Finir();
                var cle = "’‘ʼ".Contains(c) ? "'" : "–—‑".Contains(c) ? "-" : "«»“”".Contains(c) ? "\"" : c.ToString();
                r.Add(new Mot { Texte = c.ToString(), Cle = cle, Espace = char.IsWhiteSpace(c) });
            }
            Finir();
            return r;
        }).ToList();

    public static Comparaison Calculer(string ancien, string nouveau)
    {
        var a = Couper(ancien);
        var b = Couper(nouveau);
        var ia = new List<(int, int)>();
        for (int p = 0; p < a.Count; p++) for (int m = 0; m < a[p].Count; m++) if (!a[p][m].Espace) ia.Add((p, m));
        var ib = new List<(int, int)>();
        for (int p = 0; p < b.Count; p++) for (int m = 0; m < b[p].Count; m++) if (!b[p][m].Espace) ib.Add((p, m));
        var paires = Communs(ia.Select(x => a[x.Item1][x.Item2].Cle).ToList(), ib.Select(x => b[x.Item1][x.Item2].Cle).ToList());
        paires = Epurer(paires, ia.Count, ib.Count);
        foreach (var (p, m) in ia) a[p][m].Change = true;
        foreach (var (p, m) in ib) b[p][m].Change = true;
        foreach (var (x, y) in paires)
        {
            a[ia[x].Item1][ia[x].Item2].Change = false;
            b[ib[y].Item1][ib[y].Item2].Change = false;
        }
        int x0 = 0, y0 = 0;
        foreach (var (x, y) in paires.Append((ia.Count, ib.Count)))
        {
            if (x - x0 == y - y0)
            {
                for (int k = 0; k < x - x0; k++)
                {
                    var (pa, ma) = ia[x0 + k];
                    var (pb, mb) = ib[y0 + k];
                    var u = a[pa][ma].Cle;
                    var v = b[pb][mb].Cle;
                    if (Math.Min(u.Length, v.Length) < 4 || !u.All(char.IsLetter) || !v.All(char.IsLetter)) continue;
                    int d = 0, f = 0;
                    while (d < Math.Min(u.Length, v.Length) && u[d] == v[d]) d++;
                    while (f < Math.Min(u.Length, v.Length) - d && u[u.Length - 1 - f] == v[v.Length - 1 - f]) f++;
                    if (d + f < 0.6 * Math.Max(u.Length, v.Length)) continue;
                    (a[pa][ma].Debut, a[pa][ma].Fin, b[pb][mb].Debut, b[pb][mb].Fin) = (d, f, d, f);
                }
            }
            (x0, y0) = (x + 1, y + 1);
        }
        return new Comparaison { Lignes = Aligner(a, b).Select(g => new Ligne(g.Item1 is { } i ? Morceaux(a[i]) : null, g.Item2 is { } j ? Morceaux(b[j]) : null)).ToList() };
    }

    /// <summary>Plus longue suite de mots communs, dans l'ordre.</summary>
    private static List<(int, int)> Communs(List<string> a, List<string> b)
    {
        int d = 0, f = 0;
        while (d < Math.Min(a.Count, b.Count) && a[d] == b[d]) d++;
        while (f < Math.Min(a.Count, b.Count) - d && a[a.Count - 1 - f] == b[b.Count - 1 - f]) f++;
        var numeros = new Dictionary<string, int>();
        int[] Coder(IEnumerable<string> l) => l.Select(m => numeros.TryGetValue(m, out var n) ? n : numeros[m] = numeros.Count).ToArray();
        var u = Coder(a.Skip(d).Take(a.Count - f - d));
        var v = Coder(b.Skip(d).Take(b.Count - f - d));
        int n = u.Length, m = v.Length;
        var r = Enumerable.Range(0, d).Select(i => (i, i)).ToList();
        if (n > 0 && m > 0)
        {
            if ((long)n * m <= 30_000_000 && Math.Max(n, m) < 65_000)
            {
                var t = new ushort[(n + 1) * (m + 1)];
                for (int i = n - 1; i >= 0; i--)
                    for (int j = m - 1; j >= 0; j--)
                        t[i * (m + 1) + j] = u[i] == v[j] ? (ushort)(t[(i + 1) * (m + 1) + j + 1] + 1) : Math.Max(t[(i + 1) * (m + 1) + j], t[i * (m + 1) + j + 1]);
                int x = 0, y = 0;
                while (x < n && y < m)
                {
                    if (u[x] == v[y]) { r.Add((d + x, d + y)); x++; y++; }
                    else if (t[(x + 1) * (m + 1) + y] >= t[x * (m + 1) + y + 1]) x++; else y++;
                }
            }
            else
            {
                // Textes énormes et très différents : méthode gloutonne, moins gourmande en mémoire.
                var positions = new Dictionary<int, Queue<int>>();
                for (int j = 0; j < m; j++) { if (!positions.TryGetValue(v[j], out var q)) positions[v[j]] = q = new(); q.Enqueue(j); }
                int dernier = -1;
                for (int i = 0; i < n; i++)
                {
                    if (!positions.TryGetValue(u[i], out var q)) continue;
                    while (q.Count > 0 && q.Peek() <= dernier) q.Dequeue();
                    if (q.Count == 0) continue;
                    dernier = q.Dequeue();
                    r.Add((d + i, d + dernier));
                }
            }
        }
        r.AddRange(Enumerable.Range(0, f).Select(k => (a.Count - f + k, b.Count - f + k)));
        return r;
    }

    /// <summary>Dans un passage réécrit, un « de » ou une virgule retrouvés par hasard ne sont pas du texte conservé.</summary>
    private static List<(int, int)> Epurer(List<(int, int)> paires, int na, int nb)
    {
        var suites = new List<List<(int, int)>>();
        foreach (var p in paires)
        {
            if (suites.Count > 0 && suites[^1][^1] is var q && q.Item1 + 1 == p.Item1 && q.Item2 + 1 == p.Item2) suites[^1].Add(p);
            else suites.Add(new() { p });
        }
        var garde = new List<List<(int, int)>>();
        for (int k = 0; k < suites.Count; k++)
        {
            var s = suites[k];
            var avant = garde.Count > 0 ? garde[^1][^1] : (-1, -1);
            var apres = k + 1 < suites.Count ? suites[k + 1][0] : (na, nb);
            int change = Math.Max(s[0].Item1 - avant.Item1, s[0].Item2 - avant.Item2) - 1;
            int ensuite = Math.Max(apres.Item1 - s[^1].Item1, apres.Item2 - s[^1].Item2) - 1;
            if (s.Count <= 2 && change >= 4 && ensuite >= 4) continue;
            garde.Add(s);
        }
        return garde.SelectMany(x => x).ToList();
    }

    /// <summary>Met face à face les alinéas qui se ressemblent le plus, sans changer leur ordre.</summary>
    private static List<(int?, int?)> Aligner(List<List<Mot>> a, List<List<Mot>> b)
    {
        Dictionary<string, int> Sac(List<Mot> l)
        {
            var d = new Dictionary<string, int>();
            foreach (var m in l) if (!m.Espace) d[m.Cle] = d.GetValueOrDefault(m.Cle) + 1;
            return d;
        }
        var sa = a.Select(Sac).ToList();
        var sb = b.Select(Sac).ToList();
        int n = a.Count, m = b.Count;
        double Ressemblance(int i, int j)
        {
            int total = sa[i].Values.Sum() + sb[j].Values.Sum();
            if (total == 0) return 0;
            double r = 2.0 * sa[i].Sum(kv => Math.Min(kv.Value, sb[j].GetValueOrDefault(kv.Key))) / total;
            return r >= 0.35 ? r : 0;
        }
        var p = new double[n, Math.Max(m, 1)];
        var t = new double[n + 1, m + 1];
        for (int i = n - 1; i >= 0; i--)
            for (int j = m - 1; j >= 0; j--)
            {
                p[i, j] = Ressemblance(i, j);
                t[i, j] = Math.Max(Math.Max(t[i + 1, j], t[i, j + 1]), p[i, j] > 0 ? t[i + 1, j + 1] + p[i, j] : 0);
            }
        var res = new List<(int?, int?)>();
        int x = 0, y = 0;
        while (x < n || y < m)
        {
            if (x < n && y < m && p[x, y] > 0 && t[x, y] == t[x + 1, y + 1] + p[x, y]) { res.Add((x, y)); x++; y++; }
            else if (y >= m || (x < n && t[x, y] == t[x + 1, y])) { res.Add((x, null)); x++; }
            else { res.Add((null, y)); y++; }
        }
        return res;
    }

    private static List<Morceau> Morceaux(List<Mot> l)
    {
        var r = new List<Morceau>();
        void Ajouter(string s, bool change)
        {
            if (s.Length == 0) return;
            if (r.Count > 0 && r[^1].Change == change) r[^1] = r[^1] with { Texte = r[^1].Texte + s }; else r.Add(new Morceau(s, change));
        }
        for (int k = 0; k < l.Count; k++)
        {
            var m = l[k];
            if (m.Espace) { Ajouter(m.Texte, k > 0 && k + 1 < l.Count && l[k - 1].Change && l[k + 1].Change && l[k - 1].Fin == 0 && l[k + 1].Debut == 0); continue; }
            if (!m.Change) { Ajouter(m.Texte, false); continue; }
            Ajouter(m.Texte[..m.Debut], false);
            Ajouter(m.Texte[m.Debut..(m.Texte.Length - m.Fin)], true);
            Ajouter(m.Texte[(m.Texte.Length - m.Fin)..], false);
        }
        return r;
    }
}
