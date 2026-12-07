using System;
using UnityEngine;

namespace FMAlexjvScoutMetaFM27;

// Composant marqueur, injecte pour conserver le chemin de demarrage IL2CPP prouve.
// Pas de scan d'interface : il traite les hooks et surveille les changements de configuration.
public sealed class MetaWindow : MonoBehaviour
{
    public MetaWindow(IntPtr ptr) : base(ptr) { }

    // La surveillance de configuration est limitée à une vérification d'horodatage toutes les 30 images.
    private void Update()
    {
        Plugin.PollDisplayConfig();
        if (HoverBadges.Installed) HoverBadges.Tick();
    }
}
