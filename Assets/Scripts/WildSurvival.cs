using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using Role = SurvivalModel.Role;
using Cue = SiegeEffects.Cue;
using Missile = CoreSiege.Missile;

[RequireComponent(typeof(SiegeEffects))]
public sealed partial class WildSurvival : MonoBehaviour
{
    public Camera view;
    public Transform cursor, fortress, reactor, shield;
    public Transform[] launchers;
    public Material paint;
    public const int BossHealth=240, Capacity=7;
    public const float BossTime=120, Service=60, FullSpeed=32;
    public class Unit
    {
        public Role role;
        public SurvivalModel model;
        public Vector2 p, dir, knock;
        public int hp;
        public float speed, cooldown, stride, hit;
        public bool ally, selected, touching;
        public float Radius => role==Role.Tank ? .53f : .34f;
    }
    public struct Bullet
    {
        public Vector2 p, v;
        public bool ally;
        public float life;
    }
    readonly List<Unit> units=new();
    readonly List<Bullet> bullets=new();
    readonly List<Missile> rockets=new();
    readonly List<Role> stored=new();
    readonly Role[] bag={ Role.Infantry,Role.Infantry,Role.Infantry,Role.Infantry,Role.Infantry,
        Role.Gunner,Role.Gunner,Role.Gunner,Role.Tank,Role.Tank };
    public IReadOnlyList<Unit> Units=>units;
    public IReadOnlyList<Bullet> Bullets=>bullets;
    public IReadOnlyList<Missile> Rockets=>rockets;
    public float Clock {get; private set;}
    const int Hearts=5, MissileDamage=10;
    const float HeartChance=.02f, HeartLifetime=5f, MissileSpeedScale=1.15f;
    readonly List<(Vector2 position,float expiresAt)> drops=new();
    public int HP {get; private set;}=Hearts;
    public int BossHP {get; private set;}=BossHealth;
    public int Kills {get; private set;}
    public int Spawned {get; private set;}
    public int Selected {get; private set;}
    public int Stored=>stored.Count+storedMissiles;
    public int Allies {get; private set;}
    public float Remaining=>Mathf.Max(0,expires-Clock);
    public float Power {get; private set;}
    public float Recovery {get; private set;}
    public float Rewind {get; private set;}
    public bool Boss=>Clock>=BossTime && BossHP>0;
    public bool Lost=>HP<=0;
    public bool Won=>BossHP<=0;
    public bool Paused {get; private set;}
    public bool Dragging {get; private set;}
    public Rect Selection {get; private set;}
    public Vector2 Center=>XZ(cursor.position);
    public Vector2 Base=>XZ(fortress.position);
    public float Grace=>grace;
    public float Warning=>Boss ? Mathf.Clamp01(1-salvo/.54f) : 0;
    public Vector2 Gun=>XZ(launchers[fired%launchers.Length].position);

    SiegeEffects fx;
    SurvivalModel.Factory models;
    SurvivalHistory history;
    Vector2 dragStart, pointer, start, shove;
    Vector2[] shape;
    Vector3 home;
    float spawn=.2f, expires, grace, kick, salvo=1.25f, bounce, flash, nextSound;
    int fired,storedMissiles;
    bool sync=true, contact;
    Vector2Int viewport;
    float H=>view.orthographicSize;
    float W=>H*view.aspect;
    const float Top=.855f, Bottom=-.865f;
    static Vector2 XZ(Vector3 v)=>new(v.x,v.z);
    static Vector3 World(Vector2 p,float y)=>new(p.x,y,p.y);
    static Vector2 Turn(Vector2 d,float angle)=>Quaternion.Euler(0,0,angle)*d;
    static bool Swept(Vector2 start,Vector2 delta,float r)
    {
        float t=Mathf.Clamp01(-Vector2.Dot(start,delta)/Mathf.Max(.0000001f,delta.sqrMagnitude));
        return (start+delta*t).sqrMagnitude<=r*r;
    }
    void Awake()
    {
        Time.timeScale=1;
        home=view.transform.position;
        shape=CursorShape.Offsets(cursor);
        models=new SurvivalModel.Factory(paint);
        fx=GetComponent<SiegeEffects>();
        history=new SurvivalHistory();
        fortress.gameObject.SetActive(false);
        shield.gameObject.SetActive(false);
        Capture(true);
    }
    void Capture(bool on)
    {
        Cursor.lockState=on?CursorLockMode.Confined:CursorLockMode.None;
        Cursor.visible=!on;
        sync=true;
        Dragging=false;
    }
    void OnApplicationFocus(bool on)=>Capture(on && !Lost && !Won && !Paused);
    void OnDisable(){Capture(false);Time.timeScale=1;}
    void OnDestroy()=>models?.Release();

