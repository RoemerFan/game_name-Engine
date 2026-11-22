using UnityEngine;

// =====================================================================
//  PivotUtil: kleine Hilfe fuer "Pivot-Punkte". Viele Modelle haben ihren Ursprung (den Punkt, um den sich ein
//  Objekt dreht und an dem es positioniert wird) nicht in der Mitte des Teils. Die Zug-Skripte (TrainWheels,
//  TrainRodLink, TrainCrosshead) koennen deshalb einen eigenen Pivot benutzen:
//    1) Ein leeres Kind-Objekt als "Pivot" (genau dorthin schieben, wo die Mitte/Achse sein soll) - hat Vorrang.
//    2) Oder "Use Mesh Center": die Mitte des Modells (Mesh-Begrenzung) wird als Pivot genommen. Praktisch,
//       wenn das Teil am Ursprung versetzt ist, aber sonst symmetrisch.
//    3) Sonst: der Ursprung des Objekts (wie bisher).
// =====================================================================
public static class PivotUtil
{
    // Mitte des Meshes in lokalen Koordinaten des Objekts (nur das Objekt selbst, nicht die Kinder).
    public static bool TryMeshCenterLocal(Transform t, out Vector3 center)
    {
        center = Vector3.zero;

        if (t == null)
            return false;

        MeshFilter mf = t.GetComponent<MeshFilter>();

        if (mf != null && mf.sharedMesh != null)
        {
            center = mf.sharedMesh.bounds.center;
            return true;
        }

        SkinnedMeshRenderer sk = t.GetComponent<SkinnedMeshRenderer>();

        if (sk != null && sk.sharedMesh != null)
        {
            center = sk.sharedMesh.bounds.center;
            return true;
        }

        return false;
    }

    // Pivot in lokalen Koordinaten des Objekts t. "explicitPivot" (Kind-Objekt oder beliebiger Punkt) gewinnt,
    // dann Mesh-Mitte, sonst Null (= Ursprung).
    public static Vector3 PivotLocal(Transform t, Transform explicitPivot, bool useMeshCenter)
    {
        if (explicitPivot != null)
            return t.InverseTransformPoint(explicitPivot.position);

        Vector3 c;

        if (useMeshCenter && TryMeshCenterLocal(t, out c))
            return c;

        return Vector3.zero;
    }

    // Verschiebt t so, dass sein Pivot (lokal "pivotLocal") an der Weltposition "wantedWorld" liegt.
    public static void PlacePivot(Transform t, Vector3 pivotLocal, Vector3 wantedWorld)
    {
        t.position += wantedWorld - t.TransformPoint(pivotLocal);
    }
}