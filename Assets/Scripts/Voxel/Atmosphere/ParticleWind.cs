using UnityEngine;

// =====================================================================
//  ParticleWind: laesst ein Partikelsystem (Rauch, Dampf) vom Wind forttreiben.
//
//  Haengt am Objekt mit dem ParticleSystem. Die Windrichtung und -staerke kommen vom SkyController
//  (dieselben wie fuer Wolken, Pflanzen und Windmuehlen). Technisch wird "Force over Lifetime" (Welt-Raum) gesetzt.
//
//  Wird von TrainSmoke, CharcoalKiln und BoilerVisuals automatisch angehaengt (ParticleWind.Attach).
//  Fuer eigene Effekte: ParticleWind.Attach(meinPartikelsystem);
//  Bei Systemen, die selbst eine eigene "Force over Lifetime" benutzen, wird diese ueberschrieben.
// =====================================================================
public class ParticleWind : MonoBehaviour
{
    [Tooltip("Wie stark der Wind die Partikel schiebt (Beschleunigung in m/s^2 bei Windstaerke 1). 0 = kein Windeinfluss.")]
    public float push = 1.2f;

    private ParticleSystem ps;
    private float nextUpdate;

    // Haengt den Windeinfluss an ein Partikelsystem (falls noch nicht vorhanden).
    public static void Attach(ParticleSystem system, float pushStrength = 1.2f)
    {
        if (system == null)
            return;

        ParticleWind w = system.GetComponent<ParticleWind>();

        if (w == null)
            w = system.gameObject.AddComponent<ParticleWind>();

        w.push = pushStrength;
    }

    private void Awake()
    {
        ps = GetComponent<ParticleSystem>();
    }

    private void Update()
    {
        // Wind aendert sich langsam: ein paar Mal pro Sekunde reicht.
        if (ps == null || Time.time < nextUpdate)
            return;

        nextUpdate = Time.time + 0.25f;

        float angle = 30f;
        float strength = 1f;

        SkyController sky = SkyController.Instance;

        if (sky != null)
        {
            angle = sky.WindAngle;
            strength = sky.WindSpeed / 0.01f;
        }

        float rad = angle * Mathf.Deg2Rad;
        float f = Mathf.Clamp(strength, 0f, 3f) * push;

        ParticleSystem.ForceOverLifetimeModule force = ps.forceOverLifetime;
        force.enabled = true;
        force.space = ParticleSystemSimulationSpace.World;
        force.x = new ParticleSystem.MinMaxCurve(Mathf.Cos(rad) * f);   // gleiche Richtung wie bei den Pflanzen: x = Welt-X, y = Welt-Z
        force.y = new ParticleSystem.MinMaxCurve(0f);
        force.z = new ParticleSystem.MinMaxCurve(Mathf.Sin(rad) * f);
    }
}