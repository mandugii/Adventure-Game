using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

[RequireComponent(typeof(SiegeEffects), typeof(SiegeHud))]
public sealed class CoreSiege : MonoBehaviour
{
    public Camera view;
    public Transform cursor, fortress, reactor, shield;
    public Transform[] launchers;

    public sealed class Missile
    {
        public Vector2 position, heading;
        public float speed, age;
        public bool friendly, selected;
    }

    readonly List<Missile> missiles = new();
    public IReadOnlyList<Missile> Missiles => missiles;
    public int PlayerHP { get; private set; }
    public int BossHP { get; private set; }
    public int Stored { get; private set; }
    public int Selected { get; private set; }
    public bool Dragging { get; private set; }
    public Rect Selection { get; private set; }
    public bool Paused { get; private set; }
    public bool Finished => BossHP <= 0 || PlayerHP <= 0;
    public bool Protected => grace > 0;
    public Vector2 Pointer { get; private set; }
    public Vector2 Center => XZ(cursor.position);
    public Vector2 Base => XZ(fortress.position);
    public float Clock { get; private set; }
    public float Warning => Mathf.Clamp01(1 - salvoTimer / .54f);
    public int NextLauncher => fired % launchers.Length;
    public float LastBlock { get; private set; }
    public float LastHit { get; private set; }

    SiegeEffects effects;
    Vector2[] silhouette;
    public static readonly Vector2[] Armour = { new Vector2(0, 1.43f), new Vector2(-2.84f, 1.36f),
        new Vector2(-3.17f, .8f), new Vector2(-3.17f, -1.28f),
        new Vector2(3.17f, -1.28f), new Vector2(3.17f, .8f), new Vector2(2.84f, 1.36f) };
    Vector2 dragStart, rebound;
    Vector3 cameraHome;
    float grace, salvoTimer, bounceTimer, kick;
    int fired;
    bool sync, shieldContact;
    const float BounceDuration = .25f;
    static Vector2 XZ(Vector3 p) => new(p.x, p.z);
    static Vector3 World(Vector2 p, float y) => new(p.x, y, p.y);

    void Awake()
    {
        cameraHome = view.transform.position;
        effects = GetComponent<SiegeEffects>();
        silhouette = CursorShape.Offsets(cursor);
        Restart();
    }

    void Restart()
    {
        missiles.Clear();
        PlayerHP = BossHP = 100;
        Stored = Selected = fired = 0;
        grace = Clock = bounceTimer = kick = 0;
        LastBlock = LastHit = -10;
        salvoTimer = 1.25f;
        Paused = Dragging = shieldContact = false;
        cursor.gameObject.SetActive(true);
        shield.gameObject.SetActive(false);
        fortress.gameObject.SetActive(true);
        view.transform.position = cameraHome;
        cursor.position = new Vector3(0, cursor.position.y, -2.7f);
        effects.Clear();
        CaptureMouse(true);
    }

    void CaptureMouse(bool capture)
    {
        Cursor.lockState = capture ? CursorLockMode.Confined : CursorLockMode.None;
        Cursor.visible = !capture;
        sync = true;
        Dragging = false;
    }

    void OnApplicationFocus(bool focused) => CaptureMouse(focused && !Paused && !Finished);
    void OnDisable() => CaptureMouse(false);

