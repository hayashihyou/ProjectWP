// パンチのヒットエフェクトを生成するエディタースクリプト
// メニュー: Tools/Punch Hit Effect/Generate
//
// 生成物:
//   Assets/Art/Effects/PunchHit/T_PunchBurst.png   … 白いギザギザ(中は薄い黄色)
//   Assets/Art/Effects/PunchHit/T_PunchStar.png    … 白い★(色はパーティクルで付ける)
//   Assets/Art/Effects/PunchHit/M_PunchBurst.mat / M_PunchStar.mat
//   Assets/Resources/Effects/PunchHitEffect.prefab … PunchHitEffect が自動で読み込んで使う
//
// 形・色・時間を変えたいときは、下の値を変えてもう一度 Generate する。
// 出す場所・大きさ・★の飛び方は、プレハブの PunchHitEffect コンポーネントで調整する(Generate し直すと初期値に戻る)。
using System.IO;
using UnityEditor;
using UnityEngine;

public static class PunchHitEffectGenerator
{
    const string ArtFolder = "Assets/Art/Effects/PunchHit";
    const string PrefabFolder = "Assets/Resources/Effects";

    // ---- ギザギザ ----
    const int BurstSpikes = 5;                 // トゲの数
    const float BurstInnerRatio = 0.5f;        // トゲの根元の太さ(トゲの先を1としたとき)
    const float BurstLongSpike = 1.15f;        // 1本おきにトゲを長くする倍率(形に強弱をつける)
    const float BurstCoreRatio = 0.55f;        // 中の薄い黄色の大きさ(外側を1としたとき)
    static readonly Color BurstColor = Color.white;
    static readonly Color BurstCoreColor = new Color(1f, 0.953f, 0.69f);   // 薄い黄色(#FFF3B0)
    const float BurstLifetime = 0.18f;         // 表示時間(秒)
    const float BurstGrowTime = 0.04f;         // 0.6倍から実物大まで大きくなる時間(秒)
    const float BurstHoldTime = 0.05f;         // 消え始めるまでの時間(秒)

    // ---- ★ ----
    const float StarInnerRatio = 0.45f;        // ★のへこみの深さ(先を1としたとき)
    static readonly Color StarColor = new Color(1f, 0.878f, 0.4f);         // 黄色(#FFE066)
    const float StarLifetime = 0.25f;          // 表示時間(秒)
    const float StarEndSize = 0.6f;            // 消えるときの大きさ(出たときを1としたとき)
    const float StarSpin = 5f;                 // 回る速さ(ラジアン/秒)

    [MenuItem("Tools/Punch Hit Effect/Generate")]
    public static void Generate()
    {
        Directory.CreateDirectory(ArtFolder);
        Directory.CreateDirectory(PrefabFolder);

        var burstTex = SaveTexture(MakeBurstTexture(256), ArtFolder + "/T_PunchBurst.png");
        var starTex = SaveTexture(MakeStarTexture(128), ArtFolder + "/T_PunchStar.png");

        var burstMat = MakeParticleMaterial(ArtFolder + "/M_PunchBurst.mat", burstTex);
        var starMat = MakeParticleMaterial(ArtFolder + "/M_PunchStar.mat", starTex);

        var go = new GameObject("PunchHitEffect");
        var effect = go.AddComponent<PunchHitEffect>();
        var burst = BuildBurst(go.transform, burstMat);
        var stars = BuildStars(go.transform, starMat);

        var so = new SerializedObject(effect);
        so.FindProperty("burst").objectReferenceValue = burst;
        so.FindProperty("stars").objectReferenceValue = stars;
        so.ApplyModifiedPropertiesWithoutUndo();

        PrefabUtility.SaveAsPrefabAsset(go, PrefabFolder + "/PunchHitEffect.prefab");
        Object.DestroyImmediate(go);
        AssetDatabase.SaveAssets();
        Debug.Log("[PunchHitEffect] パンチのヒットエフェクトを生成しました");
    }

    // ================= テクスチャ =================

    // 白いギザギザの中に、小さい薄い黄色のギザギザを重ねる
    static Texture2D MakeBurstTexture(int size)
    {
        Vector2[] outer = MakeStarPolygon(BurstSpikes, BurstInnerRatio, BurstLongSpike, 1f);
        Vector2[] core = MakeStarPolygon(BurstSpikes, BurstInnerRatio, BurstLongSpike, BurstCoreRatio);

        return Rasterize(size, p =>
        {
            float outerCover = Coverage(p, outer, size);
            float coreCover = Coverage(p, core, size);
            Color c = Color.Lerp(BurstColor, BurstCoreColor, coreCover);
            c.a = outerCover;
            return c;
        });
    }

    static Texture2D MakeStarTexture(int size)
    {
        Vector2[] star = MakeStarPolygon(5, StarInnerRatio, 1f, 1f);
        return Rasterize(size, p =>
        {
            Color c = Color.white;
            c.a = Coverage(p, star, size);
            return c;
        });
    }

