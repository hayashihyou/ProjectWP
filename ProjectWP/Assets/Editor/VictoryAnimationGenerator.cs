// プレイヤーキャラクター(ちびキャラ)の喜び・リザルト用アニメーション（Humanoid）を生成するエディタースクリプト
// メニュー: Tools > Victory Animation > Generate
//
// 生成物(Assets/Animations/Player/Chibi/Animation/):
//   Victory.anim            … ミニゲーム終了時の1位: バンザイで2回ジャンプ(MinigameBase → PlayerVictory が再生)
//   Result_1st.anim / Result_1st_Loop.anim … リザルト1位: その場で1回ジャンプ＋両手バンザイ → バンザイのまま弾む
//   Result_2nd.anim / Result_2nd_Loop.anim … リザルト2位: その場で1回ジャンプ＋右腕だけ上げて「やったー」 → 右腕を上げたまま
//   Result_3rd.anim / Result_3rd_Loop.anim … リザルト3位: ジャンプせずガッツポーズ → こぶしを小さく握り直す
//   Result_4th.anim / Result_4th_Loop.anim … リザルト4位: ジャンプせず「がっくし」 → しょんぼりしたまま、ため息のように揺れる
// ChibiCharacter_Controler.controller に、各ステートと「動き → ループ」の遷移を追加する。
//
// ※接地: 毎フレーム、実際のメッシュ(足裏・つま先)の一番低い点を測り、Idle で立っているときの高さより下に出ないように体の高さを補正する。
//   接地しているキーでは、ちょうど床に着く高さに合わせる。
// ※このちびキャラは頭が大きく腕が短いため、腕を真上に上げると頭に隠れる。腕は斜め上に広げる。
// ※顔が背骨にもウェイトされているため、背骨・首・頭は Idle の値で固定（曲げると目がずれる）。
//   前かがみ(がっくし)は、体全体を前に傾ける(RootQ)ことで表現する。
// ※このリグでは Arm Front-Back は「＋が後ろ／－が前」。
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

public static class VictoryAnimationGenerator
{
    const string AnimFolder = "Assets/Animations/Player/Chibi/Animation/";
    const string ControllerPath = "Assets/Animations/Player/Chibi/Controler/ChibiCharacter_Controler.controller";
    const string SamplePrefabPath = "Assets/Prefabs/Chibi/SM_Chibi_Character.prefab";
    const string IdleClipPath = AnimFolder + "Idle.anim";
    const float BaseRootY = 0.95f;
    const float FrameRate = 60f;

    // ---- 調整用パラメータ ----
    const float VictoryJumpHeight = 0.40f;  // 終了時の1位のジャンプ(m)
    const float ResultJumpHeight = 0.90f;   // リザルト1位・2位のジャンプ(m)。リザルトのカメラ(縦の画角54°・台はカメラの4m先)で頭が見切れない高さ
    const float ResultStartDelay = 1.0f;    // リザルトで動き出すまで立って待つ秒数(全順位共通)
    const float ArmsUp = 0.75f;             // バンザイの腕の高さ（1以上は頭に隠れる）
    const float SlumpPitch = 14f;           // 4位の前かがみの角度(度)
    const float PalmTwist = 0.5f;           // 手を上げたときの前腕のひねり。手のひらがカメラ(正面)を向く値(手のメッシュの向きから測って決めた)
    const float PalmWrist = 0.4f;           // 手を上げたときの手首の反り(指先が斜め上を向く)
    // このモデルは骨格(アバター)にわずかな左右差があり、同じ値でも左手の位置が右手と鏡写しにならない(指先で約6cmずれる)。
    // 左腕にだけこの補正を足して、見た目を左右対称にする(手の位置を測って決めた値)
    const float LeftArmTrimDownUp = 0.04f;
    const float LeftArmTrimFrontBack = 0.04f;
    const float WaveBeat = 0.35f;            // 手を振る速さ(片側に振るのにかかる秒数)
    const float WaveLow = 0.1f;             // 手を振るとき、振り下ろした腕の高さ(Arm Down-Up。肩の高さくらい)。振り上げた高さは、頭に当たらない一番上(自動で決まる)
    const float WaveSway = 0.6f;            // 手を振るとき、手首を左右に返す量(Hand In-Out)

    // ================= ポーズ =================

    class Pose : Dictionary<string, float>
    {
        public float jump;   // 床からの高さ(m)。0 = 接地
        public float pitch;  // 体全体の前傾(度)。＋で前かがみ

        public Pose Set(string k, float v) { this[k] = v; return this; }
        public Pose Both(string part, float v) { this["Left " + part] = v; this["Right " + part] = v; return this; }
        public Pose Jump(float m) { jump = m; return this; }
        public Pose Pitch(float deg) { pitch = deg; return this; }

