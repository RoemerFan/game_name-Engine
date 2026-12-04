using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// Fernsicht-Gelaende: Hinter den echten, geladenen Chunks wird das Gelaende als grobes, guenstiges Netz bis weit
// zum Horizont gezeichnet. Die Hoehen kommen direkt aus der Gelaendeformel (VoxelWorld.GetNaturalHeight), es muessen
// also keine Chunks geladen werden. So sieht man auch kilometerweit entfernte Huegel und Taeler, ohne dass die
// Sichtweite der echten Chunks riesig sein muss.
//
// Aufbau: Drei Ringe mit nach aussen groeberen Zellen (nah fein, fern grob). Die Farbe wird aus der echten
// Gras-/Stein-Textur des Gelaendes gemittelt, damit der Uebergang nicht auffaellt; Waldgebiete werden dunkler gefaerbt.
//
// Grenzen: Keine Kollision, keine Schatten. Es zeigt das UNVERAENDERTE Gelaende (abgebaute Stellen, Dorf-Einebnungen
// und einzelne Pflanzen sieht man nur in den echten Chunks).
//
// Das Skript baut sich beim Start selbst auf (muss nirgends in der Szene haengen). An/Aus und Entfernung stehen
// im Reiter "Grafik" des Einstellungsmenues.
public class FarTerrain : MonoBehaviour
{
    [Tooltip("Aus = kein Fernsicht-Gelaende. Das Menue (Grafik) ueberschreibt diesen Wert beim Start.")]
    public bool farEnabled = true;
    [Tooltip("Wie weit (Meter) das Fernsicht-Gelaende reicht. Das Menue (Grafik) ueberschreibt den Wert beim Start.")]
    public float farDistance = 4000f;

    [Header("Feinheit der drei Ringe (Zellgroesse in Metern)")]
    [Tooltip("Innerer Ring direkt hinter den echten Chunks. Kleiner = feiner.")]
    public float nearCell = 12f;
    [Tooltip("Mittlerer Ring.")]
    public float midCell = 32f;
    [Tooltip("Aeusserer Ring (wird bei sehr grosser Reichweite automatisch groeber, damit er nicht zu viele Zellen hat).")]
    public float farCell = 96f;

    [Header("Leistung")]
    [Tooltip("Aus (empfohlen): Das Fernsicht-Gelaende wird NICHT in die Kamera-Tiefentextur gezeichnet. Diese Tiefenstufe (im Profiler " +
             "'UpdateDepthTexture') wird fuer Echtzeit-Schatten gebraucht und kostet viel; das ferne Gelaende braucht sie nicht " +
             "(es wirft und empfaengt keine Schatten). An = wie jedes normale Objekt, falls ein Nachbearbeitungs-Effekt Tiefe von dort braucht.")]
    public bool inDepthTexture = false;

    [Header("Uebergang")]
    [Tooltip("So viele Meter liegt der innere Ring am Rand der echten Chunks unter dem Gelaende (verdeckt kleine Risse). Zum Rand hin laeuft es auf 0 aus. Klein halten, sonst sieht der Uebergang komisch aus.")]
    public float sinkMeters = 0.4f;
    [Tooltip("Absenkung der groeberen Ringe dort, wo sie unter dem feineren Ring liegen (Meter). Wird vom feineren Ring verdeckt.")]
    public float ringSink = 2.5f;
    [Tooltip("Wie oft (Sekunden) der innere Ring neu 'ausgestanzt' wird, damit er unter geladenen Chunks verschwindet.")]
    public float maskInterval = 0.5f;
    [Tooltip("Das Netz wird neu aufgebaut, wenn der Spieler sich so weit (Meter) bewegt hat.")]
    public float rebuildDistance = 100f;
    [Tooltip("An: Setzt die 'Far Clipping Plane' der Hauptkamera bei Bedarf hoch, damit das Gelaende nicht abgeschnitten wird.")]
    public bool raiseCameraFarClip = true;

