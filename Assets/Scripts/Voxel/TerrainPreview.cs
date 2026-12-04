using System.Collections;
using System.Globalization;
using UnityEngine;

// Gelaende-Vorschau als Karte (Entwicklerwerkzeug). Zeigt das UNVERAENDERTE Gelaende (ohne Doerfer und Abbau)
// aus der Vogelperspektive, auch weit ueber die geladene Gegend hinaus. So sieht man sofort, ob die Gelaende-Werte
// im VoxelWorld das gewuenschte Ergebnis bringen: Taeler, Huegel und vor allem FLACHE Stellen fuer Doerfer.
//
// Bedienung im Spiel: F8 oeffnet / schliesst die Karte. Alles andere (Darstellung, Ausschnitt, Neuberechnen)
// geht ueber Knoepfe in der Ansicht; die Maus wird dafuer freigegeben, solange die Karte offen ist.
// Das Skript baut sich beim Start selbst auf; es muss nirgends in der Szene haengen.
public class TerrainPreview : MonoBehaviour
{
    public KeyCode toggleKey = KeyCode.F8;
    [Tooltip("Pixel pro Kartenseite (mehr = feiner, aber langsamer).")]
    [Range(64, 320)] public int resolution = 160;
    [Tooltip("Kantenlaenge des Kartenausschnitts in Metern (Start).")]
    public float areaMeters = 2000f;

    private enum Mode { Height, Flat, Slope }

