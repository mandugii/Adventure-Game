using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

[RequireComponent(typeof(PierFeedback))]
public sealed class FishRun : MonoBehaviour
{
    public Transform cat, fish;
    public Camera view;
    public Transform[] starts;
    public PierTrap[] traps;

    enum State { Playing, Flying, Flat, Fell, Clear }
    State state;
    CharacterController motor;
    PawDrive paws;
    Transform playerRoot;
    CatRig rig;
    PierFeedback fx;
    MountainPass mountain;
    bool hasNextStage;
    Vector3 velocity, dodgeDirection, focus, fishHome;
    float yaw, pitch, jumpBuffer, grace, roll, cooldown, timer, elapsed, clock;
    int checkpoint, misses;
    bool paused;
    const float RollTime = .38f;
    const float NearDistance = 1.65f, DefaultDistance = 4.8f, FarDistance = 8.4f;
    float zoomTarget = DefaultDistance, zoomDistance = DefaultDistance;
    float ropeFraming;

    void Awake()
    {
        var player = new GameObject("Cat controller");
        // Camera obstruction casts must skip the cat, even when the focus lags behind a jump.
        player.layer = LayerMask.NameToLayer("Ignore Raycast");
        player.transform.SetPositionAndRotation(cat.position, cat.rotation);
        cat.SetParent(player.transform, true);
        rig = new CatRig(cat);
        playerRoot = player.transform;
        paws = GetComponent<PawDrive>();
        fx = GetComponent<PierFeedback>();
        if (paws) paws.Bind(playerRoot, cat, fx);
        else
        {
        motor = player.AddComponent<CharacterController>();
        motor.height = .82f;
        motor.radius = .27f;
        motor.center = Vector3.up * .41f;
        motor.stepOffset = .18f;
        motor.skinWidth = .025f;
        motor.minMoveDistance = 0;
        mountain = GetComponent<MountainPass>();
        if (mountain)
        {
            mountain.Bind(motor, cat, rig);
            zoomTarget = zoomDistance = 7.6f;
        }
        hasNextStage = !mountain && Application.CanStreamedLevelBeLoaded("CloudPass");
        }
        fishHome = fish.position;
        Restart();
    }

    void Restart()
    {
        checkpoint = misses = 0;
        elapsed = clock = 0;
        fish.gameObject.SetActive(true);
        foreach (var trap in traps) trap.Tick(0);
        Respawn();
    }

    void Respawn()
    {
        if (paws) paws.StopMotion();
        else motor.enabled = false;
        if (mountain) mountain.ResetAbilities();
        rig.Reset();
        playerRoot.SetPositionAndRotation(starts[checkpoint].position, Quaternion.identity);
        if (paws) paws.Begin(starts[checkpoint].position);
        else motor.enabled = true;
        state = State.Playing;
        timer = jumpBuffer = roll = cooldown = 0;
        grace = .12f;
        velocity = Vector3.zero;
        ropeFraming = 0;
        yaw = 0;
        pitch = 18;
        focus = rig.Center;
        SetPaused(false);
    }

    void SetPaused(bool value)
    {
        paused = value;
        Cursor.lockState = paused || state == State.Clear ? CursorLockMode.None : CursorLockMode.Locked;
        Cursor.visible = Cursor.lockState == CursorLockMode.None;
        Time.timeScale = paused ? 0 : 1;
    }

