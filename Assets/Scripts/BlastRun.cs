using UnityEngine;
using UnityEngine.InputSystem;

// The cat stays at the origin. Move the road by the distance travelled,
// and move the blast by the difference between the two speeds.
[RequireComponent(typeof(Camera))]
public sealed class BlastRun : MonoBehaviour
{
    public Transform cat;
    public BlastRoad road;
    [Header("Cat")]
    [Tooltip("스페이스를 한 번 누를 때 더해지는 속도")]
    [Range(.3f, 3)] public float tapBoost = 1.18f;
    [Tooltip("클수록 빠르게 감속")]
    [Range(.5f, 4)] public float drag = 1.65f;
    [Range(3, 12)] public float topSpeed = 7;
    [Tooltip("달릴 때 다리 회전 속도 배율")]
    [Range(.4f, 2)] public float legTempo = 1;
    [Tooltip("폭발이 이 거리 안에 들어오면 눈을 좁히고, 절반 거리에서 집중 표정이 됩니다 (m)")]
    [Range(.5f, 5f)] public float focusDistance = 2.5f;
    [Header("Explosion")]
    [Range(2, 12)] public float startingLead = 5;
    [Range(.5f, 5)] public float blastSpeed = 1.65f;
    [Tooltip("30, 60, 90, 120, 180, 240, 300초의 폭발 속도 (m/s)")]
    public float[] waveSpeeds = { 2.5f, 3.5f, 4.5f, 6, 8, 10, 12 };
    [Range(0, 1)] public float volume = .6f;

    [Header("Level up")]
    [Tooltip("레벨별 필요 경험치. 마지막 값은 이후에도 반복됩니다.")]
    public int[] xpCosts = { 800, 1000, 1200, 1500, 1800, 2100, 2400, 2700, 3000 };
    [Min(1)] public float xpPerSecond = 100;
    [Min(0)] public int pointsPerTap = 20;
    public BlastItemSettings itemSettings = new();

    public enum State { Ready, Running, Choosing, Countdown, Caught }
    public State Mode { get; private set; }
    const string RecordKey = "BlastRun.Best";
    float distance, roadOffset, lead, elapsed, impact, pulse, runSpeed;
    int taps, best, manualPoints;
    bool record;

    public BlastLevel Progress { get; private set; }
    public BlastItems Items { get; private set; }
    public int Level => Progress.Number;
    public float Speed => runSpeed + Items.MissileSpeed;
    public float SpeedLimit => topSpeed * Items.LimitFactor;
    public float Gap => lead;
    public int Score => Mathf.FloorToInt(elapsed * 100 + distance * 10) + manualPoints;
    public float WaveSpeed => BaseWaveSpeed(elapsed) * Items.WaveFactor;
    public float Countdown { get; private set; }
    public string Notice { get; private set; }
    public float NoticeLeft { get; private set; }
    public int Hover { get; private set; } = -1;

    // The clock only advances during active play. XP boosts never skip difficulty tiers.
    public float BaseWaveSpeed(float seconds)
    {
        float start = 0, speed = blastSpeed;
        for (int i = 0; i < waveSpeeds.Length; i++)
        {
            float interval = i < 4 ? 30 : 60;
            if (seconds <= start + interval)
                return Mathf.Lerp(speed, waveSpeeds[i], (seconds - start) / interval);
            speed = waveSpeeds[i];
            start += interval;
        }
        return speed;
    }

