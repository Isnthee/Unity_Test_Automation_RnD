namespace EllenQA.Final
{
using System.Collections.Generic;
using UnityEngine;
using Gamekit2D;
using U=UnityEngine.Object;

// Route progress details for model 9034: puzzle flags of the current stage, whether the
// current checkpoint's condition holds, the checkpoint after next, the player's own kills, and the
// living enemies that keep a gate of the stage closed (count, offset of the nearest).
// Read-only: listens to the game's damage events, never changes them.
internal sealed class GoExtra {
    public const int Size=16;
    int kills,damage;
    public void Bind(int zone){
        foreach(var enemy in U.FindObjectsByType<EnemyBehaviour>(FindObjectsSortMode.None)){
            var target=enemy.GetComponent<Damageable>();
            if(!target || target.CurrentHealth<=0)continue;
            int minimum=target.CurrentHealth;
            bool dead=false;
            target.OnTakeDamage.AddListener((source,d)=>{
                int now=Mathf.Max(0,d.CurrentHealth);
                if(now<minimum){
                    if(source && !dead)damage+=minimum-now;
                    minimum=now;
                }
            });
            target.OnDie.AddListener((source,d)=>{
                if(source && !dead)kills++;
                dead=true;
            });
        }
    }
    public void Write(float[] a,Journey j,Vector2 pos){
        int i=a.Length-RouteGauge.Extra-RouteMetrics.Extra-Size;
        int f=j.Flags;
        a[i]=f&1;a[i+1]=(f>>1)&1;a[i+2]=(f>>2)&1;a[i+3]=(f>>3)&1;
        a[i+4]=j.GateOpen?1:0;
        if(j.stage<16){
            var checks=Boundaries.checks[j.stage];
            if(j.point+1<checks.Length){
                var b=checks[j.point+1];
                a[i+5]=b.x-pos.x;a[i+6]=b.y-pos.y;a[i+7]=1;
            }
        }
        a[i+8]=kills;a[i+9]=damage;
        a[i+10]=j.byArrival;
        int n=j.Blockers(pos,out var near);
        a[i+11]=n;a[i+12]=near.x;a[i+13]=near.y;
        a[i+14]=j.byGrace;
    }
}
}
