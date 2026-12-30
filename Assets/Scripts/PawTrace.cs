using UnityEngine;
using UnityEngine.Rendering;

public interface IPawMarkers
{
    bool Highlight(int i);
    bool Marker(int i,out PawDrive.Landing plan,out float flash);
}

// Render the actual pad meshes and their flattened footprints in one shared
// overlay. Omitting scene depth keeps the forepaws visible behind the torso.
internal sealed class PawTrace
{
    readonly Camera view;
    readonly MeshFilter[] pads=new MeshFilter[4];
    readonly Matrix4x4[] stamps=new Matrix4x4[4];
    readonly Material glow;
    readonly MaterialPropertyBlock properties=new MaterialPropertyBlock();
    readonly CommandBuffer commands=new CommandBuffer {name="Cat paw markers"};
    RenderTexture mask, outline;
    bool visible;
    static readonly int Clip=Shader.PropertyToID("_PawClip");
    static readonly int Channel=Shader.PropertyToID("_PawChannel");

    public PawTrace(Camera camera, Transform frame, Vector3[] rest)
    {
        view=camera;
        var filters=frame.GetComponentsInChildren<MeshFilter>(true);
        for(int i=0;i<4;i++)
        {
            string name=(i<2?"FrontPad":"BackPad")+(i%2==0?".L":".R");
            var pad=pads[i]=System.Array.Find(filters,f=>f.name==name);
            if(!pad || !pad.sharedMesh)
            {
                Debug.LogWarning("Demo: missing pad "+name);
                continue;
            }
            // Preserve the real offset from ankle to toes, including mirrored feet.
            stamps[i]=Matrix4x4.Scale(new Vector3(1,0,1))*Matrix4x4.Translate(-rest[i])*
                frame.worldToLocalMatrix*pad.transform.localToWorldMatrix;
        }
        glow=new Material(Resources.Load<Shader>("PawGlow"));
    }

    void ReleaseTargets()
    {
        if(mask)Object.Destroy(mask);
        if(outline)Object.Destroy(outline);
    }

    void DrawPad(Mesh mesh,Matrix4x4 clip,Vector4 channel)
    {
        properties.SetMatrix(Clip,clip);
        properties.SetVector(Channel,channel);
        commands.DrawMesh(mesh,Matrix4x4.identity,glow,0,0,properties);
    }

    public void Show(IPawMarkers drive)
    {
        visible=false;
        if(SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null)return;
        int w=Mathf.Max(1,view.pixelWidth),h=Mathf.Max(1,view.pixelHeight);
        var vp=GL.GetGPUProjectionMatrix(view.projectionMatrix,true)*view.worldToCameraMatrix;
        for(int i=0;i<4;i++)
        {
            if(!pads[i] || !pads[i].sharedMesh)continue;
            bool raised=drive.Highlight(i);
            bool marker=drive.Marker(i,out var plan,out var flash);
            if(!raised && !marker)continue;
            if(!visible)
            {
                if(!mask || mask.width!=w || mask.height!=h)
                {
                    ReleaseTargets();
                    mask=new RenderTexture(w,h,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.Linear){wrapMode=TextureWrapMode.Clamp};
                    outline=new RenderTexture(w,h,0){wrapMode=TextureWrapMode.Clamp};
                    mask.Create();
                    outline.Create();
                }
                commands.Clear();
                commands.SetRenderTarget(mask);
                commands.SetViewport(new Rect(0,0,w,h));
                commands.ClearRenderTarget(false,true,Color.clear);
                visible=true;
            }
            var pad=pads[i];
            if(raised)
                DrawPad(pad.sharedMesh,vp*pad.transform.localToWorldMatrix,new Vector4(1,0,0,0));
            if(!marker)continue;
            var rotation=Quaternion.FromToRotation(Vector3.up,plan.normal)*Quaternion.Euler(0,plan.yaw,0);
            var ground=Matrix4x4.TRS(plan.point-Vector3.up*.074f,rotation,Vector3.one);
            Vector4 channel=flash>0?new Vector4(0,0,0,flash):
                plan.valid?new Vector4(0,1,0,0):new Vector4(0,0,1,0);
            DrawPad(pad.sharedMesh,vp*ground*stamps[i],channel);
        }
        if(!visible)return;
        var previous=RenderTexture.active;
        Graphics.ExecuteCommandBuffer(commands);
        Graphics.Blit(mask,outline,glow,1);
        RenderTexture.active=previous;
    }

    public void Draw()
    {
        if(visible && Event.current.type==EventType.Repaint)
            GUI.DrawTexture(new Rect(0,0,Screen.width,Screen.height),outline);
    }

    public void Dispose()
    {
        ReleaseTargets();
        commands.Release();
        if(glow)Object.Destroy(glow);
    }
}
