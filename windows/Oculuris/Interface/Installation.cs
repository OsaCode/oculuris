using System;
using System.Diagnostics;
using System.IO;
using Microsoft.Win32;

namespace Oculuris;

/// <summary>Installation pour l'utilisateur seul, sans droits d'administrateur : le programme, un raccourci dans le menu Démarrer,
/// l'ouverture à la connexion et une entrée dans « Applications installées ».</summary>
public static class Installation
{
    public static string Exe => Path.Combine(Dossiers.Programme, Installateur.NomExe);
    private static string Raccourci => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Oculuris.lnk");
    private const string CleDemarrage = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string CleDesinstallation = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Oculuris";

    public static string Courant => Environment.ProcessPath ?? "";

    public static bool Installee => string.Equals(Path.GetFullPath(Courant), Path.GetFullPath(Exe), StringComparison.OrdinalIgnoreCase);

    /// <summary>Lancée depuis le fichier téléchargé, l'application propose de s'installer, puis se relance depuis sa place.
    /// Renvoie vrai si cette copie doit s'arrêter.</summary>
    public static bool ProposerSiBesoin()
    {
        if (Installee || Debugger.IsAttached || Courant.Length == 0 || Path.GetFileName(Courant).Equals("Oculuris.dll", StringComparison.OrdinalIgnoreCase)) { Actualiser(); return false; }
        // Une version déjà installée, plus récente ou égale : c'est elle qu'on ouvre.
        var dejaLa = File.Exists(Exe) ? FileVersionInfo.GetVersionInfo(Exe).ProductVersion?.Split('+')[0] : null;
        if (dejaLa != null && !Version.PlusRecente(Version.Courante, dejaLa))
        {
            Lancer(Exe);
            return true;
        }
        var r = Dialogue.Demander("Installer Oculuris sur ce PC ?",
            "Oculuris est ouverte depuis le fichier téléchargé. Elle va s'installer pour toi seul, sans droits d'administrateur, et s'ajouter au menu Démarrer. "
            + "Elle s'ouvrira aussi à chaque démarrage de session ; tu peux changer cela dans ses réglages.\n\nSinon, elle ne pourra pas se mettre à jour.",
            "Installer", "Continuer sans installer");
        if (r != true) return false;
        try
        {
            Installer();
            Lancer(Exe);
            return true;
        }
        catch (Exception e)
        {
            Dialogue.Dire("Installation impossible", e.Message + "\n\nOculuris continue depuis le fichier téléchargé.");
            return false;
        }
    }

    private static void Lancer(string exe) => Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(exe) });

    public static void Installer()
    {
        Directory.CreateDirectory(Dossiers.Programme);
        File.Copy(Courant, Exe, true);
        OuvertureAuDemarrage = true;
        Actualiser();
    }

    /// <summary>Raccourci et entrée de désinstallation, refaits à chaque lancement : ils suivent la version installée.</summary>
    public static void Actualiser()
    {
        if (!Installee) return;
        try { CreerRaccourci(); } catch { }
        try
        {
            using var k = Registry.CurrentUser.CreateSubKey(CleDesinstallation);
            k.SetValue("DisplayName", "Oculuris");
            k.SetValue("DisplayVersion", Version.Courante);
            k.SetValue("Publisher", "Oculuris");
            k.SetValue("DisplayIcon", Exe + ",0");
            k.SetValue("InstallLocation", Dossiers.Programme);
            k.SetValue("UninstallString", $"\"{Exe}\" --desinstaller");
            k.SetValue("NoModify", 1, RegistryValueKind.DWord);
            k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
            k.SetValue("URLInfoAbout", $"https://github.com/{Installateur.Depot}");
            k.SetValue("EstimatedSize", (int)(new FileInfo(Exe).Length / 1024), RegistryValueKind.DWord);
        }
        catch { }
        // La valeur de démarrage suit le programme s'il a changé de place.
        if (OuvertureAuDemarrage) OuvertureAuDemarrage = true;
    }

    private static void CreerRaccourci()
    {
        var type = Type.GetTypeFromProgID("WScript.Shell");
        if (type == null) return;
        dynamic shell = Activator.CreateInstance(type)!;
        dynamic l = shell.CreateShortcut(Raccourci);
        l.TargetPath = Exe;
        l.WorkingDirectory = Dossiers.Programme;
        l.Description = "Ouvre les articles et les arrêts cités à l'écran";
        l.IconLocation = Exe + ",0";
        l.Save();
    }

    public static bool OuvertureAuDemarrage
    {
        get
        {
            using var k = Registry.CurrentUser.OpenSubKey(CleDemarrage);
            return k?.GetValue("Oculuris") is string;
        }
        set
        {
            using var k = Registry.CurrentUser.CreateSubKey(CleDemarrage);
            if (value) k.SetValue("Oculuris", $"\"{(Installee ? Exe : Courant)}\" --demarrage");
            else k.DeleteValue("Oculuris", false);
        }
    }

    /// <summary>Appelée depuis « Applications installées ».</summary>
    public static void Desinstaller()
    {
        if (Dialogue.Demander("Désinstaller Oculuris ?", "Le programme, son raccourci et son ouverture au démarrage seront retirés.", "Désinstaller", "Annuler") != true) return;
        bool donnees = Directory.Exists(Dossiers.Racine)
            && Dialogue.Demander("Effacer aussi les textes téléchargés ?", $"Les bases officielles et les réglages sont dans {Dossiers.Racine}. Ils peuvent peser plusieurs gigaoctets.", "Effacer", "Garder") == true;
        foreach (var p in Process.GetProcessesByName("Oculuris"))
        {
            if (p.Id == Environment.ProcessId) continue;
            try { p.Kill(); p.WaitForExit(3000); } catch { }
        }
        OuvertureAuDemarrage = false;
        try { File.Delete(Raccourci); } catch { }
        try { Registry.CurrentUser.DeleteSubKeyTree(CleDesinstallation, false); } catch { }
        try { Trousseau.Ecrire("id", ""); Trousseau.Ecrire("secret", ""); } catch { }
        if (donnees) try { Directory.Delete(Dossiers.Racine, true); } catch { }
        // Le programme ne peut pas s'effacer lui-même pendant qu'il tourne : une invite de commandes le fait juste après.
        var dossier = Dossiers.Programme;
        Process.Start(new ProcessStartInfo("cmd.exe", $"/c ping -n 3 127.0.0.1 >nul & rmdir /s /q \"{dossier}\"") { CreateNoWindow = true, UseShellExecute = false, WorkingDirectory = Path.GetTempPath() });
    }
}
