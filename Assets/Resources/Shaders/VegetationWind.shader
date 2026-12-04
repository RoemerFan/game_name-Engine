// Pflanzen-Shader mit Wind (Built-in Render Pipeline).
// Bewegt Gras, Buesche und Baumkronen leicht im Wind: je hoeher ein Punkt am Objekt liegt, desto staerker schwingt er.
// Unterstuetzt GPU-Instancing und Alpha-Cutout (Gras) und wirft Schatten.
// Gehoert nach Assets/Resources, damit das VegetationSystem ihn laden kann.
Shader "Factocreative/VegetationWind"
{
    Properties
    {
        _Color ("Farbton", Color) = (1, 1, 1, 1)
        _MainTex ("Textur", 2D) = "white" {}
        _Cutoff ("Alpha-Grenze", Range(0, 1)) = 0.5
        _WindStrength ("Wind: Staerke (m)", Float) = 0.1
        _WindSpeed ("Wind: Tempo", Float) = 1.4
        _HeightScale ("Wind: 1 / Hoehe des Objekts", Float) = 1
        _Variation ("Farbe: Helligkeit pro Pflanze (0..1)", Range(0, 1)) = 0.2
        _Dry ("Farbe: trockene Stellen (0..1)", Range(0, 1)) = 0.3
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Rueckseiten (0 = beidseitig sichtbar)", Float) = 2
    }

    SubShader
    {
        Tags { "Queue" = "AlphaTest" "RenderType" = "TransparentCutout" "IgnoreProjector" = "True" }
        Cull [_Cull]

        CGPROGRAM
        #pragma surface surf Lambert vertex:vert addshadow alphatest:_Cutoff
        #pragma multi_compile_instancing
        #pragma target 3.0

        sampler2D _MainTex;
        fixed4 _Color;
        float _WindStrength;
        float _WindSpeed;
        float _HeightScale;
        float _Variation;
        float _Dry;

        // Wird vom VegetationSystem jedes Bild gesetzt: x,y = Windrichtung (Welt X/Z), z = Staerke-Faktor, w = Tempo-Faktor.
        float4 _VegWind;

        struct Input
        {
            float2 uv_MainTex;
            float4 color : COLOR;   // vom Vertex-Teil: Faktor fuer Farbvariation (rgb)
        };

        void vert (inout appdata_full v)
        {
            // Gewicht: unten am Objekt fest, oben beweglich (quadratisch, damit der Fuss ruhig bleibt).
            float w = saturate(v.vertex.y * _HeightScale);
            w *= w;

            // Windphase nach Weltposition: Boeen laufen als Wellen in Windrichtung ueber die Wiese.
            float2 dir = _VegWind.xy;
            float3 wp = mul(unity_ObjectToWorld, float4(v.vertex.xyz, 1)).xyz;
            float along = dot(wp.xz, dir);
            float side = dot(wp.xz, float2(-dir.y, dir.x));
            float t = _Time.y * _WindSpeed * _VegWind.w;
            float gust = sin(t - along * 0.4) + 0.5 * sin(t * 2.3 - along * 0.9 + side * 0.5);

            float3 offset = float3(dir.x, 0, dir.y) * gust * _WindStrength * _VegWind.z * w;
            offset.y -= abs(gust) * 0.15 * _WindStrength * _VegWind.z * w;

            // Farbvariation: Jede Pflanze etwas heller/dunkler (Zufall aus ihrer Position), dazu grosse, weiche
            // "trockene" Flecken der Wiese (gelblicher). Der Wert geht als Vertexfarbe an den Pixel-Teil.
            float3 origin = float3(unity_ObjectToWorld._m03, unity_ObjectToWorld._m13, unity_ObjectToWorld._m23);
            float h = frac(sin(dot(origin.xz, float2(12.9898, 78.233))) * 43758.5453);
            float n = sin(origin.x * 0.045 + 1.3) * sin(origin.z * 0.05) * 0.5 + 0.5;
            n = 0.6 * n + 0.4 * (sin(origin.x * 0.11 + origin.z * 0.08) * 0.5 + 0.5);
            float dry = smoothstep(0.55, 0.9, n) * _Dry;
            float bright = lerp(1.0 - _Variation, 1.0 + _Variation * 0.5, h);
            float3 dryTint = float3(1.25, 1.05, 0.55);
            v.color = float4(lerp(float3(1, 1, 1), dryTint, dry) * bright, 1);

            // Weltverschiebung zurueck in den Objektraum (beruecksichtigt die Skalierung der Instanz).
            v.vertex.xyz += mul((float3x3)unity_WorldToObject, offset);
        }

        void surf (Input IN, inout SurfaceOutput o)
        {
            fixed4 c = tex2D(_MainTex, IN.uv_MainTex) * _Color;
            o.Albedo = c.rgb * IN.color.rgb;
            o.Alpha = c.a;
        }
        ENDCG
    }

    FallBack "Legacy Shaders/Transparent/Cutout/VertexLit"
}