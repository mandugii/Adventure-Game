using UnityEngine;
using System.Collections.Generic;

// Physics proxies keep the imported skeleton free of non-uniform collider scales.
internal sealed class TrailTumble
{
    sealed class Part
    {
        public Transform bone;
        public Quaternion local;
        public Vector3 position;
        public Rigidbody body;
        public int parent;
        public float radius;
        public Vector3 centre;
    }
    readonly List<Part> parts=new List<Part>();
    GameObject puppet;

    public TrailTumble(Transform root,System.Func<string,Transform> bone)
    {
        void Add(Transform t,int parent,float radius,Vector3 centre)
        {
            parts.Add(new Part{bone=t,local=t.localRotation,position=t.localPosition,parent=parent,
                radius=radius,centre=centre});
        }
        Add(root,-1,.255f,new Vector3(0,.335f,0));
        Add(bone("Head"),0,.154f,new Vector3(0,.04f,.06f));
        foreach(string side in new[]{".L",".R"})
        {
            Add(bone("UpperArm"+side),0,.06f,Vector3.down*.09f);
            Add(bone("Forearm"+side),parts.Count-1,.065f,Vector3.down*.105f);
            Add(bone("Thigh"+side),0,.082f,Vector3.down*.08f);
            Add(bone("Shin"+side),parts.Count-1,.077f,Vector3.down*.115f);
        }
    }

    public void Launch(Vector3 impulse)
    {
        puppet=new GameObject("Tumble");
        for(int i=0;i<parts.Count;i++)
        {
            var p=parts[i];
            var g=new GameObject(p.bone.name);
            g.transform.SetParent(puppet.transform);
            g.transform.SetPositionAndRotation(p.bone.position,p.bone.rotation);
            var sphere=g.AddComponent<SphereCollider>();
            sphere.radius=p.radius;
            sphere.center=g.transform.InverseTransformDirection(p.centre);
            for(int j=0;j<i;j++)Physics.IgnoreCollision(sphere,parts[j].body.GetComponent<Collider>());
            var rb=p.body=g.AddComponent<Rigidbody>();
            rb.mass=i==0?3:.22f;
            rb.collisionDetectionMode=CollisionDetectionMode.ContinuousDynamic;
            rb.interpolation=RigidbodyInterpolation.Interpolate;
            rb.linearVelocity=impulse;
            rb.angularVelocity=Vector3.Cross(Vector3.up,impulse)*3;
            if(p.parent<0)continue;
            var joint=g.AddComponent<CharacterJoint>();
            joint.connectedBody=parts[p.parent].body;
            joint.enableProjection=true;
            joint.swing1Limit=new SoftJointLimit{limit=52};
            joint.swing2Limit=new SoftJointLimit{limit=42};
        }
    }

    public void Pose()
    {
        foreach(var p in parts)
        {
            if(p.parent<0)p.bone.position=p.body.transform.position;
            p.bone.rotation=p.body.transform.rotation;
        }
    }

    public void Restore()
    {
        if(!puppet)return;
        puppet.SetActive(false);
        Object.Destroy(puppet);
        foreach(var p in parts)
        {
            p.bone.localPosition=p.position;
            p.bone.localRotation=p.local;
        }
    }
}