        // 指: open = 1 で開く、-1 でこぶし、0 付近で力が抜けた手
        public Pose Fingers(string side, float open)
        {
            foreach (var f in new[] { "Index", "Middle", "Ring", "Little" })
            {
                float curl = open >= 0 ? open * 0.8f : open * 0.9f;
                for (int i = 1; i <= 3; i++) this[$"{side}Hand.{f}.{i} Stretched"] = curl;
                this[$"{side}Hand.{f}.Spread"] = open >= 0 ? open * 0.8f : -0.3f;
            }
            this[$"{side}Hand.Thumb.1 Stretched"] = 0.4f * Mathf.Sign(open) * Mathf.Abs(open);
            this[$"{side}Hand.Thumb.2 Stretched"] = 0.6f * open;
            this[$"{side}Hand.Thumb.3 Stretched"] = 0.6f * open;
            this[$"{side}Hand.Thumb.Spread"] = open >= 0 ? 0.6f * open : -0.2f;
            return this;
        }
        public Pose Fingers(float open) => Fingers("Left", open).Fingers("Right", open);

        // 片腕の姿勢
        public Pose Arm(string side, float downUp, float frontBack, float forearm, float handDownUp = 0f, float twist = 0f, float forearmTwist = 0f)
        {
            Set(side + " Shoulder Down-Up", 0f).Set(side + " Shoulder Front-Back", 0f);
            bool left = side == "Left";   // 左腕は骨格の左右差の補正を足す
            Set(side + " Arm Down-Up", downUp + (left ? LeftArmTrimDownUp : 0f)).Set(side + " Arm Front-Back", frontBack + (left ? LeftArmTrimFrontBack : 0f)).Set(side + " Arm Twist In-Out", twist);
            Set(side + " Forearm Stretch", forearm).Set(side + " Forearm Twist In-Out", forearmTwist);
            Set(side + " Hand Down-Up", handDownUp).Set(side + " Hand In-Out", 0f);
            return this;
        }

        // 両手を斜め上に広げる「Y字バンザイ」
        // 手のひらをカメラ(体の正面)に向けて開く: 前腕を PalmTwist ひねり、手首を PalmWrist 反らす
        public Pose PalmArm(string side, float up) => Arm(side, up, 0f, 1f, PalmWrist, 0f, PalmTwist).Fingers(side, 1f);
        public Pose Banzai(float up) => PalmArm("Left", up).PalmArm("Right", up);
        // 手を振る: 腕の上げ具合 up と、手首の左右の返し sway(手のひらはカメラに向けたまま)
        public Pose WaveArm(string side, float up, float sway) => PalmArm(side, up).Set(side + " Hand In-Out", sway);

        // 脚: 太もも前後 / ひざ伸び / 足首 / 開き
        public Pose Legs(float upperFB, float lowerStretch, float foot, float spread)
        {
            return Both("Upper Leg Front-Back", upperFB).Both("Lower Leg Stretch", lowerStretch)
                  .Both("Foot Up-Down", foot).Both("Upper Leg In-Out", spread)
                  .Both("Upper Leg Twist In-Out", 0f).Both("Toes Up-Down", 0f);
        }
    }

    static Dictionary<string, float> idleCache;

    // Idle と同じ立ち姿勢(腕・指も Idle のまま)
    static Pose StandIdle()
    {
        if (idleCache == null)
        {
            idleCache = new Dictionary<string, float>();
            var idle = AssetDatabase.LoadAssetAtPath<AnimationClip>(IdleClipPath);
            if (idle != null)
                foreach (var b in AnimationUtility.GetCurveBindings(idle))
                {
                    var n = b.propertyName;
                    if (n.StartsWith("Root") || n.Contains("FootT") || n.Contains("FootQ") || n.Contains("HandT") || n.Contains("HandQ")) continue;
                    idleCache[n] = AnimationUtility.GetEditorCurve(idle, b).Evaluate(1f);
                }
        }
        var p = new Pose();
        foreach (var kv in idleCache) p[kv.Key] = kv.Value;
        return p;
    }

    // --- ジャンプの共通ポーズ ---
    static Pose Crouch() => StandIdle().Legs(0.8f, -0.15f, 0.25f, 0.1f)
        .Arm("Left", -0.6f, 0.5f, 0.9f).Arm("Right", -0.6f, 0.5f, 0.9f).Fingers(-1f);          // 溜め：腕は後ろへ
    static Pose TakeOffLegs(Pose p) => p.Legs(0.35f, 0.85f, -0.5f, 0.05f).Jump(0.06f);           // 踏み切り・着地直前(つま先)
    static Pose PeakLegs(Pose p, float m) => p.Legs(0.55f, 0.25f, -0.4f, 0.45f).Jump(m);         // 頂点
    static Pose LandLegs(Pose p) => p.Legs(0.7f, 0.05f, 0.2f, 0.2f);                              // 着地(ひざで受ける)
    static Pose StandLegs(Pose p, float dip = 0f) => p.Legs(Mathf.Lerp(0.37f, 0.55f, dip), Mathf.Lerp(0.75f, 0.4f, dip), -0.1f, 0.12f);

    // --- 1位: 両手バンザイ ---
    static Pose Banzai(float up = ArmsUp) => StandIdle().Banzai(up);

    // --- 2位: 右腕だけ上げて「やったー」(左腕は下ろして軽く広げる) ---
    static Pose RightUp(float up = 0.85f, float left = -0.45f)
        => StandIdle().PalmArm("Right", up)
                      .Arm("Left", left, 0f, 0.85f).Fingers("Left", 0.3f);

