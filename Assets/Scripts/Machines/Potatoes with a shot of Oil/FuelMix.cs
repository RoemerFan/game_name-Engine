using System.Globalization;
using System.Text;
using UnityEngine;

// =====================================================================
//  FuelMix: die ZUSAMMENSETZUNG eines Treibstoffs in Prozent (Massenanteile), aehnlich wie Composition.cs bei Metallen.
//  Sechs Bestandteile:
//    D = Diesel (der nutzbare Anteil fuer Dieselmotoren)
//    B = Benzin (leichter Anteil, fuer Benzinmotoren; im Dieselmotor schaedlich)
//    W = Wachs (Paraffin; verstopft, erschwert das Anspringen)
//    T = Teer (Aromaten; Russ und Ablagerungen, mehr Verschleiss)
//    S = Schwefel (greift den Motor an, dunkler Rauch)
//    H = Wasser (Motor stottert, kann ausgehen)
//
//  Als Text (Speichern, Mehrspieler): "D:88.5,B:4,W:3,T:2.5,S:1,H:1". Leerer Text = Standard-Diesel.
//  Die Wirkung auf einen Motor steht in "Effects". Eigene Zahlen kannst du hier unter "Wirkung" anpassen.
// =====================================================================
public enum FuelEngineKind
{
    Diesel,
    Petrol
}

public struct FuelEffects
{
    public float power;       // Leistungsfaktor (1 = volle Nennleistung)
    public float wear;        // Verschleiss-Faktor (1 = normal, 2 = doppelt so schnell)
    public float smoke;       // Rauchdunkelheit 0 bis 1
    public float stallPerSecond; // Wahrscheinlichkeit pro Sekunde, dass der Motor ausgeht
    public int extraPulls;    // zusaetzliche Reissleinen-Zuege zum Starten
    public float spinUpFactor;   // wie schnell der Motor hochdreht (1 = normal, kleiner = traege)
    public float startFailChance; // Wahrscheinlichkeit, dass ein Startversuch verpufft (0 bis 0,6)
}

public static class FuelMix
{
    public const int D = 0, B = 1, W = 2, T = 3, S = 4, H = 5;
    public const int Count = 6;

    private static readonly string[] ids = { "D", "B", "W", "T", "S", "H" };

    // Standard-Diesel (so wie ihn das Dorf verkauft).
    public static readonly float[] StandardDiesel = { 93f, 2f, 2.5f, 1.5f, 0.5f, 0.5f };

    // Standard-Benzin (fuer spaetere Benzin-Verkaeufer).
    public static readonly float[] StandardPetrol = { 3f, 93f, 1f, 1f, 0.5f, 1.5f };

    // Dichte in kg pro Liter je Bestandteil: D, B, W, T, S, H.
    private static readonly float[] densities = { 0.84f, 0.74f, 0.9f, 1.02f, 1.2f, 1.0f };

    // Dichte der Mischung (kg/l). Die Anteile sind Massenprozent, daher gilt: 1/Dichte = Summe(Anteil / Dichte).
    public static float Density(float[] mix)
    {
        if (mix == null || mix.Length < Count)
            return 0.84f;

        float total = 0f;
        float volume = 0f;

        for (int i = 0; i < Count; i++)
        {
            float w = Mathf.Max(0f, mix[i]);
            total += w;
            volume += w / densities[i];
        }

        return volume > 0.0001f ? total / volume : 0.84f;
    }

    public static float[] Standard()
    {
        return (float[])StandardDiesel.Clone();
    }

    // ---------- Text <-> Werte ----------

    public static float[] Parse(string text)
    {
        if (string.IsNullOrEmpty(text))
            return Standard();

        float[] v = new float[Count];
        bool any = false;

        foreach (string part in text.Split(','))
        {
            int colon = part.IndexOf(':');

            if (colon <= 0)
                continue;

            string id = part.Substring(0, colon).Trim();
            float value;

            if (!float.TryParse(part.Substring(colon + 1), NumberStyles.Float, CultureInfo.InvariantCulture, out value))
                continue;

            for (int i = 0; i < Count; i++)
            {
                if (ids[i] == id)
                {
                    v[i] = Mathf.Max(0f, value);
                    any = true;
                }
            }
        }

        return any ? Normalize(v) : Standard();
    }

    public static string Pack(float[] v)
    {
        StringBuilder sb = new StringBuilder();

        for (int i = 0; i < Count; i++)
        {
            if (i > 0)
                sb.Append(',');

            sb.Append(ids[i]).Append(':').Append(v[i].ToString("0.#", CultureInfo.InvariantCulture));
        }

        return sb.ToString();
    }

