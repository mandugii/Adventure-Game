using System.Collections.Generic;
using UnityEngine;

[RequireComponent(typeof(MeshRenderer), typeof(MeshFilter), typeof(AudioSource))]
public sealed class SiegeEffects : MonoBehaviour
{
    public enum Cue { Launch, Block, Cut, Paste, Damage, Explode, Finale }
    struct Burst
    {
        public Vector2 point;
        public float age, size;
        public Color color;
    }

    static readonly Color Cyan = new(.02f, .93f, .74f);
    static readonly Color Red = new(1, .035f, .012f);
    static readonly Color Gold = new(1, .73f, .04f);
    static readonly Color Ink = new(.006f, .01f, .029f);
    readonly List<Burst> bursts = new();
    readonly List<Vector3> vertices = new(1500);
    readonly List<Color> colors = new(1500);
    readonly List<int> triangles = new(2250);
    readonly AudioClip[] clips = new AudioClip[7];
    Mesh mesh;
    AudioSource audioSource;

    void Awake()
    {
        mesh = new Mesh { name = "Missiles and targeting" };
        mesh.MarkDynamic();
        GetComponent<MeshFilter>().sharedMesh = mesh;
        audioSource = GetComponent<AudioSource>();
        for (int i = 0; i < clips.Length; i++) clips[i] = Sound((Cue)i);
    }

    public void Clear()
    {
        if (mesh) mesh.Clear();
        if (audioSource) audioSource.Stop();
        bursts.Clear();
    }

    void OnDestroy()
    {
        Destroy(mesh);
        foreach (var clip in clips) Destroy(clip);
    }

    static AudioClip Sound(Cue cue)
    {
        const int hz = 44100;
        float[] samples = new float[cue == Cue.Finale ? hz : hz / 3];
        var rng = new System.Random(51);
        float phase = 0, noise = 0;
        for (int i = 0; i < samples.Length; i++)
        {
            float t = i / (float)hz;
            float f = cue switch
            {
                Cue.Cut => 640 + 3500 * t,
                Cue.Paste => 960 - 2400 * t,
                Cue.Launch => 220 + 1800 * t,
                Cue.Block => 146 + 560 * Mathf.Exp(-18 * t),
                Cue.Damage => 83 + 172 * Mathf.Exp(-30 * t),
                _ => 44 + 135 * Mathf.Exp(-23 * t)
            };
            noise = Mathf.Lerp(noise, (float)rng.NextDouble() * 2 - 1, .25f);
            phase += Mathf.PI * 2 * f / hz;
            float tone = Mathf.Sin(phase) + .24f * Mathf.Sin(phase * 2.06f);
            float mix = cue == Cue.Cut || cue == Cue.Paste || cue == Cue.Block ? .04f : .65f;
            samples[i] = (tone * .42f + noise * mix) * Mathf.Exp(-6 * i / (float)samples.Length);
        }
        var clip = AudioClip.Create(cue.ToString(), samples.Length, 1, hz, false);
        clip.SetData(samples, 0);
        return clip;
    }

    public void Emit(Vector2 point, Cue cue)
    {
        float size = cue switch
        {
            Cue.Finale => 3.7f,
            Cue.Damage or Cue.Explode => 1.45f,
            Cue.Launch => .42f,
            _ => .75f
        };
        Color tint = cue switch
        {
            Cue.Cut or Cue.Block => Gold,
            Cue.Paste => Cyan,
            _ => Red
        };
        bursts.Add(new Burst { point = point, size = size, color = tint });
        audioSource.PlayOneShot(clips[(int)cue], Mathf.Min(.85f, .52f * size));
    }

    static Vector2 Dir(float radians) => new(Mathf.Cos(radians), Mathf.Sin(radians));
    static Color Fade(Color c, float alpha) => new(c.r, c.g, c.b, alpha);
    static Vector3 World(Vector2 p) => new(p.x, 6, p.y);

