using System;
using UnityEngine;
using UnityEngine.InputSystem;

// A straight, fixed-camera course. Distances are measured at the paw pads
// rather than the pelvis, which is often over the void between two rails.
[RequireComponent(typeof(Camera))]
public sealed class PawTrail : MonoBehaviour, IPawMarkers
{
    public Transform cat, sweeper, fish;
    public Renderer warning;
    public Transform[] checkpoints;
    public BoxCollider[] footholds;
    [Tooltip("Use the number row to test a section directly.")]
    public bool sectionShortcuts=true;
    [Header("Foot placement (metres)")]
    [Range(.12f,.28f)] public float step=.24f;
    [Range(.0004f,.004f)] public float sensitivity=.0015f;
    [Range(0,.05f)] public float edgeMargin=.026f;
    [Header("Balance")]
    [Range(5,26)] public float missedLean=16;
    [Range(.2f,2)] public float rescueTime=.85f;
    [Range(3,10)] public float sweepSeconds=5.8f;
    [Header("Paw visibility")]
    [Range(.05f,.8f)] public float bodyOpacity=.28f;
    [Range(.5f,5f)] public float outlinePixels=2f;

    const float Sole=.074f;
    const string Keys="WEAF";
    static readonly Key[] Controls={Key.W,Key.E,Key.A,Key.F};
    static readonly string[] Names={"High steps","Split log","Paw stones","Timber swing","Uphill","Catch the fish"};
    static readonly float[] Angles={-67,-51,-60,-62,-78,-125};
    static readonly float[] Pitch={39,54,68,32,40,30};
    sealed class Foot
    {
        public DemoPaws.Limb limb;
        public Vector3 rest, anchor, toe, aim, from;
        public PawDrive.Landing target;
        public bool held, missed;
        public float flight, flash;
        public bool Planted=>!held && flight<=0 && !missed;
    }
    readonly Foot[] feet=new Foot[4];
    Transform frame;
    Camera view;
    PawTrace trace;
    SkinnedMeshRenderer torso;
    Material opaque, silhouette;
    float reveal;
    TrailTumble tumble;
    Vector3 fishHome,velocity;
    int zone, checkpoint, fails;
    bool won, tucked, captured;
    float drop, unstable, clock, fallTime, zoom=1;
    string reason;
    public int Checkpoint=>checkpoint;
    public bool Won=>won;
    public bool Falling=>fallTime>0;
    public bool Highlight(int i)=>!Falling && !won && !tucked && !feet[i].Planted;
    public bool Marker(int i,out PawDrive.Landing plan,out float flash)
    {
        var p=feet[i];
        plan=p.target;
        flash=p.flash;
        return Highlight(i) || (!Falling && !tucked && !won && flash>0);
    }

    void Awake()
    {
        view=GetComponent<Camera>();
        transform.SetParent(null,true);
        view.orthographic=true;
        view.nearClipPlane=.02f;
        frame=new GameObject("Trail balance").transform;
        frame.position=cat.position;
        cat.SetParent(frame,true);
        if(cat.TryGetComponent<Animator>(out var animator))animator.enabled=false;
        var bones=cat.GetComponentsInChildren<Transform>(true);
        Transform Bone(string name)=>Array.Find(bones,t=>t.name==name);
        var forward=Bone("Head").position-Bone("Thigh.R").parent.position;
        cat.rotation=Quaternion.FromToRotation(Vector3.ProjectOnPlane(forward,Vector3.up),Vector3.forward)*cat.rotation;
        var pads=new Vector3[4];
        for(int i=0;i<4;i++)
        {
            var limb=new DemoPaws.Limb(frame,Bone((i<2?"FrontPaw":"HindPaw")+(i%2==0?".L":".R")),i<2);
            feet[i]=new Foot{limb=limb,rest=limb.Pad};
            pads[i]=limb.Pad;
        }
        trace=new PawTrace(view,frame,pads);
        var body=Bone("BodyHead");
        if(body && body.TryGetComponent(out torso))
        {
            opaque=torso.sharedMaterial;
            silhouette=new Material(Resources.Load<Shader>("TrailSilhouette"));
        }
        else Debug.LogWarning("PawTrail: BodyHead skin not found",cat);
        tumble=new TrailTumble(frame,Bone);
        fishHome=fish.position;
        ResetAt(0);
        Capture(true);
    }

