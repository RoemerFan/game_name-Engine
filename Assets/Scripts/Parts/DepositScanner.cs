using System.Collections.Generic;
using UnityEngine;

// =====================================================================
//  DepositScanner: Suchgeraet fuer Vorkommen (hauptsaechlich zum TESTEN).
//
//  BENUTZEN IM SPIEL:
//   - Aufheben (E), in die Hand nehmen (oder mit Z in die zweite Hand).
//   - Linksklick (bzw. V in der zweiten Hand): Art wechseln: Alle -> Kohle -> Eisen -> Alle ...
//   - Am Bildschirmrand erscheint: Art, Entfernung, Richtung (Pfeil relativ zum Blick),
//     Hoehenunterschied, Restmenge und ob das Vorkommen an der Oberflaeche liegt.
//   - Es zeigt das NAECHSTE Vorkommen im Suchradius, auch wenn es noch nicht geladen ist.
//
//  EINRICHTEN:
//   Leeres Objekt mit diesem Skript. Rigidbody, Collider und ein kleines Platzhalter-Modell ergaenzt es selbst.
//   Mit dem ItemGenerator (Dropdown) oder dem SaveSystem (Item Prefabs) wie andere Gegenstaende nutzen.
// =====================================================================
public class DepositScanner : CollectibleCoal
{
    [Header("Suche")]
    [Tooltip("Suchradius in Metern.")]
    [Min(10f)] public float searchRadius = 3000f;

    [Tooltip("Wie oft neu gesucht wird (Sekunden).")]
    [Min(0.05f)] public float refreshSeconds = 0.5f;

    [Header("Aussehen (Platzhalter)")]
    public bool buildFallbackModel = true;
    public Color bodyColor = new Color(0.2f, 0.45f, 0.25f);
    public float massKg = 0.5f;

    // 0 = alle, 1 = Kohle, 2 = Eisen.
    private int mode;
    private float timer;
    private bool found;
    private Deposit nearest;

    public override bool UsesPrimary { get { return true; } }
    public override bool OffHandCapable { get { return true; } }

    private void Awake()
    {
        if (GetComponent<Rigidbody>() == null)
            gameObject.AddComponent<Rigidbody>().mass = massKg;

        bool hasCollider = false;

        foreach (Collider c in GetComponentsInChildren<Collider>(true))
        {
            if (!c.isTrigger)
                hasCollider = true;
        }

        if (!hasCollider)
        {
            BoxCollider box = gameObject.AddComponent<BoxCollider>();
            box.size = new Vector3(0.09f, 0.03f, 0.15f);
        }

        if (buildFallbackModel && GetComponentInChildren<Renderer>(true) == null)
        {
            Shader shader = Shader.Find("Standard");

            if (shader == null)
                shader = Shader.Find("Diffuse");

            GameObject body = GameObject.CreatePrimitive(PrimitiveType.Cube);
            body.name = "Geraet";
            Destroy(body.GetComponent<Collider>());
            body.transform.SetParent(transform, false);
            body.transform.localScale = new Vector3(0.09f, 0.03f, 0.15f);
            Renderer r = body.GetComponent<Renderer>();
            r.sharedMaterial = new Material(shader);
            r.sharedMaterial.color = bodyColor;
        }

        if (holdOffset == Vector3.zero && holdEuler == Vector3.zero)
            holdOffset = new Vector3(0.22f, -0.22f, 0.4f);
    }

    private bool IsHeld
    {
        get { return CoalPickup.LocalHeldItem == this || CoalPickup.OffHandItem == this; }
    }

    private void Update()
    {
        if (!IsHeld)
            return;

        // Hauptiand: Linksklick wechselt die Art (Zweite Hand: Taste V, siehe unten).
        bool inMain = CoalPickup.LocalHeldItem == this;

        if (inMain && Input.GetMouseButtonDown(0) && Cursor.lockState == CursorLockMode.Locked)
            CycleMode();

        if (!inMain && GameInput.Pressed(GameAction.OffHandUse, KeyCode.V))
            CycleMode();

        timer -= Time.deltaTime;

        if (timer <= 0f)
        {
            timer = refreshSeconds;
            Search();
        }
    }

    private void CycleMode()
    {
        mode = (mode + 1) % 3;
        timer = 0f;
    }

    private void Search()
    {
        found = false;
        VoxelWorld world = VoxelWorld.Instance;

        if (world == null)
            return;

        BlockType? filter = null;

        if (mode == 1)
            filter = BlockType.Coal;
        else if (mode == 2)
            filter = BlockType.Iron;

        List<Deposit> list = world.FindDeposits(transform.position, searchRadius, filter);

        if (list.Count > 0)
        {
            nearest = list[0];
            found = true;
        }
    }

    // Pfeil (8 Richtungen) relativ zur Blickrichtung.
    private static string Arrow(float relativeAngle)
    {
        string[] arrows = { "^", "^>", ">", "v>", "v", "<v", "<", "<^" };
        int index = Mathf.RoundToInt(Mathf.Repeat(relativeAngle, 360f) / 45f) % 8;
        return arrows[index];
    }

    private void OnGUI()
    {
        if (!IsHeld || Event.current.type != EventType.Repaint)
            return;

        string modeText = Loc.T(mode == 0 ? "scanner.mode.all" : (mode == 1 ? "scanner.mode.coal" : "scanner.mode.iron"));
        string text = Loc.T("scanner.title", modeText);

        if (!found)
            text += "\n" + Loc.T("scanner.none", searchRadius.ToString("F0"));
        else
        {
            Vector3 from = transform.position;
            Vector3 flat = new Vector3(nearest.center.x - from.x, 0f, nearest.center.z - from.z);
            Camera cam = Camera.main;
            float rel = 0f;

            if (cam != null)
            {
                Vector3 fwd = cam.transform.forward;
                fwd.y = 0f;
                rel = Vector3.SignedAngle(fwd, flat, Vector3.up);
            }

            float dy = nearest.center.y - from.y;
            text += "\n" + Loc.T("scanner.found", nearest.typeName, flat.magnitude.ToString("F0"), Arrow(rel));
            text += "\n" + Loc.T("scanner.detail",
                (dy >= 0 ? "+" : "") + dy.ToString("F0"),
                nearest.remainingM3.ToString("F0"),
                Loc.T(nearest.outcrops ? "scanner.surface" : "scanner.hidden"));
        }

        GUIStyle style = new GUIStyle(GUI.skin.box);
        style.fontSize = 16;
        style.alignment = TextAnchor.UpperLeft;
        style.normal.textColor = Color.white;
        GUI.Box(new Rect(20f, Screen.height * 0.5f - 40f, 330f, 90f), text, style);
    }
}