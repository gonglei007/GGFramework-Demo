Shader "GGFramework/PerformanceLayers" {
    Properties {
        _MainTex ("Texture", 2D) = "white" {}
        _Gain ("Gain", Float) = 1
    }
    SubShader {
        Tags { "Queue" = "Transparent" "DisableBatching" = "True" }
        Pass {
            Cull Off ZWrite Off Blend One One
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float _Gain;
            float4 vert(float4 pos : POSITION) : SV_POSITION { return UnityObjectToClipPos(pos); }
            float4 frag() : SV_Target {
                return float4(0, 0, tex2D(_MainTex, float2(0.5, 0.5)).b * _Gain, 0);
            }
            ENDCG
        }
    }
}
