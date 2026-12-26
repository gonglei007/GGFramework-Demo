Shader "GGFramework/MotionMask" {
    Properties { _Color ("Mask", Color) = (1,1,1,1) }
    SubShader {
        Pass {
            Cull Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            fixed4 _Color;
            float4 vert(float4 p : POSITION) : SV_POSITION { return UnityObjectToClipPos(p); }
            fixed4 frag() : SV_Target { return _Color; }
            ENDCG
        }
    }
}
