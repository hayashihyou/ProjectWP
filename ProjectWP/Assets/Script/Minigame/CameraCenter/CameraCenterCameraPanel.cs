using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 【テスト用】Play 中に、写真の写り方を画面のパネルで調整する。Tab で開け閉めする。
/// ・開いている間は、撮影用カメラの映像を左上の小窓に出す(画面は俯瞰のまま)
/// ・台1〜6 を切り替えて、台ごとに調整できる
/// ・写真を表示している間に値を変えると、その場で撮り直して結果を見せる
/// ・変えた値は設定アセットに入るので、Play を止めても残る
/// ・「この設定を保存」で、気に入った値を別のアセットとして残し、あとから呼び出せる(保存はエディターだけ)
/// 本番ではこのコンポーネントを外すだけでよい(設定の反映は CameraCenterCameraApplier が行う)。
/// </summary>
public class CameraCenterCameraPanel : MonoBehaviour
{
    private const float PanelWidth = 340f;
    private const float PanelMargin = 10f;

    // この高さの画面でちょうどよい大きさに作り、大きい画面ではパネルも拡大する
    private const float BaseScreenHeight = 720f;

    // 「この設定を保存」で作るアセットの置き場所と名前
    private const string PresetParentFolder = "Assets/ScriptableObjects/CameraCenter";
    private const string PresetFolderName = "Saved";
    private const string PresetFolder = PresetParentFolder + "/" + PresetFolderName;
    private const string PresetName = "カメラ設定";

    // 撮影用カメラの映像を出す小窓の幅(画面の幅に対する割合)と、描く細かさ(px)
    private const float PreviewScreenRatio = 0.36f;
    private const int PreviewTextureWidth = 640;

    private static readonly string[] AspectLabels = { "16:9", "4:3", "1:1" };

    [SerializeField] private CameraCenterCameraApplier cameraApplier;
    [SerializeField] private CameraCenterPhotographer photographer;
    [SerializeField] private CameraCenterPhotoTest photoTest;
    [SerializeField] private CameraCenterPhotoView photoView;

    private CameraCenterCameraSettings settings;
    private CameraCenterCameraSettings defaults;
    private bool isOpen = true;
    private bool showGuide = true;
    private bool isChanged;
    private Vector2 scroll;
    private RenderTexture previewTexture;
    private string[] standLabels;

    // 保存した設定の一覧と、呼び出す直前の値(間違えて呼び出したときに戻す用)
    private readonly List<CameraCenterCameraSettings> presets = new List<CameraCenterCameraSettings>();
    private CameraCenterCameraSettings beforeLoad;
    private bool hasBeforeLoad;
    private bool showPresets;
    private string message = "";

    // ボタンが押されたことの控え。描いている途中で一覧が変わらないように、実際の処理は LateUpdate でする
    private bool saveRequested;
    private CameraCenterCameraSettings loadRequested;
    private int standRequested = -1;

    private float GuiScale
    {
        get { return Mathf.Max(1f, Screen.height / BaseScreenHeight); }
    }

    private void OnEnable()
    {
        BindSettings();
        standLabels = new string[cameraApplier.StandCount];
        for (int i = 0; i < standLabels.Length; i++) standLabels[i] = "台" + (i + 1);

        // 「戻」ボタン用に、初期値のままの設定を1つ作っておく
        defaults = ScriptableObject.CreateInstance<CameraCenterCameraSettings>();
        beforeLoad = ScriptableObject.CreateInstance<CameraCenterCameraSettings>();
        RefreshPresets();
    }

    private void OnDisable()
    {
        UnbindSettings();
        Destroy(defaults);
        Destroy(beforeLoad);
        ReleasePreview();
    }

    /// <summary>
    /// 今の台の設定を、調整する相手にする。
    /// </summary>
    private void BindSettings()
    {
        settings = cameraApplier.Settings;
        settings.Changed += OnSettingsChanged;
    }

