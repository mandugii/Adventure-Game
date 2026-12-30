using UnityEngine;
using UnityEngine.InputSystem;

public sealed class DemoPaws : MonoBehaviour
{
    public Transform cat;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Register()
    {
        UnityEngine.SceneManagement.SceneManager.sceneLoaded -= OnScene;
        UnityEngine.SceneManagement.SceneManager.sceneLoaded += OnScene;
    }

    static void OnScene(UnityEngine.SceneManagement.Scene scene, UnityEngine.SceneManagement.LoadSceneMode mode)
    {
        if(scene.path!="Assets/Scenes/Demo.unity")return;
        Camera view=null;
        foreach(var obj in scene.GetRootGameObjects())
        {
            var candidate=obj.GetComponentInChildren<Camera>();
            if(!candidate || !candidate.enabled)continue;
            view=candidate;
            if(view.GetComponentInParent<Animator>() || view.transform.parent)break;
        }
        if(!view)
        {
            view=new GameObject("Demo Camera",typeof(Camera),typeof(AudioListener)).GetComponent<Camera>();
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(view.gameObject,scene);
        }
        if(!view.GetComponent<DemoPaws>())view.gameObject.AddComponent<DemoPaws>();
    }
    readonly Transform[] neck=new Transform[2];
    readonly Quaternion[] neutral=new Quaternion[2];
    PawTrace trace;
    float gaze, elevation;
    Camera view;
    PawDrive drive;
    Transform root;
    Vector3 spawn;
    readonly Limb[] limbs = new Limb[4];
    float yaw, pitch=26, distance=2.15f;

    // Calculate in the physics frame, independent of FBX axis conversion and bone roll.
    internal sealed class Limb
    {
        readonly Transform root, upper, lower, hock, paw;
        readonly Vector3 hip, knee, end, foot, pole;
        readonly Quaternion upperRot, lowerRot, hockRot, pawRot;
        readonly float a,b;
        public Vector3 Pad => new Vector3(foot.x,.074f,foot.z);

        public Limb(Transform frame, Transform tip, bool front)
        {
            root=frame; paw=tip;
            hock=front ? null : paw.parent;
            lower=front ? paw.parent : hock.parent;
            upper=lower.parent;
            Vector3 Local(Transform t)=>root.InverseTransformPoint(t.position);
            hip=Local(upper); knee=Local(lower); foot=Local(paw);
            end=hock ? Local(hock) : foot;
            pole=Vector3.ProjectOnPlane(knee-hip,end-hip).normalized;
            a=(knee-hip).magnitude; b=(end-knee).magnitude;
            upperRot=upper.rotation; lowerRot=lower.rotation; pawRot=paw.rotation;
            if(hock) hockRot=hock.rotation;
        }

        public void Pose(Vector3 delta, Quaternion facing, bool followHip=false)
        {
            var wrist=Pad+delta+Quaternion.Inverse(root.rotation)*facing*(foot-Pad);
            var tilt=Quaternion.identity;
            if(hock)
            {
                // Fit the ankle link into the cone reachable by the thigh and shin.
                var distal=foot-end;
                var line=wrist-hip;
                // Flex the hock forward as the hips sink. Otherwise the ankle
                // target can rise above the thigh and invert the knee.
                float drop=Mathf.Clamp(-line.y-.055f,.01f,-distal.y);
                var folded=Vector3.ProjectOnPlane(distal,Vector3.up).normalized*
                    Mathf.Sqrt(Mathf.Max(0,distal.sqrMagnitude-drop*drop))-Vector3.up*drop;
                float max=a+b-.001f;
                float cos=(line.sqrMagnitude+distal.sqrMagnitude-max*max)/
                    Mathf.Max(.00001f,2*line.magnitude*distal.magnitude);
                float cone=Mathf.Acos(Mathf.Clamp(cos,-1,1))*Mathf.Rad2Deg;
                float adjustment=Mathf.Max(0,Vector3.Angle(folded,line)-cone);
                var fitted=Vector3.RotateTowards(folded,line,adjustment*Mathf.Deg2Rad,0);
                tilt=Quaternion.FromToRotation(distal,fitted);
            }
            Vector3 goal=wrist-tilt*(foot-end);
            // Slide the shoulder as a cat reaches, keeping the wrist on the planted target.
            Vector3 origin=root.InverseTransformPoint(upper.position);
            if(hock && followHip)
            {
                var line=goal-hip;
                origin=hip+line.normalized*Mathf.Clamp(line.magnitude-a-b+.001f,0,.08f);
                upper.position=root.TransformPoint(origin);
            }
            if(!hock)
            {
                origin=hip+new Vector3(delta.x*.4f,0,delta.z*.7f);
                var line=goal-origin;
                origin+=line.normalized*Mathf.Max(0,line.magnitude-a-b+.001f);
                upper.position=root.TransformPoint(origin);
            }
            var direction=goal-origin;
            Vector3 axis=direction.sqrMagnitude<1e-8f?Vector3.down:direction.normalized;
            float span=Mathf.Clamp((goal-origin).magnitude,Mathf.Abs(a-b)+.0001f,a+b-.0001f);
            float along=(a*a-b*b+span*span)/(2*span);
            Vector3 bend=Vector3.ProjectOnPlane(pole,axis);
            if(bend.sqrMagnitude<1e-6f)bend=Vector3.Cross(axis,Vector3.right);
            bend.Normalize();
            Vector3 joint=axis*along+bend*Mathf.Sqrt(Mathf.Max(0,a*a-along*along));
            upper.rotation=root.rotation*Quaternion.FromToRotation(knee-hip,joint)*upperRot;
            lower.rotation=root.rotation*Quaternion.FromToRotation(end-knee,axis*span-joint)*lowerRot;
            if(hock) hock.rotation=root.rotation*tilt*hockRot;
            paw.rotation=facing*pawRot;
        }
    }

