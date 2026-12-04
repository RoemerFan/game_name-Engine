using System.Collections.Generic;
using UnityEngine;

// =====================================================================
//  StationBoard: Anzeigetafel mit Zeigeruhr am Bahnsteig.
//
//  - Die Uhr zeigt die Spielzeit (SkyController.Hour) mit Stunden- und Minutenzeiger.
//  - Die Tafel listet die naechsten Ankuenfte an diesem Bahnhof (Uhrzeit in Spielzeit, Linie, Herkunft, Ware bzw. Personen)
//    laut Fahrplan (NpcLines). Ist ein Zug verspaetet, steht die Verspaetung in Minuten dahinter.
//    Darunter stehen die wartenden Fahrgaeste (Vorbereitung fuer Personenverkehr).
//  - Von beiden Seiten lesbar: Es ist immer nur die Seite sichtbar, die zur Kamera zeigt.
//
//  Ohne eigenes Modell baut sich die Tafel selbst aus einfachen Formen (Platzhalter). Das Objekt zeigt mit +X zur
//  Gleisseite. Wer ein eigenes Prefab will: Skript auf das Objekt legen und die Felder unten belegen.
// =====================================================================
public class StationBoard : MonoBehaviour
{
    [Tooltip("Nummer der Haltestelle (= Dorf-ID). Wird beim Aufbau gesetzt.")]
    public int stationId;
    public string stationName = "";

    [Tooltip("Wie viele Ankuenfte angezeigt werden.")]
    [Range(2, 8)] public int rows = 5;

    [Header("Teile (leer = Platzhalter wird gebaut)")]
    public GameObject frontRoot;      // alles, was nur von der +X-Seite zu sehen ist
    public GameObject backRoot;       // alles, was nur von der -X-Seite zu sehen ist
    public Transform frontHourHand, frontMinuteHand;
    public Transform backHourHand, backMinuteHand;
    public TextMesh frontText, backText;

    private Camera cam;
    private float nextRefresh;
    private readonly List<BoardEntry> entries = new List<BoardEntry>();
    private static Material textMaterial;

    // Baut eine Tafel mit Uhr aus einfachen Formen.
    public static GameObject Create(int stationId, string stationName)
    {
        GameObject root = new GameObject("StationBoard");
        StationBoard b = root.AddComponent<StationBoard>();
        b.stationId = stationId;
        b.stationName = stationName;
        b.BuildPlaceholder();
        return root;
    }

    private static Material Mat(Color c)
    {
        return TrackManager.MakeMaterial(c, 0.1f);
    }

    private GameObject Box(Transform parent, string name, Vector3 pos, Vector3 scale, Color color)
    {
        GameObject g = GameObject.CreatePrimitive(PrimitiveType.Cube);
        g.name = name;
        g.transform.SetParent(parent, false);
        g.transform.localPosition = pos;
        g.transform.localScale = scale;

        Collider col = g.GetComponent<Collider>();

        if (col != null)
            Destroy(col);

        g.GetComponent<Renderer>().sharedMaterial = Mat(color);
        return g;
    }

