// Gelaende-Shader (Built-in Render Pipeline).
//
// Mischt die fuenf Materialien weich ineinander:
//  - Wie stark welches Material sichtbar ist, steht pro Eckpunkt im Mesh
//    (Vertex-Farbe: R = Gras, G = Erde, B = Stein, A = Kohle,
//     Eisen kommt aus der zweiten UV-Koordinate).
//  - Die Texturen werden "triplanar" aufgetragen: von allen drei Seiten
//    projiziert und nach Flaechenrichtung gemischt. Dadurch gibt es keine
//    Nahtstellen und keine gedehnten Texturen an steilen Waenden.
Shader "Custom/VoxelTerrain"
{
    Properties
    {
        _GrassTex ("Gras", 2D) = "white" {}
        _DirtTex  ("Erde", 2D) = "white" {}
        _StoneTex ("Stein", 2D) = "white" {}
        _CoalTex  ("Kohle", 2D) = "white" {}
        _IronTex  ("Eisen", 2D) = "white" {}

        // So viele Meter deckt eine Textur-Wiederholung ab.
        _TexScale ("Textur-Groesse (m)", Float) = 1.5

        // Die Gras-Textur wird um diesen Faktor GROEBER aufgetragen (1 = wie die anderen, 3 = dreimal so gross). Wirkt nur auf Gras.
        _GrassScale ("Gras: Textur-Vergroesserung", Float) = 3

        // 1 = sehr weiche Uebergaenge, hoeher = schaerfere Kanten.
        _Sharp ("Schaerfe der Uebergaenge", Range(1, 6)) = 1.8

        // ---- Gegen sichtbare Wiederholung ----
        // Grosse, weiche Helligkeits-/Farbflecken ueber dem ganzen Gelaende (rechnet der Shader selbst, keine Textur noetig).
        // Groesse der Flecken in Metern (kleiner = kleinteiliger).
        _MacroScale ("Flecken: Groesse (m)", Float) = 28
        // Wie stark die Flecken hell/dunkel machen (0 = aus).
        _MacroStrength ("Flecken: Helligkeit", Range(0, 0.6)) = 0.22
        // Wie stark Gras stellenweise trockener/gelblicher wird (0 = aus).
        _DryTint ("Flecken: Trockenheit", Range(0, 1)) = 0.45
        // Gras und Erde werden stellenweise mit einer gedrehten, anders skalierten Kopie der Textur gemischt (0 = aus, 1 = voll).
        _BreakTiling ("Wiederholung aufbrechen", Range(0, 1)) = 1
        // Dasselbe fuer Stein, Kohle und Erz (Felswaende wiederholen sich sonst deutlich).
        _BreakTilingRock ("Fels/Kohle/Erz: Wiederholung aufbrechen", Range(0, 1)) = 1
        // Stellenweise leichte Farbverschiebung des Gesteins (warm/kuehl), 0 = aus.
        _RockTint ("Fels: Farbvariation", Range(0, 0.5)) = 0.18
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" }

        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows vertex:vert
        #pragma target 3.0

        sampler2D _GrassTex;
        sampler2D _DirtTex;
        sampler2D _StoneTex;
        sampler2D _CoalTex;
        sampler2D _IronTex;
        float _TexScale;
        float _GrassScale;
        float _Sharp;
        float _MacroScale;
        float _MacroStrength;
        float _DryTint;
        float _BreakTiling;
        float _BreakTilingRock;
        float _RockTint;

        struct Input
        {
            float3 worldPos;
            float3 worldNormal;
            float4 color : COLOR;   // Gewichte: Gras, Erde, Stein, Kohle
            float ironWeight;       // Gewicht Eisen (aus der 2. UV-Koordinate)
        };

        // Vertex-Funktion: reicht das Eisen-Gewicht an den Pixel-Teil weiter.
        void vert (inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input, o);
            o.ironWeight = v.texcoord1.x;
        }

        // Textur von drei Seiten auftragen und nach Flaechenrichtung mischen.
        // Sparsam: Projektionen mit sehr kleinem Anteil werden nicht gelesen (meist bleibt nur eine, bei flachem Boden
        // die von oben). Das spart bis zu zwei Drittel der Textur-Zugriffe, ohne sichtbaren Unterschied.
        // Die Ableitungen (dx, dy) werden VOR den Verzweigungen berechnet und mit tex2Dgrad benutzt, sonst gibt es in
        // Verzweigungen Fehler bei der Textur-Filterung (Naehte, Flimmern).
        fixed3 Triplanar (sampler2D tex, float3 p, float3 dx, float3 dy, float3 blend)
        {
            fixed3 c = fixed3(0, 0, 0);

            if (blend.x > 0.02) c += tex2Dgrad(tex, p.zy, dx.zy, dy.zy).rgb * blend.x;
            if (blend.y > 0.02) c += tex2Dgrad(tex, p.xz, dx.xz, dy.xz).rgb * blend.y;
            if (blend.z > 0.02) c += tex2Dgrad(tex, p.xy, dx.xy, dy.xy).rgb * blend.z;

            // Die ausgelassenen Anteile gleichmaessig auf den Rest verteilen (Summe bleibt 1).
            float used = (blend.x > 0.02 ? blend.x : 0) + (blend.y > 0.02 ? blend.y : 0) + (blend.z > 0.02 ? blend.z : 0);

            return c / max(used, 0.0001);
        }

        // ---------- Rauschen (rechnet der Shader selbst) ----------

        float Hash21 (float2 p)
        {
            // Gutes Hash ohne sichtbares Raster (nach Dave Hoskins).
            float3 p3 = frac(float3(p.xyx) * 0.1031);
            p3 += dot(p3, p3.yzx + 33.33);
            return frac((p3.x + p3.y) * p3.z);
        }

        // Weiches Wertrauschen, 0 bis 1.
        float VNoise (float2 p)
        {
            float2 i = floor(p);
            float2 f = frac(p);
            f = f * f * (3.0 - 2.0 * f);

            float a = Hash21(i);
            float b = Hash21(i + float2(1, 0));
            float c = Hash21(i + float2(0, 1));
            float d = Hash21(i + float2(1, 1));

            return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
        }

        // Dreht um die Hochachse (Grad egal, feste Drehung von ca. 37 Grad) und streckt.
        float3 RotScale (float3 v)
        {
            const float c = 0.7986;
            const float s = 0.6018;
            return float3(c * v.x - s * v.z, v.y, s * v.x + c * v.z) * 0.41;
        }

        // Wie Triplanar, aber stellenweise (nach grossflaechigem Rauschen m) mit einer gedrehten, groesseren Kopie
        // der Textur gemischt. Zwei Kopien mit unterschiedlichem Takt wiederholen sich zusammen erst nach vielen Metern.
        fixed3 TriplanarVaried (sampler2D tex, float3 p, float3 dx, float3 dy, float3 blend, float m)
        {
            fixed3 a = Triplanar(tex, p, dx, dy, blend);

            if (_BreakTiling < 0.01)
                return a;

            fixed3 b = Triplanar(tex, RotScale(p) + 17.3, RotScale(dx), RotScale(dy), blend);
            return lerp(a, b, m * _BreakTiling);
        }

        // Wie TriplanarVaried, aber mit eigener Staerke fuer Gestein (Stein, Kohle, Erz).
        fixed3 TriplanarRock (sampler2D tex, float3 p, float3 dx, float3 dy, float3 blend, float m)
        {
            fixed3 a = Triplanar(tex, p, dx, dy, blend);

            if (_BreakTilingRock < 0.01)
                return a;

            // Zweite Kopie: anders gedreht (um die Hochachse, plus Vertauschen der Achsen), damit auch Felswaende
            // eine andere Kopie sehen als der Boden.
            float3 q = RotScale(p.zyx) + 41.7;
            float3 qdx = RotScale(dx.zyx);
            float3 qdy = RotScale(dy.zyx);
            fixed3 b = Triplanar(tex, q, qdx, qdy, blend);
            return lerp(a, b, m * _BreakTilingRock);
        }

        void surf (Input IN, inout SurfaceOutputStandard o)
        {
            // Mischung der drei Projektionsrichtungen
            float3 blend = pow(abs(IN.worldNormal), 4);
            blend /= (blend.x + blend.y + blend.z + 0.0001);

            float3 p = IN.worldPos / _TexScale;
            float3 pdx = ddx(p);
            float3 pdy = ddy(p);

            // Grossflaechiges Rauschen: m mischt die Textur-Kopien, macroVar steuert Helligkeit/Trockenheit.
            float2 wp = IN.worldPos.xz;
            // Mischfaktor der zweiten Textur-Kopie: bleibt immer zwischen etwa 0.25 und 0.7 (nie ganz "alt" oder ganz "neu"),
            // und aendert sich ueber mehrere Textur-Wiederholungen hinweg weich. So gibt es keine Flaechen, die ploetzlich
            // das reine alte Muster zeigen, neben Flaechen mit dem reinen neuen.
            float m = 0.25 + 0.45 * (VNoise(wp / (_MacroScale * 0.45) + 3.7) * 0.65 + VNoise(wp / (_MacroScale * 0.17) + 29.1) * 0.35);
            float macroVar = VNoise(wp / _MacroScale) * 0.6 + VNoise(wp / (_MacroScale * 0.31) + 11.1) * 0.4;

            // Mischfaktor und Farbvariation fuer Gestein: Das Rauschen laeuft schraeg durch alle drei Achsen, damit auch
            // senkrechte Felswaende keine Streifen bekommen (die Boden-Variante oben haengt nur von x und z ab).
            float2 rq = float2(IN.worldPos.x + IN.worldPos.z * 0.63, IN.worldPos.y * 1.3 + (IN.worldPos.x - IN.worldPos.z) * 0.37);
            float mRock = 0.2 + 0.6 * (VNoise(rq / (_MacroScale * 0.35) + 7.7) * 0.6 + VNoise(rq / (_MacroScale * 0.13) + 51.3) * 0.4);
            float rockTone = VNoise(rq / (_MacroScale * 0.5) + 91.0);

            // Gewichte der fuenf Materialien; hoehere Schaerfe betont
            // das jeweils staerkste Material.
            float w[5];
            w[0] = IN.color.r;
            w[1] = IN.color.g;
            w[2] = IN.color.b;
            w[3] = IN.color.a;
            w[4] = IN.ironWeight;

            float total = 0;

            for (int i = 0; i < 5; i++)
            {
                w[i] = pow(max(w[i], 0.0001), _Sharp);
                total += w[i];
            }

            // Materialien mit sehr kleinem Anteil werden nicht gelesen. Meist liegen nur ein bis zwei Materialien vor,
            // dann sind es 3 bis 6 statt 15 Textur-Zugriffe pro Pixel.
            fixed3 albedo = fixed3(0, 0, 0);
            float usedWeight = 0;

            // Gras groeber (groessere Wiederholung): Position und Ableitungen durch den Faktor teilen.
            float gs = max(0.1, _GrassScale);
            if (w[0] / total > 0.02) { albedo += TriplanarVaried(_GrassTex, p / gs, pdx / gs, pdy / gs, blend, m) * w[0]; usedWeight += w[0]; }
            if (w[1] / total > 0.02) { albedo += TriplanarVaried(_DirtTex,  p, pdx, pdy, blend, m) * w[1]; usedWeight += w[1]; }
            if (w[2] / total > 0.02) { albedo += TriplanarRock(_StoneTex, p, pdx, pdy, blend, mRock) * w[2]; usedWeight += w[2]; }
            if (w[3] / total > 0.02) { albedo += TriplanarRock(_CoalTex,  p, pdx, pdy, blend, mRock) * w[3]; usedWeight += w[3]; }
            if (w[4] / total > 0.02) { albedo += TriplanarRock(_IronTex,  p, pdx, pdy, blend, mRock) * w[4]; usedWeight += w[4]; }

            albedo /= max(usedWeight, 0.0001);

            // Helle und dunkle Flecken ueber das ganze Gelaende; Gras wird stellenweise trockener (gelblicher).
            float grassShare = w[0] / total;
            float3 dry = float3(1.14, 1.0, 0.72);
            albedo *= lerp(1.0 - _MacroStrength, 1.0 + _MacroStrength, macroVar);
            albedo = lerp(albedo, albedo * dry, saturate((macroVar - 0.45) * 2.2) * _DryTint * grassShare);

            // Gestein: stellenweise leicht warm oder kuehl getoent (nicht bei Gras).
            float rockShare = 1.0 - grassShare;
            float3 warm = float3(1.06, 1.0, 0.9);
            float3 cool = float3(0.92, 0.97, 1.06);
            albedo *= lerp(float3(1, 1, 1), lerp(cool, warm, rockTone), _RockTint * 2.0 * rockShare);

            o.Albedo = albedo;
            o.Metallic = 0;
            o.Smoothness = 0;
            o.Alpha = 1;
        }
        ENDCG
    }

    FallBack "Diffuse"
}