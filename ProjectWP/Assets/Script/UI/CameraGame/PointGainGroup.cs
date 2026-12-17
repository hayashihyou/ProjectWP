using System;
using System.Collections.Generic;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
using UnityEngine.InputSystem;
#endif
#if UNITY_EDITOR
using UnityEditor;
#endif

/// <summary>グループの動作モード</summary>
public enum GroupMode
{
    Test,   // テスト用：キーを押すと、testValues の点数で全員同時に再生して動きを確認できる
    Game    // ゲーム用：キャラの位置から点数を決めて再生する（または PlayAll(点数の配列) を呼んで再生する）
}

/// <summary>
/// 4人分の PointGainAnimation をまとめて同時に再生するコンポーネント。
/// 各プレイヤーごとに PointGainAnimation を1つずつ用意して、players に登録する。
///
/// ・配置　：characters（3Dキャラ／オブジェクト）を設定すると、その位置の上に数字が出る
/// ・点数　：センター（画面の中心、または指定オブジェクト）に近く、かつ手前にいるほど高得点
/// ・ずらし：数字が重なるときは、上下・左右にずらして見えるようにする
/// ・キー　：再生キーを設定すると、そのキーで点数を計算して再生できる（None なら無効）
///
/// ※ 数字（PointGainAnimation）は同じ親（同じ Canvas の座標系）の下に置く。
/// </summary>
public class PointGainGroup : MonoBehaviour
{
    [Header("モード")]
    [Tooltip("Test = キーで動きを確認できる\nGame = キャラの位置から点数を決めて再生する")]
    public GroupMode mode = GroupMode.Test;

    [Header("プレイヤー")]
    [Tooltip("プレイヤー1〜4 の PointGainAnimation（合計ポイントと同じ順番で）")]
    public PointGainAnimation[] players = new PointGainAnimation[4];

    [Tooltip("0 点のプレイヤーは演出を出さない")]
    public bool skipZero = true;

    // ───────────────────────── 配置 ─────────────────────────
    [Header("配置（プレイヤーの位置に出す）")]
    [Tooltip("プレイヤー1〜4 のキャラ（3Dオブジェクトでも UI の RectTransform でもOK）。設定すると、その位置の上に数字が出る。\n未設定のプレイヤーは、各 PointGainAnimation の Character Target、それも無ければ今ある位置のまま出る")]
    public Transform[] characters = new Transform[4];
    [Tooltip("3Dキャラの位置を画面に変換するカメラ。点数の計算（奥行き）にも使う。未設定なら Camera.main")]
    public Camera viewCamera;
    [Tooltip("キャラの位置からのずれ（px）。頭の上に出したいときは Y をプラスにする")]
    public Vector2 characterOffset = new Vector2(0f, 80f);

    // ───────────────────────── ずらし ─────────────────────────
    [Header("重なったときのずらし")]
    [Tooltip("ON：数字どうしが重なっているとき、下の量だけずらして見えるようにする")]
    public bool avoidOverlap = true;
    [Tooltip("横方向：これより近いと「重なっている」とみなす距離（px）。数字の横幅くらい")]
    public float overlapWidth = 150f;
    [Tooltip("縦方向：これより近いと「重なっている」とみなす距離（px）。数字の高さくらい")]
    public float overlapHeight = 110f;
    [Tooltip("重なったとき、上下にずらす量（px）。0 なら上下にはずらさない。\n点数が低いほうの数字が、高いほうから離れる向き（上にいるなら上、下にいるなら下）に動く")]
    public float shiftY = 60f;
    [Tooltip("重なったとき、左右にずらす量（px）。0 なら左右にはずらさない。\n点数が低いほうの数字が、高いほうから離れる向き（右にいるなら右、左にいるなら左）に動く")]
    public float shiftX = 0f;
    [Tooltip("ずらしても、まだ重なっているとき、ずらしを繰り返す回数の上限。\n例：10 なら、最大10回までずらし、それでも重なっていたらそこで止める。\n1 にすると、1回ずらすだけで、見直しはしない")]
    public int overlapMaxTries = 10;

