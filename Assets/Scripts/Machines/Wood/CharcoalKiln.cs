using UnityEngine;

// =====================================================================
//  CharcoalKiln: ein Meiler, der aus Holz Holzkohle macht.
//
//  BENUTZEN IM SPIEL:
//   1. Holzstaemme (WoodLog) in den Meiler werfen oder daneben/darauf ablegen: Sie werden aufgenommen.
//   2. Auf den Meiler schauen und die Bedientaste (E) druecken, sobald genug Holz drin ist: Er wird angezuendet.
//      Waehrend er brennt, nimmt er kein Holz an und es steigt Rauch auf.
//   3. Nach der Brenndauer entsteht Holzkohle (Charcoal) neben dem Meiler. Etwa ein Stueck pro zwei Staemme.
//
//  EINRICHTEN:
//   - Leeres Objekt mit diesem Skript an die gewuenschte Stelle in der Szene (auf den Boden) stellen. Erdhuegel,
//     Annahmezone und Rauch baut das Skript selbst. Eigenes Modell: als Kind-Objekte einsetzen, dann baut es
//     keinen Huegel.
//   - Alle Werte (Fassungsvermoegen, Brenndauer, Ausbeute, Zone) stehen im Inspector.
//   - Speichern: Holzmenge und Brennzustand werden mit dem Spielstand gesichert.
//  Hinweis Mehrspieler: Der Zustand des Meilers wird noch nicht abgeglichen.
// =====================================================================
public class CharcoalKiln : MonoBehaviour, IInteractable, ISaveable
{
    [Header("Holz")]
    [Tooltip("So viele Staemme passen hinein.")]
    [Min(1)] public int capacity = 16;

    [Tooltip("So viele Staemme braucht es mindestens zum Anzuenden.")]
    [Min(1)] public int minLogs = 4;

    [Tooltip("Groesse der Annahmezone (Meter), mittig ueber dem Boden.")]
    public Vector3 zoneSize = new Vector3(2.2f, 1.6f, 2.2f);

    [Header("Brennen")]
    [Tooltip("So lange brennt der Meiler (Sekunden Echtzeit).")]
    [Min(5f)] public float burnSeconds = 240f;

    [Tooltip("Holzkohle pro Stamm (0,5 = ein Stueck pro zwei Staemme).")]
    [Range(0.1f, 1f)] public float charcoalPerLog = 0.5f;

    [Tooltip("Nach dem Brand dauert es noch so lange, bis die Kohle herauskommt (Abkuehlen).")]
    public float coolSeconds = 6f;

    [Header("Ausgabe")]
    [Tooltip("Hier erscheint die Holzkohle (lokal). Standard: seitlich neben dem Meiler.")]
    public Vector3 outputPoint = new Vector3(1.6f, 0.4f, 0f);

    [Header("Aussehen (Platzhalter)")]
    public bool buildFallbackModel = true;
    public Color moundColor = new Color(0.25f, 0.18f, 0.12f);
    public bool smoke = true;

    private int logs;
    private int state;          // 0 = bereit, 1 = brennt, 2 = kuehlt ab
    private float timer;
    private float scanTimer;
    private ParticleSystem smokeFx;
    private static readonly Collider[] buffer = new Collider[32];

    public int Logs { get { return logs; } }
    public bool IsBurning { get { return state == 1; } }

    private void Awake()
    {
        if (buildFallbackModel && GetComponentInChildren<Renderer>(true) == null)
            BuildModel();

        BuildSmoke();
    }

    private void BuildModel()
    {
        // Erdhuegel: abgeflachte Kugel
        GameObject mound = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        mound.name = "Huegel";
        mound.transform.SetParent(transform, false);
        mound.transform.localPosition = new Vector3(0f, 0.25f, 0f);
        mound.transform.localScale = new Vector3(1.8f, 1.0f, 1.8f);
        mound.GetComponent<Renderer>().sharedMaterial = TrackManager.MakeMaterial(moundColor, 0f);
        // behaelt den Kugel-Collider: man kann nicht hindurchlaufen, und E trifft den Meiler

        // Kleine Rauchoeffnung oben
        GameObject hole = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        hole.name = "Oeffnung";
        Destroy(hole.GetComponent<Collider>());
        hole.transform.SetParent(transform, false);
        hole.transform.localPosition = new Vector3(0f, 0.74f, 0f);
        hole.transform.localScale = new Vector3(0.3f, 0.04f, 0.3f);
        hole.GetComponent<Renderer>().sharedMaterial = TrackManager.MakeMaterial(new Color(0.05f, 0.04f, 0.04f), 0f);
    }

    private void BuildSmoke()
    {
        if (!smoke)
            return;

        Shader sh = Shader.Find("Legacy Shaders/Particles/Alpha Blended");
        if (sh == null) sh = Shader.Find("Particles/Standard Unlit");
        if (sh == null) return;

        GameObject go = new GameObject("Rauch");
        go.transform.SetParent(transform, false);
        go.transform.localPosition = new Vector3(0f, 0.8f, 0f);
        go.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);

