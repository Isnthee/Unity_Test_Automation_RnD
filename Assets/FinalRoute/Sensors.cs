namespace EllenQA.Final
{
using UnityEngine;
using Gamekit2D;

internal sealed class Sensors {
    const int Columns=13, Rows=10;
    internal const int Header=40, Legacy=Header+32+16*8+2*9*13, Anim=Legacy+6+Columns*Rows+2, Size=Anim+17+RouteGauge.Extra;
    static readonly int[] states=System.Array.ConvertAll(new[]{
        "AirborneMeleeAttack","MeleeAttack","LocomotionWithGun","Spawn","DeadLanding","Crouch",
        "Hurt","Airborne","New State","AirborneWithGun","Dead","Pushing","Locomotion","CrouchWithGun"
    }, s=>Animator.StringToHash(s));
    Animator animator;
    void Animation(float[] a,PlayerCharacter p){
        if(!animator || animator.gameObject!=p.gameObject)animator=p.GetComponent<Animator>();
        var st=animator.GetCurrentAnimatorStateInfo(0);
        int index=System.Array.IndexOf(states,st.shortNameHash);
        a[Anim+(index<0?14:index)]=1;
        a[Anim+15]=st.loop?Mathf.Repeat(st.normalizedTime,1f):Mathf.Clamp01(st.normalizedTime);
        a[Anim+16]=animator.IsInTransition(0)?1:0;
    }
    readonly ContactPoint2D[] contacts=new ContactPoint2D[32];
    readonly RaycastHit2D[] sides=new RaycastHit2D[8];
    bool TouchingSide(CharacterController2D cc,Bounds b,Vector2 dir){
        // A solver contact may disappear while the body remains within the
        // contact skin. Only a facing, nearly vertical solid at body height counts.
        float length=b.extents.x+2f*Physics2D.defaultContactOffset+.005f;
        int count=Physics2D.Raycast(b.center,dir,cc.ContactFilter,sides,length);
        for(int i=0;i<count;i++){
            var hit=sides[i];
            if(hit.collider && hit.collider.attachedRigidbody!=capsule.attachedRigidbody &&
               hit.normal.x*dir.x<-.85f)return true;
        }
        return false;
    }
    CapsuleCollider2D capsule;
    Vector2 previousPosition;
    int previousTick, previousForced, previousDeaths, previousResumes;
    bool continuous;

    public void BreakMotion(){ continuous=false; }

    void Motion(float[] a, PlayerCharacter p, CharacterController2D cc, Vector2 intended){
        // Decision-to-decision displacement over actual fixed ticks, independent
        // of rendering rate. Do not turn transitions or recovery into velocity.
        bool valid=a[17]>0 && a[18]==0 && a[5]>0;
        int tick=(int)a[1];
        Vector2 position=p.transform.position;
        if(continuous && valid && tick>previousTick && tick-previousTick==a[10] &&
           a[14]==previousForced && a[15]==previousDeaths && a[16]==previousResumes){
            Vector2 actual=(position-previousPosition)/((tick-previousTick)*Time.fixedDeltaTime);
            a[Legacy]=actual.x/8f; a[Legacy+1]=actual.y/20f;
            a[Legacy+2]=(intended.x-actual.x)/8f;
            a[Legacy+3]=(intended.y-actual.y)/20f;
        }
        previousPosition=position; previousTick=tick; continuous=valid;
        previousForced=(int)a[14]; previousDeaths=(int)a[15]; previousResumes=(int)a[16];
        if(!valid)return;
        if(!capsule || capsule.gameObject!=cc.gameObject) capsule=cc.GetComponent<CapsuleCollider2D>();
        if(!capsule || !capsule.enabled)return;
        int count=capsule.GetContacts(cc.ContactFilter,contacts);
        Bounds bounds=capsule.bounds;
        float center=bounds.center.x;
        for(int k=0;k<count;k++){
            var hit=contacts[k];
            if(!hit.enabled || Mathf.Abs(hit.normal.x)<.85f)continue;
            if(hit.point.x<center)a[Legacy+4]=1;
            else if(hit.point.x>center)a[Legacy+5]=1;
        }
        if(a[Legacy+4]==0 && TouchingSide(cc,bounds,Vector2.left))a[Legacy+4]=1;
        if(a[Legacy+5]==0 && TouchingSide(cc,bounds,Vector2.right))a[Legacy+5]=1;
    }
    readonly Collider2D[] overlaps=new Collider2D[128], cell=new Collider2D[2];
    readonly float[] distances=new float[16];
    internal static readonly string[] Keys={"Staff","Gun","Key1","Key2","Key3"};
    internal static int Inventory(PlayerCharacter p){
        int bits=0;
        for(int i=0;i<5;i++)if(p.inventoryController.HasItem(Keys[i]))bits|=1<<i;
        return bits;
    }
    static int Kind(Collider2D o) {
        if(o.TryGetComponent<InventoryItem>(out var it))return 1+System.Array.IndexOf(Keys,it.inventoryKey);
        if(o.TryGetComponent<TransitionPoint>(out _))return 6;
        if(o.TryGetComponent<Pushable>(out _))return 7;
        if(o.TryGetComponent<PressurePad>(out _))return 8;
        if(o.TryGetComponent<MovingPlatform>(out _))return 9;
        if(o.TryGetComponent<EnemyBehaviour>(out _))return 10;
        if(o.TryGetComponent<Damager>(out var dm))return dm.forceRespawn?11:12;
        if(o.TryGetComponent<Damageable>(out _))return 13;
        switch(o.gameObject.layer){
            case 9:return 10;case 17:case 19:return 12;case 16:return 13;
            case 10:case 11:return 14;case 31:return 9;
        }
        return 0;
    }
    public void Write(float[] a,PlayerCharacter p,CharacterController2D cc,int zone,int mask,int bits,Camera camera){
        var input=PlayerInput.Instance;
        Vector2 pos=p.transform.position, v=p.GetMoveVector();
        int i=Header;
        a[i++]=pos.x/100; a[i++]=pos.y/50; a[i++]=v.x/8; a[i++]=v.y/20;
        a[i++]=cc.IsGrounded?1:0; a[i++]=cc.IsCeilinged?1:0; a[i++]=p.GetFacing();
        a[i++]=p.damageable.CurrentHealth/5f; a[i++]=input.HaveControl?1:0;
        a[i++]=input.MeleeAttack.Enabled?1:0; a[i++]=input.RangedAttack.Enabled?1:0;
        for(int k=0;k<5;k++)a[i++]=(bits>>k)&1;
        for(int k=1;k<=4;k++)a[i++]=zone==k?1:0;
        for(int k=0;k<8;k++)a[i++]=(mask>>k)&1;
        a[i++]=input.Horizontal.Value; a[i++]=input.Vertical.Value;
        a[i++]=Mathf.Min(3,a[10]/4f); a[i++]=SceneController.Transitioning?1:0;
        System.Array.Clear(a,i,a.Length-i);
        Animation(a,p);
        Motion(a,p,cc,v);
        System.Array.Fill(distances,float.MaxValue);
        int n=Physics2D.OverlapBox(pos,new Vector2(28,20),0,new ContactFilter2D{useTriggers=true},overlaps);
        int slots=0;
        for(int j=0;j<n;j++){
            var o=overlaps[j];
            if(o.transform.IsChildOf(p.transform))continue;
            int kind=Kind(o); if(kind==0)continue;
            Vector2 center=o.bounds.center, d=center-pos;
            if(camera){
                Vector3 uv=camera.WorldToViewportPoint(o.bounds.center);
                if(uv.x<0||uv.y<0||uv.x>1||uv.y>1||uv.z<=0)continue;
            }
            float dist=d.sqrMagnitude;
            int t=0; while(t<16 && distances[t]<=dist)t++;
            if(t==16)continue;
            for(int k=Mathf.Min(15,slots);k>t;k--){
                distances[k]=distances[k-1]; System.Array.Copy(a,i+8*(k-1),a,i+8*k,8);
            }
            slots++; distances[t]=dist;
            Vector2 vel=o.attachedRigidbody ? o.attachedRigidbody.linearVelocity : Vector2.zero;
            if(o.TryGetComponent<MovingPlatform>(out var platform))vel=platform.Velocity/Time.fixedDeltaTime;
            int q=i+8*t;
            a[q]=kind/14f; a[q+1]=d.x/14;a[q+2]=d.y/10;a[q+3]=vel.x/12;a[q+4]=vel.y/12;
            a[q+5]=Mathf.Min(1,o.bounds.size.x/10); a[q+6]=Mathf.Min(1,o.bounds.size.y/10); a[q+7]=o.isTrigger?1:-1;
        }
        i+=128;
        var solid=new ContactFilter2D{useLayerMask=true,layerMask=cc.groundedLayerMask,useTriggers=false};
        // Read-only camera footprint. The final two values locate the player
        // inside the grid even when the camera stops following at a map edge.
        if(camera){
            int w=Legacy+6;
            Vector3 screen=camera.WorldToViewportPoint(p.transform.position);
            Vector2 corner=camera.ViewportToWorldPoint(new Vector3(0,0,screen.z));
            Vector2 end=camera.ViewportToWorldPoint(new Vector3(1,1,screen.z));
            Vector2 tile=new Vector2((end.x-corner.x)/Columns,(end.y-corner.y)/Rows);
            for(int row=0;row<Rows;row++)for(int col=0;col<Columns;col++){
                Vector2 at=corner+new Vector2((col+.5f)*tile.x,(row+.5f)*tile.y);
                if(Physics2D.OverlapBox(at,tile,0f,solid,cell)>0)
                    a[w]=cell[0].gameObject.layer==31?-.5f:1f;
                w++;
            }
            a[w]=screen.x*2-1;
            a[w+1]=screen.y*2-1;
        }
        for(int y=-3;y<=5;y++)for(int x=-6;x<=6;x++){
            var probe=pos+new Vector2(x,y+0.45f);
            if(Physics2D.OverlapPoint(probe,solid,cell)>0) a[i]=cell[0].gameObject.layer==31?0.5f:1;
            // A point can miss an outline collider even while standing on it.
            // Retain the original point codes. Separate codes identify box-only hits.
            else if(Physics2D.OverlapBox(probe,new Vector2(1f,1f),0f,solid,cell)>0)
                a[i]=cell[0].gameObject.layer==31?2.5f:2f;
            i++;
        }
        for(int j=0;j<n;j++){
            var o=overlaps[j];int layer=o.gameObject.layer;
            if(layer!=9 && layer!=17 && !o.TryGetComponent<Damager>(out _))continue;
            if(o.transform.IsChildOf(p.transform))continue;
            var b=o.bounds;Vector2 lo=(Vector2)b.min-pos,hi=(Vector2)b.max-pos;
            for(int y=Mathf.Max(-3,Mathf.FloorToInt(lo.y));y<=Mathf.Min(5,Mathf.FloorToInt(hi.y));y++)
            for(int x=Mathf.Max(-6,Mathf.RoundToInt(lo.x));x<=Mathf.Min(6,Mathf.RoundToInt(hi.x));x++)a[i+(y+3)*13+x+6]=1;
        }
    }
}
}
