using System;
using System.Collections.Generic;
using System.Text;
using System.Collections;
using UnityEngine;

// Rein optische Vegetation fuer die VoxelWorld: Gras, Buesche, Baeume und Waelder.
//
// Funktionsweise (alles zur Laufzeit, es werden keine Prefabs oder Editor-Skripte gebraucht):
//  - Die Welt wird in Flecken (Patches) von "patchSize" Metern geteilt. Rund um den Spieler werden die Flecken
//    nach und nach gefuellt und weit entfernte wieder entfernt.
//  - Alles ist deterministisch: Aus Weltseed + Flecken-Position ergibt sich immer dieselbe Bepflanzung.
//  - Gras und Buesche werden per GPU-Instancing gezeichnet (sehr guenstig). Baeume sind echte Objekte mit
//    Stamm-Kollision und der Komponente FellableTree (fuer spaeteres Faellen).
//  - Waelder entstehen ueber eine weiche Rauschkarte: dort steht die Baumdichte deutlich hoeher.
//  - Nichts waechst auf Schienen, in Doerfern, auf Gebaeuden/Objekten, an steilen Haengen oder auf Stein/Erde.
//  - Texturen (Rinde, Laub, Grashalme) werden beim Start per Code erzeugt - einfach, aber nicht einfarbig.
// Das Skript haengt sich beim Spielstart selbst an die VoxelWorld (falls nicht schon dort).
public class VegetationSystem : MonoBehaviour, ISaveable
{
    [Header("Allgemein")]
    public bool vegetationEnabled = true;
    [Tooltip("Groesse eines Flecks in Metern.")]
    public float patchSize = 16f;
    [Tooltip("Wie viele Flecken pro Bild hoechstens neu gebaut werden (hoeher = schneller gefuellt, aber Ruckler).")]
    public int patchesPerFrame = 4;
    [Tooltip("Zeitbudget pro Bild (Millisekunden) fuer das Bepflanzen neuer Flecken. Kleiner = weniger Ruckler, aber die Wiese waechst langsamer nach.")]
    public float buildBudgetMs = 2f;
    [Header("Sichtfeld-Vorrang (spart Arbeit hinter dem Spieler)")]
    [Tooltip("An: Pflanzen im Sichtfeld der Kamera werden zuerst und mit mehr Zeitbudget gebaut. Was hinter dem Spieler liegt, " +
             "kommt spaeter und nur bis zu einer kleineren Reichweite.")]
    public bool viewPriority = true;
    [Range(0.1f, 1f)]
    [Tooltip("Reichweite ausserhalb des Sichtfelds als Anteil der normalen Reichweite (0.5 = nur halb so weit). Dreht man sich um, " +
             "wird der Rest ganz normal nachgebaut.")]
    public float behindRadiusFactor = 0.5f;
    [Tooltip("Innerhalb dieses Abstands (Meter) wird immer in alle Richtungen gebaut (Schritte, Umdrehen).")]
    public float alwaysRadius = 18f;
    [Tooltip("Zeitbudget fuer Flecken IM Sichtfeld als Vielfaches von 'Build Budget Ms'.")]
    public float viewBudgetFactor = 1.5f;
    [Tooltip("Zeitbudget fuer Flecken AUSSERHALB des Sichtfelds als Vielfaches von 'Build Budget Ms'.")]
    public float behindBudgetFactor = 0.4f;
    [Tooltip("Dreht sich die Kamera um mehr als so viele Grad, wird die Bau-Reihenfolge sofort neu sortiert.")]
    public float rescanAngle = 20f;

    [Tooltip("Zusaetzlicher Zufalls-Wert, um die Verteilung zu aendern (zusaetzlich zum Weltseed).")]
    public int vegetationSeed = 7;

    [Header("Reichweiten (Meter um den Spieler)")]
    public float grassRadius = 35f;
    public float bushRadius = 60f;
    public float treeRadius = 90f;
    [Tooltip("Faktor, ab dem Dinge wieder entfernt werden (verhindert staendiges Auf- und Abbauen am Rand).")]
    public float unloadFactor = 1.25f;

    [Header("Gras")]
    public bool grass = true;
    [Tooltip("Grasbuschel pro Quadratmeter.")]
    public float grassDensity = 1.2f;
    public Vector2 grassSize = new Vector2(0.7f, 1.3f);
    public Color grassTint = new Color(0.82f, 0.95f, 0.7f, 1f);
    [Range(0f, 1f)] public float grassMinNormalY = 0.7f;
    [Tooltip("Ausduennen in der Ferne: So viel Prozent (0..1) der Buschel bleiben am aeussersten Rand der Grasreichweite.")]
    [Range(0.1f, 1f)] public float grassFarDensity = 0.35f;
    [Tooltip("Ab diesem Anteil der Grasreichweite (0..1) beginnt das Ausduennen. Dahinter werden Flecken zuerst nur DUENN gebaut " +
             "(spart Bauzeit) und mit einem einfacheren Grasmodell gezeichnet; kommt man naeher, werden sie vervollstaendigt.")]
    [Range(0f, 1f)] public float grassThinStart = 0.5f;
    [Tooltip("Zusaetzliche Buschel NAHE beim Spieler, damit die Wiese direkt um einen herum nicht kahl wirkt (0 = aus, 0.8 = bis zu 80 % mehr, 2 = dreimal so viele). " +
             "Nach aussen nimmt es weich ab. Kostet nur dort etwas Grafikleistung, wo man hinschaut.")]
    [Range(0f, 3f)] public float grassNearBoost = 0.8f;
    [Tooltip("Bis zu dieser Entfernung (Meter) gibt es die zusaetzlichen Buschel; sie nehmen nach aussen weich bis 0 ab.")]
    public float grassNearRadius = 30f;
    [Tooltip("An: Ferne Flecken benutzen ein einfacheres Grasmodell (weniger Halme je Buschel, breiter). Spart Grafikleistung.")]
    public bool grassFarLod = true;
    [Range(2, 12)]
    [Tooltip("Halme je Buschel im einfachen Fern-Modell.")]
    public int farBladesPerTuft = 5;
    [Tooltip("Wie viel breiter die Halme im Fern-Modell sind (gleicht die geringere Zahl aus).")]
    public float farBladeWidth = 1.8f;
    [Tooltip("An: Ferne Flecken werden zuerst nur duenn gebaut und beim Naeherkommen vervollstaendigt (spart Bauzeit).")]
    public bool grassSparseBuild = true;

    [Header("Farbvariation (nur mit Wind-Shader)")]
    [Tooltip("Wie stark sich jede einzelne Pflanze in der Helligkeit unterscheidet (0 = alle gleich).")]
    [Range(0f, 0.6f)] public float colorVariation = 0.2f;
    [Tooltip("Wie stark grosse, trockene (gelbliche) Flecken in der Wiese sind (0 = keine).")]
    [Range(0f, 1f)] public float dryPatches = 0.35f;

    [Header("Gras: Leistung")]
    [Tooltip("An: Jeder Buschel besteht aus echten, spitzen Halmen (Dreiecke) statt aus Flaechen mit ausgeschnittener Textur. " +
             "Das ist fuer die Grafikkarte billiger (kein Alpha-Test). Aus: die bisherigen gekreuzten Flaechen.")]
    public bool grassBlades = true;
    [Tooltip("Halme pro Buschel (nur bei 'Grass Blades').")]
    [Range(4, 24)] public int bladesPerTuft = 12;
    [Tooltip("An: Gras erscheint auch in der Tiefen-Textur (die noetig ist, wenn Schatten/Effekte sie nutzen). " +
             "Aus (empfohlen): Gras wird dort ausgelassen, das spart einen teuren Durchgang. Dafuer wirft Gras keinen Schatten auf sich selbst.")]
    public bool grassInDepthPass = false;

    [Header("Buesche")]
    public bool bushes = true;
    public float bushDensityMeadow = 0.004f;
    public float bushDensityForest = 0.012f;
    public Vector2 bushSize = new Vector2(0.7f, 1.5f);
    public Color bushTint = new Color(0.85f, 0.95f, 0.8f, 1f);

    [Header("Baeume")]
    public bool trees = true;
    [Tooltip("Nur Baeume naeher als das (Meter) bekommen ein echtes Objekt mit Kollision (zum Faellen). Weiter weg werden sie nur gezeichnet.")]
    public float treeColliderRadius = 30f;
    [Tooltip("Baeume pro Quadratmeter auf freier Flaeche.")]
    public float treeDensityMeadow = 0.0012f;
    [Tooltip("Baeume pro Quadratmeter im Wald.")]
    public float treeDensityForest = 0.03f;
    public Vector2 treeSize = new Vector2(0.8f, 1.4f);
    [Tooltip("Mindestabstand zwischen zwei Baeumen (Meter).")]
    public float treeMinSpacing = 2.2f;
    [Range(0f, 1f)] public float treeMinNormalY = 0.85f;
    public Color leafTint = new Color(0.9f, 1f, 0.85f, 1f);
    [Tooltip("Wie viele verschiedene Baumformen erzeugt werden.")]
    public int treeVariants = 5;

    [Header("Wald-Karte")]
    [Tooltip("Groesse der Waldflecken in Metern (groesser = weitraeumigere Waelder).")]
    public float forestScale = 220f;
    [Tooltip("Rausch-Schwelle: hoeher = weniger Wald.")]
    [Range(0f, 1f)] public float forestThreshold = 0.6f;
    [Tooltip("Weichheit des Waldrands.")]
    [Range(0.01f, 0.4f)] public float forestEdge = 0.1f;

    [Header("Leistung")]
    [Tooltip("Baeume werfen Schatten (Schatten kosten Leistung).")]
    public bool treeShadows = true;
    [Tooltip("Nur Baeume naeher als das (Meter) werfen Schatten. Ferne Baeume liegen ohnehin ausserhalb der Schattenreichweite " +
             "und kosten dort nur unnoetig. 0 = alle Baeume werfen Schatten.")]
    public float treeShadowDistance = 60f;
    [Tooltip("Buesche werfen Schatten.")]
    public bool bushShadows = false;
    [Tooltip("Pflanzen ausserhalb des Sichtfelds (plus dieser Rand in Metern, wegen der Schatten) werden nicht gezeichnet.")]
    public float cullMargin = 14f;

    [Header("Wind")]
    [Tooltip("An: Pflanzen bewegen sich leicht im Wind (braucht den Shader 'VegetationWind' in Assets/Resources).")]
    public bool wind = true;
    [Tooltip("Eigener Shader. Leer = wird aus Resources geladen (VegetationWind), sonst Standard.")]
    public Shader windShader;
    [Tooltip("Ausschlag in Metern an der Spitze: Gras / Buesche / Baumkronen.")]
    public float grassWind = 0.1f;
    public float bushWind = 0.05f;
    public float treeWind = 0.1f;
    [Tooltip("Tempo des Windes.")]
    public float windSpeed = 1.4f;
    [Tooltip("An: Windrichtung und -staerke kommen vom SkyController (gleiche Richtung wie die Wolken).")]
    public bool windFollowsSky = true;
    [Tooltip("Zusaetzlicher Faktor auf die Windstaerke des SkyControllers.")]
    public float windSkyMultiplier = 1f;

