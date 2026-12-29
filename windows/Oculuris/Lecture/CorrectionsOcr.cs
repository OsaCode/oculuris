using System.Linq;
using System.Text.RegularExpressions;

namespace Oculuris;

/// <summary>
/// Les polices à chasse fixe des blocs de code (Cascadia Mono, Consolas) barrent ou pointent le zéro :
/// la reconnaissance de Windows le lit « @ », « a », « e » ou « ê », et « C-197/09 » devient « C-197/@9 ».
/// Ces corrections ne touchent que des groupes de chiffres et gardent la longueur du texte,
/// pour que les positions des mentions restent celles de l'écran.
/// </summary>
public static class CorrectionsOcr
{
    // Un groupe fait de chiffres et de caractères qui leur ressemblent, entre deux non-lettres.
    // Sans « I » : entre des chiffres, c'est presque toujours un chiffre romain (« article 75-I », « CEDH 2004-I »).
    private static readonly Regex groupe = new(@"(?<![\p{L}\d@])[\d@oOøaeêéèsSl][\d@oOøaeêéèsSl/.\-]*[\d@oOøaeêéèsSl](?![\p{L}\d@])", RegexOptions.Compiled);
    private static readonly Regex cour = new(@"\bC[)\]|DO0Il]([UC]E)\b", RegexOptions.Compiled);
    private static readonly Regex affaire = new(@"(?<![\p{L}])([ct])-(?=\d)", RegexOptions.Compiled);
    // Après « n° », un numéro de requête (« 40454/07 ») : le 4 ouvert de Cascadia Mono est lu « u », « g » ou « q ».
    private static readonly Regex requete = new(@"(?<=\bn[o°º•] )[\dugqoOaeêés@]{1,6}/[\dugqoOaeêés@]{2}(?![\p{L}\d])", RegexOptions.Compiled);
    // Après « n° », un pourvoi « 05-13.255 » dont un segment n'a gardé aucun vrai chiffre (« as-13.255 »).
    private static readonly Regex pourvoi = new(@"(?<=\bn[o°º•] )[\d@oOøaeêésSl]{2}-[\d@oOøaeêésSl]{2}\.[\d@oOøaeêésSl]{3}(?![\p{L}\d])", RegexOptions.Compiled);

    private static string Chiffres(string m) => new(m.Select(c => c switch
    {
        '@' or 'o' or 'O' or 'ø' or 'a' or 'e' or 'ê' or 'é' or 'è' => '0',
        's' or 'S' => '5',
        'l' => '1',
        _ => c,
    }).ToArray());

    public static string Corriger(string s)
    {
        s = groupe.Replace(s, m =>
        {
            var v = m.Value;
            int chiffres = v.Count(char.IsDigit);
            // Assez de vrais chiffres, et un séparateur ou une année : sinon, c'est un mot.
            bool annee = v.Length == 4 && (v[0] is '1' or '2') && chiffres >= 2;
            if (chiffres < 2 || chiffres * 2 < v.Count(c => c is not ('/' or '.' or '-')) || !(annee || v.IndexOfAny(new[] { '/', '-', '.' }) > 0)) return v;
            // Segment par segment, entre « / », « . » et « - » : « 6.1.a » ou « 29-1a » sont des références justes.
            var morceaux = Regex.Split(v, "([/.\\-])");
            for (int i = 0; i < morceaux.Length; i += 2)
            {
                var m2 = morceaux[i];
                if (!m2.Any(char.IsDigit)) continue;
                // « 1a » : un chiffre puis une lettre n'est un chiffre mal lu qu'après « / » (« /7e » pour « /70 »).
                if (m2.Length == 2 && char.IsDigit(m2[0]) && char.IsLetter(m2[1]) && !(i > 0 && morceaux[i - 1] == "/")) continue;
                morceaux[i] = Chiffres(m2);
            }
            var r = string.Concat(morceaux);
            // Une année : seulement si le résultat en est une (« 127a » n'est pas « 1270 »).
            if (annee && v.IndexOfAny(new[] { '/', '-', '.' }) < 0 && !(int.TryParse(r, out var an) && an is >= 1800 and <= 2099)) return v;
            return r;
        });
        s = pourvoi.Replace(s, m => m.Value.Count(char.IsDigit) >= 3 ? Chiffres(m.Value) : m.Value);
        s = requete.Replace(s, m => new string(m.Value.Select(c => c switch
        {
            'u' or 'g' or 'q' => '4',
            '@' or 'o' or 'O' or 'a' or 'e' or 'ê' or 'é' => '0',
            's' => '5',
            _ => c,
        }).ToArray()));
        // « CDUE », « C)UE », « COUE » : le J mal lu.
        s = cour.Replace(s, m => "CJ" + m.Groups[1].Value);
        // « c-197/09 » : le C d'une affaire lu en minuscule.
        s = affaire.Replace(s, m => m.Groups[1].Value.ToUpperInvariant() + "-");
        return s;
    }
}
