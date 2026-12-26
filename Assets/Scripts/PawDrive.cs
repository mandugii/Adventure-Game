using UnityEngine;
using UnityEngine.InputSystem;

// Shared step timing and physics for procedural and imported cats.
public sealed class PawDrive : MonoBehaviour
{
    public Mesh[] halves;
    readonly Leg[] legs = new Leg[4];
    readonly SphereCollider[] toes = new SphereCollider[4];
    readonly bool[] held = new bool[4];
    readonly bool[] press = new bool[4];
    readonly int[] order = {2,0,3,1};
    const string Keys = "EOWP";
    int beat;
    float advance;
    bool cameraSteered;
    public float Heading { get; set; }
    // Demo: the camera only supplies an intention. A completed placement moves the stance.
    Vector3 stance;
    float stanceYaw;
    int lastFoot;
    bool pinned;
    readonly RaycastHit[] hits = new RaycastHit[16];
    static Quaternion Facing(float degrees) => Quaternion.AngleAxis(degrees,Vector3.up);
    static Vector3 Flat(Vector3 v) => new Vector3(v.x,0,v.z);
    PhysicsMaterial sole;
    public char NextKey => Keys[order[beat]];
    public bool Raised(char key)=>legs[Keys.IndexOf(key)].phase!=0;

    sealed class Leg
    {
        public Transform upper, lower, ankle;
        public Mesh skin;
        public Vector3 hip, rest, anchor, from, toe, landing;
        public float bend, length, time;
        public float yaw, liftYaw, landYaw, turnStep, releaseYaw;
        public Vector3 worldToe, stride;
        public bool repeat, released;
        public int phase; // planted, reaching, held, lowering
        public bool planted;
        public void Solve(Vector3 goal)
        {
            if (!upper) { toe=goal; return; } // Imported skeleton solves in LateUpdate.
            Vector3 axis=goal-hip;
            Vector3 normal=Vector3.ProjectOnPlane(Vector3.forward,axis).normalized;
            Vector3 knee=(hip+goal)*.5f + normal*(bend*Mathf.Sqrt(Mathf.Max(.0001f,length*length-axis.sqrMagnitude*.25f)));
            upper.localRotation=Quaternion.FromToRotation(Vector3.down,knee-hip);
            lower.localPosition=Vector3.down*(knee-hip).magnitude;
            lower.localRotation=Quaternion.Inverse(upper.localRotation)*Quaternion.FromToRotation(Vector3.down,goal-knee);
            ankle.localPosition=Vector3.down*(goal-knee).magnitude;
            ankle.localRotation=Quaternion.Inverse(upper.localRotation*lower.localRotation);
            toe=goal;
        }
    }

