using UnityEngine;
using UnityEngine.InputSystem;

// The cat stays at the origin. Move the road by the distance travelled,
// and move the blast by the difference between the two speeds.
[RequireComponent(typeof(Camera))]
public sealed class BlastRunDK : MonoBehaviour
{
    public Transform cat;
    public BlastRoad road;
    [Header("Wave pacing")]
    [Min(3)] public float waveSeconds = 10;
    [Range(0, 2)] public float reliefSeconds = 2;
    [Range(0, 1)] public float waveStartMultiplier = .7f;
    [Min(1)] public float initialTaps = 2;
    [Min(.1f)] public float tapsPerWave = 1;
    [Min(.1f)] public float startingLead = 1;
    [Min(.5f)] public float maxLead = 3;
    [Range(.4f, 2)] public float legTempo = 1;
    [Range(0, 1)] public float volume = .6f;

    enum State { Ready, Running, Caught }
    State Mode;
    const string RecordKey = "BlastRunDK.BestCentiseconds";
    int taps, best;
    bool record;
    float elapsed, impact, pulse, distance, lead, tapRate;
    int Score => Mathf.FloorToInt(elapsed * 100);
    int Wave => 1 + Mathf.FloorToInt(elapsed / waveSeconds);
    float Phase => elapsed - (Wave - 1) * waveSeconds;
    static readonly float[] waveSpeeds = { 3, 4.5f, 6, 8, 10, 13, 16, 20, 25, 30 };
    static float TargetPace(int wave) => wave <= waveSpeeds.Length
        ? waveSpeeds[wave - 1]
        : waveSpeeds[waveSpeeds.Length - 1] + 5f * (wave - waveSpeeds.Length);

    // Ease both values so the cat's speed per tap stays continuous at wave boundaries.
    float Transition => Mathf.SmoothStep(0, 1, Phase / 2f);
    float Required => initialTaps + (Wave == 1 ? 0 : Wave - 2 + Transition) * tapsPerWave;
    float Pace => Wave == 1 ? TargetPace(1) :
        Mathf.Lerp(TargetPace(Wave - 1), TargetPace(Wave), Transition);
    float Pressure(float phase) => reliefSeconds <= 0 ? 1 :
        Mathf.SmoothStep(waveStartMultiplier, 1, Mathf.Clamp01(phase / reliefSeconds));
    float Speed => Pace * tapRate / Required;

    InputAction sprintD, sprintK;
    BlastRunner runner;
    AudioSource rumble, effects;
    AudioClip boom, step;
    Camera view;

    void Awake()
    {
        view = GetComponent<Camera>();
        if (!cat || !road)
        {
            Debug.LogError("Blast Run needs the scene cat and Route 09 references.", this);
            enabled = false;
            return;
        }
        runner = new BlastRunner(cat);
        best = PlayerPrefs.GetInt(RecordKey, 0);
        lead = Mathf.Min(startingLead, maxLead);
        // Separate actions allow overlapping presses to count independently.
        sprintD = new InputAction("SprintD", InputActionType.Button, "<Keyboard>/d");
        sprintK = new InputAction("SprintK", InputActionType.Button, "<Keyboard>/k");
        sprintD.performed += Press;
        sprintK.performed += Press;
        rumble = gameObject.AddComponent<AudioSource>();
        effects = gameObject.AddComponent<AudioSource>();
        rumble.clip = Noise("Shock front", 2, 0);
        boom = Noise("Impact", 1.1f, 4);
        step = Noise("Paw", .08f, 38);
        rumble.loop = true;
        rumble.volume = 0;
        rumble.Play();
    }

    void OnEnable()
    {
        sprintD?.Enable();
        sprintK?.Enable();
    }

    void OnDisable()
    {
        sprintD?.Disable();
        sprintK?.Disable();
        taps = 0;
    }

    void Press(InputAction.CallbackContext context)
    {
        if (Mode == State.Ready || Mode == State.Running || (Mode == State.Caught && impact >= .65f))
            taps++;
    }

    void StartRun()
    {
        Mode = State.Running;
        elapsed = impact = distance = tapRate = 0;
        lead = Mathf.Min(startingLead, maxLead);
        record = false;
        runner.Reset();
    }

    void Tick(float dt)
    {
        // Each tap adds one unit of area under the rate curve, independent of FPS.
        const float decay = 2.4f;
        tapRate += taps * decay;
        taps = 0;
        float nextRate = tapRate * Mathf.Exp(-decay * dt);
        float effort = (tapRate - nextRate) / decay;
        tapRate = nextRate;
        // Measure the gap in seconds at full wave pace, not absolute metres.
        lead = Mathf.Clamp(lead + effort / Required - Pressure(Phase + dt * .5f) * dt, 0, maxLead);
        distance = Mathf.Repeat(distance + Pace * effort / Required, BlastRoad.TileLength * 7);
        elapsed += dt;
        if (lead <= 0) Caught();
    }

    void Caught()
    {
        Mode = State.Caught;
        effects.PlayOneShot(boom, volume);
        record = Score > best;
        if (record)
        {
            best = Score;
            PlayerPrefs.SetInt(RecordKey, Score);
            PlayerPrefs.Save();
        }
    }

