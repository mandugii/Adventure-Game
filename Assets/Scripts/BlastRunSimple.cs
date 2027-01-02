using UnityEngine;
using UnityEngine.InputSystem;

// The cat stays at the origin. Move the road by the distance travelled,
// and move the blast by the difference between the two speeds.
[RequireComponent(typeof(Camera))]
public sealed class BlastRunSimple : MonoBehaviour
{
    public Transform cat;
    public BlastRoad road;
    public Transform groundZero;
    public Light firelight;
    readonly MeshRenderer[] distantTiles = new MeshRenderer[3];
    MaterialPropertyBlock distantHeat;
    Mesh horizon;
    MeshRenderer horizonRenderer;
    [Header("Wave pacing")]
    [Min(3)] public float waveSeconds = 10;
    [Range(.1f, 3)] public float transitionSeconds = 2;
    [Min(1)] public float initialTaps = 2;
    [Min(.1f)] public float tapsPerWave = 1;
    [Min(.1f)] public float startingGapMeters = 6;
    [Tooltip("100초 시점에 폭발에 더해지는 속도 (m/s). 경과 시간의 제곱에 비례합니다.")]
    [Min(0)] public float extraSpeedAt100s = 10;
    [Range(.4f, 2)] public float legTempo = 1;
    [Range(0, 1)] public float volume = .6f;

    enum State { Ready, Running, Caught }
    State Mode;
    const string RecordKey = "BlastRunSimple.BestCentiseconds";
    int taps, best;
    bool record;
    float elapsed, impact, pulse, distance, lead, speed;
    int Score => Mathf.FloorToInt(elapsed * 100);
    int Wave => 1 + Mathf.FloorToInt(elapsed / waveSeconds);
    float Phase => elapsed - (Wave - 1) * waveSeconds;
    static readonly float[] waveSpeeds = { 3, 4.5f, 6, 8, 10, 13, 16, 20, 25, 30 };
    static float TargetPace(int wave) => wave <= waveSpeeds.Length
        ? waveSpeeds[wave - 1]
        : waveSpeeds[waveSpeeds.Length - 1] + 5f * (wave - waveSpeeds.Length);

    // Ease both values so the cat's speed per tap stays continuous at wave boundaries.
    float Transition => Mathf.SmoothStep(0, 1, Phase / transitionSeconds);
    float Required => initialTaps + (Wave == 1 ? 0 : Wave - 2 + Transition) * tapsPerWave;
    float Pace => Wave == 1 ? TargetPace(1) :
        Mathf.Lerp(TargetPace(Wave - 1), TargetPace(Wave), Transition);
    float Speed => speed;
    float BlastSpeed(float offset)
    {
        float time = (elapsed + offset) / 100f;
        return Pace + extraSpeedAt100s * time * time;
    }

    InputAction sprintD, sprintK;
    BlastRunner runner;
    AudioSource rumble, effects;
    AudioClip boom, step;
    Vector3 cameraOrigin;

    void Awake()
    {
        cameraOrigin = transform.position;
        if (!cat || !road || !groundZero || !firelight)
        {
            Debug.LogError("Check cat, road, ground zero and firelight references.", this);
            enabled = false;
            return;
        }
        distantHeat = new MaterialPropertyBlock();
        for (int i = 0; i < distantTiles.Length; i++)
            distantTiles[i] = Instantiate(road.tiles[0], road.tiles[0].transform.parent);
        CreateHorizon();
        runner = new BlastRunner(cat);
        best = PlayerPrefs.GetInt(RecordKey, 0);
        lead = startingGapMeters;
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
        elapsed = impact = distance = speed = 0;
        lead = startingGapMeters;
        record = false;
        runner.Reset();
    }

    void Tick(float dt)
    {
        // Apply the current wave's boost only to new taps, never to stored momentum.
        const float decay = 2.4f;
        speed += taps * decay * Pace / Required;
        taps = 0;
        float nextSpeed = speed * Mathf.Exp(-decay * dt);
        float travel = (speed - nextSpeed) / decay;
        speed = nextSpeed;
        // Only the road loops. Every metre gained remains available until the blast closes in.
        lead = Mathf.Max(0, lead + travel - BlastSpeed(dt * .5f) * dt);
        distance = Mathf.Repeat(distance + travel, BlastRoad.TileLength * 7);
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
        float danger = 1f / (1f + lead / 6f);
        rumble.volume = volume * (Mode == State.Running ? .19f + .6f * danger : 0);
        rumble.pitch = .87f + danger * .42f;
        float focus = Mode == State.Running ? Mathf.InverseLerp(1f, .3f, lead / Pace) : 0;
        float visualSpeed = Mathf.Min(15, 3 * Mathf.Log(1 + Speed * .65f));
        runner.Animate(dt, visualSpeed, legTempo, impact, focus, headYaw: 0f);
        DrawChase();

        // Preserve the camera framing authored in the scene.
        var aim = cameraOrigin;
        float arc = Mathf.Clamp01(impact);
        aim += Vector3.up * (2.48f * arc * (1 - arc));
        aim += Vector3.forward * (.48f * arc);
        float shake = danger * .017f + .09f * Mathf.Exp(-impact * 6) * (impact > 0 ? 1 : 0);
        if (Mode == State.Ready) shake = 0;
        if (impact > 0) shake *= Mathf.Clamp01(1 - impact);
        aim += new Vector3(Mathf.Sin(Time.time * 67), Mathf.Sin(Time.time * 92), 0) * shake;
        transform.position = aim;
        firelight.transform.position = new Vector3(.3f, .85f, -1.1f);
        firelight.intensity = 5f * danger * danger;
    }