    void Update()
    {
        var kb=Keyboard.current;
        var mouse=Mouse.current;
        if(kb!=null)
        {
            if(kb.f1Key.wasPressedThisFrame){SceneManager.LoadScene("CursorClash");return;}
            if(kb.f2Key.wasPressedThisFrame){SceneManager.LoadScene("CoreSiege");return;}
            if(kb.f3Key.wasPressedThisFrame){SceneManager.LoadScene("TimberGrove");return;}
            if(!Lost && kb.rKey.wasPressedThisFrame){Restart();return;}
            if(!Lost && !Won && kb.escapeKey.wasPressedThisFrame)
            {
                Paused=!Paused;Time.timeScale=Paused?0:1;Capture(!Paused);
            }
        }
        if(Paused || !Application.isFocused || mouse==null)return;
        bool ctrl=kb!=null && (kb.leftCtrlKey.isPressed || kb.rightCtrlKey.isPressed);
        float dt=Mathf.Min(Time.deltaTime,.1f);
        if(Lost || Won)
        {
            if(Lost && Rewind==0 && mouse.leftButton.wasPressedThisFrame && RetryHovered)
            {
                Capture(true);
                Rewind=.001f;fx.Clear();fx.Emit(Center,Cue.Paste);
                cursor.gameObject.SetActive(true);
            }
            if(Rewind>0)
            {
                Rewind=Mathf.Min(1,Rewind+dt/1.6f);
                if(Rewind>=1){Restart();return;}
                history.Play(this,Rewind);
                view.orthographicSize=Mathf.Max(7.35f,10f/view.aspect)*(1-.12f*Mathf.Sin(Rewind*Mathf.PI));
            }
            fx.DrawSurvival(this,dt);
            return;
        }

        Vector2Int pixels=new(view.pixelWidth,view.pixelHeight);
        if(viewport!=pixels){viewport=pixels;sync=true;}
        view.orthographicSize=Mathf.Max(7.35f,10f/view.aspect);
        pointer=(mouse.position.ReadValue()-view.pixelRect.center)*(2*H/Mathf.Max(1,pixels.y));
        Clock+=dt;
        if(Boss && !fortress.gameObject.activeSelf) Arrive();
        if(Allies>0 && Clock>=expires)Dismiss();
        grace=Mathf.Max(0,grace-dt);
        bool drawing=Dragging || (Allies==0 && mouse.leftButton.isPressed);
        Move(dt);
        Recovery=Mathf.Max(0,Recovery-dt);
        Clipboard(mouse,kb,ctrl);
        Pickup();
        if(!Boss)SpawnWave(dt);
        if(Boss)Guns(dt);
        March(dt,drawing || Dragging);
        Shots(dt);
        Missiles(dt);
        units.RemoveAll(u=>u.hp<=0);
        Selected=0;
        foreach(var u in units)if(u.selected)Selected++;
        foreach(var m in rockets)if(m.selected)Selected++;
        if(Won || Lost)
        {
            Capture(false);
            cursor.gameObject.SetActive(!Lost);
            fortress.gameObject.SetActive(!Won && Boss);
            fx.Emit(Won?Base:Center,Cue.Finale);
            view.transform.position=home;
        }
        else
        {
            kick=Mathf.MoveTowards(kick,0,dt*.9f);
            view.transform.position=home+new Vector3(Mathf.Sin(Clock*153),0,Mathf.Cos(Clock*194))*kick;
            history.Record(this);
        }
        fx.DrawSurvival(this,dt);
    }
    void Restart()
    {
        Time.timeScale=1;
        SceneManager.LoadScene(gameObject.scene.name);
    }
    Vector2 Clamp(Vector2 p,float pad)=>new(Mathf.Clamp(p.x,-W+pad,W-pad),
        Mathf.Clamp(p.y,H*Bottom+pad,H*Top-pad));

