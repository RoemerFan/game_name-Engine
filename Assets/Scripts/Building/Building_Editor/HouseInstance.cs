using UnityEngine;

// =====================================================================
//  HouseInstance: Haengt an einem gebauten Haus und merkt sich den Bauplan.
//
//  Zwei Wege, ein Haus im Spiel zu benutzen:
//   1. Im Haus-Editor "Als Prefab speichern": Das Prefab enthaelt das fertige Haus (schnell, ein normales Prefab).
//      Das Prefab traegt dieses Skript nur zur Info (Grundflaeche).
//   2. Ein leeres Prefab mit diesem Skript und einem Bauplan: Das Haus wird beim Start aus dem Bauplan gebaut.
//
//  Das Haus steht mit dem Ursprung in der Mitte der Grundflaeche auf Bodenhoehe, die Vorderseite zeigt nach +Z.
// =====================================================================
public class HouseInstance : MonoBehaviour
{
    public HouseBlueprint blueprint;

    [Tooltip("An: Beim Start aus dem Bauplan bauen, wenn noch nichts darunter haengt.")]
    public bool buildAtStart = true;

    // Grundflaeche in Metern (Breite x Tiefe).
    public Vector2 Footprint
    {
        get { return blueprint != null ? blueprint.FootprintMeters() : Vector2.zero; }
    }

    private void Awake()
    {
        if (buildAtStart && blueprint != null && transform.childCount == 0)
            HouseBuilder.Fill(blueprint, transform);
    }
}