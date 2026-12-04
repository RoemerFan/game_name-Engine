// Gelaende-Shader fuer das Fernsicht-Gelaende (FarTerrain.cs). Gehoert nach Assets/Resources und muss FarTerrain.shader heissen.
//
// Die Grundfarbe kommt aus den Vertexfarben (rgb). Der Alpha-Wert der Vertexfarbe ist der Fels-Anteil (0 = Gras, 1 = Fels).
// In der NAEHE wird zusaetzlich die Gras-/Stein-Textur des echten Gelaendes als Detail daruebergelegt (nur deren
// Abweichung vom Durchschnitt), damit der Uebergang zum echten Gelaende nicht als harte Kante auffaellt.
// Mit _Brightness laesst sich alles live heller/dunkler machen.
Shader "Factocreative/FarTerrain"
{
    Properties
    {
        _GrassTex ("Gras", 2D) = "white" {}
        _StoneTex ("Stein", 2D) = "white" {}
        _GrassAvg ("Gras-Durchschnitt", Vector) = (1,1,1,1)
        _StoneAvg ("Stein-Durchschnitt", Vector) = (1,1,1,1)
        _TexScale ("Textur-Groesse (m)", Float) = 1.5
        _GrassScale ("Gras: Textur-Vergroesserung", Float) = 3
        _MacroScale ("Flecken: Groesse (m)", Float) = 28
        _MacroStrength ("Flecken: Helligkeit", Range(0,0.6)) = 0.22
        _MacroFade ("Flecken blenden aus ab (m)", Float) = 600
        _DetailNear ("Detail bis (m)", Float) = 60
        _DetailFar ("Detail aus ab (m)", Float) = 400
        _DetailStrength ("Detail-Staerke", Range(0,1)) = 1
        _Brightness ("Helligkeit", Float) = 1
        _NearBrightness ("Helligkeit am Uebergang", Float) = 1
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" }
        LOD 200

        CGPROGRAM
        #pragma surface surf Lambert noshadow

        sampler2D _GrassTex;
        sampler2D _StoneTex;
        float4 _GrassAvg;
        float4 _StoneAvg;
        float _TexScale;
        float _GrassScale;
        float _MacroScale;
        float _MacroStrength;
        float _MacroFade;
        float _DetailNear;
        float _DetailFar;
        float _DetailStrength;
        float _Brightness;
        float _NearBrightness;

        struct Input
        {
            float4 color : COLOR;
            float3 worldPos;
        };

        // ---------- Rauschen und Textur wie im echten Gelaende (VoxelTerrain.shader) ----------

        float Hash21 (float2 p)
        {
            float3 p3 = frac(float3(p.xyx) * 0.1031);
            p3 += dot(p3, p3.yzx + 33.33);
            return frac((p3.x + p3.y) * p3.z);
        }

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

        // Textur von oben, mit gedrehter/anders skalierter zweiter Kopie, die stellenweise (m) eingemischt wird:
        // gegen sichtbare Wiederholung.
        float3 SampleVaried (sampler2D tex, float2 uv, float m)
        {
            float3 a = tex2D(tex, uv).rgb;

            const float c = 0.7986;
            const float s = 0.6018;
            float2 uv2 = float2(c * uv.x - s * uv.y, s * uv.x + c * uv.y) * 0.41 + 17.3;
            float3 b = tex2D(tex, uv2).rgb;

            return lerp(a, b, m);
        }

        void surf (Input IN, inout SurfaceOutput o)
        {
            float2 wp = IN.worldPos.xz;
            float gs = max(0.1, _GrassScale);

            // Wiederholung aufbrechen (gleiche Rechnung wie im echten Gelaende)
            float m = 0.25 + 0.45 * (VNoise(wp / (_MacroScale * 0.45) + 3.7) * 0.65 + VNoise(wp / (_MacroScale * 0.17) + 29.1) * 0.35);

            float3 g = SampleVaried(_GrassTex, wp / max(0.01, _TexScale) / gs, m) / max(_GrassAvg.rgb, float3(0.03, 0.03, 0.03));
            float3 r = tex2D(_StoneTex, wp / max(0.01, _TexScale)).rgb / max(_StoneAvg.rgb, float3(0.03, 0.03, 0.03));
            float3 detail = lerp(g, r, saturate(IN.color.a));

            float dist = length(_WorldSpaceCameraPos - IN.worldPos);
            float f = (1.0 - smoothstep(_DetailNear, _DetailFar, dist)) * _DetailStrength;
            detail = lerp(float3(1, 1, 1), detail, f);

            // Helle/dunkle Flecken wie im echten Gelaende; in der Ferne weich ausgeblendet (zu fein, wuerde flimmern).
            float macroVar = VNoise(wp / _MacroScale) * 0.6 + VNoise(wp / (_MacroScale * 0.31) + 11.1) * 0.4;
            float fm = (1.0 - smoothstep(_MacroFade * 0.3, _MacroFade, dist)) * _DetailStrength;
            float macro = lerp(1.0, lerp(1.0 - _MacroStrength, 1.0 + _MacroStrength, macroVar), fm);

            // Am Uebergang (nah) gilt _NearBrightness, weiter weg weich _Brightness.
            float bright = lerp(_NearBrightness, _Brightness, smoothstep(_DetailNear, max(_DetailNear + 1.0, _DetailFar), dist));

            o.Albedo = IN.color.rgb * detail * macro * bright;
            o.Alpha = 1;
        }
        ENDCG
    }

    FallBack "Diffuse"
}