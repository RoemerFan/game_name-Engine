using UnityEngine;

// =====================================================================
//  TerrainKeeper: Haelt das Gelaende rund um einen Punkt geladen (Streaming-Welt),
//  auch wenn der Spieler weit weg ist.
//
//  Die VoxelWorld laedt nur Bereiche um Spieler und "Anker". Maschinen sind schon Anker. Damit auch Empfang,
//  Arbeitsplaetze und Arbeiter automatisch weiterarbeiten, haengen wir ihnen ein kleines Hilfsobjekt als Anker an
//  (ein eigenes Objekt, damit wir den Radius von Maschinen nicht ueberschreiben).
// =====================================================================
public static class TerrainKeeper
{
    public static void Attach(Transform parent, ref Transform holder, int chunks)
    {
        if (chunks <= 0 || parent == null)
            return;

        if (holder == null)
        {
            GameObject go = new GameObject("GelaendeAnker");
            go.transform.SetParent(parent, false);
            holder = go.transform;
        }

        VoxelWorld.AddAnchor(holder, chunks);
    }

    public static void Detach(ref Transform holder)
    {
        if (holder != null)
            VoxelWorld.RemoveAnchor(holder);
    }
}