    [Header("Abstaende")]
    [Tooltip("Abstand zu Schienen, in dem nichts waechst.")]
    public float railClearance = 4f;
    [Tooltip("Zusaetzlicher Abstand um Doerfer (ueber deren Radius hinaus) fuer Baeume und Buesche.")]
    public float villageClearance = 8f;
    [Tooltip("Gras bleibt so weit (Meter) von Strassen, Bahnsteigen, Gleisbetten und Gebaeuden weg.")]
    public float grassFootprintMargin = 0.6f;

    // ---------------------------------------------------------------- intern

    private class Patch
    {
        public int x, z;
        public Vector3 center;
        public bool grassBuilt, bushBuilt, treeBuilt;
        public Matrix4x4[] grassM;
        public Matrix4x4[] grassExtra;   // zusaetzliche Buschel nahe beim Spieler (Kopien der echten, leicht versetzt)
        public int grassExtraN;          // so viele davon sind fertig
        public int grassExtraFor;        // fuer wie viele Original-Buschel (grassN) sie gebaut wurden
        public int grassN;
        public bool grassSparse;      // nur das duenne Anfangsstueck gebaut (Fleck liegt in der Ferne); wird beim Naeherkommen vervollstaendigt
        public int grassDoneI;        // so viele Zufallsversuche sind schon abgearbeitet
        public Matrix4x4[] bushM;
        public int bushN;
        public List<GameObject> treeObjects = new List<GameObject>();   // Kollider-Objekte der Baeume und Stuempfe
        public List<TreeInst> treeInst = new List<TreeInst>();          // Zeichen-Daten der Baeume (instanziert)
        public float retryAt;
        public bool hasRealTrees;
        public bool preciseChecked, precise;   // Ergebnis von PatchHasObjects (einmal pro Fleck)
    }

    // Ein Baum fuer das Zeichnen: Matrix und Form. Das Objekt traegt nur Kollision und FellableTree.
    private class TreeInst
    {
        public int id, variant;
        public Matrix4x4 m;
        public GameObject go;        // nur solange der Spieler nah ist (sonst null)
        public Vector3 pos;
        public float yaw, scale;
    }

    // Sammelt Matrizen in Bloecken zu je 1023 (Grenze von DrawMeshInstanced); Felder werden wiederverwendet.
    private class BatchSet
    {
        public Matrix4x4[][] arr = new Matrix4x4[8][];
        public int[] cnt = new int[8];
        public int used;

        public void Reset() { used = 0; }

        public void Add(Matrix4x4 m)
        {
            if (used == 0 || cnt[used - 1] >= 1023)
            {
                if (used == arr.Length)
                {
                    System.Array.Resize(ref arr, used * 2);
                    System.Array.Resize(ref cnt, used * 2);
                }
                if (arr[used] == null) arr[used] = new Matrix4x4[1023];
                cnt[used] = 0;
                used++;
            }
            arr[used - 1][cnt[used - 1]++] = m;
        }
    }

    private readonly BatchSet grassSet = new BatchSet();
    private readonly BatchSet grassFarSet = new BatchSet();   // Gras der fernen Flecken (einfacheres Modell)
    private readonly BatchSet bushSet = new BatchSet();
    private BatchSet[] treeSets;       // Baeume mit Schatten (nah)
    private BatchSet[] treeSetsFar;    // Baeume ohne Schatten (fern)
    private readonly Plane[] frustum = new Plane[6];

    private readonly Dictionary<long, Patch> patches = new Dictionary<long, Patch>();
    private readonly HashSet<int> felled = new HashSet<int>();
    private readonly List<Patch> removeList = new List<Patch>();
    private readonly List<long> candidates = new List<long>();

    private VoxelWorld world;
    private Transform container;
    private Mesh grassMesh, grassMeshFar, bushMesh;
    private Mesh[] treeMeshes;
    private Material grassMat, bushMat, barkMat, leafMat;
    private Texture2D grassTex, barkTex, leafTex, grassBladeTex;
    private float nextScan;
    private Vector3 lastScanForward = Vector3.forward;
    private readonly HashSet<long> inViewSet = new HashSet<long>();
    private readonly Plane[] scanFrustum = new Plane[6];
    private bool jobInView = true;
    private Vector3 lastScanPos = new Vector3(1e9f, 0f, 0f);
    private float forestOffset;

