using UnityEngine;

public sealed partial class WildSurvival
{
    static readonly Color Ink=new Color32(13,30,24,238);
    static readonly Color Paper=new Color32(254,247,222,255);
    static readonly Color Red=new Color32(255,106,72,255);
    static readonly Color Mint=new Color32(101,247,208,255);
    static readonly Color Gold=new Color32(255,208,94,255);
    static readonly Color Muted=new Color32(192,205,183,255);
    GUIStyle label;

    static void Box(float x,float y,float width,float height,Color color)
    {
        if(width>0)GUI.DrawTexture(new Rect(x,y,width,height),Texture2D.whiteTexture,
            ScaleMode.StretchToFill,true,0,color,0,0);
    }
    void Text(string text,float x,float y,float width,int size,Color tint, TextAnchor anchor=TextAnchor.MiddleCenter)
    {
        label.fontSize=size;label.normal.textColor=tint;label.alignment=anchor;
        GUI.Label(new Rect(x,y-size,width,2*size),text,label);
    }
    static void Bar(float x,float y,float w,float value,Color color,int segments)
    {
        Box(x,y,w,10,new Color32(61,84,71,255));
        Box(x,y,Mathf.Clamp01(value)*w,10,color);
        for(int i=1;i<segments;i++)Box(x+w*i/segments,y,2,10,Ink);
    }
    static string Stamp(float seconds)
    {
        int t=Mathf.Max(0,Mathf.FloorToInt(seconds));
        return $"{t/60:00}:{t%60:00}";
    }
    void OnGUI()
    {
        if(Event.current.type!=EventType.Repaint)return;
        label??=new GUIStyle(GUI.skin.label){fontStyle=FontStyle.Bold,wordWrap=false,padding=new RectOffset()};
        var prev=GUI.matrix;
        float scale=Mathf.Min(Screen.width/1140f,Screen.height/700f);
        float w=Screen.width/scale,h=Screen.height/scale,c=w/2;
        GUI.matrix=Matrix4x4.Scale(new Vector3(scale,scale,1));
        Box(0,0,w,55,Ink);
        Text(Recovery>0?"HP   RECOVERED":"CURSOR  /  HP",26,18,160,15,Recovery>0?Mint:Paper,TextAnchor.MiddleLeft);
        Text(DisplayHP.ToString(),174,18,67,18,DisplayHP<=30?Red:Paper,TextAnchor.MiddleRight);
        Bar(26,33,215,DisplayHP/100f,DisplayHP<=30?Red:Paper,10);
        Text("KILLS",261,18,95,13,Muted);
        Text(Kills.ToString("D3"),261,37,95,19,Paper);
        if(Boss)
        {
            Text($"BASTION     {BossHP} / {BossHealth}",c-194,18,388,17,Red);
            Bar(c-175,33,350,BossHP/(float)BossHealth,Red,12);
        }
        else
        {
            Text(Stamp(Clock),c-126,24,124,26,Paper);
            Text("/    05:00",c+3,24,118,17,Muted,TextAnchor.MiddleLeft);
            Box(c-158,43,316,4,new Color32(65,83,72,255));
            Box(c-158,43,316*Mathf.Clamp01(Clock/BossTime),4,Gold);
        }
        Text("F1  DUEL      F2  BOSS      F3  GROVE",w-370,17,344,14,Paper,TextAnchor.MiddleRight);
        Text("R  RESTART      ESC  PAUSE",w-370,37,344,13,Muted,TextAnchor.MiddleRight);
        Box(0,h-49,w,49,Ink);
        Text(Parrying?"FULL SPEED   /   BLOCK":"SWIPE",22,h-31,172,13,Parrying?Gold:Paper,TextAnchor.MiddleLeft);
        Bar(22,h-19,160,Power,Gold,8);
        if(Allies>0)
        {
            Text($"ALLIES   {Allies}      /      {Stamp(Mathf.Ceil(Remaining))}",c-304,h-25,331,19,Mint);
            Text("COPY LOCKED",c+27,h-25,206,16,Muted);
            Box(c-248,h-6,448*Remaining/Service,3,Mint);
        }
        else
        {
            Text("DRAG   SELECT",c-354,h-25,189,16,Dragging?Gold:Paper);
            Text($"CTRL X    CUT   {Selected}",c-156,h-25,188,16,Selected>0?Gold:Muted);
            Text($"CTRL V    DEPLOY   {Stored}",c+44,h-25,233,16,Stored>0?Mint:Muted);
        }
        Text(Allies>0?"SQUAD ACTIVE":$"SLOTS   {Stored} / {Capacity}",w-202,h-25,177,15,Allies>0?Mint:Paper,TextAnchor.MiddleRight);
        if(!Lost && !Won && !Paused)
        {
            string hint=Clock<4.5f?"SWIPE FAST TO STRIKE":Clock>295 && !Boss?"BASTION INBOUND":
                Boss && Clock<304?"BASTION   /   RETURN MISSILES OR SEND ALLIES":null;
            if(hint!=null)
            {
                float span=Boss?492:278;
                Box(c-span*.5f,66,span,31,Ink);Text(hint,c-span*.5f,81,span,15,Gold);
            }
        }
        if(Rewind>0)
        {
            Box(0,0,w,h,new Color(.01f,.35f,.34f,.18f));
            for(float y=Rewind*12%6;y<h;y+=6)Box(0,y,w,1,new Color(.08f,.25f,.21f,.25f));
            Box(c-192,h*.5f-32,384,64,Ink);
            Text("<<   REWIND   "+Stamp(Clock),c-190,h*.5f,380,28,Mint);
            Box(c-192,h*.5f+30,384*(1-Rewind),4,Mint);
        }
        else if(Paused || Lost || Won)
        {
            Box(0,0,w,h,new Color(.025f,.06f,.05f,.68f));
            Text(Paused?"PAUSED":Won?"BASTION DOWN":"GAME OVER",0,h*.5f-58,w,64,Paused?Paper:Won?Mint:Red);
            Text($"{Stamp(Clock)}      /      {Kills}  KILLS",0,h*.5f+3,w,22,Paper);
            Box(c-210,h*.5f+42,420,52,Ink);
            Text(Paused?"ESC   RESUME":Lost?"CTRL + Z    REWIND & RETRY":"R    PLAY AGAIN",c-210,h*.5f+68,420,20,Gold);
        }
        GUI.matrix=prev;
    }
}
