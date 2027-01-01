using UnityEngine;

public enum BlastItem { Shoes, Pads, Liquid, Tail, Tuna, Fish, Bowl, Suit, Radio, Fear }

[System.Serializable]
public class BlastItemSettings
{
    [Range(0, .6f)] public float shoesBoost = .25f;
    [Range(0, .25f)] public float doubleChance = .20f;
    [Range(0, .2f)] public float dragReduction = .15f;
    [Range(0, .6f)] public float tailBoost = .30f;
    [Min(1)] public int tunaTaps = 20;
    [Min(.1f)] public float tunaSeconds = 3;
    [Min(1)] public int fishTaps = 15;
    [Min(.1f)] public float fishDistance = 1.5f;
    [Tooltip("생선 미사일의 추가 이동 거리를 나누어 달리는 시간 (초)")]
    [Range(.2f, 1f)] public float fishSeconds = .45f;
    [Range(0, .25f)] public float bowlReduction = .15f;
    [Min(.1f)] public float suitDistance = 3;
    [Range(0, .5f)] public float extraDanger = .15f;
    [Range(0, 1)] public float extraXP = .50f;
    [Range(0, 1)] public float fearBoost = .50f;
}

// One inventory per run. Suit rank is the number of unused charges.
public sealed class BlastItems
{
    static readonly string[] Names = { "운동화", "통통한 육구", "고양이 액체설", "로켓 꼬리", "참치캔",
        "생선 미사일", "대용량 밥그릇", "방호복", "방사능 참치", "겁쟁이" };
    static readonly int[] Caps = { 5, 4, 4, 5, 5, 5, 3, 3, 3, 3 };
    readonly int[] ranks = new int[Names.Length];
    readonly BlastItemSettings settings;
    public BlastItems(BlastItemSettings settings) => this.settings = settings;
    public static int Count => Names.Length;
    public static string Name(BlastItem id) => Names[(int)id];
    public static int Cap(BlastItem id) => Caps[(int)id];
    public int this[BlastItem item] => ranks[(int)item];

    public int TunaCharge { get; private set; }
    public int FishCharge { get; private set; }
    public float TunaLeft { get; private set; }
    public bool Sprinting => TunaLeft > 0;
    int TunaRank => this[BlastItem.Tuna];
    public float DragFactor => 1 - this[BlastItem.Liquid] * settings.dragReduction;
    public float LimitFactor => 1 + this[BlastItem.Tail] * settings.tailBoost;
    public float WaveFactor => 1 + this[BlastItem.Radio] * settings.extraDanger;
    public float XPFactor => 1 + this[BlastItem.Radio] * settings.extraXP;
    public float Boost(float danger) => (1 + this[BlastItem.Shoes] * settings.shoesBoost)
        * (1 + this[BlastItem.Fear] * settings.fearBoost * danger);

    int Shorten(int taps, int bowl) => Mathf.Max(1, Mathf.CeilToInt(taps * (1 - bowl * settings.bowlReduction)));
    int TunaCost(int rank, int bowl) => Shorten(settings.tunaTaps - 2 * (rank - 1), bowl);
    float Duration(int rank) => settings.tunaSeconds + (rank == 5 ? 2 : .5f * Mathf.Max(0, rank - 2));
    float Dash(int rank) => settings.fishDistance + .5f * (rank - 1);
    public int TunaGoal => TunaCost(TunaRank, this[BlastItem.Bowl]);
    public int FishGoal => Shorten(settings.fishTaps, this[BlastItem.Bowl]);
    public float TunaDuration => Duration(TunaRank);
    public float MissileSpeed { get; private set; }
    readonly System.Collections.Generic.List<(float phase, float distance)> bursts = new();

    public bool Available(BlastItem id) => this[id] < Cap(id) &&
        (id != BlastItem.Bowl || TunaRank > 0 || this[BlastItem.Fish] > 0);

