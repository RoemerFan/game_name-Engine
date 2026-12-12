using System.Collections.Generic;
using UnityEngine;

// =====================================================================
//  HouseLights: Innenlampen eines Hauses (vom Haus-Editor automatisch eingebaut).
//
//  - Je Etage haengen Deckenlampen (ca. eine pro 3 x 3 Zellen). Nachts leuchten sie abends und morgens,
//    wenn "jemand zu Hause ist". Wann genau, streut pro Haus (nicht alle Lichter gehen gleichzeitig an und aus).
//  - Die Fenster selbst leuchten NICHT: Das Licht kommt von den Lampen im Raum und scheint durch durchsichtiges Glas.
//  - Nur Haeuser in der Naehe der Kamera bekommen echte Lichter ("Light Distance"), der Rest bleibt dunkel.
//  - Die Lampenpositionen berechnet der HouseBuilder (Feld "Lamp Positions"); Werte hier sind im Inspector aenderbar.
//
//  Tipp: Fuer gutes Licht in der Built-in-Pipeline ggf. "Pixel Light Count" in den Quality-Settings erhoehen.
// =====================================================================
public class HouseLights : MonoBehaviour
{
    [Tooltip("Lampenpositionen (lokal, Meter). Vom Haus-Editor gesetzt.")]
    public Vector3[] lampPositions = new Vector3[0];

    [Header("Licht")]
    [Min(1f)] public float lightRange = 7f;
    [Min(0f)] public float lightIntensity = 1.2f;
    public Color lightColor = new Color(1f, 0.78f, 0.45f);

    [Tooltip("Nur Lichter in dieser Naehe (Meter) zur Kamera sind wirklich an.")]
    [Min(5f)] public float lightDistance = 45f;

    [Tooltip("An: Haeuser in der Naehe werfen Schatten (schoener, aber teuer). Aus: Licht geht auch durch Waende.")]
    public bool useShadows = false;

    [Header("Wann leuchten sie?")]
    [Tooltip("Abends von ... (Uhr), pro Haus um bis zu 2 Stunden versetzt.")]
    public float eveningStart = 16.5f;
    [Tooltip("Abends bis ... (Uhr), pro Haus um bis zu 2 Stunden versetzt.")]
    public float eveningEnd = 22f;
    [Tooltip("Morgens von ... bis ... (Uhr).")]
    public float morningStart = 5f;
    public float morningEnd = 7.5f;

    private readonly List<Light> lights = new List<Light>();
    private readonly List<Renderer> bulbs = new List<Renderer>();
    private float level;
    private float offset;
    private float nextCheck;
    private bool built;

    private static Material bulbMaterial;

    private void Start()
    {
        Build();
    }

    private void Build()
    {
        if (built || lampPositions == null)
            return;

        built = true;

        // Pro Haus ein fester Zufallswert aus der Position (bei allen Spielern gleich).
        Vector3 p = transform.position;
        offset = Mathf.Abs(Mathf.Sin(p.x * 12.9898f + p.z * 78.233f) * 43758.5453f) % 1f;

        if (bulbMaterial == null)
        {
            Shader sh = Shader.Find("Standard");

            if (sh != null)
            {
                bulbMaterial = new Material(sh);
                bulbMaterial.color = new Color(1f, 0.95f, 0.8f);
                bulbMaterial.EnableKeyword("_EMISSION");
            }
        }

        foreach (Vector3 pos in lampPositions)
        {
            GameObject g = new GameObject("Lampe");
            g.transform.SetParent(transform, false);
            g.transform.localPosition = pos;

            Light l = g.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = lightColor;
            l.range = lightRange;
            l.intensity = 0f;
            l.shadows = LightShadows.None;
            l.enabled = false;
            lights.Add(l);

            // kleine Glaskugel der Lampe (nur diese leuchtet sichtbar, nicht die Fenster)
            GameObject bulb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            bulb.name = "Birne";
            bulb.transform.SetParent(g.transform, false);
            bulb.transform.localPosition = Vector3.up * 0.1f;
            bulb.transform.localScale = Vector3.one * 0.16f;
            Destroy(bulb.GetComponent<Collider>());
            Renderer r = bulb.GetComponent<Renderer>();

            if (bulbMaterial != null)
                r.sharedMaterial = bulbMaterial;

            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            bulbs.Add(r);
        }
    }

    // Ist gerade jemand zu Hause (Lampen sollen brennen, wenn es dunkel ist)?
    private bool Occupied()
    {
        float h = SkyController.Hour;
        float a = eveningStart + offset * 2f;
        float b = eveningEnd + offset * 2f;
        float m0 = morningStart + offset;
        float m1 = morningEnd + offset * 0.5f;
        return (h >= a && h < b) || (h >= m0 && h < m1);
    }

    private void Update()
    {
        if (lights.Count == 0)
            return;

        float dark = Mathf.Clamp01((0.15f - SkyController.SunHeight) / 0.1f);
        float target = Occupied() ? dark : 0f;
        float before = level;
        level = Mathf.MoveTowards(level, target, Time.deltaTime * 0.6f);

        bool changed = !Mathf.Approximately(before, level);

        if (changed || Time.time >= nextCheck)
        {
            nextCheck = Time.time + 0.5f;

            Camera cam = Camera.main;
            bool near = cam != null && (transform.position - cam.transform.position).sqrMagnitude < lightDistance * lightDistance;
            bool shadows = useShadows && cam != null && (transform.position - cam.transform.position).sqrMagnitude < 18f * 18f;

            for (int i = 0; i < lights.Count; i++)
            {
                Light l = lights[i];
                l.enabled = near && level > 0.01f;
                l.intensity = lightIntensity * level;
                l.shadows = shadows ? LightShadows.Hard : LightShadows.None;
            }
        }

        if (changed)
        {
            MaterialPropertyBlock mpb = new MaterialPropertyBlock();
            mpb.SetColor("_EmissionColor", new Color(1.6f, 1.3f, 0.8f) * level);

            foreach (Renderer r in bulbs)
            {
                if (r != null)
                    r.SetPropertyBlock(mpb);
            }
        }
    }
}