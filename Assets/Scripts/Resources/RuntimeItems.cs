using UnityEngine;

// Erzeugt lose Gegenstaende, die sich komplett selbst zusammenbauen und deshalb kein Prefab brauchen
// (Holzstamm, Holzkohle). Das SaveSystem benutzt das beim Laden, wenn unter "Item Prefabs" nichts mit dem Namen steht.
public static class RuntimeItems
{
    public const string WoodLogName = "Holzstamm";
    public const string CharcoalName = "Holzkohle";

    // Gibt null zurueck, wenn der Name nicht zu einem selbstgebauten Gegenstand gehoert.
    public static GameObject Create(string name, Vector3 position, Quaternion rotation)
    {
        if (name == WoodLogName)
            return WoodLog.Create(position, rotation, 1f).gameObject;

        if (name == CharcoalName)
            return Charcoal.Create(position, rotation).gameObject;

        return null;
    }
}