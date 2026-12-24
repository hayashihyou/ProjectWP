using UnityEngine;

/// <summary>
/// 待機所で、CPU の枠の台の上に、その枠の色のキャラクターを立たせる。
///
/// 立たせるのは見た目だけの人形(リザルトの整列と同じ作り方)で、通信も操作もしない。
/// 全員が CpuSetupState の同じ値を見て、それぞれの画面に出す。
/// 本物の CPU のキャラクターは、ステージセレクトで CpuPlayerSpawner が出す。
/// </summary>
public class CpuWaitingCharacters : MonoBehaviour
{
    [Tooltip("キャラクターのプレハブ(SM_Chibi_Character)。通信・操作のスクリプトは外して見た目だけにする")]
    [SerializeField] private GameObject characterPrefab;

    [Tooltip("出てくるときの演出(参加したときの煙を使い回す)")]
    [SerializeField] private PlayerJoinPresentation joinPresentation;

    [Tooltip("1P〜4P の色。PlayerSlot の色と同じにする")]
    [SerializeField]
    private Color[] slotColors =
    {
        Color.white,
        new Color(0.75f, 0.6f, 1f),
        new Color(0.4f, 0.9f, 1f),
        new Color(0.6f, 1f, 0.2f),
    };

    [Tooltip("ポヨンと大きくなって出てくる動き(横軸 = 秒、縦軸 = 大きさ)")]
    [SerializeField]
    private AnimationCurve popCurve = new AnimationCurve(
        new Keyframe(0f, 0f), new Keyframe(0.12f, 0f), new Keyframe(0.28f, 1.2f), new Keyframe(0.42f, 0.93f), new Keyframe(0.55f, 1f));

    private const string JoinSoundId = "Common_PlayerJoin";

    private readonly GameObject[] models = new GameObject[PlayerSlotManager.SlotCount];
    private readonly Vector3[] modelScales = new Vector3[PlayerSlotManager.SlotCount];
    private readonly float[] modelAges = new float[PlayerSlotManager.SlotCount];

    private void OnEnable()
    {
        CpuSetupState.Changed += Refresh;
        Refresh();
    }

    private void OnDisable()
    {
        CpuSetupState.Changed -= Refresh;
    }

    private void Refresh()
    {
        CpuSetupState state = CpuSetupState.Instance;
        bool added = false;

        for (int i = 0; i < models.Length; i++)
        {
            bool shouldShow = state != null && state.IsCpuSlot(i);
            if (shouldShow == (models[i] != null)) continue;

            if (shouldShow)
            {
                CreateModel(i);
                added = true;
            }
            else
            {
                Destroy(models[i]);
                models[i] = null;
            }
        }

        // 何体か同時に出てきても、音は1回だけ
        if (added && !SceneLoader.Instance.IsScreenCovered) SoundManager.Instance.PlaySe(JoinSoundId);
    }

    private void CreateModel(int slotIndex)
    {
        Vector3 position = PlayerSlotManager.Instance.GetSpawnPosition(slotIndex);

        GameObject model = ResultPlayerLineup.CreateDisplayModel(characterPrefab, transform);
        model.name = $"CpuCharacter_{slotIndex + 1}P";
        model.transform.SetPositionAndRotation(position, LookAtCamera(position));

        Animator animator = model.GetComponentInChildren<Animator>();
        animator.applyRootMotion = false;
        animator.Play("Idle");

        ApplyColor(model, slotColors[slotIndex]);

        models[slotIndex] = model;
        modelScales[slotIndex] = model.transform.localScale;

        // ステージセレクトから戻ってきたとき(画面が暗い間)は、演出なしで最初から立たせておく
        if (SceneLoader.Instance.IsScreenCovered)
        {
            modelAges[slotIndex] = float.MaxValue;
            return;
        }

        modelAges[slotIndex] = 0f;
        model.transform.localScale = Vector3.zero;

        if (joinPresentation != null) joinPresentation.Present(slotIndex, slotColors[slotIndex], null);
    }

    private void Update()
    {
        for (int i = 0; i < models.Length; i++)
        {
            if (models[i] == null) continue;

            modelAges[i] += Time.deltaTime;
            models[i].transform.localScale = modelScales[i] * popCurve.Evaluate(modelAges[i]);
        }
    }

    // 体が前後に傾かないように、左右の向きだけカメラに合わせる(PlayerSlot と同じ)
    private static Quaternion LookAtCamera(Vector3 position)
    {
        Camera mainCamera = Camera.main;
        if (mainCamera == null) return Quaternion.identity;

        Vector3 toCamera = mainCamera.transform.position - position;
        toCamera.y = 0f;
        return toCamera.sqrMagnitude < 0.0001f ? Quaternion.identity : Quaternion.LookRotation(toCamera);
    }

    private static void ApplyColor(GameObject model, Color color)
    {
        var block = new MaterialPropertyBlock();
        foreach (Renderer r in model.GetComponentsInChildren<Renderer>(true))
        {
            r.GetPropertyBlock(block);
            block.SetColor("_BaseColor", color);
            block.SetColor("_Color", color);
            r.SetPropertyBlock(block);
        }
    }
}
