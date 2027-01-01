using UnityEngine;

internal sealed class BlastHUD
{
    static readonly Color Ink = new Color32(31, 26, 49, 255);
    static readonly Color Cream = new Color32(255, 247, 214, 255);
    static readonly Color Gold = new Color32(255, 208, 54, 255);
    static readonly Color Red = new Color32(255, 92, 64, 255);
    static readonly Color Mint = new Color32(104, 237, 197, 255);
    static readonly Color Dim = new Color32(75, 66, 97, 255);
    static float Scale => Mathf.Max(.01f, Mathf.Min(Screen.width / 1060f, Screen.height / 640f));
    GUIStyle label;
    Font korean;
    readonly Texture2D[] badges = new Texture2D[BlastItems.Count];

    void Badge(BlastItem id, float x, float y, float unit)
    {
        int i = (int)id;
        if (!badges[i]) badges[i] = BlastBadges.Make(id);
        GUI.DrawTexture(new Rect(x - 6*unit, y - 5*unit, 12*unit, 10*unit), badges[i]);
    }

    static void Fill(float x, float y, float w, float h, Color c)
    {
        GUI.color = c;
        GUI.DrawTexture(new Rect(x,y,w,h), Texture2D.whiteTexture);
        GUI.color = Color.white;
    }

    void Text(float x, float y, float w, float h, int size, string s, Color c)
    {
        label.fontSize = size;
        label.normal.textColor = label.hover.textColor = c;
        GUI.Label(new Rect(x,y,w,h), s, label);
    }

    void Prompt(float x, float y, string action, float pulse)
    {
        Fill(x-148,y+4,296,60,Ink);
        Fill(x-148,y,296,59,Gold);
        float top = y+9+pulse*5;
        Fill(x-137,y+14,117,37,Ink);
        Fill(x-137,top,117,37,Cream);
        Text(x-137,top,117,37,21,"SPACE",Ink);
        Text(x-19,y,164,59,23,action,Ink);
    }

    void Progress(float width, BlastRun run)
    {
        var level = run.Progress;
        float fraction = level.XP / level.Required;
        Color xp = fraction >= .95f ? Gold : Mint;
        if (fraction >= .8f && run.Mode == BlastRun.State.Running)
            xp = Color.Lerp(xp, Cream, .4f + .4f * Mathf.Sin(Time.time * 10));
        Fill(24,113,244,54,Ink);
        Text(32,113,79,32,17,$"LV. {run.Level}",Gold);
        Text(108,113,153,32,15,$"{(int)level.XP} / {level.Required} XP",Cream);
        Fill(41,148,211,8,Dim);
        Fill(41,148,211*fraction,8,xp);

        float x = width - 248;
        Fill(x,24,224,85,Ink);
        Fill(x+217,24,7,85,Red);
        Text(x,28,217,38,21,$"폭발  {run.WaveSpeed:F2} m/s",Red);
        Text(x,65,217,34,18,$"남은 거리  {run.Gap:F1} m",Cream);
    }

    void Meter(BlastItem id, float y, string value, float progress, Color color)
    {
        Fill(24,y,266,44,Ink);
        Badge(id,49,y+21,2.5f);
        Text(73,y,205,29,16,value,color);
        Fill(74,y+30,201,6,Dim);
        Fill(74,y+30,201*Mathf.Clamp01(progress),6,color);
    }

    void Inventory(BlastItems items, float h)
    {
        int count=0;
        for (int i=0; i<BlastItems.Count; i++)
        {
            var id = (BlastItem)i;
            if (items[id]==0) continue;
            float x = 24 + count%5*54, y = h - 78 - count/5*58;
            Fill(x,y,50,54,Ink);
            Badge(id,x+25,y+18,2.5f);
            Text(x,y+32,50,19,13,$"×{items[id]}",Cream);
            count++;
        }
        float top = h - (count>5 ? 184 : 126);
        if (items[BlastItem.Fish]>0)
        {
            Meter(BlastItem.Fish,top,$"미사일   {items.FishCharge} / {items.FishGoal}",
                (float)items.FishCharge/items.FishGoal,Mint);
            top -= 48;
        }
        if (items[BlastItem.Tuna]>0)
        {
            if (items.Sprinting)
                Meter(BlastItem.Tuna,top,$"전력 질주   {items.TunaLeft:F1}초",
                    items.TunaLeft/items.TunaDuration,Gold);
            else Meter(BlastItem.Tuna,top,$"참치캔   {items.TunaCharge} / {items.TunaGoal}",
                (float)items.TunaCharge/items.TunaGoal,Cream);
        }
    }

    static Rect Card(float w, float h, int i, int count)
        => new Rect(w*.5f + (i-count*.5f)*320 + 10, h*.5f-147, 300, 316);

    public static int CardAt(Vector2 point, int count)
    {
        point.y = Screen.height - point.y;
        for (int i=0; i<count; i++)
            if (Card(Screen.width/Scale,Screen.height/Scale,i,count).Contains(point/Scale)) return i;
        return -1;
    }

