using UnityEngine;

[RequireComponent(typeof(AudioSource))]
public sealed class PierFeedback : MonoBehaviour
{
    public enum Cue { Jump, Splash, Bonk, Splat, Checkpoint, Win }
    static readonly Color Ink = new Color32(20, 39, 60, 245);
    static readonly Color Cream = new Color32(255, 248, 219, 255);
    static readonly Color Gold = new Color32(255, 201, 54, 255);
    static readonly Color Coral = new Color32(249, 83, 57, 255);
    readonly AudioClip[] clips = new AudioClip[6];
    AudioSource speaker;
    MountainPass mountain;
    Camera view;
    Texture2D burst;
    GUIStyle label;
    Cue last;
    float at = -10;
    static readonly float[] Notes = { 523, 659, 784, 1047, 1319, 1568 };

    void Awake()
    {
        mountain = GetComponent<MountainPass>();
        view = GetComponent<FishRun>().view;
        speaker = GetComponent<AudioSource>();
        speaker.playOnAwake = false;
        for (int i = 0; i < clips.Length; i++) clips[i] = Synthesize((Cue)i);
        burst = MakeBurst();
    }

    void OnDestroy()
    {
        foreach (var clip in clips) Destroy(clip);
        Destroy(burst);
    }

    // Short pitch envelopes give each obstacle a distinct cartoon sound.
    static AudioClip Synthesize(Cue cue)
    {
        const int rate = 44100;
        float duration = cue == Cue.Win ? 1.6f : cue == Cue.Jump ? .18f : .68f;
        var samples = new float[(int)(rate * duration)];
        var rng = new System.Random(83);
        float phase = 0, noise = 0;
        for (int i = 0; i < samples.Length; i++)
        {
            float t = i / (float)rate;
            float wave = 0;
            float random = (float)rng.NextDouble() * 2 - 1;
            noise = Mathf.Lerp(noise, random, .2f);
            if (cue == Cue.Checkpoint || cue == Cue.Win)
            {
                for (int n = 0; n < (cue == Cue.Win ? 6 : 2); n++)
                {
                    float a = t - n * .128f;
                    if (a >= 0) wave += .45f * Mathf.Sin(a * 2 * Mathf.PI * Notes[n]) * Mathf.Exp(-6 * a);
                }
            }
            else
            {
                float frequency = cue switch
                {
                    Cue.Bonk => 160 + 530 * Mathf.Exp(-6 * t) + 115 * Mathf.Sin(56 * t) * Mathf.Exp(-3 * t),
                    Cue.Splat => 58 + 240 * Mathf.Exp(-13 * t) + 36 * Mathf.Sin(93 * t),
                    Cue.Splash => 175 + 90 * Mathf.Sin(40 * t) + 210 * t,
                    _ => 380 + t * 1800
                };
                phase += frequency * 2 * Mathf.PI / rate;
                float tone = Mathf.Sin(phase) + .24f * Mathf.Sin(phase * 2.03f);
                wave = cue switch
                {
                    Cue.Jump => tone * .22f * Mathf.Sin(Mathf.PI * t / duration),
                    Cue.Splash => (noise * 1.7f + tone * .22f) * Mathf.Exp(-5 * t),
                    Cue.Bonk => tone * .57f * Mathf.Exp(-5 * t) + random * .65f * Mathf.Exp(-70 * t),
                    _ => (tone * .55f + noise * 1.3f) * Mathf.Exp(-6 * t)
                };
            }
            samples[i] = Mathf.Clamp(wave, -.94f, .94f) * Mathf.Clamp01(t * 500) * Mathf.Clamp01((duration - t) * 40);
        }
        AudioClip clip = AudioClip.Create(cue.ToString(), samples.Length, 1, rate, false);
        clip.SetData(samples, 0);
        return clip;
    }

