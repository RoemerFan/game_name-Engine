using UnityEngine;

// Wo darf ein Teil gebaut werden?
public enum PlacementSurface
{
    Ground,       // nur auf dem Boden
    Wall,         // nur an einer Wand
    GroundOrWall  // beides
}

// Optional an die Wurzel eines Maschinen-Prefabs haengen.
// Ohne dieses Skript darf ein Teil nur auf den Boden (wie bisher).
//
// Bei Wandmontage zeigt die Vorderseite der Maschine (blaue Z-Achse) von der
// Wand weg. Die Rueckseite (kleinste Z-Position der festen Collider) liegt an
// der Wand.
public class PlacementRules : MonoBehaviour
{
    public PlacementSurface surface = PlacementSurface.Ground;

    [Tooltip("An: Das Teil darf auch AUF anderen Maschinen und festen Flaechen stehen (nicht nur auf dem Boden), " +
             "z. B. ein Verteiler oder Messgeraet auf dem Kessel, einer Pumpe oder einem Tisch. " +
             "Gilt fuer alle Flaechen, deren Oberseite nach oben zeigt.")]
    public bool allowOnMachines = false;

    [Tooltip("Wie waagerecht muss die Flaeche mindestens sein (Neigung der Flaechen-Normale nach oben)? " +
             "1 = nur ganz ebene Flaechen, 0,7 = auch leicht schraege, 0 = auch senkrechte Waende, " +
             "-1 = ueberall, auch Decken und Unterseiten.")]
    [Range(-1f, 1f)]
    public float minUpNormal = 0.7f;

    [Tooltip("An: Auf schraegen Flaechen, Waenden und Decken dreht sich das Teil passend zur Flaeche " +
             "(nur wirksam mit 'Allow On Machines'). Mit der Drehtaste dreht man es zusaetzlich um die Flaechen-Normale.")]
    public bool alignToSurface = true;

    [Tooltip("Welche Achse des Prefabs zeigt von der Flaeche WEG (bei Boden: nach oben = (0,1,0))? " +
             "Bei einem Wandgeraet, dessen Vorderseite +Z ist, hier (0,0,1) setzen: Dann liegt seine Rueckseite an der Wand.")]
    public Vector3 mountAxis = Vector3.up;
}