    private void BuildPlaceholder()
    {
        Color wood = new Color(0.30f, 0.22f, 0.15f);
        Color panel = new Color(0.10f, 0.13f, 0.18f);
        Color face = new Color(0.93f, 0.92f, 0.86f);
        Color dark = new Color(0.08f, 0.08f, 0.08f);

        // Zwei Pfosten und die Tafel dazwischen (Tafel liegt quer zur Gleisrichtung: Dicke in X, Breite in Z).
        Box(transform, "PostL", new Vector3(0f, 1.4f, -1.55f), new Vector3(0.14f, 2.8f, 0.14f), wood);
        Box(transform, "PostR", new Vector3(0f, 1.4f, 1.55f), new Vector3(0.14f, 2.8f, 0.14f), wood);
        Box(transform, "Panel", new Vector3(0f, 1.45f, 0f), new Vector3(0.12f, 1.15f, 3.1f), panel);

        // Uhr oben: Scheibe (zeigt nach +X und -X).
        GameObject disc = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        disc.name = "ClockFace";
        disc.transform.SetParent(transform, false);
        disc.transform.localPosition = new Vector3(0f, 2.85f, 0f);
        disc.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
        disc.transform.localScale = new Vector3(0.95f, 0.05f, 0.95f);
        Collider dc = disc.GetComponent<Collider>();

        if (dc != null)
            Destroy(dc);

        disc.GetComponent<Renderer>().sharedMaterial = Mat(face);

        // Jede Seite hat eigene Zeiger, Striche und Text (nur die sichtbare Seite ist aktiv).
        BuildSide(+1, out frontRoot, out frontHourHand, out frontMinuteHand, out frontText, dark);
        BuildSide(-1, out backRoot, out backHourHand, out backMinuteHand, out backText, dark);
    }

    private void BuildSide(int side, out GameObject sideRoot, out Transform hourHand, out Transform minuteHand, out TextMesh text, Color dark)
    {
        sideRoot = new GameObject(side > 0 ? "Front" : "Back");
        sideRoot.transform.SetParent(transform, false);

        float x = 0.065f * side;
        Vector3 clockCenter = new Vector3(x, 2.85f, 0f);

        // Zwoelf Striche auf dem Zifferblatt. In der Seitenebene gilt: Richtung "oben" = Y, "rechts" fuer den Betrachter = -Z*side.
        for (int i = 0; i < 12; i++)
        {
            float a = i * 30f * Mathf.Deg2Rad;
            float r = 0.38f;
            Vector3 p = clockCenter + new Vector3(0f, Mathf.Cos(a) * r, -side * Mathf.Sin(a) * r);
            bool big = i % 3 == 0;

            GameObject m = Box(sideRoot.transform, "Mark", p, new Vector3(0.02f, big ? 0.10f : 0.06f, 0.025f), dark);
            m.transform.localRotation = Quaternion.Euler(-side * i * 30f, 0f, 0f);
        }

        // Zeiger: Drehpunkt in der Mitte, der Zeiger ragt von dort nach oben.
        GameObject hp = new GameObject("HourPivot");
        hp.transform.SetParent(sideRoot.transform, false);
        hp.transform.localPosition = clockCenter;
        Box(hp.transform, "HourHand", new Vector3(0f, 0.12f, 0f), new Vector3(0.02f, 0.26f, 0.045f), dark);

        GameObject mp = new GameObject("MinutePivot");
        mp.transform.SetParent(sideRoot.transform, false);
        mp.transform.localPosition = clockCenter + new Vector3(side * 0.012f, 0f, 0f);
        Box(mp.transform, "MinuteHand", new Vector3(0f, 0.17f, 0f), new Vector3(0.015f, 0.38f, 0.03f), dark);

        hourHand = hp.transform;
        minuteHand = mp.transform;

        // Text auf der Tafel. Wie beim Dorfschild: Seite +X schaut nach +X (Drehung -90), Seite -X nach -X (+90).
        GameObject t = new GameObject("Text");
        t.transform.SetParent(sideRoot.transform, false);
        t.transform.localPosition = new Vector3(0.07f * side, 1.45f, 0f);
        t.transform.localRotation = Quaternion.Euler(0f, side > 0 ? -90f : 90f, 0f);

        text = t.AddComponent<TextMesh>();
        text.fontSize = 48;
        text.characterSize = 0.028f;
        text.anchor = TextAnchor.MiddleCenter;
        text.alignment = TextAlignment.Left;
        text.color = new Color(1f, 0.85f, 0.35f);
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.text = stationName;

        MeshRenderer mr = t.GetComponent<MeshRenderer>();

        if (mr != null && text.font != null)
        {
            // Eigene Kopie des Schrift-Materials mit Tiefentest, sonst schimmert die Rueckseite durch.
            if (textMaterial == null)
            {
                textMaterial = new Material(text.font.material);
                textMaterial.SetInt("unity_GUIZTestMode", (int)UnityEngine.Rendering.CompareFunction.LessEqual);
            }

            mr.sharedMaterial = textMaterial;
        }
    }

