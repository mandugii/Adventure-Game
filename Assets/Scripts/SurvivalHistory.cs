using System.Collections.Generic;
using UnityEngine;

// A short ring buffer holds the last moments of play. Rewinding only renders
// these samples. It never runs AI, collisions or input backwards.
public sealed partial class WildSurvival
{
    sealed class SurvivalHistory
    {
        struct Pose
        {
            public Unit unit;
            public Vector2 position, direction;
            public float walk;
            public int hp;
        }
        sealed class Frame
        {
            public Vector2 center;
            public float time,angle;
            public int health, boss;
            public readonly List<Pose> actors=new(64);
            public readonly List<(Vector2 position,float expiresAt)> drops=new();
            public readonly List<Bullet> shots=new(64);
            public readonly List<(CoreSiege.Missile,Vector2,Vector2)> missiles=new(6);
        }
        readonly Frame[] frames=new Frame[72];
        int count,head,last=-1;
        float next;
        public void Record(WildSurvival game)
        {
            if(game.Clock<next)return;
            next=game.Clock+.05f;
            Frame f=frames[head]??=new Frame();
            head=(head+1)%frames.Length;
            count=Mathf.Min(count+1,frames.Length);
            f.center=game.Center;f.time=game.Clock;f.health=game.HP;f.boss=game.BossHP;
            f.angle=game.reactor.eulerAngles.y;
            f.actors.Clear();f.shots.Clear();f.missiles.Clear();
            foreach(var u in game.units)
                f.actors.Add(new Pose{unit=u,position=u.p,direction=u.dir,walk=u.stride,hp=u.hp});
            f.shots.AddRange(game.bullets);
            f.drops.Clear();f.drops.AddRange(game.drops);
            foreach(var m in game.rockets)f.missiles.Add((m,m.position,m.heading));
        }
        public void Play(WildSurvival game,float t)
        {
            if(count==0)return;
            int i=(head+frames.Length-1-Mathf.FloorToInt(t*(count-1)))%frames.Length;
            if(last==i)return;
            last=i;
            var f=frames[i];
            game.Clock=f.time;game.BossHP=f.boss;
            game.cursor.position=World(f.center,5);
            game.fortress.gameObject.SetActive(game.Boss);
            game.reactor.rotation=Quaternion.Euler(0,f.angle,0);
            game.shield.gameObject.SetActive(false);
            foreach(var u in game.units)u.model.Root.gameObject.SetActive(false);
            game.units.Clear();
            foreach(var a in f.actors)
            {
                var u=a.unit;
                if(!u.model.Root || u.hp<=0)u.model=game.models.Create(u.role,u.ally,game.transform);
                u.model.Root.gameObject.SetActive(true);
                u.p=a.position;u.dir=a.direction;u.hp=a.hp;u.selected=false;
                u.model.Pose(u.p,u.dir,a.walk,0);
                game.units.Add(u);
            }
            game.bullets.Clear();game.bullets.AddRange(f.shots);
            game.drops.Clear();game.drops.AddRange(f.drops);
            game.rockets.Clear();
            foreach(var (m,p,d) in f.missiles)
            {
                m.position=p;m.heading=d;game.rockets.Add(m);
            }
        }
        public int Health=>last<0 ? 0 : frames[last].health;
    }
    public int DisplayHP=>Rewind>0 ? history.Health : HP;
}
