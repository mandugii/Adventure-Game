using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.Serialization;

[RequireComponent(typeof(ClashEffects), typeof(ClashHud))]
public sealed class CursorClash : MonoBehaviour
{
    public Transform player;
    [FormerlySerializedAs("dummy")] public Transform opponent;
    public Camera arenaCamera;
    public ClashOpponent Cpu { get; } = new();
    public int PlayerHealth { get; private set; }
    public int CpuHealth { get; private set; }
    public bool PlayerScored { get; private set; }
    public int Damage { get; private set; }
    public float PlayerSpeed { get; private set; }
    public float CpuSpeed { get; private set; }
    public float HitAge { get; private set; }
    public Vector3 Contact { get; private set; }
    public bool Paused { get; private set; }
    public bool Knockout => PlayerHealth == 0 || CpuHealth == 0;
    public bool Impact => HitAge < duration;
    public float Strength { get; private set; }

    Vector2[] playerPoints, cpuPoints;
    ClashEffects effects;
    Vector3 home, playerStart, cpuStart;
    float duration, previousScale;
    bool touching, syncPointer;
    int screenWidth, screenHeight;

    float HalfHeight => Mathf.Max(6.3f, 10f / arenaCamera.aspect);
    Rect Court
    {
        get
        {
            float h = HalfHeight, w = h * arenaCamera.aspect;
            return Rect.MinMaxRect(home.x - w + 1, home.z - h + 1.12f,
                home.x + w - 1, home.z + h - 1.98f);
        }
    }
    static Vector2 XZ(Vector3 v) => new(v.x, v.z);
    static Vector3 World(Vector2 p, float y) => new(p.x, y, p.y);

    void Awake()
    {
        home = arenaCamera.transform.position;
        playerPoints = CursorShape.Offsets(player);
        cpuPoints = CursorShape.Offsets(opponent);
        playerStart = player.position;
        cpuStart = opponent.position;
        effects = GetComponent<ClashEffects>();
        previousScale = Time.timeScale;
        ResetRound();
    }

    void SetMouse(bool capture)
    {
        Cursor.lockState = capture ? CursorLockMode.Confined : CursorLockMode.None;
        Cursor.visible = !capture;
        syncPointer = true;
    }

    void ResetRound()
    {
        Paused = false;
        PlayerHealth = CpuHealth = 100;
        player.position = playerStart;
        opponent.position = cpuStart;
        Cpu.Reset();
        touching = false;
        Damage = 0;
        PlayerSpeed = CpuSpeed = 0;
        HitAge = 100;
        duration = 0;
        Time.timeScale = previousScale;
        SetMouse(true);
        effects.ResetEffects();
        FrameCamera();
    }

    void OnDisable()
    {
        Time.timeScale = previousScale;
        SetMouse(false);
    }

    void OnApplicationFocus(bool focused)
    {
        SetMouse(focused && !Paused && !Knockout);
    }