    /// <summary>
    /// 調整していた設定から離れる。離れる前に値をファイルに残す。
    /// </summary>
    private void UnbindSettings()
    {
        settings.Changed -= OnSettingsChanged;
#if UNITY_EDITOR
        // 調整した値をファイルに書き込む(この設定アセットだけ)
        UnityEditor.EditorUtility.SetDirty(settings);
        UnityEditor.AssetDatabase.SaveAssetIfDirty(settings);
#endif
    }

    private void OnSettingsChanged()
    {
        isChanged = true;
    }

    private void Update()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard != null && keyboard.tabKey.wasPressedThisFrame) isOpen = !isOpen;

        // パネルが写真に重ならないように、写真を左に寄せる
        photoView.SetRightSpace(isOpen ? (PanelWidth + PanelMargin * 2f) * GuiScale : 0f);
    }

    private void LateUpdate()
    {
        if (standRequested >= 0)
        {
            photoTest.SelectStand(standRequested);
            standRequested = -1;
        }

        // 台が切り替わったら、調整する相手もその台の設定にする
        if (settings != cameraApplier.Settings)
        {
            UnbindSettings();
            BindSettings();
            hasBeforeLoad = false;
        }

        UpdateSettings();
        if (isOpen && !photoTest.IsShowingPhoto) UpdatePreview();
    }

    /// <summary>
    /// パネルで変えた値を反映する。
    /// </summary>
    private void UpdateSettings()
    {
        if (saveRequested)
        {
            saveRequested = false;
            SavePreset();
        }
        if (loadRequested != null)
        {
            LoadPreset(loadRequested);
            loadRequested = null;
        }

        if (isChanged)
        {
            isChanged = false;
            cameraApplier.Apply();
            if (photoTest.IsShowingPhoto) photoTest.Retake();
        }
    }

    private void OnGUI()
    {
        if (isOpen && !photoTest.IsShowingPhoto && previewTexture != null) DrawPreview();

        Matrix4x4 previousMatrix = GUI.matrix;
        GUI.matrix = Matrix4x4.Scale(new Vector3(GuiScale, GuiScale, 1f));
        float screenWidth = Screen.width / GuiScale;
        float screenHeight = Screen.height / GuiScale;

        if (isOpen)
        {
            Rect area = new Rect(screenWidth - PanelWidth - PanelMargin, PanelMargin, PanelWidth, screenHeight - PanelMargin * 2f);
            DrawPanel(area);
        }
        else if (GUI.Button(new Rect(screenWidth - 170f, PanelMargin, 160f, 28f), "カメラ設定 (Tab)"))
        {
            isOpen = true;
        }
        GUI.matrix = previousMatrix;
    }

    private void DrawPanel(Rect area)
    {
        // 後ろが透けて文字が読みにくくならないように、暗い下地を敷く
        DrawRect(area, new Color(0f, 0f, 0f, 0.75f));
        GUILayout.BeginArea(area, GUI.skin.box);

        GUILayout.BeginHorizontal();
        GUILayout.Label("カメラ設定");
        if (GUILayout.Button("閉じる", GUILayout.Width(60f))) isOpen = false;
        GUILayout.EndHorizontal();

        // 調整する台を選ぶ
        int stand = GUILayout.Toolbar(cameraApplier.StandIndex, standLabels);
        if (stand != cameraApplier.StandIndex) standRequested = stand;

        GUILayout.BeginHorizontal();
        if (GUILayout.Button("この設定を保存")) saveRequested = true;
        string listLabel = showPresets ? "調整に戻る" : "保存した設定 (" + presets.Count + ")";
        if (GUILayout.Button(listLabel)) showPresets = !showPresets;
        GUILayout.EndHorizontal();
        GUILayout.Label(message);

        scroll = GUILayout.BeginScrollView(scroll);
        if (showPresets) DrawPresets();
        else DrawSettings();
        GUILayout.EndScrollView();
        GUILayout.EndArea();
    }

    /// <summary>
    /// 保存した設定の一覧。押すとその設定を呼び出す(写真の表示中なら、その設定で撮り直す)。
    /// </summary>
    private void DrawPresets()
    {
        if (presets.Count == 0) GUILayout.Label("まだ保存した設定はありません。");

        foreach (CameraCenterCameraSettings preset in presets)
        {
            if (GUILayout.Button(preset.name)) loadRequested = preset;
        }

        GUILayout.Space(10f);
        GUI.enabled = hasBeforeLoad;
        if (GUILayout.Button("呼び出す前の値に戻す")) loadRequested = beforeLoad;
        GUI.enabled = true;
    }

    /// <summary>
    /// 調整する項目の一覧。
    /// </summary>
    private void DrawSettings()
    {
        GUILayout.Label("■ 位置と向き");
        DrawSlider("高さ", nameof(settings.height), "0.0");
        DrawSlider("上下の向き", nameof(settings.pitch), "0");
        DrawSlider("左右の向き", nameof(settings.yaw), "0");
        DrawSlider("傾き", nameof(settings.roll), "0");

        GUILayout.Label("■ 画角");
        DrawSlider("視野角", nameof(settings.fieldOfView), "0");

        GUILayout.Label("■ ボケ");
        DrawSlider("ボケの強さ", nameof(settings.blurStrength), "0.00");
        DrawSlider("ピントの距離", nameof(settings.focusDistance), "0.0");

        GUILayout.Label("■ 奥のぼかし(ボケの強さが 0 のとき)");
        DrawSlider("ぼかしの強さ", nameof(settings.farBlurStrength), "0.00");
        DrawSlider("ぼけ始める距離", nameof(settings.farBlurStart), "0");
        DrawSlider("最大になる距離", nameof(settings.farBlurEnd), "0");

        GUILayout.Label("■ 色と明るさ");
        DrawSlider("明るさ", nameof(settings.exposure), "0.0");
        DrawSlider("コントラスト", nameof(settings.contrast), "0");
        DrawSlider("色の濃さ", nameof(settings.saturation), "0");
        DrawSlider("色味(青⇔橙)", nameof(settings.temperature), "0");
        DrawSlider("四隅の暗さ", nameof(settings.vignette), "0.00");

        GUILayout.Label("■ 写真の形");
        int aspect = GUILayout.Toolbar((int)settings.photoAspect, AspectLabels);
        if (aspect != (int)settings.photoAspect)
        {
            settings.photoAspect = (CameraCenterPhotoAspect)aspect;
            settings.NotifyChanged();
        }
        DrawSlider("横幅(px)", nameof(settings.photoWidth), "0");
        showGuide = GUILayout.Toggle(showGuide, " 小窓に、中心の線を出す");
    }

    /// <summary>
    /// 今の値を、新しい設定アセットとして保存する。名前は「カメラ設定01」から順番に付ける。
    /// </summary>
    private void SavePreset()
    {
#if UNITY_EDITOR
        if (!UnityEditor.AssetDatabase.IsValidFolder(PresetFolder))
        {
            UnityEditor.AssetDatabase.CreateFolder(PresetParentFolder, PresetFolderName);
        }

        // まだ使われていない番号を探す(前に保存したものは上書きしない)
        int number = 1;
        while (System.IO.File.Exists(GetPresetPath(number))) number++;

        CameraCenterCameraSettings preset = ScriptableObject.CreateInstance<CameraCenterCameraSettings>();
        preset.CopyFrom(settings);
        UnityEditor.AssetDatabase.CreateAsset(preset, GetPresetPath(number));
        UnityEditor.AssetDatabase.SaveAssetIfDirty(preset);

        RefreshPresets();
        message = "「" + preset.name + "」に保存しました";
#else
        message = "保存できるのは Unity エディターだけです";
#endif
    }

    /// <summary>
    /// 設定を呼び出す。保存したアセットは変えず、値だけを今の設定に写す。
    /// </summary>
    private void LoadPreset(CameraCenterCameraSettings preset)
    {
        if (preset == beforeLoad)
        {
            settings.CopyFrom(beforeLoad);
            hasBeforeLoad = false;
            message = "呼び出す前の値に戻しました";
            return;
        }

        beforeLoad.CopyFrom(settings);
        hasBeforeLoad = true;
        settings.CopyFrom(preset);
        message = "「" + preset.name + "」を呼び出しました";
    }

    /// <summary>
    /// 保存した設定の一覧を作り直す。
    /// </summary>
    private void RefreshPresets()
    {
        presets.Clear();
#if UNITY_EDITOR
        if (!UnityEditor.AssetDatabase.IsValidFolder(PresetFolder)) return;

        string[] guids = UnityEditor.AssetDatabase.FindAssets("t:CameraCenterCameraSettings", new[] { PresetFolder });
        foreach (string guid in guids)
        {
            string path = UnityEditor.AssetDatabase.GUIDToAssetPath(guid);
            presets.Add(UnityEditor.AssetDatabase.LoadAssetAtPath<CameraCenterCameraSettings>(path));
        }
        presets.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
#endif
    }

    private static string GetPresetPath(int number)
    {
        return PresetFolder + "/" + PresetName + number.ToString("00") + ".asset";
    }

    /// <summary>
    /// 設定の項目1つ分のスライダー。動かせる範囲は、設定側の [Range] をそのまま使う。
    /// </summary>
    private void DrawSlider(string label, string fieldName, string format)
    {
        FieldInfo field = typeof(CameraCenterCameraSettings).GetField(fieldName);
        RangeAttribute range = field.GetCustomAttribute<RangeAttribute>();
        float current = System.Convert.ToSingle(field.GetValue(settings));

        GUILayout.BeginHorizontal();
        GUILayout.Label(label, GUILayout.Width(95f));
        float next = GUILayout.HorizontalSlider(current, range.min, range.max, GUILayout.ExpandWidth(true));
        GUILayout.Label(current.ToString(format), GUILayout.Width(45f));
        if (GUILayout.Button("戻", GUILayout.Width(28f))) next = System.Convert.ToSingle(field.GetValue(defaults));
        GUILayout.EndHorizontal();

        if (Mathf.Approximately(current, next)) return;

        if (field.FieldType == typeof(int)) field.SetValue(settings, Mathf.RoundToInt(next));
        else field.SetValue(settings, next);
        settings.NotifyChanged();
    }

    /// <summary>
    /// 撮影用カメラの今の映像を、小窓用の RenderTexture に描く。
    /// </summary>
    private void UpdatePreview()
    {
        // 写真の縦横比が変わったら作り直す
        int height = Mathf.RoundToInt(PreviewTextureWidth / settings.AspectRatio);
        if (previewTexture != null && previewTexture.height != height) ReleasePreview();
        if (previewTexture == null) previewTexture = new RenderTexture(PreviewTextureWidth, height, 24);

        photographer.RenderPreview(previewTexture);
    }

    private void ReleasePreview()
    {
        if (previewTexture == null) return;
        previewTexture.Release();
        Destroy(previewTexture);
        previewTexture = null;
    }

    /// <summary>
    /// 撮影用カメラの映像を、左上の小窓に出す(写真には写らない)。
    /// </summary>
    private void DrawPreview()
    {
        float margin = PanelMargin * GuiScale;
        float width = Screen.width * PreviewScreenRatio;
        Rect rect = new Rect(margin, margin, width, width / settings.AspectRatio);
        Color lineColor = new Color(1f, 1f, 1f, 0.7f);

        // 白いふちと映像
        DrawRect(new Rect(rect.x - 2f, rect.y - 2f, rect.width + 4f, rect.height + 4f), Color.white);
        GUI.DrawTexture(rect, previewTexture, ScaleMode.StretchToFill, false);
        if (!showGuide) return;

        // 中心の十字
        DrawRect(new Rect(rect.center.x - 12f, rect.center.y - 1f, 24f, 2f), lineColor);
        DrawRect(new Rect(rect.center.x - 1f, rect.center.y - 12f, 2f, 24f), lineColor);
    }

    private static void DrawRect(Rect rect, Color color)
    {
        Color previous = GUI.color;
        GUI.color = color;
        GUI.DrawTexture(rect, Texture2D.whiteTexture);
        GUI.color = previous;
    }
}