    void Update()
    {
        var keys = Keyboard.current;
        var mouse = Mouse.current;
        if (keys != null && keys.f4Key.wasPressedThisFrame)
        {
            SceneManager.LoadScene("WildSurvival");
            return;
        }
        if (keys != null && keys.f3Key.wasPressedThisFrame)
        {
            SceneManager.LoadScene("TimberGrove");
            return;
        }
        if (keys != null && keys.f1Key.wasPressedThisFrame)
        {
            SceneManager.LoadScene("CursorClash");
            return;
        }
        if (keys != null && keys.rKey.wasPressedThisFrame)
        {
            Restart();
            return;
        }
        if (!Finished && keys != null && keys.escapeKey.wasPressedThisFrame)
        {
            Paused = !Paused;
            CaptureMouse(!Paused);
            return;
        }
        if (Paused || !Application.isFocused || mouse == null) return;

        float dt = Mathf.Min(Time.unscaledDeltaTime, .08f);
        Clock += dt;
        view.orthographicSize = Mathf.Max(6.3f, 9.8f / view.aspect);
        if (!Finished)
        {
            Rect screen = view.pixelRect;
            Pointer = (mouse.position.ReadValue() - screen.center) * (2 * view.orthographicSize / Mathf.Max(1, screen.height));
            Vector2 previous = Center;
            MoveCursor(dt);
            if (sync) previous = Center;
            sync = false;
            HandleSelection(mouse, keys);
            UpdateFortress(dt);
            UpdateMissiles(previous, dt);
            if (Finished) EndRound();
        }

        kick = Mathf.MoveTowards(kick, 0, dt * .95f);
        view.transform.position = cameraHome + new Vector3(Mathf.Sin(Clock * 125), 0, Mathf.Cos(Clock * 167)) * kick;
        effects.Draw(this, dt);
    }

    void MoveCursor(float dt)
    {
        float h = view.orthographicSize, w = h * view.aspect;
        Vector2 target = Pointer - silhouette[0];
        target.x = Mathf.Clamp(target.x, -w + .7f, w - .7f);
        target.y = Mathf.Clamp(target.y, -h + 1.5f, h - 1.36f);
        Vector2 start = Center;
        Vector2 motion = target - start;
        if (bounceTimer > 0)
        {
            bounceTimer = Mathf.Max(0, bounceTimer - dt);
            float t = bounceTimer / BounceDuration;
            motion = rebound * (dt * t) + motion * (1 - Mathf.Exp(-dt * 13 * (1 - t) * (1 - t)));
        }

        Vector2 next = start + motion;
        if (CursorShape.Sweep(silhouette, Armour, start - Base, motion, out float contact))
        {
            Vector2 approach = motion.normalized;
            next = start + motion * contact - approach * .025f;
            if (!shieldContact && bounceTimer <= 0)
            {
                shieldContact = true;
                bounceTimer = BounceDuration;
                rebound = -approach * 22;
                LastBlock = Clock;
                kick = .105f;
                effects.Emit(CursorShape.Contact(silhouette, Armour, next, Base), SiegeEffects.Cue.Block);
            }
        }
        else if (bounceTimer <= 0) shieldContact = false;

        cursor.position = World(next, cursor.position.y);
        shield.gameObject.SetActive(Clock - LastBlock < .19f);
        grace = Mathf.Max(0, grace - dt);
    }

    void HandleSelection(Mouse mouse, Keyboard keys)
    {
        if (mouse.leftButton.wasPressedThisFrame)
        {
            dragStart = Pointer;
            Dragging = true;
        }
        if (Dragging)
        {
            Vector2 low = Vector2.Min(dragStart, Pointer), high = Vector2.Max(dragStart, Pointer);
            Selection = Rect.MinMaxRect(low.x, low.y, high.x, high.y);
            foreach (var missile in missiles)
                missile.selected = !missile.friendly && Selection.Contains(missile.position);
            if (!mouse.leftButton.isPressed) Dragging = false;
        }

        if (keys == null || !(keys.leftCtrlKey.isPressed || keys.rightCtrlKey.isPressed)) return;
        if (keys.xKey.wasPressedThisFrame)
        {
            // Each hostile rocket is identical. One stored charge represents one cut rocket.
            int before = Stored;
            for (int i = missiles.Count - 1; i >= 0; i--)
            {
                var m = missiles[i];
                if (m.friendly || !m.selected) continue;
                effects.Emit(m.position, SiegeEffects.Cue.Cut);
                Stored++;
                missiles.RemoveAt(i);
            }
            if (Stored > before) Dragging = false;
        }
        if (keys.vKey.wasPressedThisFrame && Stored > 0)
        {
            Vector2 origin = Center + silhouette[0];
            for (int i = 0; i < Stored; i++)
            {
                float spread = Stored == 1 ? 0 : Mathf.Lerp(-.8f, .8f, i / (Stored - 1f));
                Vector2 aim = (Base - origin).normalized;
                missiles.Add(new Missile { friendly = true, position = origin,
                    heading = (aim + Vector2.Perpendicular(aim) * spread).normalized, speed = 11.5f });
            }
            effects.Emit(origin, SiegeEffects.Cue.Paste);
            Stored = 0;
        }
    }

