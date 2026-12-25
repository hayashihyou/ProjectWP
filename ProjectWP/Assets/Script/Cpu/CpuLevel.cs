/// <summary>
/// CPU の強さ。None は「CPU の枠ではない」(人間がいる枠など)で、待機所では選べない。
/// 並び順は、待機所の ◀▶ で切り替わる順番と同じ。
/// </summary>
public enum CpuLevel
{
    None = 0,   // CPU の枠ではない
    Easy = 1,   // やさしい
    Normal = 2, // ふつう
    Strong = 3, // つよい
    Expert = 4, // たつじん
}

public static class CpuLevelExtensions
{
    /// <summary>画面に出す名前</summary>
    public static string ToLabel(this CpuLevel level)
    {
        switch (level)
        {
            case CpuLevel.Easy: return "やさしい";
            case CpuLevel.Normal: return "ふつう";
            case CpuLevel.Strong: return "つよい";
            case CpuLevel.Expert: return "たつじん";
            default: return "";
        }
    }
}