    void Quad(Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color tint)
    {
        int i = vertices.Count;
        vertices.Add(World(a)); vertices.Add(World(b)); vertices.Add(World(c)); vertices.Add(World(d));
        for (int j = 0; j < 4; j++) colors.Add(tint);
        triangles.Add(i); triangles.Add(i + 1); triangles.Add(i + 2);
        triangles.Add(i); triangles.Add(i + 2); triangles.Add(i + 3);
    }

    void Line(Vector2 a, Vector2 b, float width, Color tint)
    {
        Vector2 side = Vector2.Perpendicular(b - a).normalized * (width * .5f);
        Quad(a - side, a + side, b + side, b - side, tint);
    }

    void Circle(Vector2 p, float r, float thickness, Color tint)
    {
        for (int i = 0; i < 32; i++)
        {
            Vector2 a = Dir(i * Mathf.PI / 16), b = Dir((i + 1) * Mathf.PI / 16);
            Quad(p + a * r, p + b * r, p + b * (r + thickness), p + a * (r + thickness), tint);
        }
    }

    void Rocket(CoreSiege.Missile m, float time)
    {
        Vector2 p = m.position, d = m.heading, side = Vector2.Perpendicular(d);
        Color tint = m.friendly ? Cyan : Red;
        float flicker = Mathf.Sin(time * 38 + p.x * 3);
        Vector2 tail = p - d * .32f;
        Line(tail, tail - d * (.63f + flicker * .09f), .13f, Fade(tint, .34f));
        Line(tail, tail - d * (.32f + flicker * .06f), .07f, Color.white);
        if (m.selected)
        {
            float glow = .5f + .5f * Mathf.Sin(time * 14);
            Circle(p, .465f, .095f, Fade(Ink, .83f));
            Circle(p, .49f, .045f, Fade(Gold, .7f + .3f * glow));
            Line(p - d * .36f, p + d * .39f, .76f, Fade(Gold, .1f + .16f * glow));
            Line(p - d * .39f, p + d * .4f, .55f, Gold);
            Line(tail - side * .29f, tail + side * .29f, .19f, Gold);
        }
        Vector2 nose = p + d * .44f;
        Vector2 shoulder = p + d * .19f;
        Line(tail, shoulder, .36f, Ink);
        Line(tail, shoulder, .27f, Color.white);
        Line(tail + side * .078f, shoulder + side * .078f, .095f, new Color(.35f, .46f, .62f));
        Quad(shoulder - side * .158f, nose, nose, shoulder + side * .158f, tint);
        Line(p - d * .07f, p + d * .02f, .285f, tint);
        for (int sign = -1; sign <= 1; sign += 2)
        {
            Vector2 a = tail + side * (.10f * sign);
            Quad(a, a + side * (.15f * sign) - d * .042f,
                a + side * (.15f * sign) + d * .084f, a + d * .245f, tint);
        }
    }

    void Marquee(Rect area)
    {
        Vector2 a = area.min, b = new(area.xMax, area.yMin), c = area.max, d = new(area.xMin, area.yMax);
        Quad(a, b, c, d, Fade(Gold, .14f));
        Line(a, b, .065f, Ink); Line(b, c, .065f, Ink);
        Line(c, d, .065f, Ink); Line(d, a, .065f, Ink);
        Line(a, b, .025f, Gold); Line(b, c, .025f, Gold);
        Line(c, d, .025f, Gold); Line(d, a, .025f, Gold);
    }

    public void Draw(CoreSiege game, float dt)
    {
        vertices.Clear(); colors.Clear(); triangles.Clear();
        if (!game.Finished)
        {
            if (game.Dragging) Marquee(game.Selection);
            if (game.Warning > 0)
            {
                Vector3 gun = game.launchers[game.NextLauncher].position;
                Circle(new Vector2(gun.x, gun.z), .85f - .49f * game.Warning, .045f, Red);
            }
            if (game.Protected) Circle(game.Center, .84f, .035f, Fade(Cyan, .65f));
            foreach (var missile in game.Missiles) Rocket(missile, game.Clock);
            if (game.Clock - game.LastHit < .17f)
                Circle(game.Base, .92f, .14f, Color.white);
        }

        Finish(dt);
    }