    void Capture(bool active)
    {
        captured=active;
        Cursor.lockState=active?CursorLockMode.Locked:CursorLockMode.None;
        Cursor.visible=!active;
    }

    void OnDestroy()
    {
        if(torso && silhouette && torso.sharedMaterial==silhouette)torso.sharedMaterial=opaque;
        if(silhouette)Destroy(silhouette);
        trace?.Dispose();
        if(Application.isPlaying)Capture(false);
    }

    void ResetAt(int index)
    {
        tumble.Restore();
        zone=checkpoint=index;
        clock=fallTime=drop=unstable=0;
        velocity=Vector3.zero;
        won=tucked=false;
        fish.gameObject.SetActive(true);
        frame.SetPositionAndRotation(checkpoints[index].position,Quaternion.identity);
        foreach(var p in feet)
        {
            p.anchor=p.toe=frame.position+p.rest;
            p.held=p.missed=false;
            p.flight=p.flash=0;
        }
        FrameZone();
    }

    // Only authored walkable surfaces have layer 0 colliders on this course.
    // Probe a small patch so brushing a corner with a single pixel won't count.
    static bool Floor(Vector3 centre,out RaycastHit hit)
    {
        return Physics.Raycast(centre+Vector3.up*.17f,Vector3.down,out hit,.5f,1,
            QueryTriggerInteraction.Ignore) && hit.normal.y>.78f;
    }

    bool HasGround(Vector3 centre,Vector3 offset)
    {
        return Floor(centre+offset,out var h) && Mathf.Abs(h.point.y+Sole-centre.y)<.038f;
    }

    void Aim(Foot p,Vector3 drag)
    {
        p.aim+=drag;
        float last=float.PositiveInfinity;
        foreach(var other in feet)
            if(other!=p)last=Mathf.Min(last,other.anchor.z-other.rest.z);
        p.aim.x=p.rest.x+Mathf.Clamp(p.aim.x-p.rest.x,-.112f,.112f);
        p.aim.z=Mathf.Clamp(p.aim.z,p.anchor.z-.07f,
            Mathf.Min(p.anchor.z+.34f,Mathf.Max(p.anchor.z,last+p.rest.z+.32f)));
        p.aim.y=p.anchor.y;
        bool hit=Floor(p.aim,out var h);
        Vector3 pad=hit?h.point+Vector3.up*Sole:p.aim;
        p.target=new PawDrive.Landing {
            point=pad, normal=hit?h.normal:Vector3.up,
            valid=hit && HasGround(pad,Vector3.right*edgeMargin) && HasGround(pad,Vector3.left*edgeMargin)
                && HasGround(pad,Vector3.forward*edgeMargin) && HasGround(pad,Vector3.back*edgeMargin)
        };
    }

    void MoveFeet(Keyboard k,Vector3 drag,float dt)
    {
        bool down=k!=null && k.wKey.isPressed && k.eKey.isPressed && k.aKey.isPressed && k.fKey.isPressed;
        if(down)
        {
            foreach(var p in feet)
            {
                p.held=false;
                p.flight=0;
                if(!p.missed)p.toe=p.anchor;
            }
        }
        tucked=down;
        drop=Mathf.MoveTowards(drop,down?1:0,dt*5);
        for(int i=0;i<4;i++)
        {
            var p=feet[i];
            p.flash=Mathf.Max(0,p.flash-dt*6);
            if(down)continue;
            var key=k!=null?k[Controls[i]]:null;
            if(key!=null && key.wasPressedThisFrame && !p.held)
            {
                if(p.flight>0)Land(p);
                p.held=true;
                p.flash=0;
                // Retrying a miss starts at the red footprint. Taps elsewhere
                // advance one pitch, returning to the natural left/right rail.
                p.aim=p.missed?p.target.point:new Vector3(p.rest.x,p.anchor.y,p.anchor.z+step);
                Aim(p,Vector3.zero);
            }
            if(p.held)
            {
                if(key==null || !key.isPressed || key.wasReleasedThisFrame)
                {
                    p.from=p.toe;
                    p.flight=1;
                    p.held=false;
                }
                else
                {
                    if(!key.wasPressedThisFrame)Aim(p,drag);
                    p.toe=Vector3.MoveTowards(p.toe,p.target.point+Vector3.up*.115f,dt*2);
                }
            }
            if(p.flight>0)
            {
                p.flight=Mathf.Max(0,p.flight-dt/.16f);
                var end=p.target.point-(p.target.valid?0:.105f)*Vector3.up;
                p.toe=Vector3.Lerp(end,p.from,p.flight)+Vector3.up*(.095f*Mathf.Sin(p.flight*Mathf.PI));
                if(p.flight<=0)Land(p);
            }
        }
    }

