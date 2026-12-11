// A2 · Material de los zombis que SÍ se oculta con la profundidad del sensor de las Quest 3
// (manos y personas que se ponen delante). Añadido en la revisión A+B.
//
// Cómo funciona: ARShaderOcclusion (en la cámara) publica la profundidad del entorno como textura global
// y activa la palabra clave XR_HARD_OCCLUSION o XR_SOFT_OCCLUSION. Este shader proyecta cada píxel del
// zombi en la imagen de profundidad y, si hay algo real más cerca, baja su alfa (premultiplicado):
// el passthrough se ve a través. En el editor (sin sensor) no hay palabra clave y no se oculta nada.
//
// Iluminación sencilla (Lambert + luz ambiental), suficiente para los zombis estilizados.
// Mantiene _BaseColor, así que el parpadeo blanco de Zombie.cs (MaterialPropertyBlock) sigue funcionando.
Shader "SGI/OccludableLit"
{
    Properties
    {
        _BaseColor ("Color", Color) = (1, 1, 1, 1)
        [Toggle] _ReceiveAmbient ("Luz ambiental", Float) = 1
        _SoftEdge ("Borde suave (fracción de la distancia)", Range(0.005, 0.2)) = 0.04
        _DepthBias ("Margen de profundidad (m)", Range(0, 0.2)) = 0.03
        // Contorno iluminado: ayuda a leer la silueta sobre el passthrough (que es granuloso).
        _RimColor ("Color del contorno", Color) = (0.45, 0.6, 0.35, 1)
        _RimPower ("Dureza del contorno", Range(0.5, 8)) = 3
        // Emisión (ojos): no depende de la luz.
        _EmissionColor ("Emisión", Color) = (0, 0, 0, 1)
        // Plano de recorte (a, b, c, d): se descarta lo que queda detrás (a·x + b·y + c·z + d < 0).
        // Lo usa el zombi al salir de un portal: no se ve la parte que aún está dentro de la pared.
        // A10 · Cercanía: cuando algo se acerca a la cámara se vuelve transparente para no tapar la vista.
        _NearStart ("Transparencia: empieza a (m)", Range(0.2, 3)) = 0.9
        _NearEnd ("Transparencia: mínima a (m)", Range(0.05, 2)) = 0.35
        _NearMinAlpha ("Transparencia: opacidad mínima", Range(0, 1)) = 0.25
        // A10 · Contorno de lo que está tapado por un mueble o una pared (silueta fantasma).
        _OutlineAlpha ("Contorno tapado: opacidad", Range(0, 1)) = 0.55
        [HideInInspector] _ClipPlane ("Plano de recorte", Vector) = (0, 0, 0, 1)
        // Modelo detallado: el color de vértice dice qué parte es (alfa 1 piel, 0,66 camisa, 0,33 pantalón,
        // 0 detalle de color fijo: dientes, sangre, pelo, zapatos) y el RGB la oscurece o la colorea.
        // Las mallas sin color de vértice (blanco) se ven como antes: todo con _BaseColor.
        _ClothColor ("Color de la camisa", Color) = (0.28, 0.22, 0.2, 1)
        _PantsColor ("Color del pantalón", Color) = (0.17, 0.18, 0.22, 1)
        _Mottle ("Manchas de la piel", Range(0, 1)) = 0.35
        [HideInInspector] _Flash ("Destello", Range(0, 1)) = 0
    }

    SubShader
    {
        // Después de los oclusores de la malla (Geometry-10) y de lo opaco.
        Tags { "RenderType" = "Transparent" "Queue" = "AlphaTest+10" "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            Name "ForwardOccludable"
            Tags { "LightMode" = "UniversalForward" }

            // Alfa premultiplicado: con alfa 0 se ve el passthrough.
            Blend One OneMinusSrcAlpha
            ZWrite On
            ZTest LEqual
            Cull Back
            // Marca los píxeles donde el zombi se ve, para que el contorno tapado no los pinte encima.
            Stencil { Ref 1 Comp Always Pass Replace }

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile _ XR_LINEAR_DEPTH
            #pragma multi_compile _ XR_HARD_OCCLUSION XR_SOFT_OCCLUSION

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.xr.arfoundation/Assets/Shaders/Utils.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseColor;
                float _ReceiveAmbient;
                float _SoftEdge;
                float _DepthBias;
                float4 _ClipPlane;
                float4 _RimColor;
                float _RimPower;
                float4 _EmissionColor;
                float _NearStart;
                float _NearEnd;
                float _NearMinAlpha;
                float _OutlineAlpha;
                float4 _ClothColor;
                float4 _PantsColor;
                float _Mottle;
                float _Flash;
            CBUFFER_END

            // 1 = opaco, _NearMinAlpha = pegado a la cara.
            float NearAlpha(float3 positionWS)
            {
                float d = distance(positionWS, GetCameraPositionWS());
                float k = saturate((d - _NearEnd) / max(0.01, _NearStart - _NearEnd));
                return lerp(_NearMinAlpha, 1.0, k);
            }

            #if defined(XR_HARD_OCCLUSION) || defined(XR_SOFT_OCCLUSION)
                TEXTURE2D_ARRAY_FLOAT(_EnvironmentDepthTexture);
                SAMPLER(sampler_EnvironmentDepthTexture);
                float4x4 _EnvironmentDepthProjectionMatrices[2];
                int _IsOcclusionOn;
            #endif

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float4 color : TEXCOORD2;
                float3 positionOS : TEXCOORD3;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes input)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                VertexPositionInputs p = GetVertexPositionInputs(input.positionOS.xyz);
                o.positionCS = p.positionCS;
                o.positionWS = p.positionWS;
                o.normalWS = TransformObjectToWorldNormal(input.normalOS);
                o.color = input.color;
                o.positionOS = input.positionOS.xyz;
                return o;
            }

            // Ruido de valor 3D barato: manchas en la piel y la ropa sin texturas
            float Hash3(float3 p)
            {
                p = frac(p * 0.3183099 + 0.1);
                p *= 17.0;
                return frac(p.x * p.y * p.z * (p.x + p.y + p.z));
            }

            float Noise3(float3 x)
            {
                float3 i = floor(x);
                float3 f = frac(x);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(lerp(Hash3(i), Hash3(i + float3(1, 0, 0)), f.x),
                                 lerp(Hash3(i + float3(0, 1, 0)), Hash3(i + float3(1, 1, 0)), f.x), f.y),
                            lerp(lerp(Hash3(i + float3(0, 0, 1)), Hash3(i + float3(1, 0, 1)), f.x),
                                 lerp(Hash3(i + float3(0, 1, 1)), Hash3(i + float3(1, 1, 1)), f.x), f.y), f.z);
            }

            // Color base según la parte del cuerpo (alfa del color de vértice)
            float3 PartColor(float4 vc, float3 posOS)
            {
                float3 tint = vc.a > 0.83 ? _BaseColor.rgb
                            : vc.a > 0.5 ? _ClothColor.rgb
                            : vc.a > 0.16 ? _PantsColor.rgb
                            : float3(1, 1, 1);
                float3 c = tint * vc.rgb;
                // Manchas: grandes y suaves en la piel, más finas en la ropa (suciedad); nada en los detalles
                float big = Noise3(posOS * 14.0);
                float fine = Noise3(posOS * 45.0);
                float m = vc.a > 0.83 ? (big * 0.7 + fine * 0.3) : (vc.a > 0.16 ? fine : 0.5);
                c *= lerp(1.0, 0.7 + 0.6 * m, _Mottle);
                return lerp(c, float3(1, 1, 1), _Flash);
            }

            // 1 = visible, 0 = tapado por algo real.
            float Visibility(float3 positionWS)
            {
            #if defined(XR_HARD_OCCLUSION) || defined(XR_SOFT_OCCLUSION)
                if (_IsOcclusionOn == 0) return 1.0;

                float4 clip = mul(_EnvironmentDepthProjectionMatrices[unity_StereoEyeIndex], float4(positionWS, 1.0));
                float2 uv = (clip.xy / clip.w + 1.0) * 0.5;
                if (any(uv < 0.0) || any(uv > 1.0)) return 1.0;

                float envRaw = SAMPLE_TEXTURE2D_ARRAY(_EnvironmentDepthTexture, sampler_EnvironmentDepthTexture, uv, unity_StereoEyeIndex).r;
                #if defined(XR_LINEAR_DEPTH)
                    float envLinear = envRaw;
                #else
                    float envLinear = LinearizeDepth(ConvertDepthToSymmetricRange(envRaw));
                #endif
                float sceneLinear = LinearizeDepth(clip.z / clip.w);

                // Margen para que el propio suelo o la pared donde está el zombi no lo corten.
                float diff = envLinear + _DepthBias - sceneLinear;
                #if defined(XR_SOFT_OCCLUSION)
                    // Borde suave proporcional a la distancia (el sensor es menos preciso de lejos).
                    float band = max(0.01, sceneLinear * _SoftEdge);
                    return saturate(diff / band + 0.5);
                #else
                    return diff > 0.0 ? 1.0 : 0.0;
                #endif
            #else
                return 1.0;
            #endif
            }

            half4 frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                clip(dot(float4(input.positionWS, 1.0), _ClipPlane));

                float3 n = normalize(input.normalWS);
                Light mainLight = GetMainLight();
                float ndl = saturate(dot(n, mainLight.direction)) * 0.75 + 0.25; // nunca negro del todo
                float3 ambient = _ReceiveAmbient > 0.5 ? SampleSH(n) * 0.6 : 0;
                float3 rgb = PartColor(input.color, input.positionOS) * (mainLight.color * ndl + ambient);
                float3 v = GetWorldSpaceNormalizeViewDir(input.positionWS);
                float rim = pow(1.0 - saturate(dot(n, v)), _RimPower);
                rgb += _RimColor.rgb * rim * 0.6 + _EmissionColor.rgb;

                float a = _BaseColor.a * Visibility(input.positionWS) * NearAlpha(input.positionWS);
                clip(a - 0.01);
                return half4(rgb * a, a);
            }
            ENDHLSL
        }

        // A10 · Contorno tapado: donde un mueble o una pared (malla oclusora, que escribe profundidad)
        // esconde al zombi se dibuja su silueta con el color de su tipo, para saber dónde está.
        Pass
        {
            Name "OccludedOutline"
            Tags { "LightMode" = "SRPDefaultUnlit" }

            Blend One OneMinusSrcAlpha
            ZWrite Off
            ZTest Greater
            Cull Back
            Stencil { Ref 1 Comp NotEqual }

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseColor;
                float _ReceiveAmbient;
                float _SoftEdge;
                float _DepthBias;
                float4 _ClipPlane;
                float4 _RimColor;
                float _RimPower;
                float4 _EmissionColor;
                float _NearStart;
                float _NearEnd;
                float _NearMinAlpha;
                float _OutlineAlpha;
                float4 _ClothColor;
                float4 _PantsColor;
                float _Mottle;
                float _Flash;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes input)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                VertexPositionInputs p = GetVertexPositionInputs(input.positionOS.xyz);
                o.positionCS = p.positionCS;
                o.positionWS = p.positionWS;
                o.normalWS = TransformObjectToWorldNormal(input.normalOS);
                return o;
            }

            half4 frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                clip(dot(float4(input.positionWS, 1.0), _ClipPlane));

                float3 n = normalize(input.normalWS);
                float3 v = GetWorldSpaceNormalizeViewDir(input.positionWS);
                float rim = pow(1.0 - saturate(dot(n, v)), 1.5);
                // Silueta brillante en los bordes y un relleno tenue para ver la forma entera.
                float a = _OutlineAlpha * (0.3 + 0.7 * rim) * _BaseColor.a;
                return half4(_RimColor.rgb * a * 1.4, a);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