    public void DrawSurvival(WildSurvival game, float dt)
    {
        vertices.Clear(); colors.Clear(); triangles.Clear();
        foreach(var u in game.Units)
        {
            var center=new Vector3(u.p.x+.075f,SurvivalModel.Floor-.035f,u.p.y-.085f);
            int first=vertices.Count;
            vertices.Add(center);colors.Add(Fade(Ink,.66f));
            for(int j=0;j<=14;j++)
            {
                var d=Dir(j*Mathf.PI/7)*u.Radius*1.52f;
                vertices.Add(center+new Vector3(d.x,0,d.y*.83f));colors.Add(Fade(Ink,0));
                if(j==0)continue;
                triangles.Add(first);triangles.Add(first+j);triangles.Add(first+j+1);
            }
        }
        if(game.Dragging) Marquee(game.Selection);
        if(game.Warning>0) Circle(game.Gun,.85f-.49f*game.Warning,.055f,Red);
        if(game.Grace>0 && !game.Lost) Circle(game.Center,.64f,.046f,Cyan);
        foreach(var u in game.Units)
        {
            float r=u.Radius+.115f;
            if(u.selected || u.ally || u.hit>0)
            {
                Circle(u.p,r-.028f,.116f,Fade(Ink,.84f));
                Circle(u.p,r,.057f,u.selected?Gold:u.ally?Cyan:Color.white);
            }
            if(u.role==SurvivalModel.Role.Tank || u.hp<100)
            {
                float max=u.role==SurvivalModel.Role.Tank?300:100;
                Vector2 p=u.p+Vector2.up*(r+.12f);
                Line(p-Vector2.right*.47f,p+Vector2.right*.47f,.128f,Ink);
                Vector2 a=p-Vector2.right*.44f;
                Line(a,a+Vector2.right*(.88f*u.hp/max),.074f,u.ally?Cyan:Red);
                if(max>100)for(int k=1;k<3;k++)
                {
                    Vector2 mark=a+Vector2.right*(.88f*k/3);
                    Line(mark-Vector2.up*.06f,mark+Vector2.up*.06f,.03f,Ink);
                }
            }
            if(!u.ally && u.cooldown>0 && u.cooldown<.37f && u.role!=SurvivalModel.Role.Infantry)
                Circle(u.p+u.dir*(r+.11f),.053f+u.cooldown*.3f,.055f,Gold);
        }
        foreach(var b in game.Bullets)
        {
            Vector2 d=b.v.normalized;
            Color tint=b.ally?Cyan:Red;
            Line(b.p-d*.51f,b.p,.086f,Fade(tint,.6f));
            Circle(b.p,.105f,.051f,Ink);
            Circle(b.p,.045f,.075f,tint);
            Circle(b.p,0,.069f,b.ally?Color.white:Gold);
        }
        foreach(var m in game.Rockets)Rocket(m,game.Clock);
        Finish(dt);
    }

    void Finish(float dt)
    {
        for (int j = bursts.Count - 1; j >= 0; j--)
        {
            var burst = bursts[j];
            burst.age += dt / (burst.size > 2 ? 1.12f : .4f);
            if (burst.age >= 1) { bursts.RemoveAt(j); continue; }
            bursts[j] = burst;
            float f = 1 - burst.age;
            float r = burst.size * (1 - f * f);
            Circle(burst.point, r, .085f * f, Fade(burst.color, f));
            for (int i = 0; i < 18; i++)
            {
                Vector2 dir = Dir(i * 2.4f);
                Vector2 tip = burst.point + dir * ((.64f + .64f * Mathf.Abs(Mathf.Cos(i * 8))) * r);
                Line(tip, tip - dir * (.38f * burst.size * f), .09f * f, i % 2 == 0 ? burst.color : Color.white);
            }
        }
        mesh.Clear();
        if (vertices.Count == 0) return;
        mesh.SetVertices(vertices);
        mesh.SetColors(colors);
        mesh.SetTriangles(triangles, 0);
    }
}
