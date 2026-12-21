using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

[RequireComponent(typeof(AudioSource))]
public sealed class TimberGrove : MonoBehaviour
{
    public Camera view;
    public Transform arrow;
    public Rigidbody woodChip;
    public int BrokenCount { get; private set; }

    readonly Collider[] hits = new Collider[128];
    AudioSource sounds;
    AudioClip crack, thump;
    Vector2 previous;
    Vector2Int viewport;
    bool synced, paused;

    void Awake()
    {
        sounds = GetComponent<AudioSource>();
        crack = WoodSound(false);
        thump = WoodSound(true);
        Capture(true);
    }

    void Capture(bool playing)
    {
        Cursor.visible = !playing;
        Cursor.lockState = playing ? CursorLockMode.Confined : CursorLockMode.None;
        arrow.gameObject.SetActive(playing);
        synced = false;
    }

    void OnApplicationFocus(bool focused) => Capture(focused && !paused);

    void OnDisable()
    {
        Cursor.visible = true;
        Cursor.lockState = CursorLockMode.None;
        if (paused) Time.timeScale = 1;
    }

    void OnDestroy()
    {
        Destroy(crack);
        Destroy(thump);
    }

    void Update()
    {
        Keyboard kb = Keyboard.current;
        if (kb != null && kb.f4Key.wasPressedThisFrame)
        {
            Time.timeScale = 1;
            SceneManager.LoadScene("WildSurvival");
            return;
        }
        if (kb != null && (kb.f1Key.wasPressedThisFrame || kb.f2Key.wasPressedThisFrame || kb.rKey.wasPressedThisFrame))
        {
            Time.timeScale = 1;
            SceneManager.LoadScene(kb.f1Key.wasPressedThisFrame ? "CursorClash" :
                kb.f2Key.wasPressedThisFrame ? "CoreSiege" : gameObject.scene.name);
            return;
        }
        if (kb != null && kb.escapeKey.wasPressedThisFrame)
        {
            paused = !paused;
            Time.timeScale = paused ? 0 : 1;
            Capture(!paused);
        }
        if (paused || !Application.isFocused || Mouse.current == null) return;

        var size = new Vector2Int(view.pixelWidth, view.pixelHeight);
        if (viewport != size)
        {
            viewport = size;
            view.orthographicSize = Mathf.Min(7.5f, 17f / view.aspect);
            synced = false;
        }
        float unit = 2 * view.orthographicSize / Mathf.Max(1, size.y);
        float scale = unit * Mathf.Clamp(size.y * .043f, 28, 64);
        Vector2 point = Mouse.current.position.ReadValue();
        arrow.localScale = Vector3.one * scale;
        arrow.SetPositionAndRotation(view.ScreenToWorldPoint(new Vector3(point.x, point.y, 1)), view.transform.rotation);

        if (synced && (point - previous).sqrMagnitude > .01f && Time.unscaledDeltaTime < .2f)
        {
            Vector2 delta = point - previous;
            Vector3 lateral = view.transform.right * delta.x + view.transform.up * delta.y;
            Vector3 direction = Vector3.ProjectOnPlane(lateral, Vector3.up).normalized;
            float speed = Mathf.Clamp01(delta.magnitude * unit / Mathf.Max(.0001f, Time.unscaledDeltaTime) / 40);
            Vector2 middle = (point + previous) * .5f;
            Vector3 origin = view.ScreenToWorldPoint(new Vector3(middle.x, middle.y, 21));
            Quaternion sweep = Quaternion.LookRotation(view.transform.forward,
                Vector3.Cross(view.transform.forward, lateral));
            // Sweep the point, broad arrowhead and stem over the entire mouse movement.
            Sweep(origin, .035f);
            Sweep(origin + (view.transform.right * .19f - view.transform.up * .39f) * scale, .21f);
            Sweep(origin + (view.transform.right * .33f - view.transform.up * .69f) * scale, .096f);

            void Sweep(Vector3 center, float radius)
            {
                Vector3 extents = new(lateral.magnitude * unit * .5f + scale * radius, scale * radius, 18);
                int count = Physics.OverlapBoxNonAlloc(center, extents, hits, sweep,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide);
                for (int i = 0; i < count; i++)
                {
                    if (!hits[i].TryGetComponent<GroveTree>(out var tree) || tree.Broken) continue;
                    tree.Break(this, direction, speed);
                    BrokenCount++;
                }
            }
        }
        previous = point;
        synced = true;
    }

    public void Splinter(Vector3 point, Vector3 direction, float speed)
    {
        sounds.PlayOneShot(crack, .57f);
        for (int i = 0; i < 11; i++)
        {
            Vector3 offset = Random.insideUnitSphere;
            Rigidbody chip = Instantiate(woodChip, point + offset * .21f, Random.rotation);
            chip.transform.localScale = new Vector3(.036f, Random.Range(.08f, .26f), .048f);
            chip.gameObject.SetActive(true);
            chip.linearVelocity = Vector3.up * Random.Range(1.7f, 4.4f) + direction * (1.4f + speed) + offset * 2.7f;
            chip.angularVelocity = Random.onUnitSphere * 12;
            Destroy(chip.gameObject, 2.4f);
        }
    }

    public void Thud() => sounds.PlayOneShot(thump, .45f);

    static AudioClip WoodSound(bool impact)
    {
        const int rate = 44100;
        var noise = new System.Random(impact ? 32 : 9);
        var samples = new float[rate * 3 / 4];
        float phase = 0, low = 0;
        for (int i = 0; i < samples.Length; i++)
        {
            float t = (float)i / rate;
            float n = (float)noise.NextDouble() * 2 - 1;
            low = Mathf.Lerp(low, n, impact ? .075f : .24f);
            phase += 2 * Mathf.PI / rate * (impact ? 67 + 85 * Mathf.Exp(-32*t) : 123 + 182 * Mathf.Exp(-18*t));
            float envelope = Mathf.Exp(-t * (impact ? 9 : 14));
            float splinters = Mathf.Exp(-42 * Mathf.Repeat(t, .071f)) * Mathf.Exp(-8*t);
            samples[i] = Mathf.Clamp((Mathf.Sin(phase) * .51f + low) * envelope +
                (impact ? low * .47f : n * .76f) * splinters, -.97f, .97f);
        }
        var clip = AudioClip.Create(impact ? "Timber fall" : "Wood snap", samples.Length, 1, rate, false);
        clip.SetData(samples, 0);
        return clip;
    }
}
