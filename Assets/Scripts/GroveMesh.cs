using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Rebuild the same geometry for preview and play without serializing hundreds
// of thousands of vertices into the scene.
[ExecuteAlways, RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public sealed class GroveMesh : MonoBehaviour
{
    public enum Kind { Ground, Undergrowth, Stream, Rocks, Stump, Crown, Chip, Arrow, WoodlandTree, Bridge, Outpost }
    public enum Landscape { Forest, Clearing, Battery }
    public Kind kind;
    public Landscape landscape;
    public int seed;
    public bool birch;
    Mesh generated;

    void OnEnable()
    {
        var builder = new GroveGeometry(seed, landscape);
        switch (kind)
        {
            case Kind.Ground: builder.Land(false); break;
            case Kind.Stream: builder.Land(true); break;
            case Kind.Undergrowth: builder.Meadow(); break;
            case Kind.Rocks: builder.Stones(); break;
            case Kind.Stump: builder.Stump(birch); break;
            case Kind.Crown: builder.Tree(birch); break;
            case Kind.Chip: builder.Chip(); break;
            case Kind.Arrow: builder.Pointer(); break;
            case Kind.WoodlandTree: builder.WoodlandTree(birch); break;
            case Kind.Bridge: builder.Bridge(); break;
            case Kind.Outpost: builder.Outpost(); break;
        }
        generated = builder.Build(kind.ToString());
        GetComponent<MeshFilter>().sharedMesh = generated;
        if (TryGetComponent<MeshCollider>(out var ground)) ground.sharedMesh = generated;
    }

    void OnDisable()
    {
        if (!generated) return;
        if (Application.isPlaying) Destroy(generated);
        else DestroyImmediate(generated);
    }
}

sealed class GroveGeometry
{
    readonly System.Random random;
    readonly List<Vector3> positions = new();
    readonly List<Color32> colors = new();
    readonly List<int> indices = new();
    const float Tau = 2 * Mathf.PI;
    static readonly Vector3 Up = Vector3.up;

    readonly GroveMesh.Landscape landscape;
    public GroveGeometry(int seed, GroveMesh.Landscape landscape)
    {
        random = new System.Random(seed);
        this.landscape = landscape;
    }
    float R(float lo = 0, float hi = 1) => Mathf.Lerp(lo, hi, (float)random.NextDouble());
    static Color C(int rgb) => new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);
    static Vector3 Dir(float a) => new(Mathf.Cos(a), 0, Mathf.Sin(a));
    static Color Tint(Color c, float f, float wind = 0) => new(c.r * f, c.g * f, c.b * f, wind);

    public Mesh Build(string name)
    {
        Mesh mesh = new Mesh { name = name, hideFlags = HideFlags.DontSave };
        if (positions.Count >= 65535) mesh.indexFormat = IndexFormat.UInt32;
        mesh.SetVertices(positions);
        mesh.SetColors(colors);
        mesh.SetTriangles(indices, 0);
        mesh.RecalculateNormals();
        return mesh;
    }

    void Vertex(Vector3 p, Color color)
    {
        positions.Add(p);
        colors.Add(color);
    }

    void Face(int a, int b, int c)
    {
        indices.Add(a); indices.Add(b); indices.Add(c);
    }

    void Tri(Vector3 a, Vector3 b, Vector3 c, Color baseColor, Color tip)
    {
        int n = positions.Count;
        Vertex(a, baseColor); Vertex(b, baseColor); Vertex(c, tip);
        Face(n, n + 1, n + 2);
    }

    void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color col)
    {
        int n = positions.Count;
        Vertex(a, col); Vertex(b, col); Vertex(c, col); Vertex(d, col);
        Face(n, n + 1, n + 2); Face(n, n + 2, n + 3);
    }

    static float Noise(float x, float z) => Mathf.PerlinNoise(42 + x, 75 + z);
    static float Trail(float z) => -1.7f + .33f * z + 1.36f * Mathf.Sin(z * .43f + .61f);
    static float River(float z) => 7.9f + 1.21f * Mathf.Sin(.39f * z + .8f) - .16f * z;
    static float Width(float z) => 1.11f + .45f * Noise(6, z * .58f);
    static float Bank(float x, float z) => Mathf.Abs(x - River(z)) - Width(z);
    float Path(float x, float z)
    {
        float edge = (Noise(x * 1.7f, z * 1.7f) - .5f) * .51f;
        if (landscape == GroveMesh.Landscape.Clearing)
        {
            float radius = new Vector2(x * .61f, z + .3f).magnitude;
            float pool = radius * .32f + (Noise(x*.65f,z*.65f)-.5f)*.47f;
            float crossing = Mathf.Abs(z - 1.7f + .17f*x + Mathf.Sin(x*.6f)*.44f);
            return Mathf.Min(pool, crossing) + edge;
        }
        if (landscape == GroveMesh.Landscape.Battery)
        {
            float road = Mathf.Abs(x - 1.3f * Mathf.Sin((z - 2) * .39f));
            float tracks = Mathf.Abs(road - .82f) * 1.62f + .19f;
            float yard = Mathf.Max(Mathf.Abs(x) - 3.6f, Mathf.Abs(z - 3.14f) - 1.68f);
            return Mathf.Min(tracks, yard) + edge*.63f;
        }
        return Mathf.Abs(x - Trail(z)) + edge;
    }

    public static float Height(float x, float z)
    {
        float relief = .31f * (Noise(.32f*x, .32f*z) - .5f) + .065f * Noise(x*1.5f, z*1.5f);
        return Mathf.Lerp(-.58f, relief, Mathf.SmoothStep(0, 1, Mathf.InverseLerp(-.44f, .54f, Bank(x,z))));
    }

    public void Land(bool water)
    {
        int nx = water ? 28 : 290, nz = water ? 180 : 176;
        for (int i = 0; i <= nz; i++)
        for (int j = 0; j <= nx; j++)
        {
            float z = Mathf.Lerp(-14, 14, i / (float)nz);
            float u = j / (float)nx * 2 - 1;
            float x = water ? River(z) + u * (Width(z) + .34f) : 23 * u;
            if (water)
            {
                Color stream = Color.Lerp(C(0x246166), C(0x83ba99), Mathf.Pow(Mathf.Abs(u), 1.6f));
                Vertex(new Vector3(x, -.235f, z), Tint(stream, R(.92f,1.05f)));
            }
            else
            {
                Color c = Color.Lerp(C(0x4b682e), C(0x92a44b), Noise(x*.39f,z*.39f));
                c = Color.Lerp(C(0xbe985f), c, Mathf.InverseLerp(.53f,1.23f,Path(x,z)));
                c = Color.Lerp(C(0x877760), c, Mathf.InverseLerp(0,.61f,Bank(x,z)));
                // Continue the forest floor outside the detailed area on extra-wide or tall displays.
                float px = landscape != GroveMesh.Landscape.Forest && Mathf.Abs(u)==1 ? u*120 : x;
                float pz = landscape != GroveMesh.Landscape.Forest && (i==0 || i==nz) ? z*8 : z;
                Vertex(new Vector3(px,Height(x,z),pz), Tint(c,R(.88f,1.07f)));
            }
            if (i == 0 || j == 0) continue;
            int n = positions.Count - 1;
            Face(n-nx-2, n-1, n);
            Face(n-nx-2, n, n-nx-1);
        }
    }

    public void Meadow()
    {
        for (int i=0; i<23000; i++)
        {
            float x=R(-17,17), z=R(-10,10);
            float density = Mathf.InverseLerp(.58f,1.26f,Path(x,z));
            if (Bank(x,z)<.17f || R()>density) continue;
            var p = new Vector3(x, Height(x,z)-.015f, z);
            float size = R(.08f,.32f) * (1 + .45f * Mathf.Sin(x*3+z));
            Color c = Color.Lerp(C(0x568438), C(0xbabd50), Noise(x*.7f,z*.7f));
            for (int j=0; j<4; j++)
            {
                Vector3 axis = Dir(R(0,Tau));
                Vector3 side = Vector3.Cross(Up,axis)*R(.009f,.027f);
                Vector3 foot = p + axis*.035f;
                Tri(foot-side,foot+side,foot+axis*size*.49f+Up*size*R(.6f,1.2f),Tint(c,.57f),Tint(c,R(.86f,1.23f),1));
            }
            if (R()<.014f) Fern(p,R(.28f,.65f));
            if (R()<.019f) Flowers(p,R()<.66f ? C(0xfff9db) : C(0xffb331));
        }
    }

    void Fern(Vector3 p, float size)
    {
        for (int i=0;i<9;i++)
        {
            Vector3 d = Dir(i*2.4f);
            Vector3 side = Vector3.Cross(Up,d);
            Color c = Color.Lerp(C(0x3a772c), C(0x93b93c), R());
            for (int j=1;j<=6;j++)
            {
                float t=j/7f;
                Vector3 a=p+size*(d*t+Up*(.22f+Mathf.Sin(t*2.8f)*.42f));
                for (int sign=-1;sign<=1;sign+=2)
                    Tri(a,a+d*size*.18f,a+size*(d*.24f+side*sign*(.23f-.16f*t)),Tint(c,.7f),Tint(c,1.16f,.65f));
            }
        }
    }

    void Flowers(Vector3 p, Color c)
    {
        for (int i=0;i<4;i++)
        {
            Vector3 bud = p + Dir(R(0,Tau))*R(.02f,.22f) + Up*R(.17f,.35f);
            Tri(p,p+Vector3.right*.012f,bud,C(0x4c7523),C(0x869439));
            for (int j=0;j<5;j++)
            {
                Vector3 d=Dir(j*Tau/5);
                Tri(bud,bud+Dir(j*Tau/5+.6f)*.051f,bud+d*.066f+Up*.023f,C(0xe1a430),c);
            }
        }
    }

    public void Stones()
    {
        for(int i=0;i<1850;i++)
        {
            float z=R(-10,10);
            float x=i<810 ? River(z)+(R()<.5f?-1:1)*(Width(z)+R(-.43f,.45f)) :
                    i<1550 ? Trail(z)+R(-1.16f,1.16f) : R(-16,16);
            if (landscape != GroveMesh.Landscape.Forest && i>=810)
            {
                if (i<1550) x=R(-6,6);
                else if (Mathf.Abs(x)<5 && Mathf.Abs(z)<4.7f) continue;
            }
            float size=i<810 ? R(.045f,.25f) : i<1550 ? R(.013f,.068f) : R(.11f,.52f);
            var p=new Vector3(x,Height(x,z)-size*.14f,z);
            if (i<810) p.y=Mathf.Max(p.y,-.28f);
            Color stone = Color.Lerp(C(0x56534b), C(0xa59e8f), R());
            if (i>=810 && i<1550) stone=Color.Lerp(stone,C(0xc3a473),.58f);
            Vector3 prev=p+Vector3.right*size;
            Vector3 top=p+Up*size*R(.52f,1.38f);
            for(int k=1;k<=7;k++)
            {
                var next=p+Dir(k*Tau/7)*size*R(.73f,1.25f);
                var a=Vector3.Lerp(prev,top,.44f)+Up*size*.28f;
                var b=Vector3.Lerp(next,top,.44f)+Up*size*.28f;
                Quad(prev,a,b,next,Tint(stone,R(.62f,.87f)));
                Tri(a,b,top,Tint(stone,.91f),Tint(stone,1.1f));
                prev=next;
            }
        }
    }

    // The stump and the falling trunk use the same broken edge around their cut.
    static float Edge(int i) => .43f + (i%2==0 ? .085f : -.041f) + Mathf.Sin((i%12)*4.41f)*.04f;

    public void Stump(bool birch)
    {
        Color bark = C(birch ? 0xb4ad8d : 0x62412a);
        for (int i=0;i<12;i++)
        {
            var d=Dir(i*Tau/12); var e=Dir((i+1)*Tau/12);
            var a=d*.194f+Up*Edge(i); var b=e*.194f+Up*Edge(i+1);
            Quad(d*.296f-Up*.12f,a,b,e*.296f-Up*.12f,Tint(bark,R(.64f,1.22f)));
            Tri(a,b,Up*.38f,C(0xf5c181),C(0xa86738));
            if(i%2==0)
                Tri(d*.24f+e*.11f,d*.205f+Up*.24f,d*R(.48f,.79f)-Up*.02f,bark,Tint(bark,.62f));
        }
    }

    void Branch(Vector3 a,Vector3 b,float radius,float end,Color bark,int sides)
    {
        Vector3 axis=(b-a).normalized;
        Vector3 x=Vector3.Cross(axis,Mathf.Abs(axis.x)<.94f?Vector3.right:Up).normalized;
        Vector3 y=Vector3.Cross(axis,x);
        for(int i=0;i<sides;i++)
        {
            Vector3 D(int k) => x*Mathf.Cos(k*Tau/sides)+y*Mathf.Sin(k*Tau/sides);
            var u=D(i);var v=D(i+1);
            Quad(a+u*radius,b+u*end,b+v*end,a+v*radius,Tint(bark,R(.66f,1.18f)));
        }
    }

    public void Tree(bool birch)
    {
        Color bark = C(birch ? 0xcfc8b0 : 0x67472f);
        for (int i=0;i<12;i++)
        {
            var d=Dir(i*Tau/12);var e=Dir((i+1)*Tau/12);
            var a=d*.194f+Up*Edge(i);var b=e*.194f+Up*Edge(i+1);
            Quad(a,d*.155f+Up*1.58f,e*.155f+Up*1.58f,b,Tint(bark,R(.66f,1.19f)));
            Tri(a,b,Up*.38f,C(0xf2c28a),C(0xba7646));
        }
        Branch(Up*1.58f,Up*4.6f,.155f,.032f,bark,10);
        if (birch)
        {
            for (int i=0;i<30;i++)
            {
                float y=R(.55f,3.6f);
                Vector3 d=Dir(R(0,Tau));
                Vector3 p=d*(.205f-y*.036f)+Up*y;
                Vector3 tangent=Vector3.Cross(Up,d)*R(.05f,.12f);
                Tri(p-tangent,p+tangent,p+Up*.053f,C(0x453932),C(0x80684b));
            }
            for (int j=0;j<17;j++)
            {
                var start=Up*(1.56f+j*.158f);
                Vector3 d=Dir(j*2.4f);
                var tip=start+d*R(.61f,1.43f)*(1-j*.036f)+Up*R(.72f,1.38f);
                Branch(start,tip,.064f,.015f,bark,5);
                Leaves(tip,.71f,j);
            }
        }
        else
        {
            for (int j=0;j<61;j++)
            {
                float f=j/61f;
                Vector3 d=Dir(j*2.4f+R(-.14f,.14f));
                var p=Up*(1.13f+f*3.68f);
                float length=(1.34f-1.22f*f)*R(.8f,1.2f);
                var end=p+length*d+Up*.08f;
                Branch(p,end,.046f,.009f,bark,4);
                PineSpray(p,d,length,f);
            }
        }
    }

    void PineSpray(Vector3 p,Vector3 d,float length,float high)
    {
        Vector3 side=Vector3.Cross(Up,d);
        Color c=Color.Lerp(C(0x1a4832),C(0x5b8745),high*.75f+R(0,.24f));
        for(int j=0;j<13;j++)
        {
            float f=j/13f;
            var start=p+d*f*length+Up*(.04f+.12f*Mathf.Sin(f*4.5f));
            for(int sign=-1;sign<=1;sign+=2)
            {
                Vector3 end=start+length*(d*R(.16f,.36f)+side*sign*(.37f-.26f*f))+Up*R(-.16f,.26f);
                Tri(start,start+Up*.115f+d*.13f,end,Tint(c,R(.56f,.87f)),Tint(c,1.27f,1));
                Tri(start-side*.095f,start+side*.095f,end+Up*.083f,Tint(c,.73f),Tint(c,R(1,1.43f),1));
            }
        }
    }

    void Leaves(Vector3 center,float radius,int layer)
    {
        Color c=Color.Lerp(C(0x4b7224),C(0xc0b445),layer*.044f+R(0,.27f));
        for (int j=0;j<95;j++)
        {
            Vector3 d=Dir(R(0,Tau));
            float y=R(-1,1);
            Vector3 start=center+radius*(d*Mathf.Sqrt(1-y*y)+Up*y)*R(.4f,1);
            Vector3 axis=Dir(R(0,Tau));
            Vector3 side=Vector3.Cross(Up,axis)*R(.064f,.145f);
            var tip=start+axis*R(.14f,.32f)+Up*R(-.13f,.18f);
            float shade=.91f+.25f*y;
            Tri(start-side,start+side,tip,Tint(c,shade),Tint(c,shade*1.24f,1));
            Tri(start-side,start+side,start-axis*.14f-Up*.06f,Tint(c,shade),Tint(c,shade*.81f,.45f));
        }
    }

    public void Chip() => Branch(-Up*.5f, Up*.5f,.5f,.18f,C(0xe7ae67),4);

    // A gentle lean makes the height of the trees visible from directly above.
    public void WoodlandTree(bool birch)
    {
        Stump(birch);
        Tree(birch);
        Vector3 lean = new(R(-.105f,.105f), -.23f, R(.15f,.27f));
        for (int i=0; i<positions.Count; i++) positions[i] += lean * positions[i].y;
    }

    void Block(Vector3 center, Vector3 size, Color color, float yaw=0)
    {
        Quaternion rot = Quaternion.Euler(0,yaw,0);
        Vector3 a=rot*Vector3.right*size.x*.5f, b=rot*Vector3.forward*size.z*.5f;
        Vector3 bottom = center-Up*size.y*.5f, top=bottom+Up*size.y;
        Quad(top-a-b,top-a+b,top+a+b,top+a-b,color);
        Color side=Tint(color,.82f);
        for(int i=0;i<4;i++)
        {
            Quad(bottom-a-b,bottom-a+b,top-a+b,top-a-b,side);
            (a,b)=(b,-a);
        }
    }

    public void Bridge()
    {
        Color timber=C(0x865536);
        for(int i=-9;i<=9;i++)
        {
            Vector3 p=new(i*.227f, .27f-.0012f*i*i, R(-.026f,.026f));
            Block(p,new Vector3(.215f,.14f,R(1.40f,1.52f)),Tint(C(0xae8053),R(.77f,1.18f)),R(-1,1));
            for(int s=-1;s<=1;s+=2)
            {
                Vector3 nail=p+Vector3.forward*(s*.48f)+Up*.071f;
                Branch(nail,nail+Up*.013f,.026f,.026f,C(0x42352e),6);
            }
        }
        for(int s=-1;s<=1;s+=2)
        {
            Vector3 mid=Vector3.forward*s*.66f;
            Block(mid+Up*.085f,new Vector3(4,.21f,.18f),timber);
            Block(mid+Up*.74f,new Vector3(4.18f,.085f,.089f),timber);
            for(int i=-2;i<=2;i++)
            {
                Vector3 p=mid+Vector3.right*(i*.95f);
                Branch(p-Up*.52f,p+Up*.82f,.084f,.069f,timber,8);
                Block(p+Up*.83f,Vector3.one*.123f,C(0xc69863));
            }
        }
    }

    public void Outpost()
    {
        // Laid stone foundation and stepped retaining walls around the gun emplacements.
        Block(Up*.16f,new Vector3(6.7f,.72f,2.9f),C(0x545144));
        for(int s=-1;s<=1;s+=2)
        {
            for(int i=0;i<4;i++)
            {
                Vector3 p=new(s*3.53f,.18f,-1.06f+i*.708f);
                Block(p,new Vector3(.33f,.82f,.68f),Tint(C(0xa1987a),R(.8f,1.1f)));
                Block(p+Up*.42f,new Vector3(.20f,.035f,.45f),C(0x494939));
            }
            for(int i=0;i<5;i++)
            {
                Vector3 p=new(s*(.98f+i*.53f),.13f,-1.6f);
                Block(p,new Vector3(.5f,.55f,.28f),C(0x817765));
                Block(p+Up*.28f,new Vector3(.265f,.025f,.26f),C(0xd8952d),-21);
            }
            for(int i=0;i<3;i++)
            {
                Vector3 p=new(s*(4.1f+.62f*(i%2)),.18f,-.91f+.79f*(i/2));
                float yaw=R(-14,14);
                Block(p,new Vector3(.56f,.66f,.68f),C(0x6d6b43),yaw);
                for(int j=-1;j<=1;j+=2)
                    Block(p+Up*.35f+Quaternion.Euler(0,yaw,0)*Vector3.right*(j*.18f),
                        new Vector3(.056f,.065f,.7f),C(0x343c31),yaw);
            }
        }
    }

    public void Pointer()
    {
        Vector2[] outline={new(0,0),new(0,-29),new(7,-22),new(12,-33),new(17,-31),new(12,-20),new(22,-20)};
        int[] tris={0,1,2, 0,2,5, 0,5,6, 2,3,4, 2,4,5};
        for (int layer=0;layer<2;layer++)
        {
            int n=positions.Count;
            foreach(var v in outline)
            {
                Vector2 p=layer==0 ? v : Vector2.Lerp(v,new Vector2(8,-17),.176f);
                Vertex(new Vector3(p.x,p.y,-layer*.014f)/38,layer==0 ? Color.black : Color.white);
            }
            for(int j=0;j<tris.Length;j+=3) Face(n+tris[j],n+tris[j+2],n+tris[j+1]);
        }
    }
}
