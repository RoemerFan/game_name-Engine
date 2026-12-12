using System.Collections.Generic;
using UnityEngine;

// =====================================================================
//  HouseInterior: Merkt sich, wo im Haus Moebel stehen und wo man sich dort hinstellen/hinlegen kann.
//  Wird vom HouseBuilder automatisch an das Haus gehaengt, sobald es Moebel enthaelt.
//
//  Gedacht fuer die Dorfbewohner: Wer nach Hause kommt, kann zum Bett, zum Ofen oder an den Tisch gehen.
//    HouseInterior in = haus.GetComponent<HouseInterior>();
//    Vector3 pos; float yaw;
//    if (in != null && in.TryGetSpot(HouseModuleKind.Bed, seed, out pos, out yaw)) { ... }
//  (pos ist in Weltkoordinaten, yaw die Blickrichtung in Grad.)
// =====================================================================
public class HouseInterior : MonoBehaviour
{
    [System.Serializable]
    public class Spot
    {
        public HouseModuleKind kind;
        public Vector3 localPosition;   // Stelle, an der sich eine Figur aufhaelt (Haus-Koordinaten)
        public float yaw;               // Blickrichtung in Grad
    }

    public List<Spot> spots = new List<Spot>();

    public void Add(HouseModuleKind kind, Vector3 localPos, float yaw)
    {
        Spot s = new Spot();
        s.kind = kind;
        s.localPosition = localPos;
        s.yaw = yaw;
        spots.Add(s);
    }

    // Wie viele Plaetze dieser Art gibt es?
    public int Count(HouseModuleKind kind)
    {
        int n = 0;

        foreach (Spot s in spots)
        {
            if (s.kind == kind)
                n++;
        }

        return n;
    }

    // Ein Platz der Art; mit "seed" wird einer der vorhandenen gewaehlt (gleicher seed = gleicher Platz).
    public bool TryGetSpot(HouseModuleKind kind, int seed, out Vector3 worldPos, out float worldYaw)
    {
        int n = Count(kind);
        worldPos = transform.position;
        worldYaw = transform.eulerAngles.y;

        if (n == 0)
            return false;

        int pick = Mathf.Abs(seed) % n;

        foreach (Spot s in spots)
        {
            if (s.kind != kind)
                continue;

            if (pick-- > 0)
                continue;

            worldPos = transform.TransformPoint(s.localPosition);
            worldYaw = transform.eulerAngles.y + s.yaw;
            return true;
        }

        return false;
    }
}