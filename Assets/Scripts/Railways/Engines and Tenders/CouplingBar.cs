using UnityEngine;

// =====================================================================
//  CouplingBar: die KUPPELSTANGE zwischen zwei gekuppelten Fahrzeugen.
//
//  Die Stange erscheint nur, solange die beiden Enden gekuppelt sind, und verschwindet beim Abkuppeln.
//  Sie liegt auf den beiden Kupplungsstiften (Mitte des Kupplungs-Griffs bzw. das Feld "Pin").
//
//  Bewegung (reine Optik):
//   - Die Stange hat an beiden Enden ein LANGLOCH. Sie dreht sich mit, wenn die Fahrzeuge in der Kurve einen
//     Winkel zueinander haben (sie zeigt immer vom einen Stift zum anderen).
//   - Der Abstand der Stifte schwankt (Puffer, Ziehen, Schieben). Die Stange gleitet dann in den Langloechern:
//     Wird der Abstand groesser, liegen die Stifte am jeweils inneren Ende der Loecher, wird er kleiner, am aeusseren.
//     Die Stange wird dabei nie aus den Loechern gezogen.
//   - Beim Beschleunigen und Bremsen rutscht sie durch ihre Traegheit im Spielraum der Loecher hin und her.
//
//  Die Werte (Loch-Abstand, Loch-Laenge, Modell ...) stehen am TrainCar im Bereich "Kuppelstange".
//  Das Skript wird vom TrainCar automatisch an die Kupplungs-Griffe gehaengt. Eigene Modelle: Das Skript auch selbst
//  an einen Kupplungs-Griff hängen und bei Bedarf "Pin" auf den Stift legen (sonst gilt die Mitte des Griffs).
//
//  Es kuemmert sich nur eines der beiden Fahrzeuge um die Stange (das mit der kleineren NetId), damit sie nicht doppelt da ist.
// =====================================================================
[DefaultExecutionOrder(30)]   // nach der Fahrzeugbewegung
public class CouplingBar : MonoBehaviour
{
    [Tooltip("Das Fahrzeug (leer = im Eltern-Objekt gesucht).")]
    public TrainCar car;

    [Tooltip("0 = vorderes Ende, 1 = hinteres Ende.")]
    public int end;

    [Tooltip("Optional: Der Kupplungsstift (Transform). Leer = Position dieses Objekts.")]
    public Transform pin;

    private GameObject bar;
    private Transform barTf;
    private CouplingBar partner;

    private float slide;        // Verschiebung der Stange laengs der Achse (Meter, 0 = mittig zwischen den Stiften)
    private float slideVel;
    private Vector3 lastPos;
    private Vector3 lastVel;
    private Vector3 accel;      // geglaettete Beschleunigung des Stifts (m/s^2)
    private bool haveLast;

    private void Awake()
    {
        if (car == null)
            car = GetComponentInParent<TrainCar>();
    }

    private Vector3 PinPos
    {
        get { return pin != null ? pin.position : transform.position; }
    }

    // Ist dieses Ende fuer die Stange zustaendig? (Nur eines der beiden gekuppelten Enden.)
    private bool IsOwner(TrainCar other)
    {
        if (car.NetId != other.NetId)
            return car.NetId < other.NetId;

        return car.GetInstanceID() < other.GetInstanceID();
    }

    private CouplingBar FindPartner(TrainCar other, int otherEnd)
    {
        if (partner != null && partner.car == other && partner.end == otherEnd)
            return partner;

        foreach (CouplingBar b in other.GetComponentsInChildren<CouplingBar>(true))
        {
            if (b.end == otherEnd)
            {
                partner = b;
                return b;
            }
        }

        return null;
    }

    // Beschleunigung des Stifts aus der Bewegung (geglaettet).
    private void TrackAccel(float dt)
    {
        Vector3 p = PinPos;

        if (haveLast && dt > 0.0001f)
        {
            Vector3 vel = (p - lastPos) / dt;
            Vector3 a = (vel - lastVel) / dt;
            a = Vector3.ClampMagnitude(a, 30f);
            accel = Vector3.Lerp(accel, a, 1f - Mathf.Exp(-6f * dt));
            lastVel = vel;
        }

        lastPos = p;
        haveLast = true;
    }

