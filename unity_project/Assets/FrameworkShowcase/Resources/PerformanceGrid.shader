Shader "GGFramework/PerformanceGrid" {
    SubShader {
        Tags { "DisableBatching" = "True" }
        Pass {
            Cull Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float4 vert(float4 pos : POSITION) : SV_POSITION { return UnityObjectToClipPos(pos); }
            fixed4 frag() : SV_Target { return fixed4(0.1,0.7,1,1); }
            ENDCG
        }
    }
}
