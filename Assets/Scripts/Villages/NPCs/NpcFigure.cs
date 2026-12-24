using System.Collections.Generic;
using UnityEngine;

// =====================================================================
//  NpcFigure: Dorfbewohner, Lokfuehrer und Arbeiter als Figur mit Gelenken (realistische Proportionen, ca. 1,80 m).
//
//  Platzhalterkoerper (wenn du kein eigenes Modell hast): Becken, Rumpf, Hals, Kopf mit Nase und Muetze,
//  Arme (Schulter + Ellbogen), Beine (Huefte + Knie), Haende, Schuhe. Alle Gelenke sind eigene Objekte und werden bewegt:
//   - Gehen: Beine und Arme schwingen gegengleich, Knie beugen sich, der Koerper wippt leicht.
//   - Stehen: leichtes Atmen. Sitzen (Lokfuehrer): Oberschenkel waagerecht, Knie gebeugt, Arme nach vorn.
//   - Nur zur Arbeitszeit sichtbar sein (optional), zum Spieler umdrehen und gruessen, Name + Beruf anzeigen.
//
//  EIGENE PREFABS (optional, drei Wege):
//   1. Lege ein Prefab nach Assets/Resources/Npc/ :
//        "Default.prefab"  = fuer alle Figuren
//        "<Beruf>.prefab"  = nur fuer diesen Beruf, z. B. "miner", "driver", "villager", "baker", "smith", "priest" ...
//      (Beruf = letzter Teil des Schluessels npc.role.xxx). Der Berufsname hat Vorrang vor Default.
//   2. Oder haenge ein Prefab als Kind namens "Model" an das NpcFigure-Objekt.
//   3. Oder setze im Inspector "Model Prefab".
//  Das Prefab steht mit den FUESSEN auf Null (Ursprung = Fussposition), die Blickrichtung ist +Z.
//  Bewegung eines eigenen Prefabs:
//   - Mit einem Animator, der die Parameter "Speed" (Float, 0 = steht, 1 = geht) und/oder "Sitting" (Bool) hat:
//     diese werden gesetzt, der Animator macht den Rest.
//   - Ohne Animator: Hat das Prefab Unterobjekte mit diesen Namen (Gross-/Kleinschreibung egal), werden sie wie
//     beim Platzhalter bewegt:  ArmL, ArmR, ForearmL, ForearmR, LegL, LegR, ShinL, ShinR, Head
//     (Drehpunkt = Gelenk, die Teile hängen darunter; Ruhepose = Rotation 0, Gliedmassen zeigen nach unten).
//     Fehlt ein Name, wird dieser Teil einfach nicht bewegt. Ohne alles wippt das Modell nur leicht.
//  Collider im Prefab werden abgeschaltet (Figuren sind keine Hindernisse).
// =====================================================================
public class NpcFigure : MonoBehaviour
{
    [Header("Anzeige")]
    [Tooltip("So nah (Meter) siehst du Name und Beruf.")]
    public float nameDistance = 14f;

    [Tooltip("So nah (Meter) dreht sich die Figur zu dir und gruesst.")]
    public float greetDistance = 6f;

    [Header("Arbeitszeit")]
    [Tooltip("An: Die Figur ist nur zwischen Arbeitsbeginn und -ende (Spielstunden) zu sehen.")]
    public bool workHoursOnly = false;
    [Range(0f, 24f)] public float workStart = 6f;
    [Range(0f, 24f)] public float workEnd = 19f;

    [Header("Verhalten")]
    [Tooltip("An: Dreht sich zum Spieler, wenn er nahe kommt (nicht beim Sitzen).")]
    public bool faceGuests = true;

    [Tooltip("An: Sitzende Haltung (Lokfuehrer). Der Ursprung der Figur ist dann die Sitzflaeche.")]
    public bool seated = false;

    [Tooltip("Sitzend: So viel (Meter) wird die Figur abgesenkt, damit das Becken auf der Sitzflaeche ruht.")]
    public float sitDrop = 0.82f;