    void MakeLeg(int i,Transform root,MeshRenderer pair)
    {
        bool front=i<2;
        var l=legs[i]=new Leg();
        l.rest=new Vector3(i%2==0?-.128f:.128f,.074f,front?.26f:-.26f);
        l.hip=l.rest+Vector3.up*(front?.264f:.231f);
        l.length=front?.16f:.148f;
        l.bend=front?-1:1;
        Transform Bone(string name,Transform parent)
        {
            var t=new GameObject(Keys[i]+" "+name).transform;
            t.SetParent(parent,false);
            return t;
        }
        l.upper=Bone(front?"Shoulder":"Hip",pair.transform.parent);
        l.upper.position=root.TransformPoint(l.hip);
        l.lower=Bone(front?"Elbow":"Knee",l.upper);
        l.ankle=Bone("Paw",l.lower);
        l.Solve(l.rest);
        var renderer=Bone("Skin",pair.transform).gameObject.AddComponent<SkinnedMeshRenderer>();
        renderer.bones=new[]{l.upper,l.lower,l.ankle};
        renderer.rootBone=l.upper;
        l.skin=Instantiate(halves[i]);
        var vertices=l.skin.vertices;
        var weights=new BoneWeight[vertices.Length];
        for(int j=0;j<vertices.Length;j++)
        {
            float y=root.InverseTransformPoint(pair.transform.TransformPoint(vertices[j])).y;
            float mid=(l.hip.y+l.rest.y)*.5f;
            float top=Mathf.SmoothStep(0,1,Mathf.InverseLerp(mid-.04f,mid+.055f,y));
            float foot=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.068f,.14f,y));
            weights[j]=new BoneWeight{boneIndex0=0,boneIndex1=1,boneIndex2=2,
                weight0=top,weight1=1-top-foot,weight2=foot};
        }
        l.skin.boneWeights=weights;
        l.skin.bindposes=System.Array.ConvertAll(renderer.bones,b=>b.worldToLocalMatrix*renderer.transform.localToWorldMatrix);
        renderer.sharedMesh=l.skin;
        renderer.sharedMaterials=pair.sharedMaterials;
        renderer.updateWhenOffscreen=true;
    }

    void OnDestroy()
    {
        foreach(var l in legs)if(l?.skin)Destroy(l.skin);
        Destroy(sole);
    }
    Rigidbody body;
    PierFeedback sound;
    bool active, charging, release;
    float lockout, grace;
    public float Charge { get; private set; }
    public bool Grounded { get; private set; }

    public void Bind(Transform root, Transform cat, PierFeedback fx)
    {
        Bind(root, cat, fx, null);
    }

    // Resolve against the interpolated pose, not last tick's rigidbody pose.
    public Vector3 Offset(int i)
    {
        var l=legs[i];
        if(!pinned)return l.toe-l.rest;
        return transform.InverseTransformPoint(l.worldToe)-l.rest;
    }

    public Quaternion FootRotation(int i) => pinned ? Facing(legs[i].yaw) : transform.rotation;
    public bool Highlight(int i) => held[i] || legs[i].phase!=0;

    public void Bind(Transform root, Transform cat, PierFeedback fx, Vector3[] pads)
    {
        cameraSteered=pads!=null;
        sound = fx;
        sole=new PhysicsMaterial("Planted paws"){dynamicFriction=0,staticFriction=0,frictionCombine=PhysicsMaterialCombine.Minimum};
        var meshes = cat.GetComponentsInChildren<MeshRenderer>();
        for (int i=0;i<4;i++)
        {
            if (pads != null)
                legs[i]=new Leg { rest=pads[i] };
            else
            {
                bool front = i<2;
                var pair = System.Array.Find(meshes, r=>r.name==(front?"Cube.003":"Sphere.002"));
                pair.enabled=false;
                MakeLeg(i,root,pair);
            }
            toes[i]=root.gameObject.AddComponent<SphereCollider>();
            toes[i].sharedMaterial=sole;
            toes[i].radius=.074f;
        }
        for(int i=-1;i<=1;i++)
        {
            var shape=root.gameObject.AddComponent<SphereCollider>();
            shape.center=new Vector3(0,.39f,i*.266f);
            shape.radius=i==0?.255f:.205f;
        }
        body=root.gameObject.AddComponent<Rigidbody>();
        body.interpolation=RigidbodyInterpolation.Interpolate;
        body.collisionDetectionMode=CollisionDetectionMode.ContinuousDynamic;
        body.solverIterations=12;
        body.centerOfMass=new Vector3(0,.34f,0);
        body.inertiaTensorRotation=Quaternion.identity;
        body.inertiaTensor=new Vector3(.105f,.11f,.062f);
    }

    public void StopMotion()
    {
        active=charging=release=Grounded=false;
        Charge=grace=lockout=0;
        body.isKinematic=true;
        body.detectCollisions=false;
    }

    public void Begin(Vector3 spawn)
    {
        body.position=spawn;
        body.rotation=Quaternion.Euler(0,cameraSteered ? Heading : 0,0);
        beat=0;advance=0;
        pinned=false;
        lastFoot=-1;
        stance=Flat(spawn);
        stanceYaw=cameraSteered ? Heading : 0;
        for(int i=0;i<4;i++)
        {
            held[i]=press[i]=false;
            var l=legs[i];l.phase=0;l.planted=false;
            l.Solve(l.rest);toes[i].center=l.rest;
        }
        body.detectCollisions=true;
        body.isKinematic=false;
        body.linearVelocity=body.angularVelocity=Vector3.zero;
        active=true;
    }

    public void Read(Keyboard k)
    {
        if(k==null)return;
        held[0]=k.eKey.isPressed;held[1]=k.oKey.isPressed;
        held[2]=k.wKey.isPressed;held[3]=k.pKey.isPressed;
        press[0]|=k.eKey.wasPressedThisFrame;press[1]|=k.oKey.wasPressedThisFrame;
        press[2]|=k.wKey.wasPressedThisFrame;press[3]|=k.pKey.wasPressedThisFrame;
        if(k.spaceKey.wasPressedThisFrame && grace>0)charging=true;
        if(!charging)return;
        Charge=Mathf.Min(1,Charge+Time.deltaTime/.95f);
        if(!k.spaceKey.isPressed){release=true;charging=false;}
    }

    void Step(int i,float dt)
    {
        var l=legs[i];
        if(press[i] || (held[i] && l.phase==0))
        {
            l.phase=1;l.time=0;l.from=l.toe;l.planted=false;
        }
        press[i]=false;
        l.time+=dt;
        Vector3 reach=l.rest+new Vector3(0,.132f,.157f);
        Vector3 target=l.rest;
        if(l.phase==1)
        {
            float t=Mathf.Clamp01(l.time/.14f);
            target=Vector3.Lerp(l.from,reach,Mathf.SmoothStep(0,1,t))+Vector3.up*(.052f*Mathf.Sin(t*Mathf.PI));
            if(t>=1)l.phase=2;
        }
        if(l.phase==2)
        {
            target=reach;
            if(!held[i])
            {
                l.phase=3;l.time=0;
            }
        }
        if(l.phase==3)
        {
            target=Vector3.Lerp(reach,l.rest+Vector3.forward*.15f,Mathf.SmoothStep(0,1,l.time/.09f));
            if(l.time>=.09f)l.phase=0;
        }
        if(l.phase==0)
        {
            if(!Grounded)l.planted=false;
            if(!l.planted && Grounded)
            {
                Vector3 world=body.position+body.rotation*target;
                if(Physics.Raycast(world+Vector3.up*.12f,Vector3.down,out var hit,.26f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                {
                    l.anchor=hit.point+Vector3.up*.074f;l.planted=true;
                    if(target.z>l.rest.z+.1f)
                    {
                        bool rhythm=order[beat]==i;
                        beat=rhythm?(beat+1)%4:i==2?1:0;
                        advance=Mathf.Min(.19f,advance+(rhythm?.075f:.035f));
                    }
                }
            }
            if(l.planted)
            {
                Vector3 planted=Quaternion.Inverse(body.rotation)*(l.anchor-body.position);
                target.z=l.rest.z+Mathf.Clamp(planted.z-l.rest.z,-.16f,.16f);
                target.x=l.rest.x+Mathf.Clamp(planted.x-l.rest.x,-.035f,.035f);
            }
        }
        l.Solve(target);
        toes[i].center=target;
    }

    // Ignore the cat's own moving colliders when looking for the floor.
    bool Floor(Vector3 point,out Vector3 pad)
    {
        pad=point;
        float best=float.PositiveInfinity;
        int count=Physics.RaycastNonAlloc(point+Vector3.up*.24f,Vector3.down,hits,.53f,
            Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
        for(int j=0;j<count;j++)
        {
            var h=hits[j];
            if(h.rigidbody==body || h.normal.y<.48f || h.distance>=best)continue;
            best=h.distance;
            pad=h.point+Vector3.up*.074f;
        }
        return best<float.PositiveInfinity;
    }

    void UpdateStance(float dt)
    {
        if(!Grounded)
        {
            pinned=false;
            for(int i=0;i<4;i++)
            {
                var l=legs[i];
                l.phase=0;
                l.toe=l.rest+(held[i]?Vector3.up*.12f:Vector3.zero);
                toes[i].center=l.toe;
            }
            return;
        }
        if(!pinned)
        {
            stance=Flat(body.position);
            stanceYaw=body.rotation.eulerAngles.y;
            lastFoot=-1;
            foreach(var l in legs)
            {
                Floor(body.position+Facing(stanceYaw)*l.rest,out l.anchor);
                l.worldToe=l.anchor;
                l.yaw=stanceYaw;
            }
            pinned=true;
        }
        for(int i=0;i<4;i++)PlaceFoot(i,dt);
        var angular=body.angularVelocity;
        angular.y=Mathf.Clamp(Mathf.DeltaAngle(body.rotation.eulerAngles.y,stanceYaw)*12,-150,150)*Mathf.Deg2Rad;
        body.angularVelocity=angular;
    }

    void PlanLanding(int i,Leg l)
    {
        l.landing=l.anchor;
        l.landYaw=l.liftYaw;
        if(l.repeat)return;

        // Predict the middle of this foot's next support interval. Limit yaw per
        // placement so turning around requires successive steps, never a pivot in place.
        float turn=Mathf.DeltaAngle(stanceYaw,l.releaseYaw);
        var aim=Facing(l.releaseYaw)*Vector3.forward;
        l.turnStep=Mathf.Clamp(turn,-6,6);
        float speed=order[beat]==i?.060f:.034f;
        l.stride=aim*speed*Mathf.Lerp(1,.73f,Mathf.Clamp01(Mathf.Abs(turn)/65));
        // A forgotten supporting foot limits travel instead of being dragged along.
        float fraction=1;
        while(fraction>.01f)
        {
            bool valid=true;
            var next=stance+l.stride*fraction;
            var rot=Facing(stanceYaw+l.turnStep*fraction);
            foreach(var other in legs)
            {
                if(other==l || other.phase!=0)continue;
                if((Flat(other.anchor-rot*other.rest)-next).sqrMagnitude>.151f*.151f)
                    valid=false;
            }
            if(valid)break;
            fraction*=.5f;
        }
        if(fraction<.01f)fraction=0;
        l.stride*=fraction;
        l.turnStep*=fraction;
        float lead=Mathf.Clamp(turn,-12,12);
        l.landYaw=stanceYaw+lead;
        Vector3 proposed=stance+2.35f*l.stride+Facing(l.landYaw)*l.rest;
        // The rear feet sweep opposite the turn. Still put the moving paw
        // ahead of its own footprint when beginning a turn.
        proposed+=aim*Mathf.Max(0,.04f*fraction-Vector3.Dot(proposed-l.anchor,aim));
        proposed.y=l.anchor.y;
        if(!Floor(proposed,out var target))
        {
            l.repeat=true;
            l.landYaw=l.liftYaw;
            return;
        }
        l.landing=target;
    }

    void PlaceFoot(int i,float dt)
    {
        var l=legs[i];
        // A rapid second press must not cancel the first landing.
        if(l.phase==0 && (press[i] || held[i]))
        {
            press[i]=false;
            l.repeat=lastFoot==i;
            l.released=false;
            l.phase=1;
            l.time=0;
            l.from=l.worldToe;
            l.liftYaw=l.yaw;
        }
        if((l.phase==1 || l.phase==2) && !held[i] && !l.released)
        {
            l.released=true;
            l.releaseYaw=Heading;
        }
        l.time+=dt;
        if(l.phase==1)
        {
            float t=Mathf.SmoothStep(0,1,l.time/.13f);
            l.worldToe=Vector3.Lerp(l.from,l.anchor+Vector3.up*.12f,t);
            if(t>=1)l.phase=2;
        }
        if(l.phase==2 && l.released)
        {
            PlanLanding(i,l);
            l.from=l.worldToe;
            l.phase=3;
            l.time=0;
        }
        if(l.phase==3)
        {
            float t=Mathf.SmoothStep(0,1,l.time/.16f);
            l.worldToe=Vector3.Lerp(l.from,l.landing,t);
            l.yaw=Mathf.LerpAngle(l.liftYaw,l.landYaw,t);
            if(t>=1)
            {
                l.phase=0;
                l.anchor=l.landing;
                if(!l.repeat)
                {
                    lastFoot=i;
                    stance+=l.stride;
                    stanceYaw+=l.turnStep;
                    beat=order[beat]==i?(beat+1)%4:i==2?1:0;
                }
            }
        }
        l.toe=Quaternion.Inverse(body.rotation)*(l.worldToe-body.position);
        // Horizontal contact coordinates are fixed. Keep vertical compression
        // relative to the body so the physics rig can still support its weight.
        toes[i].center=new Vector3(l.toe.x,l.rest.y+l.worldToe.y-l.anchor.y,l.toe.z);
    }

    void FixedUpdate()
    {
        if(!active)return;
        float dt=Time.fixedDeltaTime;
        lockout-=dt;
        Grounded=lockout<=0 && body.linearVelocity.y<1.6f &&
            (cameraSteered ? Floor(body.position+Vector3.up*.074f,out _) :
             Physics.SphereCast(body.worldCenterOfMass+Vector3.up*.16f,.145f,Vector3.down,
                out var hit,.415f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) && hit.normal.y>.48f);
        grace=Grounded?.085f:grace-dt;
        Vector3 up=body.rotation*Vector3.up;
        Vector3 forward=Vector3.ProjectOnPlane(body.rotation*Vector3.forward,Vector3.up).normalized;
        if(cameraSteered)UpdateStance(dt);
        else for(int i=0;i<4;i++)Step(i,dt);
        body.angularDamping=Grounded?5:3;
        body.AddForce(Vector3.down*12,ForceMode.Acceleration);
        if(Grounded)
        {
            var flat=Vector3.ProjectOnPlane(body.linearVelocity,Vector3.up);
            Vector3 desired;
            if(cameraSteered)
                desired=Vector3.ClampMagnitude((stance-Flat(body.position))*12f,.62f);
            else
            {
                float travel=Mathf.Min(advance,dt*.62f);
                advance-=travel;
                desired=forward*(travel/dt);
            }
            body.AddForce((desired-flat)*Mathf.Min(1,dt*21),ForceMode.VelocityChange);
        }
        else advance=0;
        // Gravity pitches the unsupported end. Straightened legs help right the body.
        float support=(held[0]&&held[1])||(held[2]&&held[3])?0:1;
        Vector3 correction=Vector3.Cross(up,Vector3.up);
        float spring=Grounded?Mathf.Lerp(0,95,support):32;
        if(cameraSteered && Grounded && support>0)
        {
            spring=550;
            body.AddTorque(-Flat(body.angularVelocity)*24,ForceMode.Acceleration);
        }
        body.AddTorque(correction*spring,ForceMode.Acceleration);
        if(!release)return;
        release=false;
        if(grace>0)
        {
            Vector3 lean=Vector3.ClampMagnitude(Vector3.ProjectOnPlane(up,Vector3.up)*2.7f,1);
            body.linearVelocity=Vector3.up*Mathf.Lerp(4,10,Charge)+lean*Mathf.Lerp(2,7.7f,Charge);
            body.angularVelocity*=.15f;
            lockout=.16f;grace=0;Grounded=false;
            if(sound) sound.Play(PierFeedback.Cue.Jump);
        }
        Charge=0;
    }
}
