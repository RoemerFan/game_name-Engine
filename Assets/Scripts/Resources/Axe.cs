using UnityEngine;

// =====================================================================
//  Axe: eine Axt zum Baeumefaellen.
//
//  BENUTZEN IM SPIEL:
//   - Aufheben wie jeden Gegenstand (E). In der Hand: Linksklick = Hieb. Trifft der Hieb einen Baum
//     (VegetationSystem / FellableTree) in Reichweite, bekommt er Schaden. Ist er "durch", faellt er um,
//     ein Stumpf bleibt, und es entstehen Holzstaemme (WoodLog) zum Aufheben.
//   - Waehrend man die Axt haelt, graebt die blosse Hand nicht.
//
//  EINRICHTEN:
//   - Leeres Objekt mit diesem Skript genuegt: Rigidbody, Collider und ein einfaches Platzhalter-Modell
//     (Stiel und Kopf) baut die Axt selbst. Eigenes Modell: als Kind-Objekte ins Prefab, den schwingenden Teil
//     unter "Swing Pivot" (Ursprung = Drehpunkt am Griff, vorne = +Z). Fuer Speichern/Mehrspieler wie
//     bei anderen Gegenstaenden "SavedItem" aufs Prefab und in "Item Prefabs" am SaveSystem eintragen.
//   - Halten: Felder "Hold ..." (von CollectibleCoal) stellen die Lage in der Hand ein.
// =====================================================================
public class Axe : CollectibleCoal
{
    [Header("Wirkung")]
    [Tooltip("Schaden pro Treffer auf Baeume (ein Baum hat standardmaessig 100 Trefferpunkte).")]
    public float damage = 25f;

    [Tooltip("Reichweite in Metern.")]
    public float reach = 2.6f;

    [Header("Schwung")]
    [Tooltip("Dauer eines Hiebs in Sekunden.")]
    [Min(0.15f)] public float swingSeconds = 0.55f;

    [Tooltip("Pause nach einem Hieb in Sekunden.")]
    public float cooldown = 0.15f;

    [Tooltip("Der schwingende Teil (leer = Platzhalter-Modell bringt eins mit).")]
    public Transform swingPivot;

    public Vector3 swingAxis = Vector3.right;
    public float raiseAngle = 70f;
    public float strikeAngle = 35f;

    [Header("Aussehen (Platzhalter)")]
    public bool buildFallbackModel = true;
    public float handleLength = 0.75f;
    public Color handleColor = new Color(0.45f, 0.3f, 0.17f);
    public Color headColor = new Color(0.55f, 0.57f, 0.6f);
    public float massKg = 1.8f;

    private float swingT = -1f;      // -1 = kein Hieb
    private bool hitDone;
    private float nextSwing;
    private Quaternion pivotBase = Quaternion.identity;
    private bool pivotReady;

    private const float HitAt = 0.7f;   // Zeitpunkt des Treffers im Hieb (0..1)

    public override bool UsesPrimary { get { return true; } }

    private void Awake()
    {
        if (GetComponent<Rigidbody>() == null)
        {
            Rigidbody rb = gameObject.AddComponent<Rigidbody>();
            rb.mass = Mathf.Max(0.2f, massKg);
        }

        if (swingPivot == null && GetComponentInChildren<Renderer>(true) == null && buildFallbackModel)
            BuildModel();

        bool hasCollider = false;
        foreach (Collider c in GetComponentsInChildren<Collider>(true))
            if (!c.isTrigger) hasCollider = true;

        if (!hasCollider)
        {
            CapsuleCollider cap = gameObject.AddComponent<CapsuleCollider>();
            cap.direction = 2;
            cap.radius = 0.05f;
            cap.height = handleLength;
            cap.center = new Vector3(0f, 0f, handleLength * 0.5f);
        }

        if (holdOffset == Vector3.zero && holdEuler == Vector3.zero)
            holdOffset = new Vector3(0.25f, -0.28f, 0.3f);
    }

