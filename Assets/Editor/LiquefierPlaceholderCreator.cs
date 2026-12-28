#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEngine;

// =====================================================================
//  LiquefierPlaceholderCreator: erzeugt das PLATZHALTER-Prefab der Kohleverfluessigung (nur Editor).
//
//  WICHTIG: Diese Datei gehoert in einen Ordner namens "Editor" (z. B. Assets/Editor/), NICHT nach Assets/Scripts.
//
//  Benutzung: Menue  Factocreative > Platzhalter > Kohleverfluessigung erzeugen
//  Es entsteht Assets/Prefabs/Placeholders/CoalLiquefierPlaceholder.prefab mit allem Noetigen:
//    - Sockel, Reaktor, Destillationskolonne, Schornstein, Kohletrichter, Schaltschrank
//    - Drehregler (LiquefierDial) am Schaltschrank, Stromanschluss (Port Power)
//    - drei farbige Platten: SCHWARZ = Kohle, GELB = Katalysator (Eisenbarren), BLAU = leerer Kanister
//    - CoalLiquefier ist schon eingestellt (Zonen passen zu den Platten)
//  Das Prefab traegst du beim BuildMenuController > Machine Prefabs ein (Kategorie "production" ist gesetzt).
//  Optional beim Maschinen-Skript "Slag Prefab" setzen (Schlacken-Gegenstand).
//
//  Masse: ca. 4,4 m x 3,4 m Grundflaeche, 4,2 m hoch. Vorne = +Z (dort liegen die drei Platten).
// =====================================================================
public static class LiquefierPlaceholderCreator
{
    private const string Folder = "Assets/Prefabs/Placeholders";

    [MenuItem("Factocreative/Platzhalter/Kohleverfluessigung erzeugen")]
    public static void Create()
    {
        Directory.CreateDirectory(Folder);
        AssetDatabase.Refresh();

        Material grey = MakeMaterial("LiqGrey", new Color(0.45f, 0.47f, 0.5f));
        Material dark = MakeMaterial("LiqDark", new Color(0.14f, 0.14f, 0.16f));
        Material rust = MakeMaterial("LiqRust", new Color(0.45f, 0.25f, 0.15f));
        Material orange = MakeMaterial("LiqOrange", new Color(0.9f, 0.4f, 0.1f));
        Material coalPad = MakeMaterial("LiqPadCoal", new Color(0.05f, 0.05f, 0.05f));
        Material catPad = MakeMaterial("LiqPadCatalyst", new Color(0.9f, 0.7f, 0.1f));
        Material outPad = MakeMaterial("LiqPadOutput", new Color(0.15f, 0.4f, 0.85f));

        GameObject root = new GameObject("CoalLiquefierPlaceholder");

        // ----- Sockel und Rahmen -----
        Part(PrimitiveType.Cube, "Sockel", root.transform, new Vector3(0f, 0.1f, 0f), new Vector3(4.4f, 0.2f, 3.4f), dark, false);

        // ----- Reaktor (stehender Zylinder mit Kuppel und Heizringen) -----
        Part(PrimitiveType.Cylinder, "Reaktor", root.transform, new Vector3(0f, 1.4f, -0.3f), new Vector3(1.4f, 1.2f, 1.4f), grey, false);
        Part(PrimitiveType.Sphere, "Kuppel", root.transform, new Vector3(0f, 2.6f, -0.3f), new Vector3(1.4f, 0.8f, 1.4f), grey, false);
        Part(PrimitiveType.Cylinder, "Ring1", root.transform, new Vector3(0f, 0.9f, -0.3f), new Vector3(1.5f, 0.05f, 1.5f), orange, false);
        Part(PrimitiveType.Cylinder, "Ring2", root.transform, new Vector3(0f, 1.6f, -0.3f), new Vector3(1.5f, 0.05f, 1.5f), orange, false);
        Part(PrimitiveType.Cylinder, "Ring3", root.transform, new Vector3(0f, 2.3f, -0.3f), new Vector3(1.5f, 0.05f, 1.5f), orange, false);

        // ----- Destillationskolonne (hoch und schlank) mit Boeden-Ringen -----
        Part(PrimitiveType.Cylinder, "Kolonne", root.transform, new Vector3(1.3f, 2.2f, -1.0f), new Vector3(0.7f, 2.0f, 0.7f), grey, false);

        for (int i = 0; i < 6; i++)
            Part(PrimitiveType.Cylinder, "KolonnenRing" + i, root.transform, new Vector3(1.3f, 0.7f + i * 0.6f, -1.0f), new Vector3(0.78f, 0.03f, 0.78f), dark, false);

        // Verbindungsrohr Reaktor -> Kolonne
        GameObject pipe = Part(PrimitiveType.Cylinder, "Verbindung", root.transform, new Vector3(0.7f, 2.7f, -0.65f), new Vector3(0.18f, 0.6f, 0.18f), rust, false);
        pipe.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);   // liegt waagerecht in X-Richtung

