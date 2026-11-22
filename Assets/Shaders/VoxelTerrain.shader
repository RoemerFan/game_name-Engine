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

        // 1 = sehr weiche Uebergaenge, hoeher = schaerfere Kanten.
        _Sharp ("Schaerfe der Uebergaenge", Range(1, 6)) = 1.8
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
        float _Sharp;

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

        void surf (Input IN, inout SurfaceOutputStandard o)
        {
            // Mischung der drei Projektionsrichtungen
            float3 blend = pow(abs(IN.worldNormal), 4);
            blend /= (blend.x + blend.y + blend.z + 0.0001);

            float3 p = IN.worldPos / _TexScale;
            float3 pdx = ddx(p);
            float3 pdy = ddy(p);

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

            if (w[0] / total > 0.02) { albedo += Triplanar(_GrassTex, p, pdx, pdy, blend) * w[0]; usedWeight += w[0]; }
            if (w[1] / total > 0.02) { albedo += Triplanar(_DirtTex,  p, pdx, pdy, blend) * w[1]; usedWeight += w[1]; }
            if (w[2] / total > 0.02) { albedo += Triplanar(_StoneTex, p, pdx, pdy, blend) * w[2]; usedWeight += w[2]; }
            if (w[3] / total > 0.02) { albedo += Triplanar(_CoalTex,  p, pdx, pdy, blend) * w[3]; usedWeight += w[3]; }
            if (w[4] / total > 0.02) { albedo += Triplanar(_IronTex,  p, pdx, pdy, blend) * w[4]; usedWeight += w[4]; }

            albedo /= max(usedWeight, 0.0001);

            o.Albedo = albedo;
            o.Metallic = 0;
            o.Smoothness = 0;
            o.Alpha = 1;
        }
        ENDCG
    }

    FallBack "Diffuse"
}