    // ───────────────────────── 点数（ゲーム用） ─────────────────────────
    [Header("ゲーム用：点数のつけ方")]
    [Tooltip("センターにするオブジェクト。このオブジェクトが画面（カメラ）の中で見えている位置を、センターとして測る。\n未設定なら、画面の中心をセンターにする")]
    public Transform centerObject;
    [Tooltip("センター（中心）に近く、手前にいる順に出す点数（1番良い → 一番悪い）。0 の人は再生しない")]
    public int[] rankPoints = new int[] { 3, 2, 1, 0 };
    [Tooltip("センターからこの距離（ワールド単位）までは、「センターにいる」とみなして、横のずれを無視する。\n例：1 なら、センターから 1 以内の人どうしは、手前にいる（奥行きが小さい）ほうが高得点。\n0 にすると、少しのずれでも差が出る")]
    public float centerRadius = 1f;
    [Tooltip("センターからの横・縦のずれが、点数にどれだけ効くか（大きいほど、ずれると点数が下がる）")]
    public float centerWeight = 1f;
    [Tooltip("奥行き（カメラからの距離）が、点数にどれだけ効くか（大きいほど、奥にいると点数が下がる）。0 にすると奥行きは無視")]
    public float depthWeight = 1f;

    [Header("ゲーム用：再生キー")]
    [Tooltip("このキーを押すと、キャラの位置から点数を計算して再生する（プルダウンで選択）。\nNone ならキーでは再生しない（ほかのスクリプトから PlayAuto() を呼ぶ場合は None のままでOK）")]
    public KeyCode playKey = KeyCode.None;

    // ───────────────────────── テスト用 ─────────────────────────
    [Header("テスト用")]
    [Tooltip("このキーを押すと全員同時に再生（プルダウンで選択）")]
    public KeyCode testKey = KeyCode.Space;
    [Tooltip("テストで使う獲得ポイント（プレイヤー1〜4 の順）")]
    public int[] testValues = new int[] { 3, 2, 1, 0 };
    [Tooltip("ON：再生のたびに合計ポイントを 0 に戻す（毎回、加算の動きを確認できる）\nOFF：合計が積み上がっていく")]
    public bool resetTotalOnPlay = true;

    private void Awake()
    {
        // グループに登録したアニメーションは、個別の再生キーを無効にする（二重に再生されないように）
        foreach (var p in players)
            if (p != null) p.keyHandledByGroup = true;
    }

    private void Update()
    {
        if (mode == GroupMode.Test && IsKeyPressed(testKey))
            PlayTest();
        else if (mode == GroupMode.Game && IsKeyPressed(playKey))
            PlayAuto();
    }

    private static bool IsKeyPressed(KeyCode keyCode)
    {
        if (keyCode == KeyCode.None) return false;

#if ENABLE_LEGACY_INPUT_MANAGER
        return Input.GetKeyDown(keyCode);
#elif ENABLE_INPUT_SYSTEM
        if (Keyboard.current == null) return false;
        string name = keyCode.ToString()
            .Replace("Alpha", "Digit")
            .Replace("Return", "Enter")
            .Replace("Keypad", "Numpad");
        if (Enum.TryParse(name, out Key key))
        {
            var control = Keyboard.current[key];
            return control != null && control.wasPressedThisFrame;
        }
        return false;
#else
        return false;
#endif
    }

    // ───────────────────────── 再生 ─────────────────────────

    /// <summary>テスト用：testValues の点数で全員同時に再生</summary>
    [ContextMenu("Play Test")]
    public void PlayTest()
    {
        if (resetTotalOnPlay)
        {
            foreach (var p in players)
                if (p != null) p.ResetTotal(0);
        }
        PlayAll(testValues);
    }

    /// <summary>
    /// ゲーム用：キャラの位置（センターからの近さ・奥行き）から点数を計算して、全員同時に再生する。
    /// ほかのスクリプトからも呼べる。
    /// </summary>
    [ContextMenu("Play Auto")]
    public void PlayAuto()
    {
        PlayAll(CalcPoints());
    }

    /// <summary>
    /// 獲得ポイントを配列で渡して全員同時に再生。例: PlayAll(new int[]{3, 2, 1, 0})
    /// characters が設定されていれば、その位置の上に出し、重なるときはずらす。
    /// </summary>
    public void PlayAll(int[] values)
    {
        int n = players.Length;

        // 1) 再生するプレイヤーと、数字を出す位置を決める
        var positions = new Vector2[n];
        var hasPos = new bool[n];
        var playing = new List<int>();

        for (int i = 0; i < n && i < values.Length; i++)
        {
            if (players[i] == null) continue;
            if (skipZero && values[i] == 0) continue;

            playing.Add(i);
            hasPos[i] = TryGetAnchoredPosition(i, out positions[i]);
        }

        // 2) 重なるときはずらす（点数が高いほうは動かさず、低いほうをずらす）
        if (avoidOverlap)
        {
            var order = new List<int>();
            foreach (int i in playing) if (hasPos[i]) order.Add(i);
            order.Sort((a, b) => values[b].CompareTo(values[a])); // 点数が高い順
            SeparateOverlaps(positions, order);
        }

        // 3) 再生
        foreach (int i in playing)
        {
            var p = players[i];

            if (hasPos[i])
            {
                // ここで決めた位置に出したいので、アニメーション側のキャラ追従は一時的に外す
                Transform savedTarget = p.characterTarget;
                p.characterTarget = null;

                ((RectTransform)p.transform).anchoredPosition = positions[i];
                p.Play(values[i]);

                p.characterTarget = savedTarget;
            }
            else
            {
                p.Play(values[i]); // キャラ未設定：アニメーション側の設定（Character Target）に任せる
            }
        }
    }

