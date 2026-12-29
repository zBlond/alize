using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using Microsoft.Win32;

namespace Alize
{
    /// <summary>Le réglage de Windows qui laisse le processeur dépasser sa vitesse de base. Remplacé par un faux dans les essais.</summary>
    internal interface IPuissance
    {
        /// <summary>Mode d'alimentation actif, ou null si Windows ne le dit pas.</summary>
        string Plan();
        uint? Lire(string plan, bool secteur);
        bool Ecrire(string plan, bool secteur, uint valeur);
        /// <summary>Fait relire ce mode d'alimentation à Windows, seulement s'il est toujours actif.</summary>
        bool Reprendre(string plan);
        /// <summary>Vitesse de base du processeur, en MHz.</summary>
        float? Base { get; }
    }

    internal sealed class PuissanceWindows : IPuissance
    {
        private static readonly Guid Processeur = new Guid("54533251-82be-4824-96c1-47b60b740d00");
        private static readonly Guid Depassement = new Guid("be337238-0d82-4146-a960-4f3749d470c7");

        public string Plan()
        {
            if (!Systeme.Windows) return null;
            IntPtr p;
            if (PowerGetActiveScheme(IntPtr.Zero, out p) != 0) return null;
            try { return ((Guid)Marshal.PtrToStructure(p, typeof(Guid))).ToString(); }
            finally { LocalFree(p); }
        }

        public uint? Lire(string plan, bool secteur)
        {
            Guid s = new Guid(plan), g = Processeur, r = Depassement;
            uint v;
            uint code = secteur ? PowerReadACValueIndex(IntPtr.Zero, ref s, ref g, ref r, out v) : PowerReadDCValueIndex(IntPtr.Zero, ref s, ref g, ref r, out v);
            return code == 0 ? v : (uint?)null;
        }

        public bool Ecrire(string plan, bool secteur, uint valeur)
        {
            Guid s = new Guid(plan), g = Processeur, r = Depassement;
            uint code = secteur ? PowerWriteACValueIndex(IntPtr.Zero, ref s, ref g, ref r, valeur) : PowerWriteDCValueIndex(IntPtr.Zero, ref s, ref g, ref r, valeur);
            if (code != 0) Journal.Ecrire("Mode Frais : Windows répond " + code);
            return code == 0;
        }

        public bool Reprendre(string plan)
        {
            if (Plan() != plan) return true;
            Guid s = new Guid(plan);
            return PowerSetActiveScheme(IntPtr.Zero, ref s) == 0;
        }

        public float? Base
        {
            get
            {
                try
                {
                    using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0"))
                    {
                        object v = k == null ? null : k.GetValue("~MHz");
                        return v is int && (int)v > 400 ? (int)v : (float?)null;
                    }
                }
                catch (Exception e)
                {
                    Journal.Ecrire("Vitesse de base du processeur", e);
                    return null;
                }
            }
        }

        [DllImport("powrprof.dll")] private static extern uint PowerGetActiveScheme(IntPtr racine, out IntPtr plan);
        [DllImport("powrprof.dll")] private static extern uint PowerSetActiveScheme(IntPtr racine, ref Guid plan);
        [DllImport("powrprof.dll")] private static extern uint PowerReadACValueIndex(IntPtr racine, ref Guid plan, ref Guid groupe, ref Guid reglage, out uint valeur);
        [DllImport("powrprof.dll")] private static extern uint PowerReadDCValueIndex(IntPtr racine, ref Guid plan, ref Guid groupe, ref Guid reglage, out uint valeur);
        [DllImport("powrprof.dll")] private static extern uint PowerWriteACValueIndex(IntPtr racine, ref Guid plan, ref Guid groupe, ref Guid reglage, uint valeur);
        [DllImport("powrprof.dll")] private static extern uint PowerWriteDCValueIndex(IntPtr racine, ref Guid plan, ref Guid groupe, ref Guid reglage, uint valeur);
        [DllImport("kernel32.dll")] private static extern IntPtr LocalFree(IntPtr p);
    }

    /// <summary>Ce que valait le réglage avant le mode Frais, écrit sur le disque avant de changer quoi que ce soit.</summary>
    [DataContract]
    internal sealed class ReglageGarde
    {
        [DataMember] public string Plan;
        [DataMember] public uint Secteur, Batterie;
    }

    /// <summary>
    /// Empêche le processeur de dépasser sa vitesse de base : il chauffe moins et va un peu moins vite.
    /// Le réglage d'avant est toujours remis : en repassant en Normal, en quittant, en désinstallant,
    /// et au lancement suivant si Alizé a été coupé brutalement.
    /// </summary>
    internal sealed class ModeFrais
    {
        private readonly IPuissance _p;
        private readonly string _fichier;
        private ReglageGarde _garde;
        private DateTime _prochain = DateTime.MinValue;
        private int _haut, _bas;
        private float _pointe;
        private bool _note;

