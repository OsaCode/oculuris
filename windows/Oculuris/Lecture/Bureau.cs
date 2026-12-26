using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice;
using Vortice.Mathematics;

namespace Oculuris;

/// <summary>Copie de l'écran tenue par la duplication du bureau (DXGI) : Windows ne livre une image que si l'écran a changé,
/// avec les zones changées, et la copie se fait sur la carte graphique. Contrairement à une lecture GDI, elle ne fige pas l'affichage.
/// Les fenêtres d'Oculuris en sont exclues, comme des autres captures.</summary>
public sealed class Miroir : IDisposable
{
    private readonly IDXGIAdapter1 adaptateur;
    private readonly IDXGIOutput1 sortie;
    private readonly ID3D11Device appareil;
    private readonly ID3D11DeviceContext contexte;
    private IDXGIOutputDuplication? duplication;
    private ID3D11Texture2D? copie;
    private bool complete;
    private RawRect[] zonesChangees = new RawRect[64];
    private byte[]? grille;
    private int grilleLargeur, grilleHauteur;
    private readonly List<System.Drawing.Rectangle> aRecalculer = new();
    private bool toutRecalculer = true;

    /// <summary>L'écran couvert, en pixels physiques du bureau.</summary>
    public readonly System.Drawing.Rectangle Cadre;
    /// <summary>Augmente à chaque changement de l'écran.</summary>
    public long Version { get; private set; }

    private Miroir(IDXGIAdapter1 a, IDXGIOutput1 s, System.Drawing.Rectangle cadre)
    {
        adaptateur = a;
        sortie = s;
        Cadre = cadre;
        D3D11.D3D11CreateDevice(a, DriverType.Unknown, DeviceCreationFlags.BgraSupport, new[] { FeatureLevel.Level_11_0, FeatureLevel.Level_10_1, FeatureLevel.Level_10_0 }, out appareil!, out contexte!).CheckError();
    }

    public void Dispose()
    {
        duplication?.Dispose();
        copie?.Dispose();
        contexte.Dispose();
        appareil.Dispose();
        sortie.Dispose();
        adaptateur.Dispose();
    }

    // Les écrans

    private static readonly object verrou = new();
    private static List<Miroir>? miroirs;
    private static DateTime echecDu = DateTime.MinValue;

    /// <summary>Le miroir de l'écran qui contient ce point, ou null si la duplication n'est pas possible (bureau à distance, écran tourné…).</summary>
    public static Miroir? Pour(System.Drawing.Rectangle zone)
    {
        lock (verrou)
        {
            if (miroirs == null)
            {
                // Après un échec, on retente de temps en temps : la session a pu revenir d'un bureau à distance.
                if ((DateTime.UtcNow - echecDu).TotalSeconds < 30) return null;
                try { miroirs = Enumerer(); }
                catch (Exception e) { Journal.Ecrire(e); echecDu = DateTime.UtcNow; return null; }
            }
            int cx = zone.Left + zone.Width / 2, cy = zone.Top + zone.Height / 2;
            foreach (var m in miroirs) if (m.Cadre.Contains(cx, cy)) return m;
            return null;
        }
    }

    /// <summary>Un écran a été branché, retiré ou redimensionné.</summary>
    public static void Oublier()
    {
        lock (verrou)
        {
            if (miroirs != null) foreach (var m in miroirs) lock (m) m.Dispose();
            miroirs = null;
            echecDu = DateTime.MinValue;
        }
    }

