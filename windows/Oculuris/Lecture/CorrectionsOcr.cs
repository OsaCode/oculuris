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
    private static readonly Regex groupe = new(@"(?<![\p{L}\d@])[\d@oOøaeêéèsSlI][\d@oOøaeêéèsSlI/.\-]*[\d@oOøaeêéèsSlI](?![\p{L}\d@])", RegexOptions.Compiled);
    private static readonly Regex cour = new(@"\bC[)\]|DO0Il]([UC]E)\b", RegexOptions.Compiled);
    private static readonly Regex affaire = new(@"(?<![\p{L}])([ct])-(?=\d)", RegexOptions.Compiled);
    // Après « n° », un numéro de requête (« 40454/07 ») : le 4 ouvert de Cascadia Mono est lu « u », « g » ou « q ».
    private static readonly Regex requete = new(@"(?<=\bn[o°º•] )[\dugqoOaeêés@]{1,6}/[\dugqoOaeêés@]{2}(?![\p{L}\d])", RegexOptions.Compiled);

    public static string Corriger(string s)
    {
        s = groupe.Replace(s, m =>
        {
            var v = m.Value;
            int chiffres = v.Count(char.IsDigit);
            // Assez de vrais chiffres, et un séparateur ou une année : sinon, c'est un mot.
            bool annee = v.Length == 4 && (v[0] is '1' or '2') && chiffres >= 2;
            if (chiffres < 2 || chiffres * 2 < v.Count(c => c is not ('/' or '.' or '-')) || !(annee || v.IndexOfAny(new[] { '/', '-', '.' }) > 0)) return v;
            return new string(v.Select(c => c switch
            {
                '@' or 'o' or 'O' or 'ø' or 'a' or 'e' or 'ê' or 'é' or 'è' => '0',
                's' or 'S' => '5',
                'l' or 'I' => '1',
                _ => c,
            }).ToArray());
        });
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
