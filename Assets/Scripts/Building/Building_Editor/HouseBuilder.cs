using System.Collections.Generic;
using UnityEngine;

// =====================================================================
//  HouseBuilder: Baut aus einem HouseBlueprint ein Haus (Boden, Waende, Tueren, Fenster, Dach).
//  Wird vom Haus-Editor (Vorschau und "Als Prefab speichern") und von HouseInstance benutzt.
//
//  Gibt es im Kit keinen Baustein einer Art, entsteht ein einfacher Platzhalter aus Wuerfeln.
//  Das Dach wird immer berechnet (Satteldach oder Flachdach), mit Dach-Material und Giebel in Wandmaterial.
//  Alle Texturkoordinaten sind in Metern (eine Kachel pro Meter), du stellst die Kachelung am Material ein.
// =====================================================================
public static class HouseBuilder
{
    // Baut ein neues Haus als eigenes Objekt.
    public static GameObject Build(HouseBlueprint bp, Transform parent, string name)
    {
        GameObject root = new GameObject(name);

        if (parent != null)
            root.transform.SetParent(parent, false);

        Fill(bp, root.transform);
        return root;
    }

    // Baut das Haus unter ein bestehendes Objekt.
    public static void Fill(HouseBlueprint bp, Transform root)
    {
        if (bp == null)
            return;

        float cell = bp.CellSize;
        float fh = bp.FloorHeight;
        HouseKit kit = bp.kit;

        // ---- Boeden ----
        foreach (HouseCell c in bp.cells)
        {
            if (c.floor < 0 || c.floor >= bp.floors)
                continue;

            Vector3 pos = bp.GridToLocal(c.x + 0.5f, c.z + 0.5f) + Vector3.up * (c.floor * fh);
            HouseMaterialSet set = bp.GetSet(c.style);
            HouseModule m = kit != null ? kit.Get(HouseModuleKind.Floor, 0) : null;

            if (m != null)
            {
                Spawn(m, root, "Boden", pos, Quaternion.identity, set);
            }
            else
            {
                Box(root, "Boden", pos + Vector3.down * 0.1f, new Vector3(cell, 0.2f, cell), HouseSurface.Floor, set, true);
            }
        }

        // ---- Waende, Tueren, Fenster ----
        foreach (HouseEdge e in bp.edges)
        {
            if (e.floor < 0 || e.floor >= bp.floors)
                continue;

            Vector3 pos = e.axis == 0 ? bp.GridToLocal(e.x + 0.5f, e.z) : bp.GridToLocal(e.x, e.z + 0.5f);
            pos += Vector3.up * (e.floor * fh);

            // Die Aussenseite (+Z des Bausteins) zeigt nach draussen; bei Kanten entlang Z ergibt sich 90/270 Grad.
            Quaternion rot = Quaternion.Euler(0f, bp.EdgeYaw(e), 0f);
            HouseMaterialSet set = bp.GetSet(e.style);
            HouseModule m = kit != null ? kit.Get(e.kind, e.variant) : null;

            if (m != null)
            {
                Spawn(m, root, e.kind.ToString(), pos, rot, set);
            }
            else
            {
                GameObject piece = new GameObject(e.kind.ToString());
                piece.transform.SetParent(root, false);
                piece.transform.localPosition = pos;
                piece.transform.localRotation = rot;
                PlaceholderEdge(piece.transform, e.kind, cell, fh, bp.WallThickness, set);
            }
        }

        BuildRoof(bp, root);
    }

    // ---------- Bausteine ----------

    private static GameObject Spawn(HouseModule module, Transform parent, string name, Vector3 pos, Quaternion rot, HouseMaterialSet set)
    {
        GameObject go = Object.Instantiate(module.gameObject);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localRotation = rot;

        HouseModule m = go.GetComponent<HouseModule>();

        if (m != null)
            m.Apply(set);

        return go;
    }

    private static GameObject Box(Transform parent, string name, Vector3 center, Vector3 size, HouseSurface surface, HouseMaterialSet set, bool collider)
    {
        GameObject g = GameObject.CreatePrimitive(PrimitiveType.Cube);
        g.name = name;
        g.transform.SetParent(parent, false);
        g.transform.localPosition = center;
        g.transform.localScale = size;

        if (!collider)
        {
            Collider c = g.GetComponent<Collider>();

            if (c != null)
                Object.DestroyImmediate(c);
        }

        Material mat = set != null ? set.Get(surface) : null;

        if (mat != null)
            g.GetComponent<Renderer>().sharedMaterial = mat;

        return g;
    }