    // --- 3位: ガッツポーズ(両ひじを後ろへ引いて、こぶしを腰の横で前に向ける「よしっ」) ---
    // ※ちびキャラは頭が胸の上に張り出しているので、こぶしを体の前や顔の横に上げると頭・胸にめり込む。
    //   めり込まない「引く」タイプのガッツポーズにしている
    static Pose GutsArms(Pose p, float du, float fb, float forearm, float twist)
        => p.Arm("Right", du, fb, forearm, 0f, twist).Arm("Left", du, fb, forearm, 0f, twist).Fingers(-1f);
    static Pose GutsWindUp() => GutsArms(StandIdle().Legs(0.37f, 0.75f, -0.15f, 0.15f), 0.2f, 0f, 0.3f, 0f);          // 腕を前横へ出して構える
    static Pose GutsPull(float dip = 1f) => GutsArms(StandIdle().Legs(Mathf.Lerp(0.45f, 0.7f, dip), Mathf.Lerp(0.6f, 0.15f, dip), 0.15f, 0.3f),
        -0.3f, 0.3f, -0.3f, 0.5f);                                                                                     // ぐっと引く(ひざも沈む)
    static Pose GutsHold(float lift = 0f) => GutsArms(StandIdle().Legs(0.55f, 0.4f, 0.05f, 0.28f),
        -0.3f, 0.3f, Mathf.Lerp(-0.3f, -0.05f, lift), 0.5f);                                                          // 握り直す

    // --- 4位: がっくし(前かがみ・腕だらん・ひざ少し曲げ・ひざを内側へ) ---
    static Pose Inhale() => StandIdle().Legs(0.33f, 0.85f, -0.15f, 0.05f)
        .Arm("Left", -0.5f, 0.15f, 0.85f).Arm("Right", -0.5f, 0.15f, 0.85f).Fingers(0.2f).Pitch(-3f);
    static Pose Slump(float breath = 0f) => StandIdle()
        .Legs(Mathf.Lerp(0.62f, 0.55f, breath), Mathf.Lerp(0.3f, 0.42f, breath), 0.05f, -0.12f)
        .Arm("Left", -0.9f, -0.25f, 1f, -0.4f).Arm("Right", -0.9f, -0.25f, 1f, -0.4f).Fingers(0.1f)
        .Pitch(Mathf.Lerp(SlumpPitch, SlumpPitch - 3f, breath));

    // ================= クリップの定義 =================

    class ClipDef
    {
        public string name;
        public bool loop;
        public bool symmetric => !name.StartsWith("Result_2nd"); // 左右の腕が同じ動きのクリップ(自動調整も左右同じだけ直す)
        public List<(float t, Pose p)> keys;
        public ClipDef(string name, bool loop, params (float, Pose)[] keys)
        {
            this.name = name; this.loop = loop; this.keys = new List<(float, Pose)>(keys);
        }
    }

    // 動き → ループ の組(コントローラーで、動きが終わったらループへ移る)
    static readonly (string action, string loop)[] ResultPairs =
    {
        ("Result_1st", "Result_1st_Loop"),
        ("Result_2nd", "Result_2nd_Loop"),
        ("Result_3rd", "Result_3rd_Loop"),
        ("Result_4th", "Result_4th_Loop"),
    };

    // リザルトの大ジャンプのキー。arms(上げ具合 0〜ArmsUp)で腕のポーズを作る
    // 高さは放物線に近づけるため、上昇・下降の途中(頂点の75%)にもキーを置く
    static (float, Pose)[] JumpKeys(System.Func<float, Pose> arms, System.Func<Pose> finalPose)
    {
        float d = ResultStartDelay;
        float h = ResultJumpHeight;
        return new (float, Pose)[]
        {
            (0.00f, StandIdle()),
            (d, StandIdle()),
            (d + 0.20f, Crouch()),
            (d + 0.30f, TakeOffLegs(arms(ArmsUp * 0.7f))),
            (d + 0.45f, PeakLegs(arms(ArmsUp), h * 0.75f)),
            (d + 0.62f, PeakLegs(arms(ArmsUp), h)),
            (d + 0.79f, PeakLegs(arms(ArmsUp), h * 0.75f)),
            (d + 0.94f, TakeOffLegs(arms(ArmsUp * 0.8f))),
            (d + 1.02f, LandLegs(arms(ArmsUp * 0.85f))),
            (d + 1.30f, finalPose()),
        };
    }

    // ジャンプ後に手を振り続けるループのキー。
    // 最初と最後は、ジャンプの最後のポーズ(手を上げて開いた形)と同じにして、つなぎ目が動かないようにする。
    // 振る: 「腕を上げて手首を内へ」と「腕を下げて手首を外へ」を WaveBeat 秒ごとに交互に。両手のときは左右同じ振り方(鏡写し)
    static (float, Pose)[] WaveLoopKeys(bool bothHands)
    {
        int beats = 8;                                   // 4往復
        var keys = new List<(float, Pose)>();
        keys.Add((0f, bothHands ? StandLegs(Banzai()) : StandLegs(RightUp())));
        for (int b = 1; b < beats; b++)
        {
            bool outBeat = (b % 2) == 1;
            float rightUp = outBeat ? WaveLow : (bothHands ? ArmsUp : 0.85f);
            float rightSway = outBeat ? WaveSway : -WaveSway;
            Pose p = bothHands ? StandIdle() : RightUp();       // 2位は左手を下ろしたまま
            p.WaveArm("Right", rightUp, rightSway);
            if (bothHands)
            {
                p.WaveArm("Left", rightUp, rightSway);          // 左手も右手と同じ振り方(鏡写し)で
            }
            keys.Add((b * WaveBeat, StandLegs(p, outBeat ? 0.3f : 0f)));   // 振りに合わせて、ひざで小さくリズムをとる
        }
        keys.Add((beats * WaveBeat, bothHands ? StandLegs(Banzai()) : StandLegs(RightUp())));
        return keys.ToArray();
    }