    private void BuildModel()
    {
        GameObject pivot = new GameObject("SwingPivot");
        pivot.transform.SetParent(transform, false);
        swingPivot = pivot.transform;

        // Stiel entlang +Z (Zylinder ist 2 m hoch, daher halbe Laenge als Skalierung)
        GameObject handle = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        handle.name = "Stiel";
        Destroy(handle.GetComponent<Collider>());
        handle.transform.SetParent(swingPivot, false);
        handle.transform.localPosition = new Vector3(0f, 0f, handleLength * 0.5f);
        handle.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        handle.transform.localScale = new Vector3(0.04f, handleLength * 0.5f, 0.04f);
        handle.GetComponent<Renderer>().sharedMaterial = TrackManager.MakeMaterial(handleColor, 0.05f);

        // Kopf: flacher Block am vorderen Ende, Schneide zeigt nach vorn
        GameObject head = GameObject.CreatePrimitive(PrimitiveType.Cube);
        head.name = "Kopf";
        Destroy(head.GetComponent<Collider>());
        head.transform.SetParent(swingPivot, false);
        head.transform.localPosition = new Vector3(0f, 0.04f, handleLength - 0.05f);
        head.transform.localScale = new Vector3(0.035f, 0.16f, 0.14f);
        head.GetComponent<Renderer>().sharedMaterial = TrackManager.MakeMaterial(headColor, 0.5f);
    }

    private void Update()
    {
        bool mine = CoalPickup.LocalHeldItem == this;

        if (mine && swingT < 0f && Time.time >= nextSwing &&
            !BuildingSystem.IsBuildingActive &&
            Cursor.lockState == CursorLockMode.Locked &&
            GameInput.Pressed(GameAction.Primary))
        {
            swingT = 0f;
            hitDone = false;
        }

        // Wurde die Axt mitten im Hieb abgelegt: Hieb abbrechen.
        if (!mine && swingT >= 0f)
        {
            swingT = -1f;
            nextSwing = Time.time + cooldown;
        }

        if (swingT >= 0f)
        {
            swingT += Time.deltaTime / swingSeconds;

            if (!hitDone && swingT >= HitAt)
            {
                hitDone = true;
                Hit();
            }

            if (swingT >= 1f)
            {
                swingT = -1f;
                nextSwing = Time.time + cooldown;
            }
        }

        AnimatePivot();
    }

    private void AnimatePivot()
    {
        if (swingPivot == null)
            return;

        if (!pivotReady)
        {
            pivotBase = swingPivot.localRotation;
            pivotReady = true;
        }

        float angle = 0f;

        if (swingT >= 0f)
        {
            float t = swingT;

            if (t < 0.5f)
                angle = Mathf.Lerp(0f, -raiseAngle, Mathf.SmoothStep(0f, 1f, t / 0.5f));      // ausholen
            else if (t < HitAt)
                angle = Mathf.Lerp(-raiseAngle, strikeAngle, (t - 0.5f) / (HitAt - 0.5f));    // zuschlagen
            else
                angle = Mathf.Lerp(strikeAngle, 0f, Mathf.SmoothStep(0f, 1f, (t - HitAt) / (1f - HitAt)));  // zurueck
        }

        Vector3 axis = swingAxis.sqrMagnitude > 0.0001f ? swingAxis.normalized : Vector3.right;
        swingPivot.localRotation = pivotBase * Quaternion.AngleAxis(angle, axis);
    }

    // Der Treffer: Strahl aus der Kamera, naechstes Ding, das nicht die Axt selbst ist.
    private void Hit()
    {
        Camera cam = Camera.main;
        if (cam == null)
            return;

        Transform ct = cam.transform;
        RaycastHit[] hits = Physics.RaycastAll(ct.position, ct.forward, reach, ~0, QueryTriggerInteraction.Ignore);

        float best = float.MaxValue;
        RaycastHit bestHit = default(RaycastHit);
        bool found = false;

        for (int i = 0; i < hits.Length; i++)
        {
            if (hits[i].collider.transform.IsChildOf(transform))
                continue;

            if (hits[i].distance < best)
            {
                best = hits[i].distance;
                bestHit = hits[i];
                found = true;
            }
        }

        if (!found)
            return;

        FellableTree tree = bestHit.collider.GetComponentInParent<FellableTree>();

        if (tree != null)
        {
            Vector3 dir = ct.forward;
            dir.y = 0f;
            tree.ApplyDamage(damage, dir);
        }
    }
}