    [Header("Eigenes Modell (optional)")]
    [Tooltip("Eigenes Prefab fuer diese Figur (sonst Resources/Npc/<Beruf> oder Resources/Npc/Default, sonst Platzhalter).")]
    public GameObject modelPrefab;

    [Header("Bewegung")]
    [Tooltip("Schrittfrequenz beim Gehen (Schwingungen pro Sekunde x 2*Pi).")]
    public float stepSpeed = 7f;

    [Tooltip("Schwung der Beine in Grad.")]
    public float legSwing = 32f;

    [Tooltip("Schwung der Arme in Grad.")]
    public float armSwing = 28f;

    // Von aussen gesetzt (z. B. vom Tagesablauf der Dorfbewohner)
    [HideInInspector] public bool walking;   // An: Gehbewegung (Wippen)
    [HideInInspector] public string personName = "";
    [HideInInspector] public string roleKey = "";

    private Transform visual;
    private Quaternion restRotation;
    private Vector3 visualBase;
    private Vector3 visualBaseStanding;
    private float phase;
    private float nextWorkCheck;
    private string greetKey = "npc.greet.1";
    private bool onDuty = true;
    private bool restSet;

    // Gelenke (koennen null sein, wenn ein eigenes Prefab sie nicht hat)
    private Transform jHead, jArmL, jArmR, jForeL, jForeR, jLegL, jLegR, jShinL, jShinR;
    private Animator animator;
    private bool hasSpeedParam, hasSittingParam;
    private float walkPhase;
    private float walkBlend;

    private static readonly Dictionary<string, GameObject> modelCache = new Dictionary<string, GameObject>();

    private readonly List<Material> materials = new List<Material>();

    private static readonly string[] FirstNames =
    {
        "Hans", "Karl", "Otto", "Emil", "Fritz", "Walter", "Heinrich", "Anton", "Ludwig", "Max",
        "Paul", "Georg", "Werner", "Egon", "Bruno", "Gustav", "Albert", "Hugo", "Franz", "Josef",
        "Greta", "Berta", "Clara", "Frieda", "Lotte", "Martha", "Erna", "Hilde", "Ida", "Anna"
    };

    // Ein Name, der aus einer Zahl immer gleich entsteht (gleiches Dorf = gleiche Leute).
    public static string NameFor(int seed)
    {
        int i = (int)((uint)(seed * 2654435761u) % (uint)FirstNames.Length);
        return FirstNames[i];
    }