    void OnDisable()
    {
        if (paused) Time.timeScale = 1;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    void OnApplicationFocus(bool focused)
    {
        if (focused && !paused && state != State.Clear)
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
    }

    void Update()
    {
        var keys = Keyboard.current;
        if (keys != null && keys.rKey.wasPressedThisFrame)
        {
            if (state == State.Clear) Restart();
            else Respawn();
            return;
        }
        if (state == State.Clear)
        {
            if (hasNextStage && keys != null && keys.enterKey.wasPressedThisFrame)
                SceneManager.LoadScene("CloudPass");
            return;
        }
        if (keys != null && keys.escapeKey.wasPressedThisFrame) SetPaused(!paused);
        if (paused)
        {
            if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame) SetPaused(false);
            return;
        }

        float dt = Time.deltaTime;
        elapsed += dt;
        clock += dt;
        foreach (var trap in traps) trap.Tick(clock);
        fish.position = fishHome + Vector3.up * (.14f * Mathf.Sin(clock * 3));
        fish.rotation = Quaternion.Euler(0, clock * 72, 7 * Mathf.Sin(clock * 4));
        if (state != State.Playing)
        {
            timer += dt;
            if (state == State.Flat) rig.Squash(Mathf.SmoothStep(.55f, 1, timer / .075f));
            if (timer >= (state == State.Flying ? 1.65f : 1.1f)) Respawn();
            return;
        }

        if (Mouse.current != null)
        {
            if (Application.isFocused && Cursor.lockState != CursorLockMode.Locked)
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
            var mouse = Mouse.current.delta.ReadValue();
            yaw += mouse.x * .145f;
            pitch = Mathf.Clamp(pitch - mouse.y * .13f, 2, 68);
            float scroll = Mouse.current.scroll.ReadValue().y;
            zoomTarget = Mathf.Clamp(zoomTarget - scroll * .45f, NearDistance, mountain ? 13f : FarDistance);
        }
        if (paws)
        {
            paws.Read(keys);
            CheckCourse();
            return;
        }
        Vector3 axes = Vector3.zero;
        bool jump = false, sprint = false, dodge = false;
        if (keys != null)
        {
            axes.x = keys.dKey.ReadValue() - keys.aKey.ReadValue();
            axes.z = keys.wKey.ReadValue() - keys.sKey.ReadValue();
            jump = keys.spaceKey.wasPressedThisFrame;
            sprint = keys.leftShiftKey.isPressed;
            dodge = keys.leftCtrlKey.wasPressedThisFrame;
        }
        Vector3 input = Quaternion.Euler(0, yaw, 0) * axes.normalized;
        if (mountain)
        {
            if (mountain.Tick(dt, roll <= 0, fx, input, velocity))
            {
                if (mountain.InFlight || !mountain.Attached) velocity = Vector3.zero;
                jumpBuffer = grace = 0;
                if (!mountain.Attached && mountain.InFlight && rig.Center.y < -2.6f)
                {
                    Fail(State.Fell);
                    fx.Play(PierFeedback.Cue.Splash);
                }
                return;
            }
            if (mountain.Thin)
            {
                input = mountain.Guide(input);
                dodge = false;
            }
        }
        Move(input, jump, sprint, dodge, dt);
        CheckCourse();
    }

    void Move(Vector3 input, bool jump, bool sprint, bool dodge, float dt)
    {
        bool grounded = motor.isGrounded;
        grace = grounded ? .11f : grace - dt;
        jumpBuffer = jump ? .13f : jumpBuffer - dt;
        cooldown -= dt;
        roll = Mathf.Max(0, roll - dt);
        if (grounded && dodge && cooldown <= 0)
        {
            roll = RollTime;
            cooldown = .76f;
            dodgeDirection = input == Vector3.zero ? motor.transform.forward : input;
        }
        if (roll > 0) input = dodgeDirection;
        if (mountain && mountain.Thin)
            motor.transform.rotation = Quaternion.Euler(0, input.z < 0 ? 180 : 0, 0);
        else if (input != Vector3.zero)
            motor.transform.rotation = Quaternion.RotateTowards(motor.transform.rotation,
                Quaternion.LookRotation(input), 850 * dt);

        float ySpeed = grounded ? -2 : velocity.y;
        if (grace > 0 && jumpBuffer > 0 && roll <= 0)
        {
            grace = jumpBuffer = 0;
            ySpeed = 9.6f;
            fx.Play(PierFeedback.Cue.Jump);
        }
        velocity.y = 0;
        velocity = roll > 0 ? input * 8 : Vector3.MoveTowards(velocity, input * (sprint ? 7.7f : 5.4f),
            (grounded ? 46 : 23) * dt);
        float speed = velocity.magnitude;
        velocity.y = ySpeed - 26 * dt;
        motor.Move(velocity * dt);
        rig.Pose(speed, !motor.isGrounded, roll > 0 ? 1 - roll / RollTime : 0);
    }

