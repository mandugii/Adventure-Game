using UnityEngine;
using UnityEngine.InputSystem;

// The pass runs along +Z. Each hook has its own takeoff ledge and safe landing.
public sealed class MountainPass : MonoBehaviour
{
    [System.Serializable]
    public class Crossing
    {
        public Transform ledge, ring, landing;
    }

    public Crossing[] crossings;
    public BoxCollider[] leftWalls;
    public Transform leftCheek, rightCheek;

    CharacterController motor;
    Transform cat, muzzle;
    CatRig rig;
    Rigidbody torso;
    ConfigurableJoint tether;
    Vector3 normalScale, drive;
    Quaternion restRotation;
    float normalRadius, restLength, castTime, ropeLength;
    Crossing active, nearby;
    BoxCollider passage;
    readonly RaycastHit[] cameraHits = new RaycastHit[16];
    Renderer[][] wallArt;
    bool entered;
    public bool Thin { get; private set; }
    public bool Swinging => tether != null;
    public bool InFlight => torso != null;
    public bool Attached => active != null;
    public Transform Marker => nearby?.ring;
    public string Prompt { get; private set; }
    const float Cast = .2f;
    const float SwingLength = 3.95f;

    public void Bind(CharacterController controller, Transform model, CatRig catRig)
    {
        rig = catRig;
        motor = controller;
        normalRadius = motor.radius;
        cat = model;
        normalScale = model.localScale;
        wallArt = new Renderer[leftWalls.Length][];
        for (int i = 0; i < leftWalls.Length; i++)
            wallArt[i] = leftWalls[i].transform.parent.GetComponentsInChildren<Renderer>();

        // The FBX pivots are at the feet. Put the X axis through the two muzzle meshes.
        Bounds cheeks = leftCheek.GetComponent<Renderer>().bounds;
        cheeks.Encapsulate(rightCheek.GetComponent<Renderer>().bounds);
        muzzle = new GameObject("Stretch muzzle").transform;
        muzzle.SetParent(leftCheek.parent, false);
        muzzle.position = cheeks.center - cat.forward * cheeks.extents.z;
        muzzle.rotation = Quaternion.LookRotation(-cat.right, cat.up);
        restRotation = muzzle.localRotation;
        restLength = cheeks.size.z;
        leftCheek.SetParent(muzzle, true);
        rightCheek.SetParent(muzzle, true);
    }