    void Move(float dt)
    {
        start=Center;
        Vector2 dest=Clamp(pointer-shape[0],.46f);
        Vector2 motion=dest-start;
        bool deflected=bounce>0;
        if(deflected)
        {
            bounce=Mathf.Max(0,bounce-dt);
            float t=bounce/.22f;
            motion=shove*(t*dt)+motion*(1-Mathf.Exp(-dt*16*(1-t)*(1-t)));
        }
        if(Boss && CursorShape.Sweep(shape,CoreSiege.Armour,start-Base,motion,out float touch))
        {
            Vector2 dir=motion.normalized;
            motion=motion*touch-dir*.022f;
            if(!contact && !deflected)
            {
                flash=.18f;bounce=.22f;shove=-dir*19;contact=true;
                fx.Emit(CursorShape.Contact(shape,CoreSiege.Armour,start+motion,Base),Cue.Block);
            }
        }
        else if(!deflected)contact=false;
        cursor.position=World(Clamp(start+motion,.46f),5);
        if(sync || dt>.09f){start=Center;sync=false;}
        Power=deflected ? 0 : Mathf.Clamp01((Center-start).magnitude/Mathf.Max(.0001f,dt)/FullSpeed);
        flash-=dt;
        shield.gameObject.SetActive(flash>0);
    }

    void Clipboard(Mouse mouse,Keyboard kb,bool ctrl)
    {
        if(Allies>0)return;
        if(mouse.leftButton.wasPressedThisFrame){Dragging=true;dragStart=pointer;}
        if(Dragging)
        {
            Vector2 d=pointer-dragStart;
            d.x=Mathf.Clamp(d.x,-4.35f,4.35f);d.y=Mathf.Clamp(d.y,-3.3f,3.3f);
            Selection=new Rect(Vector2.Min(dragStart,dragStart+d),new Vector2(Mathf.Abs(d.x),Mathf.Abs(d.y)));
            int slots=Capacity-Stored;
            foreach(var u in units)
            {
                u.selected=!u.ally && slots>0 && Selection.Contains(u.p);
                if(u.selected)slots--;
            }
            foreach(var m in rockets)
            {
                m.selected=!m.friendly && slots>0 && Selection.Contains(m.position);
                if(m.selected)slots--;
            }
            if(!mouse.leftButton.isPressed)Dragging=false;
        }
        if(!ctrl)return;
        if(kb.xKey.wasPressedThisFrame)
        {
            for(int i=units.Count-1;i>=0;i--)
            {
                Unit u=units[i];
                if(!u.selected)continue;
                stored.Add(u.role);fx.Emit(u.p,Cue.Cut);
                u.model.Remove();units.RemoveAt(i);
            }
            for(int i=rockets.Count-1;i>=0;i--)
            {
                if(!rockets[i].selected)continue;
                storedMissiles++;fx.Emit(rockets[i].position,Cue.Cut);rockets.RemoveAt(i);
            }
            Dragging=false;
        }
        if(kb.vKey.wasPressedThisFrame && Stored>0)
        {
            for(int i=0;i<stored.Count;i++)
            {
                Vector2 offset=Turn(Vector2.up,i*360f/stored.Count)*1.13f;
                Add(stored[i],Clamp(Center+offset,.55f),true);
            }
            Allies=stored.Count;
            if(Allies>0)expires=Clock+Service;
            for(int i=0;i<storedMissiles;i++)
                rockets.Add(new Missile{position=Center,heading=Turn((Base-Center).normalized,(i-(storedMissiles-1)*.5f)*15),speed=11.5f,friendly=true});
            stored.Clear();storedMissiles=0;Dragging=false;
            foreach(var u in units)u.selected=false;
            foreach(var m in rockets)m.selected=false;
            fx.Emit(Center,Cue.Paste);
        }
    }

