using UnityEngine;

// =====================================================================
//  TrainSmoke: OPTIONALER Rauch aus dem Schornstein (oder Auspuff) einer Lok.
//
//  So funktioniert es:
//    - Das Skript liegt am Antrieb (Dampfkessel-Objekt). Es sucht automatisch einen Punkt, an dem der Rauch
//      austritt: erst "Chimney Point" (Inspector), sonst ein Kind namens "Rauchpunkt", "Chimney" oder
//      "Schornstein", sonst den Antrieb selbst. Setze dort einen leeren Punkt oben auf den Schornstein.
//    - Rauch-Partikelsystem:
//        * "Smoke Particles" LEER  -> es wird ein einfaches Rauch-Partikelsystem selbst gebaut (Fallback).
//        * "Smoke Particles" = ein Partikelsystem, das schon im Lok-Prefab steckt -> dieses wird benutzt.
//        * "Smoke Particles" = ein Partikelsystem-PREFAB aus dem Projektordner -> wird am Punkt erzeugt.
//      In allen Faellen steuert das Skript nur die Ausstossrate (Rate over Time), den Rest stellst du im
//      Partikelsystem selbst ein.
//    - Ausschalten: Haken bei "Smoke Enabled" entfernen (dann passiert gar nichts).
//
//  Wie stark es raucht:
//    Hat der Antrieb einen Kessel: nur bei brennendem Feuer. Dann "Idle Intensity" im Leerlauf, bis 1 bei vollem
//    Regler. Ohne Kessel (z.B. Diesel) rauchen die Lok nur, wenn der Regler offen ist.
//    Aus grosser Entfernung (Max Distance) wird nichts erzeugt - spart Leistung bei vielen Zuegen.
// =====================================================================
public class TrainSmoke : MonoBehaviour
{
    [Header("Allgemein")]
    [SerializeField] private bool smokeEnabled = true;

    [Tooltip("Austrittspunkt. Leer = Kind 'Rauchpunkt'/'Chimney'/'Schornstein' oder der Antrieb selbst.")]
    [SerializeField] private Transform chimneyPoint;

    [Tooltip("Eigenes Partikelsystem (Prefab oder schon im Prefab vorhanden). Leer = einfacher Rauch wird selbst gebaut.")]
    [SerializeField] private ParticleSystem smokeParticles;

    [Header("Menge")]
    [Tooltip("Partikel pro Sekunde im Leerlauf (Feuer brennt, Regler zu).")]
    [SerializeField] private float idleRate = 4f;

    [Tooltip("Partikel pro Sekunde bei vollem Regler.")]
    [SerializeField] private float fullRate = 22f;

    [Header("Aussehen des selbstgebauten Rauchs")]
    [SerializeField] private Color smokeColor = new Color(0.35f, 0.35f, 0.37f, 0.55f);
    [SerializeField] private float particleSize = 0.35f;
    [Tooltip("Wie lange (Sekunden) ein Rauchpartikel lebt.")]
    [SerializeField] private float lifetime = 3f;
    [Tooltip("Aufsteigegeschwindigkeit (m/s).")]
    [SerializeField] private float riseSpeed = 1.2f;
    [Tooltip("Eigenes Material (z.B. mit Rauchtextur). Leer = einfaches rundes Puff-Material.")]
    [SerializeField] private Material smokeMaterial;

    [Header("Leistung")]
    [Tooltip("Weiter als so viele Meter von der Kamera entfernt wird kein Rauch erzeugt.")]
    [SerializeField] private float maxDistance = 120f;

    private Locomotive loco;
    private Boiler boiler;
    private ParticleSystem ps;
    private bool builtOwn;
    private Material ownMaterial;
    private float nextCheck;
    private bool near = true;

    private static Texture2D puffTexture;

    private void Start()
    {
        if (!smokeEnabled)
            return;

        loco = GetComponentInParent<Locomotive>();
        boiler = GetComponent<Boiler>();

        if (boiler == null)
            boiler = GetComponentInChildren<Boiler>();

        if (chimneyPoint == null)
            chimneyPoint = FindPoint();

        SetupParticles();
    }

    private Transform FindPoint()
    {
        string[] names = { "Rauchpunkt", "Chimney", "Schornstein" };

        foreach (Transform t in GetComponentsInChildren<Transform>(true))
        {
            foreach (string n in names)
            {
                if (t != transform && t.name == n)
                    return t;
            }
        }

        return transform;
    }

    // Partikelsystem bereitstellen: vorhandenes benutzen, Prefab erzeugen oder selbst bauen.
    private void SetupParticles()
    {
        if (smokeParticles != null)
        {
            // Liegt es schon in einer Szene (also im Lok-Prefab), benutzen wir es direkt, sonst erzeugen wir es.
            ps = smokeParticles.gameObject.scene.IsValid()
                ? smokeParticles
                : Instantiate(smokeParticles, chimneyPoint.position, chimneyPoint.rotation, chimneyPoint);
        }
        else
        {
            ps = BuildFallback();
            builtOwn = true;
        }

        // Der Wind treibt den Rauch fort.
        ParticleWind.Attach(ps);

        // Anfangs nichts ausstossen, die Rate setzt Update.
        ParticleSystem.EmissionModule em = ps.emission;
        em.rateOverTime = 0f;
        ps.Play();
    }