    [Header("Farben")]
    [Tooltip("An: Gras- und Felsfarbe werden aus den echten Gelaende-Texturen gemittelt (passt zum nahen Gelaende).")]
    public bool useTerrainTextureColors = true;
    public Color grassColor = new Color(0.30f, 0.52f, 0.18f);
    public Color rockColor = new Color(0.46f, 0.43f, 0.38f);
    [Tooltip("Wird mit der aus der Textur gemittelten Gras-/Felsfarbe multipliziert (Weiss = unveraendert). Zum Feinabstimmen gegenueber dem nahen Gelaende.")]
    public Color grassTint = Color.white;
    public Color rockTint = Color.white;
    [Tooltip("An: Schreibt beim Start in die Console, ob die Texturfarben benutzt werden oder die Ersatzfarben.")]
    public bool logColors = true;
    [Header("Textur-Detail in der Naehe")]
    [Tooltip("An: In der Naehe wird die Textur des echten Gelaendes als Detail daruebergelegt (weicherer Uebergang).")]
    public bool nearDetail = true;
    [Tooltip("Bis zu dieser Entfernung (Meter) ist das Textur-Detail voll sichtbar.")]
    public float detailNear = 60f;
    [Tooltip("Ab dieser Entfernung (Meter) ist es ganz ausgeblendet.")]
    public float detailFar = 400f;
    [Range(0f, 1f)] public float detailStrength = 1f;

    [Header("Helligkeit")]
    [Tooltip("Allgemeine Helligkeit (1 = wie die Textur). Nahe und ferne Flaeche aneinander angleichen.")]
    [Range(0f, 2f)] public float brightness = 1f;
    [Tooltip("Helligkeit direkt am Uebergang zum echten Gelaende (Textur-Detail-Bereich). Blendet mit der Entfernung weich zu 'Brightness' ueber. Etwas unter 1 macht den Uebergang unauffaelliger.")]
    [Range(0f, 2f)] public float edgeBrightness = 1f;
    [Tooltip("Ab dieser Steilheit (Normale.y kleiner als der Wert) wird es felsig.")]
    [Range(0.5f, 0.95f)] public float rockStart = 0.86f;   // nicht mehr benutzt: Die Felsverteilung kommt jetzt aus der VoxelWorld
    [Tooltip("An: Waldgebiete (wie im VegetationSystem) werden dunkler gefaerbt, so sieht man von weitem Waelder.")]
    public bool showForests = true;
    public Color forestColor = new Color(0.10f, 0.26f, 0.08f);

    private struct Level { public float cell, outer; }

