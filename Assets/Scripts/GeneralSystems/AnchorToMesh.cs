using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

// =====================================================================
//  AnchorToMesh: setzt ein Hilfsobjekt (z. B. den Kurbelzapfen-Anker) GENAU in die Mitte eines Modells.
//  So musst du die Mitte eines Zapfens nicht mehr nach Augenmass treffen.
//
//  SO BENUTZT DU ES:
//    1) Leeres Objekt als Kind des Rads anlegen (der Anker), Skript "AnchorToMesh" anhaengen.
//    2) Bei "Target" das Modell des Zapfens einsetzen (das Objekt mit dem Mesh, z. B. der Zapfen am Rad).
//    3) Rechtsklick auf das Skript > "Jetzt in die Mitte setzen": Der Anker springt in die Mitte des Zapfens
//       und bleibt dort (die Lage wird gespeichert).
//    4) Der Anker wird zusaetzlich bei jedem Spielstart neu zentriert ("Center On Start"), das hilft, falls du den
//       Zapfen spaeter verschiebst.
//    Den Anker dann bei TrainCouplingRod > Crank Pin eintragen.
//
//  "Keep X / Keep Y / Keep Z": Achsen, die NICHT zentriert werden. Beispiel: Die Mitte des Zapfens soll in Hoehe und
//  Laenge stimmen, aber seitlich so bleiben, wie sie ist: Haken bei "Keep X". Fuer Ports an der Oberflaeche:
//  die Achse, in der der Port nach aussen sitzt, auf "Keep" setzen. (Die Achsen gelten im Raum des Eltern-Objekts.)
//
//  Mitte = Mitte des Meshes (genau, auch wenn der Ursprung des Modells woanders liegt). Hat das Target kein
//  eigenes Mesh, gilt die Mitte aller Modelle darunter.
// =====================================================================
public class AnchorToMesh : MonoBehaviour
{
    [Tooltip("Das Modell, in dessen Mitte der Anker sitzen soll (z. B. der Kurbelzapfen).")]
    [SerializeField] private Transform target;

    [Tooltip("An: Beim Start wird der Anker erneut zentriert.")]
    [SerializeField] private bool centerOnStart = true;

    [Header("Achsen, die NICHT zentriert werden (Position bleibt wie sie ist)")]
    [Tooltip("An: Die X-Position (im Raum des Eltern-Objekts) bleibt unveraendert.")]
    [SerializeField] private bool keepX = false;

    [Tooltip("An: Die Y-Position (im Raum des Eltern-Objekts) bleibt unveraendert.")]
    [SerializeField] private bool keepY = false;

    [Tooltip("An: Die Z-Position (im Raum des Eltern-Objekts) bleibt unveraendert. " +
             "Bei Ports: Z anlassen, wenn der Port aussen an der Oberflaeche sitzen soll.")]
    [SerializeField] private bool keepZ = false;

    private void Awake()
    {
        if (centerOnStart)
            Center();
    }

    // Mitte des Ziels in Weltkoordinaten. False, wenn kein Modell gefunden.
    private bool TryGetCenter(out Vector3 world)
    {
        world = Vector3.zero;

        if (target == null)
            return false;

        Vector3 local;

        if (PivotUtil.TryMeshCenterLocal(target, out local))
        {
            world = target.TransformPoint(local);
            return true;
        }

        Renderer[] rs = target.GetComponentsInChildren<Renderer>();

        if (rs.Length == 0)
            return false;

        Bounds b = rs[0].bounds;

        for (int i = 1; i < rs.Length; i++)
            b.Encapsulate(rs[i].bounds);

        world = b.center;
        return true;
    }

    [ContextMenu("Jetzt in die Mitte setzen")]
    public void Center()
    {
        Vector3 w;

        if (!TryGetCenter(out w))
            return;

#if UNITY_EDITOR
        if (!Application.isPlaying)
            Undo.RecordObject(transform, "Anker zentrieren");
#endif

        if ((keepX || keepY || keepZ) && transform.parent != null)
        {
            // Nur die Achsen zentrieren, bei denen kein "Keep" gesetzt ist.
            Vector3 l = transform.parent.InverseTransformPoint(w);
            Vector3 current = transform.localPosition;

            if (keepX) l.x = current.x;
            if (keepY) l.y = current.y;
            if (keepZ) l.z = current.z;

            transform.localPosition = l;
        }
        else
        {
            transform.position = w;
        }

#if UNITY_EDITOR
        if (!Application.isPlaying)
            EditorUtility.SetDirty(transform);
#endif
    }

#if UNITY_EDITOR
    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.yellow;
        Gizmos.DrawSphere(transform.position, 0.01f);
    }
#endif
}