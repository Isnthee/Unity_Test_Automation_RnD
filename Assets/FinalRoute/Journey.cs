namespace EllenQA.Final
{
using System;
using UnityEngine;
using Gamekit2D;
using U=UnityEngine.Object;

// Independent observer. No writes to the scene or the input device.
internal sealed class Journey
{
    internal static readonly int[] Zones={1,2,3,2,4,2};
    static readonly int[] Starts={0,1,2,6,7,15};
    static readonly int[] Need={0,0,0,3,3,11,15,15,15,15,15,15,15,31,31,31};
    internal int visit=-1, stage, point, acquired;
    internal string failure;
    internal Vector2 final;
    internal bool restored;
    int flags, seen;
    readonly Collider2D[] hits=new Collider2D[4];
    internal int Flags=>flags;
    internal bool GateOpen=>stage<16 && Gate();
    // Door validation. The last box of a stage that ends at a door lies inside the door's own
    // trigger, and the game takes control away as soon as the trigger is touched. A player who walks through the
    // right door after every earlier point of the stage has finished the stage; such passes are counted apart.
    internal int byArrival;
    // Weapon validation. The weapons of stage 3 lie inside the stage's last box,
    // and the game hands them over one physics step after the character touches them: a character that walks onto
    // them, as a player would, is inside the box a step or two before it holds them and was ruled out for it. Here
    // the box waits at most five physics steps for the weapons before the run is ruled out. Without the
    // weapons the stage is still not passed; passes that needed the wait are counted apart.
    const int itemGrace = 5;
    internal int byGrace;
    float waitSince=-1;
    public void Arrive(int zone) {
        visit++;
        restored=false;
        if(failure==null && visit<6 && zone==Zones[visit] && stage==Starts[visit]-1 &&
           point==Boundaries.checks[stage].Length-1){
            if(!Items(stage,acquired))failure="items-"+stage;
            else{
                Debug.Log($"ZERO gate={stage} by-arrival inventory={acquired}");
                stage++; point=flags=seen=0; byArrival++;
            }
        }
        if(failure==null && (visit>=6 || zone!=Zones[visit] || stage!=Starts[visit])) failure="scene-order";
    }
    public static bool Inside(Vector4 b,Vector2 p,bool strict) =>
        strict ? Mathf.Abs(p.x-b.x)<b.z && Mathf.Abs(p.y-b.y)<b.w :
                 Mathf.Abs(p.x-b.x)<=b.z && Mathf.Abs(p.y-b.y)<=b.w;
    public static bool Items(int s,int bits) => bits==Need[s] || (s>=1 && s<=5 && bits==(Need[s]|4));
    bool Open(CharacterController2D c,float x,float y) =>
        Physics2D.OverlapPoint(new Vector2(x,y), new ContactFilter2D{useLayerMask=true,layerMask=c.groundedLayerMask,useTriggers=false},hits)==0;
    bool Any<T>(Rect box) where T: Component {
        foreach(var t in U.FindObjectsByType<T>(FindObjectsSortMode.None)) {
            if(t is EnemyBehaviour && (!t.TryGetComponent<Collider2D>(out var col)||!col.enabled))continue;
            Vector2 p=t is Pushable ? t.GetComponent<Rigidbody2D>().position : (Vector2)t.transform.position;
            if(box.Contains(p))return true;
        }
        return false;
    }
    void Enemy(int bit,Rect area) {
        if(Any<EnemyBehaviour>(area))seen|=bit;
        else flags|=bit&seen;
    }
    void ObserveEffects(CharacterController2D c) {
        void Mark(int bit,bool yes){ if(yes)flags|=bit; }
        switch(stage) {
            case 7: Mark(1,Open(c,-7.47f,2.4f)); Mark(2,Any<Pushable>(new Rect(-33.5f,-2.5f,4.2f,4.5f)));break;
            case 8:
                Mark(1,Any<Pushable>(new Rect(-52.6f,1,2.4f,1.6f)));
                Enemy(2,new Rect(-64,8.2f,6.5f,3.6f)); Enemy(4,new Rect(-68,12.4f,6,3.6f));
                Mark(8,Open(c,-71.5f,2.4f)); break;
            case 10:
                Mark(1,Any<MovingPlatform>(new Rect(-19.2f,-22.2f,2.4f,2.2f)));
                Mark(2,Any<MovingPlatform>(new Rect(-2.2f,-18.6f,2.4f,2.2f)));
                Mark(4,Any<MovingPlatform>(new Rect(-13.7f,-13.6f,2.4f,2.2f)));break;
            case 11: Mark(1,Any<Pushable>(new Rect(-24.3f,-45,2.6f,34)));break;
            case 12: Mark(1,Open(c,-36.9f,-14.5f));Mark(2,Any<MovingPlatform>(new Rect(-29,-17.5f,2.4f,2.2f)));break;
            case 14: Mark(1,Open(c,1.97f,-38.6f)); Mark(2,Open(c,5,-40.7f)); break;
        }
    }
    bool Gate() {
        switch(stage*10+point){
            case 53:return !Any<EnemyBehaviour>(new Rect(-10000,11.1f,20000,10000));
            case 70:case 80:case 102:case 110:case 121:case 140:return (flags&1)!=0;
            case 75:case 81:case 103:case 122:case 142:return (flags&2)!=0;
            case 82:return (flags&12)==12;
            case 104:return (flags&4)!=0;
            case 95:return !Any<EnemyBehaviour>(new Rect(-23,-32,27,6));
            case 112:return !Any<EnemyBehaviour>(new Rect(-75,-9.5f,52,7));
            default:return true;
        }
    }
    // Read-only: the living enemies that keep a gate of this stage closed (the same areas Gate and
    // ObserveEffects use): how many there are and where the nearest one is, relative to pos.
    internal int Blockers(Vector2 pos,out Vector2 nearest){
        nearest=Vector2.zero;
        Rect area;
        switch(stage){
            case 5: if(point>3)return 0; area=new Rect(-10000,11.1f,20000,10000);break;
            case 8:
                if(point<=1 && (flags&2)==0)area=new Rect(-64,8.2f,6.5f,3.6f);
                else if(point<=2 && (flags&4)==0)area=new Rect(-68,12.4f,6,3.6f);
                else return 0;
                break;
            case 9: if(point>5)return 0; area=new Rect(-23,-32,27,6);break;
            case 11: if(point>2)return 0; area=new Rect(-75,-9.5f,52,7);break;
            default:return 0;
        }
        int n=0;float best=float.MaxValue;
        foreach(var t in U.FindObjectsByType<EnemyBehaviour>(FindObjectsSortMode.None)){
            if(!t.TryGetComponent<Collider2D>(out var col)||!col.enabled)continue;
            Vector2 p=t.transform.position;
            if(!area.Contains(p))continue;
            n++;
            float d=(p-pos).sqrMagnitude;
            if(d<best){best=d;nearest=p-pos;}
        }
        return n;
    }
    public void Sample(PlayerCharacter p,CharacterController2D c,int bits) {
        if(failure!=null || visit<0)return;
        int hp=p.damageable.CurrentHealth;
        if(!restored && visit==0 && (hp!=5 || bits!=0))failure="initial-state";
        restored=true;
        if((bits&acquired)!=acquired)failure="inventory-loss";
        acquired|=bits;
        if(hp<1 || stage>=16 || (visit<5 && stage>=Starts[visit+1]))return;
        ObserveEffects(c);
        var checks=Boundaries.checks[stage];
        Vector2 pos=p.transform.position;
        while(point<checks.Length-1 && Inside(checks[point],pos,false) && Gate())point++;
        if(point!=checks.Length-1 || !Inside(checks[point],pos,true)){waitSince=-1;return;}
        if(!Items(stage,bits)){
            if(itemGrace>0 && stage==3){
                if(waitSince<0)waitSince=Time.fixedTime;
                if(Time.fixedTime-waitSince<=itemGrace*Time.fixedDeltaTime+.001f)return;
            }
            failure="items-"+stage;return;
        }
        if(waitSince>=0){byGrace++;waitSince=-1;}
        if(stage==15 && !Door(p,bits))return;
        Debug.Log($"ZERO gate={stage} hp={hp} inventory={bits} pos={pos}");
        final=pos; stage++; point=flags=seen=0;
    }
    public static bool Door(PlayerCharacter p,int bits){
        var d=U.FindAnyObjectByType<HubDoor>();
        if(!d || d.characterInventory!=p.inventoryController || bits!=31 || p.damageable.CurrentHealth<1 ||
           !Gamekit2D.PlayerInput.Instance.HaveControl || SceneController.Transitioning ||
           !Inside(Boundaries.checks[15][0],p.transform.position,true))return false;
        var prompt=d.onUnlocked.GetPersistentTarget(0) as GameObject;
        return prompt && prompt.activeInHierarchy && prompt.name=="PortalInfoPost" &&
            d.GetComponent<SpriteRenderer>().sprite==d.unlockStateSprites[2];
    }
}
}