    public float CameraDistance(Vector3 focus, Vector3 back, float distance)
    {
        // Cut away only the near side of a cleft instead of pushing the camera into the cat.
        int hits = Physics.SphereCastNonAlloc(focus, .14f, back, cameraHits, distance,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        for (int h = 0; h < hits; h++)
        {
            var hit = cameraHits[h];
            bool wall = false;
            foreach (var left in leftWalls)
                if (hit.transform.parent == left.transform.parent) wall = true;
            if (!wall) distance = Mathf.Min(distance, Mathf.Max(.5f, hit.distance - .08f));
        }
        for (int i = 0; i < leftWalls.Length; i++)
        {
            bool hideLeft = false, hideRight = false;
            for (int h = 0; h < hits; h++)
            {
                var hit = cameraHits[h];
                if (hit.distance > distance || hit.transform.parent != leftWalls[i].transform.parent) continue;
                if (hit.collider == leftWalls[i]) hideLeft = true;
                else hideRight = true;
            }
            foreach (var part in wallArt[i])
            {
                float x = part.transform.localPosition.x;
                part.forceRenderingOff = x < 0 ? hideLeft : x > 0 && hideRight;
            }
        }
        return distance;
    }

    public void ResetAbilities()
    {
        active = nearby = null;
        passage = null;
        Prompt = null;
        tether = null;
        torso = null;
        drive = Vector3.zero;
        entered = false;
        SetThin(false);
        muzzle.localRotation = restRotation;
        muzzle.localScale = Vector3.one;
    }

    void SetThin(bool value)
    {
        Thin = value;
        motor.radius = value ? .074f : normalRadius;
        cat.localScale = value ? Vector3.Scale(normalScale, new Vector3(.18f, 1.28f, 1)) : normalScale;
    }

    bool CanExpand()
    {
        Vector3 center = motor.transform.position + motor.center;
        Vector3 end = Vector3.up * (motor.height * .5f - normalRadius);
        // Ignore the player's own Ignore Raycast layer and allow for floor contact.
        return !Physics.CheckCapsule(center - end + Vector3.up * .05f, center + end,
            normalRadius + .01f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
    }

    // The ragdoll retains control after release until it contacts a walkable surface.
    public bool Tick(float dt, bool canAct, PierFeedback sound, Vector3 input, Vector3 velocity)
    {
        var mouse = Mouse.current;
        bool click = mouse != null && mouse.leftButton.wasPressedThisFrame;
        drive = input;
        if (Attached)
        {
            if (click)
            {
                if (tether) Destroy(tether);
                tether = null;
                active = null;
                Prompt = null;
                muzzle.localRotation = restRotation;
                muzzle.localScale = Vector3.one;
                if (!torso) motor.enabled = true;
                return true;
            }
            castTime += dt;
            if (!torso && castTime >= Cast) Hang(velocity);
            if (torso)
                Prompt = CanReachLanding() ? "LMB   /   Release now!" : "WASD   Swing      LMB   Release";
            return true;
        }
        if (torso)
        {
            TryLand();
            return true;
        }

        Vector3 p = motor.transform.position;
        nearby = null;
        Prompt = null;
        passage = null;
        foreach (var wall in leftWalls)
        {
            Bounds b = wall.bounds;
            if (p.z < b.min.z - 3 || p.z > b.max.z + 2) continue;
            passage = wall;
            if (Thin && p.z >= b.min.z && p.z <= b.max.z) entered = true;
            break;
        }

        if (Thin && entered && (passage == null || p.z > passage.bounds.max.z + .62f ||
            p.z < passage.bounds.min.z - .62f) && CanExpand())
        {
            SetThin(false);
            entered = false;
        }
        if (canAct && mouse != null && mouse.rightButton.wasPressedThisFrame && (!Thin || CanExpand()))
        {
            SetThin(!Thin);
            entered = false;
            sound.Play(PierFeedback.Cue.Jump);
        }

        if (Thin)
        {
            Prompt = CanExpand() ? "RMB   /   Return to normal" : "SLIM   /   Move through the gap";
            return false;
        }
        if (passage != null && p.z < passage.bounds.max.z)
            Prompt = "RMB   /   Squeeze through";

        if (!canAct || !motor.isGrounded) return false;
        foreach (var crossing in crossings)
        {
            Vector3 offset = p - crossing.ledge.position;
            if (Mathf.Abs(offset.x) > 2.8f || offset.z < -3.2f || offset.z > .35f || Mathf.Abs(offset.y) > .4f) continue;
            nearby = crossing;
            Prompt = "LMB   /   Hook the ring";
            if (click)
            {
                active = crossing;
                nearby = null;
                Prompt = null;
                rig.Pose(0, false, 0);
                motor.enabled = false;
                motor.transform.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(
                    active.ring.position - p, Vector3.up));
                castTime = 0;
                sound.Play(PierFeedback.Cue.Jump);
                return true;
            }
            break;
        }
        return false;
    }

    void Hang(Vector3 velocity)
    {
        velocity.y = 2.6f;
        torso = rig.Launch(velocity, true);
        tether = torso.gameObject.AddComponent<ConfigurableJoint>();
        tether.autoConfigureConnectedAnchor = false;
        tether.anchor = torso.transform.InverseTransformPoint(muzzle.position);
        tether.connectedAnchor = active.ring.position;
        ropeLength = Vector3.Distance(muzzle.position, active.ring.position);
        tether.linearLimit = new SoftJointLimit { limit = ropeLength };
        tether.xMotion = tether.yMotion = tether.zMotion = ConfigurableJointMotion.Limited;
    }

    void FixedUpdate()
    {
        if (!tether) return;
        // Reel in the slack gradually. A spherical limit allows free rotation and slack.
        if (ropeLength > SwingLength)
        {
            ropeLength = Mathf.MoveTowards(ropeLength, SwingLength, 5f * Time.fixedDeltaTime);
            tether.linearLimit = new SoftJointLimit { limit = ropeLength };
        }
        Vector3 radial = (torso.worldCenterOfMass - tether.connectedAnchor).normalized;
        Vector3 tangent = Vector3.ProjectOnPlane(drive, radial);
        float speed = Vector3.Dot(torso.linearVelocity, tangent.normalized);
        torso.AddForce(tangent * (18f * Mathf.Clamp01((12 - speed) / 4)), ForceMode.Acceleration);
    }

    // Predict the descending crossing of the landing plane for the hint only.
    bool CanReachLanding()
    {
        Vector3 v = torso.linearVelocity;
        float g = -Physics.gravity.y;
        float dy = torso.position.y - active.landing.position.y - .4f;
        float discriminant = v.y * v.y + 2 * g * dy;
        if (discriminant < 0 || v.z <= 0) return false;
        // The trailing paws must also clear the front lip before the body descends.
        float lip = active.landing.position.z - 1.45f;
        float atEdge = (lip - .45f - torso.position.z) / v.z;
        if (atEdge > 0 && dy + v.y * atEdge - .5f * g * atEdge * atEdge < .13f)
            return false;
        float time = (v.y + Mathf.Sqrt(discriminant)) / g;
        Vector3 point = torso.position + v * time;
        return time > 0 && Mathf.Abs(point.x) < 2.5f && point.z > active.landing.position.z - 1.2f;
    }

    void TryLand()
    {
        if (torso.linearVelocity.y > .3f || !Physics.Raycast(torso.position, Vector3.down,
            out var hit, .54f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) || hit.normal.y < .8f)
            return;
        Vector3 feet = hit.point + Vector3.up * .035f;
        rig.Reset();
        torso = null;
        motor.transform.SetPositionAndRotation(feet, Quaternion.identity);
        motor.enabled = true;
    }

    void LateUpdate()
    {
        if (!Attached) return;
        float stretch = Mathf.SmoothStep(0, 1, castTime / Cast);
        Vector3 line = active.ring.position - muzzle.position;
        muzzle.localRotation = restRotation;
        muzzle.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(muzzle.right, line), stretch) * muzzle.rotation;
        muzzle.localScale = new Vector3(Mathf.Lerp(1, line.magnitude / restLength, stretch), 1, 1);
    }

    public Vector3 Guide(Vector3 input)
    {
        if (!Thin || !passage) return input;
        var p = motor.transform.position;
        var b = passage.bounds;
        // Keep the narrow edge facing the slit. Assist the last half-step into the gap.
        if (p.z < b.min.z - .8f || p.z > b.max.z + .8f || Mathf.Abs(p.x) > .65f || Mathf.Abs(input.z) < .1f)
            return input;
        return new Vector3(Mathf.Clamp(-p.x * 4, -1, 1), 0, input.z).normalized;
    }
}
