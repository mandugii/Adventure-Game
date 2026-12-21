using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Mesh parts are shared by every squad. The parts only need physics after a kill.
public sealed class SurvivalModel
{
    public enum Role { Infantry, Gunner, Tank }
    public const float Floor = 1.28f;
    readonly Transform root;
    readonly Transform[] parts;
    readonly Role role;
    public Transform Root => root;

    public sealed class Factory
    {
        readonly Dictionary<(Role,bool),Mesh[]> cache = new();
        readonly Material paint;
        public Factory(Material material) => paint=material;
        public SurvivalModel Create(Role type,bool ally,Transform parent)
        {
            if(!cache.TryGetValue((type,ally),out var meshes))
                cache[(type,ally)]=meshes=Build(type,ally);
            return new SurvivalModel(type,ally,meshes,paint,parent);
        }
        public void Release()
        {
            foreach(var set in cache.Values) foreach(var m in set) Object.Destroy(m);
            cache.Clear();
        }
    }

    SurvivalModel(Role type,bool ally,Mesh[] meshes,Material paint,Transform parent)
    {
        role=type;
        root=new GameObject((ally?"Ally ":"Enemy ")+type).transform;
        root.SetParent(parent,false);
        parts=new Transform[meshes.Length];
        string[] names=type==Role.Tank ? new[]{"Tracks","Turret"} :
            new[]{"Body","Helmet","Left arm","Right arm","Left boot","Right boot"};
        for(int i=0;i<parts.Length;i++)
        {
            var part=new GameObject(names[i],typeof(MeshFilter),typeof(MeshRenderer));
            parts[i]=part.transform;
            parts[i].SetParent(root,false);
            part.GetComponent<MeshFilter>().sharedMesh=meshes[i];
            var r=part.GetComponent<MeshRenderer>();
            r.sharedMaterial=paint;
            r.shadowCastingMode=ShadowCastingMode.Off;
        }
    }

    public void Pose(Vector2 pos,Vector2 facing,float walk,float kick)
    {
        float angle=Mathf.Atan2(facing.x,facing.y)*Mathf.Rad2Deg;
        root.SetPositionAndRotation(new Vector3(pos.x,Floor,pos.y),Quaternion.Euler(0,angle,0));
        if(role==Role.Tank)
        {
            parts[0].localPosition=Vector3.up*.13f;
            parts[1].localPosition=new Vector3(0,.37f,-.04f-.13f*kick);
            return;
        }
        float sway=Mathf.Sin(walk)*.13f, rise=Mathf.Abs(sway)*.24f;
        parts[0].localPosition=new Vector3(0,.4f+rise,-.04f);
        parts[1].localPosition=new Vector3(0,.72f+rise,.095f);
        for(int j=0;j<2;j++)
        {
            int sign=j*2-1;
            parts[2+j].localPosition=new Vector3(sign*.242f,.41f+rise,
                role==Role.Gunner ? .085f-kick*.115f : .02f+sign*sway+kick*.13f);
            parts[4+j].localPosition=new Vector3(sign*.112f,.14f,-.255f-sign*sway);
        }
    }

    public void Fall(Vector2 heading,float force)
    {
        Vector3 launch=new Vector3(heading.x,0,heading.y)*force+Vector3.up*3.6f;
        Rigidbody torso=null;
        for(int i=0;i<parts.Length;i++)
        {
            var part=parts[i];
            var col=part.gameObject.AddComponent<BoxCollider>();
            col.size=Vector3.Min(col.size*.82f,new Vector3(1,.42f,.75f));
            var rb=part.gameObject.AddComponent<Rigidbody>();
            rb.mass=i==0 ? 1.8f : .48f;
            rb.maxAngularVelocity=19;
            rb.linearVelocity=launch+Random.insideUnitSphere*.9f;
            rb.angularVelocity=Random.onUnitSphere*13;
            if(i==0) torso=rb;
            else if(role!=Role.Tank)
            {
                var joint=part.gameObject.AddComponent<CharacterJoint>();
                joint.connectedBody=torso;
                joint.anchor=part.InverseTransformPoint(Vector3.Lerp(part.position,torso.position,.47f));
                joint.enableProjection=true;
                joint.lowTwistLimit=new SoftJointLimit{limit=-50};
                joint.highTwistLimit=new SoftJointLimit{limit=50};
                joint.swing1Limit=new SoftJointLimit{limit=72};
                joint.swing2Limit=new SoftJointLimit{limit=55};
            }
        }
        Object.Destroy(root.gameObject,1);
    }

    public void Remove() => Object.Destroy(root.gameObject);

