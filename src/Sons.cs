using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;

namespace Alize
{
    internal enum Son { Clic, Bascule, Debut, Fin, Alerte }

    /// <summary>
    /// Petits sons fabriqués par l'appli, sans aucun fichier. Le son part quand un clic est accepté :
    /// jamais au survol, jamais sur un élément grisé ou déjà choisi.
    /// </summary>
    internal static class Sons
    {
        private const int Cadence = 32000;
        private const long Repos = 15000; // millisecondes sans geste avant de laisser dormir la carte son

        public static bool Actifs = true;

        /// <summary>Sons joués, pour les essais.</summary>
        internal static readonly List<Son> Joues = new List<Son>();

        // fréquence en Hz, durée en secondes, volume
        private static readonly float[][][] Notes =
        {
            new[] { new[] { 1250f, 0.060f, 0.36f } },
            new[] { new[] { 940f, 0.045f, 0.30f }, new[] { 1330f, 0.060f, 0.32f } },
            new[] { new[] { 523f, 0.09f, 0.24f }, new[] { 784f, 0.18f, 0.24f } },
            new[] { new[] { 784f, 0.09f, 0.22f }, new[] { 659f, 0.09f, 0.22f }, new[] { 523f, 0.22f, 0.22f } },
            new[] { new[] { 880f, 0.16f, 0.4f }, new[] { 660f, 0.16f, 0.4f }, new[] { 880f, 0.16f, 0.4f }, new[] { 660f, 0.3f, 0.4f } }
        };

        private static readonly IntPtr[] Banque = new IntPtr[Notes.Length]; // Windows lit cette mémoire pendant que le son joue : elle ne bouge pas
        private static long _dernierGeste;
        private static int _eveillee;

        /// <summary>L'alerte de température passe toujours : elle a son propre réglage.</summary>
        public static void Jouer(Son s)
        {
            if (!Actifs && s != Son.Alerte) return;
            if (!Systeme.Windows)
            {
                Joues.Add(s);
                return;
            }

            try
            {
                int i = (int)s;
                if (Banque[i] == IntPtr.Zero)
                {
                    byte[] wav = Fabriquer(Notes[i]);
                    IntPtr p = Marshal.AllocHGlobal(wav.Length);
                    Marshal.Copy(wav, 0, p, wav.Length);
                    Banque[i] = p;
                }

                PlaySound(Banque[i], IntPtr.Zero, 0x4 | 0x1 | 0x2); // en mémoire, sans attendre, et rien à la place si ça échoue
            }
            catch (Exception e)
            {
                Actifs = false;
                Journal.Ecrire("Sons", e);
            }
        }

        internal static byte[] Fabriquer(float[][] notes)
        {
            var pcm = new List<short>();
            foreach (float[] n in notes)
            {
                float f = n[0], d = n[1], v = n[2];
                for (int i = 0; i < (int)(d * Cadence); i++)
                {
                    // Attaque de 2 ms puis extinction : aucun craquement. L'octave au quart donne la rondeur.
                    double t = i / (double)Cadence, w = 2 * Math.PI * f * t;
                    double enveloppe = Math.Min(t / 0.002, 1) * Math.Exp(-5.5 * t / d);
                    pcm.Add((short)((Math.Sin(w) + 0.25 * Math.Sin(2 * w)) * enveloppe * v * 20000));
                }
            }

            for (int i = 0; i < Cadence / 100; i++) pcm.Add(0);
            int octets = pcm.Count * 2;
            var b = new byte[44 + octets];
            Ecrire(b, 0, 0x46464952);           // RIFF
            Ecrire(b, 4, 36 + octets);
            Ecrire(b, 8, 0x45564157);           // WAVE
            Ecrire(b, 12, 0x20746D66);          // fmt
            Ecrire(b, 16, 16);
            Ecrire(b, 20, 1 | (1 << 16));       // sons bruts, une voie
            Ecrire(b, 24, Cadence);
            Ecrire(b, 28, Cadence * 2);
            Ecrire(b, 32, 2 | (16 << 16));      // deux octets par mesure, 16 bits
            Ecrire(b, 36, 0x61746164);          // data
            Ecrire(b, 40, octets);
            for (int i = 0; i < pcm.Count; i++)
            {
                b[44 + 2 * i] = (byte)(pcm[i] & 255);
                b[45 + 2 * i] = (byte)((pcm[i] >> 8) & 255);
            }

            return b;
        }

