using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using static UnityEngine.Mathf;

// These meshes are saved as project assets, so Scene and Game views work before Play.
// Regenerate them in place after changing the geometry below.
internal sealed class BlastScenery
{
    const string Folder = "Assets/BlastRunArt";
    const float Length = BlastRoad.TileLength;
    readonly System.Random random = new(1337);

    readonly List<Vector3> points = new(), normals = new();
    readonly List<int> triangles = new();
    readonly List<Color32> colors = new();
    readonly Vector3[] cube, cubeNormals;
    readonly int[] cubeIndices;
    const int Sand = 0xF4A262, Ink = 0x2C2741, Yellow = 0xFFCB35, White = 0xFFF4CE;
    float Roll(float a, float b) => Lerp(a, b, (float)random.NextDouble());

    [MenuItem("Tools/Blast Run/Regenerate scenery meshes")]
    public static void Regenerate()
    {
        if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets","BlastRunArt");
        new BlastScenery();
        AssetDatabase.SaveAssets();
    }

    BlastScenery()
    {
        var source = GameObject.CreatePrimitive(PrimitiveType.Cube);
        var mesh = source.GetComponent<MeshFilter>().sharedMesh;
        Object.DestroyImmediate(source);
        cube = mesh.vertices;
        cubeIndices = mesh.triangles;
        cubeNormals = mesh.normals;
        BuildTile();
        Batch("Highway");
        Skyline();
        Batch("Ground Zero");
        BuildWall();
        Batch("Shock Wave");
        for (int i = 0; i < 72; i++)
            Box(Roll(-2, 5), Roll(.025f, 1.45f), Roll(-.7f, .32f), .013f, .013f, Roll(.04f, .29f),
                i % 3 == 0 ? 0xFF4C14 : 0xFFFF8C, Roll(-17, 9));
        Batch("Cinders");
        for (int i = 0; i < 14; i++)
            Puff(Roll(-.28f, .28f), Roll(.03f, .16f), Roll(-1.04f, -.48f), Roll(.06f, .17f), .085f, .12f, White);
        Batch("Paw dust");
    }

    void BuildTile()
    {
        Box(0, -.16f, 0, 45, .24f, Length, Sand);
        Box(0, -.052f, 0, 3.36f, .1f, Length, 0x555066);
        for (int side = -1; side <= 1; side += 2)
        {
            Box(1.52f * side, .001f, 0, .055f, .005f, Length, White);
            for (int j = 0; j < 12; j++)
                Box(1.674f * side, .002f, j - 5.5f, .12f, .033f, .99f, j % 2 == 0 ? White : 0xF44839);
        }
        for (int i = 0; i < 8; i++)
        {
            Box(0, .001f, 1.5f * i - 5.25f, .083f, .004f, .88f, Yellow);
            float z = i * 1.5f - 5.8f;
            Box(1.84f, .16f, z, .07f, .42f, .07f, Ink);
            Box(1.84f, .28f, z, .075f, .09f, .075f, Yellow);
        }
        for (int i = 0; i < 120; i++)
            Box(Roll(-1.45f, 1.45f), 0, Roll(-5.8f, 5.8f), Roll(.008f,.032f), .002f, Roll(.05f, .41f),
                i % 2 == 0 ? 0x605B70 : 0x47445C);
        for (int i = 0; i < 85; i++)
        {
            float x = Roll(2, 9), z = Roll(-5.8f, 5.8f);
            Box(x, -.03f, z, Roll(.05f,.24f), .025f, Roll(.1f, .7f), i % 2 == 0 ? 0xDD714D : 0xFFCF7B);
        }
        for (int i = 0; i < 9; i++)
        {
            float x = Roll(2.5f, 6.6f), z = i * 1.3f - 5.4f;
            float h = Roll(.44f,.86f);
            Box(x, h*.45f, z, .17f, h, .17f, 0x34736A);
            Box(x, h*.35f, z, .14f, .11f, .65f, 0x256966);
            for (int k = -1; k <= 1; k += 2)
                Box(x, h*(.49f+k*.045f), z+k*.27f, .12f, h*(.29f+.09f*k), .13f, 0x438673);
            Puff(x-.32f, 0, z+.41f, .51f, .32f, .36f, 0xB95844);
        }
    }

