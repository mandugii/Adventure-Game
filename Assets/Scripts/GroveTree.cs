using UnityEngine;

// The rigid body origin is the foot of the tree. Only the upper trunk and
// branches move. The mesh below the splinter line belongs to the static stump.
[RequireComponent(typeof(Rigidbody))]
public sealed class GroveTree : MonoBehaviour
{
    public bool Broken { get; private set; }
    public float HeightScale => transform.lossyScale.y;
    Rigidbody body;
    HingeJoint hinge;
    TimberGrove grove;
    float elapsed;
    bool landed;

    public void Break(TimberGrove owner, Vector3 direction, float speed)
    {
        if (Broken) return;
        Broken = true;
        grove = owner;
        body = GetComponent<Rigidbody>();
        body.isKinematic = false;
        body.interpolation = RigidbodyInterpolation.Interpolate;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        body.centerOfMass = Vector3.up * 2.13f;
        Vector3 axis = Vector3.Cross(Vector3.up, direction).normalized;
        hinge = gameObject.AddComponent<HingeJoint>();
        hinge.anchor = Vector3.up * .43f;
        hinge.axis = transform.InverseTransformDirection(axis);
        // Support the torn fibres briefly, then let the whole top tumble freely.
        float launch = Mathf.Lerp(3.3f, 7.2f, speed);
        body.AddForceAtPosition(direction * (body.mass * launch),
            body.worldCenterOfMass + Vector3.up * HeightScale, ForceMode.Impulse);
        owner.Splinter(transform.TransformPoint(hinge.anchor), direction, speed);
    }

    void FixedUpdate()
    {
        if (!hinge) return;
        elapsed += Time.fixedDeltaTime;
        if (transform.up.y < .67f || elapsed > .85f)
            Destroy(hinge);
    }

    void OnCollisionEnter(Collision collision)
    {
        if (!Broken || landed || elapsed < .12f || collision.relativeVelocity.sqrMagnitude < 1) return;
        landed = true;
        grove.Thud();
    }
}