        private static void Ecrire(byte[] b, int ou, int v)
        {
            for (int k = 0; k < 4; k++) b[ou + k] = (byte)((v >> (8 * k)) & 255);
        }

        /// <summary>
        /// Une carte son en veille met plus de temps à se réveiller que ne dure un clic : on ne l'entendrait pas.
        /// On joue donc du silence tant qu'on se sert de l'appli, et quinze secondes de plus.
        /// </summary>
        public static void Eveiller()
        {
            if (!Actifs || !Systeme.Windows) return;
            Interlocked.Exchange(ref _dernierGeste, Environment.TickCount);
            if (Interlocked.Exchange(ref _eveillee, 1) == 1) return;
            var f = new Thread(() =>
            {
                try { Silence(); }
                catch (Exception e) { Journal.Ecrire("Carte son", e); Thread.Sleep(30000); }
                Interlocked.Exchange(ref _eveillee, 0);
            }) { IsBackground = true, Name = "Alizé - son" };
            f.Start();
        }

        private static void Silence()
        {
            var format = new Format { Sorte = 1, Voies = 1, Cadence = Cadence, Octets = Cadence * 2, Bloc = 2, Bits = 16 };
            IntPtr h;
            if (waveOutOpen(out h, -1, ref format, IntPtr.Zero, IntPtr.Zero, 0) != 0)
            {
                Thread.Sleep(30000); // pas de carte son : inutile de réessayer à chaque geste
                return;
            }

            int taille = Marshal.SizeOf(typeof(Bloc)), octets = Cadence;
            IntPtr vide = Marshal.AllocHGlobal(octets), bloc = Marshal.AllocHGlobal(taille);
            try
            {
                Marshal.Copy(new byte[octets], 0, vide, octets);
                Marshal.StructureToPtr(new Bloc { Donnees = vide, Longueur = octets }, bloc, false);
                if (waveOutPrepareHeader(h, bloc, taille) == 0)
                {
                    var b = (Bloc)Marshal.PtrToStructure(bloc, typeof(Bloc));
                    b.Options |= 0x4 | 0x8; // début et fin de boucle
                    b.Boucles = -1;
                    Marshal.StructureToPtr(b, bloc, false);
                    waveOutWrite(h, bloc, taille);
                    while (Actifs && unchecked(Environment.TickCount - (int)Interlocked.Read(ref _dernierGeste)) < Repos) Thread.Sleep(1000);
                    waveOutReset(h);
                    waveOutUnprepareHeader(h, bloc, taille);
                }
            }
            finally
            {
                waveOutClose(h);
                Marshal.FreeHGlobal(bloc);
                Marshal.FreeHGlobal(vide);
            }
        }

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct Format { public short Sorte, Voies; public int Cadence, Octets; public short Bloc, Bits, Suite; }

        [StructLayout(LayoutKind.Sequential)]
        private struct Bloc { public IntPtr Donnees; public int Longueur, Lus; public IntPtr Perso; public int Options, Boucles; public IntPtr Suivant, Reserve; }

        [DllImport("winmm.dll", EntryPoint = "PlaySoundW")] private static extern bool PlaySound(IntPtr son, IntPtr module, uint options);
        [DllImport("winmm.dll")] private static extern int waveOutOpen(out IntPtr h, int carte, ref Format f, IntPtr rappel, IntPtr perso, int options);
        [DllImport("winmm.dll")] private static extern int waveOutPrepareHeader(IntPtr h, IntPtr bloc, int taille);
        [DllImport("winmm.dll")] private static extern int waveOutUnprepareHeader(IntPtr h, IntPtr bloc, int taille);
        [DllImport("winmm.dll")] private static extern int waveOutWrite(IntPtr h, IntPtr bloc, int taille);
        [DllImport("winmm.dll")] private static extern int waveOutReset(IntPtr h);
        [DllImport("winmm.dll")] private static extern int waveOutClose(IntPtr h);
    }
}