    // Auf Summe 100 bringen.
    public static float[] Normalize(float[] v)
    {
        float sum = 0f;

        for (int i = 0; i < Count; i++)
            sum += Mathf.Max(0f, v[i]);

        float[] r = new float[Count];

        if (sum <= 0.0001f)
            return Standard();

        for (int i = 0; i < Count; i++)
            r[i] = Mathf.Max(0f, v[i]) / sum * 100f;

        return r;
    }

    // ---------- Mischen ----------

    // Mischt "add" (Menge addAmount) in "target" (Menge targetAmount). Gewichtet nach Menge.
    public static float[] Mix(float[] target, float targetAmount, float[] add, float addAmount)
    {
        float total = targetAmount + addAmount;

        if (total <= 0.0001f)
            return add != null ? (float[])add.Clone() : Standard();

        float[] r = new float[Count];

        for (int i = 0; i < Count; i++)
        {
            float a = target != null ? target[i] : StandardDiesel[i];
            float b = add != null ? add[i] : StandardDiesel[i];
            r[i] = (a * targetAmount + b * addAmount) / total;
        }

        return r;
    }

    // ---------- Wirkung auf einen Motor ----------

    public static FuelEffects Effects(float[] v, FuelEngineKind engine)
    {
        float main = engine == FuelEngineKind.Diesel ? v[D] : v[B];
        float other = engine == FuelEngineKind.Diesel ? v[B] : v[D];

        FuelEffects e = new FuelEffects();

        // Leistung: der passende Anteil zaehlt voll, der andere Kraftstoff halb, Wachs und Teer brennen schlecht.
        e.power = Mathf.Clamp((main + 0.5f * other + 0.6f * v[W] + 0.5f * v[T] + 0.3f * v[S]) / 100f, 0.3f, 1f);

        // Verschleiss: Schwefel am staerksten, dazu Teer, falscher Kraftstoff, Wasser.
        e.wear = 1f + 0.12f * v[S] + 0.06f * v[T] + 0.05f * Mathf.Max(0f, other - 2f) + 0.02f * v[W] + 0.04f * v[H];

        // Rauch: Teer und Schwefel, etwas Wachs.
        e.smoke = Mathf.Clamp01(v[T] * 0.08f + v[S] * 0.06f + v[W] * 0.02f);

        // Wasser ab 3 % laesst den Motor stottern und ausgehen.
        e.stallPerSecond = v[H] > 3f ? (v[H] - 3f) * 0.003f : 0f;

        // Wachs und Wasser erschweren das Anspringen.
        e.extraPulls = Mathf.RoundToInt(v[W] / 4f + v[H] / 3f);

        // Wachs und Wasser: Der Motor dreht traeger hoch, und mancher Startversuch verpufft.
        float thick = v[W] + v[H] * 1.5f;
        e.spinUpFactor = Mathf.Clamp(1f - thick * 0.05f, 0.35f, 1f);
        e.startFailChance = Mathf.Clamp(thick * 0.03f, 0f, 0.6f);

        return e;
    }

    // ---------- Namen und Anzeige ----------

    // Textschluessel der Sorte (fuer Anzeige und Dorfpreis).
    public static string ClassKey(float[] v)
    {
        if (v[B] >= 60f) return "petrol";
        if (v[B] >= 25f) return "mixed";
        if (v[D] >= 90f && v[S] < 1f && v[W] < 3f && v[T] < 3f) return "premium";
        if (v[D] >= 80f) return "standard";
        if (v[D] >= 65f) return "poor";
        return "waste";
    }

    // Kurzer Anzeigetext, z. B. "Standard-Diesel (Diesel 91 %, Benzin 3 %, Wachs 3 % ...)".
    public static string Describe(float[] v)
    {
        string cls = Loc.T("fuel.class." + ClassKey(v));

        return cls + "\n" + Loc.T("fuel.comp",
            Mathf.RoundToInt(v[D]), Mathf.RoundToInt(v[B]), v[W].ToString("F1"), v[T].ToString("F1"),
            v[S].ToString("F1"), v[H].ToString("F1"));
    }

    // Preisfaktor fuer die Sorte (Dorf zahlt fuer bessere Qualitaet mehr).
    public static float PriceFactor(float[] v)
    {
        switch (ClassKey(v))
        {
            case "premium": return 1.15f;
            case "standard": return 1f;
            case "poor": return 0.7f;
            case "petrol": return 1.1f;
            case "mixed": return 0.6f;
            default: return 0.3f;
        }
    }
}