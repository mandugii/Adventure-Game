using UnityEngine;

public sealed class SiegeHud : MonoBehaviour
{
    static readonly Color Blue = new Color32(126, 244, 220, 255);
    static readonly Color Red = new Color32(255, 112, 83, 255);
    static readonly Color Gold = new Color32(255, 209, 92, 255);
    static readonly Color Ink = new Color32(20, 32, 26, 231);
    static readonly Color Muted = new Color32(201, 213, 191, 255);
    CoreSiege game;
    GUIStyle style;

    void Awake() => game = GetComponent<CoreSiege>();

    static void Box(float x, float y, float width, float height, Color color)
    {
        if (width > 0) GUI.DrawTexture(new Rect(x, y, width, height), Texture2D.whiteTexture,
            ScaleMode.StretchToFill, true, 0, color, 0, 0);
    }

    void Text(string message, float x, float y, float w, int size, Color tint, TextAnchor align = TextAnchor.MiddleCenter)
    {
        style.fontSize = size;
        style.alignment = align;
        style.normal.textColor = tint;
        GUI.Label(new Rect(x, y - size, w, size * 2), message, style);
    }

    void Gauge(float x, float w, int hp, Color tint, string title)
    {
        Text(title, x, 28, w, 18, tint, TextAnchor.MiddleLeft);
        Text(hp.ToString(), x, 27, w, 22, Color.white, TextAnchor.MiddleRight);
        Box(x, 46, w, 13, new Color32(66, 78, 65, 255));
        Box(x, 46, w * hp / 100, 13, tint);
        for (int i = 1; i < 10; i++) Box(x + w * i / 10, 46, 2, 13, Ink);
    }

    void Prompt(float x, float y, string key, string action, Color color)
    {
        Box(x, y - 16, 84, 32, color);
        Text(key, x, y - 1, 84, 15, Ink);
        Text(action, x + 96, y - 1, 134, 16, color);
    }

    void OnGUI()
    {
        if (Event.current.type != EventType.Repaint) return;
        style ??= new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, padding = new RectOffset() };
        var prev = GUI.matrix;
        float scale = Mathf.Min(Screen.width / 1120f, Screen.height / 680f);
        float w = Screen.width / scale, h = Screen.height / scale, mid = w / 2;
        GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1));
        Box(0, 0, w, 75, Ink);
        Gauge(36, 225, game.PlayerHP, new Color32(251,248,227,255), "1P    CURSOR");
        Gauge(mid - 224, 448, game.BossHP, Red, "BOSS    /    BASTION");
        Text("F1 DUEL   F3 GROVE   F4 SURVIVAL", w - 323, 26, 287, 14, Color.white, TextAnchor.MiddleRight);
        Text("R   RETRY       ESC   PAUSE", w - 248, 52, 212, 14, Muted, TextAnchor.MiddleRight);

        Box(0, h - 69, w, 69, Ink);
        Prompt(mid - 407, h - 35, "DRAG", "SELECT", game.Dragging ? Gold : Color.white);
        Prompt(mid - 120, h - 35, "CTRL + X", $"CUT    /    {game.Selected}", game.Selected > 0 ? Gold : Muted);
        Prompt(mid + 167, h - 35, "CTRL + V", $"FIRE    /    {game.Stored}", game.Stored > 0 ? Blue : Muted);
        if (!game.Finished && !game.Paused)
        {
            string message = null;
            if (game.Clock - game.LastBlock < .62f) message = "ARMORED!";
            else if (game.Selected > 0) message = $"CTRL + X    /    CUT  {game.Selected}";
            else if (game.Stored > 0) message = $"CTRL + V    /    FIRE  {game.Stored}";
            else if (game.Clock < 5) message = "DRAG A BOX AROUND THE MISSILES";
            if (message != null)
            {
                Box(mid - 174, h - 118, 348, 35, Ink);
                Text(message, mid - 174, h - 102, 348, 16, game.Stored > 0 && game.Selected == 0 ? Blue : Gold);
            }
        }
        else
        {
            Box(0, 0, w, h, new Color(.014f, .027f, .072f, .72f));
            bool win = game.BossHP == 0;
            string title = game.Paused ? "PAUSED" : win ? "BASTION DOWN" : "CURSOR LOST";
            Text(title, 0, h / 2 - 26, w, 66, game.Paused ? Color.white : win ? Blue : Red);
            Text(game.Paused ? "ESC    RESUME" : "R    PLAY AGAIN", 0, h / 2 + 48, w, 21, Color.white);
        }
        GUI.matrix = prev;
    }
}