    private ParticleSystem BuildFallback()
    {
        GameObject go = new GameObject("Rauch");
        go.transform.SetParent(chimneyPoint, false);
        go.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);   // Partikel fliegen nach oben (Kegel zeigt in lokal +Z)

        ParticleSystem p = go.AddComponent<ParticleSystem>();
        p.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        ParticleSystem.MainModule main = p.main;
        main.loop = true;
        main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;   // Rauch bleibt hinter dem fahrenden Zug zurueck
        main.startLifetime = new ParticleSystem.MinMaxCurve(lifetime * 0.7f, lifetime);
        main.startSpeed = new ParticleSystem.MinMaxCurve(riseSpeed * 0.7f, riseSpeed);
        main.startSize = new ParticleSystem.MinMaxCurve(particleSize * 0.7f, particleSize);
        main.startColor = smokeColor;
        main.maxParticles = 300;
        main.gravityModifier = -0.02f;

        ParticleSystem.ShapeModule shape = p.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 8f;
        shape.radius = 0.05f;

        // Waehrend der Lebenszeit: groesser werden und ausblenden.
        ParticleSystem.SizeOverLifetimeModule size = p.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
            new Keyframe(0f, 0.5f), new Keyframe(1f, 2.6f)));

        ParticleSystem.ColorOverLifetimeModule col = p.colorOverLifetime;
        col.enabled = true;

        Gradient g = new Gradient();
        g.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.12f), new GradientAlphaKey(0f, 1f) });
        col.color = g;

        ParticleSystemRenderer r = go.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Billboard;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        r.sharedMaterial = smokeMaterial != null ? smokeMaterial : MakeMaterial();

        return p;
    }

    // Einfaches, rundes, weiches Puff-Material (Built-in-Pipeline).
    private Material MakeMaterial()
    {
        ownMaterial = MakeParticleMaterial(false);

        if (ownMaterial == null)
            Debug.LogWarning("TrainSmoke: Kein Partikel-Shader gefunden. Trage bei 'Smoke Material' ein eigenes Material ein.", this);

        return ownMaterial;
    }

    // Fuer alle Fallback-Effekte (Rauch, Feuer): rundes weiches Partikel-Material.
    // additive = leuchtend (Feuer), sonst normal ueberblendet (Rauch). Wer es erzeugt, zerstoert es auch wieder.
    public static Material MakeParticleMaterial(bool additive)
    {
        Shader s = Shader.Find(additive ? "Legacy Shaders/Particles/Additive" : "Legacy Shaders/Particles/Alpha Blended");

        if (s == null)
            s = Shader.Find("Particles/Standard Unlit");

        if (s == null)
            s = Shader.Find("Sprites/Default");

        if (s == null)
            return null;

        Material m = new Material(s);
        m.mainTexture = PuffTexture();
        return m;
    }

    // Kleine Textur mit weichem, rundem Verlauf (wird einmal fuer alle erzeugt).
    private static Texture2D PuffTexture()
    {
        if (puffTexture != null)
            return puffTexture;

        const int n = 32;
        puffTexture = new Texture2D(n, n, TextureFormat.RGBA32, false);
        puffTexture.wrapMode = TextureWrapMode.Clamp;

        for (int y = 0; y < n; y++)
        {
            for (int x = 0; x < n; x++)
            {
                float dx = (x + 0.5f) / n * 2f - 1f;
                float dy = (y + 0.5f) / n * 2f - 1f;
                float a = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
                a = a * a * (3f - 2f * a);   // weich ausblenden
                puffTexture.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
        }

        puffTexture.Apply();
        return puffTexture;
    }

    private void Update()
    {
        if (ps == null)
            return;

        // Entfernung zur Kamera nur ein paarmal pro Sekunde pruefen.
        if (Time.time >= nextCheck)
        {
            nextCheck = Time.time + 0.5f;

            Camera cam = TrackManager.Instance != null ? TrackManager.Instance.PlayerCamera : null;

            if (cam == null)
                cam = Camera.main;

            near = cam == null || (cam.transform.position - chimneyPoint.position).sqrMagnitude <= maxDistance * maxDistance;
        }

        float rate = near ? CurrentRate() : 0f;

        ParticleSystem.EmissionModule em = ps.emission;
        em.rateOverTime = rate;

        if (rate > 0f && !ps.isPlaying)
            ps.Play();
    }

    // Wie viele Partikel pro Sekunde gerade entstehen sollen.
    private float CurrentRate()
    {
        float throttle = loco != null ? loco.throttle : 0f;

        if (boiler != null)
        {
            if (!boiler.IsFireLit)
                return 0f;

            return Mathf.Lerp(idleRate, fullRate, throttle);
        }

        // Ohne Kessel (z.B. Diesel): nur bei geoeffnetem Regler.
        return throttle > 0.02f ? Mathf.Lerp(idleRate, fullRate, throttle) : 0f;
    }

    private void OnDestroy()
    {
        if (ownMaterial != null)
            Destroy(ownMaterial);

        // Selbst gebautes System geht mit der Lok unter; ein fremdes Prefab-System bleibt ein Kind der Lok.
        if (builtOwn && ps != null)
            Destroy(ps.gameObject);
    }
}