    // トゲの多角形を作る(中心が 0、いちばん長いトゲの先が 0.96 になる大きさ)。1本目のトゲは真上
    static Vector2[] MakeStarPolygon(int spikes, float innerRatio, float longSpike, float scale)
    {
        float unit = 0.96f / longSpike * scale;
        var points = new Vector2[spikes * 2];
        for (int i = 0; i < points.Length; i++)
        {
            float radius = (i % 2 == 1) ? unit * innerRatio : unit;
            if (i % 4 == 0) radius *= longSpike;
            float angle = Mathf.PI * 0.5f + i * Mathf.PI / spikes;
            points[i] = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
        }
        return points;
    }

    // 1ピクセルを4×4に分けて、多角形の中に入っている割合を数える(ふちをなめらかにする)
    static float Coverage(Vector2 pixel, Vector2[] polygon, int size)
    {
        int inside = 0;
        for (int sy = 0; sy < 4; sy++)
        {
            for (int sx = 0; sx < 4; sx++)
            {
                Vector2 p = new Vector2(pixel.x + (sx + 0.5f) / 4f, pixel.y + (sy + 0.5f) / 4f);
                Vector2 uv = p / size * 2f - Vector2.one;
                if (IsInside(uv, polygon)) inside++;
            }
        }
        return inside / 16f;
    }

    static bool IsInside(Vector2 p, Vector2[] polygon)
    {
        bool inside = false;
        for (int i = 0, j = polygon.Length - 1; i < polygon.Length; j = i++)
        {
            Vector2 a = polygon[i];
            Vector2 b = polygon[j];
            if ((a.y > p.y) != (b.y > p.y) && p.x < (b.x - a.x) * (p.y - a.y) / (b.y - a.y) + a.x)
            {
                inside = !inside;
            }
        }
        return inside;
    }

    static Texture2D Rasterize(int size, System.Func<Vector2, Color> shade)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        var pixels = new Color[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                pixels[y * size + x] = shade(new Vector2(x, y));
            }
        }
        tex.SetPixels(pixels);
        tex.Apply();
        return tex;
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

    static Material MakeParticleMaterial(string path, Texture2D tex)
    {
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        bool isNew = mat == null;
        if (isNew) mat = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit"));

        mat.SetFloat("_Surface", 1f);         // 半透明
        mat.SetFloat("_Blend", 0f);           // アルファブレンド
        mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        mat.SetFloat("_ZWrite", 0f);
        mat.SetFloat("_Cull", 2f);
        mat.SetFloat("_ColorMode", 0f);
        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.renderQueue = 3000;
        mat.SetTexture("_BaseMap", tex);
        mat.SetColor("_BaseColor", Color.white);

        if (isNew) AssetDatabase.CreateAsset(mat, path);
        EditorUtility.SetDirty(mat);
        return mat;
    }

    // ================= パーティクル =================
    // どちらも自分では出さない(PunchHitEffect が当たった場所に Emit する)。ワールド座標に出すので、本体は動かさなくてよい

    static ParticleSystem BuildBurst(Transform parent, Material mat)
    {
        var ps = MakeSystem(parent, "Burst", mat, BurstLifetime, BurstColor);

        var size = ps.sizeOverLifetime;
        size.enabled = true;
        float grow = BurstGrowTime / BurstLifetime;
        size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
            new Keyframe(0f, 0.6f), new Keyframe(grow, 1f), new Keyframe(1f, 1.05f)));

        var color = ps.colorOverLifetime;
        color.enabled = true;
        color.color = FadeOut(BurstHoldTime / BurstLifetime);

        return ps;
    }

    static ParticleSystem BuildStars(Transform parent, Material mat)
    {
        var ps = MakeSystem(parent, "Stars", mat, StarLifetime, StarColor);

        var size = ps.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, StarEndSize));

        var color = ps.colorOverLifetime;
        color.enabled = true;
        color.color = FadeOut(0f);

        var rotation = ps.rotationOverLifetime;
        rotation.enabled = true;
        rotation.z = StarSpin;

        return ps;
    }

    static ParticleSystem MakeSystem(Transform parent, string name, Material mat, float lifetime, Color color)
    {
        var obj = new GameObject(name);
        obj.transform.SetParent(parent, false);
        var ps = obj.AddComponent<ParticleSystem>();

        var main = ps.main;
        main.duration = 1f;
        main.loop = true;              // 再生したままにしておき、Emit した分だけ出す
        main.playOnAwake = true;
        main.startLifetime = lifetime;
        main.startSpeed = 0f;
        main.startSize = 1f;
        main.startColor = color;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 64;

        var emission = ps.emission;
        emission.enabled = false;

        var shape = ps.shape;
        shape.enabled = false;

        var renderer = obj.GetComponent<ParticleSystemRenderer>();
        renderer.renderMode = ParticleSystemRenderMode.Billboard;
        renderer.sharedMaterial = mat;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;

        return ps;
    }

    // holdRatio まではそのまま、そこから最後に向けて透明にする
    static ParticleSystem.MinMaxGradient FadeOut(float holdRatio)
    {
        var gradient = new Gradient();
        var alphas = holdRatio > 0f
            ? new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, holdRatio), new GradientAlphaKey(0f, 1f) }
            : new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) };
        gradient.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            alphas);
        return new ParticleSystem.MinMaxGradient(gradient);
    }
}
