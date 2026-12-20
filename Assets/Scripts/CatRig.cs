using System.Collections.Generic;
using UnityEngine;

// The imported cat has separate meshes with a common origin, but no skeleton.
public sealed class CatRig
{
    readonly Transform model;
    readonly Vector3 scale;
    readonly List<Part> parts = new();
    readonly Transform front, back, tail;
    float stride;

    sealed class Part
    {
        public Transform pivot;
        public Vector3 rest;
        public Vector3 size;
        public float mass;
        public Rigidbody ragdoll;
    }

    public Vector3 Center => parts[0].pivot.position;

    public CatRig(Transform cat)
    {
        model = cat;
        scale = cat.localScale;
        var torso = PartFor("Torso", new Vector3(0, .395f, .04f), new Vector3(.5f, .49f, .95f), 2f);
        front = PartFor("Front paws", new Vector3(0, .29f, .26f), new Vector3(.36f, .27f, .15f), .35f, "Cube.003");
        back = PartFor("Rear paws", new Vector3(0, .25f, -.26f), new Vector3(.35f, .26f, .25f), .4f, "Sphere.002");
        tail = PartFor("Tail", new Vector3(0, .4f, -.43f), new Vector3(.07f, .29f, .13f), .12f, "Cube");
        var meshes = model.GetComponentsInChildren<MeshRenderer>();
        foreach (var mesh in meshes)
            if (mesh.transform.parent == model) mesh.transform.SetParent(torso, true);
    }

    Transform PartFor(string name, Vector3 rest, Vector3 size, float mass, string mesh = null)
    {
        var pivot = new GameObject(name).transform;
        pivot.gameObject.layer = LayerMask.NameToLayer("Ignore Raycast");
        pivot.SetParent(model, false);
        pivot.localPosition = rest;
        if (mesh != null)
        {
            var child = model.Find(mesh);
            if (child) child.SetParent(pivot, true);
        }
        parts.Add(new Part { pivot = pivot, mass = mass, size = size, rest = rest });
        return pivot;
    }

    public void Pose(float speed, bool air, float roll)
    {
        stride += Time.deltaTime * speed * 3.5f;
        float run = Mathf.Clamp01(speed / 4);
        float swing = air ? -38 : Mathf.Sin(stride) * run * 42;
        front.localRotation = Quaternion.Euler(swing, 0, 0);
        back.localRotation = Quaternion.Euler(-swing, 0, 0);
        tail.localRotation = Quaternion.Euler(12 * Mathf.Sin(Time.time * 5), 0, 23 * Mathf.Sin(Time.time * 4));
        model.localRotation = Quaternion.Euler(roll * 360, 0, 0);
        model.localPosition = Vector3.up * (.36f + (air ? 0 : Mathf.Abs(Mathf.Sin(stride)) * .065f * run))
                              - model.localRotation * (Vector3.up * .36f);
    }

    public Rigidbody Launch(Vector3 velocity, bool hanging = false)
    {
        foreach (var part in parts)
        {
            var proxy = new GameObject(part.pivot.name + " ragdoll");
            proxy.layer = part.pivot.gameObject.layer;
            proxy.transform.SetPositionAndRotation(part.pivot.position, part.pivot.rotation);
            part.pivot.SetParent(proxy.transform, true);
            var shape = proxy.AddComponent<BoxCollider>();
            shape.size = part.size;
            var body = part.ragdoll = proxy.AddComponent<Rigidbody>();
            body.mass = part.mass;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            if (part != parts[0])
            {
                shape.center = part.pivot == tail ? new Vector3(0, .1f, -.1f) : Vector3.down * .11f;
                var joint = proxy.AddComponent<CharacterJoint>();
                joint.connectedBody = parts[0].ragdoll;
                joint.enableProjection = true;
                joint.lowTwistLimit = new SoftJointLimit { limit = -65 };
                joint.highTwistLimit = new SoftJointLimit { limit = 65 };
                joint.swing1Limit = joint.swing2Limit = new SoftJointLimit { limit = 42 };
            }
            body.linearVelocity = velocity;
            if (hanging)
            {
                body.angularDamping = 3;
                body.solverIterations = 12;
                body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            }
            else body.angularVelocity = new Vector3(3, 2, -velocity.x);
        }
        return parts[0].ragdoll;
    }

    public void Squash(float amount)
    {
        model.localScale = Vector3.Scale(scale, Vector3.Lerp(Vector3.one, new Vector3(1.7f, .065f, 1.45f), amount));
        model.localRotation = Quaternion.identity;
        model.localPosition = Vector3.zero;
    }

    public void Reset()
    {
        Squash(0);
        foreach (var part in parts)
        {
            part.pivot.SetParent(model, false);
            part.pivot.SetLocalPositionAndRotation(part.rest, Quaternion.identity);
            if (part.ragdoll) Object.Destroy(part.ragdoll.gameObject);
        }
    }
}