    void Cards(BlastRun run, float w, float h)
    {
        Fill(0,0,w,h,new Color(.06f,.035f,.13f,.76f));
        float y = h*.5f;
        Text(0,y-248,w,54,37,$"LEVEL UP   /   LV. {run.Level}",Gold);
        Text(0,y-199,w,32,18,"이번 달리기에 사용할 아이템을 고르세요",Cream);
        int count = run.Progress.ChoiceCount;
        for(int i=0; i<count; i++)
        {
            var item = run.Progress.choices[i];
            int rank = run.Items[item]+1;
            var r = Card(w,h,i,count);
            float x = r.x, top = r.y;
            bool hover = run.Hover==i;
            Color accent = hover ? Gold : item==BlastItem.Radio ? Red : rank==1 ? Mint : Gold;
            Fill(x,top+7,300,316,new Color(0,0,0,.36f));
            Fill(x,top,300,316,accent);
            float edge = hover ? 6 : 3;
            Fill(x+edge,top+edge,300-2*edge,316-2*edge,Ink);
            Fill(x+17,top+17,34,34,accent);
            Text(x+17,top+17,34,34,21,(i+1).ToString(),Ink);
            string kind = item == BlastItem.Suit ? "보호막" : rank==1 ? "NEW" : "강화";
            Text(x+144,top+18,150,30,16,$"{kind}   {rank} / {BlastItems.Cap(item)}",accent);
            Badge(item,x+150,top+105,8);
            Text(x,top+156,300,44,28,BlastItems.Name(item),Cream);
            Fill(x+26,top+210,248,2,Dim);
            Text(x,top+218,300,82,17,run.Items.Preview(item),Cream);
        }
        string keys = count == 1 ? "1" : "1 ~ " + count;
        Text(0,y+196,w,42,19,$"숫자 {keys} 또는 카드 클릭    ·    선택 후 3초 뒤 재개",Cream);
    }

    void SpeedGauge(float cx, float h, BlastRun run, float pulse)
    {
        float fraction = run.Speed / run.SpeedLimit;
        Fill(cx-147,h-79,294,53,Ink);
        Text(cx-144,h-76,111,44,19,$"{run.Speed:F1} m/s",pulse>.4f ? Gold : Cream);
        for (int i=0;i<10;i++)
        {
            float x = cx-30+i*17;
            Fill(x,h-65,14,24,Dim);
            Fill(x,h-65,14*Mathf.Clamp01(fraction*10-i),24,run.Items.MissileSpeed > 0 ? Red : i<7 ? Gold : Mint);
        }
        if (run.Mode == BlastRun.State.Running && run.Gap < run.startingLead * .32f)
        {
            Fill(cx-147,h-85,294,6,Red);
            Fill(cx-92,h-124,184,39,Ink);
            Text(cx-92,h-124,184,39,19,"더 빠르게 연타!",Gold);
        }
    }

    public void Draw(BlastRun run, int best, float elapsed, float impact, bool record, float pulse)
    {
        int score = run.Score;
        if (label == null)
        {
            korean = Font.CreateDynamicFontFromOSFont(new[]{"Malgun Gothic", "Apple SD Gothic Neo", "Noto Sans CJK KR", "Arial"},24);
            label = new GUIStyle(GUI.skin.label) {
                font = korean, alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold,
                padding = new RectOffset(), margin = new RectOffset(), wordWrap = false
            };
        }
        var matrix = GUI.matrix;
        var color = GUI.color;
        GUI.matrix = Matrix4x4.Scale(Vector3.one * Scale);
        float cx = Screen.width / Scale * .5f, h = Screen.height / Scale;
        if (run.Mode == BlastRun.State.Choosing) Cards(run,cx*2,h);
        else if (impact > 0)
        {
            Fill(0,0,cx*2,h,new Color(1,.85f,.45f,Mathf.Clamp01(1-impact*3)));
            if (impact > .85f)
            {
                Fill(0,0,cx*2,h,new Color(.08f,.03f,.16f,.58f));
                float y = h*.5f;
                Fill(cx-224,y-138,448,272,Ink);
                Fill(cx-224,y-138,448,8,Red);
                Text(cx-180,y-116,360,34,24, record ? "NEW RECORD!" : "CAUGHT!",Gold);
                Text(cx-210,y-90,420,96,74,score.ToString("D5"),Cream);
                Text(cx-219,y+5,438,30,17,$"LV. {run.Level}   /   {elapsed:F2} s   /   BEST {best:D5}",Cream);
                if (impact >= 1.15f) Prompt(cx,y+54,"다시 달리기",0);
            }
        }
        else
        {
            Fill(24,24,244,91,Ink);
            Fill(24,24,7,91,Gold);
            Text(34,26,224,54,41,$"{score:D5}",Cream);
            Text(34,80,224,24,15,$"{elapsed:F2} s  /  BEST {best:D5}",Gold);
            if (run.Mode == BlastRun.State.Ready)
            {
                Prompt(cx,h-103,"연타로 출발",.5f + .5f*Mathf.Sin(Time.time*6));
                Fill(cx-189,h-143,378,40,Ink);
                Text(cx-189,h-143,378,40,17,"살아남을수록 새로운 아이템을 얻어요",Cream);
            }
            else
            {
                Progress(cx*2,run);
                Inventory(run.Items,h);
                if (run.Mode == BlastRun.State.Countdown)
                {
                    Fill(cx-90,h*.5f-87,180,174,Ink);
                    Text(cx-90,h*.5f-88,180,124,92,Mathf.CeilToInt(run.Countdown).ToString(),Gold);
                    Text(cx-90,h*.5f+33,180,36,19,"거리 유지 중",Mint);
                }
                else
                {
                    SpeedGauge(cx,h,run,pulse);
                    if (run.NoticeLeft>0 && run.Notice=="GO!")
                    {
                        Fill(cx-70,h*.5f-40,140,80,Gold);
                        Text(cx-70,h*.5f-40,140,80,44,"GO!",Ink);
                    }
                    else if (run.NoticeLeft>0)
                    {
                        Fill(cx-143,24,286,46,Gold);
                        Text(cx-143,24,286,46,22,run.Notice,Ink);
                    }
                }
            }
        }
        GUI.color = color;
        GUI.matrix = matrix;
    }

    public void Dispose()
    {
        foreach (var image in badges) if (image) Object.Destroy(image);
        if (korean) Object.Destroy(korean);
    }
}