    // Extend the detailed tiles to the far plane with just three flat strips.
    void CreateHorizon()
    {
        float far = -GetComponent<Camera>().farClipPlane;
        var vertices = new Vector3[12];
        var colors = new Color32[12];
        var indices = new int[18];
        void Strip(int i, float left, float right, Color32 color)
        {
            int v = i * 4;
            float y = i == 1 ? -.002f : -.04f;
            vertices[v] = new Vector3(left, y, 0);
            vertices[v+1] = new Vector3(right, y, 0);
            vertices[v+2] = new Vector3(right, y, far);
            vertices[v+3] = new Vector3(left, y, far);
            for (int j = 0; j < 4; j++) colors[v+j] = color;
            int k = i * 6;
            indices[k] = indices[k+3] = v;
            indices[k+1] = v+1;
            indices[k+2] = indices[k+4] = v+2;
            indices[k+5] = v+3;
        }
        Color32 sand = new Color32(244,162,98,255);
        Strip(0, far, -1.68f, sand);
        Strip(1, -1.68f, 1.68f, new Color32(85,80,102,255));
        Strip(2, 1.68f, -far, sand);
        horizon = new Mesh { name = "Distant highway", vertices = vertices, colors32 = colors, triangles = indices };
        horizon.RecalculateNormals();
        var obj = new GameObject("Distant highway");
        obj.transform.SetParent(road.tiles[0].transform.parent, false);
        obj.AddComponent<MeshFilter>().sharedMesh = horizon;
        horizonRenderer = obj.AddComponent<MeshRenderer>();
        horizonRenderer.sharedMaterial = road.tiles[0].sharedMaterial;
    }

    void DrawChase()
    {
        // Cancel BlastRoad's legacy display multiplier. The gap is in world metres.
        road.Draw(distance, lead / 1.42f, impact, Speed);
        groundZero.localPosition = Vector3.back * lead;

        // Continue the road behind its original three tiles, including the moving heat band.
        MeshRenderer last = road.tiles[0];
        last.GetPropertyBlock(distantHeat);
        foreach (var tile in distantTiles)
        {
            tile.transform.localPosition = last.transform.localPosition + Vector3.back * BlastRoad.TileLength;
            tile.SetPropertyBlock(distantHeat);
            last = tile;
        }
        horizonRenderer.transform.localPosition = last.transform.localPosition + Vector3.back * (BlastRoad.TileLength * .5f);
        horizonRenderer.SetPropertyBlock(distantHeat);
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
            bool transitioning = Phase < transitionSeconds;
            Fill(width-248,24,224,78,Ink);
            Text(width-248,26,224,40,26,$"{Speed:0.0} m/s",Cream);
            Text(width-248,65,224,30,17,$"폭발   {BlastSpeed(0):0.0} m/s",Red);
            Fill(24,108,224,64,Ink);
            Text(24,108,224,48,Phase < .65f ? 32 : 24,$"WAVE  {Wave}",transitioning ? Mint : Gold);
            Fill(38,156,196,6,Dim);
            Fill(38,156,196*Phase/waveSeconds,6,Gold);
            Fill(cx-160,h-74,320,50,Ink);
            Text(cx-160,h-74,320,32,17,$"폭발과의 거리   {lead:N1} m",Cream);
            Fill(cx-145,h-40,290,7,Dim);
            Fill(cx-145,h-40,290*lead/(lead+20),7,lead < .6f * Pace ? Red : Color.Lerp(Mint,Cream,pulse));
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
        if (horizonRenderer) Destroy(horizonRenderer.gameObject);
        if (horizon) Destroy(horizon);
        foreach (var tile in distantTiles)
            if (tile) Destroy(tile.gameObject);
        sprintD?.Dispose();
        sprintK?.Dispose();
        if (korean) Destroy(korean);
        if (rumble) Destroy(rumble.clip);
        Destroy(boom);
        Destroy(step);
    }
}
