#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

// Art eines Prefabs im Prefab-Manager.
public enum PrefabKind
{
    Machine,   // Maschine / Geraet (hat Ports, steht im Baumenue oder hat eine Kategorie)
    Item,      // loser Gegenstand (ItemTag / CollectibleCoal)
    Piece,     // Bauteil (BuildPiece: Platte, Mauer, Etagenboden)
    Other      // alles andere (wird nur auf Wunsch angezeigt)
}

// Ein gefundenes Problem. fix = Kennwort der Schnellreparatur (leer = keine).
public class PrefabProblem
{
    public bool error;
    public string text;
    public string fix = "";
}

// Alles, was der Prefab-Manager ueber ein Prefab weiss.
public class PrefabInfo
{
    public string path;
    public string name;
    public GameObject asset;
    public PrefabKind kind;
    public bool inMenu;
    public string category = "other";
    public bool hasCategoryComponent;
    public int portCount;
    public string portText = "";
    public bool hasCollider;
    public bool hasItemTag;
    public bool hasCollectible;

    // Gemessene Groesse des Modells (in Metern, mit Root-Skalierung), Mitte und Unterkante relativ zum Ursprung.
    public bool hasBounds;
    public Vector3 size;
    public Vector3 center;
    public float minY;
    public float colliderCover = -1f;   // Collider-Volumen / Modell-Volumen (-1 = kein Collider)
    public readonly List<string> missingLangs = new List<string>();
    public readonly List<PrefabProblem> problems = new List<PrefabProblem>();

    public int Errors { get { int n = 0; foreach (PrefabProblem p in problems) if (p.error) n++; return n; } }
    public int Warnings { get { int n = 0; foreach (PrefabProblem p in problems) if (!p.error) n++; return n; } }
}

// Sucht alle Prefabs des Projekts, ordnet sie ein und prueft sie.
public static class PrefabScanner
{
    // Das Baumenue, das gefunden wurde (in der Szene oder als Prefab). null = keines gefunden.
    public static BuildMenuController Controller;

    // Gueltige Kategorie-Kennwoerter (aus dem Controller, sonst die Standardkategorien).
    public static readonly List<string> CategoryIds = new List<string>();

    // Metalle aus der MetalRegistry (Kennwort + Anzeigename). Leer = keine MetalRegistry gefunden.
    public static readonly List<string> MetalIds = new List<string>();
    public static readonly List<string> MetalNames = new List<string>();

    // Eigene Pruefregeln (Assets/Editor/PrefabRegeln.asset), falls vorhanden.
    public static PrefabRuleSet Rules;

    // Hinweise, die nicht zu einem einzelnen Prefab gehoeren.
    public static readonly List<string> GlobalNotes = new List<string>();

    public static string NameKey(string prefabName)
    {
        return "machine." + prefabName;
    }

    public static List<PrefabInfo> Scan(bool includeOther)
    {
        List<PrefabInfo> result = new List<PrefabInfo>();
        Controller = null;
        CategoryIds.Clear();
        GlobalNotes.Clear();
        MetalIds.Clear();
        MetalNames.Clear();
        Rules = PrefabRuleSet.Find();

        MetalRegistry registry = null;

        foreach (MetalRegistry mr in Object.FindObjectsOfType<MetalRegistry>(true))
        {
            registry = mr;
            break;
        }

        foreach (BuildMenuController c in Object.FindObjectsOfType<BuildMenuController>(true))
        {
            Controller = c;
            break;
        }

        List<GameObject> assets = new List<GameObject>();

        foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            GameObject go = AssetDatabase.LoadAssetAtPath<GameObject>(path);

            if (go == null)
                continue;

            assets.Add(go);

            if (registry == null)
                registry = go.GetComponent<MetalRegistry>();

            if (Controller == null)
            {
                BuildMenuController c = go.GetComponent<BuildMenuController>();

                if (c != null)
                    Controller = c;
            }
        }

        if (registry != null && registry.metals != null)
        {
            foreach (MetalDef m in registry.metals)
            {
                if (m != null && !string.IsNullOrEmpty(m.id))
                {
                    MetalIds.Add(m.id);
                    MetalNames.Add(string.IsNullOrEmpty(m.displayName) ? m.id : m.id + "  –  " + m.displayName);
                }
            }
        }