    private bool open;
    private Mode mode = Mode.Flat;
    private Texture2D tex;
    private float[] heights;
    private float[] ranges;
    private float[] slopes;
    private float minH, maxH, flatPercent, goodPercent;
    private float usedRadius, usedMaxRange, step;
    private Vector3 center;
    private bool computing;
    private int computeToken;
    private GUIStyle label, box;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (FindObjectOfType<TerrainPreview>() == null)
            new GameObject("TerrainPreview").AddComponent<TerrainPreview>();
    }

    private void Update()
    {
        if (Input.GetKeyDown(toggleKey))
        {
            if (open) CloseMap();
            else OpenMap();
        }

        // Solange die Karte offen ist: Maus frei, Spielersteuerung aus (auch nachdem z. B. das Einstellungsmenue
        // dazwischen war und die Maus wieder gesperrt hat).
        if (open && !SettingsMenu.IsOpen)
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            if (player != null && player.enabled)
                player.enabled = false;
        }
    }

    private FirstPersonController player;

    // Orte auf der Karte: Doerfer und Mining Stations.
    private struct Poi
    {
        public Vector3 pos;
        public string name;
        public bool mine;
        public bool outpost;
    }

    private readonly System.Collections.Generic.List<Poi> pois = new System.Collections.Generic.List<Poi>();
    private bool findingPois;

    // Teleport: Zielkoordinaten (Text, damit man auch tippen kann) und Zustand
    private string tpX = "", tpZ = "";
    private bool teleporting;
    private GUIStyle fieldStyle;

    private void OpenMap()
    {
        open = true;
        player = FindObjectOfType<FirstPersonController>();

        VoxelWorld w = VoxelWorld.Instance;
        if (w != null && w.player != null)
        {
            tpX = Mathf.RoundToInt(w.player.position.x).ToString();
            tpZ = Mathf.RoundToInt(w.player.position.z).ToString();
        }

        Recompute();
    }

    private void CloseMap()
    {
        open = false;

        if (player != null)
            player.enabled = true;

        if (!SettingsMenu.IsOpen)
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
    }

    private void OnDisable()
    {
        if (open) CloseMap();
    }

    private void OnDestroy()
    {
        if (tex != null) Destroy(tex);
    }

    private void Recompute()
    {
        VoxelWorld world = VoxelWorld.Instance;

        if (world == null)
            return;

        center = world.player != null ? world.player.position : world.SpawnPoint();
        computeToken++;
        StartCoroutine(Compute(world, computeToken));
    }

    // Rechnet die Hoehen in kleinen Haeppchen (ein paar Zeilen pro Bild), damit das Spiel nicht stockt.
    private IEnumerator Compute(VoxelWorld world, int token)
    {
        computing = true;
        int n = resolution;
        step = areaMeters / n;
        heights = new float[n * n];
        ranges = new float[n * n];
        slopes = new float[n * n];

        float x0 = center.x - areaMeters * 0.5f;
        float z0 = center.z - areaMeters * 0.5f;
        minH = float.MaxValue;
        maxH = float.MinValue;

        for (int j = 0; j < n; j++)
        {
            for (int i = 0; i < n; i++)
            {
                float h = world.GetNaturalHeight(x0 + (i + 0.5f) * step, z0 + (j + 0.5f) * step);
                heights[j * n + i] = h;
                if (h < minH) minH = h;
                if (h > maxH) maxH = h;
            }

            if (j % 8 == 7)
            {
                yield return null;
                if (token != computeToken) yield break;
            }
        }

        // Dorfplatz-Eignung wie im VillageSystem: Hoehenunterschied im Umkreis des Dorfes (Fenster aus Hoehenwerten).
        VillageSystem vs = VillageSystem.Instance;
        usedRadius = vs != null ? vs.maxVillageRadius : 90f;
        usedMaxRange = vs != null ? vs.maxHeightRange : 4f;
        int k = Mathf.Max(1, Mathf.RoundToInt(0.48f * usedRadius / step));

        float[] tmpMin = new float[n * n];
        float[] tmpMax = new float[n * n];

        // Waagerecht
        for (int j = 0; j < n; j++)
            for (int i = 0; i < n; i++)
            {
                float lo = float.MaxValue, hi = float.MinValue;
                int a = Mathf.Max(0, i - k), b = Mathf.Min(n - 1, i + k);
                for (int t = a; t <= b; t++)
                {
                    float h = heights[j * n + t];
                    if (h < lo) lo = h;
                    if (h > hi) hi = h;
                }
                tmpMin[j * n + i] = lo;
                tmpMax[j * n + i] = hi;
            }

        yield return null;
        if (token != computeToken) yield break;

        // Senkrecht
        int flat = 0, good = 0;

        for (int j = 0; j < n; j++)
            for (int i = 0; i < n; i++)
            {
                float lo = float.MaxValue, hi = float.MinValue;
                int a = Mathf.Max(0, j - k), b = Mathf.Min(n - 1, j + k);
                for (int t = a; t <= b; t++)
                {
                    float l2 = tmpMin[t * n + i], h2 = tmpMax[t * n + i];
                    if (l2 < lo) lo = l2;
                    if (h2 > hi) hi = h2;
                }

                float r = hi - lo;
                ranges[j * n + i] = r;
                if (r <= usedMaxRange) flat++;
                if (r <= usedMaxRange * 1.5f) good++;
            }

        flatPercent = 100f * flat / (n * n);
        goodPercent = 100f * good / (n * n);

        // Steilheit (Grad) aus den Nachbarn
        for (int j = 0; j < n; j++)
            for (int i = 0; i < n; i++)
            {
                float hx = heights[j * n + Mathf.Min(n - 1, i + 1)] - heights[j * n + Mathf.Max(0, i - 1)];
                float hz = heights[Mathf.Min(n - 1, j + 1) * n + i] - heights[Mathf.Max(0, j - 1) * n + i];
                float g = Mathf.Sqrt(hx * hx + hz * hz) / (2f * step);
                slopes[j * n + i] = Mathf.Atan(g) * Mathf.Rad2Deg;
            }

        if (tex == null || tex.width != n)
        {
            if (tex != null) Destroy(tex);
            tex = new Texture2D(n, n, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Point;
        }

        computing = false;
        Recolor();

        // Doerfer und Mining Stations im Kartenausschnitt suchen. Noch nicht besuchte Gegenden werden dafuer kachelweise
        // vorgeplant (ein paar Regionen pro Bild), damit das Spiel nicht stockt.
        yield return StartCoroutine(FindPois(token));
    }

    private IEnumerator FindPois(int token)
    {
        VillageSystem vs = VillageSystem.Instance;
        pois.Clear();

        if (vs == null)
            yield break;

        findingPois = true;

        float half = areaMeters * 0.5f;
        float tile = Mathf.Max(100f, vs.regionSizeMeters);

        for (float tz = -half; tz < half; tz += tile)
        {
            for (float tx = -half; tx < half; tx += tile)
            {
                vs.EnsureArea(new Vector3(center.x + tx, 0f, center.z + tz),
                              new Vector3(center.x + tx + tile, 0f, center.z + tz + tile));
            }

            yield return null;

            if (token != computeToken)
            {
                findingPois = false;
                yield break;
            }
        }

        float x0 = center.x - half, z0 = center.z - half;

        foreach (VillagePlan v in vs.KnownVillages)
        {
            if (v == null)
                continue;

            if (v.center.x >= x0 && v.center.x <= x0 + areaMeters && v.center.z >= z0 && v.center.z <= z0 + areaMeters)
            {
                Poi p = new Poi();
                p.pos = v.center;
                p.name = v.name;
                p.mine = false;
                p.outpost = v.isOutpost;
                pois.Add(p);
            }

            foreach (VillagePart part in v.parts)
            {
                if (part.type != VillageSystem.PartMine)
                    continue;

                if (part.pos.x < x0 || part.pos.x > x0 + areaMeters || part.pos.z < z0 || part.pos.z > z0 + areaMeters)
                    continue;

                Poi m = new Poi();
                m.pos = part.pos;
                m.name = string.IsNullOrEmpty(part.good) ? v.name : part.good + " (" + v.name + ")";
                m.mine = true;
                pois.Add(m);
            }
        }

        findingPois = false;
    }

    private static Color Ramp(float t)
    {
        // tief (blau) - gruen - gelb - braun - weiss
        Color[] c = { new Color(0.1f, 0.25f, 0.6f), new Color(0.2f, 0.6f, 0.25f), new Color(0.85f, 0.8f, 0.3f),
                      new Color(0.55f, 0.35f, 0.2f), Color.white };
        t = Mathf.Clamp01(t) * (c.Length - 1);
        int i = Mathf.Min(c.Length - 2, Mathf.FloorToInt(t));
        return Color.Lerp(c[i], c[i + 1], t - i);
    }

    private void Recolor()
    {
        if (tex == null || heights == null)
            return;

        int n = resolution;
        Color32[] px = new Color32[n * n];
        float span = Mathf.Max(0.01f, maxH - minH);

        // Hoehenlinien: Abstand grob in "schoenen" Zahlen
        float contour = Mathf.Max(0.5f, Mathf.Round(span / 12f));

        for (int j = 0; j < n; j++)
            for (int i = 0; i < n; i++)
            {
                int idx = j * n + i;
                Color c;

                if (mode == Mode.Height)
                {
                    c = Ramp((heights[idx] - minH) / span);
                }
                else if (mode == Mode.Flat)
                {
                    float r = ranges[idx];
                    if (r <= usedMaxRange) c = new Color(0.25f, 0.75f, 0.3f);            // Dorf moeglich
                    else if (r <= usedMaxRange * 1.5f) c = new Color(0.9f, 0.85f, 0.3f);  // knapp
                    else c = Color.Lerp(new Color(0.85f, 0.4f, 0.2f), new Color(0.35f, 0.1f, 0.1f), Mathf.Clamp01((r - usedMaxRange * 1.5f) / (usedMaxRange * 4f)));
                }
                else
                {
                    float sl = slopes[idx];
                    c = sl < 5f ? new Color(0.25f, 0.75f, 0.3f)
                      : sl < 10f ? new Color(0.9f, 0.85f, 0.3f)
                      : sl < 20f ? new Color(0.9f, 0.5f, 0.2f)
                      : new Color(0.7f, 0.15f, 0.15f);
                }

                // Hoehenlinien als leichte Abdunklung
                if (i + 1 < n && j + 1 < n)
                {
                    int a = Mathf.FloorToInt(heights[idx] / contour);
                    if (a != Mathf.FloorToInt(heights[idx + 1] / contour) || a != Mathf.FloorToInt(heights[idx + n] / contour))
                        c *= 0.75f;
                }

                px[idx] = c;
            }

        tex.SetPixels32(px);
        tex.Apply();
    }

    private static bool TryParse(string text, out float value)
    {
        return float.TryParse(text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out value);
    }

    // Zeichnet einen Punkt mit weissem Rand an einer Weltposition auf der Karte (falls sie im Ausschnitt liegt).
    private void DrawMarker(Rect map, float x0, float z0, float wx, float wz, Color color, float size)
    {
        float u = (wx - x0) / areaMeters;
        float v = (wz - z0) / areaMeters;

        if (u < 0f || u > 1f || v < 0f || v > 1f)
            return;

        float sx = map.x + u * map.width;
        float sy = map.y + (1f - v) * map.height;

        GUI.color = Color.white;
        GUI.DrawTexture(new Rect(sx - size * 0.6f, sy - size * 0.6f, size * 1.2f, size * 1.2f), Texture2D.whiteTexture);
        GUI.color = color;
        GUI.DrawTexture(new Rect(sx - size * 0.4f, sy - size * 0.4f, size * 0.8f, size * 0.8f), Texture2D.whiteTexture);
    }

    // Teleportiert den Spieler: Zuerst wird die Gegend am Ziel geladen, dann wird er auf die Oberflaeche gesetzt.
    private IEnumerator TeleportRoutine(float x, float z)
    {
        VoxelWorld w = VoxelWorld.Instance;

        if (w == null || w.player == null)
            yield break;

        teleporting = true;
        Vector3 target = new Vector3(x, 0f, z);

        w.PreloadAround(target, 3f);

        float waited = 0f;
        while (!w.IsMeshedAround(target, 1f) && waited < 40f)
        {
            waited += Time.unscaledDeltaTime;
            yield return null;
        }

        float y = w.GetSurfaceWorldY(x, z) + Mathf.Max(1.5f, w.spawnHeightOffset);

        CharacterController cc = w.player.GetComponent<CharacterController>();
        if (cc != null) cc.enabled = false;
        w.player.position = new Vector3(x, y, z);
        if (cc != null) cc.enabled = true;
        Physics.SyncTransforms();

        teleporting = false;
    }

    private float builtForScale = -1f;
    private GUIStyle button, toggle;
    private Vector2 panelScroll;

    // Schriftgroesse wie in den Menues: richtet sich nach der Text-Groesse aus den Einstellungen.
    private void EnsureStyles()
    {
        float scale = Mathf.Max(1f, GameSettings.TextScale);

        if (label != null && Mathf.Approximately(scale, builtForScale))
            return;

        builtForScale = scale;

        label = new GUIStyle(GUI.skin.label);
        label.wordWrap = true;
        label.fontSize = Mathf.RoundToInt(18f * scale);
        label.normal.textColor = Color.white;

        button = new GUIStyle(GUI.skin.button);
        button.fontSize = Mathf.RoundToInt(18f * scale);
        button.wordWrap = true;

        toggle = new GUIStyle(button);
        fieldStyle = new GUIStyle(GUI.skin.textField);
        fieldStyle.fontSize = Mathf.RoundToInt(18f * scale);
        box = new GUIStyle(GUI.skin.box);
    }

    private void OnGUI()
    {
        if (!open || SettingsMenu.IsOpen)
            return;

        EnsureStyles();
        float scale = builtForScale;
        float pad = 10f * scale;

        float size = Mathf.Min(Screen.height * 0.88f, Screen.width * 0.55f);
        Rect map = new Rect(20f, (Screen.height - size) * 0.5f, size, size);
        Rect panel = new Rect(map.xMax + 16f, map.y, Mathf.Max(260f, Screen.width - map.xMax - 36f), size);

        GUI.Box(new Rect(map.x - 4f, map.y - 4f, map.width + 8f, map.height + 8f), GUIContent.none, box);

        if (tex != null && heights != null)
            GUI.DrawTexture(map, tex, ScaleMode.StretchToFill, false);

        // Klick auf die Karte: Koordinaten als Teleport-Ziel eintragen.
        Event e = Event.current;
        float x0 = center.x - areaMeters * 0.5f;
        float z0 = center.z - areaMeters * 0.5f;
        bool hasMap = tex != null && heights != null && !computing;
        string hoverText = "";

        if (hasMap && map.Contains(e.mousePosition))
        {
            float u = (e.mousePosition.x - map.x) / map.width;
            float v = 1f - (e.mousePosition.y - map.y) / map.height;
            float wx = x0 + u * areaMeters, wz = z0 + v * areaMeters;
            int gi = Mathf.Clamp(Mathf.FloorToInt(u * resolution), 0, resolution - 1);
            int gj = Mathf.Clamp(Mathf.FloorToInt(v * resolution), 0, resolution - 1);
            hoverText = Loc.T("tp.hover", Mathf.RoundToInt(wx), Mathf.RoundToInt(wz), Mathf.RoundToInt(heights[gj * resolution + gi]));

            // Steht die Maus auf einem Ort (Dorf / Mining Station)? Dann dessen Name und Position nehmen.
            float bestPx = 11f * Mathf.Max(1f, scale);
            int hit = -1;

            for (int pi = 0; pi < pois.Count; pi++)
            {
                float sx = map.x + (pois[pi].pos.x - x0) / areaMeters * map.width;
                float sy = map.y + (1f - (pois[pi].pos.z - z0) / areaMeters) * map.height;
                float dpx = Vector2.Distance(new Vector2(sx, sy), e.mousePosition);

                if (dpx < bestPx)
                {
                    bestPx = dpx;
                    hit = pi;
                }
            }

            if (hit >= 0)
            {
                Poi hp = pois[hit];
                wx = hp.pos.x;
                wz = hp.pos.z;
                hoverText = Loc.T(hp.mine ? "tp.poi.mine" : "tp.poi.village", hp.name) + "  " +
                            Loc.T("tp.hover", Mathf.RoundToInt(wx), Mathf.RoundToInt(wz), Mathf.RoundToInt(hp.pos.y));
            }

            if (e.type == EventType.MouseDown && e.button == 0)
            {
                tpX = Mathf.RoundToInt(wx).ToString();
                tpZ = Mathf.RoundToInt(wz).ToString();
                e.Use();
            }
        }

        // Marker: Kartenmitte (kleines schwarzes Kreuz), Ziel (blau), eigene Position (rot, live).
        if (hasMap)
        {
            float m = 7f * Mathf.Max(1f, scale);

            GUI.color = Color.black;
            GUI.DrawTexture(new Rect(map.center.x - m, map.center.y - 1f, m * 2f, 2f), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(map.center.x - 1f, map.center.y - m, 2f, m * 2f), Texture2D.whiteTexture);

            // Doerfer (gelb, Siedlungen kleiner) und Mining Stations (violett)
            for (int pi = 0; pi < pois.Count; pi++)
            {
                Poi p = pois[pi];
                DrawMarker(map, x0, z0, p.pos.x, p.pos.z,
                           p.mine ? new Color(0.75f, 0.35f, 1f) : new Color(1f, 0.85f, 0.1f),
                           p.mine || p.outpost ? m * 0.75f : m * 1.05f);
            }

            float tx, tz;
            if (TryParse(tpX, out tx) && TryParse(tpZ, out tz))
                DrawMarker(map, x0, z0, tx, tz, new Color(0.2f, 0.6f, 1f), m);

            VoxelWorld mw = VoxelWorld.Instance;
            if (mw != null && mw.player != null)
                DrawMarker(map, x0, z0, mw.player.position.x, mw.player.position.z, new Color(1f, 0.15f, 0.15f), m);

            GUI.color = Color.white;
        }

        GUI.Box(panel, GUIContent.none, box);
        GUILayout.BeginArea(new Rect(panel.x + pad, panel.y + pad, panel.width - pad * 2f, panel.height - pad * 2f));
        panelScroll = GUILayout.BeginScrollView(panelScroll);

        GUILayout.Label(Loc.T("tp.title"), label);

        // ----- Darstellung -----
        GUILayout.Label(Loc.T("tp.mode"), label);
        GUILayout.BeginHorizontal();

        string[] names = { Loc.T("tp.mode.height"), Loc.T("tp.mode.flat"), Loc.T("tp.mode.slope") };
        Mode[] modes = { Mode.Height, Mode.Flat, Mode.Slope };

        for (int i = 0; i < modes.Length; i++)
        {
            bool sel = mode == modes[i];

            if (GUILayout.Toggle(sel, names[i], toggle) && !sel)
            {
                mode = modes[i];
                Recolor();
            }
        }

        GUILayout.EndHorizontal();
        GUILayout.Space(6f);

        // ----- Ausschnitt -----
        GUILayout.BeginHorizontal();

        if (GUILayout.Button(Loc.T("tp.btn.smaller"), button))
        {
            areaMeters = Mathf.Max(250f, areaMeters * 0.5f);
            Recompute();
        }

        if (GUILayout.Button(Loc.T("tp.btn.larger"), button))
        {
            areaMeters = Mathf.Min(64000f, areaMeters * 2f);
            Recompute();
        }

        GUILayout.EndHorizontal();

        if (GUILayout.Button(Loc.T("tp.btn.recenter"), button))
            Recompute();

        GUILayout.Space(6f);

        // ----- Eigene Position und Teleport -----
        VoxelWorld pw = VoxelWorld.Instance;
        if (pw != null && pw.player != null)
        {
            Vector3 pp = pw.player.position;
            GUILayout.Label(Loc.T("tp.pos", Mathf.RoundToInt(pp.x), Mathf.RoundToInt(pp.y), Mathf.RoundToInt(pp.z)), label);
        }

        GUILayout.Label(Loc.T("tp.legend.markers"), label);

        Color oldContent = GUI.contentColor;
        GUI.contentColor = new Color(1f, 0.85f, 0.1f);
        GUILayout.Label("■ " + Loc.T("tp.legend.village"), label);
        GUI.contentColor = new Color(0.75f, 0.35f, 1f);
        GUILayout.Label("■ " + Loc.T("tp.legend.mine"), label);
        GUI.contentColor = oldContent;

        if (findingPois)
            GUILayout.Label(Loc.T("tp.finding"), label);

        GUILayout.BeginHorizontal();
        GUILayout.Label("X", label, GUILayout.Width(24f * scale));
        tpX = GUILayout.TextField(tpX, 10, fieldStyle);
        GUILayout.Label("Z", label, GUILayout.Width(24f * scale));
        tpZ = GUILayout.TextField(tpZ, 10, fieldStyle);
        GUILayout.EndHorizontal();

        GUILayout.Label(Loc.T("tp.hint"), label);

        GUI.enabled = !teleporting;
        if (GUILayout.Button(Loc.T(teleporting ? "tp.teleporting" : "tp.btn.teleport"), button))
        {
            float gx, gz;
            if (TryParse(tpX, out gx) && TryParse(tpZ, out gz))
                StartCoroutine(TeleportRoutine(gx, gz));
        }
        GUI.enabled = true;

        if (hoverText.Length > 0)
            GUILayout.Label(hoverText, label);

        GUILayout.Space(6f);

        // ----- Werte -----
        if (computing || heights == null)
        {
            GUILayout.Label(Loc.T("tp.computing"), label);
        }
        else
        {
            GUILayout.Label(Loc.T("tp.area", Mathf.RoundToInt(areaMeters), Mathf.RoundToInt(step)), label);
            GUILayout.Label(Loc.T("tp.heights", Mathf.RoundToInt(minH), Mathf.RoundToInt(maxH)), label);
            GUILayout.Label(Loc.T("tp.flat", Mathf.RoundToInt(flatPercent), Mathf.RoundToInt(goodPercent),
                                  Mathf.RoundToInt(usedRadius), usedMaxRange.ToString("0.#")), label);

            if (mode == Mode.Flat) GUILayout.Label(Loc.T("tp.legend.flat"), label);
            else if (mode == Mode.Slope) GUILayout.Label(Loc.T("tp.legend.slope"), label);
            else GUILayout.Label(Loc.T("tp.legend.height"), label);
        }

        GUILayout.Space(6f);
        GUILayout.Label(Loc.T("tp.note"), label);
        GUILayout.Label(Loc.T("tp.keys"), label);

        if (GUILayout.Button(Loc.T("tp.btn.close"), button))
            CloseMap();

        GUILayout.EndScrollView();
        GUILayout.EndArea();
    }
}