    static List<ClipDef> Definitions()
    {
        var list = new List<ClipDef>();

        // ---- ミニゲーム終了時の1位: バンザイで2回ジャンプ ----
        list.Add(new ClipDef("Victory", true,
            (0.00f, StandIdle()),
            (0.16f, Crouch()),
            (0.26f, TakeOffLegs(Banzai(ArmsUp * 0.7f))),
            (0.44f, PeakLegs(Banzai(), VictoryJumpHeight)),
            (0.60f, TakeOffLegs(Banzai(ArmsUp * 0.7f))),
            (0.68f, LandLegs(Banzai(ArmsUp * 0.85f))),
            (0.80f, TakeOffLegs(Banzai(ArmsUp * 0.7f))),
            (0.98f, PeakLegs(Banzai(), VictoryJumpHeight)),
            (1.14f, TakeOffLegs(Banzai(ArmsUp * 0.7f))),
            (1.22f, LandLegs(Banzai(ArmsUp * 0.85f))),
            (1.42f, StandLegs(Banzai())),
            (1.62f, StandLegs(Banzai())),
            (1.85f, StandIdle())));

        // ---- リザルト1位・2位: その場で1回大きくジャンプ ----
        // 立って待つ → しゃがむ → 踏み切り → 上昇(速い) → 頂点(ゆっくり) → 下降 → 着地 → 立ってポーズ
        list.Add(new ClipDef("Result_1st", false, JumpKeys(
            arms: up => Banzai(up),                     // 両手バンザイ
            finalPose: () => StandLegs(Banzai()))));
        list.Add(new ClipDef("Result_1st_Loop", true, WaveLoopKeys(bothHands: true)));   // 両手を交互に振り続ける

        list.Add(new ClipDef("Result_2nd", false, JumpKeys(
            arms: up => RightUp(Mathf.Lerp(0.6f, 0.9f, up / ArmsUp), Mathf.Lerp(-0.5f, -0.3f, up / ArmsUp)),   // 右腕だけ上げて「やったー」
            finalPose: () => StandLegs(RightUp()))));
        list.Add(new ClipDef("Result_2nd_Loop", true, WaveLoopKeys(bothHands: false)));  // 右手を振り続ける

        // ---- リザルト3位: ジャンプせずガッツポーズ ----
        float d = ResultStartDelay;
        list.Add(new ClipDef("Result_3rd", false,
            (0.00f, StandIdle()),
            (d, StandIdle()),
            (d + 0.25f, GutsWindUp()),
            (d + 0.40f, GutsPull(1f)),
            (d + 0.75f, GutsHold())));
        list.Add(new ClipDef("Result_3rd_Loop", true,
            (0.00f, GutsHold()),
            (0.25f, GutsHold(1f)),
            (0.45f, GutsHold()),
            (0.70f, GutsHold(1f)),
            (0.90f, GutsHold()),
            (1.60f, GutsHold())));

        // ---- リザルト4位: ジャンプせず「がっくし」 ----
        list.Add(new ClipDef("Result_4th", false,
            (0.00f, StandIdle()),
            (d, StandIdle()),
            (d + 0.30f, Inhale()),
            (d + 0.75f, Slump()),
            (d + 1.10f, Slump())));
        list.Add(new ClipDef("Result_4th_Loop", true,
            (0.00f, Slump()),
            (1.10f, Slump(1f)),
            (2.20f, Slump())));

        return list;
    }

    // ================= 生成 =================

    [MenuItem("Tools/Victory Animation/Generate")]
    public static void Generate()
    {
        idleCache = null;
        var defs = Definitions();

        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(SamplePrefabPath);
        var go = (GameObject)Object.Instantiate(prefab);
        go.hideFlags = HideFlags.HideAndDontSave;
        go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        var anim = go.GetComponentInChildren<Animator>();
        var bakeMesh = new Mesh();
        InitBodyParts(go);
        bool started = !AnimationMode.InAnimationMode();
        if (started) AnimationMode.StartAnimationMode();

        var clips = new Dictionary<string, AnimationClip>();
        try
        {
            float scale = Mathf.Max(anim.humanScale, 0.0001f);
            var idleClip = AssetDatabase.LoadAssetAtPath<AnimationClip>(IdleClipPath);
            float floorY = SampleSoleY(anim, go, idleClip, 1f, bakeMesh); // Idle で立っているときの足裏 = 床

            foreach (var def in defs)
            {
                clips[def.name] = BuildClip(def, anim, go, bakeMesh, scale, floorY);
            }
        }
        finally
        {
            if (started) AnimationMode.StopAnimationMode();
            Object.DestroyImmediate(go);
            Object.DestroyImmediate(bakeMesh);
        }

        SetupController(clips);
        AssetDatabase.SaveAssets();
        Debug.Log($"[Victory] アニメーションを {clips.Count} 個生成しました: {AnimFolder}");
    }