    private void LateUpdate()
    {
        if (car == null)
            return;

        float dt = Time.deltaTime;
        TrackAccel(dt);

        TrainCar other = car.LinkAt(end);

        if (other == null || !car.showCouplingBar || !IsOwner(other))
        {
            Hide();
            return;
        }

        CouplingBar pb = FindPartner(other, car.LinkEndAt(end));

        if (pb == null)
        {
            Hide();
            return;
        }

        EnsureBar();

        Vector3 pA = PinPos, pB = pb.PinPos;
        Vector3 diff = pB - pA;
        float d = diff.magnitude;

        if (d < 0.02f)
            return;

        Vector3 axis = diff / d;
        Vector3 up = (car.transform.up + other.transform.up).normalized;

        // ---- Spiel in den Langloechern ----
        // Stift A liegt bei  a = -d/2 - (x0 - s0/2),  Stift B bei  b = d/2 - (x0 + s0/2)   (x0 = Verschiebung der Stange).
        // Beide muessen im Loch bleiben:  |a| <= h  und  |b| <= h.
        float s0 = Mathf.Max(0.05f, car.barSlotSpacing);
        float h = Mathf.Max(0.001f, car.barSlotLength * 0.5f);

        float lo = Mathf.Max(-d * 0.5f + s0 * 0.5f - h, d * 0.5f - s0 * 0.5f - h);
        float hi = Mathf.Min(-d * 0.5f + s0 * 0.5f + h, d * 0.5f - s0 * 0.5f + h);

        // Traegheit: Beschleunigt der Zug in Richtung Stift B, bleibt die Stange zurueck (und umgekehrt).
        float along = Vector3.Dot(accel, axis);
        float target = -along * car.barSlideInertia;

        float x0Min = lo, x0Max = hi;

        if (lo > hi)
            x0Min = x0Max = (lo + hi) * 0.5f;   // Abstand passt nicht ganz (Stange ist "gespannt"): Mitte nehmen

        target = Mathf.Clamp(target, x0Min, x0Max);
        slide = Mathf.SmoothDamp(slide, target, ref slideVel, Mathf.Max(0.01f, car.barSlideSmoothing), Mathf.Infinity, dt);
        slide = Mathf.Clamp(slide, x0Min, x0Max);

        Vector3 mid = (pA + pB) * 0.5f;
        barTf.position = mid + axis * slide + up * car.barHeightOffset;
        barTf.rotation = Quaternion.LookRotation(axis, up);
    }

    private void EnsureBar()
    {
        if (bar != null)
            return;

        if (car.couplingBarPrefab != null)
        {
            bar = Instantiate(car.couplingBarPrefab);
            bar.name = "Kuppelstange";

            // Kollisionen werden nicht gebraucht (reine Optik).
            foreach (Collider c in bar.GetComponentsInChildren<Collider>(true))
                Destroy(c);
        }
        else
        {
            bar = BuildPlaceholder();
        }

        barTf = bar.transform;
    }

    // Platzhalter: flache Stange mit zwei dunklen Langloechern. Laenge entlang der Z-Achse.
    private GameObject BuildPlaceholder()
    {
        float s0 = Mathf.Max(0.05f, car.barSlotSpacing);
        float slot = Mathf.Max(0.02f, car.barSlotLength);
        float width = 0.09f, thick = 0.025f;
        float total = s0 + slot + 0.08f;

        GameObject root = new GameObject("Kuppelstange");

        Material metal = TrackManager.MakeMaterial(new Color(0.32f, 0.32f, 0.35f), 0.3f);
        Material dark = TrackManager.MakeMaterial(new Color(0.03f, 0.03f, 0.04f), 0f);

        GameObject body = GameObject.CreatePrimitive(PrimitiveType.Cube);
        body.name = "Stange";
        body.transform.SetParent(root.transform, false);
        body.transform.localScale = new Vector3(width, thick, total);
        body.GetComponent<Renderer>().sharedMaterial = metal;
        Destroy(body.GetComponent<Collider>());

        for (int i = 0; i < 2; i++)
        {
            GameObject hole = GameObject.CreatePrimitive(PrimitiveType.Cube);
            hole.name = "Langloch";
            hole.transform.SetParent(root.transform, false);
            hole.transform.localPosition = new Vector3(0f, thick * 0.51f, (i == 0 ? -1f : 1f) * s0 * 0.5f);
            hole.transform.localScale = new Vector3(width * 0.45f, thick * 0.1f, slot + 0.02f);
            hole.GetComponent<Renderer>().sharedMaterial = dark;
            Destroy(hole.GetComponent<Collider>());
        }

        return root;
    }

    private void Hide()
    {
        if (bar != null)
        {
            Destroy(bar);
            bar = null;
            barTf = null;
        }

        slide = 0f;
        slideVel = 0f;
    }

    private void OnDestroy()
    {
        Hide();
    }
}