using UnityEngine;

// Dieselkanister. Funktioniert wie ein Kohlestueck: mit E aufheben und
// ablegen (leitet sich von CollectibleCoal ab, damit CoalPickup ihn kennt).
// Prefab wie CoalChunk aufbauen: Wurzel mit Rigidbody und FuelCanister,
// Modell mit Collider als Kind.
public class FuelCanister : CollectibleCoal
{
    [SerializeField] private float liters = 10f;

    [Tooltip("So viele Liter passen in den Kanister (die Raffinerie fuellt bis hierhin).")]
    [SerializeField] private float capacity = 10f;

    [Tooltip("Gewicht des leeren Kanisters in kg. Dazu kommt der Inhalt (Liter x Dichte der Mischung, z. B. Diesel 0,84 kg/l).")]
    [SerializeField] private float emptyMassKg = 1.5f;

    [Tooltip("Zusammensetzung des Treibstoffs (Text, siehe FuelMix.cs). Leer = Standard-Diesel.")]
    [SerializeField] private string composition = "";

    // Zusammensetzung als Zahlen (Prozent): D, B, W, T, S, H.
    public float[] Mix
    {
        get { return FuelMix.Parse(composition); }
        set { composition = value != null ? FuelMix.Pack(value) : ""; UpdateMass(); }
    }

    // Zusammensetzung als Text (Speichern, Mehrspieler).
    public string CompositionText
    {
        get { return composition ?? ""; }
        set { composition = value ?? ""; UpdateMass(); }
    }

    public float Capacity
    {
        get { return capacity; }
    }

    public float Liters
    {
        get { return liters; }
        set { liters = Mathf.Max(0f, value); UpdateMass(); }
    }

    public float TotalMassKg
    {
        get { return emptyMassKg + liters * FuelMix.Density(Mix); }
    }

    private float lastMass = -1f;

    private void Awake()
    {
        UpdateMass();
    }

    // Gewicht = leerer Kanister + Inhalt. Wirkt auf Physik, Schubkarre, Lager und Aufzug (sie lesen Rigidbody bzw. ItemTag).
    private void UpdateMass()
    {
        float mass = Mathf.Max(0.1f, TotalMassKg);

        if (Mathf.Abs(mass - lastMass) < 0.001f)
            return;

        lastMass = mass;
        Rigidbody rb = GetComponent<Rigidbody>();

        if (rb != null)
            rb.mass = mass;

        // Ein gesetztes Gewicht am ItemTag (0 = unbekannt) wuerde sonst das Rigidbody-Gewicht verdecken.
        ItemTag tag = GetComponent<ItemTag>();

        if (tag != null && tag.massKg > 0f)
            tag.massKg = mass;
    }

    // Info ueber dem Kanister, wenn man ihn ansieht: Fuellstand und Zusammensetzung.
    private void OnGUI()
    {
        if (Event.current.type != EventType.Repaint || CoalPickup.LocalHeldItem == this)
            return;

        Camera cam = Camera.main;

        if (cam == null)
            return;

        Vector3 to = transform.position - cam.transform.position;

        if (to.sqrMagnitude > 9f || Vector3.Dot(cam.transform.forward, to.normalized) < 0.985f)
            return;

        Vector3 screen = cam.WorldToScreenPoint(transform.position + Vector3.up * 0.3f);

        if (screen.z <= 0f)
            return;

        GameSettings.DrawBoxAbove(screen,
            Loc.T("fuel.canister", liters.ToString("F1"), capacity.ToString("F0")) + "\n" + FuelMix.Describe(Mix) + "\n" + Loc.T("fuel.weight", TotalMassKg.ToString("F1")));
    }
}