    static AnimationClip BuildClip(ClipDef def, Animator anim, GameObject go, Mesh bakeMesh, float scale, float floorY)
    {
        var keys = def.keys;

        // 0) 腕が頭・体にめり込まないように、各キーの腕の位置を直す
        foreach (var k in keys)
        {
            var before = new Dictionary<string, float>(k.p);
            SolveArms(k.p, anim, go, bakeMesh, def.name, k.t);
            if (def.symmetric) MirrorArmFix(k.p, before);
        }

        // 1) 各キーの体の高さ: 足裏がちょうど床(+ジャンプの高さ)になるように合わせる
        foreach (var k in keys)
        {
            var poseClip = PoseClip(k.p, BaseRootY);
            float sole = SampleSoleY(anim, go, poseClip, 0f, bakeMesh);
            Object.DestroyImmediate(poseClip);
            k.p["RootT.y"] = BaseRootY + (floorY - sole) / scale + k.p.jump / scale;
        }

        string path = AnimFolder + def.name + ".anim";
        var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
        bool isNew = clip == null;
        if (isNew) clip = new AnimationClip { name = def.name };
        clip.ClearCurves();
        clip.frameRate = FrameRate;

        var basePose = StandIdle();
        var props = new HashSet<string>();
        foreach (var k in keys) foreach (var n in k.p.Keys) props.Add(n);
        foreach (var prop in props)
        {
            var curve = new AnimationCurve();
            foreach (var k in keys)
                curve.AddKey(k.t, k.p.TryGetValue(prop, out var v) ? v : (basePose.TryGetValue(prop, out var b) ? b : 0f));
            Smooth(curve);
            SetCurve(clip, prop, curve);
        }

        // 体全体の前傾(RootQ)
        float end = keys[keys.Count - 1].t;
        var pitch = new AnimationCurve();
        foreach (var k in keys) pitch.AddKey(k.t, k.p.pitch);
        Smooth(pitch);
        var qx = new AnimationCurve(); var qw = new AnimationCurve();
        int frames = Mathf.RoundToInt(end * FrameRate);
        for (int f = 0; f <= frames; f++)
        {
            float t = f / FrameRate;
            var q = Quaternion.Euler(pitch.Evaluate(t), 0f, 0f);
            qx.AddKey(t, q.x); qw.AddKey(t, q.w);
        }
        SetCurve(clip, "RootQ.x", qx);
        SetCurve(clip, "RootQ.w", qw);
        SetCurve(clip, "RootQ.y", AnimationCurve.Constant(0, end, 0));
        SetCurve(clip, "RootQ.z", AnimationCurve.Constant(0, end, 0));
        SetCurve(clip, "RootT.x", AnimationCurve.Constant(0, end, 0));
        SetCurve(clip, "RootT.z", AnimationCurve.Constant(0, end, 0));

        // 1.5) キーの間(補間中)に腕が頭・体に当たるフレームがあれば、そのフレームにキーを足して腕を逃がす
        RepairArmsPerFrame(clip, anim, go, bakeMesh, frames, def.name, def.symmetric);

        // 2) キーの間も含めて毎フレーム測り、足裏が床より下に出ているフレームは体を持ち上げる
        var rootY = AnimationUtility.GetEditorCurve(clip, EditorCurveBinding.FloatCurve("", typeof(Animator), "RootT.y"));
        var fixedY = new AnimationCurve();
        float maxSink = 0f;
        for (int f = 0; f <= frames; f++)
        {
            float t = f / FrameRate;
            float y = rootY.Evaluate(t);
            float sink = floorY - SampleSoleY(anim, go, clip, t, bakeMesh); // ＋なら床より下に出ている
            if (sink > 0.0005f) { y += sink / scale; maxSink = Mathf.Max(maxSink, sink); }
            fixedY.AddKey(t, y);
        }
        for (int i = 0; i < fixedY.length; i++)
        {
            AnimationUtility.SetKeyLeftTangentMode(fixedY, i, AnimationUtility.TangentMode.Linear);
            AnimationUtility.SetKeyRightTangentMode(fixedY, i, AnimationUtility.TangentMode.Linear);
        }
        SetCurve(clip, "RootT.y", fixedY);

        // 3) 確認(足のめり込み・腕のめり込み)
        float worst = 0f;
        int armHitFrames = 0;
        for (int f = 0; f <= frames; f++)
        {
            worst = Mathf.Max(worst, floorY - SampleSoleY(anim, go, clip, f / FrameRate, bakeMesh));
            var hit = MeasureArmHits(anim, go, clip, f / FrameRate, bakeMesh);
            if (hit.leftHead + hit.leftBody + hit.rightHead + hit.rightBody > 0) armHitFrames++;
        }
        if (armHitFrames > 0) Debug.LogWarning($"[Victory] {def.name}: 腕が頭・体にめり込んでいるフレームが {armHitFrames} 個あります");

        var s = AnimationUtility.GetAnimationClipSettings(clip);
        s.loopTime = def.loop;
        s.loopBlend = false;
        s.loopBlendOrientation = true;   // ポーズに焼き込み（オブジェクト自体は動かない）
        s.loopBlendPositionY = true;
        s.loopBlendPositionXZ = true;
        s.keepOriginalOrientation = true;
        s.keepOriginalPositionY = true;
        s.keepOriginalPositionXZ = true;
        AnimationUtility.SetAnimationClipSettings(clip, s);

        if (isNew) AssetDatabase.CreateAsset(clip, path);
        EditorUtility.SetDirty(clip);
        Debug.Log($"[Victory] {def.name}: {end:0.00}秒 / 接地補正 {maxSink * 100f:0.0}cm → {Mathf.Max(0f, worst) * 100f:0.0}cm");
        return clip;
    }