    private VoxelWorld world;
    private VegetationSystem veg;
    private Material material;
    private readonly List<Mesh> meshes = new List<Mesh>();
    private Vector3 builtCenter;
    private float builtDistance, builtInner;
    private bool building;
    private bool dirty = true;
    // Der innere Ring wird laufend "ausgestanzt": Zellen, die ganz von fertigen echten Chunks bedeckt sind, entfallen.
    // So bleibt das Netz nie sichtbar, wenn man dort tief gräbt, und es fuellt keine Mulden mehr.
    private Mesh nearMesh;
    private float nearGx0, nearGz0, nearCellSize;
    private int nearN, nearVn;
    private bool refreshing;
    private float nextRefresh;
    private Color grassUsed, rockUsed, grassAvg = Color.white, rockAvg = Color.white;
    private float colorSignature = -1f;
    private bool colorsReady;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (FindObjectOfType<FarTerrain>() == null && FindObjectOfType<VoxelWorld>() != null)
            new GameObject("FarTerrain").AddComponent<FarTerrain>();
    }

    private void Start()
    {
        ApplyGraphics();
        GraphicsSettings.Changed += OnGraphicsChanged;
    }

    private void OnDestroy()
    {
        GraphicsSettings.Changed -= OnGraphicsChanged;

        foreach (Mesh m in meshes)
            if (m != null) Destroy(m);

        if (material != null) Destroy(material);
    }

    private void OnGraphicsChanged()
    {
        ApplyGraphics();
    }

    private void ApplyGraphics()
    {
        farEnabled = GraphicsSettings.FarTerrain;
        farDistance = GraphicsSettings.FarDistance;
        dirty = true;
    }

    private Transform Viewer()
    {
        if (world != null && world.player != null && world.player.gameObject.activeInHierarchy)
            return world.player;

        return Camera.main != null ? Camera.main.transform : null;
    }

    private void Update()
    {
        if (world == null)
            world = VoxelWorld.Instance;

        if (world == null || !world.IsReady || !farEnabled)
            return;

        Transform viewer = Viewer();

        if (viewer == null)
            return;

        // Farb-Einstellungen live aenderbar: bei Aenderung Farben neu berechnen und das Netz neu faerben.
        float sig = SignatureOfColors();

        if (!Mathf.Approximately(sig, colorSignature))
        {
            colorSignature = sig;
            colorsReady = false;
            dirty = true;
        }

        float inner = Mathf.Max(0f, (world.viewRadiusChunks - 1) * VoxelWorld.ChunkCells * world.cellSize);

        // Neu aufbauen: nach Einstellungs-Aenderung, wenn der Spieler weit gelaufen ist oder die Sichtweite sich aendert.
        Vector3 d = viewer.position - builtCenter;
        d.y = 0f;

        if (!building && (dirty || meshes.Count == 0 || d.magnitude > rebuildDistance ||
                          !Mathf.Approximately(inner, builtInner) || !Mathf.Approximately(farDistance, builtDistance)))
        {
            dirty = false;
            StartCoroutine(Build(viewer.position, inner));
        }

        if (!building && !refreshing && nearMesh != null && Time.unscaledTime >= nextRefresh)
            StartCoroutine(RefreshNear());

        if (meshes.Count > 0)
        {
            EnsureMaterial();

            if (raiseCameraFarClip && Camera.main != null && Camera.main.farClipPlane < farDistance * 1.3f)
                Camera.main.farClipPlane = farDistance * 1.3f;

            for (int i = 0; i < meshes.Count; i++)
                Graphics.DrawMesh(meshes[i], Matrix4x4.identity, material, 0, null, 0, null,
                                  UnityEngine.Rendering.ShadowCastingMode.Off, false);
        }
    }

    private float SignatureOfColors()
    {
        return grassColor.r * 1.1f + grassColor.g * 2.3f + grassColor.b * 3.7f +
               rockColor.r * 4.1f + rockColor.g * 5.3f + rockColor.b * 6.7f +
               grassTint.r * 7.1f + grassTint.g * 8.3f + grassTint.b * 9.7f +
               rockTint.r * 10.1f + rockTint.g * 11.3f + rockTint.b * 12.7f +
               forestColor.r * 13.1f + forestColor.g * 14.3f + forestColor.b * 15.7f +
               rockStart * 16f + (useTerrainTextureColors ? 17f : 0f) + (showForests ? 19f : 0f);
    }

    // Helligkeit und Textur-Detail gehen direkt in den Shader: wirken sofort, auch waehrend des Spielens.
    private void UpdateMaterialProperties()
    {
        material.renderQueue = inDepthTexture ? 2000 : 2501;
        material.SetFloat("_Brightness", brightness);
        material.SetFloat("_NearBrightness", edgeBrightness);
        material.SetFloat("_DetailNear", detailNear);
        material.SetFloat("_DetailFar", Mathf.Max(detailNear + 1f, detailFar));
        material.SetFloat("_DetailStrength", nearDetail ? detailStrength : 0f);
        material.SetFloat("_TexScale", world != null ? world.textureMeters : 1.5f);
        material.SetFloat("_GrassScale", world != null ? world.grassTextureScale : 3f);
        material.SetFloat("_MacroFade", Mathf.Max(detailFar * 1.5f, 300f));
        // Als Vector (nicht Color), damit Unity im Linear-Farbraum nichts nochmal umrechnet.
        material.SetVector("_GrassAvg", grassAvg);
        material.SetVector("_StoneAvg", rockAvg);

        if (world != null)
        {
            Texture2D g = world.TerrainTexture(0), r = world.TerrainTexture(2);
            if (g != null) material.SetTexture("_GrassTex", g);
            if (r != null) material.SetTexture("_StoneTex", r);
        }
    }

    private void EnsureMaterial()
    {
        if (material != null)
        {
            UpdateMaterialProperties();
            return;
        }

        Shader sh = Resources.Load<Shader>("FarTerrain");
        if (sh == null) sh = Shader.Find("Factocreative/FarTerrain");
        if (sh == null) sh = Shader.Find("Diffuse");

        material = new Material(sh);
        // Render-Queue ueber 2500: Objekte darueber kommen nicht in die Tiefentextur (spart den Tiefen-Durchgang fuer das ferne Gelaende).
        material.renderQueue = inDepthTexture ? 2000 : 2501;
        material.color = grassUsed;   // Ersatz, falls der Shader fehlt (ohne Vertexfarben)
        UpdateMaterialProperties();
    }

    // Mittlere Farbe einer (lesbaren) Textur; bei Problemen die angegebene Ersatzfarbe.
    private static Color Mul(Color a, Color b)
    {
        return new Color(a.r * b.r, a.g * b.g, a.b * b.b, 1f);
    }

    // Farbwerte aus dem Inspector (Gamma) in den Farbraum des Projekts umrechnen. Vertexfarben werden von Unity
    // NICHT umgerechnet: Im Linear-Farbraum muessen sie schon linear sein, sonst wirkt das Netz zu hell/blass.
    private static Color ToProject(Color c)
    {
        return QualitySettings.activeColorSpace == ColorSpace.Linear ? c.linear : c;
    }

    // Mittlere Farbe einer (lesbaren) Textur im Farbraum des Projekts (bei Linear: Mittel der LINEAREN Werte, wie sie
    // der Shader sieht); bei Problemen die (schon umgerechnete) Ersatzfarbe.
    private static Color AverageColor(Texture2D tex, Color fallback, out bool ok)
    {
        ok = false;

        if (tex == null)
            return fallback;

        try
        {
            bool linear = QualitySettings.activeColorSpace == ColorSpace.Linear;
            Color32[] px = tex.GetPixels32();
            double r = 0, g = 0, b = 0;
            int stride = Mathf.Max(1, px.Length / 4096);
            int n = 0;

            for (int i = 0; i < px.Length; i += stride)
            {
                float cr = px[i].r / 255f, cg = px[i].g / 255f, cb = px[i].b / 255f;

                if (linear)
                {
                    cr = Mathf.GammaToLinearSpace(cr);
                    cg = Mathf.GammaToLinearSpace(cg);
                    cb = Mathf.GammaToLinearSpace(cb);
                }

                r += cr; g += cg; b += cb;
                n++;
            }

            if (n == 0) return fallback;
            ok = true;
            return new Color((float)(r / n), (float)(g / n), (float)(b / n), 1f);
        }
        catch (System.Exception)
        {
            return fallback;   // Textur nicht lesbar
        }
    }

    private void PrepareColors()
    {
        if (colorsReady)
            return;

        colorsReady = true;
        grassUsed = ToProject(grassColor);
        rockUsed = ToProject(rockColor);

        bool fromTexture = false;

        if (useTerrainTextureColors && world != null)
        {
            Texture2D gt = world.TerrainTexture(0), rt = world.TerrainTexture(2);
            bool gOk, rOk;
            grassUsed = AverageColor(gt, ToProject(grassColor), out gOk);
            rockUsed = AverageColor(rt, ToProject(rockColor), out rOk);
            grassAvg = gOk ? grassUsed : Color.white;
            rockAvg = rOk ? rockUsed : Color.white;
            fromTexture = gOk && rOk;

            if (logColors && !fromTexture)
                Debug.LogWarning("FarTerrain: Textur nicht lesbar oder fehlt (Gras " + (gOk ? "ok" : "FEHLT") +
                                 ", Fels " + (rOk ? "ok" : "FEHLT") + ") - es werden die Inspector-Farben benutzt.");
        }

        grassUsed = Mul(grassUsed, grassTint); grassUsed.a = 1f;   // Helligkeit wirkt im Shader
        rockUsed = Mul(rockUsed, rockTint); rockUsed.a = 1f;

        if (logColors)
            Debug.Log("FarTerrain: Farben aus " + (fromTexture ? "den Gelaende-Texturen" : "dem Inspector") +
                      " - Gras " + grassUsed + ", Fels " + rockUsed);
    }

    // Farbe an einem Punkt: Gras (tiefer etwas dunkler), Fels an steilen Stellen, Wald dunkler, leichte Schwankung.
    private Color ColorAt(float x, float z, float height, float normalY)
    {
        float lo = world.baseHeightMeters - world.valleyDepthMeters;
        float span = Mathf.Max(1f, world.valleyDepthMeters + world.hillHeightMeters * world.bigHillFactor + 1f);
        float t = Mathf.Clamp01((height - lo) / span);

        Color c = grassUsed * Mathf.Lerp(0.82f, 1.05f, t);

        // grossflaechige Farbschwankung (wie "trockene" Stellen im Gras)
        float patch = Mathf.PerlinNoise(x * 0.0035f + 17.3f, z * 0.0035f + 5.1f) * 0.55f +
                      Mathf.PerlinNoise(x * 0.011f + 71.9f, z * 0.011f + 33.4f) * 0.3f +
                      Mathf.PerlinNoise(x * 0.03f + 9.7f, z * 0.03f + 58.2f) * 0.15f;
        c *= 0.88f + patch * 0.24f;

        // Fels: an steilen Stellen UND in den felsigen Gebieten der Welt (wie das echte Gelaende).
        // Fels: dieselbe Regel wie im echten Gelaende (Felsgebiete + steile Haenge, siehe VoxelWorld 'Felsiges Gelaende').
        float rock = world.RockAmountWorld(x, z, height);

        if (showForests && veg != null && veg.trees && veg.vegetationEnabled && rock < 1f)
        {
            float f = veg.ForestFactor(x, z);
            c = Color.Lerp(c, ToProject(forestColor), f * 0.85f * (1f - rock));
        }

        c = Color.Lerp(c, rockUsed, rock);
        c.a = rock;   // Alpha = Fels-Anteil (fuer das Textur-Detail im Shader)
        return c;
    }

    // Ist die ganze Zelle (Mitte + vier Ecken) von fertig geladenen echten Chunks bedeckt?
    // Ist die Zelle von einer fertig geladenen echten Chunk-Spalte bedeckt? (Die Zellen des inneren Rings liegen je
    // genau in einer Spalte, deshalb genuegt die Zellmitte.)
    private bool CoveredByRealTerrain(float cx, float cz, float cell)
    {
        return world.IsMeshedAt(cx, cz);
    }

    // Erneuert nur die Dreiecksliste des inneren Rings (Vertices bleiben), ein paar Zeilen pro Bild.
    private IEnumerator RefreshNear()
    {
        refreshing = true;

        Mesh target = nearMesh;
        float gx0 = nearGx0, gz0 = nearGz0, cell = nearCellSize;
        int n = nearN, vn = nearVn;
        List<int> tris = new List<int>(n * n);

        for (int j = 0; j < n; j++)
        {
            for (int i = 0; i < n; i++)
            {
                float cx = gx0 + (i + 0.5f) * cell, cz = gz0 + (j + 0.5f) * cell;

                if (CoveredByRealTerrain(cx, cz, cell))
                    continue;

                if (!world.infiniteWorld && !world.IsInsideWorld(new Vector3(cx, world.transform.position.y, cz), 0f))
                    continue;

                int a = j * vn + i, b = a + 1, c = a + vn, d = c + 1;
                tris.Add(a); tris.Add(c); tris.Add(b);
                tris.Add(b); tris.Add(c); tris.Add(d);
            }

            if (j % 12 == 11)
                yield return null;
        }

        // Nur anwenden, wenn der Ring in der Zwischenzeit nicht neu gebaut wurde.
        if (target != null && target == nearMesh)
            target.SetTriangles(tris, 0, false);

        nextRefresh = Time.unscaledTime + maskInterval;
        refreshing = false;
    }

    // Baut alle Ringe in Haeppchen (ein paar Zeilen pro Bild), damit das Spiel nicht stockt.
    private IEnumerator Build(Vector3 center, float realInner)
    {
        building = true;
        PrepareColors();

        if (veg == null)
            veg = FindObjectOfType<VegetationSystem>();

        // ----- Ringe festlegen -----
        List<Level> levels = new List<Level>();
        float far = Mathf.Max(farDistance, 200f);

        float o0 = Mathf.Min(far, realInner + 400f);
        // Innerer Ring: Zellgroesse so waehlen, dass sie genau in eine Chunk-Spalte passt (colSize / ganze Zahl), und das
        // Raster an den Spalten ausrichten. So folgt der Rand des Netzes genau dem Rand der echten Chunks.
        float colSize = VoxelWorld.ChunkCells * world.cellSize;
        float cell0 = colSize / Mathf.Max(1, Mathf.RoundToInt(colSize / Mathf.Max(1f, nearCell)));
        levels.Add(new Level { cell = cell0, outer = o0 });

        if (far > o0 * 1.3f)
        {
            float o1 = Mathf.Min(far, Mathf.Max(o0 * 3f, 2000f));
            levels.Add(new Level { cell = Mathf.Max(8f, midCell), outer = o1 });

            if (far > o1 * 1.3f)
                levels.Add(new Level { cell = Mathf.Max(Mathf.Max(16f, farCell), far / 200f), outer = far });
        }

        List<Mesh> built = new List<Mesh>();
        Mesh newNear = null;
        float newGx0 = 0f, newGz0 = 0f, newCell = 1f;
        int newN = 0, newVn = 0;

        for (int li = 0; li < levels.Count; li++)
        {
            float cell = levels[li].cell;
            float outer = levels[li].outer;
            float prevOuter = li > 0 ? levels[li - 1].outer : 0f;

            int n = Mathf.CeilToInt(outer * 2f / cell) + 1;
            int vn = n + 1;
            Vector3 wo = world.transform.position;
            float gx0 = wo.x + Mathf.Floor((center.x - outer - wo.x) / cell) * cell;
            float gz0 = wo.z + Mathf.Floor((center.z - outer - wo.z) / cell) * cell;

            float[] h = new float[vn * vn];

            for (int j = 0; j < vn; j++)
            {
                for (int i = 0; i < vn; i++)
                    h[j * vn + i] = world.GetNaturalHeight(gx0 + i * cell, gz0 + j * cell);

                if (j % 20 == 19)
                    yield return null;
            }

            Vector3[] verts = new Vector3[vn * vn];
            Color[] cols = new Color[vn * vn];
            Vector3[] norms = new Vector3[vn * vn];

            for (int j = 0; j < vn; j++)
            {
                for (int i = 0; i < vn; i++)
                {
                    int idx = j * vn + i;
                    float x = gx0 + i * cell, z = gz0 + j * cell;

                    float hl = h[j * vn + Mathf.Max(0, i - 1)], hr = h[j * vn + Mathf.Min(vn - 1, i + 1)];
                    float hd = h[Mathf.Max(0, j - 1) * vn + i], hu = h[Mathf.Min(vn - 1, j + 1) * vn + i];
                    Vector3 nrm = new Vector3(hl - hr, 2f * cell, hd - hu).normalized;
                    norms[idx] = nrm;

                    // Absenkung nur dort, wo sich etwas darueber ueberlappt (echtes Gelaende bzw. der feinere Ring).
                    float sink;
                    if (li == 0)
                    {
                        float dist = Mathf.Sqrt((x - center.x) * (x - center.x) + (z - center.z) * (z - center.z));
                        sink = sinkMeters * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(realInner + cell, realInner + 4f * cell, dist)));
                    }
                    else
                    {
                        float cheb = Mathf.Max(Mathf.Abs(x - center.x), Mathf.Abs(z - center.z));
                        sink = ringSink * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(prevOuter - cell, prevOuter + cell, cheb)));
                    }

                    verts[idx] = new Vector3(x, h[idx] - sink, z);
                    cols[idx] = ColorAt(x, z, h[idx], nrm.y);
                }

                if (j % 8 == 7)
                    yield return null;
            }

            // Dreiecke: Zellen, die ganz unter dem echten Gelaende bzw. dem feineren Ring liegen, entfallen.
            List<int> tris = new List<int>(n * n * 3);
            Vector3 c2 = new Vector3(center.x, 0f, center.z);

            for (int j = 0; j < n; j++)
            {
                for (int i = 0; i < n; i++)
                {
                    float cx = gx0 + (i + 0.5f) * cell, cz = gz0 + (j + 0.5f) * cell;

                    if (li == 0)
                    {
                        // Innerer Ring: nur dort, wo die echten Chunks noch nicht fertig sind (keine Loecher).
                        if (CoveredByRealTerrain(cx, cz, cell))
                            continue;
                    }
                    else
                    {
                        float cheb = Mathf.Max(Mathf.Abs(cx - center.x), Mathf.Abs(cz - center.z));
                        if (cheb + cell * 0.75f < prevOuter - 2f * cell)
                            continue;
                    }

                    if (!world.infiniteWorld && !world.IsInsideWorld(new Vector3(cx, world.transform.position.y, cz), 0f))
                        continue;

                    int a = j * vn + i, b = a + 1, c = a + vn, d = c + 1;
                    tris.Add(a); tris.Add(c); tris.Add(b);
                    tris.Add(b); tris.Add(c); tris.Add(d);
                }
            }

            yield return null;

            Mesh m = new Mesh();
            m.name = "FarTerrain" + li;
            m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            m.vertices = verts;
            m.normals = norms;
            m.colors = cols;
            m.SetTriangles(tris, 0);
            m.bounds = new Bounds(new Vector3(gx0 + outer, world.baseHeightMeters, gz0 + outer),
                                  new Vector3(outer * 2f + cell, 2000f, outer * 2f + cell));
            built.Add(m);

            if (li == 0)
            {
                newNear = m; newGx0 = gx0; newGz0 = gz0; newCell = cell; newN = n; newVn = vn;
            }
        }

        // Alte Netze erst jetzt ersetzen (kein Flackern).
        List<Mesh> old = new List<Mesh>(meshes);
        meshes.Clear();
        meshes.AddRange(built);

        foreach (Mesh m in old)
            if (m != null) Destroy(m);

        nearMesh = newNear; nearGx0 = newGx0; nearGz0 = newGz0; nearCellSize = newCell; nearN = newN; nearVn = newVn;
        nextRefresh = Time.unscaledTime + maskInterval;
        builtCenter = center;
        builtDistance = farDistance;
        builtInner = realInner;
        building = false;
    }
}