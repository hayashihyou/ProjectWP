using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// リザルトでプレイヤーのモデルを1位〜4位の順に並べる(リザルトUIシーンに1つ置く)
///
/// ・子に ResultRankSpot(1位〜4位の台)を4つ置く
/// ・表示するときに、このオブジェクトをカメラと同じ位置・向きに合わせる
///   → 台の位置は「カメラから見てどこか」で決まるので、どのミニゲームのステージでも同じ見え方になる
///   (シーンビューで並び方を調整するときは、このオブジェクトを ResultCameraPoint と同じ位置・向きにして見る)
/// ・並べるのはネットワークに関係ない「見た目だけのモデル」。ステージ上の本物のキャラクターは
///   MinigameResultBackground の Hide Players On Result で隠しておく
/// </summary>
public class ResultPlayerLineup : MonoBehaviour
{
    [Header("モデル")]
    [Tooltip("並べるモデル。SM_Chibi_Character.fbx に Animator(ChibiCharacter_Controler)だけ付けたプレハブを作って入れる。" +
             "ネットワーク用のプレハブ(NetworkObject 付き)は使えない")]
    [SerializeField] private GameObject displayModelPrefab;

    [Tooltip("枠(PlayerSlot)が見つからないときに使う色(1P, 2P, 3P, 4P の順)")]
    [SerializeField]
    private Color[] fallbackColors =
    {
        Color.white,
        new Color(0.75f, 0.6f, 1f),
        new Color(0.4f, 0.9f, 1f),
        new Color(0.6f, 1f, 0.2f),
    };

    [Header("カメラ")]
    [Tooltip("並べる基準のカメラ。空なら MainCamera")]
    [SerializeField] private Camera targetCamera;

    [Tooltip("オン = 表示するときにカメラの位置・向きに合わせる。オフ = 置いた場所のまま")]
    [SerializeField] private bool alignToCamera = true;

    [Tooltip("オン = キャラクターをまっすぐ立たせて、カメラの位置のほうを向かせる(カメラ目線)。オフ = 台の向きのまま")]
    [SerializeField] private bool faceCamera = true;

    [Tooltip("オン = カメラの視野角(ミニゲームごとに違う)に合わせて並べる距離を変え、どのミニゲームでも画面上は同じ大きさ・同じ並びにする。" +
             "台(ResultRankSpot)の位置は、下の「基準の視野角」「基準の縦横比」のカメラで見たときの並びとして置く")]
    [SerializeField] private bool fitToCameraView = true;

    [Tooltip("台の並びを決めたときのカメラの視野角(縦)。とめてジャストのカメラ(54)で4人がちょうど収まるように並べてある")]
    [SerializeField, Range(1f, 179f)] private float referenceFieldOfView = 54f;

    [Tooltip("台の並びを決めたときの画面の縦横比(横÷縦)。これより縦長の画面では、横に収まるように遠くに並べる")]
    [SerializeField, Min(0.1f)] private float referenceAspect = 16f / 9f;

    [Tooltip("カメラの引き具合(Fit To Camera View がオンのとき)。1 = 台を置いたとおり / 大きいほど遠くに並べて、キャラクターが小さく写る")]
    [SerializeField, Range(1f, 2f)] private float pullBack = 1.25f;

    [Header("順位ごとのアニメーション")]
    [Tooltip("実際の順位(1位, 2位, 3位, 4位 の順)で再生する Animator のステート名。" +
             "台の順番ではなく順位で選ぶので、同着(例: 1位が2人)のときは2人とも1位のアニメーションになる。" +
             "空欄 or 足りないときは、台(ResultRankSpot)の Animation State を使う")]
    [SerializeField]
    private string[] rankAnimationStates =
    {
        "Result_1st",   // 1位: その場で1回ジャンプ＋両手バンザイ
        "Result_2nd",   // 2位: その場で1回ジャンプ＋右腕を上げて「やったー」
        "Result_3rd",   // 3位: ガッツポーズ
        "Result_4th",   // 4位: がっくし
    };


    [Header("順位ごとのエフェクト")]
    [Tooltip("1位のキャラクターに出すエフェクト(上から降る紙吹雪)。キャラクターの足元に置かれる。空なら出さない")]
    [SerializeField] private GameObject firstPlaceEffect;

