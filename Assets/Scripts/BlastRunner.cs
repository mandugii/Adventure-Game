using UnityEngine;

// Apply world-space swings relative to the FBX bind pose so bone roll is preserved.
internal sealed class BlastRunner
{
    readonly Transform cat;
    readonly Transform[] joints;
    readonly Quaternion[] rest;
    readonly Quaternion facing;
    float stride;
    readonly Transform[] lids;
    readonly Quaternion[] open, focused;
    float squint;

    public BlastRunner(Transform cat)
    {
        this.cat = cat;
        if (cat.TryGetComponent<Animator>(out var animator)) animator.enabled = false;
        var bones = cat.GetComponentsInChildren<Transform>(true);
        Transform Bone(string name) => System.Array.Find(bones, t => t.name == name);
        Vector3 nose = Bone("Head").position - Bone("Thigh.R").parent.position;
        facing = Quaternion.FromToRotation(Vector3.ProjectOnPlane(nose, Vector3.up), Vector3.forward) * cat.rotation;
        cat.rotation = facing;
        string[] names = {
            "UpperArm.L", "Forearm.L", "FrontPaw.L", "UpperArm.R", "Forearm.R", "FrontPaw.R",
            "Thigh.L", "Shin.L", "Hock.L", "Thigh.R", "Shin.R", "Hock.R",
            "Neck", "Head", "Tail.001", "Tail.002", "Tail.003", "Tail.004", "Tail.005"
        };
        joints = System.Array.ConvertAll(names, Bone);
        rest = System.Array.ConvertAll(joints, t => t.localRotation);
        lids = System.Array.ConvertAll(new[] { "UpperEyelid.L", "LowerEyelid.L", "UpperEyelid.R", "LowerEyelid.R" }, Bone);
        open = System.Array.ConvertAll(lids, t => t ? t.localRotation : Quaternion.identity);
        // Each lid pivots around the eye on its local Y axis. The two eyes have different rest angles.
        float[] angles = { -92, 55, -101, 61 };
        focused = new Quaternion[lids.Length];
        for (int i = 0; i < lids.Length; i++)
            focused[i] = open[i] * Quaternion.AngleAxis(angles[i], Vector3.up);
    }

    public void Reset()
    {
        stride = squint = 0;
    }

    void Turn(int i, float pitch, float yaw = 0, float roll = 0)
    {
        joints[i].localRotation = rest[i];
        joints[i].rotation = Quaternion.Euler(pitch, yaw, roll) * joints[i].rotation;
    }

    public void Animate(float dt, float speed, float tempo, float impact, float focus, float headYaw = -12f)
    {
        // The lids start behind the eyeballs. Move through the hidden part of the arc quickly.
        float remaining = 1 - focus;
        squint = Mathf.MoveTowards(squint, 1 - remaining * remaining * remaining, dt * 7);
        for (int i = 0; i < lids.Length; i++)
            if (lids[i]) lids[i].localRotation = Quaternion.Slerp(open[i], focused[i], squint);

        float run = Mathf.Clamp01(speed / 1.8f);
        float sprint = Mathf.InverseLerp(1, 6, speed);
        stride += dt * (run * 1.1f + .64f * speed) * tempo * 2 * Mathf.PI;
        float beat = Mathf.Sin(stride * 2);
        float bounce = .009f * Mathf.Sin(Time.time * 4) + run * (.025f + .032f * beat);
        cat.SetPositionAndRotation(Vector3.up * bounce, facing);
        for (int i = 0; i < 4; ++i)
        {
            bool fore = i < 2;
            float angle = stride + (i % 2 == 0 ? 0 : Mathf.PI) + (fore ? 0 : Mathf.PI);
            float swing = (30 + 19 * sprint) * Mathf.Sin(angle) * run;
            float fold = Mathf.Max(0, Mathf.Cos(angle)) * run * (fore ? -37 : 42);
            Turn(i * 3, swing - fold * .5f);
            Turn(i * 3 + 1, fold);
            Turn(i * 3 + 2, -.65f * swing - .6f * fold);
        }
        Turn(12, -5 - 4 * beat * run, headYaw);
        Turn(13, -4 + 3 * beat * run, headYaw, Mathf.Sin(Time.time * 2.5f) * 4);
        for (int i = 14; i < joints.Length; ++i)
            Turn(i, (i == 14 ? -27 * run : 0) + 7 * Mathf.Sin(Time.time * 5 - i * .87f),
                8 * Mathf.Sin(Time.time * 4 - i * .74f));

        if (impact <= 0) return;
        // Spin about the belly, not the FBX pivot at the soles.
        float t = Mathf.Min(impact, 1);
        Quaternion spin = Quaternion.Euler(510 * t, 65 * t, -275 * t);
        Vector3 pivot = Vector3.up * .42f;
        cat.SetPositionAndRotation(pivot + Vector3.up * (3.9f * t - 4 * t * t)
            + Vector3.forward * t * .84f - spin * pivot, spin * facing);
    }
}
