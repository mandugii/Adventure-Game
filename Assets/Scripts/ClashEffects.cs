using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer), typeof(AudioSource))]
public sealed class ClashEffects : MonoBehaviour
{
    public MeshRenderer playerFace;
    [FormerlySerializedAs("dummyFace")] public MeshRenderer cpuFace;
    public Material flash;
    Material playerColor, cpuColor;
    Mesh ink;
    AudioSource sound;
    AudioClip punch;
    readonly List<Vector3> vertices = new(700);
    readonly List<Color> colors = new(700);
    readonly List<int> triangles = new(1100);
    readonly Queue<(Vector3 point, float time)> playerTrail = new(), cpuTrail = new();
    readonly Color ivory = new Color(1, .95f, .79f);
    readonly Color pink = new Color(1, .05f, .018f);
    readonly Color gold = new Color(1, .58f, .04f);
    float effectClock;

    void Awake()
    {
        if (!playerFace) playerFace = GetComponent<CursorClash>().player.Find("Face").GetComponent<MeshRenderer>();
        playerColor = playerFace.sharedMaterial;
        cpuColor = cpuFace.sharedMaterial;
        ink = new Mesh { name = "Contact ink" };
        ink.MarkDynamic();
        GetComponent<MeshFilter>().sharedMesh = ink;
        sound = GetComponent<AudioSource>();
        punch = Punch();
    }

    public void ClearTrail()
    {
        playerTrail.Clear();
        cpuTrail.Clear();
    }

    public void ResetEffects()
    {
        if (playerColor) playerFace.sharedMaterial = playerColor;
        if (cpuColor) cpuFace.sharedMaterial = cpuColor;
        ClearTrail();
        if (ink) ink.Clear();
        if (sound) sound.Stop();
    }

    void OnDestroy()
    {
        Destroy(ink);
        Destroy(punch);
    }

    static AudioClip Punch()
    {
        const int rate = 44100;
        var random = new System.Random(7);
        var data = new float[rate / 2];
        float phase = 0, filtered = 0;
        for (int i = 0; i < data.Length; i++)
        {
            float t = (float)i / rate;
            phase += 2 * Mathf.PI * (52 + 195 * Mathf.Exp(-38 * t)) / rate;
            float noise = (float)random.NextDouble() * 2 - 1;
            filtered = Mathf.Lerp(filtered, noise, .23f);
            float thump = Mathf.Sin(phase) * Mathf.Exp(-11 * t);
            float crack = noise * Mathf.Exp(-82 * t) + filtered * Mathf.Exp(-18 * t);
            data[i] = Mathf.Clamp(.78f * thump + crack, -.95f, .95f);
        }
        var clip = AudioClip.Create("Snap", data.Length, 1, rate, false);
        clip.SetData(data, 0);
        return clip;
    }

    public void Hit(CursorClash game)
    {
        effectClock = 0;
        sound.pitch = game.Knockout ? .62f : Mathf.Lerp(1.22f, .81f, game.Strength);
        sound.PlayOneShot(punch, .5f + .45f * game.Strength);
    }

    static Vector3 Polar(float a) => new(Mathf.Cos(a), 0, Mathf.Sin(a));