    static void Land(Foot p)
    {
        p.flight=0;
        p.missed=!p.target.valid;
        p.toe=p.target.point;
        if(p.missed)p.toe.y-=.105f;
        else
        {
            p.anchor=p.toe;
            p.flash=1;
        }
    }

    void Balance(float dt)
    {
        Vector3 centre=Vector3.zero, missing=Vector3.zero, raised=Vector3.zero;
        int misses=0, supports=0;
        float low=float.MaxValue, high=float.MinValue;
        foreach(var p in feet)
        {
            // Torso progression comes entirely from the planted anchors.
            var v=p.anchor-p.rest;
            centre+=v*.25f;
            low=Mathf.Min(low,v.z);
            high=Mathf.Max(high,v.z);
            var corner=new Vector3(Mathf.Sign(p.rest.x),0,Mathf.Sign(p.rest.z));
            if(p.missed){missing+=corner;misses++;}
            else if(!p.Planted)raised+=corner;
            else supports++;
        }
        centre.z=Mathf.Clamp(centre.z,high-.17f,low+.17f);
        centre.y-=drop*.115f+.028f*misses;
        float height(int i)=>feet[i].anchor.y;
        float pitch=(height(2)+height(3)-height(0)-height(1))*.92f;
        float roll=(height(1)+height(3)-height(0)-height(2))*2;
        Vector3 lean=Vector3.ClampMagnitude(missing,1.2f)*missedLean+raised*2.2f;
        var pose=Quaternion.Euler(Mathf.Clamp(pitch*57+lean.z,-32,32),0,Mathf.Clamp(roll*57-lean.x,-32,32));
        frame.rotation=Quaternion.Slerp(frame.rotation,pose,1-Mathf.Exp(-13*dt));
        frame.position=Vector3.SmoothDamp(frame.position,centre,ref velocity,.105f,2,dt);

        // A lone missed paw is recoverable. Losing two supports or lifting
        // three paws for too long tips the body off the remaining footholds.
        bool critical=misses>=2 || (!tucked && supports<2);
        unstable=Mathf.MoveTowards(unstable,critical?1:0,dt/(critical?rescueTime:.25f));
        if(unstable>=1)
        {
            var dir=missing+raised;
            if(dir.sqrMagnitude<.1f)dir=Vector3.right;
            Fall(dir.normalized*1.35f,"LOST BALANCE");
        }
    }

    void Fall(Vector3 impulse,string cause)
    {
        reason=cause;
        fails++;
        fallTime=1.65f;
        tumble.Launch(impulse+Vector3.up*1.4f);
    }

    void Sweep()
    {
        float angle=Mathf.Repeat(180-clock*360/sweepSeconds+180,360)-180;
        sweeper.rotation=Quaternion.Euler(0,angle,0);
        warning.enabled=Mathf.Abs(angle)<95;
        if(drop>.7f || Mathf.Abs(angle)>48)return;
        Vector3 offset=frame.position-sweeper.position;
        if(Mathf.Abs(offset.z)>.97f)return;
        for(int j=-1;j<=1;j++)
        {
            Vector3 sample=sweeper.InverseTransformPoint(frame.position+Vector3.forward*(j*.32f));
            if(sample.x>0 && sample.x<1.72f && Mathf.Abs(sample.z)<.21f)
            {
                Fall(new Vector3(2.4f,1.3f,2.8f),"TIMBER!");
                break;
            }
        }
    }

    void FrameZone()
    {
        var start=checkpoints[zone].position;
        var end=zone+1<checkpoints.Length?checkpoints[zone+1].position:fishHome;
        var look=Quaternion.Euler(Pitch[zone],Angles[zone],0);
        transform.SetPositionAndRotation((start+end)*.5f+Vector3.up*.19f-look*Vector3.forward*6,look);
        view.orthographicSize=Mathf.Max(1.27f,2.02f/view.aspect,(end.z-start.z)*.55f+.32f)*zoom;
    }

