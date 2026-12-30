using UnityEngine;
using UnityEngine.InputSystem;
using System.Collections.Generic;

// Shared step timing and physics for procedural and imported cats.
public sealed class PawDrive : MonoBehaviour, IPawMarkers
{
    public Mesh[] halves;
    readonly Leg[] legs = new Leg[4];
    readonly SphereCollider[] toes = new SphereCollider[4];
    readonly bool[] held = new bool[4];
    readonly bool[] press = new bool[4];
    readonly int[] order = {2,0,3,1};
    // Indices are front L/R, rear L/R. PawTrial retains its original bindings.
    string Keys => cameraSteered ? "WEAF" : "EOWP";
    int beat;
    float advance;
    bool cameraSteered;
    public float Heading { get; set; }
    public bool Reversing { get; private set; }
    public bool Crouching => tuck>0;
    public float CrouchDepth => BellyDrop*Mathf.SmoothStep(0,1,tuck);
    const float BellyDrop=.095f;
    float tuck;
    Vector3 groundUp=Vector3.up;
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

    public struct Landing
    {
        public Vector3 point, normal;
        public float yaw;
        public bool valid;
        internal Vector3 stride;
        internal float turn;
    }

    sealed class Leg
    {
        public Transform upper, lower, ankle;
        public Mesh skin;
        public Vector3 hip, rest, anchor, from, toe, landing;
        public float bend, length, time;
        public float yaw, liftYaw, startHeading, lowerYaw, flash;
        public Vector3 worldToe, folded;
        public float plantedYaw;
        public Landing plan;
        public InputAction action;
        public readonly Queue<(bool down,float heading)> edges=new Queue<(bool,float)>();
        public bool repeat, released, previewed;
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
        foreach(var l in legs)
        {
            l?.action?.Dispose();
            if(l?.skin)Destroy(l.skin);
        }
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
    public bool Highlight(int i) => !Crouching && (legs[i].phase!=0 || (!pinned && held[i]));

    // Measure camera yaw from the planted stance, independent of pitch/roll.
    // At 180 degrees the camera is looking straight at the cat's face.
    public float ViewAngle => Mathf.DeltaAngle(pinned?stanceYaw:body.rotation.eulerAngles.y,Heading);
    void UpdateDirection()
    {
        float angle=Mathf.Abs(ViewAngle);
        Reversing=Reversing?angle>140f:angle>=150f;
    }

    // Update once after camera input and all physics steps. Release commits
    // this exact preview even if another paw lands on the next tick.
    public void RefreshAim()
    {
        UpdateDirection();
        if(!pinned || Crouching)return;
        for(int i=0;i<legs.Length;i++)
        {
            var l=legs[i];
            if(l.phase==0 || l.phase==3 || l.released)continue;
            l.plan=PlanLanding(i,l,Heading);
            l.previewed=true;
        }
    }

    public bool Marker(int i,out Landing plan,out float flash)
    {
        var l=legs[i];
        plan=l.plan;
        flash=l.flash;
        return pinned && !Crouching && (l.phase!=0 || flash>0);
    }

    void BindKey(int i)
    {
        var l=legs[i];
        // Preserve down/up pairs even when multiple events arrive in one render
        // frame or the previous step is still finishing in FixedUpdate.
        l.action=new InputAction("Paw "+Keys[i],InputActionType.Button,
            "<Keyboard>/"+char.ToLowerInvariant(Keys[i]));
        void Record(bool down)
        {
            if(!active || held[i]==down)return;
            held[i]=down;
            // The release of a key used to crouch is not a request to step.
            if(Crouching && !down && l.edges.Count==0)return;
            l.edges.Enqueue((down,Heading));
        }
        l.action.performed+=_=>Record(true);
        l.action.canceled+=_=>Record(false);
        l.action.Enable();
    }