    void Dismiss()
    {
        for(int i=units.Count-1;i>=0;i--)
        {
            if(!units[i].ally)continue;
            fx.Emit(units[i].p,Cue.Paste);units[i].model.Remove();units.RemoveAt(i);
        }
        bullets.RemoveAll(b=>b.ally);
        Allies=0;
    }

    void SpawnWave(float dt)
    {
        spawn-=dt;
        if(spawn>0)return;
        float difficulty=Mathf.Clamp01(Clock/BossTime);
        spawn=Mathf.Lerp(2.05f,1.44f,difficulty);
        int count=3+Mathf.FloorToInt(difficulty*3);
        int side=Random.Range(0,Boss?3:4);
        float slot=Random.Range(-.7f,.7f);
        for(int i=0;i<count && units.Count-Allies<55;i++)
        {
            if(Spawned%10==0)
                for(int j=bag.Length-1;j>0;j--)
                {
                    int k=Random.Range(0,j+1);(bag[j],bag[k])=(bag[k],bag[j]);
                }
            float f=slot+(i-(count-1)*.5f)*.19f;
            Vector2 pos=side<2 ? new Vector2((side==0?-1:1)*(W+.43f),f*H*.8f)
                : new Vector2(f*W*.83f,side==2?H*Bottom-.42f:H*Top+.42f);
            Add(bag[Spawned++%10],pos,false);
        }
    }

    void Add(Role role,Vector2 pos,bool ally)
    {
        var u=new Unit{role=role,ally=ally,p=pos,dir=-pos.normalized,
            hp=role==Role.Tank?300:100,model=models.Create(role,ally,transform),
            speed=role==Role.Infantry?(ally?5.7f:Mathf.Max(1,(pos.magnitude-.55f)/2)):role==Role.Gunner?2.35f:1.85f,
            stride=Random.value*6,cooldown=ally || role==Role.Infantry ? .32f : Random.Range(1.15f,1.86f)};
        units.Add(u);
        u.model.Pose(pos,u.dir,0,0);
    }