    /// <summary>各プレイヤー自身の設定（Test なら Points、Game なら TMP）で全員同時に再生</summary>
    [ContextMenu("Play All (各プレイヤーの設定)")]
    public void PlayAll()
    {
        foreach (var p in players)
            if (p != null) p.Play();
    }

    /// <summary>ラウンドごとにキャラが変わるとき、プレイヤーごとの対象キャラを差し替える</summary>
    public void SetCharacters(Transform[] newCharacters)
    {
        for (int i = 0; i < characters.Length && i < newCharacters.Length; i++)
            characters[i] = newCharacters[i];
    }

    /// <summary>センターにするオブジェクトを差し替える（null なら画面の中心）</summary>
    public void SetCenter(Transform newCenter)
    {
        centerObject = newCenter;
    }

    // ───────────────────────── 点数の計算 ─────────────────────────

    /// <summary>
    /// 各プレイヤーの点数を計算して返す（i 番目が、プレイヤー i の点数）。
    ///
    /// ・センターからの横・縦のずれが小さいほど、高得点
    /// ・カメラから見て手前にいる（奥行きが小さい）ほど、高得点
    ///   → 真ん中にいても、後ろや誰かの陰にいる人より、少し横にずれていても手前にいる人のほうが高得点になりうる
    /// 良い順に rankPoints（3, 2, 1, 0）を割り当てる。
    /// </summary>
    public int[] CalcPoints()
    {
        int n = players.Length;
        var cost = new float[n]; // 小さいほど良い

        Camera cam = viewCamera != null ? viewCamera : Camera.main;
        Matrix4x4 view = cam != null ? cam.worldToCameraMatrix : Matrix4x4.identity;

        // センターの位置（カメラから見た平面での位置）。未設定なら画面の中心 = (0, 0)
        Vector2 c = Vector2.zero;
        if (centerObject != null && cam != null)
        {
            Vector3 cv = view.MultiplyPoint3x4(centerObject.position);
            c = new Vector2(cv.x, cv.y);
        }

        for (int i = 0; i < n; i++)
        {
            Transform t = (i < characters.Length) ? characters[i] : null;
            if (t == null) { cost[i] = float.MaxValue; continue; }

            if (t is RectTransform ui)
            {
                // UI の場合：画面上の距離だけで測る（100px を 1 として計算。奥行きは無し）
                Vector2 uiCenter = centerObject != null
                    ? (Vector2)centerObject.position
                    : new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
                float lateralUi = (((Vector2)ui.position) - uiCenter).magnitude * 0.01f;
                cost[i] = Mathf.Max(0f, lateralUi - centerRadius) * centerWeight;
                continue;
            }

            if (cam == null)
            {
                Debug.LogWarning("[PointGainGroup] 点数の計算に使うカメラが見つかりません。View Camera を設定してください。", this);
                cost[i] = float.MaxValue;
                continue;
            }

            // カメラの座標系にして測る（x = 左右、y = 上下、-z = 奥行き）
            Vector3 v = view.MultiplyPoint3x4(t.position);
            float depth = -v.z;
            if (depth <= 0f) { cost[i] = float.MaxValue; continue; } // カメラの後ろ：写っていない

            float lateral = new Vector2(v.x - c.x, v.y - c.y).magnitude;
            cost[i] = Mathf.Max(0f, lateral - centerRadius) * centerWeight + depth * depthWeight;
        }

        // 良い順（コストが小さい順）に点数を割り当てる
        var order = new List<int>(n);
        for (int i = 0; i < n; i++) order.Add(i);
        order.Sort((a, b) => cost[a].CompareTo(cost[b]));

        var result = new int[n];
        for (int rank = 0; rank < n; rank++)
            result[order[rank]] = rank < rankPoints.Length ? rankPoints[rank] : 0;
        return result;
    }

    // ───────────────────────── 配置・ずらし ─────────────────────────