    private static Camera FindCamera()
    {
        Camera c = Camera.main;

        if (c != null)
            return c;

        VoxelWorld world = VoxelWorld.Instance;

        if (world != null && world.player != null)
            c = world.player.GetComponentInChildren<Camera>();

        if (c != null && c.isActiveAndEnabled)
            return c;

        Camera[] all = Camera.allCameras;
        return all.Length > 0 ? all[0] : null;
    }

    private void LateUpdate()
    {
        if (cam == null || !cam.isActiveAndEnabled)
            cam = FindCamera();

        // Welche Seite sieht man?
        bool frontSide = true;

        if (cam != null)
            frontSide = Vector3.Dot(cam.transform.position - transform.position, transform.right) >= 0f;

        if (frontRoot != null && frontRoot.activeSelf != frontSide) frontRoot.SetActive(frontSide);
        if (backRoot != null && backRoot.activeSelf == frontSide) backRoot.SetActive(!frontSide);

        // Zeiger: Die Zeit laeuft mit der Spieluhr.
        float hour = SkyController.Hour;
        float hourAngle = Mathf.Repeat(hour, 12f) * 30f;
        float minuteAngle = Mathf.Repeat(hour, 1f) * 360f;

        // Von der +X-Seite aus gesehen geht "im Uhrzeigersinn" mit negativem Drehwinkel um die X-Achse, von der -X-Seite mit positivem.
        if (frontHourHand != null) frontHourHand.localRotation = Quaternion.Euler(hourAngle, 0f, 0f);
        if (frontMinuteHand != null) frontMinuteHand.localRotation = Quaternion.Euler(minuteAngle, 0f, 0f);
        if (backHourHand != null) backHourHand.localRotation = Quaternion.Euler(-hourAngle, 0f, 0f);
        if (backMinuteHand != null) backMinuteHand.localRotation = Quaternion.Euler(-minuteAngle, 0f, 0f);

        // Tafeltext: nur aktualisieren, wenn jemand in der Naehe ist.
        if (Time.time < nextRefresh)
            return;

        nextRefresh = Time.time + 1.5f;

        if (cam == null || (cam.transform.position - transform.position).sqrMagnitude > 60f * 60f)
            return;

        string text = BuildText();

        if (frontText != null) frontText.text = text;
        if (backText != null) backText.text = text;
    }

    private static string Cut(string s, int max)
    {
        return s.Length <= max ? s : s.Substring(0, max);
    }

    private string BuildText()
    {
        System.Text.StringBuilder sb = new System.Text.StringBuilder();
        sb.Append(Loc.T("board.title", Cut(stationName, 18))).Append("\n");

        NpcLines.Upcoming(stationId, rows, entries);

        if (entries.Count == 0)
        {
            sb.Append("\n").Append(Loc.T("board.none"));
        }
        else
        {
            foreach (BoardEntry e in entries)
            {
                sb.Append(NpcLines.FormatHour(e.hour)).Append("  ").Append(Cut(e.text, 26));

                if (e.delayMinutes >= 2)
                    sb.Append("  +").Append(e.delayMinutes);

                sb.Append("\n");
            }
        }

        // Wartende Fahrgaeste (nur Doerfer): Vorbereitung fuer Personenverkehr.
        VillageSystem vs = VillageSystem.Instance;
        NpcStation st = NpcLines.FindStation(stationId);

        if (vs != null && st != null && st.plan != null)
        {
            VillageState state = vs.GetState(st.plan);
            sb.Append(Loc.T("board.passengers", Mathf.FloorToInt(state.passengers)));
        }

        return sb.ToString();
    }
}