    void Update()
    {
        var k=Keyboard.current;
        var m=Mouse.current;
        float dt=Time.deltaTime;
        if(k!=null && k.escapeKey.wasPressedThisFrame)Capture(false);
        if(m!=null && m.leftButton.wasPressedThisFrame)Capture(true);
        if(sectionShortcuts && k!=null)
        {
            for(int i=0;i<checkpoints.Length;i++)
                if(k[(Key)((int)Key.Digit1+i)].wasPressedThisFrame){ResetAt(i);return;}
        }
        if(k!=null && k.rKey.wasPressedThisFrame)
        {
            bool all=won || k.shiftKey.isPressed;
            if(all)fails=0;
            ResetAt(all?0:checkpoint);
            return;
        }
        if(won)return;
        if(Falling)
        {
            fallTime-=dt;
            if(fallTime<=0)ResetAt(checkpoint);
            return;
        }
        clock+=dt;
        Vector3 drag=Vector3.zero;
        if(m!=null && captured)
        {
            Vector2 d=m.delta.ReadValue();
            Vector3 right=transform.right;
            drag=(right*d.x+Vector3.Cross(right,Vector3.up)*d.y/-transform.forward.y)*sensitivity;
            zoom=Mathf.Clamp(zoom-m.scroll.ReadValue().y*.0007f,.92f,1.4f);
        }
        MoveFeet(k,drag,dt);
        Balance(dt);
        if(Falling)return;
        Sweep();
        if(Falling)return;
        bool stable=true;
        foreach(var p in feet)stable&=p.Planted;
        if(zone+1<checkpoints.Length && frame.position.z>=checkpoints[zone+1].position.z-.045f)
        {
            bool aiming=false;
            foreach(var p in feet)aiming|=p.held || p.missed;
            if(!aiming)checkpoint=++zone;
        }
        FrameZone();
        fish.position=fishHome+Vector3.up*(.044f*Mathf.Sin(clock*3));
        fish.Rotate(0,55*dt,0,Space.World);
        if(stable && frame.position.z>fishHome.z-.46f)
        {
            won=true;
            fish.gameObject.SetActive(false);
        }
    }

    void ShowSupport()
    {
        if(!torso || !silhouette)return;
        bool aiming=Highlight(0)||Highlight(1)||Highlight(2)||Highlight(3);
        float previous=reveal;
        reveal=Falling || won ? 0 : Mathf.MoveTowards(reveal,aiming?1:0,Time.deltaTime/(aiming?.085f:.14f));
        if(reveal==0)
        {
            if(previous>0)torso.sharedMaterial=opaque;
            return;
        }
        if(previous==0)torso.sharedMaterial=silhouette;
        silhouette.SetFloat("_Reveal",reveal);
        silhouette.SetFloat("_Opacity",bodyOpacity);
        silhouette.SetFloat("_OutlinePixels",outlinePixels);
        // The FBX combines the head and torso. Keep the face solid as the cat leans.
        var axis=frame.forward;
        silhouette.SetVector("_AlongCat",new Vector4(axis.x,axis.y,axis.z,-Vector3.Dot(axis,frame.position)));
    }

    void LateUpdate()
    {
        if(Falling)tumble.Pose();
        else
        {
            foreach(var p in feet)
                p.limb.Pose(frame.InverseTransformPoint(p.toe)-p.rest,Quaternion.identity,true);
        }
        ShowSupport();
        trace.Show(this);
    }

    GUIStyle label;
    // Project the usable patch of the nearest foothold through the cat, so
    // the far-side paw can be placed even when the belly covers its stone.
    void Guide(Foot p)
    {
        BoxCollider nearest=null;
        float best=.18f*.18f;
        foreach(var stone in footholds)
        {
            if(!stone || stone.transform.position.x*p.rest.x<0)continue;
            var diff=stone.ClosestPoint(p.target.point)-p.target.point;
            diff.y=0;
            if(diff.sqrMagnitude>=best)continue;
            best=diff.sqrMagnitude;
            nearest=stone;
        }
        if(!nearest)return;
        var bounds=nearest.bounds;
        Vector2 Point(float x,float z)
        {
            var pos=view.WorldToScreenPoint(new Vector3(bounds.center.x+x*(bounds.extents.x-edgeMargin),
                bounds.max.y,bounds.center.z+z*(bounds.extents.z-edgeMargin)));
            return new Vector2(pos.x,Screen.height-pos.y);
        }
        var a=Point(-1,-1);var b=Point(1,-1);var c=Point(1,1);var d=Point(-1,1);
        void Edge(Vector2 from,Vector2 to)
        {
            var matrix=GUI.matrix;
            GUIUtility.RotateAroundPivot(Vector2.SignedAngle(Vector2.right,to-from),from);
            float length=Vector2.Distance(to,from);
            Box(from.x-1,from.y-2,length+2,4,new Color(.04f,.1f,.16f,.86f));
            Box(from.x,from.y-1,length,2,new Color(.98f,.88f,.31f));
            GUI.matrix=matrix;
        }
        Edge(a,b);Edge(b,c);Edge(c,d);Edge(d,a);
    }