    void Awake()
    {
        if(!cat)
        {
            foreach(var obj in gameObject.scene.GetRootGameObjects())
            foreach(var t in obj.GetComponentsInChildren<Transform>())
                if(t.name=="Pelvis" && t.Find("Thigh.R") && t.Find("Thigh.L"))
                    cat=obj.transform;
        }
        if(!cat){ Debug.LogError("Demo: missing cat skeleton"); enabled=false; return; }
        view=GetComponent<Camera>();
        transform.SetParent(null,true);
        view.nearClipPlane=.04f;
        view.orthographic=false;
        var bones=cat.GetComponentsInChildren<Transform>(true);
        Transform Bone(string name)=>System.Array.Find(bones,t=>t.name==name);
        spawn=cat.position;
        root=new GameObject("Four paw physics").transform;
        root.position=spawn;
        cat.SetParent(root,true);
        var animator=cat.GetComponentInChildren<Animator>();
        if(animator) animator.enabled=false;
        // Older exports also name the armature object Pelvis. Use the joint itself.
        Vector3 forward=Vector3.ProjectOnPlane(Bone("Head").position-Bone("Thigh.R").parent.position,Vector3.up);
        cat.rotation=Quaternion.FromToRotation(forward,Vector3.forward)*cat.rotation;
        string[] spine={"Neck","Head"};
        for(int i=0;i<2;i++)
        {
            neck[i]=Bone(spine[i]);
            neutral[i]=neck[i].localRotation;
        }
        var pads=new Vector3[4];
        for(int i=0;i<4;i++)
        {
            var tip=Bone((i<2?"FrontPaw":"HindPaw")+(i%2==0?".L":".R"));
            limbs[i]=new Limb(root,tip,i<2);
            pads[i]=limbs[i].Pad;
        }
        drive=root.gameObject.AddComponent<PawDrive>();
        drive.Bind(root,cat,null,pads);
        trace=new PawTrace(view,root,pads);
        drive.Begin(spawn);
        SetMouse(true);
    }

    bool mouseCaptured;
    void SetMouse(bool capture)
    {
        mouseCaptured=capture;
        Cursor.lockState=capture ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible=!capture;
    }

    void OnDestroy()
    {
        if(Application.isPlaying)SetMouse(false);
        trace?.Dispose();
    }

    void Update()
    {
        var k=Keyboard.current;
        if(root.position.y < spawn.y-3 || (k!=null && k.rKey.wasPressedThisFrame))
        {
            drive.StopMotion();
            drive.Begin(spawn);
        }
        drive.Read(k);
        var m=Mouse.current;
        if(m==null)return;
        if(k!=null && k.escapeKey.wasPressedThisFrame)SetMouse(false);
        if(m.leftButton.wasPressedThisFrame)SetMouse(true);
        if(mouseCaptured)
        {
            var d=m.delta.ReadValue();
            yaw=Mathf.Repeat(yaw+d.x*.19f,360);
            drive.Heading=yaw;
            pitch=Mathf.Clamp(pitch-d.y*.16f,4,72);
        }
        distance=Mathf.Clamp(distance-m.scroll.ReadValue().y*.0015f,1.15f,5);
    }

    void LateUpdate()
    {
        drive.RefreshAim();
        float desired=drive.Reversing?0:Mathf.Clamp(drive.ViewAngle,-65,65);
        gaze=Mathf.MoveTowards(gaze,desired,345*Time.deltaTime);
        float headPitch=drive.Reversing?0:Mathf.Clamp(pitch-26,-20,25);
        elevation=Mathf.MoveTowards(elevation,headPitch,160*Time.deltaTime);
        for(int i=0;i<neck.Length;i++)
        {
            neck[i].localRotation=neutral[i];
            float share=i==0?.38f:.62f;
            var offset=Quaternion.Euler(elevation*share,gaze*share,0);
            neck[i].rotation=root.rotation*offset*Quaternion.Inverse(root.rotation)*neck[i].rotation;
        }
        for(int i=0;i<4;i++)limbs[i].Pose(drive.Offset(i),drive.FootRotation(i));
        // Let the cat drop in frame instead of dragging the camera to the floor.
        var center=root.position+Vector3.up*(.36f+drive.CrouchDepth*.7f);
        var look=Quaternion.Euler(pitch,yaw,0);
        transform.SetPositionAndRotation(center-look*Vector3.forward*distance,look);
        trace.Show(drive);
    }

    void OnGUI()
    {
        if(!drive)return;
        trace?.Draw();
        GUI.Box(new Rect((Screen.width-390)/2,Screen.height-46,390,34),
            $"A   W   F   E      Next: {drive.NextKey}      Space: {drive.Charge:P0}      R: Reset");
    }
}
