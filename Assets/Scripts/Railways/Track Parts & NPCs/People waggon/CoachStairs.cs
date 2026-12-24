using UnityEngine;

// =====================================================================
//  CoachStairs: baut eine kurze Treppe aus Stufen-Quadern (mit Collider) zum Einsteigen in den Waggon.
//
//  So benutzt du es:
//   1. Leeres Kind-Objekt am Waggon an die Stelle der untersten Stufe (Boden, Mitte der Breite). Seine BLAUE Achse (Z)
//      zeigt die Treppe hinauf (zum Waggon hin). Dieses Skript darauf legen.
//   2. "Steps", "Total Height" (Hoehe bis zur Waggonplattform), "Step Depth", "Width" einstellen.
//   3. Hat der Waggon ein eigenes Treppenmodell: "Build Visual" aus (nur unsichtbare Collider werden gebaut) oder
//      das Skript weglassen, wenn das Modell schon Collider hat.
//
//  Wichtig: Der Spieler (CharacterController) steigt nur Stufen bis "Step Offset" (Standard 0,3 m). Pro Stufe also
//  hoechstens ca. 0,25 m (das Skript warnt in der Konsole, wenn die Stufen hoeher sind).
//  Die Treppe liegt ausserhalb des Mitfahr-Bereichs des Waggons: Beim stehenden Zug kein Problem; wer waehrend der
//  Fahrt auf der Treppe steht, wird nicht mitgenommen.
// =====================================================================
public class CoachStairs : MonoBehaviour
{
    [Min(1)] public int steps = 3;

    [Tooltip("Hoehe der obersten Stufe ueber dem Boden (m).")]
    public float totalHeight = 0.6f;

    [Tooltip("Tiefe jeder Stufe (m).")]
    public float stepDepth = 0.3f;

    [Tooltip("Breite der Treppe (m).")]
    public float width = 0.9f;

    [Tooltip("An: Stufen sind sichtbar (Quader). Aus: nur unsichtbare Collider (fuer ein eigenes Modell).")]
    public bool buildVisual = true;

    [Tooltip("Material der sichtbaren Stufen (leer = einfaches Grau).")]
    public Material stepMaterial;

    void Awake()
    {
        Build();
    }

    private void Build()
    {
        float rise = totalHeight / Mathf.Max(1, steps);

        if (rise > 0.3f)
            Debug.LogWarning("CoachStairs: Stufenhoehe " + rise.ToString("0.00") + " m ist hoeher als der Step Offset des Spielers (0,3 m). Mehr Stufen waehlen.", this);

        for (int i = 0; i < steps; i++)
        {
            float h = rise * (i + 1);
            GameObject step = GameObject.CreatePrimitive(PrimitiveType.Cube);
            step.name = "Stufe" + (i + 1);
            step.transform.SetParent(transform, false);

            // Jede Stufe ist ein Block vom Boden bis zu ihrer Hoehe (so gibt es keine Luecken unter den Stufen).
            step.transform.localScale = new Vector3(width, h, stepDepth);
            step.transform.localPosition = new Vector3(0f, h * 0.5f, stepDepth * (i + 0.5f));

            Renderer r = step.GetComponent<Renderer>();

            if (!buildVisual)
            {
                Destroy(r);
                Destroy(step.GetComponent<MeshFilter>());
            }
            else if (stepMaterial != null)
            {
                r.sharedMaterial = stepMaterial;
            }
            else
            {
                r.sharedMaterial = TrackManager.MakeMaterial(new Color(0.45f, 0.45f, 0.47f), 0.1f);
            }
        }
    }
}