    // Beim Spielstart automatisch an die VoxelWorld haengen.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        VoxelWorld w = FindObjectOfType<VoxelWorld>();
        if (w != null && w.GetComponent<VegetationSystem>() == null && FindObjectOfType<VegetationSystem>() == null)
            w.gameObject.AddComponent<VegetationSystem>();
    }

    private static long Key(int x, int z) { return ((long)x << 32) ^ (uint)z; }

    private static int Hash(int a, int b, int c, int d)
    {
        unchecked
        {
            uint h = 2166136261u;
            h = (h ^ (uint)a) * 16777619u;
            h = (h ^ (uint)b) * 16777619u;
            h = (h ^ (uint)c) * 16777619u;
            h = (h ^ (uint)d) * 16777619u;
            h ^= h >> 15; h *= 2246822519u; h ^= h >> 13;
            return (int)h;
        }
    }

    private void Start()
    {
        world = VoxelWorld.Instance != null ? VoxelWorld.Instance : GetComponent<VoxelWorld>();
        container = new GameObject("Vegetation").transform;
        container.SetParent(transform, false);

        forestOffset = (Hash(world != null ? world.seed : 0, vegetationSeed, 1, 2) & 0xFFFF) * 0.37f;

        BuildTextures();
        BuildMaterials();
        BuildMeshes();

        // Diagnose (taucht im Player.log eines Builds auf): Welcher Shader wird benutzt, und kann die Grafikkarte Instancing?
        Debug.Log("Vegetation: Shader '" + (grassMat != null && grassMat.shader != null ? grassMat.shader.name : "keiner") +
                  "', unterstuetzt=" + (grassMat != null && grassMat.shader != null && grassMat.shader.isSupported) +
                  ", Instancing=" + SystemInfo.supportsInstancing);

        if (world != null)
            world.TerrainChanged += HandleTerrainChanged;

        // Inspector-Werte merken (= Grundlage fuer die Grafik-Einstellungen) und die Auswahl aus dem Menue uebernehmen.
        baseEnabled = vegetationEnabled;
        baseGrassRadius = grassRadius;
        baseBushRadius = bushRadius;
        baseTreeRadius = treeRadius;
        baseGrassDensity = grassDensity;
        baseTreeShadows = treeShadows;
        GraphicsSettings.Changed += ApplyGraphics;
        ApplyGraphics();
    }

    // ---------------------------------------------------------------- Grafik-Einstellungen (Menue)

    private bool baseEnabled, baseTreeShadows;
    private float baseGrassRadius, baseBushRadius, baseTreeRadius, baseGrassDensity;

    // Uebernimmt die Werte aus dem Reiter "Grafik" (Reichweiten, Dichte, Baumschatten, Vegetation an/aus).
    // Die Zahlen im Inspector gelten als "Standard 100 %".
    private void ApplyGraphics()
    {
        bool wasEnabled = vegetationEnabled;
        float oldDensity = grassDensity;

        vegetationEnabled = baseEnabled && GraphicsSettings.Vegetation;
        grassRadius = baseGrassRadius * GraphicsSettings.VegetationRange;
        bushRadius = baseBushRadius * GraphicsSettings.VegetationRange;
        treeRadius = baseTreeRadius * GraphicsSettings.VegetationRange;
        grassDensity = baseGrassDensity * GraphicsSettings.GrassDensity;
        treeShadows = baseTreeShadows && GraphicsSettings.TreeShadows;

        // Ausgeschaltet: alles abraeumen (sonst blieben unsichtbare Baeume mit Kollision stehen).
        if (wasEnabled && !vegetationEnabled)
        {
            job = null;

            foreach (Patch p in patches.Values)
                ClearTrees(p);

            patches.Clear();
            candidates.Clear();
        }

        // Andere Graswuchs-Dichte: Gras aller Flecken neu berechnen (das alte bleibt bis dahin sichtbar).
        if (vegetationEnabled && !Mathf.Approximately(oldDensity, grassDensity))
            foreach (Patch p in patches.Values)
                p.grassBuilt = false;
    }

    // Gelaende wurde veraendert (abgegraben, eingeebnet ...): Betroffene Flecken neu bepflanzen lassen, und
    // Baeume/Stuempfe ohne Boden darunter entfernen. Das alte Gras bleibt bis zur Neuberechnung sichtbar (kein Flackern).
    private void HandleTerrainChanged(Vector3 min, Vector3 max)
    {
        int x0 = Mathf.FloorToInt((min.x - 1f) / patchSize), x1 = Mathf.FloorToInt((max.x + 1f) / patchSize);
        int z0 = Mathf.FloorToInt((min.z - 1f) / patchSize), z1 = Mathf.FloorToInt((max.z + 1f) / patchSize);

        for (int px = x0; px <= x1; px++)
            for (int pz = z0; pz <= z1; pz++)
            {
                Patch p;
                if (!patches.TryGetValue(Key(px, pz), out p))
                    continue;

                p.grassBuilt = false;
                p.bushBuilt = false;
                p.preciseChecked = false;

                for (int i = p.treeObjects.Count - 1; i >= 0; i--)
                {
                    GameObject go = p.treeObjects[i];
                    if (go == null) { p.treeObjects.RemoveAt(i); continue; }

                    Vector3 q = go.transform.position;
                    if (q.x < min.x - 1f || q.x > max.x + 1f || q.z < min.z - 1f || q.z > max.z + 1f)
                        continue;

                    if (!HasGroundBelow(go))
                    {
                        // Ohne Boden verschwindet der Baum (bleibt aber als gefaellt/umgestaltet unberuehrt).
                        Destroy(go);
                        p.treeObjects.RemoveAt(i);
                        p.treeInst.RemoveAll(t => t.go == go);
                    }
                }

                // Baeume ohne Objekt (nur gezeichnet): entfernen, wenn der Boden darunter fehlt oder darueber liegt.
                for (int i = p.treeInst.Count - 1; i >= 0; i--)
                {
                    TreeInst t = p.treeInst[i];
                    if (t.go != null) continue;
                    if (t.pos.x < min.x - 1f || t.pos.x > max.x + 1f || t.pos.z < min.z - 1f || t.pos.z > max.z + 1f) continue;

                    float sy = world.GetSurfaceWorldY(t.pos.x, t.pos.z);
                    if (sy < t.pos.y - 1f || sy > t.pos.y + 0.6f)
                        p.treeInst.RemoveAt(i);
                }
            }
    }

    // Steht unter dem Objekt noch Voxel-Gelaende? (Eigene Collider des Objekts werden uebersprungen.)
    private bool HasGroundBelow(GameObject go)
    {
        Vector3 from = go.transform.position + Vector3.up * 0.6f;
        RaycastHit[] hits = Physics.RaycastAll(from, Vector3.down, 1.6f, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < hits.Length; i++)
        {
            if (hits[i].collider.transform.IsChildOf(go.transform)) continue;
            if (world.OwnsCollider(hits[i].collider)) return true;
        }
        return false;
    }

    private void OnDestroy()
    {
        GraphicsSettings.Changed -= ApplyGraphics;

        if (world != null)
            world.TerrainChanged -= HandleTerrainChanged;

        foreach (UnityEngine.Object o in new UnityEngine.Object[] { grassMesh, grassMeshFar, bushMesh, grassMat, bushMat, barkMat, leafMat, grassTex, grassBladeTex, barkTex, leafTex })
            if (o != null) Destroy(o);
        if (treeMeshes != null)
            foreach (Mesh m in treeMeshes) if (m != null) Destroy(m);
    }

    // ---------------------------------------------------------------- Speichern (gefaellte Baeume)

    public void MarkFelled(int id) { felled.Add(id); }

    // Steht ein (noch nicht gefaellter) Baum naeher als "radius" (Meter, waagerecht) an "pos"? Wird z. B. vom Gleisbau benutzt,
    // damit keine Gleise durch Baeume gebaut werden. Gibt die Stelle des Baums zurueck.
    // Es zaehlen die Baeume der geladenen Flecken (also alle in der Naehe des Spielers).
    public bool TreeNear(Vector3 pos, float radius, out Vector3 treePos)
    {
        treePos = Vector3.zero;

        int x0 = Mathf.FloorToInt((pos.x - radius - 1f) / patchSize);
        int x1 = Mathf.FloorToInt((pos.x + radius + 1f) / patchSize);
        int z0 = Mathf.FloorToInt((pos.z - radius - 1f) / patchSize);
        int z1 = Mathf.FloorToInt((pos.z + radius + 1f) / patchSize);

        for (int pz = z0; pz <= z1; pz++)
        {
            for (int px = x0; px <= x1; px++)
            {
                Patch patch;

                if (!patches.TryGetValue(Key(px, pz), out patch))
                    continue;

                for (int i = 0; i < patch.treeInst.Count; i++)
                {
                    TreeInst t = patch.treeInst[i];

                    if (felled.Contains(t.id))
                        continue;

                    float dx = t.pos.x - pos.x;
                    float dz = t.pos.z - pos.z;
                    float r = radius + 0.25f * t.scale;   // Stammdicke

                    if (dx * dx + dz * dz < r * r)
                    {
                        treePos = t.pos;
                        return true;
                    }
                }
            }
        }

        return false;
    }

    // Ein Baum faellt: aus der gesammelten Zeichnung nehmen und das Objekt selbst mit Modell versehen (es kippt um).
    public void BeginFall(FellableTree tree)
    {
        if (tree == null) return;

        Vector3 q = tree.transform.position;
        Patch p;
        if (patches.TryGetValue(Key(Mathf.FloorToInt(q.x / patchSize), Mathf.FloorToInt(q.z / patchSize)), out p))
        {
            p.treeInst.RemoveAll(t => t.go == tree.gameObject);
            p.treeObjects.Remove(tree.gameObject);
        }

        if (tree.variant >= 0 && tree.variant < treeMeshes.Length && tree.GetComponent<MeshFilter>() == null)
        {
            MeshFilter mf = tree.gameObject.AddComponent<MeshFilter>();
            mf.sharedMesh = treeMeshes[tree.variant];
            MeshRenderer mr = tree.gameObject.AddComponent<MeshRenderer>();
            mr.sharedMaterials = new Material[] { barkMat, leafMat };
        }
    }

    // Erzeugt den Stumpf eines gefaellten Baums und haengt ihn an den Fleck, zu dem er gehoert
    // (er verschwindet also mit dem Fleck und wird beim erneuten Bepflanzen wieder erzeugt).
    public GameObject CreateStump(Vector3 position, float yaw, float s)
    {
        GameObject stump = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        stump.name = "Baumstumpf";
        stump.transform.SetParent(container != null ? container : transform, false);
        stump.transform.position = position + Vector3.up * (0.2f * s);
        stump.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        stump.transform.localScale = new Vector3(0.55f * s, 0.2f * s, 0.55f * s);
        if (barkMat != null)
            stump.GetComponent<Renderer>().sharedMaterial = barkMat;

        Patch p;
        int px = Mathf.FloorToInt(position.x / patchSize);
        int pz = Mathf.FloorToInt(position.z / patchSize);
        if (patches.TryGetValue(Key(px, pz), out p))
            p.treeObjects.Add(stump);

        return stump;
    }

    public void SaveState(StateBag bag)
    {
        StringBuilder sb = new StringBuilder();
        foreach (int id in felled)
        {
            if (sb.Length > 0) sb.Append(',');
            sb.Append(id);
        }
        bag.SetString("veg.felled", sb.ToString());
    }

    public void LoadState(StateBag bag)
    {
        felled.Clear();
        string s = bag.GetString("veg.felled", "");
        if (string.IsNullOrEmpty(s)) return;
        foreach (string part in s.Split(','))
        {
            int id;
            if (int.TryParse(part, out id)) felled.Add(id);
        }
    }

    // ---------------------------------------------------------------- Hauptschleife

    private Vector3 FocusPos(out bool ok)
    {
        Transform t = world != null ? world.player : null;
        if (t == null && Camera.main != null) t = Camera.main.transform;
        ok = t != null;
        return ok ? t.position : Vector3.zero;
    }

    private void Update()
    {
        if (!vegetationEnabled || world == null || grassMesh == null)
            return;

        UpdateWind();

        bool ok;
        Vector3 pos = FocusPos(out ok);
        if (!ok) return;

        // Dreht sich die Kamera deutlich, sofort neu sortieren (aber hoechstens alle 0,15 s).
        bool turned = false;
        if (viewPriority && Camera.main != null && Time.time >= nextScan - 0.1f &&
            Vector3.Angle(Camera.main.transform.forward, lastScanForward) > rescanAngle)
            turned = true;

        if (Time.time >= nextScan || turned)
        {
            nextScan = Time.time + 0.4f;
            UnityEngine.Profiling.Profiler.BeginSample("Vegetation.Scan");
            Scan(pos);
            UnityEngine.Profiling.Profiler.EndSample();
        }

        UnityEngine.Profiling.Profiler.BeginSample("Vegetation.Build");
        Build(pos);
        UnityEngine.Profiling.Profiler.EndSample();

        UnityEngine.Profiling.Profiler.BeginSample("Vegetation.Draw");
        Draw();
        UnityEngine.Profiling.Profiler.EndSample();
    }

    // Windrichtung und -staerke an alle Pflanzen-Shader melden (vom SkyController, sonst fester Wind).
    private void UpdateWind()
    {
        Vector2 dir = new Vector2(0.8f, 0.6f);
        float strength = 1f, tempo = 1f;

        SkyController sky = windFollowsSky ? SkyController.Instance : null;
        if (sky != null)
        {
            float rad = sky.WindAngle * Mathf.Deg2Rad;
            dir = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad));
            // SkyController-Standard (0,01) entspricht Faktor 1
            strength = Mathf.Clamp(sky.WindSpeed / 0.01f, 0.1f, 3f) * windSkyMultiplier;
            tempo = Mathf.Lerp(0.8f, 1.4f, Mathf.Clamp01(strength / 3f));
        }

        Shader.SetGlobalVector("_VegWind", new Vector4(dir.x, dir.y, strength, tempo));
    }

    // Entfernt zu weit entfernte Teile und sortiert die noch zu bauenden Flecken nach Entfernung.
    private long[] candKeys = new long[0];
    private float[] candSort = new float[0];

    private void Scan(Vector3 pos)
    {
        UnityEngine.Profiling.Profiler.BeginSample("Veg.Scan.Patches");
        float maxR = Mathf.Max(grassRadius, bushRadius, treeRadius);
        float unload = unloadFactor;

        removeList.Clear();
        int realizeBudget = 24;
        foreach (Patch p in patches.Values)
        {
            float d = FlatDist(p.center, pos);
            if (p.treeInst.Count > 0) UpdateTreeObjects(p, pos, ref realizeBudget);
            if (p.grassBuilt && d > grassRadius * unload) { p.grassBuilt = false; p.grassM = null; p.grassN = 0; p.grassSparse = false; p.grassDoneI = 0; p.grassExtra = null; p.grassExtraN = 0; p.grassExtraFor = 0; }
            if (p.bushBuilt && d > bushRadius * unload) { p.bushBuilt = false; p.bushM = null; p.bushN = 0; }
            if (p.treeBuilt && d > treeRadius * unload) { ClearTrees(p); p.treeBuilt = false; }
            if (!p.grassBuilt && !p.bushBuilt && !p.treeBuilt && d > maxR * unload) removeList.Add(p);
        }
        foreach (Patch p in removeList) patches.Remove(Key(p.x, p.z));
        UnityEngine.Profiling.Profiler.EndSample();

        UnityEngine.Profiling.Profiler.BeginSample("Veg.Scan.Candidates");

        // Kandidaten: alle Flecken in Reichweite, die noch etwas zu bauen haben
        candidates.Clear();
        int r = Mathf.CeilToInt(maxR / patchSize) + 1;
        int cx = Mathf.FloorToInt(pos.x / patchSize);
        int cz = Mathf.FloorToInt(pos.z / patchSize);
        for (int dx = -r; dx <= r; dx++)
            for (int dz = -r; dz <= r; dz++)
                candidates.Add(Key(cx + dx, cz + dz));

        // Welche Flecken liegen im Sichtfeld? (gleiche Rechnung wie beim Zeichnen, inklusive Rand)
        inViewSet.Clear();
        Camera cam = Camera.main;

        if (viewPriority && cam != null)
        {
            lastScanForward = cam.transform.forward;
            GeometryUtility.CalculateFrustumPlanes(cam, scanFrustum);
            Vector3 size = new Vector3(patchSize + cullMargin * 2f, 600f, patchSize + cullMargin * 2f);

            for (int i = 0; i < candidates.Count; i++)
            {
                long key = candidates[i];
                int kx = (int)(key >> 32);
                int kz = (int)(key & 0xFFFFFFFF);
                Bounds b = new Bounds(new Vector3((kx + 0.5f) * patchSize, cam.transform.position.y, (kz + 0.5f) * patchSize), size);

                if (GeometryUtility.TestPlanesAABB(scanFrustum, b))
                    inViewSet.Add(key);
            }
        }

        UnityEngine.Profiling.Profiler.EndSample();
        UnityEngine.Profiling.Profiler.BeginSample("Veg.Scan.Sort");

        // Reihenfolge: erst alles im Sichtfeld (nah -> fern), dann der Rest (nah -> fern).
        // Schnell und ohne Speicherabfall: Sortierschluessel vorab berechnen und zwei Felder gemeinsam sortieren.
        int cc = candidates.Count;

        if (candKeys.Length < cc)
        {
            candKeys = new long[cc];
            candSort = new float[cc];
        }

        for (int i = 0; i < cc; i++)
        {
            long key = candidates[i];
            candKeys[i] = key;
            candSort[i] = PatchDist(key, pos) + (viewPriority && !inViewSet.Contains(key) ? 1e9f : 0f);
        }

        System.Array.Sort(candSort, candKeys, 0, cc);

        candidates.Clear();
        for (int i = 0; i < cc; i++)
            candidates.Add(candKeys[i]);

        UnityEngine.Profiling.Profiler.EndSample();
    }

    // Zusaetzliche Buschel fuer einen Fleck: Kopien der echten Buschel, leicht versetzt, gedreht und in der Groesse variiert.
    // Sie sitzen auf derselben Hoehe wie das Original (der Versatz ist klein), es muss also nichts neu gemessen werden.
    private void BuildGrassExtra(Patch p)
    {
        int copies = Mathf.Max(1, Mathf.CeilToInt(grassNearBoost));
        int total = p.grassN * copies;

        if (p.grassExtra == null || p.grassExtra.Length < total)
            p.grassExtra = new Matrix4x4[total];

        for (int j = 0; j < total; j++)
        {
            Matrix4x4 m = p.grassM[j % p.grassN];
            Vector3 pos = m.GetColumn(3);
            Quaternion rot = m.rotation;
            Vector3 sc = m.lossyScale;

            // Zufallswerte aus dem Index (stabil, ohne Zufallszahlengenerator)
            float h1 = Mathf.Abs(Mathf.Sin(j * 12.9898f + p.x * 78.233f + p.z * 37.719f));
            float h2 = Mathf.Abs(Mathf.Sin(j * 4.1414f + p.x * 19.19f + p.z * 53.53f));
            float h3 = Mathf.Abs(Mathf.Sin(j * 9.3131f + p.x * 31.7f + p.z * 11.3f));
            float ang = h1 * Mathf.PI * 2f;
            float off = 0.25f + h2 * 0.45f;

            pos += new Vector3(Mathf.Cos(ang) * off, 0f, Mathf.Sin(ang) * off);
            rot = Quaternion.Euler(0f, h3 * 360f, 0f) * rot;
            sc *= 0.85f + h1 * 0.3f;

            p.grassExtra[j] = Matrix4x4.TRS(pos, rot, sc);
        }

        p.grassExtraN = total;
        p.grassExtraFor = p.grassN;
    }

    private float PatchDist(long key, Vector3 pos)
    {
        int x = (int)(key >> 32);
        int z = (int)(key & 0xFFFFFFFF);
        float cx = (x + 0.5f) * patchSize - pos.x;
        float cz = (z + 0.5f) * patchSize - pos.z;
        return cx * cx + cz * cz;
    }

    private static float FlatDist(Vector3 a, Vector3 b)
    {
        float dx = a.x - b.x, dz = a.z - b.z;
        return Mathf.Sqrt(dx * dx + dz * dz);
    }

    // Laufende Aufbau-Arbeit (ein Fleck, eine Ebene). Sie wird in kleinen Haeppchen abgearbeitet (siehe Build),
    // damit ein einzelner Fleck nie ein ganzes Bild blockiert.
    private IEnumerator job;

    private void Build(Vector3 pos)
    {
        int picks = Mathf.Max(1, patchesPerFrame);
        System.Diagnostics.Stopwatch sw = System.Diagnostics.Stopwatch.StartNew();

        while (true)
        {
            float budget = buildBudgetMs * (viewPriority ? (jobInView ? viewBudgetFactor : behindBudgetFactor) : 1f);

            if (sw.Elapsed.TotalMilliseconds >= budget)
                return;

            if (job != null)
            {
                UnityEngine.Profiling.Profiler.BeginSample("Vegetation.Step");
                bool more = job.MoveNext();
                UnityEngine.Profiling.Profiler.EndSample();

                if (!more)
                    job = null;

                continue;
            }

            if (picks <= 0)
                return;

            UnityEngine.Profiling.Profiler.BeginSample("Vegetation.NextJob");
            job = NextJob(pos);
            UnityEngine.Profiling.Profiler.EndSample();

            if (job == null)
                return;

            picks--;
        }
    }

    // Sucht den naechsten Fleck (von nah nach fern), dem noch eine Ebene fehlt, und gibt dessen Aufbau-Arbeit zurueck.
    private IEnumerator NextJob(Vector3 pos)
    {
        for (int i = 0; i < candidates.Count; i++)
        {
            long key = candidates[i];
            int px = (int)(key >> 32);
            int pz = (int)(key & 0xFFFFFFFF);
            Vector3 center = new Vector3((px + 0.5f) * patchSize, 0f, (pz + 0.5f) * patchSize);
            float d = FlatDist(center, pos);

            // Ausserhalb des Sichtfelds nur kleinere Reichweite (ausser ganz nah beim Spieler).
            bool view = !viewPriority || inViewSet.Contains(key);
            float k = view ? 1f : behindRadiusFactor;

            bool wantGrass = grass && d <= Mathf.Max(grassRadius * k, Mathf.Min(grassRadius, alwaysRadius));
            bool wantBush = bushes && d <= Mathf.Max(bushRadius * k, Mathf.Min(bushRadius, alwaysRadius));
            bool wantTree = trees && d <= Mathf.Max(treeRadius * k, Mathf.Min(treeRadius, alwaysRadius));
            bool maybeComplete = grass && patches.ContainsKey(key);
            if (!wantGrass && !wantBush && !wantTree && !maybeComplete) continue;

            Patch p;
            if (!patches.TryGetValue(key, out p))
            {
                p = new Patch { x = px, z = pz, center = center };
                patches[key] = p;
            }

            wantGrass &= !p.grassBuilt;
            wantBush &= !p.bushBuilt;
            wantTree &= !p.treeBuilt;

            // Duenn gebauter Fleck, der inzwischen nah genug ist: Rest nachbauen.
            float lod = grassRadius * grassThinStart;
            bool completeGrass = grass && p.grassBuilt && p.grassSparse &&
                                 d <= Mathf.Max(lod * k, Mathf.Min(lod, alwaysRadius)) * 0.95f;

            if (!wantGrass && !wantBush && !wantTree && !completeGrass) continue;

            // Gelaende dort noch nicht fertig? Nicht jedes Bild neu pruefen.
            if (Time.time < p.retryAt) continue;

            if (!world.IsMeshedAround(center, 1f))
            {
                p.retryAt = Time.time + 0.5f;
                continue;
            }

            jobInView = view;

            // Eine Ebene pro Auftrag; die naechste Ebene desselben Flecks kommt beim naechsten Auftrag dran.
            if (wantGrass || completeGrass) return BuildGrass(p, d);
            if (wantBush) return BuildBushes(p);
            return BuildTrees(p);
        }

        return null;
    }

    // ---------------------------------------------------------------- Platzieren

    // Wie "waldig" ist es an dieser Stelle? 0 = freie Flaeche, 1 = tiefer Wald.
    public float ForestFactor(float x, float z)
    {
        float n = Mathf.PerlinNoise(x / forestScale + forestOffset, z / forestScale + forestOffset * 0.7f);
        float n2 = Mathf.PerlinNoise(x / (forestScale * 0.3f) + 91f, z / (forestScale * 0.3f) + 37f);
        n = n * 0.8f + n2 * 0.2f;
        return Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(forestThreshold - forestEdge, forestThreshold + forestEdge, n));
    }

    // Gelaendepunkt unter (x,z) suchen. Nur echtes Voxel-Gelaende zaehlt, Gebaeude und Objekte werden abgelehnt.
    // precise = false (Fleck ohne fremde Objekte): schnelle Rechnung direkt aus den Voxeldaten, ohne Physik.
    // precise = true: genau per Raycast (Gebaeude, Gleise, Maschinen im Fleck).
    private bool Ground(float x, float z, float minNormalY, bool precise, out Vector3 point)
    {
        point = Vector3.zero;

        if (!precise)
        {
            Vector3 sp;
            float ny;
            if (!world.TrySurface(x, z, out sp, out ny)) return false;
            if (ny < minNormalY) return false;
            if (world.GetMaterialNear(sp - Vector3.up * 0.2f) != BlockType.Grass) return false;
            point = sp;
            return true;
        }

        float top = world.GetSurfaceWorldY(x, z) + 6f;
        RaycastHit hit;
        if (!Physics.Raycast(new Vector3(x, top, z), Vector3.down, out hit, 16f, ~0, QueryTriggerInteraction.Ignore))
            return false;
        if (!world.OwnsCollider(hit.collider)) return false;
        if (hit.normal.y < minNormalY) return false;
        if (world.GetMaterialNear(hit.point - Vector3.up * 0.2f) != BlockType.Grass) return false;
        point = hit.point;
        return true;
    }

    private readonly Collider[] patchBuffer = new Collider[48];

    // Steht im Fleck irgendein fremdes Objekt (Gebaeude, Schiene, Maschine ...)? Eine einzige Pruefung pro Fleck.
    // Baeume, Spieler und das Gelaende selbst zaehlen nicht. Nein = die schnelle Rechnung genuegt.
    private bool PatchHasObjects(Patch p)
    {
        // Nur einmal pro Fleck pruefen (die Abfrage gegen die Gelaende-Collider ist nicht billig).
        if (p.preciseChecked) return p.precise;
        p.precise = PatchHasObjectsUncached(p);
        p.preciseChecked = true;
        return p.precise;
    }

    private bool PatchHasObjectsUncached(Patch p)
    {
        UnityEngine.Profiling.Profiler.BeginSample("Vegetation.ObjectCheck");
        bool r = CheckObjects(p);
        UnityEngine.Profiling.Profiler.EndSample();
        return r;
    }

    private bool CheckObjects(Patch p)
    {
        float y = world.GetSurfaceWorldY(p.center.x, p.center.z);
        Vector3 half = new Vector3(patchSize * 0.5f + 1f, 8f, patchSize * 0.5f + 1f);
        int n = Physics.OverlapBoxNonAlloc(new Vector3(p.center.x, y, p.center.z), half, patchBuffer,
            Quaternion.identity, ~0, QueryTriggerInteraction.Ignore);

        if (n >= patchBuffer.Length) return true;

        for (int i = 0; i < n; i++)
        {
            Collider c = patchBuffer[i];
            if (c == null || world.OwnsCollider(c)) continue;
            if (c is CharacterController) continue;
            if (c.GetComponentInParent<FellableTree>() != null) continue;
            return true;
        }

        return false;
    }

    // Schnelle Vorpruefung pro Fleck: liegt er im Dorf oder nahe an Schienen?
    private bool PatchNearVillage(Patch p, out bool fullyInside)
    {
        fullyInside = false;
        bool near = false;
        float half = patchSize * 0.75f;
        if (VillageSystem.Instance == null) return false;
        IList<VillagePlan> list = VillageSystem.Instance.KnownVillages;
        for (int i = 0; i < list.Count; i++)
        {
            VillagePlan v = list[i];
            float r = v.radius + villageClearance;
            float d = FlatDist(v.center, p.center);
            if (d < r + half) near = true;
            if (d < r - half) { fullyInside = true; return true; }
        }
        return near;
    }

    // Sammelt alle Dorfteile (Strasse, Bahnsteig, Gleisbett, Gebaeude, Minen), deren Grundflaeche nahe am Fleck liegt.
    private void CollectParts(Patch p, List<VillagePart> into)
    {
        into.Clear();
        if (VillageSystem.Instance == null) return;

        IList<VillagePlan> list = VillageSystem.Instance.KnownVillages;
        for (int i = 0; i < list.Count; i++)
        {
            VillagePlan v = list[i];
            if (FlatDist(v.center, p.center) > v.radius + v.extraRadius + patchSize) continue;

            for (int k = 0; k < v.parts.Count; k++)
            {
                VillagePart part = v.parts[k];
                if (part.type == VillageSystem.PartSign || part.type == VillageSystem.PartBoard) continue;

                float reach = part.size.magnitude * 0.5f + patchSize * 0.75f + 3f;
                if (FlatDist(part.pos, p.center) <= reach)
                    into.Add(part);
            }
        }
    }

    // Liegt der Punkt in der (um "margin" vergroesserten) Grundflaeche eines der Teile?
    private static bool InFootprint(Vector3 pt, List<VillagePart> parts, float margin)
    {
        for (int i = 0; i < parts.Count; i++)
        {
            VillagePart part = parts[i];
            Vector3 local = Quaternion.Inverse(Quaternion.Euler(0f, part.yaw, 0f)) * (pt - part.pos);
            if (Mathf.Abs(local.x) <= part.size.x * 0.5f + margin && Mathf.Abs(local.z) <= part.size.y * 0.5f + margin)
                return true;
        }
        return false;
    }

    private bool PatchNearRail(Patch p)
    {
        TrackManager tm = TrackManager.Instance;
        if (tm == null) return false;
        int e; float along, dist;
        Vector3 c = new Vector3(p.center.x, world.GetSurfaceWorldY(p.center.x, p.center.z), p.center.z);
        if (!tm.Network.Project(c, out e, out along, out dist)) return dist < patchSize;
        return dist < patchSize * 0.75f + railClearance;
    }

    private readonly Collider[] overlapBuffer = new Collider[16];

    private bool PointBlocked(Vector3 pt, bool checkVillage, bool checkRail, float radius, float railDist = -1f)
    {
        if (checkVillage && VillageSystem.Instance != null)
        {
            IList<VillagePlan> list = VillageSystem.Instance.KnownVillages;
            for (int i = 0; i < list.Count; i++)
                if (FlatDist(list[i].center, pt) < list[i].radius + villageClearance) return true;
        }
        if (checkRail && TrackManager.Instance != null)
        {
            int e; float along, dist;
            TrackManager.Instance.Network.Project(pt, out e, out along, out dist);
            if (dist < (railDist >= 0f ? railDist : railClearance)) return true;
        }
        if (radius > 0f)
        {
            // andere Objekte (Gebaeude, Maschinen, Kisten ...) in der Naehe?
            int cn = Physics.OverlapSphereNonAlloc(pt + Vector3.up * (radius + 0.3f), radius, overlapBuffer, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < cn; i++)
                if (!world.OwnsCollider(overlapBuffer[i])) return true;
        }
        return false;
    }

    // dist = Abstand des Flecks zum Spieler. Ferne Flecken werden zuerst nur duenn gebaut (grassSparseBuild); kommt der
    // Spieler naeher, setzt ein zweiter Auftrag (Vervollstaendigung) die uebrigen Buschel dazu, ohne etwas neu zu rechnen.
    private IEnumerator BuildGrass(Patch p, float dist)
    {
        List<VillagePart> partBuffer = new List<VillagePart>();
        bool completing = p.grassBuilt && p.grassSparse;
        p.grassBuilt = true;
        // Gras waechst auch im Dorf (sonst hoert die Wiese am Dorfrand abrupt auf). Dort wird nur geprueft, dass
        // es nicht in Gebaeude und Objekte ragt. Haus, Strasse und Gleis sind keine Voxel-Flaechen und fallen
        // schon durch die Bodenpruefung heraus.
        bool inside;
        bool nearV = PatchNearVillage(p, out inside);
        bool nearR = PatchNearRail(p);
        CollectParts(p, partBuffer);
        bool precise = PatchHasObjects(p);
        yield return null;   // Vorbereitung war ein eigener Schritt, der Rest folgt im naechsten
        if (!p.grassBuilt) yield break;

        System.Random rng = new System.Random(Hash(world.seed, vegetationSeed, p.x * 31 + 1, p.z));
        float f00 = ForestFactor(p.x * patchSize, p.z * patchSize);
        float f10 = ForestFactor((p.x + 1) * patchSize, p.z * patchSize);
        float f01 = ForestFactor(p.x * patchSize, (p.z + 1) * patchSize);
        float f11 = ForestFactor((p.x + 1) * patchSize, (p.z + 1) * patchSize);
        int count = Mathf.Min(1000, Mathf.RoundToInt(grassDensity * patchSize * patchSize));
        int startI = 0, targetI = count;
        bool sparse = false;

        if (completing)
        {
            // Der Rest eines duenn gebauten Flecks: dort weitermachen, wo es aufgehoert hat.
            if (p.grassM == null || p.grassM.Length != count) { p.grassBuilt = false; yield break; }
            startI = p.grassDoneI;
        }
        else if (grassSparseBuild && grassFarDensity < 1f && dist > grassRadius * grassThinStart)
        {
            float t = Mathf.InverseLerp(grassThinStart, 1f, dist / Mathf.Max(1f, grassRadius));
            float fac = Mathf.Lerp(1f, grassFarDensity, Mathf.SmoothStep(0f, 1f, t));
            targetI = Mathf.Clamp(Mathf.CeilToInt(count * fac), 1, count);
            sparse = targetI < count;
        }

        // Jeder Versuch zieht genau fuenf Zufallszahlen, deshalb laesst sich der Anfang schnell ueberspringen.
        for (int skip = 0; skip < startI * 5; skip++) rng.NextDouble();

        Matrix4x4[] arr = completing ? p.grassM : new Matrix4x4[count];
        int n = completing ? p.grassN : 0;

        for (int i = startI; i < targetI; i++)
        {
            // Alle paar Pflanzen Pause: der Rest folgt im naechsten Haeppchen. Wurde der Fleck inzwischen
            // entladen oder ungueltig (Flag aus), abbrechen.
            if ((i & 15) == 15)
            {
                yield return null;
                if (!p.grassBuilt) yield break;
            }

            float x = (p.x + (float)rng.NextDouble()) * patchSize;
            float z = (p.z + (float)rng.NextDouble()) * patchSize;
            float yaw = (float)rng.NextDouble() * 360f;
            float s = Mathf.Lerp(grassSize.x, grassSize.y, (float)rng.NextDouble());
            float keep = (float)rng.NextDouble();

            // im Wald waechst weniger Gras (Schatten)
            float tx = x / patchSize - p.x, tz = z / patchSize - p.z;
            float forestLess = 1f - 0.5f * Mathf.Lerp(Mathf.Lerp(f00, f10, tx), Mathf.Lerp(f01, f11, tx), tz);
            if (keep > forestLess) continue;

            Vector3 pt;
            if (!Ground(x, z, grassMinNormalY, precise, out pt)) continue;
            if (partBuffer.Count > 0 && InFootprint(pt, partBuffer, grassFootprintMargin)) continue;
            if (nearV || nearR)
                if (PointBlocked(pt, false, nearR, precise && nearV ? 0.3f : 0f, railClearance * 0.5f)) continue;

            arr[n++] = Matrix4x4.TRS(pt - Vector3.up * 0.03f, Quaternion.Euler(0f, yaw, 0f), new Vector3(s, s * 0.9f, s));
        }
        p.grassM = arr;
        p.grassN = n;
        p.grassDoneI = targetI;
        p.grassSparse = sparse;
    }

    private IEnumerator BuildBushes(Patch p)
    {
        List<VillagePart> partBuffer = new List<VillagePart>();
        p.bushBuilt = true;
        bool inside;
        bool nearV = PatchNearVillage(p, out inside);
        if (inside) { p.bushM = null; p.bushN = 0; yield break; }
        bool nearR = PatchNearRail(p);

        CollectParts(p, partBuffer);
        bool precise = PatchHasObjects(p);
        yield return null;   // Vorbereitung war ein eigener Schritt, der Rest folgt im naechsten
        if (!p.bushBuilt) yield break;
        System.Random rng = new System.Random(Hash(world.seed, vegetationSeed, p.x * 31 + 2, p.z));
        float forest = ForestFactor(p.center.x, p.center.z);
        float expected = Mathf.Lerp(bushDensityMeadow, bushDensityForest, forest) * patchSize * patchSize;
        int count = Mathf.FloorToInt(expected) + (rng.NextDouble() < expected - Mathf.Floor(expected) ? 1 : 0);
        Matrix4x4[] arr = new Matrix4x4[Mathf.Max(1, count)];
        int n = 0;

        for (int i = 0; i < count; i++)
        {
            if ((i & 3) == 3)
            {
                yield return null;
                if (!p.bushBuilt) yield break;
            }

            float x = (p.x + (float)rng.NextDouble()) * patchSize;
            float z = (p.z + (float)rng.NextDouble()) * patchSize;
            float yaw = (float)rng.NextDouble() * 360f;
            float s = Mathf.Lerp(bushSize.x, bushSize.y, (float)rng.NextDouble());
            float sq = 0.8f + (float)rng.NextDouble() * 0.5f;

            Vector3 pt;
            if (!Ground(x, z, 0.8f, precise, out pt)) continue;
            if (partBuffer.Count > 0 && InFootprint(pt, partBuffer, 1.2f)) continue;
            if (PointBlocked(pt, nearV, nearR, precise ? 0.5f : 0f)) continue;

            arr[n++] = Matrix4x4.TRS(pt - Vector3.up * 0.1f, Quaternion.Euler(0f, yaw, 0f), new Vector3(s * sq, s, s / sq));
        }
        p.bushM = arr;
        p.bushN = n;
    }

    private IEnumerator BuildTrees(Patch p)
    {
        List<VillagePart> partBuffer = new List<VillagePart>();
        p.treeBuilt = true;
        bool inside;
        bool nearV = PatchNearVillage(p, out inside);
        if (inside) yield break;
        bool nearR = PatchNearRail(p);

        CollectParts(p, partBuffer);
        bool precise = PatchHasObjects(p);
        yield return null;   // Vorbereitung war ein eigener Schritt, der Rest folgt im naechsten
        if (!p.treeBuilt) yield break;
        System.Random rng = new System.Random(Hash(world.seed, vegetationSeed, p.x * 31 + 3, p.z));
        float forest = ForestFactor(p.center.x, p.center.z);
        float expected = Mathf.Lerp(treeDensityMeadow, treeDensityForest, forest) * patchSize * patchSize;
        int count = Mathf.FloorToInt(expected) + (rng.NextDouble() < expected - Mathf.Floor(expected) ? 1 : 0);

        List<Vector3> placed = new List<Vector3>();

        for (int i = 0; i < count; i++)
        {
            if ((i & 1) == 1)
            {
                yield return null;
                if (!p.treeBuilt) yield break;
            }

            // Zufallszahlen immer in gleicher Reihenfolge ziehen -> ID und Form bleiben stabil
            float x = (p.x + (float)rng.NextDouble()) * patchSize;
            float z = (p.z + (float)rng.NextDouble()) * patchSize;
            float yaw = (float)rng.NextDouble() * 360f;
            float s = Mathf.Lerp(treeSize.x, treeSize.y, (float)rng.NextDouble());
            int variant = rng.Next(0, treeMeshes.Length);
            int id = Hash(world.seed, vegetationSeed, p.x * 7919 + p.z, i + 1000);


            // wie gross darf es sein: im Wald nur Raum fuer die Baeume, daher Mindestabstand pruefen
            Vector3 flat = new Vector3(x, 0f, z);
            bool tooClose = false;
            for (int k = 0; k < placed.Count; k++)
                if (FlatDist(placed[k], flat) < treeMinSpacing) { tooClose = true; break; }
            if (tooClose) continue;

            Vector3 pt;
            if (!Ground(x, z, treeMinNormalY, precise, out pt)) continue;
            if (partBuffer.Count > 0 && InFootprint(pt, partBuffer, 2f)) continue;
            if (PointBlocked(pt, nearV, nearR, precise ? 0.6f : 0f)) continue;

            placed.Add(flat);

            // gefaellter Baum: nur der Stumpf steht noch (bleibt auch nach Speichern/Laden)
            if (felled.Contains(id))
            {
                CreateStump(pt - Vector3.up * 0.15f, yaw, s);
                continue;
            }

            SpawnTree(p, id, variant, pt, yaw, s);
        }
    }

    // Merkt sich den Baum nur zum Zeichnen. Das echte Objekt (Kollision, Faellen) entsteht erst in der Naehe.
    private void SpawnTree(Patch p, int id, int variant, Vector3 pt, float yaw, float s)
    {
        TreeInst ti = new TreeInst();
        ti.id = id;
        ti.variant = variant;
        ti.pos = pt - Vector3.up * 0.15f;
        ti.yaw = yaw;
        ti.scale = s;
        ti.m = Matrix4x4.TRS(ti.pos, Quaternion.Euler(0f, yaw, 0f), Vector3.one * s);
        p.treeInst.Add(ti);
    }

    // Baut das Objekt mit Kollision und FellableTree fuer einen nahen Baum.
    private void RealizeTree(Patch p, TreeInst ti)
    {
        GameObject go = new GameObject("Tree");
        go.transform.SetParent(container, false);
        go.transform.position = ti.pos;
        go.transform.rotation = Quaternion.Euler(0f, ti.yaw, 0f);
        go.transform.localScale = Vector3.one * ti.scale;

        // Gezeichnet wird der Baum gesammelt per Instancing (siehe Draw), das Objekt hat nur Kollision.
        float trunkH = treeMeshes[ti.variant].bounds.size.y * 0.55f;
        CapsuleCollider cc = go.AddComponent<CapsuleCollider>();
        cc.radius = 0.25f;
        cc.height = trunkH;
        cc.center = new Vector3(0f, trunkH * 0.5f, 0f);

        FellableTree ft = go.AddComponent<FellableTree>();
        ft.treeId = ti.id;
        ft.trunkHeight = trunkH * ti.scale;
        ft.owner = this;
        ft.woodYield = Mathf.Max(1, Mathf.RoundToInt(ti.scale * 4f));
        ft.variant = ti.variant;

        p.treeObjects.Add(go);
        ti.go = go;
    }

    // Nahe Baeume bekommen ihr Objekt, ferne geben es wieder ab (spart Speicher und Aufbauzeit).
    private void UpdateTreeObjects(Patch p, Vector3 pos, ref int realizeBudget)
    {
        float near = treeColliderRadius;
        float far = treeColliderRadius * 1.3f;

        if (FlatDist(p.center, pos) > far + patchSize && !p.hasRealTrees)
            return;

        bool any = false;

        for (int i = 0; i < p.treeInst.Count; i++)
        {
            TreeInst t = p.treeInst[i];
            float d = FlatDist(t.pos, pos);

            if (t.go == null)
            {
                if (d < near && realizeBudget > 0)
                {
                    RealizeTree(p, t);
                    realizeBudget--;
                    any = true;
                }
            }
            else if (d > far)
            {
                p.treeObjects.Remove(t.go);
                Destroy(t.go);
                t.go = null;
            }
            else
            {
                any = true;
            }
        }

        p.hasRealTrees = any;
    }

    private void ClearTrees(Patch p)
    {
        for (int i = 0; i < p.treeObjects.Count; i++)
            if (p.treeObjects[i] != null) Destroy(p.treeObjects[i]);
        p.treeObjects.Clear();
        p.treeInst.Clear();
    }

    // ---------------------------------------------------------------- Zeichnen (Gras und Buesche, instanziert)

    private void Draw()
    {
        Camera cam = Camera.main;
        if (cam == null) return;

        if (treeSets == null || treeSets.Length != treeMeshes.Length)
        {
            treeSets = new BatchSet[treeMeshes.Length];
            treeSetsFar = new BatchSet[treeMeshes.Length];
            for (int i = 0; i < treeSets.Length; i++) { treeSets[i] = new BatchSet(); treeSetsFar[i] = new BatchSet(); }
        }

        GeometryUtility.CalculateFrustumPlanes(cam, frustum);
        grassSet.Reset();
        grassFarSet.Reset();
        bushSet.Reset();
        for (int i = 0; i < treeSets.Length; i++) { treeSets[i].Reset(); treeSetsFar[i].Reset(); }

        float camY = cam.transform.position.y;
        Vector3 camPos = cam.transform.position;
        Vector3 size = new Vector3(patchSize + cullMargin * 2f, 600f, patchSize + cullMargin * 2f);

        // Nur Flecken im Sichtfeld sammeln (plus Rand fuer Schatten): Instancing prueft nicht pro Pflanze.
        foreach (Patch p in patches.Values)
        {
            if (p.grassN == 0 && p.bushN == 0 && p.treeInst.Count == 0) continue;

            Bounds b = new Bounds(new Vector3(p.center.x, camY, p.center.z), size);
            if (!GeometryUtility.TestPlanesAABB(frustum, b)) continue;

            // Gras in der Ferne ausduennen (die Buschel sind zufaellig sortiert, ein Anfangsstueck ist also gleichmaessig verteilt).
            int gn = p.grassN;
            if (gn > 0 && grassFarDensity < 1f && !p.grassSparse)
            {
                float t = Mathf.InverseLerp(grassThinStart, 1f, FlatDist(p.center, camPos) / Mathf.Max(1f, grassRadius));
                gn = Mathf.CeilToInt(gn * Mathf.Lerp(1f, grassFarDensity, Mathf.SmoothStep(0f, 1f, t)));
            }

            // Ebenen, die ueber ihre Reichweite hinausragen (Fleck wird erst bei 1,25-facher Reichweite entladen), nicht zeichnen.
            float pd = FlatDist(p.center, camPos);
            float edge = patchSize * 0.75f;

            if (pd <= grassRadius + edge)
            {
                // Ferne Flecken mit dem einfachen Modell (weniger Dreiecke).
                BatchSet gs = (grassFarLod && grassMeshFar != null && pd > grassRadius * grassThinStart) ? grassFarSet : grassSet;
                for (int i = 0; i < gn; i++) gs.Add(p.grassM[i]);

                // Nahe beim Spieler zusaetzliche Buschel (dichtere Wiese direkt um einen herum).
                if (grassNearBoost > 0.01f && !p.grassSparse && p.grassN > 0 && pd < grassNearRadius)
                {
                    float fall = 1f - Mathf.SmoothStep(0f, 1f, pd / Mathf.Max(1f, grassNearRadius));
                    int want = Mathf.RoundToInt(p.grassN * grassNearBoost * fall);

                    if (want > 0)
                    {
                        if (p.grassExtra == null || p.grassExtraFor != p.grassN)
                            BuildGrassExtra(p);

                        want = Mathf.Min(want, p.grassExtraN);
                        for (int i = 0; i < want; i++) gs.Add(p.grassExtra[i]);
                    }
                }
            }

            if (pd <= bushRadius + edge)
                for (int i = 0; i < p.bushN; i++) bushSet.Add(p.bushM[i]);

            if (pd <= treeRadius + edge)
            {
                // Schatten nur nah: ganzer Fleck nah / fern, nur am Grenzbereich pro Baum entscheiden.
                float sd = treeShadowDistance;
                bool noLimit = !treeShadows || sd <= 0f;
                int mode = noLimit ? (treeShadows ? 0 : 1) : (pd < sd - edge ? 0 : (pd > sd + edge ? 1 : 2));

                for (int i = 0; i < p.treeInst.Count; i++)
                {
                    TreeInst t = p.treeInst[i];
                    if (t.variant >= treeSets.Length) continue;

                    bool near = mode == 0 || (mode == 2 && FlatDist(t.pos, camPos) < sd);
                    (near ? treeSets : treeSetsFar)[t.variant].Add(t.m);
                }
            }
        }

        var off = UnityEngine.Rendering.ShadowCastingMode.Off;
        var on = UnityEngine.Rendering.ShadowCastingMode.On;

        if (grassMat != null)
            for (int i = 0; i < grassSet.used; i++)
                Graphics.DrawMeshInstanced(grassMesh, 0, grassMat, grassSet.arr[i], grassSet.cnt[i], null, off, true);

        if (grassMat != null && grassMeshFar != null)
            for (int i = 0; i < grassFarSet.used; i++)
                Graphics.DrawMeshInstanced(grassMeshFar, 0, grassMat, grassFarSet.arr[i], grassFarSet.cnt[i], null, off, true);

        if (bushMat != null)
            for (int i = 0; i < bushSet.used; i++)
                Graphics.DrawMeshInstanced(bushMesh, 0, bushMat, bushSet.arr[i], bushSet.cnt[i], null, bushShadows ? on : off, true);

        for (int v = 0; v < treeSets.Length; v++)
        {
            DrawTreeSet(treeSets[v], v, treeShadows ? on : off);
            DrawTreeSet(treeSetsFar[v], v, off);
        }
    }

    private void DrawTreeSet(BatchSet s, int variant, UnityEngine.Rendering.ShadowCastingMode mode)
    {
        for (int i = 0; i < s.used; i++)
        {
            Graphics.DrawMeshInstanced(treeMeshes[variant], 0, barkMat, s.arr[i], s.cnt[i], null, mode, true);
            Graphics.DrawMeshInstanced(treeMeshes[variant], 1, leafMat, s.arr[i], s.cnt[i], null, mode, true);
        }
    }

    // ---------------------------------------------------------------- Texturen

    private static float Mirror(int v, int size) { return Mathf.Min(v, size - 1 - v); }

    private void BuildTextures()
    {
        // Rinde: senkrechte Streifen und Risse, an den Kanten gespiegelt (damit keine harte Naht entsteht)
        int bw = 64, bh = 128;
        barkTex = new Texture2D(bw, bh, TextureFormat.RGBA32, true);
        Color dark = new Color(0.14f, 0.10f, 0.07f), light = new Color(0.45f, 0.36f, 0.26f);
        for (int y = 0; y < bh; y++)
            for (int x = 0; x < bw; x++)
            {
                float mx = Mirror(x, bw);
                float n = Mathf.PerlinNoise(mx * 0.45f, y * 0.035f) * 0.55f + Mathf.PerlinNoise(mx * 1.3f + 20f, y * 0.12f) * 0.45f;
                float crack = Mathf.PerlinNoise(mx * 0.7f + 50f, y * 0.06f);
                Color c = Color.Lerp(dark, light, n);
                if (crack < 0.3f) c *= 0.55f;
                c.a = 1f;
                barkTex.SetPixel(x, y, c);
            }
        barkTex.wrapMode = TextureWrapMode.Repeat;
        barkTex.Apply();

        // Laub: gruene Flecken mit hellen und dunklen Punkten
        int lw = 64;
        leafTex = new Texture2D(lw, lw, TextureFormat.RGBA32, true);
        Color g1 = new Color(0.10f, 0.25f, 0.08f), g2 = new Color(0.30f, 0.50f, 0.15f);
        System.Random r = new System.Random(5);
        for (int y = 0; y < lw; y++)
            for (int x = 0; x < lw; x++)
            {
                float n = Mathf.PerlinNoise(Mirror(x, lw) * 0.25f, Mirror(y, lw) * 0.25f) * 0.6f
                        + Mathf.PerlinNoise(Mirror(x, lw) * 0.9f + 10f, Mirror(y, lw) * 0.9f) * 0.4f;
                Color c = Color.Lerp(g1, g2, n);
                double q = r.NextDouble();
                if (q < 0.06) c *= 0.6f;
                else if (q > 0.95) c = Color.Lerp(c, new Color(0.55f, 0.65f, 0.2f), 0.6f);
                c.a = 1f;
                leafTex.SetPixel(x, y, c);
            }
        leafTex.wrapMode = TextureWrapMode.Repeat;
        leafTex.Apply();

        // Gras: mehrere Halme mit durchsichtigem Hintergrund (Alpha-Cutout)
        int gw = 64;
        grassTex = new Texture2D(gw, gw, TextureFormat.RGBA32, true);
        int blades = 11;
        float[] bx = new float[blades], bh2 = new float[blades], lean = new float[blades], wd = new float[blades];
        System.Random gr = new System.Random(11);
        for (int i = 0; i < blades; i++)
        {
            bx[i] = 0.08f + (float)gr.NextDouble() * 0.84f;
            bh2[i] = 0.55f + (float)gr.NextDouble() * 0.45f;
            lean[i] = ((float)gr.NextDouble() - 0.5f) * 0.3f;
            wd[i] = 0.025f + (float)gr.NextDouble() * 0.02f;
        }
        Color gBase = new Color(0.12f, 0.28f, 0.07f), gTip = new Color(0.45f, 0.62f, 0.2f);
        for (int y = 0; y < gw; y++)
            for (int x = 0; x < gw; x++)
            {
                float u = (x + 0.5f) / gw, v = (y + 0.5f) / gw;
                Color c = new Color(0f, 0f, 0f, 0f);
                for (int i = 0; i < blades; i++)
                {
                    if (v > bh2[i]) continue;
                    float t = v / bh2[i];
                    float cx = bx[i] + lean[i] * t * t;
                    float half = wd[i] * (1f - t * t * 0.95f);
                    if (Mathf.Abs(u - cx) < half)
                    {
                        Color col = Color.Lerp(gBase, gTip, t);
                        col *= 0.85f + 0.15f * ((i * 37) % 5) / 4f;
                        c = new Color(col.r, col.g, col.b, 1f);
                    }
                }
                grassTex.SetPixel(x, y, c);
            }
        grassTex.wrapMode = TextureWrapMode.Clamp;
        grassTex.Apply();
    }

    private Material MakeMat(Texture2D tex, Color tint, bool cutout, float windAmount, float heightScale, bool doubleSided)
    {
        // Bevorzugt: eigener Wind-Shader.
        Shader ws = null;
        if (wind)
        {
            ws = windShader != null ? windShader : Resources.Load<Shader>("VegetationWind");
            if (ws == null) ws = Shader.Find("Factocreative/VegetationWind");
        }

        if (ws != null && ws.isSupported)
        {
            Material w = new Material(ws);
            w.mainTexture = tex;
            w.color = tint;
            w.SetFloat("_Cutoff", cutout ? 0.5f : 0.01f);
            w.SetFloat("_WindStrength", windAmount);
            w.SetFloat("_WindSpeed", windSpeed);
            w.SetFloat("_HeightScale", heightScale);
            w.SetFloat("_Cull", doubleSided ? 0f : 2f);
            w.enableInstancing = true;
            return w;
        }

        // Ersatz ohne Wind: Standard-Shader.
        Shader sh = Shader.Find("Standard");
        if (sh == null) sh = Shader.Find("Diffuse");
        Material m = new Material(sh);
        m.mainTexture = tex;
        m.color = tint;
        if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", 0f);
        if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0f);
        if (cutout && m.HasProperty("_Mode"))
        {
            m.SetFloat("_Mode", 1f);
            m.SetOverrideTag("RenderType", "TransparentCutout");
            m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.One);
            m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.Zero);
            m.SetInt("_ZWrite", 1);
            m.SetFloat("_Cutoff", 0.5f);
            m.EnableKeyword("_ALPHATEST_ON");
            m.renderQueue = 2450;
        }
        m.enableInstancing = true;
        return m;
    }

    private void BuildMaterials()
    {
        // Hoehenskala: Grasmesh ist 0,6 m hoch, Busch ca. 0,9 m, Baumkronen bis ca. 8 m.
        if (grassBlades)
        {
            // Farbverlauf fuer die Halme (unten dunkel, oben hell), voll deckend: kein Alpha-Test noetig.
            grassBladeTex = new Texture2D(2, 16, TextureFormat.RGBA32, false);
            Color gBase = new Color(0.12f, 0.28f, 0.07f), gTip = new Color(0.50f, 0.68f, 0.22f);
            for (int y = 0; y < 16; y++)
                for (int x = 0; x < 2; x++)
                    grassBladeTex.SetPixel(x, y, Color.Lerp(gBase, gTip, y / 15f));
            grassBladeTex.wrapMode = TextureWrapMode.Clamp;
            grassBladeTex.Apply();
            grassMat = MakeMat(grassBladeTex, grassTint, false, grassWind, 1f / 0.6f, true);
        }
        else
        {
            grassMat = MakeMat(grassTex, grassTint, true, grassWind, 1f / 0.6f, true);
        }

        // Aus der Tiefen-Textur heraushalten: Die wird nur fuer Objekte bis Warteschlange 2500 gezeichnet.
        if (grassMat != null && !grassInDepthPass)
            grassMat.renderQueue = 2501;
        bushMat = MakeMat(leafTex, bushTint, false, bushWind, 1f / 0.9f, false);
        barkMat = MakeMat(barkTex, Color.white, false, 0f, 0f, false);
        leafMat = MakeMat(leafTex, leafTint, false, treeWind, 0.12f, false);

        SetVariation(grassMat, colorVariation, dryPatches);
        SetVariation(bushMat, colorVariation, dryPatches * 0.5f);
        SetVariation(leafMat, colorVariation * 0.8f, dryPatches * 0.4f);
        SetVariation(barkMat, colorVariation * 0.5f, 0f);
    }

    private static void SetVariation(Material m, float variation, float dry)
    {
        if (m == null) return;
        if (m.HasProperty("_Variation")) m.SetFloat("_Variation", variation);
        if (m.HasProperty("_Dry")) m.SetFloat("_Dry", dry);
    }

    // ---------------------------------------------------------------- Meshes

    private class MB
    {
        public List<Vector3> v = new List<Vector3>();
        public List<Vector2> uv = new List<Vector2>();
        public List<int> t0 = new List<int>();
        public List<int> t1 = new List<int>();
    }

    // Unregelmaessiger Laubklumpen (Kugel mit Beulen)
    private static void Blob(MB mb, List<int> tris, Vector3 c, Vector3 r, float bump, System.Random rng, int su, int sv, float uvScale)
    {
        int start = mb.v.Count;
        float off = (float)rng.NextDouble() * 50f;
        for (int i = 0; i <= sv; i++)
        {
            float th = Mathf.PI * i / sv;
            for (int j = 0; j <= su; j++)
            {
                float ph = 2f * Mathf.PI * j / su;
                Vector3 d = new Vector3(Mathf.Sin(th) * Mathf.Cos(ph), Mathf.Cos(th), Mathf.Sin(th) * Mathf.Sin(ph));
                float jj = j == su ? 0 : j;
                Vector3 dn = new Vector3(Mathf.Sin(th) * Mathf.Cos(2f * Mathf.PI * jj / su), Mathf.Cos(th), Mathf.Sin(th) * Mathf.Sin(2f * Mathf.PI * jj / su));
                float k = 1f + (Mathf.PerlinNoise(dn.x * 2f + off, dn.y * 2f + dn.z * 2f + off) - 0.5f) * bump;
                mb.v.Add(c + Vector3.Scale(d, r) * k);
                mb.uv.Add(new Vector2((float)j / su * uvScale, (float)i / sv * uvScale));
            }
        }
        for (int i = 0; i < sv; i++)
            for (int j = 0; j < su; j++)
            {
                int a = start + i * (su + 1) + j, b = a + 1, cc = a + su + 1, dd = cc + 1;
                tris.Add(a); tris.Add(b); tris.Add(cc);
                tris.Add(b); tris.Add(dd); tris.Add(cc);
            }
    }

    private void BuildMeshes()
    {
        // ---- Grasbuschel aus echten Halmen (Dreiecke, kein Alpha-Test)
        if (grassBlades)
        {
            List<Vector3> v = new List<Vector3>();
            List<Vector2> uv = new List<Vector2>();
            List<Vector3> nrm = new List<Vector3>();
            List<int> t = new List<int>();
            System.Random br = new System.Random(33);

            for (int b = 0; b < bladesPerTuft; b++)
            {
                // Fuss zufaellig im Kreis, Richtung und Neigung zufaellig
                float ang = (float)br.NextDouble() * Mathf.PI * 2f;
                float rad = Mathf.Sqrt((float)br.NextDouble()) * 0.28f;
                Vector3 foot = new Vector3(Mathf.Cos(ang) * rad, 0f, Mathf.Sin(ang) * rad);
                float yaw = (float)br.NextDouble() * Mathf.PI;
                Vector3 side = new Vector3(Mathf.Cos(yaw), 0f, Mathf.Sin(yaw));
                float lean = ((float)br.NextDouble() * 0.5f + 0.15f);
                float leanDir = (float)br.NextDouble() * Mathf.PI * 2f;
                Vector3 leanV = new Vector3(Mathf.Cos(leanDir), 0f, Mathf.Sin(leanDir)) * lean;
                float h = 0.35f + (float)br.NextDouble() * 0.25f;
                float w = 0.035f + (float)br.NextDouble() * 0.03f;

                int s0 = v.Count;
                v.Add(foot - side * w);                                    uv.Add(new Vector2(0.5f, 0f));
                v.Add(foot + side * w);                                    uv.Add(new Vector2(0.5f, 0f));
                v.Add(foot + leanV * 0.2f + Vector3.up * (h * 0.5f) - side * w * 0.7f); uv.Add(new Vector2(0.5f, 0.5f));
                v.Add(foot + leanV * 0.2f + Vector3.up * (h * 0.5f) + side * w * 0.7f); uv.Add(new Vector2(0.5f, 0.5f));
                v.Add(foot + leanV + Vector3.up * h);                      uv.Add(new Vector2(0.5f, 1f));
                for (int k = 0; k < 5; k++) nrm.Add(Vector3.up);
                t.AddRange(new int[] { s0, s0 + 2, s0 + 1, s0 + 1, s0 + 2, s0 + 3, s0 + 2, s0 + 4, s0 + 3 });
            }

            grassMesh = new Mesh();
            grassMesh.name = "VegGrassBlades";
            grassMesh.SetVertices(v); grassMesh.SetUVs(0, uv); grassMesh.SetNormals(nrm); grassMesh.SetTriangles(t, 0);
            grassMesh.RecalculateBounds();

            // Einfaches Fern-Modell: weniger Halme, jeder nur ein breites Dreieck (ca. 1/7 der Dreiecke).
            {
                List<Vector3> fv = new List<Vector3>();
                List<Vector2> fuv = new List<Vector2>();
                List<Vector3> fn = new List<Vector3>();
                List<int> ft = new List<int>();
                System.Random fr = new System.Random(34);

                for (int b = 0; b < Mathf.Max(2, farBladesPerTuft); b++)
                {
                    float ang = (float)fr.NextDouble() * Mathf.PI * 2f;
                    float rad = Mathf.Sqrt((float)fr.NextDouble()) * 0.28f;
                    Vector3 foot = new Vector3(Mathf.Cos(ang) * rad, 0f, Mathf.Sin(ang) * rad);
                    float yaw = (float)fr.NextDouble() * Mathf.PI;
                    Vector3 side = new Vector3(Mathf.Cos(yaw), 0f, Mathf.Sin(yaw));
                    Vector3 lean = new Vector3(Mathf.Cos(ang + 1.3f), 0f, Mathf.Sin(ang + 1.3f)) * (0.1f + (float)fr.NextDouble() * 0.15f);
                    float h = 0.35f + (float)fr.NextDouble() * 0.25f;
                    float w = (0.035f + (float)fr.NextDouble() * 0.03f) * Mathf.Max(1f, farBladeWidth);

                    int s0 = fv.Count;
                    fv.Add(foot - side * w); fuv.Add(new Vector2(0.5f, 0f));
                    fv.Add(foot + side * w); fuv.Add(new Vector2(0.5f, 0f));
                    fv.Add(foot + lean + Vector3.up * h); fuv.Add(new Vector2(0.5f, 1f));
                    for (int k = 0; k < 3; k++) fn.Add(Vector3.up);
                    ft.AddRange(new int[] { s0, s0 + 2, s0 + 1 });
                }

                grassMeshFar = new Mesh();
                grassMeshFar.name = "VegGrassBladesFar";
                grassMeshFar.SetVertices(fv); grassMeshFar.SetUVs(0, fuv); grassMeshFar.SetNormals(fn); grassMeshFar.SetTriangles(ft, 0);
                grassMeshFar.RecalculateBounds();
            }
        }
        else
        {
            List<Vector3> v = new List<Vector3>();
            List<Vector2> uv = new List<Vector2>();
            List<Vector3> nrm = new List<Vector3>();
            List<int> t = new List<int>();
            float w = 0.45f, h = 0.6f;
            for (int q = 0; q < 3; q++)
            {
                float a = q * 60f * Mathf.Deg2Rad;
                Vector3 dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * w;
                int s = v.Count;
                v.Add(-dir); uv.Add(new Vector2(0, 0));
                v.Add(dir); uv.Add(new Vector2(1, 0));
                v.Add(-dir + Vector3.up * h); uv.Add(new Vector2(0, 1));
                v.Add(dir + Vector3.up * h); uv.Add(new Vector2(1, 1));
                for (int k = 0; k < 4; k++) nrm.Add(Vector3.up);
                t.AddRange(new int[] { s, s + 2, s + 1, s + 1, s + 2, s + 3 });   // Vorderseite
                t.AddRange(new int[] { s, s + 1, s + 2, s + 1, s + 3, s + 2 });   // Rueckseite
            }
            grassMesh = new Mesh();
            grassMesh.name = "VegGrass";
            grassMesh.SetVertices(v); grassMesh.SetUVs(0, uv); grassMesh.SetNormals(nrm); grassMesh.SetTriangles(t, 0);
            grassMesh.RecalculateBounds();
        }

        // ---- Busch: ein paar ineinanderliegende Laubklumpen
        {
            MB mb = new MB();
            System.Random rng = new System.Random(21);
            Blob(mb, mb.t0, new Vector3(0f, 0.45f, 0f), new Vector3(0.55f, 0.45f, 0.55f), 0.5f, rng, 10, 7, 2f);
            Blob(mb, mb.t0, new Vector3(0.3f, 0.35f, 0.15f), new Vector3(0.35f, 0.3f, 0.35f), 0.5f, rng, 8, 6, 2f);
            Blob(mb, mb.t0, new Vector3(-0.28f, 0.33f, -0.2f), new Vector3(0.34f, 0.3f, 0.34f), 0.5f, rng, 8, 6, 2f);
            bushMesh = Finish(mb, "VegBush");
        }

        // ---- Baeume: mehrere Formen (Laub- und etwas schmalere Formen), Stamm + Krone
        int n = Mathf.Max(1, treeVariants);
        treeMeshes = new Mesh[n];
        for (int i = 0; i < n; i++)
            treeMeshes[i] = BuildTree(i);
    }

    private Mesh Finish(MB mb, string name)
    {
        Mesh m = new Mesh();
        m.name = name;
        m.SetVertices(mb.v);
        m.SetUVs(0, mb.uv);
        m.subMeshCount = mb.t1.Count > 0 ? 2 : 1;
        m.SetTriangles(mb.t0, 0);
        if (mb.t1.Count > 0) m.SetTriangles(mb.t1, 1);
        m.RecalculateNormals();
        m.RecalculateBounds();
        return m;
    }

    private Mesh BuildTree(int index)
    {
        System.Random rng = new System.Random(1000 + index * 77);
        MB mb = new MB();

        float trunkH = 3.5f + (float)rng.NextDouble() * 2.5f;
        float r0 = 0.24f + (float)rng.NextDouble() * 0.08f;
        float r1 = 0.10f;
        int sides = 8, rings = 4;
        float leanX = ((float)rng.NextDouble() - 0.5f) * 0.5f, leanZ = ((float)rng.NextDouble() - 0.5f) * 0.5f;

        // Stamm (Submesh 0 = Rinde), unten leicht verbreitert
        int start = mb.v.Count;
        for (int r = 0; r <= rings; r++)
        {
            float t = (float)r / rings;
            float y = t * trunkH;
            float rad = Mathf.Lerp(r0, r1, t) * (r == 0 ? 1.25f : 1f);
            Vector3 cen = new Vector3(leanX * t * t, y, leanZ * t * t);
            for (int s = 0; s <= sides; s++)
            {
                float a = 2f * Mathf.PI * s / sides;
                mb.v.Add(cen + new Vector3(Mathf.Cos(a) * rad, 0f, Mathf.Sin(a) * rad));
                mb.uv.Add(new Vector2((float)s / sides, y * 0.5f));
            }
        }
        for (int r = 0; r < rings; r++)
            for (int s = 0; s < sides; s++)
            {
                int a = start + r * (sides + 1) + s, b = a + 1, c = a + sides + 1, d = c + 1;
                mb.t0.Add(a); mb.t0.Add(c); mb.t0.Add(b);
                mb.t0.Add(b); mb.t0.Add(c); mb.t0.Add(d);
            }

        // Krone (Submesh 1 = Laub): 3-4 Klumpen uebereinander, nach oben schmaler
        int blobs = 3 + rng.Next(0, 2);
        float baseR = 1.3f + (float)rng.NextDouble() * 0.7f;
        float crownStart = trunkH * 0.55f;
        for (int i = 0; i < blobs; i++)
        {
            float t = (float)i / blobs;
            float y = Mathf.Lerp(crownStart, trunkH + 1.2f, t) + (float)rng.NextDouble() * 0.4f;
            float rad = baseR * (1f - t * 0.55f);
            Vector3 c = new Vector3((float)(rng.NextDouble() - 0.5) * 0.7f + leanX * 0.8f, y, (float)(rng.NextDouble() - 0.5) * 0.7f + leanZ * 0.8f);
            Blob(mb, mb.t1, c, new Vector3(rad, rad * (0.75f + (float)rng.NextDouble() * 0.3f), rad), 0.45f, rng, 10, 7, 3f);
        }
        return Finish(mb, "VegTree" + index);
    }
}