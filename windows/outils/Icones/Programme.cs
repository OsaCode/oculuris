// Fabrique les icônes de l'application à partir des dessins de logos/ : dotnet run --project windows/outils/Icones
using System;
using System.IO;
using Oculuris;

namespace Oculuris { static class Ecrans { public static double EchellePrincipale => 1; } }

static class Programme
{
    [STAThread]
    static void Main(string[] a)
    {
        var dossier = a.Length > 0 ? a[0] : Path.Combine("..", "..", "Oculuris", "Ressources");
        Directory.CreateDirectory(dossier);
        var app = Icones.Application();
        var tailles = new[] { 16, 20, 24, 32, 40, 48, 64, 128, 256 };
        // Le carré blanc remplit mieux les petites icônes que la marge prévue pour macOS : on la réduit.
        var images = Array.ConvertAll(tailles, t => Icones.Rendre(app, t, -t * 0.08));
        File.WriteAllBytes(Path.Combine(dossier, "oculuris.ico"), Icones.Ico(images));
        File.WriteAllBytes(Path.Combine(dossier, "oculuris-256.png"), Icones.Png(Icones.Rendre(app, 256, -256 * 0.08)));
        Console.WriteLine("Icônes écrites dans " + Path.GetFullPath(dossier));
    }
}