        // ----- Schornstein -----
        Part(PrimitiveType.Cylinder, "Schornstein", root.transform, new Vector3(-0.9f, 2.7f, -1.1f), new Vector3(0.4f, 1.5f, 0.4f), dark, false);
        Part(PrimitiveType.Cylinder, "SchornsteinKopf", root.transform, new Vector3(-0.9f, 4.2f, -1.1f), new Vector3(0.5f, 0.06f, 0.5f), grey, false);

        // ----- Kohletrichter links (Platte am Boden zeigt, wohin man die Kohle wirft) -----
        Part(PrimitiveType.Cube, "TrichterKasten", root.transform, new Vector3(-1.45f, 1.5f, -0.3f), new Vector3(0.9f, 0.9f, 1.1f), rust, false);
        GameObject chute = Part(PrimitiveType.Cylinder, "TrichterRohr", root.transform, new Vector3(-0.95f, 1.5f, -0.3f), new Vector3(0.3f, 0.35f, 0.3f), dark, false);
        chute.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);

        // ----- Schaltschrank hinten links mit Drehregler -----
        Part(PrimitiveType.Cube, "Schaltschrank", root.transform, new Vector3(-1.5f, 0.9f, -1.3f), new Vector3(1.0f, 1.4f, 0.5f), grey, false);
        Part(PrimitiveType.Cube, "Anzeigeband", root.transform, new Vector3(-1.5f, 1.35f, -1.04f), new Vector3(0.7f, 0.12f, 0.02f), orange, false);

        GameObject dial = new GameObject("Drehregler");
        dial.transform.SetParent(root.transform, false);
        dial.transform.localPosition = new Vector3(-1.5f, 0.95f, -1.04f);
        BoxCollider dialBox = dial.AddComponent<BoxCollider>();
        dialBox.size = new Vector3(0.3f, 0.3f, 0.15f);

        GameObject knob = Part(PrimitiveType.Cylinder, "Knopf", dial.transform, Vector3.zero, new Vector3(0.22f, 0.04f, 0.22f), orange, false);
        knob.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        Part(PrimitiveType.Cube, "Zeiger", knob.transform, new Vector3(0f, 1.1f, 0f), new Vector3(0.12f, 0.5f, 0.3f), dark, false);

        LiquefierDial dialScript = dial.AddComponent<LiquefierDial>();
        SetObject(dialScript, "knob", knob.transform);
        // Der Knopf dreht sich um seine lokale Z-Achse; bei der um 90 Grad gedrehten Scheibe ist das die Blickrichtung.

        // ----- drei Zonenplatten vorne -----
        Part(PrimitiveType.Cube, "PlatteKohle", root.transform, new Vector3(-1.6f, 0.21f, 0.6f), new Vector3(1.0f, 0.02f, 1.0f), coalPad, false);
        Part(PrimitiveType.Cube, "PlatteKatalysator", root.transform, new Vector3(0f, 0.21f, 1.1f), new Vector3(1.0f, 0.02f, 1.0f), catPad, false);
        Part(PrimitiveType.Cube, "PlatteKanister", root.transform, new Vector3(1.6f, 0.21f, 0.6f), new Vector3(1.0f, 0.02f, 1.0f), outPad, false);

        // ----- Collider (unsichtbar, einfache Boxen) -----
        AddBox(root.transform, "ColSockel", new Vector3(0f, 0.1f, 0f), new Vector3(4.4f, 0.2f, 3.4f));
        AddBox(root.transform, "ColReaktor", new Vector3(0f, 1.7f, -0.3f), new Vector3(1.5f, 3.0f, 1.5f));
        AddBox(root.transform, "ColKolonne", new Vector3(1.3f, 2.2f, -1.0f), new Vector3(0.8f, 4.0f, 0.8f));
        AddBox(root.transform, "ColTrichter", new Vector3(-1.45f, 1.5f, -0.3f), new Vector3(0.9f, 0.9f, 1.1f));
        AddBox(root.transform, "ColSchrank", new Vector3(-1.5f, 0.9f, -1.3f), new Vector3(1.0f, 1.4f, 0.5f));

        // ----- Stromanschluss hinten am Schaltschrank -----
        AddPowerPort(root.transform, new Vector3(-1.5f, 0.5f, -1.6f));

        // ----- Maschinen-Skript -----
        CoalLiquefier machine = root.AddComponent<CoalLiquefier>();
        SetBool(machine, "buildFallbackModel", false);
        SetVector(machine, "coalZoneCenter", new Vector3(-1.6f, 0.7f, 0.6f));
        SetVector(machine, "catalystZoneCenter", new Vector3(0f, 0.7f, 1.1f));
        SetVector(machine, "outputZoneCenter", new Vector3(1.6f, 0.7f, 0.6f));
        SetVector(machine, "zoneSize", new Vector3(1f, 1f, 1f));
        SetVector(machine, "slagPoint", new Vector3(0f, 1.1f, 1.55f));
        SetFloat(machine, "infoHeight", 4.8f);

        BuildCategory category = root.AddComponent<BuildCategory>();
        category.categoryId = "production";
        category.displayName = "Kohleverflüssigung";

        string path = Folder + "/CoalLiquefierPlaceholder.prefab";
        PrefabUtility.SaveAsPrefabAsset(root, path);
        Object.DestroyImmediate(root);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        Debug.Log("Kohleverfluessigung-Platzhalter erzeugt: " + path + ". Trage ihn beim BuildMenuController > Machine Prefabs ein.");
    }

    // ---------- Hilfen ----------

    private static GameObject Part(PrimitiveType type, string name, Transform parent, Vector3 pos, Vector3 scale, Material material, bool keepCollider)
    {
        GameObject g = GameObject.CreatePrimitive(type);
        g.name = name;
        g.transform.SetParent(parent, false);
        g.transform.localPosition = pos;
        g.transform.localScale = scale;
        g.GetComponent<Renderer>().sharedMaterial = material;

        if (!keepCollider)
            Object.DestroyImmediate(g.GetComponent<Collider>());

        return g;
    }

    private static void AddBox(Transform parent, string name, Vector3 pos, Vector3 size)
    {
        GameObject g = new GameObject(name);
        g.transform.SetParent(parent, false);
        g.transform.localPosition = pos;
        BoxCollider b = g.AddComponent<BoxCollider>();
        b.size = size;
    }

    private static void AddPowerPort(Transform parent, Vector3 pos)
    {
        GameObject go = new GameObject("StromPort");
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);   // Stecker zeigt nach hinten (-Z)

        SphereCollider col = go.AddComponent<SphereCollider>();
        col.isTrigger = true;
        col.radius = 0.15f;

        Port port = go.AddComponent<Port>();
        SerializedObject so = new SerializedObject(port);
        SerializedProperty medium = so.FindProperty("medium");

        if (medium != null)
            medium.enumValueIndex = (int)PortMedium.Power;

        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private static Material MakeMaterial(string name, Color color)
    {
        string path = Folder + "/" + name + ".mat";
        Material existing = AssetDatabase.LoadAssetAtPath<Material>(path);

        if (existing != null)
            return existing;

        Material m = new Material(Shader.Find("Standard"));
        m.color = color;
        m.SetFloat("_Glossiness", 0.15f);
        AssetDatabase.CreateAsset(m, path);
        return m;
    }

    private static SerializedProperty Prop(Object target, string field, out SerializedObject so)
    {
        so = new SerializedObject(target);
        SerializedProperty p = so.FindProperty(field);

        if (p == null)
            Debug.LogWarning("Feld '" + field + "' nicht gefunden in " + target.GetType().Name);

        return p;
    }

    private static void SetObject(Object target, string field, Object value)
    {
        SerializedObject so;
        SerializedProperty p = Prop(target, field, out so);

        if (p == null)
            return;

        p.objectReferenceValue = value;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void SetBool(Object target, string field, bool value)
    {
        SerializedObject so;
        SerializedProperty p = Prop(target, field, out so);

        if (p == null)
            return;

        p.boolValue = value;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void SetFloat(Object target, string field, float value)
    {
        SerializedObject so;
        SerializedProperty p = Prop(target, field, out so);

        if (p == null)
            return;

        p.floatValue = value;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void SetVector(Object target, string field, Vector3 value)
    {
        SerializedObject so;
        SerializedProperty p = Prop(target, field, out so);

        if (p == null)
            return;

        p.vector3Value = value;
        so.ApplyModifiedPropertiesWithoutUndo();
    }
}
#endif