    void March(float dt,bool drawing)
    {
        foreach(var u in units)
        {
            if(u.hp<=0)continue;
            u.cooldown-=dt;u.hit=Mathf.Max(0,u.hit-dt);
            Unit target=null;
            bool attackBase=u.ally && Boss;
            if(u.ally)
            {
                float nearest=attackBase ? 2.6f*2.6f : float.PositiveInfinity;
                foreach(var other in units)
                {
                    if(other.ally || other.hp<=0)continue;
                    float dist=(u.p-other.p).sqrMagnitude;
                    if(dist<nearest){nearest=dist;target=other;attackBase=false;}
                }
            }
            Vector2 goal=target!=null?target.p:attackBase?Base:Center;
            Vector2 delta=goal-u.p;
            float distance=delta.magnitude;
            if(distance>.001f)u.dir=delta/distance;
            bool melee=u.role==Role.Infantry;
            float range=melee ? (attackBase?1.7f:.34f) : u.role==Role.Tank ? 4.25f : 3.55f;
            if(u.ally && target==null && !attackBase)range=1.2f;
            Vector2 was=u.p;
            if(Mathf.Abs(u.p.x)>W-.56f || u.p.y>H*Top-.5f || u.p.y<H*Bottom+.5f)range=Mathf.Min(range,.25f);
            if(distance>range)
            {
                float move=Mathf.Min(distance-range,dt*u.speed);
                u.p+=u.dir*move;u.stride+=move*7;
            }
            foreach(var o in units)
            {
                if(o==u || o.hp<=0 || u.ally!=o.ally)continue;
                Vector2 apart=u.p-o.p;
                float min=u.Radius+o.Radius+.105f, d2=apart.sqrMagnitude;
                if(d2>0 && d2<min*min)u.p+=apart.normalized*((min-Mathf.Sqrt(d2))*Mathf.Min(.5f,dt*17));
            }
            u.p+=u.knock*dt;
            u.knock*=Mathf.Exp(-dt*9);
            if(Boss && !attackBase && Mathf.Abs(u.p.x)<3.32f && Mathf.Abs(u.p.y-Base.y)<1.5f)
                u.p.y=Base.y-1.51f;
            if(!u.ally)
            {
                Vector2 rel=was-start, travel=u.p-Center-rel;
                float r=u.Radius+.235f;
                bool overlap=Swept(rel,travel,r)||Swept(rel-shape[0]*.73f,travel,r-.105f)
                    ||Swept(rel+shape[0]*.49f,travel,r-.096f);
                bool strike=overlap && !u.touching && !drawing && Power>=.15f;
                if(strike)
                {
                    Hurt(u,Mathf.RoundToInt(Power*100),(Center-start).normalized,Power);
                    if(u.hp<=0)continue;
                }
                else if(distance<r && u.hit<=0 && u.cooldown<=0)
                {
                    Hit();u.cooldown=.92f;
                }
                // A swipe can enter and leave within one frame. Only latch while
                // the arrow is still inside the unit at the end of that swipe.
                Vector2 end=u.p-Center;
                u.touching=(u.touching || strike) && !drawing &&
                    (end.sqrMagnitude<=r*r || (end-shape[0]*.73f).magnitude<=r-.105f ||
                     (end+shape[0]*.49f).magnitude<=r-.096f);
            }
            bool canAttack=!u.ally || target!=null || attackBase;
            if(u.cooldown<=0 && canAttack)
            {
                if(melee && u.ally && distance<range+.35f)
                {
                    if(attackBase)DamageBase(4);
                    else if(target!=null)Hurt(target,60,u.dir,.5f);
                    u.cooldown=.62f;
                }
                else if(!melee && distance<range+3.5f)
                {
                    int spread=u.role==Role.Tank ? 1 : 0;
                    for(int j=-spread;j<=spread;j++)
                    {
                        Vector2 aim=Turn(u.dir,j*19);
                        bullets.Add(new Bullet{p=u.p+aim*(u.Radius+.16f),v=aim*(u.ally?8:spread==1?4.1f:5.35f),life=4,ally=u.ally});
                    }
                    u.cooldown=u.ally?1.04f:spread==1?3.5f:2.48f;
                }
            }
            float recoil=Mathf.Clamp01(u.hit*6);
            u.model.Pose(u.p,u.dir,u.stride,recoil);
        }
    }
    void Hurt(Unit u,int damage,Vector2 dir,float power)
    {
        u.hp-=damage;
        u.hit=.19f;
        u.knock=dir*(power*7.6f);
        if(Clock>nextSound){fx.Emit(u.p,Cue.Launch);nextSound=Clock+.045f;}
        if(u.hp>0)return;
        Kills++;
        if(Random.value<HeartChance)drops.Add((Clamp(u.p,.45f),Clock+HeartLifetime));
        u.model.Fall(dir,3+power*4);
    }
    void Pickup()
    {
        for(int i=drops.Count-1;i>=0;i--)
        {
            var (position,expiresAt)=drops[i];
            if(Clock>=expiresAt){drops.RemoveAt(i);continue;}
            if(HP>=Hearts)continue;
            Vector2 offset=position-start;
            if(!Swept(offset,Center-start,.47f) && !Swept(offset-shape[0],Center-start,.37f))continue;
            fx.Emit(position,Cue.Paste);
            drops.RemoveAt(i);
            HP++;
            Recovery=.54f;
        }
    }
    void Hit()
    {
        if(grace>0 || Won || Lost)return;
        HP--;grace=.82f;kick=.12f;
        fx.Emit(Center,Cue.Damage);
    }