    static Texture2D MakeBurst()
    {
        const int size = 512;
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, true);
        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float u = x / 256f - 1, v = y / 256f - 1;
            float angle = Mathf.Atan2(v, u);
            float ray = Mathf.PingPong((angle / Mathf.PI + 1) * 15, 1);
            float r = Mathf.Sqrt(u * u + v * v) / (.62f + ray * ray * (.30f + .07f * Mathf.Sin(angle * 5)));
            bool dot = (x % 11 - 5) * (x % 11 - 5) + (y % 11 - 5) * (y % 11 - 5) < 7;
            pixels[y * size + x] = r > 1 ? Color.clear : r > .91f ? Ink : r > .83f ? Cream :
                r > .68f ? Coral : dot ? new Color32(255, 160, 32, 255) : Gold;
        }
        texture.SetPixels32(pixels);
        texture.Apply(true, true);
        return texture;
    }

    public void Play(Cue cue)
    {
        speaker.PlayOneShot(clips[(int)cue], .85f);
        if (cue == Cue.Jump) return;
        at = Time.time;
        last = cue;
    }

    static void Pill(float x, float y, float w, float h, Color color)
    {
        GUI.DrawTexture(new Rect(x, y, w, h), Texture2D.whiteTexture, ScaleMode.StretchToFill,
            true, 0, color, 0, Mathf.Min(w, h) * .5f);
    }

    void Text(string text, float x, float y, int size, Color color, bool italic = false)
    {
        label.fontSize = size;
        label.fontStyle = italic ? FontStyle.BoldAndItalic : FontStyle.Bold;
        label.normal.textColor = color;
        GUI.Label(new Rect(x - 460, y - size, 920, size * 2), text, label);
    }

    public void Draw(float progress, float elapsed, int misses, int checkpoint, bool paused, bool clear,
        bool playing, bool hasNextStage)
    {
        if (Event.current.type != EventType.Repaint) return;
        label ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter };
        var previous = GUI.matrix;
        float scale = Mathf.Min(Screen.width / 1152f, Screen.height / 648f);
        float w = Screen.width / scale, h = Screen.height / scale, cx = w / 2, cy = h / 2;
        GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1));
        string time = $"{(int)elapsed / 60:00}:{(int)elapsed % 60:00}";
        string title = mountain ? "CLOUD PASS" : "SUNNY PIER";
        if (clear || paused)
        {
            GUI.DrawTexture(new Rect(0, 0, w, h), Texture2D.whiteTexture, ScaleMode.StretchToFill, true,
                0, new Color(.03f, .09f, .16f, .48f), 0, 0);
            Pill(cx - 218, cy - 45, 436, 90, Ink);
            Text(clear ? "FISH CAUGHT!" : "PAUSED", cx, cy - 3, 50, Gold, true);
            Text(clear ? $"STAGE CLEAR    /    {time}    /    {misses} MISSES" : title, cx, cy - 77, 21, Cream);
            string replay = hasNextStage ? "ENTER    NEXT STAGE       /       R    REPLAY" : "R    PLAY AGAIN";
            Text(clear ? replay : "ESC    RESUME", cx, cy + 84, 22, Cream);
        }
        else
        {
            Pill(28, 26, 246, 62, Ink);
            Text(title, 111, 48, 21, Cream, true);
            Text(time, 228, 49, 18, Gold);
            Pill(49, 67, 204, 6, new Color32(83, 111, 129, 255));
            Pill(49, 67, 6 + progress * 198, 6, Gold);
            for (int i = 1; i <= 2; i++)
                Pill(44 + (mountain ? (i == 1 ? 54 : 165) : i * 63), 64, 12, 12, checkpoint >= i ? Gold : Cream);
            Pill(w - 185, 26, 157, 42, Ink);
            Text("GET THE FISH", w - 106, 46, 17, Gold, true);
            if (playing && mountain && mountain.Prompt != null)
            {
                Pill(cx - 187, h - 131, 374, 48, Ink);
                Text(mountain.Prompt, cx, h - 109, 20, Gold, true);
                if (mountain.Marker)
                {
                    Vector3 point = view.WorldToViewportPoint(mountain.Marker.position);
                    if (point.z > 0 && point.x > 0 && point.x < 1 && point.y > 0 && point.y < 1)
                    {
                        float x = point.x * w, y = (1 - point.y) * h;
                        Pill(x - 10, y - 10, 20, 20, Ink);
                        Pill(x - 6, y - 6, 12, 12, Gold);
                    }
                }
            }
            if (mountain && elapsed < 8 && !mountain.Attached)
            {
                Pill(cx - 326, h - 65, 652, 42, Ink);
                Text("Left click   Hook / Release      WASD   Swing      Right click   Squeeze      Wheel   Zoom",
                    cx, h - 45, 16, Cream);
            }
            else if (TryGetComponent<PawDrive>(out var paws))
            {
                Pill(cx-347,h-78,694,56,Ink);
                Text("STEP",cx-293,h-60,14,Cream);
                for(int i=0;i<4;i++)
                {
                    char key="WEPO"[i];
                    float x=cx-238+i*44;
                    bool raised=paws.Raised(key);
                    Pill(x-18,h-73,36,26,raised?Coral:paws.NextKey==key?Gold:new Color32(66,90,104,255));
                    Text(key.ToString(),x,h-61,16,!raised && paws.NextKey==key?Ink:Cream,true);
                }
                Text("HOLD TO LIFT    /    RELEASE TO STEP       SPACE   JUMP       R   RETRY",cx+126,h-60,12,Cream);
                Pill(cx-313,h-42,626,8,new Color32(83,111,129,255));
                Pill(cx-313,h-42,8+618*paws.Charge,8,Gold);
            }
            else if (!mountain && (elapsed < 10 || progress < .055f))
            {
                Pill(cx - 460, h - 65, 920, 42, Ink);
                Text("WASD  Move     Mouse  Look     Wheel  Zoom     Space  Jump     Shift  Run     Ctrl  Roll     R  Retry     Esc  Pause",
                    cx, h - 45, 16, Cream);
            }
            float t = Time.time - at;
            if (last == Cue.Checkpoint && t < 1.5f)
            {
                Pill(cx - 100, 48, 200, 42, Ink);
                Text("CHECKPOINT!", cx, 68, 20, Gold, true);
            }
            if (t < .68f && (last == Cue.Bonk || last == Cue.Splat || last == Cue.Splash))
            {
                Vector2 p = new Vector2(cx + 99, cy - 45 - t * 90);
                GUIUtility.RotateAroundPivot(-12 + Mathf.Sin(24 * t) * 5, p);
                float zoom = (.92f + .28f * Mathf.Sin(Mathf.Min(1, t * 6) * Mathf.PI)) * Mathf.Clamp01((.68f - t) * 7);
                GUIUtility.ScaleAroundPivot(Vector2.one * zoom, p);
                GUI.DrawTexture(new Rect(p.x - 184, p.y - 116, 368, 232), burst);
                string word = last == Cue.Bonk ? "BONK!" : last == Cue.Splat ? "SPLAT!" : "PLOP!";
                Text(word, p.x, p.y + 3, 42, Cream, true);
                Text(word, p.x, p.y, 42, Ink, true);
            }
        }
        GUI.matrix = previous;
    }
}