    [Tooltip("最下位用のエフェクト(頭のまわりの紫のぐるぐる)。頭について動く。空なら出さない")]
    [SerializeField] private GameObject lastPlaceEffect;

    [Tooltip("何位のときに Last Place Effect を出すか")]
    [SerializeField, Min(1)] private int lastPlaceEffectRank = 4;

    [Tooltip("Last Place Effect を置く位置。頭のボーンからのずれ(y = 上, z = 前)。頭の中心あたりにする")]
    [SerializeField] private Vector3 lastPlaceEffectOffset = new Vector3(0f, 0.55f, 0.2f);


    private readonly List<ResultRankSpot> spots = new List<ResultRankSpot>();
    private MaterialPropertyBlock propertyBlock;


    private void Awake()
    {
        propertyBlock = new MaterialPropertyBlock();

        spots.AddRange(GetComponentsInChildren<ResultRankSpot>(true));
        spots.Sort((a, b) => a.Order.CompareTo(b.Order));
    }


    /// <summary>結果(MinigameInfo.LastResult)の順にモデルを並べる</summary>
    public void Show()
    {
        Clear();

        Camera cam = targetCamera != null ? targetCamera : Camera.main;
        if (alignToCamera && cam != null)
        {
            transform.SetPositionAndRotation(cam.transform.position, cam.transform.rotation);
            if (fitToCameraView) transform.position += cam.transform.forward * GetFitPushDistance(cam);
        }

        if (displayModelPrefab == null)
        {
            Debug.LogWarning("[ResultLineup] Display Model Prefab が空なので、キャラクターを並べられません");
            return;
        }

        Dictionary<int, PlayerSlot> slots = FindPlayerSlots();

        foreach (ResultRankSpot spot in spots)
        {
            // order 番目に良い人がいなければ(3人で遊んだときの4位の台など)、空けておく
            if (!MinigameRanking.TryGetByOrder(spot.Order, out MinigameRankEntry entry)) continue;

            GameObject model = CreateDisplayModel(displayModelPrefab, spot.transform);
            SetLayerRecursively(model, LayerMask.NameToLayer(MinigameResultBackground.CharacterLayerName)); // 背景を暗くしても明るく描かれるように
            ApplyColor(model, GetSlotColor(entry.SlotIndex, slots));
            PlayAnimation(model, GetAnimationState(entry.Rank, spot));

            // 「〇位」の文字の色は、台の順番ではなく実際の順位で決める
            // (同着で「1位,1位,3位,4位」のとき、2番目の台の「1位」も1位の台と同じ色にする)
            ResultRankSpot rankSpot = GetSpot(entry.Rank);
            spot.Show(entry, model, cam, rankSpot != null ? rankSpot.OriginalLabelStyle : (ResultRankSpot.LabelStyle?)null);
            if (faceCamera && cam != null) FaceCamera(model.transform, cam.transform.position);
            SpawnRankEffects(model, entry.Rank);
            Debug.Log($"[ResultLineup] {spot.Order}番目の台: {entry.SlotIndex + 1}P ({entry.Rank}位)");
        }
    }

    // 基準のカメラ(referenceFieldOfView・referenceAspect)で見たときと画面上で同じ並びになるように、
    // 並びをカメラの前へ(マイナスなら手前へ)ずらす距離を返す。
    // 視野角が狭い(望遠の)カメラほど遠くに並べる。距離が k 倍・視野の幅が k 倍なら、画面上の大きさと位置は変わらない
    private float GetFitPushDistance(Camera cam)
    {
        if (spots.Count == 0 || cam.orthographic) return 0f;

        float referenceHalf = Mathf.Tan(referenceFieldOfView * 0.5f * Mathf.Deg2Rad);
        float cameraHalf = Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
        if (cameraHalf <= 0f) return 0f;

        float scale = referenceHalf / cameraHalf;
        if (cam.aspect > 0f && cam.aspect < referenceAspect) scale *= referenceAspect / cam.aspect; // 縦長の画面は横幅で合わせる

        scale *= pullBack; // 引き気味にする

        // 台のカメラからの距離(奥行き)の平均を基準にする
        float depth = 0f;
        foreach (ResultRankSpot spot in spots) depth += spot.transform.localPosition.z;
        depth /= spots.Count;

        return depth * (scale - 1f);
    }