    void UpdateFortress(float dt)
    {
        reactor.Rotate(Vector3.up, dt * (BossHP <= 40 ? 85 : 36), Space.World);
        for (int i = 0; i < launchers.Length; i++)
        {
            var gun = launchers[i];
            Vector2 aim = Center - XZ(gun.position);
            gun.rotation = Quaternion.Euler(0, Mathf.Atan2(aim.x, aim.y) * Mathf.Rad2Deg, 0);
        }
        salvoTimer -= dt;
        if (salvoTimer > 0) return;
        Transform launcher = launchers[NextLauncher];
        Vector2 dir = XZ(launcher.forward);
        Vector2 spawn = XZ(launcher.position) + dir * .97f;
        missiles.Add(new Missile { position = spawn, heading = dir, speed = 2.1f });
        fired++;
        salvoTimer = BossHP > 60 ? 2.05f : BossHP > 30 ? 1.65f : 1.28f;
        effects.Emit(spawn, SiegeEffects.Cue.Launch);
    }

    void UpdateMissiles(Vector2 previous, float dt)
    {
        Selected = 0;
        for (int i = missiles.Count - 1; i >= 0; i--)
        {
            Missile m = missiles[i];
            Vector2 goal = m.friendly ? Base : Center;
            Vector2 direction = (goal - m.position).normalized;
            float angle = Vector2.SignedAngle(m.heading, direction);
            // Tighten the turning circle near the cursor to avoid a permanent orbit.
            float turn = (m.friendly ? 375 : Mathf.Lerp(720, 225, Vector2.Distance(goal, m.position) / 2.5f)) * dt;
            m.heading = Quaternion.Euler(0, 0, Mathf.Clamp(angle, -turn, turn)) * m.heading;
            if (!m.friendly) m.speed = Mathf.MoveTowards(m.speed, 4.15f, .8f * dt);
            Vector2 step = m.heading * (m.speed * dt);
            Vector2 start = m.position;
            m.position += step;

            if (m.friendly)
            {
                if ((m.position - Base).sqrMagnitude > .88f) continue;
                missiles.RemoveAt(i);
                BossHP = Mathf.Max(0, BossHP - 10);
                LastHit = Clock;
                kick = .16f;
                effects.Emit(m.position, SiegeEffects.Cue.Explode);
            }
            else
            {
                // Sweep relative motion so even a one-frame swipe through a rocket is a hit.
                Vector2 relative = start - previous;
                Vector2 delta = step - (Center - previous);
                float u = Mathf.Clamp01(-Vector2.Dot(relative, delta) / Mathf.Max(.000001f, delta.sqrMagnitude));
                if ((relative + u * delta).sqrMagnitude > .54f * .54f)
                {
                    if (m.selected) Selected++;
                    continue;
                }
                missiles.RemoveAt(i);
                if (grace > 0) continue;
                PlayerHP = Mathf.Max(0, PlayerHP - 15);
                grace = .85f;
                kick = .18f;
                effects.Emit(m.position, SiegeEffects.Cue.Damage);
            }
            if (Finished) break;
        }
    }

    void EndRound()
    {
        missiles.Clear();
        Selected = 0;
        CaptureMouse(false);
        fortress.gameObject.SetActive(BossHP > 0);
        cursor.gameObject.SetActive(PlayerHP > 0);
        kick = .42f;
        effects.Emit(BossHP == 0 ? Base : Center, SiegeEffects.Cue.Finale);
    }
}
