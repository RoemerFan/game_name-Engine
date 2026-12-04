using System.Collections.Generic;
using System.Text;
using UnityEngine;

// Uebersichtstafel am Rathaus: zeigt alle offenen Stromauftraege des Dorfes (sortiert nach Zeitpunkt)
// und eine Kurzbilanz (Kunden, Kunden ohne Strom, aktuelle Last). Platzhalter: zwei Pfosten, eine Tafel
// und ein Text, alles entsteht zur Laufzeit. Die Tafel steht vor dem Rathaus (Tuer = +Z des Gebaeudes).
//
// Die Liste enthaelt nur geladene Gebaeude, also die in deiner Naehe.
public class PowerBoard : MonoBehaviour
{
    private const int MaxRows = 8;

    private VillagePlan plan;
    private TextMesh text;
    private float timer;
    private readonly List<HouseConnection> found = new List<HouseConnection>();
    private readonly List<HouseConnection> offers = new List<HouseConnection>();
    private static Material textMaterial;

    public static PowerBoard Create(GameObject building, VillagePlan plan, Vector2 size)
    {
        GameObject go = new GameObject("PowerBoard");
        go.transform.SetParent(building.transform, false);

        // Vor der Tuer, etwas seitlich vom Eingang.
        go.transform.localPosition = new Vector3(size.x * 0.5f - 1.5f, 0f, size.y * 0.5f + 1.6f);
        go.transform.localRotation = Quaternion.identity;

        PowerBoard b = go.AddComponent<PowerBoard>();
        b.plan = plan;
        b.Build();
        return b;
    }

    private static Shader FindShader()
    {
        Shader s = Shader.Find("Standard");
        return s != null ? s : Shader.Find("Diffuse");
    }

    private void Part(string partName, Vector3 pos, Vector3 scale, Color color)
    {
        GameObject g = GameObject.CreatePrimitive(PrimitiveType.Cube);
        g.name = partName;
        g.transform.SetParent(transform, false);
        g.transform.localPosition = pos;
        g.transform.localScale = scale;

        Renderer r = g.GetComponent<Renderer>();
        r.sharedMaterial = new Material(FindShader());
        r.sharedMaterial.color = color;
    }

    private void Build()
    {
        Color wood = new Color(0.32f, 0.23f, 0.15f);
        Color panel = new Color(0.10f, 0.12f, 0.14f);

        Part("PostL", new Vector3(-1.1f, 1.1f, 0f), new Vector3(0.12f, 2.2f, 0.12f), wood);
        Part("PostR", new Vector3(1.1f, 1.1f, 0f), new Vector3(0.12f, 2.2f, 0.12f), wood);
        Part("Panel", new Vector3(0f, 1.55f, 0f), new Vector3(2.5f, 1.3f, 0.08f), panel);

        GameObject t = new GameObject("Text");
        t.transform.SetParent(transform, false);

        // TextMesh ist von hinten lesbar: um 180 Grad gedreht, damit man von vorn (+Z) liest.
        t.transform.localPosition = new Vector3(-1.15f, 2.12f, 0.06f);
        t.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);

        text = t.AddComponent<TextMesh>();
        text.fontSize = 48;
        text.characterSize = 0.02f;
        text.anchor = TextAnchor.UpperRight;   // wegen der 180-Grad-Drehung: oben links auf der Tafel
        text.alignment = TextAlignment.Left;
        text.color = new Color(1f, 0.85f, 0.35f);
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.text = Loc.T("hp.board.title", plan.name);

        MeshRenderer mr = t.GetComponent<MeshRenderer>();

        if (mr != null && text.font != null)
        {
            if (textMaterial == null)
            {
                // Eigene Kopie des Schrift-Materials mit Tiefentest (nie das Original aendern).
                textMaterial = new Material(text.font.material);
                textMaterial.SetInt("unity_GUIZTestMode", (int)UnityEngine.Rendering.CompareFunction.LessEqual);
            }

            mr.sharedMaterial = textMaterial;
        }
    }

    private void Update()
    {
        timer -= Time.deltaTime;

        if (timer > 0f || text == null)
            return;

        timer = 1.5f;

        Camera cam = Camera.main;

        // Weit weg: nichts aktualisieren.
        if (cam != null && (cam.transform.position - transform.position).sqrMagnitude > 50f * 50f)
            return;

        Refresh();
    }

    private void Refresh()
    {
        HouseConnection.Collect(plan.id, found);

        offers.Clear();
        int customers = 0, dark = 0;
        float load = 0f;

        foreach (HouseConnection h in found)
        {
            if (h.HasOffer)
                offers.Add(h);

            if (h.IsCustomer)
                customers++;

            if (h.IsDark)
                dark++;

            load += h.DemandNow;
        }

        offers.Sort((x, y) => x.DueHour.CompareTo(y.DueHour));

        StringBuilder sb = new StringBuilder();
        sb.Append(Loc.T("hp.board.title", plan.name)).Append('\n');

        if (offers.Count == 0)
        {
            sb.Append(Loc.T("hp.board.none")).Append('\n');
        }
        else
        {
            for (int i = 0; i < offers.Count && i < MaxRows; i++)
                sb.Append(offers[i].BoardRow()).Append('\n');

            if (offers.Count > MaxRows)
                sb.Append("+").Append(offers.Count - MaxRows).Append('\n');
        }

        sb.Append(Loc.T("hp.board.summary", customers, dark, load.ToString("F1")));
        text.text = sb.ToString();
    }
}