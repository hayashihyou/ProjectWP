// カメラの中心に写れ！ の採点用。プレイヤーを1色でベタ塗りする(光・影・霧なし)。
// 色は CommandBuffer.SetGlobalColor("_MaskColor") で、描くプレイヤーごとに切り替える。
// CameraCenterPhotographer が、写真と同じカメラの向きで小さな画像に描いて、色ごとの点の数を数える
Shader "Hidden/CameraCenter/PhotoMask"
{
    SubShader
    {
        Tags { "RenderType" = "Opaque" }

        Pass
        {
            ZWrite On
            ZTest LEqual
            Cull Off

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            float4 _MaskColor;

            struct appdata
            {
                float4 vertex : POSITION;
            };

            float4 vert(appdata v) : SV_POSITION
            {
                return UnityObjectToClipPos(v.vertex);
            }

            float4 frag() : SV_Target
            {
                return _MaskColor;
            }
            ENDCG
        }
    }
}