    void Shots(float dt)
    {
        for(int i=bullets.Count-1;i>=0;i--)
        {
            Bullet b=bullets[i];Vector2 step=b.v*dt;
            bool remove=false;
            if(!b.ally)
            {
                if(Swept(b.p-start,step-(Center-start),.39f))
                {
                    Hit();
                    remove=true;
                }
            }
            else
            {
                foreach(var u in units)
                {
                    if(u.hp<=0 || u.ally || !Swept(b.p-u.p,step,u.Radius+.12f))continue;
                    Hurt(u,50,b.v.normalized,.4f);remove=true;break;
                }
                if(!remove && Boss && Swept(b.p-Base,step,1.28f)){DamageBase(3);remove=true;}
            }
            b.p+=step;b.life-=dt;
            if(remove || b.life<=0 || Mathf.Abs(b.p.x)>W+1 || Mathf.Abs(b.p.y)>H+1)bullets.RemoveAt(i);
            else bullets[i]=b;
        }
    }

    void Arrive()
    {
        foreach(var u in units)u.model.Remove();
        units.Clear();bullets.Clear();stored.Clear();
        Allies=Selected=storedMissiles=0;
        expires=0;Dragging=false;salvo=1;
        fortress.gameObject.SetActive(true);
        if(Mathf.Abs(Center.x)<4.05f && Mathf.Abs(Center.y-Base.y)<2.4f)
            cursor.position=World(new Vector2(Center.x,Base.y-2.5f),5);
        sync=true;grace=1.35f;kick=.22f;
        fx.Emit(Base,Cue.Explode);
    }
    void Guns(float dt)
    {
        reactor.Rotate(Vector3.up,dt*(BossHP<=90?85:36),Space.World);
        foreach(var gun in launchers)
        {
            Vector2 aim=Center-XZ(gun.position);
            gun.rotation=Quaternion.Euler(0,Mathf.Atan2(aim.x,aim.y)*Mathf.Rad2Deg,0);
        }
        salvo-=dt;
        if(salvo>0)return;
        Vector2 dir=XZ(launchers[fired%launchers.Length].forward);
        Vector2 p=Gun+dir*.97f;
        fired++;
        rockets.Add(new Missile{position=p,heading=dir,speed=2.1f*MissileSpeedScale});
        salvo+=1;
        fx.Emit(p,Cue.Launch);
    }
    void DamageBase(int damage)
    {
        if(!Boss || Lost)return;
        BossHP=Mathf.Max(0,BossHP-damage);
        kick=.08f;
        fx.Emit(Base,Cue.Explode);
    }
    void Missiles(float dt)
    {
        for(int i=rockets.Count-1;i>=0;i--)
        {
            Missile m=rockets[i];
            m.age+=dt;
            if(m.age>=10){rockets.RemoveAt(i);continue;}
            Vector2 goal=m.friendly?Base:Center;
            Vector2 delta=goal-m.position;
            float limit=(m.friendly?375:Mathf.Lerp(720,225,delta.magnitude/2.5f))*dt;
            m.heading=Turn(m.heading,Mathf.Clamp(Vector2.SignedAngle(m.heading,delta),-limit,limit));
            if(!m.friendly)m.speed=Mathf.MoveTowards(m.speed,4.15f*MissileSpeedScale,.8f*MissileSpeedScale*dt);
            Vector2 step=m.heading*(m.speed*dt);
            bool hit=m.friendly?Swept(m.position-Base,step,.94f):Swept(m.position-start,step-(Center-start),.49f);
            m.position+=step;
            if(!hit)continue;
            if(m.friendly)DamageBase(MissileDamage);
            else Hit();
            rockets.RemoveAt(i);
        }
    }
}
