using UnityEngine;

// Kleine Effekte rund um Strom: Funken und Geraeusche.
// Alles wird zur Laufzeit erzeugt (kein Prefab, keine Audiodatei noetig). Die Geraeusche sind
// einfaches, selbst berechnetes Rauschen und gelten als Platzhalter.
public static class ElectricFx
{
    private static Material sparkMaterial;
    private static AudioClip zapClip;
    private static AudioClip bangClip;
    private static int lastSparkFrame = -1;
    private static int sparksThisFrame;

    // Funkenschauer an einer Stelle (Weltkoordinaten).
    public static void Sparks(Vector3 position, int count, float speed = 2.5f)
    {
        // Nicht zu viele Effekte pro Bild (mehrere Kabel gleichzeitig).
        if (Time.frameCount != lastSparkFrame)
        {
            lastSparkFrame = Time.frameCount;
            sparksThisFrame = 0;
        }

        if (++sparksThisFrame > 6)
            return;

        if (sparkMaterial == null)
        {
            Shader shader = Shader.Find("Sprites/Default");

            if (shader == null)
                return;

            sparkMaterial = new Material(shader);
        }

        GameObject go = new GameObject("Funken");
        go.transform.position = position;

        ParticleSystem ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        ParticleSystem.MainModule main = ps.main;
        main.loop = false;
        main.playOnAwake = false;
        main.duration = 0.5f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.6f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.4f, speed);
        main.startSize = new ParticleSystem.MinMaxCurve(0.012f, 0.03f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.95f, 0.6f), new Color(1f, 0.5f, 0.1f));
        main.gravityModifier = 1.2f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 64;

        ParticleSystem.EmissionModule emission = ps.emission;
        emission.rateOverTime = 0f;
        emission.SetBursts(new ParticleSystem.Burst[] { new ParticleSystem.Burst(0f, (short)Mathf.Clamp(count, 1, 40)) });

        ParticleSystem.ShapeModule shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = 0.02f;

        ParticleSystemRenderer pr = go.GetComponent<ParticleSystemRenderer>();
        pr.sharedMaterial = sparkMaterial;

        ps.Play();
        Object.Destroy(go, 1.5f);
    }

    // Leises Knistern (Kabel heiss, Kurzschluss laeuft).
    public static void Crackle(Vector3 position, float volume = 0.35f)
    {
        if (zapClip == null)
            zapClip = MakeNoise("Knistern", 0.12f, 18f, 0.7f);

        AudioSource.PlayClipAtPoint(zapClip, position, Mathf.Clamp01(volume));
    }

    // Lauter Knall (Kabel brennt durch).
    public static void Bang(Vector3 position, float volume = 1f)
    {
        if (bangClip == null)
            bangClip = MakeNoise("Knall", 0.55f, 7f, 0.25f);

        AudioSource.PlayClipAtPoint(bangClip, position, Mathf.Clamp01(volume));
    }

    // Rauschen mit abklingender Lautstaerke. "smooth" 0 = scharf, 1 = dumpf.
    private static AudioClip MakeNoise(string name, float seconds, float decay, float smooth)
    {
        int rate = 22050;
        int samples = Mathf.Max(1, (int)(seconds * rate));
        float[] data = new float[samples];
        System.Random rng = new System.Random(name.GetHashCode());
        float last = 0f;

        for (int i = 0; i < samples; i++)
        {
            float t = i / (float)samples;
            float n = (float)(rng.NextDouble() * 2.0 - 1.0);
            last = Mathf.Lerp(n, last, smooth);
            data[i] = last * Mathf.Exp(-decay * t) * 0.9f;
        }

        AudioClip clip = AudioClip.Create(name, samples, 1, rate, false);
        clip.SetData(data, 0);
        return clip;
    }
}