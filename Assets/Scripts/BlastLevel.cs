using UnityEngine;

public sealed class BlastLevel
{
    readonly int[] costs;
    readonly BlastItem[] pool = new BlastItem[BlastItems.Count];
    public readonly BlastItem[] choices = new BlastItem[3];
    public int ChoiceCount { get; private set; }
    public int Number { get; private set; } = 1;
    public float XP { get; private set; }
    public int Required => Mathf.Max(1, costs[Mathf.Min(Number - 1, costs.Length - 1)]);

    public BlastLevel(int[] costs) => this.costs = costs != null && costs.Length > 0 ? costs : new[] { 800 };

    public bool Earn(float gain, BlastItems items)
    {
        XP += gain;
        if (XP < Required) return false;
        XP -= Required;
        Number++;
        ChoiceCount = 0;
        int count = 0;
        for (int i = 0; i < BlastItems.Count; i++)
        {
            var item = (BlastItem)i;
            if (!items.Available(item)) continue;
            if (Number == 2 && item == BlastItem.Tuna) choices[ChoiceCount++] = item;
            else pool[count++] = item;
        }
        // Draw without replacement, even when only one or two upgrades remain.
        while (count > 0 && ChoiceCount < choices.Length)
        {
            int pick = Random.Range(0, count);
            choices[ChoiceCount++] = pool[pick];
            pool[pick] = pool[--count];
        }
        return ChoiceCount > 0;
    }
}
