using UnityEngine;

public sealed class ClashHud : MonoBehaviour
{
    static readonly Color Player = new Color32(251, 248, 227, 255);
    static readonly Color Red = new Color32(255, 112, 83, 255);
    static readonly Color Yellow = new Color32(255, 209, 92, 255);
    static readonly Color Ink = new Color32(20, 32, 26, 231);
    static readonly Color Grey = new Color32(201, 213, 191, 255);
    CursorClash game;
    GUIStyle label;
    float playerShadow = 100, cpuShadow = 100;

    void Awake() => game = GetComponent<CursorClash>();

    void Update()
    {
        if (game.Damage == 0) playerShadow = cpuShadow = 100;
        if (game.Paused || game.HitAge <= .32f) return;
        float step = Time.unscaledDeltaTime * 75;
        playerShadow = Mathf.MoveTowards(playerShadow, game.PlayerHealth, step);
        cpuShadow = Mathf.MoveTowards(cpuShadow, game.CpuHealth, step);
    }

    void Text(string message, float x, float y, float width, int size, Color color,
        TextAnchor align = TextAnchor.MiddleCenter)
    {
        label.fontSize = size;
        label.alignment = align;
        label.normal.textColor = color;
        GUI.Label(new Rect(x, y - size, width, size * 2), message, label);
    }

    static void Box(float x, float y, float w, float h, Color color)
    {
        if (w <= 0) return;
        GUI.DrawTexture(new Rect(x, y, w, h), Texture2D.whiteTexture, ScaleMode.StretchToFill,
            true, 0, color, 0, 0);
    }

    void Meter(float x, float width, bool cpu)
    {
        Color accent = cpu ? Red : Player;
        int hp = cpu ? game.CpuHealth : game.PlayerHealth;
        Text(cpu ? "2P   /   CPU" : "1P   /   PLAYER", x, 36, width, 20, accent,
            cpu ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft);
        Text(hp.ToString(), x, 36, width, 24, Color.white, cpu ? TextAnchor.MiddleLeft : TextAnchor.MiddleRight);
        Box(x - 4, 52, width + 8, 29, Ink);
        Box(x, 56, width, 21, new Color32(66, 78, 65, 255));
        float filled = width * hp / 100f;
        float shadow = width * (cpu ? cpuShadow : playerShadow) / 100;
        Box(cpu ? x : x + width - shadow, 56, shadow, 21, Yellow);
        float left = cpu ? x : x + width - filled;
        Box(left, 56, filled, 21, accent);
        Box(left, 56, filled, 4, new Color(1, 1, 1, .39f));
        for (int i = 1; i < 10; i++) Box(x + width * i / 10 - 1, 56, 2, 21, Ink);
    }

    void Tag(Transform cursor, bool cpu, float width, float height)
    {
        Vector3 p = game.arenaCamera.WorldToViewportPoint(cursor.position);
        float x = p.x * width, y = (1 - p.y) * height + 64;
        if (y > height - 52) y -= 128;
        Box(x - 20, y - 12, 40, 24, Ink);
        Text(cpu ? "2P" : "1P", x - 22, y - 1, 44, 16, cpu ? Red : Player);
    }

    void OnGUI()
    {
        if (Event.current.type != EventType.Repaint) return;
        label ??= new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, padding = new RectOffset() };
        Matrix4x4 prior = GUI.matrix;
        float scale = Mathf.Min(Screen.width / 1100f, Screen.height / 680f);
        float w = Screen.width / scale, h = Screen.height / scale, cx = w / 2;
        GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1));
        Box(0, 0, w, 92, Ink);
        Box(0, h - 67, w, 67, Ink);
        Meter(48, cx - 102, false);
        Meter(cx + 54, cx - 102, true);
        Text("VS", cx - 52, 55, 104, 39, Yellow);

        if (!game.Impact && !game.Knockout)
        {
            Tag(game.player, false, w, h);
            Tag(game.opponent, true, w, h);
        }
        Text($"1P   SPEED   {game.PlayerSpeed:00.0}", 48, h - 35, 250, 18, Player, TextAnchor.MiddleLeft);
        Text($"2P   SPEED   {game.CpuSpeed:00.0}", w - 298, h - 35, 250, 18, Red, TextAnchor.MiddleRight);
        Text("F2  BOSS    F3  GROVE    F4  SURVIVAL    R  RESET    ESC  PAUSE", cx - 275, h - 20, 550, 13, Grey);
        string hint = game.Cpu.Aiming ? "INCOMING   /   DODGE OR COUNTER" : "FASTER CURSOR WINS THE HIT";
        if (game.HitAge < 1.1f)
            Text((game.PlayerScored ? "1P" : "2P") + " HIT   /   " + game.Damage + " DMG",
                cx - 220, h - 46, 440, 18, game.PlayerScored ? Player : Red);
        else Text(hint, cx - 220, h - 46, 440, 17, game.Cpu.Aiming ? Yellow : Color.white);

        if (game.HitAge < .57f)
        {
            Vector3 point = game.arenaCamera.WorldToViewportPoint(game.Contact);
            float x = Mathf.Clamp(point.x * w + 59, 110, w - 110);
            float y = Mathf.Max(136, (1 - point.y) * h - 80 - game.HitAge * 147);
            int size = Mathf.RoundToInt(48 + game.Strength * 22 + 20 * Mathf.Exp(-game.HitAge * 16));
            string hit = "-" + game.Damage;
            Text(hit, x - 108, y + 5, 220, size, Ink);
            Text(hit, x - 110, y, 220, size, Yellow);
        }
        if (game.Paused || (game.Knockout && !game.Impact))
        {
            Box(0, 0, w, h, new Color(.015f, .022f, .06f, .74f));
            Text(game.Paused ? "PAUSED" : "K.O.", cx - 300, h / 2 - 46, 600, 100, Yellow);
            string winner = game.CpuHealth == 0 ? "1P WINS" : "2P WINS";
            Text(game.Paused ? "ESC   RESUME" : winner + "     /     R   REMATCH", cx - 290, h / 2 + 55, 580, 25, Color.white);
        }
        GUI.matrix = prior;
    }
}