    void Update()
    {
        float dt = Time.deltaTime;
        if (taps > 0)
        {
            if (Mode != State.Running) StartRun();
            pulse = 1;
            effects.PlayOneShot(step, volume * .75f);
        }

        if (Mode == State.Running) Tick(dt);
        if (Mode == State.Caught) impact += dt;
        pulse = Mathf.MoveTowards(pulse, 0, dt * 7);
        float danger = 1 - lead / maxLead;
        rumble.volume = volume * (Mode == State.Running ? .19f + .6f * danger : 0);
        rumble.pitch = .87f + danger * .42f;
        float focus = Mode == State.Running ? Mathf.InverseLerp(.6f, .85f, danger) : 0;
        float visualSpeed = Mathf.Min(15, 3 * Mathf.Log(1 + Speed * .65f));
        runner.Animate(dt, visualSpeed, legTempo, impact, focus);
        road.Draw(distance, 1.45f * lead / maxLead, impact, Speed);

        // Keep the head and the oncoming front in shot on narrow Game views too.
        float pullBack = Mathf.Max(1, 1.55f / view.aspect);
        var look = Quaternion.Euler(10, 132, 0);
        var aim = new Vector3(0, .445f, -.38f);
        float arc = Mathf.Clamp01(impact);
        aim += Vector3.up * (2.48f * arc * (1 - arc));
        aim += Vector3.forward * (.48f * arc);
        float shake = danger * .017f + .09f * Mathf.Exp(-impact * 6) * (impact > 0 ? 1 : 0);
        if (impact > 0) shake *= Mathf.Clamp01(1 - impact);
        aim += new Vector3(Mathf.Sin(Time.time * 67), Mathf.Sin(Time.time * 92), 0) * shake;
        transform.SetPositionAndRotation(aim - look * Vector3.forward * ((3.12f + .055f * visualSpeed) * pullBack), look);
    }

    static readonly Color Ink = new Color32(31, 26, 49, 255);
    static readonly Color Cream = new Color32(255, 247, 214, 255);
    static readonly Color Gold = new Color32(255, 208, 54, 255);
    static readonly Color Red = new Color32(255, 92, 64, 255);
    static readonly Color Mint = new Color32(104, 237, 197, 255);
    static readonly Color Dim = new Color32(75, 66, 97, 255);
    static float Scale => Mathf.Max(.01f, Mathf.Min(Screen.width / 1060f, Screen.height / 640f));
    GUIStyle label;
    Font korean;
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
        Text(x-137,top,117,37,21,"D / K",Ink);
        Text(x-19,y,164,59,23,action,Ink);
    }

    void OnGUI()
    {
        if (Event.current.type != EventType.Repaint) return;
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
        float width = 2 * cx;
        Fill(24,24,224,78,Ink);
        Text(24,26,224,42,30,$"{Score / 100f:0.00} s",Cream);
        Text(24,66,224,30,17,$"BEST   {best / 100f:0.00} s",Gold);
        if (Mode == State.Ready)
        {
            Text(cx-200,28,400,58,38,"BLAST RUN",Gold);
            Prompt(cx,h-100,"연타로 달리기",0);
        }
        else if (Mode == State.Running)
        {
            bool relief = Phase < reliefSeconds;
            Fill(width-248,24,224,78,Ink);
            Text(width-248,26,224,40,26,$"{Speed:0.0} m/s",Cream);
            Text(width-248,65,224,30,17,$"폭발   {Pace * Pressure(Phase):0.0} m/s",Red);
            Fill(cx-125,24,250,64,Ink);
            Text(cx-125,24,250,48,Phase < .65f ? 32 : 24,$"WAVE  {Wave}",relief ? Mint : Gold);
            Fill(cx-111,72,222,6,Dim);
            Fill(cx-111,72,222*Phase/waveSeconds,6,Gold);
            Fill(cx-160,h-74,320,50,Ink);
            Text(cx-160,h-74,320,32,17,$"추격 여유   {lead:0.00}초",Cream);
            Fill(cx-145,h-40,290,7,Dim);
            Fill(cx-145,h-40,290*lead/maxLead,7,lead < .6f ? Red : Color.Lerp(Mint,Cream,pulse));
        }
        else if (impact >= .65f)
        {
            Fill(cx-180,h*.5f-74,360,148,Ink);
            Text(cx-180,h*.5f-68,360,48,26,record ? "NEW BEST" : "CAUGHT",Gold);
            Text(cx-180,h*.5f-23,360,54,40,$"{Score/100f:0.00} s",Cream);
            Text(cx-180,h*.5f+32,360,32,18,$"WAVE  {Wave}",Mint);
            Prompt(cx,h-100,"다시 달리기",0);
        }
        GUI.matrix = matrix;
        GUI.color = color;
    }

    static AudioClip Noise(string name, float seconds, float decay)
    {
        const int rate = 24000;
        var rng = new System.Random(371);
        var samples = new float[(int)(seconds * rate)];
        float low = 0;
        for (int i = 0; i < samples.Length; ++i)
        {
            float t = i / (float)rate;
            low = Mathf.Lerp(low, 2 * (float)rng.NextDouble() - 1, decay == 38 ? .24f : .052f);
            float envelope = Mathf.Exp(-t * decay) * Mathf.Clamp01(i / 80f) * Mathf.Clamp01((samples.Length - i) / 120f);
            samples[i] = Mathf.Clamp(2.1f * low + (decay > 0 ? .4f * Mathf.Sin(t * 390) : 0), -1, 1) * envelope;
        }
        var clip = AudioClip.Create(name, samples.Length, 1, rate, false);
        clip.SetData(samples, 0);
        return clip;
    }

    void OnDestroy()
    {
        sprintD?.Dispose();
        sprintK?.Dispose();
        if (korean) Destroy(korean);
        if (rumble) Destroy(rumble.clip);
        Destroy(boom);
        Destroy(step);
    }
}
