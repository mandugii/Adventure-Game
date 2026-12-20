using UnityEngine;

public sealed class PierTrap : MonoBehaviour
{
    public enum Kind { Log, Press }
    public Kind kind;
    public Transform movingPart;
    public GameObject warning;
    public float period = 3, offset;
    public int direction = 1;
    public float width = 3.4f;
    const float Flight = .88f;
    const float Distance = 4.6f;
    float previousX;
    public bool IsLog => kind == Kind.Log;

    public void Tick(float clock)
    {
        float t = Mathf.Repeat(clock + offset, period);
        float danger = IsLog ? Flight : 1.22f;
        warning.SetActive(t < danger || t > period - .78f && Mathf.Repeat(t, .22f) < .145f);
        if (IsLog)
        {
            previousX = movingPart.localPosition.x;
            float x = Mathf.Lerp(-Distance, Distance, t / Flight) * direction;
            movingPart.localPosition = new Vector3(x, .51f, 0);
            movingPart.localRotation = Quaternion.Euler(0, 0, -x * 130);
            // Do not sweep across the pier when reloading the launcher.
            if (clock == 0 || (x - previousX) * direction < 0) previousX = x;
            movingPart.gameObject.SetActive(t < Flight);
        }
        else
        {
            float lift = t < .25f ? 1 - Mathf.Pow(t / .25f, 3) : Mathf.SmoothStep(0, 1, (t - .88f) / .78f);
            movingPart.localPosition = Vector3.up * (.065f + lift * 3.7f);
        }
    }

    public bool Hits(Vector3 feet)
    {
        Vector3 p = transform.InverseTransformPoint(feet);
        if (p.y < -.65f) return false;
        if (!IsLog)
            return Mathf.Abs(p.x) < width * .5f + .23f && Mathf.Abs(p.z) < 1.26f &&
                   p.y + .72f >= movingPart.localPosition.y;
        if (!movingPart.gameObject.activeSelf || Mathf.Abs(p.z) > 1.16f) return false;
        float x = movingPart.localPosition.x;
        float dx = p.x - Mathf.Clamp(p.x, Mathf.Min(previousX, x), Mathf.Max(previousX, x));
        float dy = Mathf.Max(0, p.y - .51f);
        return dx * dx + dy * dy < .68f * .68f;
    }
}