    InputAction space;
    BlastRunner runner;
    readonly BlastHUD hud = new();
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
        ResetGrowth();
        best = PlayerPrefs.GetInt(RecordKey, 0);
        lead = startingLead;
        space = new InputAction("Sprint", InputActionType.Button, "<Keyboard>/space");
        space.performed += Press;
        rumble = gameObject.AddComponent<AudioSource>();
        effects = gameObject.AddComponent<AudioSource>();
        rumble.clip = Noise("Shock front", 2, 0);
        boom = Noise("Impact", 1.1f, 4);
        step = Noise("Paw", .08f, 38);
        rumble.loop = true;
        rumble.volume = 0;
        rumble.Play();
    }

    void OnEnable() => space?.Enable();

    void OnDisable()
    {
        space?.Disable();
        taps = 0;
    }

    void Press(InputAction.CallbackContext context)
    {
        if (Mode == State.Ready || Mode == State.Running || (Mode == State.Caught && impact >= 1.15f))
            taps++;
    }

    void ResetGrowth()
    {
        Items = new BlastItems(itemSettings);
        Progress = new BlastLevel(xpCosts);
    }

    void StartRun()
    {
        ResetGrowth();
        Mode = State.Running;
        manualPoints = 0;
        runSpeed = elapsed = distance = roadOffset = impact = NoticeLeft = Countdown = 0;
        lead = startingLead;
        record = false;
        runner.Reset();
    }

    void Flash(string message)
    {
        Notice = message;
        NoticeLeft = .65f;
    }

    void ReadCard()
    {
        int choice = -1;
        var keys = Keyboard.current;
        if (keys != null)
        {
            if (keys.digit1Key.wasPressedThisFrame || keys.numpad1Key.wasPressedThisFrame) choice = 0;
            if (keys.digit2Key.wasPressedThisFrame || keys.numpad2Key.wasPressedThisFrame) choice = 1;
            if (keys.digit3Key.wasPressedThisFrame || keys.numpad3Key.wasPressedThisFrame) choice = 2;
        }
        var mouse = Mouse.current;
        Hover = mouse == null ? -1 : BlastHUD.CardAt(mouse.position.ReadValue(), Progress.ChoiceCount);
        if (mouse != null && mouse.leftButton.wasPressedThisFrame) choice = Hover;
        if (choice < 0 || choice >= Progress.ChoiceCount) return;
        Items.Take(Progress.choices[choice]);
        Mode = State.Countdown;
        Countdown = 3;
        Hover = -1;
    }

    float Move(float dt)
    {
        // Upgrading a charged item can lower its goal below the stored count.
        // Resolve that on the first live frame, never during the countdown.
        float dash = Items.Charge(0);
        for (int i = 0; i < taps; i++)
        {
            int count = Items.Inputs(Random.value);
            float danger = 1 - Mathf.Clamp01(lead / startingLead);
            runSpeed = Mathf.Min(SpeedLimit, runSpeed + count * tapBoost * Items.Boost(danger));
            dash += Items.Charge(count);
        }
        manualPoints += taps * pointsPerTap;
        taps = 0;
        if (dash > 0) Flash($"생선 미사일   +{dash:0.#} m");

        return Items.Advance(dt, SpeedLimit, drag * Items.DragFactor, ref runSpeed);
    }

    void Tick(float dt)
    {
        NoticeLeft = Mathf.Max(0, NoticeLeft - dt);
        float travel = Move(dt);
        distance += travel;
        lead = Mathf.Clamp(lead + travel - WaveSpeed * dt, 0, startingLead * 1.45f);
        elapsed += dt;
        if (lead <= 0)
        {
            float rescue = Items.Rescue();
            if (rescue <= 0)
            {
                Caught();
                return;
            }
            lead = rescue;
            distance += rescue;
            Flash($"방호복 사용   +{rescue:0.#} m");
        }
        if (Progress.Earn(dt * xpPerSecond * Items.XPFactor, Items))
        {
            Mode = State.Choosing;
            rumble.volume = 0;
        }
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
        if (Mode == State.Choosing)
        {
            ReadCard();
            return;
        }
        float dt = Time.deltaTime;
        if (taps > 0)
        {
            if (Mode != State.Running) StartRun();
            pulse = 1;
            effects.PlayOneShot(step, volume * .75f);
        }

        float shownSpeed = Speed;
        if (Mode == State.Countdown)
        {
            // Only scenery and pose advance. Preserve the exact gap, momentum and item timers.
            shownSpeed = Mathf.Max(3, Speed);
            roadOffset += shownSpeed * Mathf.Min(Countdown, dt);
            Countdown = Mathf.Max(0, Countdown - dt);
            if (Countdown == 0)
            {
                Mode = State.Running;
                Flash("GO!");
            }
        }
        else if (Mode == State.Running)
        {
            Tick(dt);
            shownSpeed = Speed;
        }
        if (Mode == State.Caught) impact += dt;
        pulse = Mathf.MoveTowards(pulse, 0, dt * 7);
        float danger = 1 - Mathf.Clamp01(lead / startingLead);
        rumble.volume = volume * (Mode == State.Running ? .19f + .6f * danger : 0);
        rumble.pitch = .87f + danger * .42f;
        float focus = Mode == State.Running ? Mathf.InverseLerp(focusDistance, focusDistance * .5f, lead) : 0;
        // Ease the animation and camera at very high levels, without slowing the road.
        float visualSpeed = shownSpeed <= 7 ? shownSpeed : 7 + 6 * (1 - Mathf.Exp(-(shownSpeed - 7) / 6));
        runner.Animate(dt, visualSpeed, legTempo, impact, focus);
        road.Draw(distance + roadOffset, lead / startingLead, impact, shownSpeed);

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

    void OnGUI()
    {
        if (Event.current.type == EventType.Repaint)
            hud.Draw(this, best, elapsed, impact, record, pulse);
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
        space?.Dispose();
        hud.Dispose();
        if (rumble) Destroy(rumble.clip);
        Destroy(boom);
        Destroy(step);
    }
}
