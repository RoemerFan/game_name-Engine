using UnityEngine;

// =====================================================================
//  ChimneySmoke: Rauch aus einem Schornstein (vom Haus-Editor am Schornstein angebracht).
//
//  Der Rauch steigt auf und treibt mit dem Wind (ParticleWind). Er kommt zu den "Heizzeiten" (morgens und abends,
//  pro Haus leicht versetzt) und nur, wenn die Kamera nicht zu weit weg ist.
// =====================================================================
public class ChimneySmoke : MonoBehaviour
{
    [Tooltip("Ausstoss (Partikel pro Sekunde), wenn geheizt wird.")]
    [Min(0f)] public float rate = 5f;

    [Tooltip("Ab dieser Entfernung (Meter) zur Kamera raucht es nicht mehr.")]
    [Min(10f)] public float maxDistance = 120f;

    [Header("Heizzeiten (Uhr)")]
    public float morningStart = 5.5f;
    public float morningEnd = 9f;
    public float eveningStart = 16f;
    public float eveningEnd = 23f;

    private ParticleSystem ps;
    private float offset;
    private float nextCheck;

    private static Material smokeMaterial;

    private void Start()
    {
        Vector3 p = transform.position;
        offset = Mathf.Abs(Mathf.Sin(p.x * 12.9898f + p.z * 78.233f) * 43758.5453f) % 1f;

        if (smokeMaterial == null)
        {
            Shader sh = Shader.Find("Legacy Shaders/Particles/Alpha Blended");

            if (sh == null)
                sh = Shader.Find("Particles/Standard Unlit");

            if (sh != null)
                smokeMaterial = new Material(sh);
        }

        if (smokeMaterial == null)
            return;

        GameObject go = new GameObject("Rauch");
        go.transform.SetParent(transform, false);
        go.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);

        ps = go.AddComponent<ParticleSystem>();
        ParticleSystem.MainModule main = ps.main;
        main.startLifetime = 6f;
        main.startSpeed = 0.9f;
        main.startSize = new ParticleSystem.MinMaxCurve(0.3f, 0.7f);
        main.startColor = new Color(0.62f, 0.62f, 0.62f, 0.4f);
        main.gravityModifier = -0.02f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;

        ParticleWind.Attach(ps);

        ParticleSystem.EmissionModule em = ps.emission;
        em.rateOverTime = 0f;

        ParticleSystem.ShapeModule shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Circle;
        shape.radius = 0.1f;

        ParticleSystem.SizeOverLifetimeModule sol = ps.sizeOverLifetime;
        sol.enabled = true;
        sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.5f, 1f, 2.6f));

        ps.GetComponent<ParticleSystemRenderer>().sharedMaterial = smokeMaterial;
        ps.Play();
    }

    private bool Heating()
    {
        float h = SkyController.Hour;
        float a = morningStart + offset, b = morningEnd + offset * 0.5f;
        float c = eveningStart + offset * 1.5f, d = eveningEnd + offset;
        return (h >= a && h < b) || (h >= c && h < d);
    }

    private void Update()
    {
        if (ps == null || Time.time < nextCheck)
            return;

        nextCheck = Time.time + 1f;

        Camera cam = Camera.main;
        bool near = cam != null && (transform.position - cam.transform.position).sqrMagnitude < maxDistance * maxDistance;

        ParticleSystem.EmissionModule em = ps.emission;
        em.rateOverTime = (near && Heating()) ? rate : 0f;
    }
}