    // ================= 腕のめり込み対策 =================
    // 頭と胴体を、実際のメッシュの大きさに合わせた楕円体として扱い、腕のメッシュがその中に入っていないかを調べる。
    // 頭: Head ボーンに付いた頂点 / 胴体(胸・おなか): Spine〜Spine2 に付いた頂点 / 腕: 上腕〜指(胴体との判定は前腕から先だけ。肩の付け根は胴体に触れているのが普通なので)

    const float HeadMargin = 1.08f; // 頭の楕円体を少し大きめにして、ぎりぎり触れているのも避ける
    const float BodyMargin = 1.0f; // 胴体(胸・おなか)。Idle の手の位置が「めり込みなし」になる大きさ
    const float HipsMargin = 0.65f; // 腰・おなかの下。手を下ろしたときに腰の横に触れるのは普通なので、中心寄りだけを見る(Idle で0になる大きさ)

    static List<int> headVerts, bodyVerts, hipsVerts, leftArmVerts, rightArmVerts, leftForeVerts, rightForeVerts;

    static void InitBodyParts(GameObject root)
    {
        headVerts = new List<int>(); bodyVerts = new List<int>(); hipsVerts = new List<int>();
        leftArmVerts = new List<int>(); rightArmVerts = new List<int>();
        leftForeVerts = new List<int>(); rightForeVerts = new List<int>();
        var smr = BodyRenderer(root);
        if (smr == null) return;
        var weights = smr.sharedMesh.boneWeights;
        for (int i = 0; i < weights.Length; i++)
        {
            if (weights[i].weight0 < 0.5f) continue;
            string b = smr.bones[weights[i].boneIndex0].name;
            bool left = b.StartsWith("Left");
            bool isArm = (b.Contains("Arm") || b.Contains("Hand")) && !b.Contains("Shoulder");
            bool isFore = b.Contains("ForeArm") || b.Contains("Hand");
            if (b == "Head") headVerts.Add(i);
            else if (b == "Hips") hipsVerts.Add(i);
            else if (b == "Spine" || b == "Spine1" || b == "Spine2") bodyVerts.Add(i); // 腰(Hips)は手を下ろすと自然に触れるので入れない
            else if (isArm)
            {
                (left ? leftArmVerts : rightArmVerts).Add(i);
                if (isFore) (left ? leftForeVerts : rightForeVerts).Add(i);
            }
        }
    }

    static SkinnedMeshRenderer BodyRenderer(GameObject root)
    {
        SkinnedMeshRenderer best = null;
        foreach (var r in root.GetComponentsInChildren<SkinnedMeshRenderer>())
            if (best == null || r.sharedMesh.vertexCount > best.sharedMesh.vertexCount) best = r;
        return best;
    }

    struct ArmHits { public int leftHead, leftBody, rightHead, rightBody; }

    // そのポーズで、腕の頂点が頭・胴体の中に何個入っているか
    static ArmHits MeasureArmHits(Animator anim, GameObject root, AnimationClip clip, float time, Mesh bakeMesh)
    {
        AnimationMode.BeginSampling();
        AnimationMode.SampleAnimationClip(anim.gameObject, clip, time);
        AnimationMode.EndSampling();
        var smr = BodyRenderer(root);
        smr.BakeMesh(bakeMesh, true);
        var m = smr.transform.localToWorldMatrix;
        var v = bakeMesh.vertices;
        var world = new Vector3[v.Length];
        for (int i = 0; i < v.Length; i++) world[i] = m.MultiplyPoint3x4(v[i]);

        var head = Ellipsoid(world, headVerts, anim.GetBoneTransform(HumanBodyBones.Head), HeadMargin);
        var body = Ellipsoid(world, bodyVerts, anim.GetBoneTransform(HumanBodyBones.Spine), BodyMargin);
        var hips = Ellipsoid(world, hipsVerts, anim.GetBoneTransform(HumanBodyBones.Hips), HipsMargin);
        return new ArmHits
        {
            leftHead = CountInside(world, leftArmVerts, head),
            rightHead = CountInside(world, rightArmVerts, head),
            leftBody = CountInside(world, leftForeVerts, body) + CountInside(world, leftForeVerts, hips),
            rightBody = CountInside(world, rightForeVerts, body) + CountInside(world, rightForeVerts, hips),
        };
    }