    // Erzeugt eine Figur. localPosition = Fussposition relativ zum Elternobjekt.
    public static NpcFigure Create(Transform parent, Vector3 localPosition, float localYaw,
                                   string name, string roleKey, Color shirt, Color cap, bool seated, bool workHoursOnly)
    {
        GameObject go = new GameObject("NPC_" + name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPosition;
        go.transform.localRotation = Quaternion.Euler(0f, localYaw, 0f);

        NpcFigure f = go.AddComponent<NpcFigure>();
        f.personName = name;
        f.roleKey = roleKey;
        f.seated = seated;
        f.workHoursOnly = workHoursOnly;
        f.faceGuests = !seated;
        f.modelPrefab = LoadModel(roleKey);
        f.BuildBody(shirt, cap);

        return f;
    }

    // Erzeugt eine Spielerfigur (ohne Namensschild, dreht sich nicht zu Gaesten; Bewegung wird von aussen gesetzt:
    // walking, seated, stepSpeed). Ein eigenes Prefab kommt aus Resources/Npc/player.prefab (sonst Default, sonst Platzhalter).
    // legsOnly = true: Das ist die eigene Figur in der Ich-Perspektive. Sichtbar sind nur die Beine (zum Herunterschauen),
    // alles andere wirft nur Schatten.
    public static NpcFigure CreateAvatar(Transform parent, Color shirt, Color cap, bool legsOnly)
    {
        NpcFigure f = Create(parent, Vector3.zero, 0f, "", "npc.role.player", shirt, cap, false, false);
        f.gameObject.name = "Avatar";
        f.faceGuests = false;

        if (legsOnly)
            f.ShowLegsOnly();

        return f;
    }

    // Setzt oder loest die Sitzhaltung zur Laufzeit (z. B. Spieler auf einem Waggonsitz).
    // Der Ursprung der Figur ist dann die Sitzflaeche.
    public void SetSeated(bool value)
    {
        if (seated == value)
            return;

        seated = value;

        if (visual != null)
        {
            visualBase = visualBaseStanding + (value ? Vector3.down * sitDrop : Vector3.zero);
            visual.localPosition = visualBase;
        }
    }

    // Nur die Beine sichtbar, der Rest wirft weiterhin Schatten (eigene Figur in der Ich-Perspektive).
    public void ShowLegsOnly()
    {
        if (visual == null)
            return;

        foreach (Renderer r in visual.GetComponentsInChildren<Renderer>(true))
        {
            bool keep = (jLegL != null && r.transform.IsChildOf(jLegL)) || (jLegR != null && r.transform.IsChildOf(jLegR));
            r.shadowCastingMode = keep ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly;
        }
    }

    private Material Mat(Color color)
    {
        Material m = TrackManager.MakeMaterial(color, 0f);
        materials.Add(m);
        return m;
    }

    // Sucht ein eigenes Prefab in Resources/Npc (erst nach Beruf, dann "Default"). Ergebnis wird gemerkt.
    private static GameObject LoadModel(string roleKey)
    {
        string job = "";

        if (!string.IsNullOrEmpty(roleKey))
        {
            int dot = roleKey.LastIndexOf('.');
            job = dot >= 0 ? roleKey.Substring(dot + 1) : roleKey;
        }

        string[] names = { job, "Default" };

        foreach (string n in names)
        {
            if (string.IsNullOrEmpty(n))
                continue;

            GameObject g;

            if (!modelCache.TryGetValue(n, out g))
            {
                g = Resources.Load<GameObject>("Npc/" + n);
                modelCache[n] = g;
            }

            if (g != null)
                return g;
        }

        return null;
    }

    // Ein Teil des Platzhalterkoerpers. size = Ausdehnung in Metern (Zylinder: Durchmesser x Hoehe x Durchmesser).
    private GameObject Piece(Transform parent, string n, PrimitiveType type, Vector3 pos, Vector3 size, Material m)
    {
        GameObject g = GameObject.CreatePrimitive(type);
        g.name = n;
        g.transform.SetParent(parent, false);
        g.transform.localPosition = pos;

        // Unity-Zylinder sind 2 m hoch, alles andere 1 m.
        g.transform.localScale = type == PrimitiveType.Cylinder ? new Vector3(size.x, size.y * 0.5f, size.z) : size;
        g.GetComponent<Renderer>().sharedMaterial = m;
        Destroy(g.GetComponent<Collider>());   // Figuren sind nur Optik (kein Hindernis, keine Physik)
        return g;
    }

    // Ein leeres Gelenkobjekt (Drehpunkt).
    private static Transform Joint(Transform parent, string n, Vector3 pos)
    {
        GameObject g = new GameObject(n);
        g.transform.SetParent(parent, false);
        g.transform.localPosition = pos;
        return g.transform;
    }

    private void BuildBody(Color shirt, Color cap)
    {
        Transform model = transform.Find("Model");

        GameObject v = new GameObject("Visual");
        v.transform.SetParent(transform, false);
        visual = v.transform;

        if (model == null && modelPrefab != null)
        {
            GameObject inst = Instantiate(modelPrefab);
            inst.name = "Model";
            model = inst.transform;
        }

        if (model != null)
        {
            // Eigenes Modell: einhaengen, Collider aus, Gelenke und Animator suchen.
            model.SetParent(visual, false);
            model.localPosition = Vector3.zero;
            model.localRotation = Quaternion.identity;

            foreach (Collider c in model.GetComponentsInChildren<Collider>(true))
                c.enabled = false;

            FindJoints(model);
            SetupAnimator(model);
        }
        else
        {
            BuildProcedural(shirt, cap);
        }

        // Sitzend: absenken (der Ursprung ist die Sitzflaeche, das Becken liegt ca. 0,10 m darueber).
        if (seated)
            visual.localPosition = new Vector3(0f, -sitDrop, 0f);

        visualBase = visual.localPosition;
        visualBaseStanding = seated ? visualBase + Vector3.up * sitDrop : visualBase;
        phase = Random.value * 6.28f;
    }

    // Der Platzhalter: realistische Proportionen (Fuesse bei 0, Kopfoberkante ca. 1,84 m).
    private void BuildProcedural(Color shirt, Color cap)
    {
        Material skin = Mat(new Color(0.85f, 0.68f, 0.55f));
        Material cloth = Mat(shirt);
        Material trousers = Mat(new Color(0.22f, 0.24f, 0.30f));
        Material shoes = Mat(new Color(0.12f, 0.10f, 0.09f));
        Material hat = Mat(cap);

        Transform root = visual;

        // Rumpf
        Piece(root, "Pelvis", PrimitiveType.Cube, new Vector3(0f, 0.97f, 0f), new Vector3(0.32f, 0.20f, 0.20f), trousers);
        Piece(root, "Torso", PrimitiveType.Cube, new Vector3(0f, 1.32f, 0f), new Vector3(0.36f, 0.50f, 0.20f), cloth);
        Piece(root, "Neck", PrimitiveType.Cylinder, new Vector3(0f, 1.60f, 0f), new Vector3(0.10f, 0.08f, 0.10f), skin);

        // Kopf (Drehpunkt = Hals)
        jHead = Joint(root, "Head", new Vector3(0f, 1.58f, 0f));
        Piece(jHead, "Skull", PrimitiveType.Sphere, new Vector3(0f, 0.14f, 0f), new Vector3(0.20f, 0.24f, 0.22f), skin);
        Piece(jHead, "Nose", PrimitiveType.Cube, new Vector3(0f, 0.12f, 0.115f), new Vector3(0.04f, 0.05f, 0.05f), skin);
        Piece(jHead, "CapBrim", PrimitiveType.Cylinder, new Vector3(0f, 0.215f, 0f), new Vector3(0.25f, 0.015f, 0.25f), hat);
        Piece(jHead, "CapTop", PrimitiveType.Cylinder, new Vector3(0f, 0.245f, 0f), new Vector3(0.21f, 0.05f, 0.21f), hat);

        // Beine: Hueftgelenk bei 0,90 m, Knie bei 0,50 m
        for (int side = 0; side < 2; side++)
        {
            float x = side == 0 ? -0.09f : 0.09f;
            string tag = side == 0 ? "L" : "R";

            Transform leg = Joint(root, "Leg" + tag, new Vector3(x, 0.90f, 0f));
            Piece(leg, "Thigh", PrimitiveType.Cube, new Vector3(0f, -0.20f, 0f), new Vector3(0.15f, 0.42f, 0.15f), trousers);

            Transform shin = Joint(leg, "Shin" + tag, new Vector3(0f, -0.40f, 0f));
            Piece(shin, "Calf", PrimitiveType.Cube, new Vector3(0f, -0.21f, 0f), new Vector3(0.12f, 0.44f, 0.12f), trousers);
            Piece(shin, "Shoe", PrimitiveType.Cube, new Vector3(0f, -0.46f, 0.06f), new Vector3(0.10f, 0.08f, 0.26f), shoes);

            if (side == 0) { jLegL = leg; jShinL = shin; }
            else { jLegR = leg; jShinR = shin; }
        }

        // Arme: Schulter bei 1,52 m, Ellbogen 0,30 m darunter
        for (int side = 0; side < 2; side++)
        {
            float x = side == 0 ? -0.23f : 0.23f;
            string tag = side == 0 ? "L" : "R";

            Transform arm = Joint(root, "Arm" + tag, new Vector3(x, 1.52f, 0f));
            Piece(arm, "UpperArm", PrimitiveType.Cube, new Vector3(0f, -0.15f, 0f), new Vector3(0.10f, 0.31f, 0.10f), cloth);

            Transform fore = Joint(arm, "Forearm" + tag, new Vector3(0f, -0.30f, 0f));
            Piece(fore, "Lower", PrimitiveType.Cube, new Vector3(0f, -0.14f, 0f), new Vector3(0.09f, 0.28f, 0.09f), skin);
            Piece(fore, "Hand", PrimitiveType.Cube, new Vector3(0f, -0.33f, 0f), new Vector3(0.08f, 0.10f, 0.04f), skin);

            if (side == 0) { jArmL = arm; jForeL = fore; }
            else { jArmR = arm; jForeR = fore; }
        }
    }

    // Sucht in einem eigenen Modell die Gelenke nach Namen (Gross-/Kleinschreibung egal).
    private void FindJoints(Transform model)
    {
        foreach (Transform t in model.GetComponentsInChildren<Transform>(true))
        {
            switch (t.name.ToLowerInvariant())
            {
                case "head": jHead = t; break;
                case "arml": jArmL = t; break;
                case "armr": jArmR = t; break;
                case "forearml": jForeL = t; break;
                case "forearmr": jForeR = t; break;
                case "legl": jLegL = t; break;
                case "legr": jLegR = t; break;
                case "shinl": jShinL = t; break;
                case "shinr": jShinR = t; break;
            }
        }
    }

    // Hat das Modell einen Animator mit "Speed"/"Sitting"? Dann macht der Animator die Bewegung.
    private void SetupAnimator(Transform model)
    {
        animator = model.GetComponentInChildren<Animator>();

        if (animator == null)
            return;

        foreach (AnimatorControllerParameter p in animator.parameters)
        {
            if (p.name == "Speed" && p.type == AnimatorControllerParameterType.Float)
                hasSpeedParam = true;
            else if (p.name == "Sitting" && p.type == AnimatorControllerParameterType.Bool)
                hasSittingParam = true;
        }

        // Ohne passende Parameter ist der Animator nutzlos: dann bewegen wir die Gelenke selbst.
        if (!hasSpeedParam && !hasSittingParam)
            animator = null;
    }

    private static void SetPose(Transform t, float xDegrees)
    {
        if (t != null)
            t.localRotation = Quaternion.Euler(xDegrees, 0f, 0f);
    }

    // Gehen/Sitzen/Stehen an den Gelenken. Winkel um die X-Achse: negativ = nach vorn schwingen.
    private void AnimateJoints()
    {
        float target = walking ? 1f : 0f;
        walkBlend = Mathf.MoveTowards(walkBlend, target, Time.deltaTime * 5f);

        if (walkBlend > 0.001f)
            walkPhase += Time.deltaTime * stepSpeed * walkBlend;

        float s = Mathf.Sin(walkPhase);
        float w = walkBlend;

        if (seated)
        {
            // Oberschenkel waagerecht nach vorn, Unterschenkel hängen herunter, Arme leicht vor dem Koerper.
            SetPose(jLegL, -90f);
            SetPose(jLegR, -90f);
            SetPose(jShinL, 90f);
            SetPose(jShinR, 90f);
            SetPose(jArmL, -35f);
            SetPose(jArmR, -35f);
            SetPose(jForeL, -55f);
            SetPose(jForeR, -55f);
            return;
        }

        // Beine: gegengleich; das nach vorn schwingende Bein beugt das Knie.
        SetPose(jLegL, -s * legSwing * w);
        SetPose(jLegR, s * legSwing * w);
        SetPose(jShinL, Mathf.Max(0f, Mathf.Sin(walkPhase + 1.2f)) * 38f * w);
        SetPose(jShinR, Mathf.Max(0f, Mathf.Sin(walkPhase + 1.2f + Mathf.PI)) * 38f * w);

        // Arme: gegengleich zu den Beinen, Ellbogen leicht gebeugt.
        float breath = Mathf.Sin(Time.time * 1.4f + phase) * 1.2f * (1f - w);
        SetPose(jArmL, s * armSwing * w + breath);
        SetPose(jArmR, -s * armSwing * w - breath);
        SetPose(jForeL, -8f - 14f * w * Mathf.Max(0f, s));
        SetPose(jForeR, -8f - 14f * w * Mathf.Max(0f, -s));
    }

    // Figur ein-/ausblenden (z. B. wenn sie im Haus ist).
    public void SetVisible(bool visible)
    {
        if (visual == null || onDuty == visible)
            return;

        onDuty = visible;
        visual.gameObject.SetActive(visible);
    }

    // Blickrichtung (Weltrichtung in Grad), in die die Figur im Stehen schaut, wenn kein Gast in der Naehe ist.
    public void SetRestYaw(float worldYaw)
    {
        Quaternion world = Quaternion.Euler(0f, worldYaw, 0f);
        restRotation = transform.parent != null ? Quaternion.Inverse(transform.parent.rotation) * world : world;
        restSet = true;
    }

    private void Start()
    {
        if (!restSet)
            restRotation = transform.localRotation;

        // Eine von drei Begruessungen (fest pro Figur).
        greetKey = "npc.greet." + (1 + Mathf.Abs(personName.GetHashCode()) % 3);
    }

    private void OnDestroy()
    {
        foreach (Material m in materials)
        {
            if (m != null)
                Destroy(m);
        }
    }

    private void Update()
    {
        if (visual == null)
            return;

        // Arbeitszeit pruefen (nicht jedes Bild).
        if (workHoursOnly && Time.time >= nextWorkCheck)
        {
            nextWorkCheck = Time.time + 2f;

            float h = SkyController.Hour;
            bool on = workStart <= workEnd ? (h >= workStart && h < workEnd) : (h >= workStart || h < workEnd);

            if (on != onDuty)
            {
                onDuty = on;
                visual.gameObject.SetActive(on);
            }
        }

        if (!onDuty)
            return;

        // Bewegung: Animator des eigenen Modells ODER Gelenke (Platzhalter / benannte Gelenke).
        if (animator != null)
        {
            if (hasSpeedParam)
                animator.SetFloat("Speed", walking ? 1f : 0f);

            if (hasSittingParam)
                animator.SetBool("Sitting", seated);
        }
        else
        {
            AnimateJoints();
        }

        // Koerper wippt beim Gehen leicht auf und ab, im Stehen atmet er (nur Millimeter).
        if (walking && !seated)
            visual.localPosition = visualBase + new Vector3(0f, Mathf.Abs(Mathf.Sin(walkPhase)) * 0.035f, 0f);
        else
            visual.localPosition = visualBase + new Vector3(0f, Mathf.Sin(Time.time * 1.4f + phase) * 0.006f, 0f);

        // Zum Gast umdrehen.
        if (faceGuests)
        {
            Camera cam = Camera.main;
            Quaternion target = restRotation;

            if (cam != null)
            {
                Vector3 to = cam.transform.position - transform.position;
                to.y = 0f;

                if (to.sqrMagnitude < greetDistance * greetDistance && to.sqrMagnitude > 0.01f)
                {
                    Quaternion look = Quaternion.LookRotation(to, Vector3.up);
                    target = transform.parent != null ? Quaternion.Inverse(transform.parent.rotation) * look : look;
                }
            }

            transform.localRotation = Quaternion.Slerp(transform.localRotation, target, 1f - Mathf.Exp(-4f * Time.deltaTime));
        }
    }

    private void OnGUI()
    {
        if (!onDuty || visual == null || string.IsNullOrEmpty(personName))
            return;

        Camera cam = Camera.main;

        if (cam == null)
            return;

        Vector3 head = transform.position + Vector3.up * (seated ? 2.1f - sitDrop : 2.1f);
        float sq = (head - cam.transform.position).sqrMagnitude;

        if (sq > nameDistance * nameDistance)
            return;

        Vector3 screen = cam.WorldToScreenPoint(head);

        if (screen.z <= 0f)
            return;

        string label = string.IsNullOrEmpty(roleKey) ? personName : personName + " (" + Loc.T(roleKey) + ")";
        GameSettings.DrawBoxAbove(screen, label);

        // Gruss, wenn man nahe ist.
        if (!seated && sq < greetDistance * greetDistance)
        {
            Vector3 up = cam.WorldToScreenPoint(head + Vector3.up * 0.45f);
            GameSettings.DrawBoxAbove(up, Loc.T(greetKey));
        }
    }
}