using System;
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
    Test,   // テスト用：キーを押すと、下で指定した点数で全員同時に再生して動きを確認できる
    Game    // ゲーム用：ゲームのスクリプトから PlayAll(点数の配列) を呼んで再生する
}

/// <summary>
/// 4人分の PointGainAnimation をまとめて同時に再生するコンポーネント。
/// 各プレイヤーごとに PointGainAnimation を1つずつ用意して、players に登録する。
/// </summary>
public class PointGainGroup : MonoBehaviour
{
    [Header("モード")]
    [Tooltip("Test = キーで動きを確認できる\nGame = ゲームのスクリプトから PlayAll() を呼んで再生する")]
    public GroupMode mode = GroupMode.Test;

    [Header("プレイヤー")]
    [Tooltip("プレイヤー1〜4 の PointGainAnimation（合計ポイントと同じ順番で）")]
    public PointGainAnimation[] players = new PointGainAnimation[4];

    [Tooltip("0 点のプレイヤーは演出を出さない")]
    public bool skipZero = true;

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
        if (mode == GroupMode.Test && IsTestKeyPressed())
            PlayTest();
    }

    private bool IsTestKeyPressed()
    {
#if ENABLE_LEGACY_INPUT_MANAGER
        return Input.GetKeyDown(testKey);
#elif ENABLE_INPUT_SYSTEM
        if (Keyboard.current == null) return false;
        string name = testKey.ToString().Replace("Alpha", "Digit").Replace("Return", "Enter");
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
    /// 獲得ポイントを配列で渡して全員同時に再生。例: PlayAll(new int[]{3, 2, 1, 0})
    /// （ゲーム用ではこれを呼ぶ）
    /// </summary>
    public void PlayAll(int[] values)
    {
        for (int i = 0; i < players.Length && i < values.Length; i++)
        {
            if (players[i] == null) continue;
            if (skipZero && values[i] == 0) continue;
            players[i].Play(values[i]);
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
    public void SetCharacters(Transform[] characters)
    {
        for (int i = 0; i < players.Length && i < characters.Length; i++)
            if (players[i] != null) players[i].SetCharacter(characters[i]);
    }
}

#if UNITY_EDITOR
/// <summary>
/// モードに応じて表示を切り替える（同じファイル内なので Editor フォルダは不要）。
///   Test: テスト用の項目（再生キー・テスト点数・リセット）を表示
///   Game: テスト用の項目を隠す
/// </summary>
[CustomEditor(typeof(PointGainGroup))]
public class PointGainGroupInspector : Editor
{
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

            if (isGame && (prop.name == "testKey" || prop.name == "testValues" || prop.name == "resetTotalOnPlay"))
                continue;

            EditorGUILayout.PropertyField(prop, true);
        }

        serializedObject.ApplyModifiedProperties();
    }
}
#endif