    // 頂点の集まりを、ボーンの向きにそろえた楕円体にする(中心・半径・ワールド→ボーンの行列)
    static (Vector3 center, Vector3 radius, Matrix4x4 toLocal) Ellipsoid(Vector3[] world, List<int> ids, Transform bone, float margin)
    {
        var toLocal = bone.worldToLocalMatrix;
        Vector3 min = Vector3.one * float.MaxValue, max = Vector3.one * float.MinValue;
        foreach (int i in ids)
        {
            var p = toLocal.MultiplyPoint3x4(world[i]);
            min = Vector3.Min(min, p); max = Vector3.Max(max, p);
        }
        return ((min + max) * 0.5f, (max - min) * 0.5f * margin, toLocal);
    }

    static int CountInside(Vector3[] world, List<int> ids, (Vector3 center, Vector3 radius, Matrix4x4 toLocal) e)
    {
        int count = 0;
        foreach (int i in ids)
        {
            var p = e.toLocal.MultiplyPoint3x4(world[i]) - e.center;
            float x = p.x / e.radius.x, y = p.y / e.radius.y, z = p.z / e.radius.z;
            if (x * x + y * y + z * z < 1f) count++;
        }
        return count;
    }

    // 左右対称のポーズで、自動調整が左右で違う量だけ直したときは、大きく直したほうに両方をそろえる
    // (頭に当たるので下げた → 低いほうに、体に当たるので広げた → 広いほうに。どちらにそろえても、めり込まない側になる)
    static void MirrorArmFix(Pose p, Dictionary<string, float> before)
    {
        foreach (string part in new[] { "Arm Down-Up", "Arm Front-Back", "Forearm Stretch" })
        {
            string l = "Left " + part, r = "Right " + part;
            if (!before.ContainsKey(l) || !before.ContainsKey(r)) continue;
            float trim = part == "Arm Down-Up" ? LeftArmTrimDownUp : part == "Arm Front-Back" ? LeftArmTrimFrontBack : 0f;
            if (Mathf.Abs(before[l] - trim - before[r]) > 0.0001f) continue;  // もともと左右違うポーズなら触らない(左の補正分は除いて比べる)
            float dl = p[l] - before[l], dr = p[r] - before[r];
            float d = Mathf.Abs(dl) >= Mathf.Abs(dr) ? dl : dr;
            p[l] = before[l] + d;
            p[r] = before[r] + d;
        }
    }

    // 補間中のフレームも1フレームずつ調べ、腕が頭に当たっていれば下げ、体に当たっていれば横へ広げるキーを足す
    static void RepairArmsPerFrame(AnimationClip clip, Animator anim, GameObject root, Mesh bakeMesh, int frames, string clipName, bool symmetric)
    {
        int repaired = 0;
        for (int f = 0; f <= frames; f++)
        {
            float t = f / FrameRate;
            bool fixedThisFrame = false;
            for (int iter = 0; iter < 15; iter++)
            {
                var hit = MeasureArmHits(anim, root, clip, t, bakeMesh);
                bool changed = false;
                foreach (string side in new[] { "Left", "Right" })
                {
                    int headHit = side == "Left" ? hit.leftHead : hit.rightHead;
                    int bodyHit = side == "Left" ? hit.leftBody : hit.rightBody;
                    if (symmetric)
                    {
                        // 左右対称のクリップは、どちらかが当たっていたら両方を同じだけ直す
                        headHit = hit.leftHead + hit.rightHead;
                        bodyHit = headHit > 0 ? 0 : hit.leftBody + hit.rightBody;
                    }
                    if (headHit == 0 && bodyHit == 0) continue;
                    var binding = EditorCurveBinding.FloatCurve("", typeof(Animator), side + " Arm Down-Up");
                    var curve = AnimationUtility.GetEditorCurve(clip, binding);
                    if (curve == null) continue;
                    float v = curve.Evaluate(t) + (headHit > 0 ? -0.03f : 0.03f);
                    int index = -1;
                    for (int k = 0; k < curve.length; k++) if (Mathf.Abs(curve[k].time - t) < 0.0001f) index = k;
                    if (index >= 0) { var key = curve[index]; key.value = v; curve.MoveKey(index, key); }
                    else curve.AddKey(t, v);
                    Smooth(curve);
                    AnimationUtility.SetEditorCurve(clip, binding, curve);
                    changed = true;
                }
                if (!changed) break;
                fixedThisFrame = true;
            }
            if (fixedThisFrame) repaired++;
        }
        if (repaired > 0) Debug.Log($"[Victory] {clipName}: 補間中に腕が当たる {repaired} フレームを直しました");
    }

    // 腕が頭にめり込んでいたら腕を下げて外へ、胴体にめり込んでいたら腕を横・後ろへ逃がす(めり込まなくなるまで少しずつ)
    static void SolveArms(Pose p, Animator anim, GameObject root, Mesh bakeMesh, string clipName, float time)
    {
        foreach (string side in new[] { "Left", "Right" })
        {
            string du = side + " Arm Down-Up", fb = side + " Arm Front-Back";
            bool solved = false;
            for (int iter = 0; iter < 60; iter++)
            {
                var pc = PoseClip(p, BaseRootY);
                var hit = MeasureArmHits(anim, root, pc, 0f, bakeMesh);
                Object.DestroyImmediate(pc);
                int headHit = side == "Left" ? hit.leftHead : hit.rightHead;
                int bodyHit = side == "Left" ? hit.leftBody : hit.rightBody;
                if (headHit == 0 && bodyHit == 0) { solved = true; break; }

                if (headHit > 0)
                {
                    string fa = side + " Forearm Stretch";
                    if (p[fa] < 0.6f) p[fa] = p[fa] + 0.08f;                  // ひじを曲げてこぶしが顔に当たるときは、ひじを伸ばす
                    else p[du] = p[du] - 0.04f;                              // まっすぐな腕は下げる
                }
                else
                {
                    p[du] = Mathf.Min(p[du] + 0.04f, 0.6f);                 // 横へ広げる
                    if (p[fb] < 0.4f) p[fb] = p[fb] + 0.04f;               // 体の前から後ろ寄りへ
                }
            }
            if (!solved) Debug.LogWarning($"[Victory] {clipName} {time:0.00}秒: {side} の腕のめり込みを直しきれませんでした");
        }
    }

