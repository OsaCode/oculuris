using System;
using System.Collections.Generic;
using System.Windows;

namespace Oculuris;

/// <summary>La fenêtre des réglages.</summary>
public sealed partial class Reglages
{
    public const string Demander = "?";
    public static string CodeParDefaut
    {
        get => Preferences.Texte("codeParDefaut") ?? Demander;
        set => Preferences.Ecrire("codeParDefaut", value);
    }

    public enum Onglet { General, Apparence, Detection, Textes, Copiage }

    public Action? QuandReactiviteChange, QuandStyleChange, QuandLimitesChangent, QuandTransluciditeChange, Redemarrer;
    public Action<Rect>? QuandExemple;
    public Func<List<Abreviation>, List<Verdict>>? QuandAbreviationsChange;
    public Action<string>? QuandCodeChange;
}