    void CheckCourse()
    {
        var p = playerRoot.position;
        if (p.y < -2.6f)
        {
            Fail(State.Fell);
            fx.Play(PierFeedback.Cue.Splash);
            return;
        }
        foreach (var trap in traps)
        {
            if (!trap.Hits(p)) continue;
            if (trap.IsLog)
            {
                Fail(State.Flying);
                rig.Launch(new Vector3(trap.direction * 8.5f, 6, 1.3f));
                fx.Play(PierFeedback.Cue.Bonk);
            }
            else
            {
                Fail(State.Flat);
                playerRoot.SetPositionAndRotation(new Vector3(p.x, trap.transform.position.y, p.z), Quaternion.identity);
                rig.Squash(.55f);
                fx.Play(PierFeedback.Cue.Splat);
            }
            return;
        }
        if ((paws ? paws.Grounded : motor.isGrounded) && checkpoint + 1 < starts.Length && p.z >= starts[checkpoint + 1].position.z - .6f)
        {
            checkpoint++;
            fx.Play(PierFeedback.Cue.Checkpoint);
        }
        if ((rig.Center - fish.position).sqrMagnitude <= 1.55f)
        {
            fish.gameObject.SetActive(false);
            state = State.Clear;
            if (paws) paws.StopMotion();
            rig.Pose(0, false, 0);
            SetPaused(false);
            fx.Play(PierFeedback.Cue.Win);
        }
    }

    void Fail(State reason)
    {
        misses++;
        state = reason;
        if (paws) paws.StopMotion();
        else motor.enabled = false;
        timer = 0;
    }

    void LateUpdate()
    {
        if (paused) return;
        float dt = Time.deltaTime;
        if (state == State.Clear) yaw += dt * 24;
        float desiredDistance = state == State.Clear ? 3.5f : zoomTarget;
        zoomDistance = Mathf.Lerp(zoomDistance, desiredDistance, 1 - Mathf.Exp(-dt * 14));
        // Lower the aim point for close-ups so the paws stay in the frame.
        float framing = Mathf.InverseLerp(NearDistance, DefaultDistance, zoomDistance);
        Vector3 target = rig.Center + Vector3.up * Mathf.Lerp(.1f, .48f, framing);
        bool onRope = mountain && mountain.Attached;
        ropeFraming = Mathf.Lerp(ropeFraming, onRope ? 1 : 0, 1 - Mathf.Exp(-dt * 6));
        target.y += ropeFraming * 1.05f;
        if (!onRope) target.y = Mathf.Max(Mathf.Lerp(.48f, .65f, framing), target.y);
        focus = Vector3.Lerp(focus, target, 1 - Mathf.Exp(-dt * 16));
        Quaternion rotation = Quaternion.Euler(pitch, yaw, 0);
        Vector3 back = rotation * Vector3.back;
        float distance = zoomDistance;
        if (mountain) distance = mountain.CameraDistance(focus, back, distance);
        else if (Physics.SphereCast(focus, .14f, back, out var hit, distance, Physics.DefaultRaycastLayers,
            QueryTriggerInteraction.Ignore))
            distance = Mathf.Max(.5f, hit.distance - .08f);
        Vector3 pos = focus + back * distance;
        if ((state == State.Flying || state == State.Flat) && timer < .24f)
            pos += Random.insideUnitSphere * (.12f * (1 - timer / .24f));
        view.transform.SetPositionAndRotation(pos, rotation);
    }

    void OnGUI()
    {
        float progress = Mathf.InverseLerp(starts[0].position.z, fishHome.z, rig.Center.z);
        fx.Draw(progress, elapsed, misses, checkpoint, paused, state == State.Clear,
            state == State.Playing, hasNextStage);
    }
}