    // Platzhalter einer Wand / Tuer / eines Fensters (lokal: X entlang der Kante, Y nach oben, Z = Dicke).
    private static void PlaceholderEdge(Transform p, HouseModuleKind kind, float cell, float fh, float th, HouseMaterialSet set)
    {
        switch (kind)
        {
            case HouseModuleKind.Window:
            {
                float ow = Mathf.Min(1.2f, cell * 0.6f);
                float y0 = 0.9f;
                float y1 = Mathf.Min(2.1f, fh - 0.3f);
                float side = (cell - ow) * 0.5f;

                Box(p, "Bruestung", new Vector3(0f, y0 * 0.5f, 0f), new Vector3(cell, y0, th), HouseSurface.Wall, set, true);
                Box(p, "Sturz", new Vector3(0f, (y1 + fh) * 0.5f, 0f), new Vector3(cell, fh - y1, th), HouseSurface.Wall, set, true);
                Box(p, "PfeilerL", new Vector3(-(ow + side) * 0.5f, (y0 + y1) * 0.5f, 0f), new Vector3(side, y1 - y0, th), HouseSurface.Wall, set, true);
                Box(p, "PfeilerR", new Vector3((ow + side) * 0.5f, (y0 + y1) * 0.5f, 0f), new Vector3(side, y1 - y0, th), HouseSurface.Wall, set, true);
                Box(p, "Glas", new Vector3(0f, (y0 + y1) * 0.5f, 0f), new Vector3(ow, y1 - y0, 0.04f), HouseSurface.Glass, set, false);
                break;
            }

            case HouseModuleKind.Door:
            {
                float ow = Mathf.Min(1.1f, cell * 0.6f);
                float y1 = Mathf.Min(2.2f, fh - 0.3f);
                float side = (cell - ow) * 0.5f;

                Box(p, "Sturz", new Vector3(0f, (y1 + fh) * 0.5f, 0f), new Vector3(cell, fh - y1, th), HouseSurface.Wall, set, true);
                Box(p, "PfeilerL", new Vector3(-(ow + side) * 0.5f, y1 * 0.5f, 0f), new Vector3(side, y1, th), HouseSurface.Wall, set, true);
                Box(p, "PfeilerR", new Vector3((ow + side) * 0.5f, y1 * 0.5f, 0f), new Vector3(side, y1, th), HouseSurface.Wall, set, true);
                Box(p, "Tuer", new Vector3(0f, y1 * 0.5f, 0f), new Vector3(ow, y1, 0.06f), HouseSurface.Door, set, false);
                break;
            }

            default:
                Box(p, "Wand", new Vector3(0f, fh * 0.5f, 0f), new Vector3(cell, fh, th), HouseSurface.Wall, set, true);
                break;
        }
    }

    // ---------- Dach ----------