    void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color tint)
    {
        int i = vertices.Count;
        vertices.Add(a); vertices.Add(b); vertices.Add(c); vertices.Add(d);
        for (int j = 0; j < 4; j++) colors.Add(tint);
        triangles.Add(i); triangles.Add(i + 1); triangles.Add(i + 2);
        triangles.Add(i); triangles.Add(i + 2); triangles.Add(i + 3);
    }

    void Burst(CursorClash game)
    {
        float age = game.HitAge;
        float power = .8f + .45f * game.Strength;
        Vector3 origin = game.Contact;
        float fade = 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.15f, .49f, age));
        float radius = power * (.31f + 1.61f * (1 - Mathf.Exp(-9 * age)));
        for (int i = 0; i < 48; i++)
        {
            Vector3 a = Polar(i * Mathf.PI / 24), b = Polar((i + 1) * Mathf.PI / 24);
            float inner = radius - .095f * fade;
            Quad(origin + a * inner, origin + a * radius, origin + b * radius, origin + b * inner,
                new Color(1, .87f, .51f, fade * .78f));
        }

        for (int i = 0; i < 29; i++)
        {
            float angle = i * 2.4f + .15f;
            Vector3 axis = Polar(angle), normal = Vector3.Cross(axis, Vector3.up);
            float variation = .48f + .52f * Mathf.Abs(Mathf.Sin(i * 27.8f));
            float r = (.2f + effectClock * 17 + .73f * (1 - Mathf.Exp(-30 * age))) * power * variation;
            Vector3 point = origin + axis * r;
            float length = (.24f + .57f * variation) * fade * power;
            float width = (.04f + .047f * variation) * fade;
            Color color = i % 3 == 0 ? pink : i % 3 == 1 ? gold : Color.white;
            color.a = fade;
            Quad(point - axis * length, point + normal * width, point + axis * length * .36f,
                point - normal * width, color);
        }
        float core = Mathf.Max(0, 1 - age * 4.8f) * power;
        for (int i = 0; i < 11; i++)
        {
            float angle = i * Mathf.PI * 2 / 11;
            Quad(origin, origin + Polar(angle - .39f) * (.43f * core),
                origin + Polar(angle) * core * (i % 3 == 0 ? 1.85f : 1.18f),
                origin + Polar(angle + .39f) * (.43f * core), Color.white);
        }
    }

    void Telegraph(CursorClash game)
    {
        Vector2 target = game.Cpu.AimPoint;
        Vector3 origin = game.opponent.position;
        Vector3 end = new(target.x, origin.y, target.y);
        Vector3 direction = (end - origin).normalized;
        Vector3 side = Vector3.Cross(direction, Vector3.up) * .034f;
        float charge = game.Cpu.Charge;
        Color tint = Color.Lerp(pink, gold, charge * charge);
        tint.a = .88f + .12f * charge;
        float radius = Mathf.Lerp(.87f, .38f, charge);
        float length = Vector3.Distance(end, origin) - radius;
        for (float d = .94f; d < length; d += .45f)
        {
            Vector3 a = origin + direction * d;
            Vector3 b = origin + direction * Mathf.Min(d + .23f, length);
            Quad(a - side*1.8f, a + side*1.8f, b + side*1.8f, b - side*1.8f, new Color(.04f,.02f,.01f,.85f));
            Quad(a - side, a + side, b + side, b - side, tint);
        }
        end.y = origin.y + .6f;
        for (int i = 0; i < 36; i++)
        {
            if (i % 9 < 2) continue;
            Vector3 a = Polar(i * Mathf.PI / 18), b = Polar((i + 1) * Mathf.PI / 18);
            Quad(end + a * radius, end + b * radius, end + b * (radius + .052f),
                end + a * (radius + .052f), tint);
        }
    }

    void Trail(Queue<(Vector3 point, float time)> trail, Vector3 position, Color color)
    {
        float now = Time.unscaledTime;
        trail.Enqueue((position, now));
        while (trail.Count > 0 && now - trail.Peek().time > .105f) trail.Dequeue();
        Vector3 last = trail.Peek().point;
        foreach (var sample in trail)
        {
            Vector3 current = sample.point;
            if ((current - last).sqrMagnitude < .0001f) continue;
            float f = 1 - (now - sample.time) / .105f;
            Vector3 side = Vector3.Cross(current - last, Vector3.up).normalized * (.21f * f);
            Color tint = color;
            tint.a = .43f * f;
            Quad(last - side, last + side, current + side, current - side, tint);
            last = current;
        }
    }

    public void Animate(CursorClash game)
    {
        vertices.Clear();
        triangles.Clear();
        colors.Clear();
        Trail(playerTrail, game.player.position, ivory);
        Trail(cpuTrail, game.opponent.position, pink);
        if (game.Cpu.Aiming) Telegraph(game);
        bool blink = game.HitAge < .135f;
        playerFace.sharedMaterial = blink && !game.PlayerScored ? flash : playerColor;
        cpuFace.sharedMaterial = blink && game.PlayerScored ? flash : cpuColor;
        if (game.HitAge < .49f)
        {
            effectClock += Time.deltaTime;
            Burst(game);
        }
        ink.Clear();
        if (vertices.Count == 0) return;
        ink.SetVertices(vertices);
        ink.SetColors(colors);
        ink.SetTriangles(triangles, 0);
    }
}