        public bool Actif { get; private set; }
        /// <summary>Windows n'a pas accepté le changement.</summary>
        public bool Refuse { get; private set; }
        /// <summary>Windows a dit oui, mais le processeur dépasse quand même sa vitesse de base.</summary>
        public bool SansEffet { get; private set; }

        public ModeFrais(IPuissance p, string fichier)
        {
            _p = p;
            _fichier = fichier;
            _garde = Relire();
        }

        private ReglageGarde Relire()
        {
            ReglageGarde g = Fichiers.LireJson<ReglageGarde>(_fichier, false);
            Guid id;
            return g != null && Guid.TryParse(g.Plan, out id) ? g : null;
        }

        /// <summary>À appeler souvent : n'agit que si quelque chose doit changer.</summary>
        public void Tour(bool voulu, DateTime utc, float? mhz, float? charge)
        {
            if (!voulu)
            {
                if (Actif || _garde != null) Rendre();
                Refuse = SansEffet = false;
                _prochain = DateTime.MinValue;
                return;
            }

            if (Actif) Surveiller(mhz, charge);
            if (utc < _prochain) return;
            _prochain = utc.AddSeconds(Refuse ? 60 : 10);

            string plan = _p.Plan();
            if (plan == null)
            {
                Refuser("Windows ne donne pas son mode d'alimentation");
                return;
            }

            if (_garde != null && _garde.Plan != plan) Rendre(); // l'utilisateur a changé de mode d'alimentation
            uint? secteur = _p.Lire(plan, true), batterie = _p.Lire(plan, false);
            if (!secteur.HasValue || !batterie.HasValue)
            {
                Refuser("réglage illisible");
                return;
            }

            if (_garde == null)
            {
                var g = new ReglageGarde { Plan = plan, Secteur = secteur.Value, Batterie = batterie.Value };
                if (!Fichiers.EcrireJson(_fichier, g, false))
                {
                    Refuser("impossible de noter le réglage d'avant"); // sans ça, on ne saurait pas le remettre
                    return;
                }

                _garde = g;
            }

            if ((secteur != 0 || batterie != 0) && !(_p.Ecrire(plan, true, 0) && _p.Ecrire(plan, false, 0) && _p.Reprendre(plan)))
            {
                Rendre();
                Refuser("changement refusé");
                return;
            }

            if (!Actif)
            {
                _haut = _bas = 0;
                _pointe = 0;
                _note = false;
            }

            Actif = true;
            Refuse = false;
        }

        private void Refuser(string pourquoi)
        {
            if (!Refuse) Journal.Ecrire("Mode Frais refusé : " + pourquoi);
            Refuse = true;
            Actif = false;
        }

        /// <summary>Le logiciel de certains fabricants garde la main : on le voit à la vitesse du processeur, et on le dit.</summary>
        private void Surveiller(float? mhz, float? charge)
        {
            float? b = _p.Base;
            if (!mhz.HasValue || !b.HasValue || !(charge >= 15)) return;
            _pointe = Math.Max(_pointe, mhz.Value);
            if (mhz > b * 1.12f)
            {
                _haut++;
                _bas = 0;
            }
            else
            {
                _bas++;
                _haut = 0;
            }

            if (_haut >= 15) SansEffet = true;
            else if (_bas >= 15) SansEffet = false;
            if (_note || (_haut < 15 && _bas < 15)) return;
            _note = true;
            Journal.Ecrire(string.Format(CultureInfo.InvariantCulture, "Mode Frais : {0}, processeur à {1:0} MHz, pointe {2:0}, base {3:0}", SansEffet ? "sans effet" : "ça marche", mhz, _pointe, b));
        }

        /// <summary>Remet le réglage d'avant. Une valeur changée entre-temps par quelqu'un d'autre n'est pas touchée.</summary>
        public void Rendre()
        {
            Actif = false;
            SansEffet = false;
            ReglageGarde g = _garde;
            _garde = null;
            if (g == null) return;
            bool fait = Remettre(g.Plan, true, g.Secteur) & Remettre(g.Plan, false, g.Batterie);
            _p.Reprendre(g.Plan);
            if (!fait)
            {
                Journal.Ecrire("Mode Frais : le réglage d'avant n'a pas pu être remis, nouvel essai au prochain lancement");
                return;
            }

            try { File.Delete(_fichier); }
            catch (Exception e) { Journal.Ecrire("Note du mode Frais non supprimée", e); }
        }

        private bool Remettre(string plan, bool secteur, uint valeur)
        {
            uint? ici = _p.Lire(plan, secteur);
            if (!ici.HasValue) return true; // ce mode d'alimentation n'existe plus
            return ici != 0 || valeur == 0 || _p.Ecrire(plan, secteur, valeur);
        }
    }
}