    // Short bevels catch the forest light even through a vertical camera.
    static Mesh[] Build(Role role,bool ally)
    {
        var v=new List<Vector3>();var c=new List<Color32>();var index=new List<int>();
        Color Paint(int hex)=>new Color32((byte)(hex>>16),(byte)(hex>>8),(byte)hex,255);
        Color dark=Paint(0x192328), grey=Paint(0x4d5755), tan=Paint(0xe4ae79), white=Paint(0xfff0c9);
        Color team=Paint(ally?0x13f2de:role==Role.Infantry?0xff412c:role==Role.Gunner?0xff9724:0xe7412b);
        Color coat=Paint(ally?0x126571:role==Role.Gunner?0x53366b:0x893127);
        void Tri(int a,int b,int d){index.Add(a);index.Add(b);index.Add(d);}
        void Plate(float x,float y,float z,float width,float height,float length,Color color,int sides=4)
        {
            int start=v.Count;
            for(int ring=0;ring<3;ring++)
            for(int i=0;i<sides;i++)
            {
                float a=(i+.5f)*Mathf.PI*2/sides;
                float k=(ring==2?.81f:1f)*.5f/Mathf.Cos(Mathf.PI/sides);
                v.Add(new Vector3(x+Mathf.Sin(a)*k*width,y+height*(ring==0?-.5f:ring==1?.23f:.5f),z+Mathf.Cos(a)*k*length));
                c.Add(color*(ring==0?.52f:ring==1?.81f:1));
            }
            for(int i=0;i<sides;i++)
            {
                int a=start+i,b=start+(i+1)%sides;
                for(int ring=0;ring<2;ring++,a+=sides,b+=sides)
                {
                    Tri(a,b,a+sides);Tri(b,b+sides,a+sides);
                }
                if(i>0 && i<sides-1){Tri(start+2*sides,a,b);Tri(start,start+i+1,start+i);}
            }
        }
        Mesh Bake()
        {
            var m=new Mesh{name=role.ToString()};
            m.SetVertices(v);m.SetColors(c);m.SetTriangles(index,0);m.RecalculateNormals();
            v.Clear();c.Clear();index.Clear();return m;
        }
        if(role==Role.Tank)
        {
            Plate(0,0,0,.83f,.23f,.99f,dark);
            for(int s=-1;s<=1;s+=2)
            {
                Plate(s*.405f,0,0,.235f,.25f,1.06f,dark);
                for(int i=-3;i<=3;i++)Plate(s*.405f,.135f,i*.143f,.205f,.052f,.088f,grey);
            }
            Plate(0,.12f,0,.68f,.19f,.94f,coat);
            Plate(0,.215f,.37f,.65f,.05f,.12f,team);
            var chassis=Bake();
            Plate(0,.045f,.495f,.148f,.15f,.78f,dark);
            Plate(0,.045f,.845f,.214f,.17f,.175f,grey);
            Plate(0,.137f,.83f,.19f,.035f,.055f,team);
            Plate(0,.04f,0,.63f,.24f,.68f,dark,8);
            Plate(0,.14f,0,.565f,.16f,.61f,team,8);
            Plate(0,.237f,0,.33f,.07f,.33f,grey,8);
            for(int i=-1;i<=1;i++)Plate(i*.089f,.28f,0,.05f,.042f,.18f,white);
            return new[]{chassis,Bake()};
        }
        var set=new Mesh[6];
        Plate(0,0,0,.435f,.38f,.46f,coat);
        Plate(0,.055f,-.23f,.37f,.31f,.17f,dark);
        Plate(0,.19f,-.215f,.29f,.076f,.12f,team);
        set[0]=Bake();
        Plate(0,-.04f,.07f,.34f,.31f,.36f,tan,8);
        Plate(0,.025f,.205f,.375f,.155f,.127f,dark);
        Plate(0,.09f,.23f,.245f,.054f,.055f,white);
        Plate(0,.09f,0,.485f,.21f,.48f,dark,10);
        Plate(0,.17f,-.012f,.46f,.17f,.455f,team,10);
        Plate(0,.259f,-.04f,.075f,.023f,.26f,white);
        set[1]=Bake();
        for(int i=0;i<2;i++)
        {
            Plate(0,0,.025f,.176f,.21f,.36f,coat);
            Plate(0,.09f,0,.185f,.14f,.21f,team);
            Plate(0,.005f,.245f,.15f,.16f,.17f,tan);
            if(i==1 && role==Role.Gunner)
            {
                Plate(0,.092f,.395f,.142f,.15f,.76f,dark);
                Plate(0,.095f,.705f,.185f,.16f,.119f,grey);
                Plate(0,.17f,.31f,.105f,.06f,.21f,team);
            }
            if(i==1 && role==Role.Infantry)
            {
                Plate(0,.063f,.355f,.155f,.11f,.09f,dark);
                Plate(0,.065f,.51f,.08f,.071f,.27f,white);
            }
            set[2+i]=Bake();
            Plate(0,0,0,.184f,.24f,.31f,dark);
            Plate(0,.09f,.029f,.18f,.09f,.16f,grey);
            set[4+i]=Bake();
        }
        return set;
    }
}