    /// <summary>プレイヤー i のキャラの位置（の上）を、数字を置く座標（anchoredPosition）で返す</summary>
    private bool TryGetAnchoredPosition(int i, out Vector2 anchored)
    {
        anchored = Vector2.zero;
        if (characters == null || i >= characters.Length || characters[i] == null) return false;

        var rt = (RectTransform)players[i].transform;
        Transform target = characters[i];
        Vector3 worldPos;

        if (target is RectTransform uiTarget)
        {
            worldPos = uiTarget.position;
        }
        else
        {
            Camera cam = viewCamera != null ? viewCamera : Camera.main;
            if (cam == null)
            {
                Debug.LogWarning("[PointGainGroup] 3Dキャラの位置変換に使うカメラが見つかりません。View Camera を設定してください。", this);
                return false;
            }

            Vector3 screen = cam.WorldToScreenPoint(target.position);
            if (screen.z < 0f) return false; // カメラの後ろ

            var canvas = rt.GetComponentInParent<Canvas>();
            Camera uiCam = (canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay) ? canvas.worldCamera : null;
            RectTransform area = (rt.parent as RectTransform) ?? rt;
            if (!RectTransformUtility.ScreenPointToWorldPointInRectangle(area, screen, uiCam, out worldPos))
                return false;
        }

        // 一度その位置に置いて、座標（anchoredPosition）を読み取る
        rt.position = worldPos;
        anchored = rt.anchoredPosition + characterOffset;
        return true;
    }

    /// <summary>
    /// order（点数が高い順）に1つずつ置いていき、すでに置いたものと重なるときは、離れる向きにずらす。
    /// 点数が高いほうは動かさず、低いほうをずらす。
    /// ずらしても重なっているときは、重なりがなくなるまで繰り返す（最大 overlapMaxTries 回）。
    /// ずらす量は shiftY（上下）と shiftX（左右）。0 の方向にはずらさない。
    /// </summary>
    private void SeparateOverlaps(Vector2[] positions, List<int> order)
    {
        if (shiftX <= 0f && shiftY <= 0f) return; // どちらも 0 ならずらさない

        for (int k = 1; k < order.Count; k++)
        {
            int idx = order[k];

            for (int tries = 0; tries < overlapMaxTries; tries++)
            {
                // すでに置いたもののうち、いま重なっている相手を1つ探す
                int hit = -1;
                for (int j = 0; j < k; j++)
                {
                    Vector2 d = positions[idx] - positions[order[j]];
                    if (Mathf.Abs(d.x) < overlapWidth && Mathf.Abs(d.y) < overlapHeight)
                    {
                        hit = order[j];
                        break;
                    }
                }
                if (hit < 0) break; // もう重なっていない

                // その相手から離れる向きにずらす（上にいるなら上へ、下にいるなら下へ。左右も同じ）。
                // ぴったり同じ位置のときは 上・右
                Vector2 diff = positions[idx] - positions[hit];
                float dirY = diff.y >= 0f ? 1f : -1f;
                float dirX = diff.x >= 0f ? 1f : -1f;

                if (shiftY > 0f) positions[idx].y += dirY * shiftY;
                if (shiftX > 0f) positions[idx].x += dirX * shiftX;
            }
        }
    }
}

#if UNITY_EDITOR
/// <summary>
/// モードに応じて表示を切り替える（同じファイル内なので Editor フォルダは不要）。
///   Test: テスト用の項目（再生キー・テスト点数・リセット）を表示。ゲーム用の点数・再生キーは隠す
///   Game: ゲーム用の点数・再生キーを表示。テスト用の項目は隠す
/// </summary>
[CustomEditor(typeof(PointGainGroup))]
public class PointGainGroupInspector : Editor
{
    private static readonly HashSet<string> TestOnly = new HashSet<string>
    {
        "testKey", "testValues", "resetTotalOnPlay"
    };

    private static readonly HashSet<string> GameOnly = new HashSet<string>
    {
        "centerObject", "rankPoints", "centerRadius", "centerWeight", "depthWeight", "playKey"
    };

    public override void OnInspectorGUI()
    {
        serializedObject.Update();

        bool isGame = serializedObject.FindProperty("mode").enumValueIndex == (int)GroupMode.Game;

        var prop = serializedObject.GetIterator();
        bool enterChildren = true;
        while (prop.NextVisible(enterChildren))
        {
            enterChildren = false;

            if (prop.propertyPath == "m_Script")
            {
                using (new EditorGUI.DisabledScope(true))
                    EditorGUILayout.PropertyField(prop, true);
                continue;
            }

            if (isGame && TestOnly.Contains(prop.name)) continue;
            if (!isGame && GameOnly.Contains(prop.name)) continue;

            EditorGUILayout.PropertyField(prop, true);
        }

        serializedObject.ApplyModifiedProperties();
    }
}
#endif