    private static List<Miroir> Enumerer()
    {
        var l = new List<Miroir>();
        using var fabrique = DXGI.CreateDXGIFactory1<IDXGIFactory1>();
        for (uint i = 0; fabrique.EnumAdapters1(i, out var a).Success; i++)
        {
            bool garde = false;
            for (uint j = 0; a.EnumOutputs(j, out var s).Success; j++)
            {
                var d = s.Description;
                // Un écran tourné livre une image tournée : il reste lu par GDI.
                if (!d.AttachedToDesktop || d.Rotation is not (ModeRotation.Identity or ModeRotation.Unspecified)) { s.Dispose(); continue; }
                var r = d.DesktopCoordinates;
                var s1 = s.QueryInterface<IDXGIOutput1>();
                s.Dispose();
                try
                {
                    a.AddRef();
                    l.Add(new Miroir(a, s1, System.Drawing.Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom)));
                    garde = true;
                }
                catch { s1.Dispose(); a.Release(); }
            }
            a.Release();
            _ = garde;
        }
        return l;
    }

    // L'image

    /// <summary>Prend en compte ce qui a changé depuis la dernière fois. Vrai si quelque chose a changé.</summary>
    private bool Actualiser()
    {
        // Juste après la création, la première image livrée est vide : la vraie suit aussitôt.
        for (int essai = 0; essai < 3; essai++)
        {
            var r = Acquerir(essai == 0 ? 0u : 300u);
            if (r != null) return r.Value;
        }
        return false;
    }

    /// <summary>Vrai si l'écran a changé, faux sinon, null si l'image livrée est à ignorer et qu'il n'y a pas encore de copie.</summary>
    private bool? Acquerir(uint attente)
    {
        if (duplication == null)
        {
            duplication = sortie.DuplicateOutput(appareil);
            complete = false;
            toutRecalculer = true;
        }
        var res = duplication.AcquireNextFrame(attente, out var info, out var ressource);
        if (res.Code == Vortice.DXGI.ResultCode.WaitTimeout.Code) return complete ? false : null;
        if (res.Failure)
        {
            // Changement de résolution, écran de verrouillage, demande d'autorisation : la duplication est à refaire.
            duplication.Dispose();
            duplication = null;
            if (res.Code == Vortice.DXGI.ResultCode.AccessLost.Code) return null;
            res.CheckError();
        }
        try
        {
            // Seule la souris a bougé.
            if (info.LastPresentTime == 0) return complete ? false : null;
            using var image = ressource!.QueryInterface<ID3D11Texture2D>();
            var desc = image.Description;
            // Seul le format 8 bits par couleur est lu.
            if (desc.Format != Format.B8G8R8A8_UNorm) return complete ? false : null;
            if (copie == null || copie.Description.Width != desc.Width || copie.Description.Height != desc.Height)
            {
                copie?.Dispose();
                copie = appareil.CreateTexture2D(new Texture2DDescription
                {
                    Width = desc.Width, Height = desc.Height, MipLevels = 1, ArraySize = 1, Format = desc.Format,
                    SampleDescription = new SampleDescription(1, 0), Usage = ResourceUsage.Staging, CPUAccessFlags = CpuAccessFlags.Read, BindFlags = BindFlags.None,
                });
                complete = false;
            }
            var changees = complete ? Changees(info) : null;
            if (changees == null)
            {
                contexte.CopyResource(copie, image);
                complete = true;
                toutRecalculer = true;
            }
            else
            {
                // Seules les zones changées sont recopiées : la copie garde le reste.
                foreach (var z in changees)
                {
                    contexte.CopySubresourceRegion(copie, 0, (uint)z.Left, (uint)z.Top, 0, image, 0, new Box(z.Left, z.Top, 0, z.Right, z.Bottom, 1));
                    aRecalculer.Add(z);
                }
                if (aRecalculer.Count > 400) { aRecalculer.Clear(); toutRecalculer = true; }
            }
            Version++;
            return true;
        }
        finally
        {
            ressource?.Dispose();
            duplication?.ReleaseFrame();
        }
    }

    /// <summary>Zones changées et zones déplacées (leur destination), en pixels de l'écran ; null pour tout reprendre.</summary>
    private List<System.Drawing.Rectangle>? Changees(OutduplFrameInfo info)
    {
        if (info.TotalMetadataBufferSize == 0) return new();
        var l = new List<System.Drawing.Rectangle>();
        int taille = Marshal.SizeOf<RawRect>();
        while (true)
        {
            var r = duplication!.GetFrameDirtyRects((uint)(zonesChangees.Length * taille), zonesChangees, out var requis);
            if (r.Success)
            {
                for (int i = 0; i < requis / taille; i++) Ajouter(zonesChangees[i]);
                break;
            }
            if (requis <= zonesChangees.Length * taille) return null;
            zonesChangees = new RawRect[requis / taille + 8];
        }
        var deplacees = new OutduplMoveRect[64];
        int tailleD = Marshal.SizeOf<OutduplMoveRect>();
        while (true)
        {
            var r = duplication.GetFrameMoveRects((uint)(deplacees.Length * tailleD), deplacees, out var requis);
            if (r.Success)
            {
                for (int i = 0; i < requis / tailleD; i++) Ajouter(deplacees[i].DestinationRect);
                break;
            }
            if (requis <= deplacees.Length * tailleD) return null;
            deplacees = new OutduplMoveRect[requis / tailleD + 8];
        }
        return l;

        void Ajouter(RawRect z)
        {
            var c = System.Drawing.Rectangle.FromLTRB(Math.Max(0, z.Left), Math.Max(0, z.Top), Math.Min(Cadre.Width, z.Right), Math.Min(Cadre.Height, z.Bottom));
            if (c.Width > 0 && c.Height > 0) l.Add(c);
        }
    }

    /// <summary>Lit une partie de la copie, en pixels de l'écran, réduite à <paramref name="l"/> × <paramref name="h"/> par moyenne des pixels.</summary>
    private Image? Lire(System.Drawing.Rectangle z, int l, int h)
    {
        if (copie == null || !complete) return null;
        var carte = contexte.Map(copie, 0, MapMode.Read, Vortice.Direct3D11.MapFlags.None);
        try
        {
            var p = new byte[l * h * 4];
            if (l == z.Width && h == z.Height)
            {
                for (int y = 0; y < h; y++) Marshal.Copy(carte.DataPointer + (z.Top + y) * (int)carte.RowPitch + z.Left * 4, p, y * l * 4, l * 4);
            }
            else Reduire(carte.DataPointer, (int)carte.RowPitch, z, l, h, p, 0, 0, l, h);
            return new Image(l, h, p);
        }
        finally { contexte.Unmap(copie, 0); }
    }

    /// <summary>Moyenne des pixels de chaque case de la réduction, pour les cases [x0, x1[ × [y0, y1[.</summary>
    private static unsafe void Reduire(IntPtr source, int pas, System.Drawing.Rectangle z, int l, int h, byte[] p, int x0, int y0, int x1, int y1)
    {
        var ligne = new long[(x1 - x0) * 4];
        byte* s = (byte*)source;
        for (int cy = y0; cy < y1; cy++)
        {
            int ya = z.Top + (int)((long)cy * z.Height / h), yb = z.Top + Math.Max((int)((long)(cy + 1) * z.Height / h), (int)((long)cy * z.Height / h) + 1);
            Array.Clear(ligne);
            for (int y = ya; y < yb; y++)
            {
                byte* r = s + (long)y * pas;
                for (int cx = x0; cx < x1; cx++)
                {
                    int xa = z.Left + (int)((long)cx * z.Width / l), xb = z.Left + Math.Max((int)((long)(cx + 1) * z.Width / l), (int)((long)cx * z.Width / l) + 1);
                    long b = 0, v = 0, rr = 0;
                    for (int x = xa; x < xb; x++) { byte* q = r + x * 4; b += q[0]; v += q[1]; rr += q[2]; }
                    int k = (cx - x0) * 4;
                    ligne[k] += b; ligne[k + 1] += v; ligne[k + 2] += rr; ligne[k + 3] += xb - xa;
                }
            }
            for (int cx = x0; cx < x1; cx++)
            {
                int k = (cx - x0) * 4, o = (cy * l + cx) * 4;
                long n = Math.Max(1, ligne[k + 3]);
                p[o] = (byte)(ligne[k] / n); p[o + 1] = (byte)(ligne[k + 1] / n); p[o + 2] = (byte)(ligne[k + 2] / n); p[o + 3] = 255;
            }
        }
    }

    /// <summary>Une partie du bureau (pixels physiques), ou null si elle déborde de cet écran.</summary>
    public Image? Prendre(System.Drawing.Rectangle zone, int l, int h)
    {
        lock (this)
        {
            Actualiser();
            var z = new System.Drawing.Rectangle(zone.Left - Cadre.Left, zone.Top - Cadre.Top, zone.Width, zone.Height);
            if (z.Left < 0 || z.Top < 0 || z.Right > Cadre.Width || z.Bottom > Cadre.Height) return null;
            return Lire(z, l, h);
        }
    }

    /// <summary>L'écran entier en petit et en niveaux de gris. Seules les cases changées depuis la dernière fois sont recalculées.</summary>
    public byte[]? Grille(int l, int h)
    {
        lock (this)
        {
            Actualiser();
            if (copie == null || !complete) return null;
            if (grille == null || grilleLargeur != l || grilleHauteur != h) { grille = new byte[l * h]; grilleLargeur = l; grilleHauteur = h; toutRecalculer = true; }
            if (!toutRecalculer && aRecalculer.Count == 0) return (byte[])grille.Clone();
            var carte = contexte.Map(copie, 0, MapMode.Read, Vortice.Direct3D11.MapFlags.None);
            try
            {
                var plein = new System.Drawing.Rectangle(0, 0, Cadre.Width, Cadre.Height);
                var couleurs = new byte[l * h * 4];
                void Cases(int x0, int y0, int x1, int y1)
                {
                    Reduire(carte.DataPointer, (int)carte.RowPitch, plein, l, h, couleurs, x0, y0, x1, y1);
                    for (int y = y0; y < y1; y++)
                        for (int x = x0; x < x1; x++)
                        {
                            int o = (y * l + x) * 4;
                            grille[y * l + x] = (byte)((couleurs[o] * 29 + couleurs[o + 1] * 150 + couleurs[o + 2] * 77) >> 8);
                        }
                }
                if (toutRecalculer) Cases(0, 0, l, h);
                else
                    foreach (var z in aRecalculer)
                        Cases((int)((long)z.Left * l / Cadre.Width), (int)((long)z.Top * h / Cadre.Height),
                            Math.Min(l, (int)(((long)z.Right * l + Cadre.Width - 1) / Cadre.Width)), Math.Min(h, (int)(((long)z.Bottom * h + Cadre.Height - 1) / Cadre.Height)));
            }
            finally { contexte.Unmap(copie, 0); }
            toutRecalculer = false;
            aRecalculer.Clear();
            return (byte[])grille.Clone();
        }
    }
}
