using UnityEngine;

/// <summary>
/// リザルトのエフェクトを、キャラクターの体の一部(頭など)の位置について行かせる。
/// 位置だけ追いかけ、向きはキャラクター全体(root)の向きにそろえる(頭のボーンの回転には影響されない)。
/// ResultPlayerLineup がエフェクトを出すときに自動で付ける。
/// </summary>
public class ResultEffectFollow : MonoBehaviour
{
    [Tooltip("追いかけるもの(頭のボーンなど)")]
    public Transform target;

    [Tooltip("向きの基準(キャラクターの一番上)。オフセットはこの向きで測る")]
    public Transform root;

    [Tooltip("target からのずれ(root の向きで。y = 上, z = 前)")]
    public Vector3 offset;

    private void LateUpdate()
    {
        if (target == null || root == null) return;
        transform.SetPositionAndRotation(target.position + root.rotation * offset, root.rotation);
    }
}
