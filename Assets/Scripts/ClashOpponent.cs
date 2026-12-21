using UnityEngine;

// Coordinates are on the court's XZ plane. The dash commits to the indicated
// line, so a player can sidestep it or answer with a faster swipe.
public sealed class ClashOpponent
{
    enum Phase { Pursue, Aim, Dash, Recover }
    Phase phase;
    float remaining;
    int flank;
    Vector2 destination;

    const float Windup = .46f;
    const float DashSpeed = 25f;
    public bool Aiming => phase == Phase.Aim;
    public float Charge => Aiming ? 1 - Mathf.Clamp01(remaining / Windup) : 0;
    public Vector2 AimPoint { get; private set; }

    public void Reset()
    {
        phase = Phase.Pursue;
        remaining = .65f;
        flank = 1;
    }

    public void Retreat(Vector2 self, Vector2 player, Rect court)
    {
        phase = Phase.Recover;
        remaining = .68f;
        flank = -flank;
        Vector2 away = (self - player).normalized;
        if (away == Vector2.zero) away = (court.center - self).normalized;
        Vector2 side = Vector2.Perpendicular(away) * flank;
        destination = Clamp(self + away * 4.3f + side * 2.1f, court);
        // At the boundary, make room for the next exchange by escaping sideways.
        if ((destination - self).sqrMagnitude < 8)
        {
            Vector2 left = Clamp(self + side * 4.5f, court);
            Vector2 right = Clamp(self - side * 4.5f, court);
            destination = (left - player).sqrMagnitude > (right - player).sqrMagnitude ? left : right;
        }
    }

    public Vector2 Step(Vector2 self, Vector2 player, Rect court, float dt)
    {
        remaining -= dt;
        switch (phase)
        {
            case Phase.Recover:
                if (remaining <= 0) phase = Phase.Pursue;
                return Vector2.MoveTowards(self, destination, 8 * dt);

            case Phase.Aim:
                if (remaining > 0) return self;
                phase = Phase.Dash;
                goto case Phase.Dash;

            case Phase.Dash:
                var next = Vector2.MoveTowards(self, destination, DashSpeed * dt);
                if (next == destination) Retreat(next, player, court);
                return next;

            default:
                Vector2 offset = player - self;
                if (offset.sqrMagnitude < 2.3f * 2.3f)
                {
                    Retreat(self, player, court);
                    return self;
                }
                if (remaining <= 0 && offset.sqrMagnitude <= 7.5f * 7.5f)
                {
                    phase = Phase.Aim;
                    remaining = Windup;
                    AimPoint = player;
                    destination = Clamp(player + offset.normalized * 2.4f, court);
                    return self;
                }
                Vector2 heading = offset.normalized;
                Vector2 approach = heading * (offset.magnitude - 4.6f)
                    + Vector2.Perpendicular(heading) * (flank * 1.6f);
                return Clamp(self + Vector2.ClampMagnitude(approach * 2, 6.8f) * dt, court);
        }
    }

    public static Vector2 Clamp(Vector2 point, Rect court) => new(
        Mathf.Clamp(point.x, court.xMin, court.xMax), Mathf.Clamp(point.y, court.yMin, court.yMax));
}