    void Update()
    {
        var kb = Keyboard.current;
        var mouse = Mouse.current;
        if (kb != null && kb.f4Key.wasPressedThisFrame)
        {
            SceneManager.LoadScene("WildSurvival");
            return;
        }
        if (kb != null && kb.f3Key.wasPressedThisFrame)
        {
            SceneManager.LoadScene("TimberGrove");
            return;
        }
        if (kb != null && kb.f2Key.wasPressedThisFrame)
        {
            SceneManager.LoadScene("CoreSiege");
            return;
        }
        if (kb != null && kb.rKey.wasPressedThisFrame)
        {
            ResetRound();
            return;
        }
        if (!Knockout && kb != null && kb.escapeKey.wasPressedThisFrame)
        {
            Paused = !Paused;
            SetMouse(!Paused);
            Time.timeScale = Paused ? 0 : previousScale;
        }
        if (Paused)
        {
            if (mouse != null && mouse.leftButton.wasPressedThisFrame)
            {
                Paused = false;
                SetMouse(true);
                Time.timeScale = previousScale;
            }
            return;
        }

        float dt = Time.unscaledDeltaTime;
        bool recovering = Impact;
        HitAge += dt;
        if (recovering)
        {
            // Never turn the post-zoom cursor catch-up into a second attack.
            syncPointer = true;
            float recovery = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(duration * .55f, duration, HitAge));
            Time.timeScale = previousScale * Mathf.Lerp(.16f, 1, recovery);
            if (Knockout && !Impact) SetMouse(false);
        }
        if (mouse != null && !Knockout && Application.isFocused)
        {
            Vector2 target = PointerPosition(mouse.position.ReadValue());
            if (!Impact) Track(target, dt);
            else if (HitAge > .065f)
            {
                float blend = 1 - Mathf.Exp(-Time.deltaTime * 25);
                player.position = World(Vector2.Lerp(XZ(player.position), target, blend), player.position.y);
            }
        }
        FrameCamera();
        effects.Animate(this);
    }

    Vector2 PointerPosition(Vector2 pixel)
    {
        // Map the OS cursor to the resting arena, independent of shake and cinematic zoom.
        Rect rect = arenaCamera.pixelRect;
        Vector2 p = (pixel - rect.center) * (2 * HalfHeight / Mathf.Max(1, rect.height));
        return ClashOpponent.Clamp(XZ(home) + p - playerPoints[0], Court);
    }

    void Track(Vector2 target, float dt)
    {
        Vector2 from = XZ(player.position), enemy = XZ(opponent.position);
        bool reset = syncPointer || screenWidth != Screen.width || screenHeight != Screen.height || dt > .18f || dt <= 0;
        bool resized = screenWidth != Screen.width || screenHeight != Screen.height;
        screenWidth = Screen.width;
        screenHeight = Screen.height;
        syncPointer = false;
        if (reset)
        {
            if (resized) Cpu.Reset();
            enemy = ClashOpponent.Clamp(enemy, Court);
            opponent.position = World(enemy, opponent.position.y);
            player.position = World(target, player.position.y);
            touching = CursorShape.Sweep(playerPoints, cpuPoints, target - enemy, Vector2.zero, out _);
            PlayerSpeed = CpuSpeed = 0;
            effects.ClearTrail();
            return;
        }

        Vector2 nextEnemy = Cpu.Step(enemy, from, Court, dt);
        Vector2 motion = target - from, cpuMotion = nextEnemy - enemy;
        // Both speeds use the same unscaled interval, before clipping either path at contact.
        PlayerSpeed = motion.magnitude / dt;
        CpuSpeed = cpuMotion.magnitude / dt;
        if (!touching && CursorShape.Sweep(playerPoints, cpuPoints, from - enemy,
                motion - cpuMotion, out float t) && !Mathf.Approximately(PlayerSpeed, CpuSpeed))
        {
            target = from + motion * t;
            nextEnemy = enemy + cpuMotion * t;
            Vector2 point = CursorShape.Contact(playerPoints, cpuPoints, target, nextEnemy);
            Contact = World(point, player.position.y + .65f);
            Cpu.Retreat(nextEnemy, target, Court);
            Strike(PlayerSpeed > CpuSpeed);
        }
        player.position = World(target, player.position.y);
        opponent.position = World(nextEnemy, opponent.position.y);
        touching = CursorShape.Sweep(playerPoints, cpuPoints, target - nextEnemy, Vector2.zero, out _);
    }

    void Strike(bool playerFaster)
    {
        PlayerScored = playerFaster;
        Strength = Mathf.Clamp01(Mathf.Max(PlayerSpeed, CpuSpeed) / 46);
        Damage = Mathf.RoundToInt(Mathf.Lerp(2, 38, Strength));
        if (playerFaster) CpuHealth = Mathf.Max(0, CpuHealth - Damage);
        else PlayerHealth = Mathf.Max(0, PlayerHealth - Damage);
        HitAge = 0;
        duration = (Knockout ? .78f : .38f) + Strength * .17f;
        Time.timeScale = previousScale * .16f;
        effects.Hit(this);
    }

    void FrameCamera()
    {
        float envelope = Impact ? Mathf.SmoothStep(0, 1, HitAge / .052f) *
            (1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.42f * duration, duration, HitAge))) : 0;
        float zoom = Mathf.Lerp(.23f, .47f, Strength) * envelope;
        arenaCamera.orthographicSize = HalfHeight * (1 - zoom);
        Vector3 focus = new(Contact.x, home.y, Contact.z);
        float shake = envelope * Mathf.Exp(-HitAge * 10) * (.09f + .23f * Strength);
        Vector3 offset = new(Mathf.Sin(HitAge * 155), 0, Mathf.Cos(HitAge * 206));
        arenaCamera.transform.position = Vector3.Lerp(home, focus, envelope * .84f) + offset * shake;
    }
}