    private static void BuildRoof(HouseBlueprint bp, Transform root)
    {
        if (bp.roofType == HouseRoofType.None)
            return;

        // Oberste Etage mit Zellen
        int top = -1;

        foreach (HouseCell c in bp.cells)
        {
            if (c.floor < bp.floors)
                top = Mathf.Max(top, c.floor);
        }

        if (top < 0)
            return;

        int minX = int.MaxValue, minZ = int.MaxValue, maxX = int.MinValue, maxZ = int.MinValue;

        foreach (HouseCell c in bp.cells)
        {
            if (c.floor != top)
                continue;

            minX = Mathf.Min(minX, c.x);
            minZ = Mathf.Min(minZ, c.z);
            maxX = Mathf.Max(maxX, c.x + 1);
            maxZ = Mathf.Max(maxZ, c.z + 1);
        }

        float ov = bp.roofOverhang;
        Vector3 lo = bp.GridToLocal(minX, minZ);
        Vector3 hi = bp.GridToLocal(maxX, maxZ);
        float y = (top + 1) * bp.FloorHeight;

        HouseMaterialSet set = bp.GetSet(0);
        Material roofMat = set != null ? set.Get(HouseSurface.Roof) : null;
        Material wallMat = set != null ? set.Get(HouseSurface.Wall) : null;

        if (bp.roofType == HouseRoofType.Flat)
        {
            Vector3 center = new Vector3((lo.x + hi.x) * 0.5f, y + bp.roofThickness * 0.5f, (lo.z + hi.z) * 0.5f);
            Vector3 size = new Vector3(hi.x - lo.x + ov * 2f, bp.roofThickness, hi.z - lo.z + ov * 2f);
            Box(root, "Dach", center, size, HouseSurface.Roof, set, true);
            return;
        }

        Mesh mesh = GableMesh(lo.x - ov, hi.x + ov, lo.z - ov, hi.z + ov, y, bp.roofPitch, bp.roofThickness);
        mesh.name = "Dach";

        GameObject go = new GameObject("Dach");
        go.transform.SetParent(root, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;

        MeshRenderer r = go.AddComponent<MeshRenderer>();
        r.sharedMaterials = new Material[] { roofMat, wallMat };

        go.AddComponent<MeshCollider>().sharedMesh = mesh;
    }

    // Satteldach ueber dem Rechteck; der First laeuft entlang der laengeren Seite.
    // Teilmesh 0 = Dachflaechen (oben und unten), Teilmesh 1 = Giebeldreiecke (Wandmaterial).
    private static Mesh GableMesh(float x0, float x1, float z0, float z1, float eaveY, float pitchDeg, float thick)
    {
        float sx = x1 - x0, sz = z1 - z0;
        bool alongX = sx >= sz;
        float len = alongX ? sx : sz;      // Laenge des Firsts
        float span = alongX ? sz : sx;     // Breite quer dazu
        float rise = span * 0.5f * Mathf.Tan(pitchDeg * Mathf.Deg2Rad);

        System.Func<float, float, float, Vector3> P = (l, s, h) =>
            alongX ? new Vector3(x0 + l, eaveY + h, z0 + s) : new Vector3(x0 + s, eaveY + h, z0 + l);

        List<Vector3> verts = new List<Vector3>();
        List<Vector2> uvs = new List<Vector2>();
        List<int> roofTris = new List<int>();
        List<int> wallTris = new List<int>();

        // Dachflaechen oben (zwei Seiten) und Unterseiten
        for (int side = 0; side < 2; side++)
        {
            float s0 = side == 0 ? 0f : span;
            Vector3 a = P(0f, s0, 0f), b = P(len, s0, 0f), c = P(len, span * 0.5f, rise), d = P(0f, span * 0.5f, rise);

            Vector3 n = Vector3.Cross(b - a, d - a).normalized;

            if (n.y < 0f)
                n = -n;

            AddQuad(verts, uvs, roofTris, a, b, c, d, n);

            Vector3 off = -n * thick;
            AddQuad(verts, uvs, roofTris, a + off, b + off, c + off, d + off, -n);
        }

        // Giebeldreiecke
        Vector3 dirEnd = alongX ? Vector3.right : Vector3.forward;
        AddTri(verts, uvs, wallTris, P(0f, 0f, 0f), P(0f, span, 0f), P(0f, span * 0.5f, rise), -dirEnd);
        AddTri(verts, uvs, wallTris, P(len, 0f, 0f), P(len, span, 0f), P(len, span * 0.5f, rise), dirEnd);

        Mesh mesh = new Mesh();
        mesh.SetVertices(verts);
        mesh.SetUVs(0, uvs);
        mesh.subMeshCount = 2;
        mesh.SetTriangles(roofTris, 0);
        mesh.SetTriangles(wallTris, 1);
        mesh.RecalculateNormals();
        mesh.RecalculateTangents();
        mesh.RecalculateBounds();
        return mesh;
    }

    // Viereck a-b-c-d. "hint" = gewuenschte Blickrichtung der Vorderseite (die Reihenfolge wird passend gedreht).
    // Texturkoordinaten in Metern.
    private static void AddQuad(List<Vector3> v, List<Vector2> uv, List<int> tris, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 hint)
    {
        float w = (b - a).magnitude;
        float h = (c - b).magnitude;

        Vector3[] p = { a, b, c, d };
        Vector2[] t = { new Vector2(0f, 0f), new Vector2(w, 0f), new Vector2(w, h), new Vector2(0f, h) };

        bool flip = Vector3.Dot(Vector3.Cross(b - a, c - a), hint) < 0f;
        int[] order = flip ? new int[] { 0, 3, 2, 1 } : new int[] { 0, 1, 2, 3 };
        int start = v.Count;

        for (int i = 0; i < 4; i++)
        {
            v.Add(p[order[i]]);
            uv.Add(t[order[i]]);
        }

        tris.Add(start); tris.Add(start + 1); tris.Add(start + 2);
        tris.Add(start); tris.Add(start + 2); tris.Add(start + 3);
    }

    private static void AddTri(List<Vector3> v, List<Vector2> uv, List<int> tris, Vector3 a, Vector3 b, Vector3 c, Vector3 hint)
    {
        bool flip = Vector3.Dot(Vector3.Cross(b - a, c - a), hint) < 0f;
        Vector3[] p = flip ? new Vector3[] { a, c, b } : new Vector3[] { a, b, c };
        int start = v.Count;

        foreach (Vector3 q in p)
        {
            v.Add(q);

            // Waagerechte Lage entlang des Dreiecks und Hoehe in Metern
            float u = Mathf.Abs(hint.x) > 0.5f ? q.z : q.x;
            uv.Add(new Vector2(u, q.y));
        }

        tris.Add(start); tris.Add(start + 1); tris.Add(start + 2);
    }
}