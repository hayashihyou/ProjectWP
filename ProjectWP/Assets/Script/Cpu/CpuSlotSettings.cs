using System;
using UnityEngine;

/// <summary>
/// 待機所で決めた「どの枠に、どの強さの CPU を入れるか」を、シーンをまたいで覚えておく場所。
/// CPU を動かす側(ミニゲームなど)は、ここを読むだけでよい。全員の端末で同じ値が入っている。
///
/// 使い方:
///   CpuLevel level = CpuSlotSettings.GetLevel(2);  // 3P の CPU の強さ(人間の枠なら None)
///
/// 書き込むのは CpuSetupState(待機所で同期された値を写す)と、PlayerSlot(CPU のキャラクターが出たときに写す)だけ。
/// </summary>
public static class CpuSlotSettings
{
    private static readonly CpuLevel[] Levels = new CpuLevel[PlayerSlotManager.SlotCount];

    /// <summary>その枠(0 = 1P)の CPU の強さ。人間の枠は None</summary>
    public static CpuLevel GetLevel(int slotIndex)
    {
        return slotIndex >= 0 && slotIndex < Levels.Length ? Levels[slotIndex] : CpuLevel.None;
    }

    public static void SetLevel(int slotIndex, CpuLevel level)
    {
        if (slotIndex >= 0 && slotIndex < Levels.Length) Levels[slotIndex] = level;
    }

    // ドメインリロードなしで Play し直したとき、前回の設定が残らないようにする
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetAll()
    {
        Array.Clear(Levels, 0, Levels.Length);
    }
}