    public void Bind(Transform root, Transform cat, PierFeedback fx, Vector3[] pads)
    {
        cameraSteered=pads!=null;
        sound = fx;
        sole=new PhysicsMaterial("Planted paws"){dynamicFriction=0,staticFriction=0,frictionCombine=PhysicsMaterialCombine.Minimum};
        var meshes = cat.GetComponentsInChildren<MeshRenderer>();
        for (int i=0;i<4;i++)
        {
            if (pads != null)
            {
                legs[i]=new Leg { rest=pads[i] };
                BindKey(i);
            }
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
            if(cameraSteered && i==0)shape.center=Vector3.up*(shape.radius+BellyDrop);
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
        Reversing=false;
        tuck=0;
        groundUp=Vector3.up;
        lastFoot=-1;
        stance=Flat(spawn);
        stanceYaw=cameraSteered ? Heading : 0;
        for(int i=0;i<4;i++)
        {
            held[i]=press[i]=false;
            var l=legs[i];l.phase=0;l.planted=false;
            l.edges.Clear();
            l.flash=0;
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
        if(!cameraSteered)
        {
            held[0]=k.eKey.isPressed;held[1]=k.oKey.isPressed;
            held[2]=k.wKey.isPressed;held[3]=k.pKey.isPressed;
            press[0]|=k.eKey.wasPressedThisFrame;press[1]|=k.oKey.wasPressedThisFrame;
            press[2]|=k.wKey.wasPressedThisFrame;press[3]|=k.pKey.wasPressedThisFrame;
        }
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
    bool Floor(Vector3 point,out Vector3 pad) => Floor(point,out pad,out _);

    bool Floor(Vector3 point,out Vector3 pad,out Vector3 normal)
    {
        pad=point;
        normal=Vector3.up;
        float best=float.PositiveInfinity;
        int count=Physics.RaycastNonAlloc(point+Vector3.up*.24f,Vector3.down,hits,.53f,
            Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
        for(int j=0;j<count;j++)
        {
            var h=hits[j];
            if(h.rigidbody==body || h.normal.y<.48f || h.distance>=best)continue;
            best=h.distance;
            normal=h.normal;
            pad=h.point+Vector3.up*.074f;
        }
        return best<float.PositiveInfinity;
    }

    void UpdateStance(float dt)
    {
        if(!Grounded)
        {
            pinned=false;
            tuck=0;
            for(int i=0;i<4;i++)
            {
                var l=legs[i];
                l.phase=0;
                l.flash=0;
                l.edges.Clear();
                if(held[i])l.edges.Enqueue((true,Heading));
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
                l.plantedYaw=l.yaw=stanceYaw;
            }
            pinned=true;
        }
        UpdateDirection();
        if(!UpdateCrouch(dt))
            for(int i=0;i<4;i++)PlaceFoot(i,dt);
        var angular=body.angularVelocity;
        angular.y=Mathf.Clamp(Mathf.DeltaAngle(body.rotation.eulerAngles.y,stanceYaw)*12,-150,150)*Mathf.Deg2Rad;
        body.angularVelocity=angular;
    }

    bool UpdateCrouch(float dt)
    {
        bool down=held[0] && held[1] && held[2] && held[3];
        if(!down && tuck<=0)return false;
        if(down && tuck==0)
        {
            // Capture a tidy, symmetric rest pose without overwriting the
            // footprint anchors needed to stand up again.
            for(int i=0;i<4;i++)
            {
                var l=legs[i];
                var tucked=l.rest;
                tucked.x*=1.12f;
                tucked.z+=i<2?.075f:.025f;
                var point=stance+Facing(stanceYaw)*tucked;
                point.y=l.anchor.y;
                if(!Floor(point,out l.folded))l.folded=l.anchor;
            }
        }
        tuck=Mathf.MoveTowards(tuck,down?1:0,dt/.24f);
        float drop=CrouchDepth;
        var inv=Quaternion.Inverse(body.rotation);
        for(int i=0;i<4;i++)
        {
            var l=legs[i];
            if(down)
            {
                l.edges.Clear();
                l.phase=0;
                l.flash=0;
            }
            var goal=down?l.folded:l.anchor;
            float yaw=down?stanceYaw:l.plantedYaw;
            l.worldToe=Vector3.MoveTowards(l.worldToe,goal,dt*1.65f);
            l.yaw=Mathf.MoveTowardsAngle(l.yaw,yaw,dt*360);
            if(tuck==0)
            {
                l.worldToe=l.anchor;
                l.yaw=l.plantedYaw;
                if(held[i] && l.edges.Count==0)l.edges.Enqueue((true,Heading));
            }
            l.toe=inv*(l.worldToe-body.position);
            // Retract the supports together. The belly collider takes the load.
            toes[i].center=new Vector3(l.toe.x,l.rest.y+drop,l.toe.z);
        }
        return true;
    }

    Landing PlanLanding(int i,Leg l,float heading)
    {
        const float reach=.151f;
        var plan=new Landing();
        var home=stance+Facing(stanceYaw)*Flat(l.rest);
        Vector3 proposed;
        if(l.repeat)
        {
            // Re-aim relative to the planted position. No mouse motion = no change.
            float delta=Mathf.Clamp(Mathf.DeltaAngle(l.startHeading,heading),-30,30);
            plan.yaw=stanceYaw+Mathf.Clamp(Mathf.DeltaAngle(stanceYaw,l.liftYaw)+delta,-30,30);
            proposed=Flat(l.anchor)+Facing(l.liftYaw)*(Facing(delta)*Vector3.forward-Vector3.forward)*
                (Reversing?-reach:reach);
        }
        else
        {
            // Back up along the view direction without turning the paws or torso
            // through 180 degrees. Left/right steering is relative to the tail.
            float turn=Mathf.DeltaAngle(stanceYaw+(Reversing?180:0),heading);
            float aimAngle=Mathf.Clamp(turn,-30,30);
            var aim=Facing(stanceYaw+aimAngle)*(Reversing?Vector3.back:Vector3.forward);
            plan.turn=Reversing?0:Mathf.Clamp(turn,-6,6);
            float speed=order[beat]==i?.060f:.034f;
            if(Reversing)speed*=.70f;
            plan.stride=aim*speed*Mathf.Lerp(1,.73f,Mathf.Clamp01(Mathf.Abs(turn)/65));

            // Limit body travel independently from the swing. A stretched support
            // must not make the moving hind paw lose its entire step.
            float fraction=1;
            foreach(var other in legs)
            {
                if(other==l || other.phase!=0)continue;
                var start=stance+Facing(stanceYaw)*Flat(other.rest);
                var motion=stance+plan.stride+Facing(stanceYaw+plan.turn)*Flat(other.rest)-start;
                var offset=start-Flat(other.anchor);
                float radius2=Mathf.Max(reach*reach,offset.sqrMagnitude);
                if((offset+motion*fraction).sqrMagnitude<=radius2 || motion.sqrMagnitude<1e-9f)continue;
                float dot=Vector3.Dot(offset,motion);
                float limit=(Mathf.Sqrt(dot*dot+motion.sqrMagnitude*(radius2-offset.sqrMagnitude))-dot)/motion.sqrMagnitude;
                fraction=Mathf.Clamp(limit,0,fraction);
            }
            plan.stride*=fraction;
            plan.turn*=fraction;
            plan.yaw=stanceYaw+aimAngle;
            proposed=home+aim*(2.35f*speed);
            proposed+=aim*Mathf.Max(0,.04f-Vector3.Dot(proposed-Flat(l.anchor),aim));
        }
        proposed=home+Vector3.ClampMagnitude(proposed-home,reach);
        proposed.y=l.anchor.y;
        plan.valid=Floor(proposed,out plan.point,out plan.normal);
        return plan;
    }

    void PlaceFoot(int i,float dt)
    {
        var l=legs[i];
        l.flash=Mathf.Max(0,l.flash-dt/.15f);
        if(l.phase==0 && l.edges.Count>0 && l.edges.Peek().down)
        {
            l.startHeading=l.edges.Dequeue().heading;
            l.repeat=lastFoot==i;
            l.released=l.previewed=false;
            l.phase=1;
            l.time=l.flash=0;
            l.from=l.worldToe;
            l.liftYaw=l.yaw;
        }
        if((l.phase==1 || l.phase==2) && !l.released && l.edges.Count>0 && !l.edges.Peek().down)
        {
            // Freeze the target on release, even for a tap shorter than the lift.
            l.released=true;
            float heading=l.edges.Dequeue().heading;
            if(!l.previewed)l.plan=PlanLanding(i,l,heading);
        }
        l.time+=dt;
        if(l.phase==1)
        {
            float t=Mathf.SmoothStep(0,1,l.time/.13f);
            l.worldToe=Vector3.Lerp(l.from,l.anchor+Vector3.up*.12f,t);
            if(t>=1)l.phase=2;
        }
        if(l.phase==2 && !l.released && l.previewed)
        {
            // Hover above the aim point, separating the lifted pads from the
            // ground print in the rear camera. Keep clear of unsupported ledges.
            var target=l.plan.valid?l.plan.point:l.anchor;
            // When the chest or hips sink, leave room for the folded joints.
            float restHeight=(body.position+body.rotation*l.rest).y;
            float lift=Mathf.Clamp(.12f+restHeight-target.y,.052f,.12f);
            l.worldToe=Vector3.MoveTowards(l.worldToe,target+Vector3.up*lift,dt*1.35f);
            l.yaw=Mathf.MoveTowardsAngle(l.yaw,l.plan.valid?l.plan.yaw:l.liftYaw,300*dt);
        }
        if(l.phase==2 && l.released)
        {
            l.landing=l.plan.valid?l.plan.point:l.anchor;
            l.from=l.worldToe;
            l.lowerYaw=l.yaw;
            l.phase=3;
            l.time=0;
        }
        if(l.phase==3)
        {
            float t=Mathf.SmoothStep(0,1,l.time/.16f);
            l.worldToe=Vector3.Lerp(l.from,l.landing,t);
            l.yaw=Mathf.LerpAngle(l.lowerYaw,l.plan.valid?l.plan.yaw:l.liftYaw,t);
            if(t>=1)
            {
                l.phase=0;
                l.anchor=l.landing;
                l.plantedYaw=l.yaw;
                if(l.plan.valid)l.flash=1;
                if(l.plan.valid && !l.repeat)
                {
                    lastFoot=i;
                    stance+=l.plan.stride;
                    if(!Reversing)stanceYaw+=l.plan.turn;
                    beat=order[beat]==i?(beat+1)%4:i==2?1:0;
                }
            }
        }
        l.toe=Quaternion.Inverse(body.rotation)*(l.worldToe-body.position);
        // Horizontal contact coordinates are fixed. Keep vertical compression
        // relative to the body so the physics rig can still support its weight.
        toes[i].center=new Vector3(l.toe.x,l.rest.y+l.worldToe.y-l.anchor.y,l.toe.z);
    }

    Vector3 Balance(float dt,Vector3 up)
    {
        // Weight each contact by how far the pad has lifted. A single raised
        // paw shifts weight onto the other three. With an unsupported side or
        // end the body pitches into the gap, then rights itself on touchdown.
        Vector3 support=Vector3.zero;
        float count=0;
        foreach(var l in legs)
        {
            float weight=l.phase switch
            {
                0=>1f,
                1=>1-Mathf.SmoothStep(0,1,l.time/.13f),
                2=>0f,
                _=>Mathf.SmoothStep(0,1,l.time/.16f)
            };
            count+=weight;
            support+=Flat(l.worldToe)*weight;
        }
        var bias=Vector3.zero;
        var shift=Vector3.zero;
        if(!Crouching && count>.05f)
        {
            var center=support/count-stance;
            float unstable=1-Mathf.InverseLerp(2,3,count);
            float lean=Mathf.Lerp(.32f,-.60f,unstable);
            bias=Vector3.ClampMagnitude(center*lean,.18f)*Mathf.Clamp01(4-count);
            // Transfer body mass onto the support triangle without moving its feet.
            shift=Vector3.ClampMagnitude(center*.26f,.028f)*Mathf.Clamp01(1-Mathf.Abs(3-count));
        }
        var target=(groundUp+bias).normalized;
        var correction=Vector3.Cross(up,target);
        float strength=Crouching?620:Mathf.Lerp(430,570,Mathf.Clamp01(count/4));
        var rates=Flat(body.angularVelocity);
        var torque=correction*strength-rates*27;
        // Cap rotational speed during abrupt changes of support.
        var limited=Vector3.ClampMagnitude(rates+torque*dt,2.4f);
        body.AddTorque((limited-rates)/dt,ForceMode.Acceleration);
        return shift;
    }

    void FixedUpdate()
    {
        if(!active)return;
        float dt=Time.fixedDeltaTime;
        lockout-=dt;
        Grounded=lockout<=0 && body.linearVelocity.y<1.6f &&
            (cameraSteered ? Floor(body.position+Vector3.up*.074f,out _,out groundUp) :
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
            {
                var shift=Balance(dt,up);
                desired=Vector3.ClampMagnitude((stance+shift-Flat(body.position))*12f,.62f);
            }
            else
            {
                float travel=Mathf.Min(advance,dt*.62f);
                advance-=travel;
                desired=forward*(travel/dt);
            }
            body.AddForce((desired-flat)*Mathf.Min(1,dt*21),ForceMode.VelocityChange);
        }
        else advance=0;
        if(!cameraSteered || !Grounded)
        {
            float support=(held[0]&&held[1])||(held[2]&&held[3])?0:1;
            float spring=Grounded?95*support:32;
            body.AddTorque(Vector3.Cross(up,Vector3.up)*spring,ForceMode.Acceleration);
        }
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