    static void Box(float x,float y,float w,float h,Color c)
    {
        GUI.color=c;
        GUI.DrawTexture(new Rect(x,y,w,h),Texture2D.whiteTexture);
        GUI.color=Color.white;
    }
    void Text(string s,float x,float y,float w,int size,Color c)
    {
        label.fontSize=size;
        label.normal.textColor=c;
        GUI.Label(new Rect(x,y,w,28),s,label);
    }

    void OnGUI()
    {
        if(Event.current.type!=EventType.Repaint || view==null)return;
        if(!Falling && !won)foreach(var p in feet)if(p.held || p.missed)Guide(p);
        trace.Draw();
        if(label==null)label=new GUIStyle(GUI.skin.label){fontStyle=FontStyle.Bold,alignment=TextAnchor.MiddleCenter};
        var matrix=GUI.matrix;
        var color=GUI.color;
        float scale=Mathf.Min(Screen.width/850f,Screen.height/510f,1.35f);
        GUI.matrix=Matrix4x4.Scale(Vector3.one*scale);
        float w=Screen.width/scale,h=Screen.height/scale;
        Color ink=new Color(.045f,.105f,.15f,.92f), mint=new Color(.43f,1,.82f),
            peach=new Color(1,.68f,.32f), red=new Color(1,.29f,.27f);
        Box(16,16,202,57,ink);
        Text($"{zone+1:00}    {Names[zone]}",16,21,202,16,Color.white);
        for(int i=0;i<6;i++)Box(29+i*30,57,25,4,i<=zone?mint:Color.gray);
        Box(w-134,16,118,36,ink);
        Text($"FALLS    {fails}",w-134,20,118,14,Color.white);
        if(sectionShortcuts)
        {
            Box(w-134,53,118,24,ink);
            Text("1 - 6   SECTIONS",w-134,51,118,11,mint);
        }
        Box(16,h-75,126,59,ink);
        for(int i=0;i<4;i++)
        {
            var p=feet[i];
            var c=p.missed?red:p.held?peach:mint;
            Text(Keys[i].ToString(),22+i%2*28,h-73+i/2*25,28,16,c);
        }
        Text("Front",78,h-73,58,12,Color.white);
        Text("Rear",78,h-48,58,12,Color.white);
        string help=zone==3?"Hold all four to duck   /   Watch the log":"Hold a key + move mouse   /   Release to plant";
        Color hint=Color.white;
        foreach(var p in feet)
        {
            if(p.missed){help="Recover  "+Keys[Array.IndexOf(feet,p)]+"   /   Aim for solid ground";hint=red;}
            if(p.held){help=p.target.valid?"Safe   /   Release to plant":"No support   /   Adjust with mouse";hint=p.target.valid?mint:red;break;}
        }
        if(tucked){help="Crouching   /   Release to stand";hint=mint;}
        if(unstable>0)Box(w/2-155,h-60,310*unstable,5,red);
        Box(w/2-177,h-54,354,38,ink);
        Text(help,w/2-177,h-49,354,13,hint);
        Box(w-177,h-54,161,38,ink);
        Text("R  Retry   /   Shift R  Start",w-177,h-49,161,12,Color.white);
        if(won || Falling)
        {
            Box(w/2-175,h*.26f,350,72,ink);
            Text(won?"CATCH OF THE DAY":reason,w/2-175,h*.26f+9,350,22,won?mint:peach);
            Text(won?"Fish collected    /    R to play again":"Returning to checkpoint...",w/2-175,h*.26f+38,350,14,Color.white);
        }
        GUI.matrix=matrix;
        GUI.color=color;
    }
}
