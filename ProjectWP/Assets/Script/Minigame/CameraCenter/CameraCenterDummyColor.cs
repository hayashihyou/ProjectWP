using UnityEngine;

/// <summary>
/// テスト用:ダミーのプレイヤーを 1P〜4P の色に染める。
/// 本物のプレイヤーは PlayerCharacterVisual が色を付けるので、ダミーを置き換えたら消してよい。
/// </summary>
[ExecuteAlways]
public class CameraCenterDummyColor : MonoBehaviour
{
    [Tooltip("体の色")]
    [SerializeField] private Color color = Color.white;

    private void OnEnable()
    {
        ApplyColor();
    }

    private void OnValidate()
    {
        ApplyColor();
    }

    /// <summary>
    /// 子の Renderer すべてに色を付ける(マテリアル本体は書き換えない)。
    /// </summary>
    private void ApplyColor()
    {
        MaterialPropertyBlock block = new MaterialPropertyBlock();
        foreach (Renderer target in GetComponentsInChildren<Renderer>())
        {
            target.GetPropertyBlock(block);
            // URP の Lit は _BaseColor、古いシェーダー用に _Color も
            block.SetColor("_BaseColor", color);
            block.SetColor("_Color", color);
            target.SetPropertyBlock(block);
        }
    }
}