    static AnimationClip PoseClip(Pose p, float rootY)
    {
        var clip = new AnimationClip();
        foreach (var kv in p)
            if (kv.Key != "RootT.y") clip.SetCurve("", typeof(Animator), kv.Key, AnimationCurve.Constant(0, 1, kv.Value));
        var q = Quaternion.Euler(p.pitch, 0f, 0f);
        clip.SetCurve("", typeof(Animator), "RootT.y", AnimationCurve.Constant(0, 1, rootY));
        clip.SetCurve("", typeof(Animator), "RootQ.x", AnimationCurve.Constant(0, 1, q.x));
        clip.SetCurve("", typeof(Animator), "RootQ.w", AnimationCurve.Constant(0, 1, q.w));
        return clip;
    }

    // そのポーズでの、体のメッシュの一番低い点(足裏・つま先)のワールド高さ
    static float SampleSoleY(Animator anim, GameObject root, AnimationClip clip, float time, Mesh bakeMesh)
    {
        AnimationMode.BeginSampling();
        AnimationMode.SampleAnimationClip(anim.gameObject, clip, time);
        AnimationMode.EndSampling();
        float minY = float.MaxValue;
        foreach (var smr in root.GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            smr.BakeMesh(bakeMesh, true);
            var m = smr.transform.localToWorldMatrix;
            foreach (var v in bakeMesh.vertices)
            {
                float y = m.MultiplyPoint3x4(v).y;
                if (y < minY) minY = y;
            }
        }
        return minY;
    }

    static void SetCurve(AnimationClip clip, string prop, AnimationCurve c)
    {
        AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve("", typeof(Animator), prop), c);
    }

    static void Smooth(AnimationCurve c)
    {
        for (int i = 0; i < c.length; i++)
        {
            AnimationUtility.SetKeyLeftTangentMode(c, i, AnimationUtility.TangentMode.ClampedAuto);
            AnimationUtility.SetKeyRightTangentMode(c, i, AnimationUtility.TangentMode.ClampedAuto);
        }
    }

    // ================= Animator Controller =================

    static void SetupController(Dictionary<string, AnimationClip> clips)
    {
        var ctrl = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
        if (ctrl == null) { Debug.LogWarning("[Victory] Controllerが見つかりません: " + ControllerPath); return; }
        var sm = ctrl.layers[0].stateMachine;

        // Victory: Any State から Trigger "Victory" でも入れるようにしておく(PlayerVictory は直接ステートへ移る)
        bool hasParam = false;
        foreach (var p in ctrl.parameters) if (p.name == "Victory") hasParam = true;
        if (!hasParam) ctrl.AddParameter("Victory", AnimatorControllerParameterType.Trigger);
        var victory = GetOrAddState(sm, "Victory", clips["Victory"], new Vector3(500, 300, 0));
        bool has = false;
        foreach (var t in sm.anyStateTransitions) if (t.destinationState == victory) has = true;
        if (!has)
        {
            var t = sm.AddAnyStateTransition(victory);
            t.AddCondition(AnimatorConditionMode.If, 0, "Victory");
            t.hasExitTime = false;
            t.duration = 0.15f;
            t.canTransitionToSelf = false;
        }

        // リザルト: 「動き」→ 終わったら「ループ」へ(ResultPlayerLineup が動きのステートを直接再生する)
        for (int i = 0; i < ResultPairs.Length; i++)
        {
            var (actionName, loopName) = ResultPairs[i];
            var action = GetOrAddState(sm, actionName, clips[actionName], new Vector3(800, 0 + i * 80, 0));
            var loop = GetOrAddState(sm, loopName, clips[loopName], new Vector3(1080, 0 + i * 80, 0));

            bool linked = false;
            foreach (var t in action.transitions) if (t.destinationState == loop) linked = true;
            if (!linked)
            {
                var t = action.AddTransition(loop);
                t.hasExitTime = true;
                t.exitTime = 1f;
                t.duration = 0f;     // 動きの最後とループの最初は同じポーズ
                t.hasFixedDuration = true;
            }
        }
        EditorUtility.SetDirty(ctrl);
    }

    static AnimatorState GetOrAddState(AnimatorStateMachine sm, string name, Motion motion, Vector3 pos)
    {
        AnimatorState state = null;
        foreach (var s in sm.states) if (s.state.name == name) state = s.state;
        if (state == null) state = sm.AddState(name, pos);
        state.motion = motion;
        state.writeDefaultValues = true;
        return state;
    }
}
