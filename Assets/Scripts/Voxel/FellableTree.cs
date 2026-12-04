using UnityEngine;

// Haengt an jedem Baum, den das VegetationSystem erzeugt. Der Baum ist damit schon "faellbar vorbereitet":
//  - er hat eine feste, stabile ID (aus Weltseed + Position berechnet, bleibt also bei jedem Start gleich),
//  - er hat Trefferpunkte und eine Holzmenge,
//  - gefaellte Baeume werden vom VegetationSystem gespeichert und beim naechsten Laden nicht mehr erzeugt.
// Die Axt (Axe) ruft bei einem Treffer ApplyDamage(...) auf; ist der Baum "durch", ruft er Fell() auf.
public class FellableTree : MonoBehaviour
{
    [Tooltip("Stabile ID dieses Baums (wird vom VegetationSystem gesetzt).")]
    public int treeId;

    [Tooltip("Wie viel Schaden der Baum aushaelt, bis er faellt.")]
    public float hitPoints = 100f;

    [Tooltip("Wie viele Holzstuecke der Baum spaeter liefern soll.")]
    public int woodYield = 4;

    [Tooltip("Hoehe des Stamms in Metern (fuer die spaetere Faell-Animation).")]
    public float trunkHeight = 5f;

    [HideInInspector] public VegetationSystem owner;

    // Welche Baumform (fuer das Modell beim Umfallen).
    [HideInInspector] public int variant;

    private bool felled;

    public bool IsFelled { get { return felled; } }

    // Schaden zufuegen (z.B. durch eine Axt). Faellt den Baum, sobald die Trefferpunkte aufgebraucht sind.
    public void ApplyDamage(float amount, Vector3 fallDirection)
    {
        if (felled)
            return;

        hitPoints -= amount;
        if (hitPoints <= 0f)
            Fell(fallDirection);
    }

    [Header("Umfallen")]
    [Tooltip("Wie lange der Baum zum Umfallen braucht (Sekunden, ungefaehr).")]
    public float fallSeconds = 1.6f;

    // Baum faellen: Stumpf bleibt stehen, der Baum kippt weg von fallDirection-Richtung (also in diese Richtung),
    // und beim Aufprall entstehen Holzstaemme zum Aufheben (WoodLog).
    public void Fell(Vector3 fallDirection)
    {
        if (felled)
            return;

        felled = true;

        if (owner != null)
            owner.MarkFelled(treeId);

        fallDirection.y = 0f;
        if (fallDirection.sqrMagnitude < 0.0001f)
            fallDirection = transform.forward;
        fallDirection.Normalize();

        // Kollision aus (sonst steht der fallende Baum dem Spieler im Weg)
        foreach (Collider c in GetComponentsInChildren<Collider>())
            c.enabled = false;

        if (owner != null)
            owner.BeginFall(this);

        MakeStump();
        StartCoroutine(FallRoutine(fallDirection));
    }

    // Niedriger Stumpf an der Stelle des Baums (das VegetationSystem baut ihn und verwaltet ihn).
    private void MakeStump()
    {
        if (owner != null)
            owner.CreateStump(transform.position, transform.eulerAngles.y, transform.localScale.x);
    }

    private System.Collections.IEnumerator FallRoutine(Vector3 dir)
    {
        Vector3 axis = Vector3.Cross(Vector3.up, dir).normalized;   // Kippachse am Boden
        Quaternion start = transform.rotation;
        Vector3 basePos = transform.position;
        float angle = 0f, speed = 5f;                                // Grad pro Sekunde, nimmt zu
        float accel = 2f * 90f / Mathf.Max(0.3f, fallSeconds * fallSeconds);

        while (angle < 88f)
        {
            speed += accel * Time.deltaTime * 2f;
            angle += speed * Time.deltaTime;
            transform.rotation = Quaternion.AngleAxis(Mathf.Min(angle, 88f), axis) * start;
            yield return null;
        }

        // Aufgeschlagen: Staemme entlang der Fallrichtung erzeugen.
        float s = transform.localScale.x;
        int logs = Mathf.Max(1, woodYield);
        for (int i = 0; i < logs; i++)
        {
            Vector3 p = basePos + dir * ((0.9f + i * 1.1f) * s) + Vector3.up * 0.3f;
            WoodLog.Create(p, Quaternion.LookRotation(dir, Vector3.up), 1f);
        }

        // Krone noch kurz liegen lassen, dann verschwindet der Rest.
        yield return new WaitForSeconds(2f);
        Destroy(gameObject);
    }
}