        smokeFx = go.AddComponent<ParticleSystem>();
        ParticleSystem.MainModule main = smokeFx.main;
        main.startLifetime = 5f;
        main.startSpeed = 0.8f;
        main.startSize = new ParticleSystem.MinMaxCurve(0.4f, 0.9f);
        main.startColor = new Color(0.6f, 0.6f, 0.6f, 0.45f);
        main.gravityModifier = -0.02f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;

        // Der Wind treibt den Rauch fort.
        ParticleWind.Attach(smokeFx);

        ParticleSystem.EmissionModule em = smokeFx.emission;
        em.rateOverTime = 6f;

        ParticleSystem.ShapeModule shape = smokeFx.shape;
        shape.shapeType = ParticleSystemShapeType.Circle;
        shape.radius = 0.12f;

        ParticleSystem.SizeOverLifetimeModule sol = smokeFx.sizeOverLifetime;
        sol.enabled = true;
        sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.5f, 1f, 2.5f));

        ParticleSystemRenderer r = go.GetComponent<ParticleSystemRenderer>();
        Material m = new Material(sh);
        m.color = Color.white;
        r.sharedMaterial = m;

        smokeFx.Stop();
    }

    private void OnDestroy()
    {
        if (smokeFx != null)
        {
            ParticleSystemRenderer r = smokeFx.GetComponent<ParticleSystemRenderer>();
            if (r != null && r.sharedMaterial != null)
                Destroy(r.sharedMaterial);
        }
    }

    private void Update()
    {
        // Rauch nur beim Brennen
        if (smokeFx != null)
        {
            bool should = state == 1;
            if (should && !smokeFx.isPlaying) smokeFx.Play();
            if (!should && smokeFx.isPlaying) smokeFx.Stop();
        }

        if (state == 1)
        {
            timer -= Time.deltaTime;
            if (timer <= 0f)
            {
                state = 2;
                timer = coolSeconds;
            }
        }
        else if (state == 2)
        {
            timer -= Time.deltaTime;
            if (timer <= 0f)
                Finish();
        }
        else if (!NetSync.IsClient)
        {
            scanTimer -= Time.deltaTime;
            if (scanTimer <= 0f)
            {
                scanTimer = 0.2f;
                Absorb();
            }
        }
    }

    // Holzstaemme in der Zone aufnehmen (nur die, die nicht in der Hand sind).
    private void Absorb()
    {
        if (logs >= capacity)
            return;

        Vector3 center = transform.position + Vector3.up * (zoneSize.y * 0.5f);
        int n = Physics.OverlapBoxNonAlloc(center, zoneSize * 0.5f, buffer, transform.rotation, ~0, QueryTriggerInteraction.Ignore);

        for (int i = 0; i < n; i++)
        {
            CollectibleCoal item = buffer[i].GetComponentInParent<CollectibleCoal>();

            if (item == null || ItemTag.KindOf(item) != ItemKind.Wood)
                continue;

            if (CoalPickup.LocalHeldItem == item)
                continue;

            Rigidbody rb = item.GetComponent<Rigidbody>();
            if (rb == null || rb.isKinematic)
                continue;

            if (!NetItems.CanAct(item.gameObject))
                continue;

            NetItems.Consume(item.gameObject);
            logs++;

            if (logs >= capacity)
                return;
        }
    }

    private void Finish()
    {
        int pieces = Mathf.Max(1, Mathf.RoundToInt(logs * charcoalPerLog));

        for (int i = 0; i < pieces; i++)
        {
            Vector3 local = outputPoint + new Vector3(Random.Range(-0.25f, 0.25f), i * 0.12f, Random.Range(-0.25f, 0.25f));
            Charcoal.Create(transform.TransformPoint(local), Random.rotation);
        }

        logs = 0;
        state = 0;
        timer = 0f;
    }

    // ---------- Bedienung ----------

    public string GetPrompt()
    {
        if (state == 1)
            return Loc.T("kiln.burning", Mathf.CeilToInt(timer));

        if (state == 2)
            return Loc.T("kiln.cooling");

        return logs >= minLogs ? Loc.T("kiln.light", logs) : Loc.T("kiln.need", logs, minLogs);
    }

    public void Interact()
    {
        if (state == 0 && logs >= minLogs && !NetSync.IsClient)
        {
            state = 1;
            timer = burnSeconds;
        }
    }

    // ---------- Speichern ----------

    public void SaveState(StateBag bag)
    {
        bag.SetInt("logs", logs);
        bag.SetInt("state", state);
        bag.SetFloat("timer", timer);
    }

    public void LoadState(StateBag bag)
    {
        logs = bag.GetInt("logs", logs);
        state = bag.GetInt("state", state);
        timer = bag.GetFloat("timer", timer);
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1f, 0.5f, 0.1f, 0.6f);
        Gizmos.matrix = Matrix4x4.TRS(transform.position + Vector3.up * (zoneSize.y * 0.5f), transform.rotation, Vector3.one);
        Gizmos.DrawWireCube(Vector3.zero, zoneSize);
        Gizmos.matrix = Matrix4x4.identity;
        Gizmos.color = Color.black;
        Gizmos.DrawWireSphere(transform.TransformPoint(outputPoint), 0.1f);
    }
}