    public void Take(BlastItem id)
    {
        if (Available(id)) ranks[(int)id]++;
    }

    // A doubled press contributes twice to ordinary thrust and tuna, once to fish.
    public int Inputs(float roll) => roll < this[BlastItem.Pads] * settings.doubleChance ? 2 : 1;

    public float Charge(int inputs)
    {
        if (TunaRank > 0 && !Sprinting)
        {
            TunaCharge += inputs;
            if (TunaCharge >= TunaGoal)
            {
                TunaCharge = 0;
                TunaLeft = TunaDuration;
            }
        }
        if (this[BlastItem.Fish] == 0) return 0;
        if (inputs > 0) FishCharge++;
        int times = FishCharge / FishGoal;
        FishCharge %= FishGoal;
        float distance = times * Dash(this[BlastItem.Fish]);
        if (times > 0) bursts.Add((0, distance));
        return distance;
    }

    public float Advance(float dt, float limit, float resistance, ref float speed)
    {
        // The sprint drives the same speed used for coasting after it ends.
        float sprint = Mathf.Min(dt, TunaLeft);
        if (sprint > 0) speed = limit;
        TunaLeft -= sprint;
        float before = speed;
        speed *= Mathf.Exp(-resistance * (dt - sprint));
        float travel = before * sprint + (before - speed) / resistance;

        // SmoothStep gives exact bonus distance even across overlapping bursts.
        MissileSpeed = 0;
        for (int i = bursts.Count - 1; i >= 0; i--)
        {
            var (phase, distance) = bursts[i];
            float next = Mathf.Min(1, phase + dt / settings.fishSeconds);
            travel += distance * (Mathf.SmoothStep(0, 1, next) - Mathf.SmoothStep(0, 1, phase));
            MissileSpeed += distance * 6 * next * (1 - next) / settings.fishSeconds;
            if (next >= 1) bursts.RemoveAt(i);
            else bursts[i] = (next, distance);
        }
        return travel;
    }

    public float Rescue()
    {
        if (this[BlastItem.Suit] == 0) return 0;
        ranks[(int)BlastItem.Suit]--;
        return settings.suitDistance;
    }

    // Cards preview the total effect after taking the next rank.
    public string Preview(BlastItem id)
    {
        int n = this[id] + 1;
        int bowl = this[BlastItem.Bowl];
        switch (id)
        {
            case BlastItem.Shoes: return $"연타 추진력 +{100*n*settings.shoesBoost:0}%\n한 번에 더 멀리 달려요";
            case BlastItem.Pads: return $"{100*n*settings.doubleChance:0}% 확률로 2회 입력\n추진력과 참치캔 충전 두 배";
            case BlastItem.Liquid: return $"감속률 -{100*n*settings.dragReduction:0}%\n손을 떼도 속도가 오래가요";
            case BlastItem.Tail: return $"최고 속도 +{100*n*settings.tailBoost:0}%\n참치캔도 더 빨라져요";
            case BlastItem.Tuna: return $"{TunaCost(n,bowl)}회 입력마다 {Duration(n):0.#}초 전력 질주\n종료 후 서서히 감속해요";
            case BlastItem.Fish: return $"직접 {FishGoal}회 연타하면 +{Dash(n):0.#} m\n전력 질주 중에도 추가 가속";
            case BlastItem.Bowl: return $"필요 입력 -{100*n*settings.bowlReduction:0}%\n참치캔과 생선 미사일에 적용";
            case BlastItem.Suit: return $"폭발에 닿으면 {settings.suitDistance:0.#} m 전진\n일회용 보호막 {n}개 보유";
            case BlastItem.Radio: return $"경험치 +{100*n*settings.extraXP:0}%\n폭발 속도 +{100*n*settings.extraDanger:0}%";
            case BlastItem.Fear: return $"추진력 최대 +{100*n*settings.fearBoost:0}%\n폭발이 가까울수록 강해져요";
            default: return "";
        }
    }
}