        HashSet<GameObject> menu = new HashSet<GameObject>();

        if (Controller != null)
        {
            int empty = 0;

            if (Controller.machinePrefabs != null)
            {
                foreach (GameObject g in Controller.machinePrefabs)
                {
                    if (g == null)
                        empty++;
                    else
                        menu.Add(g);
                }
            }

            if (empty > 0)
                GlobalNotes.Add(empty + " leere Einträge in der Liste „Machine Prefabs“ des Baumenüs.");

            if (Controller.categories != null)
            {
                foreach (BuildMenuController.CategoryDef d in Controller.categories)
                {
                    if (d != null && !string.IsNullOrEmpty(d.id))
                        CategoryIds.Add(d.id.Trim().ToLowerInvariant());
                }
            }
        }
        else
        {
            GlobalNotes.Add("Kein BuildMenuController gefunden (weder in der geöffneten Szene noch als Prefab). Öffne die Spielszene, damit „Im Baumenü“ geprüft und eingetragen werden kann.");
        }

        if (CategoryIds.Count == 0)
            CategoryIds.AddRange(new[] { "power", "production", "fluids", "transport", "structures", "other" });

        foreach (GameObject go in assets)
        {
            PrefabInfo info = Classify(go, menu);

            if (info == null || (info.kind == PrefabKind.Other && !includeOther))
                continue;

            Check(info, go);
            result.Add(info);
        }

        result.Sort((a, b) =>
        {
            int k = a.kind.CompareTo(b.kind);
            return k != 0 ? k : string.Compare(a.name, b.name, System.StringComparison.OrdinalIgnoreCase);
        });

