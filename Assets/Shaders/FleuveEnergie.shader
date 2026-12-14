// Fleuve d'énergie : tubes lumineux le long du corps, parcourus par des FLÈCHES LUMINEUSES allant des pieds aux mains
// (ou des mains aux pieds pendant les phases d'absorption).
// Chaque flèche a une pointe devant, une base large derrière, puis une traîne qui s'efface : son sens se lit
// même sur une image fixe.
// Couleur du sommet : rgb = couleur, a = intensité (activité mesurée).
// uv.x = position pied (0) → main (1), ou -1 pour les foyers de départ et d'arrivée. uv.y = force de la source.
// Le tube passe DANS le corps : sa profondeur est avancée vers la caméra pour rester visible à travers
// le personnage, tout en restant caché par les murs et objets qui sont nettement devant.
Shader "TaiChi/FleuveEnergie"
{
    Properties
    {
        _Luminosite ("Luminosité", Float) = 1.8
        _Opacite ("Opacité maximale", Range(0, 1)) = 0.9
        _Fleches ("Nombre de flèches pied → main", Float) = 2.5
        _Fond ("Éclat du lit du fleuve (entre les flèches)", Range(0, 1)) = 0.45
        _LongueurTete ("Longueur de la pointe (part de l'écart entre flèches)", Range(0.05, 0.4)) = 0.17
        _Elargissement ("Élargissement de la flèche (m)", Float) = 0.045
        _Traine ("Brièveté de la traîne", Float) = 2.5
        _Traversee ("Visible à travers le corps (m)", Float) = 0.35
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+10" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Name "Fleuve"
            Tags { "LightMode" = "UniversalForward" }
            // Alpha pré-multiplié : reste lisible sur la chemise blanche (un additif pur y disparaîtrait)
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _Luminosite, _Opacite, _Fleches, _Fond, _LongueurTete, _Elargissement, _Traine, _Traversee;
            CBUFFER_END
            // Écrites par FleuveEnergie.cs
            float _TC_FleuvePhase;
            float _TC_FleuveSens;    // +1 : pieds → mains, -1 : mains → pieds
            float _TC_FleuveForce;   // 0 pendant le changement de sens (les flèches s'effacent), 1 sinon

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float4 color : COLOR; float2 uv : TEXCOORD0; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 color : COLOR;
                float3 normalWS : TEXCOORD0;
                float3 vueWS : TEXCOORD1;
                float2 uv : TEXCOORD2;
            };

            // Retard sur la pointe de la flèche : 0 à la pointe, augmente vers l'arrière de la flèche
            float Retard (float u) { return frac(_TC_FleuvePhase - _TC_FleuveSens * u * _Fleches); }

            Varyings vert (Attributes v)
            {
                Varyings o;
                float3 n = TransformObjectToWorldNormal(v.normalOS);
                float3 p = TransformObjectToWorld(v.positionOS.xyz);
                if (v.uv.x >= 0.0)
                {
                    // Fer de flèche : mince à la pointe, large à la base, puis retour net à la taille du tube
                    float x = Retard(v.uv.x);
                    float fer = saturate(x / _LongueurTete) * (1.0 - smoothstep(_LongueurTete, _LongueurTete * 1.2, x));
                    // Pas d'élargissement tout au bout (le tube y est coupé : la pointe y formerait un anneau)
                    // ni aux jonctions bassin (0.445) et buste (0.60), où plusieurs tubes se rejoignent
                    fer *= smoothstep(0.01, 0.06, abs(v.uv.x - 0.445)) * smoothstep(0.01, 0.06, abs(v.uv.x - 0.60));
                    p += n * (_Elargissement * fer * v.uv.y * _TC_FleuveForce * (1.0 - smoothstep(0.9, 0.97, v.uv.x)));
                }
                float3 versCamera = GetWorldSpaceViewDir(p);
                float d = length(versCamera);
                o.positionCS = TransformWorldToHClip(p);
                // Même place à l'écran, mais profondeur avancée (sans dépasser la caméra)
                float4 q = TransformWorldToHClip(p + versCamera / max(d, 1e-4) * min(_Traversee, 0.5 * d));
                o.positionCS.z = q.z / q.w * o.positionCS.w;
                o.normalWS = n;
                o.vueWS = versCamera;
                o.color = v.color;
                o.uv = float2(v.uv.x, v.uv.x >= 0.0 ? v.uv.y * _TC_FleuveForce : v.uv.y);
                return o;
            }

            half4 frag (Varyings i) : SV_Target
            {
                // Bord doux : opaque au centre du tube, transparent sur les côtés
                float coeur = saturate(dot(normalize(i.normalWS), normalize(i.vueWS)));
                coeur = smoothstep(0.0, 0.8, coeur);

                float a = saturate(i.color.a * coeur);
                float blanc = 0.0;
                if (i.uv.x >= 0.0)
                {
                    float x = Retard(i.uv.x);
                    float tete = (1.0 - smoothstep(_LongueurTete, _LongueurTete * 1.2, x)) * i.uv.y;
                    float traine = exp(-_Traine * x) * i.uv.y;
                    // Le lit du fleuve garde l'activité mesurée ; les flèches restent lisibles même quand elle est faible
                    float lit = a * _Fond;
                    float fleche = max(tete, traine) * coeur * lerp(0.6, 1.0, i.color.a);
                    a = saturate(max(lit, fleche));
                    blanc = 0.12 * tete;
                }
                float3 rgb = lerp(i.color.rgb, 1.0, blanc);
                // La couverture monte plus vite que l'éclat : les portions calmes restent visibles sur les vêtements clairs
                return half4(rgb * (_Luminosite * a), saturate(a * 2.0) * _Opacite);
            }
            ENDHLSL
        }
    }
}