    // 順位に合わせたエフェクトを出す(1位: 紙吹雪 / 最下位: 頭のまわりの紫のぐるぐる)。
    // エフェクトはモデルの子にするので、モデルを消す(Clear)と一緒に消える
    private void SpawnRankEffects(GameObject model, int rank)
    {
        int layer = LayerMask.NameToLayer(MinigameResultBackground.CharacterLayerName); // キャラクターと同じく、暗くした背景の上に明るく描く

        if (rank == 1 && firstPlaceEffect != null)
        {
            GameObject fx = Instantiate(firstPlaceEffect, model.transform);
            fx.transform.localPosition = Vector3.zero;
            fx.transform.localRotation = Quaternion.identity;
            SetLayerRecursively(fx, layer);
        }

        if (rank == lastPlaceEffectRank && lastPlaceEffect != null)
        {
            GameObject fx = Instantiate(lastPlaceEffect, model.transform);
            Animator animator = model.GetComponentInChildren<Animator>();
            Transform head = animator != null && animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.Head) : null;
            ResultEffectFollow follow = fx.AddComponent<ResultEffectFollow>();
            follow.target = head != null ? head : model.transform;
            follow.root = model.transform;
            follow.offset = head != null ? lastPlaceEffectOffset : new Vector3(0f, 1.2f, 0.25f);
            fx.transform.SetPositionAndRotation(follow.target.position + model.transform.rotation * follow.offset, model.transform.rotation);
            SetLayerRecursively(fx, layer);
        }
    }

    // モデルとその子をすべてそのレイヤーにする(レイヤーが無ければ何もしない)
    private static void SetLayerRecursively(GameObject root, int layer)
    {
        if (layer < 0) return;
        foreach (Transform t in root.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;
    }

    // キャラクターをまっすぐ立たせたまま、カメラの位置のほうへ向ける(上下には傾けない)
    private static void FaceCamera(Transform model, Vector3 cameraPosition)
    {
        Vector3 toCamera = cameraPosition - model.position;
        toCamera.y = 0f;
        if (toCamera.sqrMagnitude < 0.0001f) return;
        model.rotation = Quaternion.LookRotation(toCamera, Vector3.up);
    }

    /// <summary>並べたモデルと「〇位」の文字を隠す</summary>
    public void Hide()
    {
        foreach (ResultRankSpot spot in spots)
        {
            spot.Hide();
        }
    }

    /// <summary>並べたモデルを消す</summary>
    public void Clear()
    {
        foreach (ResultRankSpot spot in spots)
        {
            spot.Clear();
        }
    }

    /// <summary>その順番(1始まり)の台を返す。無ければ null</summary>
    public ResultRankSpot GetSpot(int order)
    {
        return spots.Find(spot => spot.Order == order);
    }


    // 枠番号 → PlayerSlot の対応表(キャラクターの色を本物とそろえるため)
    private static Dictionary<int, PlayerSlot> FindPlayerSlots()
    {
        Dictionary<int, PlayerSlot> result = new Dictionary<int, PlayerSlot>();
        foreach (PlayerSlot slot in FindObjectsByType<PlayerSlot>(FindObjectsSortMode.None))
        {
            if (slot.SlotIndex >= 0) result[slot.SlotIndex] = slot;
        }
        return result;
    }

    private Color GetSlotColor(int slotIndex, Dictionary<int, PlayerSlot> slots)
    {
        if (slots.TryGetValue(slotIndex, out PlayerSlot slot)) return slot.SlotColor;
        if (slotIndex >= 0 && slotIndex < fallbackColors.Length) return fallbackColors[slotIndex];
        return Color.white;
    }

    // PlayerCharacterVisual.ApplyColor と同じやり方で色を付ける(マテリアルを複製しない)
    private void ApplyColor(GameObject model, Color color)
    {
        foreach (Renderer r in model.GetComponentsInChildren<Renderer>())
        {
            r.GetPropertyBlock(propertyBlock);
            propertyBlock.SetColor("_BaseColor", color);
            propertyBlock.SetColor("_Color", color);
            r.SetPropertyBlock(propertyBlock);
        }
    }

    // 順位で再生するステート名を決める。設定が無ければ台の設定を使う
    private string GetAnimationState(int rank, ResultRankSpot spot)
    {
        int index = rank - 1;
        if (rankAnimationStates != null && index >= 0 && index < rankAnimationStates.Length && !string.IsNullOrEmpty(rankAnimationStates[index]))
        {
            return rankAnimationStates[index];
        }
        return spot.AnimationState;
    }

    private static void PlayAnimation(GameObject model, string stateName)
    {
        Animator animator = model.GetComponentInChildren<Animator>();
        if (animator == null || animator.runtimeAnimatorController == null) return;

        if (!string.IsNullOrEmpty(stateName) && animator.HasState(0, Animator.StringToHash(stateName)))
        {
            animator.Play(stateName);
        }
        else if (animator.HasState(0, Animator.StringToHash("Idle")))
        {
            animator.Play("Idle");
        }
    }

    // NetworkBehaviour を、ほかのコンポーネントに [RequireComponent] で必要とされていないものから順に消す
    // (先に PlayerCharacterVisual を消そうとすると「PlayerSlot depends on it」のエラーになるため)
    private static void DestroyNetworkBehavioursInOrder(GameObject root)
    {
        List<NetworkBehaviour> remaining = new List<NetworkBehaviour>(root.GetComponentsInChildren<NetworkBehaviour>(true));

        // 1回の周回で1つも消せなければ(循環している場合)、無限ループにならないように抜ける
        bool removedAny = true;
        while (remaining.Count > 0 && removedAny)
        {
            removedAny = false;
            for (int i = remaining.Count - 1; i >= 0; i--)
            {
                NetworkBehaviour target = remaining[i];
                if (target == null) { remaining.RemoveAt(i); continue; }
                if (IsRequiredByOthers(target)) continue;

                DestroyImmediate(target);
                remaining.RemoveAt(i);
                removedAny = true;
            }
        }

        if (remaining.Count > 0)
        {
            Debug.LogWarning($"[ResultLineup] 消せない NetworkBehaviour が {remaining.Count} 個残りました(依存関係が循環しています)");
        }
    }

    // 同じ GameObject のほかのコンポーネントが、[RequireComponent] でこのコンポーネントを必要としているか
    private static bool IsRequiredByOthers(Component target)
    {
        System.Type targetType = target.GetType();
        foreach (Component other in target.GetComponents<Component>())
        {
            if (other == null || other == target) continue;

            object[] attrs = other.GetType().GetCustomAttributes(typeof(RequireComponent), true);
            foreach (RequireComponent req in attrs)
            {
                if (Requires(req.m_Type0, targetType) || Requires(req.m_Type1, targetType) || Requires(req.m_Type2, targetType))
                {
                    return true;
                }
            }
        }
        return false;
    }

    private static bool Requires(System.Type required, System.Type targetType)
    {
        return required != null && required.IsAssignableFrom(targetType);
    }

    /// <summary>
    /// ネットワーク用のキャラクターのプレハブから、見た目だけのモデルを作って spot の子に置く
    /// (通信・操作のスクリプトを外すので、ネットワークには出ない。カメラの中心に写れ の開始前演出の人形でも使う)
    /// </summary>
    public static GameObject CreateDisplayModel(GameObject networkPrefab, Transform spot)
    {
        // 非アクティブの入れ物の下に作ると、Awake/OnEnable が走らない
        GameObject holder = new GameObject("ModelHolder");
        holder.SetActive(false);
        holder.transform.SetParent(spot, false);

        GameObject model = Instantiate(networkPrefab, holder.transform);

        // NetworkBehaviour(PlayerSlot・PlayerCharacterVisualなど)を先に消し、最後にNetworkObjectを消す
        // [RequireComponent] で依存されているもの(PlayerSlot → PlayerCharacterVisual など)は、依存している側から先に消す
        DestroyNetworkBehavioursInOrder(model);
        foreach (NetworkObject o in model.GetComponentsInChildren<NetworkObject>(true)) DestroyImmediate(o);

        // ネットワーク以外の操作系(PlayerMovementなど)が残っていれば止める
        foreach (MonoBehaviour m in model.GetComponentsInChildren<MonoBehaviour>(true)) m.enabled = false;
        CharacterController cc = model.GetComponent<CharacterController>();
        if (cc != null) cc.enabled = false;

        model.transform.SetParent(spot, false);
        Destroy(holder);
        model.SetActive(true);
        return model;
    }
}