        return result;
    }

    private static PrefabInfo Classify(GameObject go, HashSet<GameObject> menu)
    {
        // Die eigenen Bausteine des Haus-Editors und das Baumenue selbst gehoeren nicht hierher.
        if (go.GetComponent<HouseModule>() != null || go.GetComponent<BuildMenuController>() != null)
            return null;

        PrefabInfo info = new PrefabInfo();
        info.asset = go;
        info.name = go.name;
        info.path = AssetDatabase.GetAssetPath(go);
        info.inMenu = menu.Contains(go);
        info.hasCategoryComponent = go.GetComponent<BuildCategory>() != null;
        info.category = BuildCategory.IdOf(go);
        info.hasItemTag = go.GetComponentInChildren<ItemTag>(true) != null;
        info.hasCollectible = go.GetComponentInChildren<CollectibleCoal>(true) != null;

        Port[] ports = go.GetComponentsInChildren<Port>(true);
        info.portCount = ports.Length;
        info.portText = PortSummary(ports);

        info.hasCollider = false;

        foreach (Collider c in go.GetComponentsInChildren<Collider>(true))
        {
            if (!c.isTrigger)
            {
                info.hasCollider = true;
                break;
            }
        }

        if (go.GetComponent<BuildPiece>() != null)
            info.kind = PrefabKind.Piece;
        else if (info.hasItemTag || info.hasCollectible)
            info.kind = PrefabKind.Item;
        else if (info.inMenu || info.portCount > 0 || info.hasCategoryComponent)
            info.kind = PrefabKind.Machine;
        else
            info.kind = PrefabKind.Other;

        return info;
    }

    // z. B. "2 Wasser, 1 Strom"
    private static string PortSummary(Port[] ports)
    {
        if (ports.Length == 0)
            return "";

        Dictionary<PortMedium, int> count = new Dictionary<PortMedium, int>();

        foreach (Port p in ports)
        {
            int n;
            count.TryGetValue(p.RawMedium, out n);
            count[p.RawMedium] = n + 1;
        }

        List<string> parts = new List<string>();

        foreach (KeyValuePair<PortMedium, int> kv in count)
            parts.Add(kv.Value + " " + MediumName(kv.Key));

        return string.Join(", ", parts.ToArray());
    }

    public static string MediumName(PortMedium m)
    {
        switch (m)
        {
            case PortMedium.Water: return "Wasser";
            case PortMedium.Steam: return "Dampf";
            case PortMedium.Soot: return "Ruß";
            case PortMedium.Power: return "Strom";
            case PortMedium.Any: return "Universell";
            case PortMedium.Melt: return "Schmelze";
            case PortMedium.Shaft: return "Welle";
        }

        return m.ToString();
    }

    public static Color MediumColor(PortMedium m)
    {
        switch (m)
        {
            case PortMedium.Water: return new Color(0.25f, 0.55f, 1f);
            case PortMedium.Steam: return new Color(0.85f, 0.85f, 0.9f);
            case PortMedium.Soot: return new Color(0.35f, 0.35f, 0.35f);
            case PortMedium.Power: return new Color(1f, 0.85f, 0.15f);
            case PortMedium.Any: return new Color(0.85f, 0.3f, 0.9f);
            case PortMedium.Melt: return new Color(1f, 0.5f, 0.1f);
            case PortMedium.Shaft: return new Color(0.4f, 0.85f, 0.4f);
        }

        return Color.white;
    }

    // ---------- Pruefungen ----------

    public static void Add(PrefabInfo info, bool error, string text, string fix = "")
    {
        PrefabProblem p = new PrefabProblem();
        p.error = error;
        p.text = text;
        p.fix = fix;
        info.problems.Add(p);
    }

    private static void Check(PrefabInfo info, GameObject go)
    {
        // Allgemein: fehlende Skripte, leere Materialien, Collider
        int missing = 0;
        int nullMats = 0;

        foreach (Transform t in go.GetComponentsInChildren<Transform>(true))
            missing += GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject);

        foreach (Renderer r in go.GetComponentsInChildren<Renderer>(true))
        {
            if (r is ParticleSystemRenderer)
                continue;

            foreach (Material m in r.sharedMaterials)
            {
                if (m == null)
                    nullMats++;
            }
        }

        if (missing > 0)
            Add(info, true, missing + " fehlende(s) Skript(e) im Prefab (Komponente zeigt „Missing“).");

        if (nullMats > 0)
            Add(info, false, nullMats + " leere(r) Materialplatz/-plätze (rosa Darstellung möglich).");

        CheckGeometry(info, go);
        CheckSettings(info, go);

        if (Rules != null)
            Rules.Evaluate(info, go);

        if (!info.hasCollider && (info.kind == PrefabKind.Machine || info.kind == PrefabKind.Piece || info.kind == PrefabKind.Item))
            Add(info, info.kind != PrefabKind.Item, "Kein fester Collider: Das Objekt kann nicht anvisiert/platziert werden.", "boxcollider");

        if (info.kind == PrefabKind.Machine || info.kind == PrefabKind.Piece)
        {
            if (Controller != null && !info.inMenu)
                Add(info, false, "Steht nicht in der Liste des Baumenüs (Machine Prefabs).", "menu");

            if (Controller != null && !CategoryIds.Contains(info.category))
                Add(info, false, "Kategorie „" + info.category + "“ gibt es im Baumenü nicht (landet in „other“).");

            CheckNames(info, go);
        }

        if (info.kind == PrefabKind.Machine)
        {
            if (info.portCount == 0)
                Add(info, false, "Hat keine Ports (Anschlüsse). Für reine Dekoration ist das in Ordnung.");

            foreach (Port p in go.GetComponentsInChildren<Port>(true))
            {
                if (p.RawMedium == PortMedium.Any && p.GetComponentInParent<UniversalJunction>() == null && p.GetComponentInParent<InlineDevice>() == null)
                {
                    Add(info, false, "Port „" + p.name + "“ ist „Any“ (universell), aber es gibt weder UniversalJunction noch InlineDevice am Prefab.");
                    break;
                }
            }
        }

        if (info.kind == PrefabKind.Item)
        {
            if (info.hasItemTag && !info.hasCollectible)
                Add(info, false, "ItemTag ohne CollectibleCoal: Der Gegenstand lässt sich nicht aufheben.");

            if (!info.hasItemTag && info.hasCollectible)
                Add(info, false, "Kein ItemTag: Der Gegenstand gilt als Kohle.", "itemtag");

            ItemTag tag = go.GetComponentInChildren<ItemTag>(true);

            if (tag != null && !string.IsNullOrEmpty(tag.metal) && MetalIds.Count > 0 && !MetalIds.Contains(tag.metal))
                Add(info, true, "Metall „" + tag.metal + "“ steht nicht in der MetalRegistry (bekannt: " + string.Join(", ", MetalIds.ToArray()) + ").");

            if (tag != null && (tag.kind == ItemKind.Ingot || tag.kind == ItemKind.Sheet || tag.kind == ItemKind.Rod) && string.IsNullOrEmpty(tag.metal))
                Add(info, false, "Barren/Blech/Stab ohne Metall (Feld „Metal“ im ItemTag leer).");
        }
    }

    // ---------- Groesse, Pivot, Collider, Ports ----------

    // Matrix, die einen Punkt im Koordinatensystem von t in das des Wurzelobjekts umrechnet (nur ueber die Hierarchie, ohne die Wurzel selbst).
    private static Matrix4x4 RelMatrix(Transform t, Transform root)
    {
        Matrix4x4 m = Matrix4x4.identity;

        for (Transform c = t; c != null && c != root; c = c.parent)
            m = Matrix4x4.TRS(c.localPosition, c.localRotation, c.localScale) * m;

        return m;
    }

    private static void Enc(Bounds local, Matrix4x4 m, ref Bounds b, ref bool any)
    {
        Vector3 e = local.extents;

        for (int i = 0; i < 8; i++)
        {
            Vector3 corner = local.center + new Vector3((i & 1) == 0 ? -e.x : e.x, (i & 2) == 0 ? -e.y : e.y, (i & 4) == 0 ? -e.z : e.z);
            Vector3 p = m.MultiplyPoint3x4(corner);

            if (!any)
            {
                b = new Bounds(p, Vector3.zero);
                any = true;
            }
            else
            {
                b.Encapsulate(p);
            }
        }
    }

    // Umfang aller Modelle (Meshes) im Koordinatensystem des Wurzelobjekts (ohne dessen Skalierung).
    public static bool RootBounds(GameObject root, out Bounds b)
    {
        b = new Bounds();
        bool any = false;

        foreach (MeshFilter mf in root.GetComponentsInChildren<MeshFilter>(true))
        {
            if (mf.sharedMesh == null || mf.GetComponent<Renderer>() == null)
                continue;

            Enc(mf.sharedMesh.bounds, RelMatrix(mf.transform, root.transform), ref b, ref any);
        }

        foreach (SkinnedMeshRenderer s in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            if (s.sharedMesh != null)
                Enc(s.sharedMesh.bounds, RelMatrix(s.transform, root.transform), ref b, ref any);
        }

        return any;
    }

    private static bool Near1(Vector3 s)
    {
        return Mathf.Abs(s.x - 1f) < 0.001f && Mathf.Abs(s.y - 1f) < 0.001f && Mathf.Abs(s.z - 1f) < 0.001f;
    }

    private static void CheckGeometry(PrefabInfo info, GameObject go)
    {
        Bounds rb;
        info.hasBounds = RootBounds(go, out rb);

        if (!info.hasBounds)
            return;

        Vector3 sc = go.transform.localScale;
        info.size = Vector3.Scale(rb.size, sc);
        info.center = Vector3.Scale(rb.center, sc);
        info.minY = rb.min.y * sc.y;

        bool placeable = info.kind == PrefabKind.Machine || info.kind == PrefabKind.Piece;

        if (!Near1(sc) && info.kind != PrefabKind.Other)
            Add(info, false, "Die Skalierung der Wurzel ist (" + sc.x.ToString("0.##") + ", " + sc.y.ToString("0.##") + ", " + sc.z.ToString("0.##") + ") statt 1. Das führt zu verzerrten Collidern und Ports. Besser im Modellprogramm bzw. am Import skalieren.");

        if (placeable)
        {
            if (Mathf.Abs(info.minY) > 0.05f)
                Add(info, false, "Der Ursprung (Pivot) liegt nicht am Boden: Die Unterkante des Modells ist " + Mathf.Abs(info.minY).ToString("0.00") + " m " + (info.minY > 0f ? "über" : "unter") + " dem Ursprung. Die Maschine schwebt oder versinkt beim Platzieren.", "pivot");

            float wide = Mathf.Max(info.size.x, info.size.z);

            if (info.kind == PrefabKind.Machine && (Mathf.Abs(info.center.x) > 0.25f * wide || Mathf.Abs(info.center.z) > 0.25f * wide))
                Add(info, false, "Der Ursprung liegt nicht in der Mitte (Modellmitte ist " + info.center.x.ToString("0.00") + " / " + info.center.z.ToString("0.00") + " m daneben). Drehen beim Platzieren wirkt dann ungewohnt.", "pivotxz");
        }

        if (info.kind == PrefabKind.Item)
        {
            float big = Mathf.Max(info.size.x, Mathf.Max(info.size.y, info.size.z));

            if (big > 2f)
                Add(info, false, "Der Gegenstand ist ungewöhnlich groß (" + big.ToString("0.0") + " m).");
            else if (big < 0.03f)
                Add(info, false, "Der Gegenstand ist ungewöhnlich klein (" + (big * 100f).ToString("0.0") + " cm). Einheit des Modells prüfen (Meter!).");
        }

        // Collider im Wurzel-System
        List<Bounds> boxes = new List<Bounds>();
        Bounds all = new Bounds();
        bool anyCol = false;

        foreach (Collider c in go.GetComponentsInChildren<Collider>(true))
        {
            if (c.isTrigger)
                continue;

            Matrix4x4 m = RelMatrix(c.transform, go.transform);
            BoxCollider box = c as BoxCollider;
            MeshCollider mesh = c as MeshCollider;
            SphereCollider sph = c as SphereCollider;
            CapsuleCollider cap = c as CapsuleCollider;
            Bounds local;

            if (box != null)
                local = new Bounds(box.center, box.size);
            else if (mesh != null && mesh.sharedMesh != null)
                local = mesh.sharedMesh.bounds;
            else if (sph != null)
                local = new Bounds(sph.center, Vector3.one * sph.radius * 2f);
            else if (cap != null)
                local = new Bounds(cap.center, new Vector3(cap.radius * 2f, cap.direction == 1 ? cap.height : cap.radius * 2f, cap.direction == 1 ? cap.radius * 2f : cap.height));
            else
                continue;

            Bounds inRoot = new Bounds();
            bool one = false;
            Enc(local, m, ref inRoot, ref one);

            if (box != null)
                boxes.Add(inRoot);

            if (!anyCol)
            {
                all = inRoot;
                anyCol = true;
            }
            else
            {
                all.Encapsulate(inRoot.min);
                all.Encapsulate(inRoot.max);
            }
        }

        if (anyCol && placeable)
        {
            float modelVol = Mathf.Max(0.0001f, rb.size.x * rb.size.y * rb.size.z);
            float colVol = all.size.x * all.size.y * all.size.z;
            info.colliderCover = colVol / modelVol;
            float maxSize = Mathf.Max(rb.size.x, Mathf.Max(rb.size.y, rb.size.z));

            if (info.colliderCover < 0.35f)
                Add(info, false, "Der Collider ist viel kleiner als das Modell (nur " + Mathf.RoundToInt(info.colliderCover * 100f) + " % des Volumens). Man läuft durch Teile der Maschine.");
            else if (info.colliderCover > 3f)
                Add(info, false, "Der Collider ist viel größer als das Modell (" + Mathf.RoundToInt(info.colliderCover * 100f) + " % des Volumens).");
            else if ((all.center - rb.center).magnitude > 0.35f * maxSize)
                Add(info, false, "Der Collider sitzt nicht am Modell (Mitte weicht " + (all.center - rb.center).magnitude.ToString("0.0") + " m ab).");
        }

        // Ports: tief im Modell versteckt oder nach innen gerichtet (nur gegen Box-Collider geprueft)
        if (boxes.Count > 0)
        {
            foreach (Port p in go.GetComponentsInChildren<Port>(true))
            {
                Matrix4x4 m = RelMatrix(p.transform, go.transform);
                Vector3 pos = m.MultiplyPoint3x4(Vector3.zero);
                Vector3 fwd = m.MultiplyVector(Vector3.forward).normalized;
                bool reported = false;

                foreach (Bounds b in boxes)
                {
                    float depth = Mathf.Min(Mathf.Min(pos.x - b.min.x, b.max.x - pos.x), Mathf.Min(Mathf.Min(pos.y - b.min.y, b.max.y - pos.y), Mathf.Min(pos.z - b.min.z, b.max.z - pos.z)));

                    if (depth > 0.3f)
                    {
                        Add(info, false, "Port „" + p.name + "“ steckt " + depth.ToString("0.0") + " m tief im Collider und ist kaum anzuvisieren. Nach außen an die Oberfläche setzen.");
                        reported = true;
                        break;
                    }

                    if (depth > -0.01f && b.Contains(pos + fwd * 0.4f) && !b.Contains(pos - fwd * 0.4f))
                    {
                        Add(info, false, "Port „" + p.name + "“ zeigt in das Modell hinein (blaue Z-Achse nach innen). Die Leitung würde durch die Maschine gehen.");
                        reported = true;
                        break;
                    }
                }

                if (reported)
                    break;
            }
        }
    }

    // ---------- Einstellungen der Skripte ----------

    private static readonly string[] ZeroKeywords = { "capacity", "kapazit", "maxpower", "maxflow", "volume" };

    private static bool SkipComponent(MonoBehaviour mb)
    {
        return mb is Port || mb is BuildCategory || mb is ItemTag || mb is BuildPiece || mb is PlacedMachine;
    }

    // Typische Fehler in den Zahlen: Kapazitaet/Leistung/Durchfluss = 0, leere Pflichtverweise.
    private static void CheckSettings(PrefabInfo info, GameObject go)
    {
        if (info.kind != PrefabKind.Machine)
            return;

        List<string> zero = new List<string>();
        List<string> empty = new List<string>();

        foreach (MonoBehaviour mb in go.GetComponentsInChildren<MonoBehaviour>(true))
        {
            if (mb == null || SkipComponent(mb))
                continue;

            SerializedObject so = new SerializedObject(mb);
            SerializedProperty it = so.GetIterator();
            bool enter = true;

            while (it.NextVisible(enter))
            {
                enter = false;

                if (it.propertyPath == "m_Script")
                    continue;

                string lower = it.name.ToLowerInvariant();

                if (it.propertyType == SerializedPropertyType.Float || it.propertyType == SerializedPropertyType.Integer)
                {
                    bool numeric = it.propertyType == SerializedPropertyType.Float ? it.floatValue <= 0f : it.intValue <= 0;

                    if (numeric)
                    {
                        foreach (string k in ZeroKeywords)
                        {
                            if (lower.Contains(k))
                            {
                                zero.Add(mb.GetType().Name + "." + it.name);
                                break;
                            }
                        }
                    }
                }
                else if (it.propertyType == SerializedPropertyType.ObjectReference && it.objectReferenceValue == null && !it.hasMultipleDifferentValues)
                {
                    string tip = it.tooltip ?? "";
                    string tl = tip.ToLowerInvariant();

                    if (tl.Contains("optional") || tl.Contains("leer") || tl.Contains("automatisch") || tl.Contains("sonst"))
                        continue;

                    empty.Add(mb.GetType().Name + "." + it.name);
                }
            }
        }

        if (zero.Count > 0)
            Add(info, false, "Zahlen stehen auf 0 (Kapazität/Leistung/Durchfluss?): " + Join(zero, 5));

        if (empty.Count > 0)
            Add(info, false, "Leere Verweise (evtl. vergessen einzutragen): " + Join(empty, 6));
    }

    private static string Join(List<string> list, int max)
    {
        List<string> shown = list.Count > max ? list.GetRange(0, max) : list;
        return string.Join(", ", shown.ToArray()) + (list.Count > max ? " … (+" + (list.Count - max) + ")" : "");
    }

    // Namen je Sprache: Schluessel machine.<Prefab-Name>
    private static void CheckNames(PrefabInfo info, GameObject go)
    {
        string key = NameKey(info.name);
        LocData.Row row = LocData.Find(key);
        string custom = BuildCategory.DisplayNameOf(go);

        foreach (string code in LocData.Codes)
        {
            string v = "";

            if (row != null)
                row.values.TryGetValue(code, out v);

            if (string.IsNullOrEmpty(v))
                info.missingLangs.Add(code);
        }

        if (info.missingLangs.Count == 0)
            return;

        bool deMissing = info.missingLangs.Contains("de");

        if (deMissing && string.IsNullOrEmpty(custom))
        {
            Add(info, false, "Kein Anzeigename: Im Baumenü steht der Prefab-Name. Schlüssel „" + key + "“ fehlt.", "names");
        }
        else if (!deMissing)
        {
            Add(info, false, "Übersetzung fehlt für: " + string.Join(", ", info.missingLangs.ToArray()) + " (Schlüssel „" + key + "“; dort wird der deutsche Text benutzt).");
        }
    }
}
#endif