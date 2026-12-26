using UnityEngine;
using UnityEngine.Rendering;
using System.Collections.Generic;

// The FBX stores the two forelegs in one skin and the two hind legs in another.
// Split triangles by side in the rest pose, before either leg can cross the midline.
internal sealed class PawTrace
{
    readonly Camera view;
    readonly Transform tip;
    readonly SkinnedMeshRenderer skin;
    readonly Mesh baked;
    readonly List<int> triangles=new List<int>();
    readonly Material glow;
    readonly CommandBuffer commands;
    RenderTexture mask, outline;
    bool visible;
    static readonly int Clip=Shader.PropertyToID("_LegClip");

    public PawTrace(Camera camera, Transform bone, Transform cat, bool front)
    {
        view=camera;
        tip=bone;
        foreach(var candidate in cat.GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            if(candidate.name!=(front?"FrontPaw":"BackPaw"))continue;
            skin=candidate;
            break;
        }
        if(!skin)
        {
            Debug.LogWarning("Missing paired leg mesh for "+tip.name);
            return;
        }

        baked=new Mesh{ name="Silhouette "+tip.name };
        baked.MarkDynamic();
        skin.BakeMesh(baked,true);
        Vector3[] vertices=baked.vertices;
        int[] all=baked.triangles;
        var frame=cat.parent;
        var toFrame=frame.worldToLocalMatrix*skin.transform.localToWorldMatrix;
        float side=Mathf.Sign(frame.InverseTransformPoint(tip.position).x);
        for(int i=0;i<all.Length;i+=3)
        {
            Vector3 center=(vertices[all[i]]+vertices[all[i+1]]+vertices[all[i+2]])/3f;
            if(toFrame.MultiplyPoint3x4(center).x*side<=0)continue;
            triangles.Add(all[i]);
            triangles.Add(all[i+1]);
            triangles.Add(all[i+2]);
        }
        if(triangles.Count==0)Debug.LogWarning("Empty silhouette for "+tip.name);
        glow=new Material(Resources.Load<Shader>("PawGlow"));
        commands=new CommandBuffer {name="Outline "+tip.name};
    }

    void ReleaseTargets()
    {
        if(mask)Object.Destroy(mask);
        if(outline)Object.Destroy(outline);
    }

    public void Show(bool active)
    {
        visible=false;
        if(!active || !skin || triangles.Count==0)return;
        // Bake after IK so the outline follows the elbow, hock and upper leg too.
        skin.BakeMesh(baked,true);
        baked.subMeshCount=1;
        baked.SetTriangles(triangles,0,false);
        if(SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null)return;
        int w=Mathf.Max(1,view.pixelWidth/2),h=Mathf.Max(1,view.pixelHeight/2);
        if(!mask || mask.width!=w || mask.height!=h)
        {
            ReleaseTargets();
            mask=new RenderTexture(w,h,0,RenderTextureFormat.R8,RenderTextureReadWrite.Linear){wrapMode=TextureWrapMode.Clamp};
            outline=new RenderTexture(w,h,0){wrapMode=TextureWrapMode.Clamp};
            mask.Create();
            outline.Create();
        }

        // Offscreen mask deliberately excludes the torso's depth: even a hidden
        // foreleg stays readable when the camera is behind the cat.
        glow.SetMatrix(Clip,GL.GetGPUProjectionMatrix(view.projectionMatrix,true)*
            view.worldToCameraMatrix*skin.transform.localToWorldMatrix);
        commands.Clear();
        commands.SetRenderTarget(mask);
        commands.SetViewport(new Rect(0,0,w,h));
        commands.ClearRenderTarget(false,true,Color.clear);
        commands.DrawMesh(baked,Matrix4x4.identity,glow,0,0);
        var previous=RenderTexture.active;
        Graphics.ExecuteCommandBuffer(commands);
        Graphics.Blit(mask,outline,glow,1);
        RenderTexture.active=previous;
        visible=true;
    }

    public void Label(char key)
    {
        if(!visible || Event.current.type!=EventType.Repaint)return;
        GUI.DrawTexture(new Rect(0,0,Screen.width,Screen.height),outline);
        Vector3 p=view.WorldToScreenPoint(tip.position);
        if(p.z>0)GUI.Box(new Rect(p.x-13,Screen.height-p.y+10,26,24),key.ToString());
    }

    public void Dispose()
    {
        ReleaseTargets();
        commands?.Release();
        if(glow)Object.Destroy(glow);
        if(baked)Object.Destroy(baked);
    }
}