    void Skyline()
    {
        for (int j = 0; j < 18; j++)
        {
            float z = j * 1.6f - 17;
            float h = Roll(.8f, 2.35f);
            Box(10.8f, 0, z, 3, h*2, 2.1f, 0xB54947);
            Box(10.8f, h, z, 3.1f, .22f, 2.23f, 0xE3553C);
        }
        // Mushroom cap, incandescent column and two pressure rings.
        Vector3 core = new(3.8f, 0, -7.7f);
        for (int j = 0; j < 7; j++)
        {
            float d = .68f + Abs(3-j)*.26f;
            Puff(core.x, .24f*j, core.z, d, .9f, d, j%2 == 0 ? 0xFF6721 : 0xFFC82E, true);
        }
        for (int j = 0; j < 16; j++)
        {
            float a = j * PI / 8;
            Puff(core.x + Cos(a), 1.58f + Roll(-.08f,.08f), core.z + Sin(a), 1.32f, .84f, 1.2f, 0xFF5A12, true);
            Puff(core.x + .85f*Cos(a), 1.97f + Roll(-.1f,.1f), core.z + .85f*Sin(a), 1.45f, 1.1f, 1.32f, 0xD43125, true);
        }
        Puff(core.x, 2.12f, core.z, 2.46f, 1.43f, 2.41f, 0x9B2630, true);
        Ring(core + Vector3.up*1.52f, 2.18f);
        Ring(core + Vector3.up*.77f, 1.05f);
    }

    void BuildWall()
    {
        for (int j = 0; j < 38; j++)
        {
            float x = j * .36f - 4;
            float h = Roll(.86f,1.5f);
            Puff(x, .22f, -.32f, 1.2f, h, 1.01f, 0xE92713, true);
            Puff(x, .17f, -.012f, .92f, h*.67f, .8f, 0xFF7711, true);
            Puff(x, .032f, .25f, .85f, Roll(.17f,.56f), .65f, 0xFFDA28, true);
        }
        Box(2, .025f, .67f, 12, .05f, .06f, 0xFFFFBF);
        Box(2, .015f, .81f, 12, .03f, .025f, 0xFF6915);
    }

    // Vertex alpha distinguishes animated fire from solid scenery.
    static Color32 Tint(int rgb, bool flame = false) =>
        new((byte)(rgb>>16), (byte)(rgb>>8), (byte)rgb, (byte)(flame ? 0 : 255));

    void Box(float x, float y, float z, float w, float h, float d, int color, float pitch = 0)
    {
        int offset = points.Count;
        var q = Quaternion.Euler(pitch,0,0);
        for (int i = 0; i < cube.Length; i++)
        {
            points.Add(new Vector3(x,y,z) + q * Vector3.Scale(cube[i], new Vector3(w,h,d)));
            normals.Add(q * cubeNormals[i]);
            colors.Add(Tint(color));
        }
        foreach (int index in cubeIndices) triangles.Add(offset + index);
    }

    void Quad(int a, int b, int c, int d)
    {
        triangles.Add(a); triangles.Add(b); triangles.Add(c);
        triangles.Add(c); triangles.Add(d); triangles.Add(a);
    }

    void Puff(float x, float y, float z, float w, float h, float d, int color, bool fire = false)
    {
        const int slices = 14;
        for (int row = 0; row <= 9; row++)
        {
            float lat = PI * (row / 9f - .5f);
            for (int j = 0; j <= slices; j++)
            {
                float a = j * PI * 2 / slices;
                var n = new Vector3(Cos(a)*Cos(lat), Sin(lat), Sin(a)*Cos(lat));
                points.Add(new Vector3(x,y,z) + .5f * Vector3.Scale(n,new Vector3(w,h,d)));
                normals.Add(n);
                colors.Add(Tint(color,fire));
                int k = points.Count - 1;
                if (j > 0 && row > 0) Quad(k-slices-2, k-1, k, k-slices-1);
            }
        }
    }

    void Ring(Vector3 center, float radius)
    {
        for (int j = 0; j <= 80; j++)
        {
            float a = j * PI / 40;
            for (int i = 0; i < 2; ++i)
            {
                points.Add(center + new Vector3(Cos(a)*radius,.044f*i,Sin(a)*radius));
                normals.Add(Vector3.up);
                colors.Add(Tint(0xFFF5AA));
            }
            int k = points.Count-1;
            if (j > 0) { Quad(k-3,k-2,k,k-1); Quad(k-1,k,k-2,k-3); }
        }
    }

    void Batch(string name)
    {
        var path = $"{Folder}/{name}.asset";
        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        bool create = !mesh;
        if (create) mesh = new Mesh { name = name };
        else mesh.Clear();
        mesh.SetVertices(points);
        mesh.SetNormals(normals);
        mesh.SetColors(colors);
        mesh.SetTriangles(triangles,0);
        if (create) AssetDatabase.CreateAsset(mesh,path);
        else EditorUtility.SetDirty(mesh);
        points.Clear(); normals.Clear(); colors.Clear(); triangles.Clear();
    }
}
