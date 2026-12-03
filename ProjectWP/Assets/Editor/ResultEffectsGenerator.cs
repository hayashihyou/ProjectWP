// リザルト用の順位エフェクトを生成するエディタースクリプト
// メニュー: Tools/Result Effects/Generate
//
// 生成物:
//   Assets/Art/Effects/Result/T_GloomSwirl.png  … 紫のぐるぐる(白い線＋灰色のふち。色はパーティクルで付ける)
//   Assets/Art/Effects/Result/T_GloomHaze.png   … ふんわりしたもや
//   Assets/Art/Effects/Result/M_Confetti.mat / M_GloomSwirl.mat / M_GloomHaze.mat
//   Assets/Prefabs/Effects/ResultConfetti.prefab … 1位: 上から降る紙吹雪
//   Assets/Prefabs/Effects/ResultGloom.prefab    … 4位: 頭のまわりの紫のぐるぐる
// MinigameResult シーンの ResultPlayerLineup に、上の2つのプレハブを設定する。
//
// 色・量・タイミングを変えたいときは、下の値を変えてもう一度 Generate する。
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class ResultEffectsGenerator
{
    const string ArtFolder = "Assets/Art/Effects/Result";
    const string PrefabFolder = "Assets/Prefabs/Effects";
    const string ResultScenePath = "Assets/Scenes/MinigameResult.unity";

    // ---- 1位: 紙吹雪 ----
    const float ConfettiStartDelay = 1.2f;   // 表示してから降り始めるまで(1位がジャンプするころ)
    const float ConfettiRate = 28f;          // 1秒あたりの枚数(降り続ける量)
    const int ConfettiBurst = 70;            // 降り始めに一気に出す枚数
    const float ConfettiWidth = 1.5f;        // 降らせる幅(m)。台の間隔は2m・頭の幅は約1.4m。隣(2位)にかからないように、1位の頭の幅くらいにする
    static readonly Color[] ConfettiColors =
    {
        new Color(1.00f, 0.30f, 0.35f), // 赤
        new Color(1.00f, 0.85f, 0.20f), // 黄
        new Color(0.25f, 0.65f, 1.00f), // 青
        new Color(0.35f, 0.90f, 0.45f), // 緑
        new Color(1.00f, 0.55f, 0.85f), // ピンク
        new Color(1.00f, 0.60f, 0.20f), // オレンジ
        new Color(0.55f, 0.95f, 1.00f), // 水色
        new Color(1.00f, 1.00f, 1.00f), // 白
    };

    // ---- 4位: 紫のぐるぐる ----
    const float GloomStartDelay = 1.6f;      // 表示してから出始めるまで(4位がうなだれるころ)
    static readonly Color GloomColor = new Color(0.62f, 0.32f, 0.95f);       // ぐるぐるの紫
    static readonly Color GloomHazeColor = new Color(0.45f, 0.20f, 0.70f, 0.22f); // もやの紫(薄く)

    [MenuItem("Tools/Result Effects/Generate")]
    public static void Generate()
    {
        Directory.CreateDirectory(ArtFolder);
        Directory.CreateDirectory(PrefabFolder);

        var swirlTex = SaveTexture(MakeSwirlTexture(256), ArtFolder + "/T_GloomSwirl.png");
        var hazeTex = SaveTexture(MakeHazeTexture(128), ArtFolder + "/T_GloomHaze.png");

        var confettiMat = MakeParticleMaterial(ArtFolder + "/M_Confetti.mat", null, twoSided: true);
        var swirlMat = MakeParticleMaterial(ArtFolder + "/M_GloomSwirl.mat", swirlTex, twoSided: false);
        var hazeMat = MakeParticleMaterial(ArtFolder + "/M_GloomHaze.mat", hazeTex, twoSided: false);

        var confetti = SavePrefab(BuildConfetti(confettiMat), PrefabFolder + "/ResultConfetti.prefab");
        var gloom = SavePrefab(BuildGloom(swirlMat, hazeMat), PrefabFolder + "/ResultGloom.prefab");

        AssignToResultScene(confetti, gloom);
        AssetDatabase.SaveAssets();
        Debug.Log("[ResultEffects] 紙吹雪(1位)と紫のぐるぐる(4位)のエフェクトを生成しました");
    }

    // ================= テクスチャ =================

    // うずまき: 中心から外へ約2回転半。白い線のまわりに灰色のふち(パーティクルの色をかけると、ふちが濃い紫になる)
    static Texture2D MakeSwirlTexture(int size)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        float c = (size - 1) * 0.5f;
        float maxR = size * 0.40f;
        float turns = 2.5f;
        float core = size * 0.035f;     // 白い線の太さ(半分)
        float edge = size * 0.060f;     // ふちを含めた太さ(半分)

        // うずまきの線を細かい点の列にする
        int steps = 900;
        var pts = new Vector2[steps];
        for (int i = 0; i < steps; i++)
        {
            float t = i / (float)(steps - 1);
            float a = t * turns * Mathf.PI * 2f;
            float r = Mathf.Lerp(size * 0.03f, maxR, t);
            pts[i] = new Vector2(c + Mathf.Cos(a) * r, c + Mathf.Sin(a) * r);
        }

        var pixels = new Color[size * size];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            var p = new Vector2(x, y);
            float d = float.MaxValue;
            for (int i = 0; i < steps - 1; i++) d = Mathf.Min(d, DistToSegment(p, pts[i], pts[i + 1]));
            float edgeA = Mathf.Clamp01((edge - d) / 1.5f);       // ふちまで(アンチエイリアス)
            float coreA = Mathf.Clamp01((core - d) / 1.5f);       // 白い芯
            float lum = Mathf.Lerp(0.42f, 1f, coreA);             // ふち = 灰色、芯 = 白
            pixels[y * size + x] = new Color(lum, lum, lum, edgeA);
        }
        tex.SetPixels(pixels);
        tex.Apply();
        return tex;
    }

    // ふんわりした丸(中心が濃く、外へ向かって消える)
    static Texture2D MakeHazeTexture(int size)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        float c = (size - 1) * 0.5f;
        var pixels = new Color[size * size];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float r = new Vector2(x - c, y - c).magnitude / c;
            float a = Mathf.Clamp01(1f - r);
            a = a * a * (3f - 2f * a);
            pixels[y * size + x] = new Color(1f, 1f, 1f, a);
        }
        tex.SetPixels(pixels);
        tex.Apply();
        return tex;
    }

    static float DistToSegment(Vector2 p, Vector2 a, Vector2 b)
    {
        Vector2 ab = b - a;
        float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-6f));
        return (p - (a + ab * t)).magnitude;
    }

    static Texture2D SaveTexture(Texture2D tex, string path)
    {
        File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(path);
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        importer.textureType = TextureImporterType.Default;
        importer.alphaIsTransparency = true;
        importer.mipmapEnabled = true;
        importer.wrapMode = TextureWrapMode.Clamp;
        importer.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    // ================= マテリアル(既存のエフェクトと同じ URP Particles/Unlit・半透明) =================

    static Material MakeParticleMaterial(string path, Texture2D tex, bool twoSided)
    {
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        bool isNew = mat == null;
        if (isNew) mat = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit"));

        mat.SetFloat("_Surface", 1f);         // 半透明
        mat.SetFloat("_Blend", 0f);           // アルファブレンド
        mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        mat.SetFloat("_ZWrite", 0f);
        mat.SetFloat("_Cull", twoSided ? 0f : 2f);   // 紙吹雪は裏返っても見えるように両面
        mat.SetFloat("_ColorMode", 0f);
        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.renderQueue = 3000;
        mat.SetTexture("_BaseMap", tex);
        mat.SetColor("_BaseColor", Color.white);

        if (isNew) AssetDatabase.CreateAsset(mat, path);
        EditorUtility.SetDirty(mat);
        return mat;
    }

    // ================= 1位: 紙吹雪 =================
    // キャラクターの足元を原点に置く前提。画面の上端(台から約3.1m上)の少し上から降らせる

    static GameObject BuildConfetti(Material mat)
    {
        var go = new GameObject("ResultConfetti");
        var emitter = new GameObject("Confetti");
        emitter.transform.SetParent(go.transform, false);
        emitter.transform.localPosition = new Vector3(0f, 3.4f, 0f);
        var ps = emitter.AddComponent<ParticleSystem>();

        var main = ps.main;
        main.duration = 5f;
        main.loop = true;
        main.startDelay = ConfettiStartDelay;
        main.startLifetime = new ParticleSystem.MinMaxCurve(4.5f, 6f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0f, 0.4f);
        main.startSize3D = true;
        main.startSizeX = new ParticleSystem.MinMaxCurve(0.13f, 0.20f);
        main.startSizeY = new ParticleSystem.MinMaxCurve(0.07f, 0.11f);
        main.startSizeZ = 1f;
        main.startRotation3D = true;
        main.startRotationX = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.startRotationY = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.startRotationZ = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        var colors = new Gradient { mode = GradientMode.Fixed };
        var keys = new GradientColorKey[ConfettiColors.Length];
        for (int i = 0; i < keys.Length; i++) keys[i] = new GradientColorKey(ConfettiColors[i], (i + 1f) / keys.Length);
        colors.SetKeys(keys, new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
        main.startColor = new ParticleSystem.MinMaxGradient(colors) { mode = ParticleSystemGradientMode.RandomColor };
        main.gravityModifier = 0.12f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.scalingMode = ParticleSystemScalingMode.Hierarchy;
        main.maxParticles = 600;
        main.playOnAwake = true;

        var emission = ps.emission;
        emission.rateOverTime = ConfettiRate;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0f, ConfettiBurst) });

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(ConfettiWidth, 0.2f, 1.2f);

        // ひらひら: ゆっくり落ちる(空気抵抗で速くなりすぎない)＋左右にゆれる＋くるくる回る
        var limit = ps.limitVelocityOverLifetime;
        limit.enabled = true;
        limit.limit = 0.85f;
        limit.dampen = 0.15f;

        var noise = ps.noise;
        noise.enabled = true;
        noise.separateAxes = true;  // ゆれは縦・前後はそのまま、横(隣の台の方向)だけ弱くする
        noise.strengthX = 0.12f;
        noise.strengthY = 0.3f;
        noise.strengthZ = 0.3f;
        noise.frequency = 0.6f;
        noise.scrollSpeed = 0.4f;
        noise.quality = ParticleSystemNoiseQuality.Medium;

        var rot = ps.rotationOverLifetime;
        rot.enabled = true;
        rot.separateAxes = true;
        rot.x = new ParticleSystem.MinMaxCurve(-7f, 7f);
        rot.y = new ParticleSystem.MinMaxCurve(-5f, 5f);
        rot.z = new ParticleSystem.MinMaxCurve(-4f, 4f);

        var col = ps.colorOverLifetime;
        col.enabled = true;
        var fade = new Gradient();
        fade.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                     new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.85f), new GradientAlphaKey(0f, 1f) });
        col.color = fade;

        var renderer = emitter.GetComponent<ParticleSystemRenderer>();
        renderer.renderMode = ParticleSystemRenderMode.Mesh;
        renderer.mesh = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
        renderer.alignment = ParticleSystemRenderSpace.World;   // 3Dで回転して、裏返ったり細く見えたりする
        renderer.sharedMaterial = mat;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        return go;
    }

    // ================= 4位: 紫のぐるぐる =================
    // 頭の中心あたりを原点に置く前提(ResultPlayerLineup が頭について行かせる)。
    // 頭の上半分のまわりにうずまきが出て、くるくる回りながらゆっくり上へ漂って消える。上にはうっすら紫のもや

    static GameObject BuildGloom(Material swirlMat, Material hazeMat)
    {
        var go = new GameObject("ResultGloom");

        // --- うずまき ---
        var swirlObj = new GameObject("Swirls");
        swirlObj.transform.SetParent(go.transform, false);
        var ps = swirlObj.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.duration = 3f;
        main.loop = true;
        main.startDelay = GloomStartDelay;
        main.startLifetime = new ParticleSystem.MinMaxCurve(2.2f, 2.8f);
        main.startSpeed = 0f;
        main.startSize = new ParticleSystem.MinMaxCurve(0.5f, 0.65f);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.startColor = GloomColor;
        main.simulationSpace = ParticleSystemSimulationSpace.Local;   // うなだれた頭について動く
        main.scalingMode = ParticleSystemScalingMode.Hierarchy;
        main.maxParticles = 12;
        main.playOnAwake = true;

        var emission = ps.emission;
        emission.rateOverTime = 2.4f;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 3) });

        // 頭のまわりの上半分(正面から見て、左上〜真上〜右上)に出す
        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Circle;
        shape.radius = 0.9f;
        shape.radiusThickness = 0f;
        shape.arc = 150f;
        shape.arcMode = ParticleSystemShapeMultiModeValue.PingPong;   // 左上→右上→左上…と順番に出して、左右に均等に並べる
        shape.arcSpeed = 0.45f;
        shape.rotation = new Vector3(0f, 0f, 15f);   // 円の 0°〜150° を左右対称にする(15°〜165°)

        var vel = ps.velocityOverLifetime;
        vel.enabled = true;
        vel.space = ParticleSystemSimulationSpace.Local;
        vel.x = new ParticleSystem.MinMaxCurve(-0.03f, 0.03f);
        vel.y = new ParticleSystem.MinMaxCurve(0.10f, 0.18f);   // ゆっくり上へ
        vel.z = new ParticleSystem.MinMaxCurve(0f, 0f);
        vel.radial = new ParticleSystem.MinMaxCurve(0.04f);    // 少し外へ

        var rot = ps.rotationOverLifetime;
        rot.enabled = true;
        rot.z = new ParticleSystem.MinMaxCurve(1.6f, 2.4f);    // くるくる(ラジアン/秒)

        var size = ps.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
            new Keyframe(0f, 0.4f), new Keyframe(0.25f, 1f), new Keyframe(0.6f, 0.92f), new Keyframe(1f, 1f)));

        var col = ps.colorOverLifetime;
        col.enabled = true;
        var fade = new Gradient();
        fade.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                     new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.18f), new GradientAlphaKey(1f, 0.7f), new GradientAlphaKey(0f, 1f) });
        col.color = fade;

        var r = swirlObj.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Billboard;
        r.sharedMaterial = swirlMat;
        r.sortingFudge = -10f;   // もやより手前に描く
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;

        // --- もや ---
        var hazeObj = new GameObject("Haze");
        hazeObj.transform.SetParent(go.transform, false);
        hazeObj.transform.localPosition = new Vector3(0f, 0.65f, 0f);
        var hz = hazeObj.AddComponent<ParticleSystem>();
        var hmain = hz.main;
        hmain.duration = 3f;
        hmain.loop = true;
        hmain.startDelay = GloomStartDelay;
        hmain.startLifetime = new ParticleSystem.MinMaxCurve(2.5f, 3.2f);
        hmain.startSpeed = 0f;
        hmain.startSize = new ParticleSystem.MinMaxCurve(0.9f, 1.3f);
        hmain.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        hmain.startColor = GloomHazeColor;
        hmain.simulationSpace = ParticleSystemSimulationSpace.Local;
        hmain.scalingMode = ParticleSystemScalingMode.Hierarchy;
        hmain.maxParticles = 8;
        var hem = hz.emission;
        hem.rateOverTime = 1.4f;
        var hshape = hz.shape;
        hshape.shapeType = ParticleSystemShapeType.Sphere;
        hshape.radius = 0.35f;
        var hvel = hz.velocityOverLifetime;
        hvel.enabled = true;
        hvel.space = ParticleSystemSimulationSpace.Local;
        hvel.x = new ParticleSystem.MinMaxCurve(0f, 0f);
        hvel.y = new ParticleSystem.MinMaxCurve(0.05f, 0.1f);
        hvel.z = new ParticleSystem.MinMaxCurve(0f, 0f);
        var hcol = hz.colorOverLifetime;
        hcol.enabled = true;
        var hfade = new Gradient();
        hfade.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.3f), new GradientAlphaKey(1f, 0.6f), new GradientAlphaKey(0f, 1f) });
        hcol.color = hfade;
        var hr = hazeObj.GetComponent<ParticleSystemRenderer>();
        hr.renderMode = ParticleSystemRenderMode.Billboard;
        hr.sharedMaterial = hazeMat;
        hr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        hr.receiveShadows = false;

        return go;
    }

    static GameObject SavePrefab(GameObject go, string path)
    {
        var prefab = PrefabUtility.SaveAsPrefabAsset(go, path);
        Object.DestroyImmediate(go);
        return prefab;
    }

    // ================= リザルトシーンに設定 =================

    static void AssignToResultScene(GameObject confetti, GameObject gloom)
    {
        var scene = EditorSceneManager.GetSceneByPath(ResultScenePath);
        bool wasLoaded = scene.IsValid() && scene.isLoaded;
        if (!wasLoaded) scene = EditorSceneManager.OpenScene(ResultScenePath, OpenSceneMode.Additive);

        bool assigned = false;
        foreach (var root in scene.GetRootGameObjects())
        foreach (var lineup in root.GetComponentsInChildren<ResultPlayerLineup>(true))
        {
            var so = new SerializedObject(lineup);
            so.FindProperty("firstPlaceEffect").objectReferenceValue = confetti;
            so.FindProperty("lastPlaceEffect").objectReferenceValue = gloom;
            so.ApplyModifiedPropertiesWithoutUndo();
            assigned = true;
        }

        if (assigned) EditorSceneManager.SaveScene(scene);
        else Debug.LogWarning("[ResultEffects] MinigameResult シーンに ResultPlayerLineup が見つかりません");
        if (!wasLoaded) EditorSceneManager.CloseScene(scene, true);
    }
}
