namespace EllenQA.Final
{
using UnityEngine;
using Gamekit2D;
using U=UnityEngine.Object;

// Append counters outside the actor vector. Listen to the game's real damage events.
// A pooled enemy keeps its minimum over the entire visit. Scene re-entry cannot pay twice.
internal sealed class RouteMetrics {
    public const int Extra=8;
    int initial,damage,kills,pending;
    bool bound;
    public void Bind(int zone){
        if(zone!=3 || bound)return;
        bound=true;
        foreach(var enemy in U.FindObjectsByType<EnemyBehaviour>(FindObjectsSortMode.None)){
            var target=enemy.GetComponent<Damageable>();
            if(!target || enemy.transform.position.y<=11.1f || target.CurrentHealth<=0)continue;
            int minimum=target.CurrentHealth;
            bool dead=false;
            initial++;
            Debug.Log($"MIX enemy={enemy.name} hp={minimum} pos={enemy.transform.position}");
            target.OnTakeDamage.AddListener((source,d)=>{
                int now=Mathf.Max(0,d.CurrentHealth);
                if(now<minimum){
                    if(source && !dead)damage+=minimum-now;
                    minimum=now;
                }
            });
            target.OnDie.AddListener((source,d)=>{
                if(source && d.CurrentHealth<=0 && !dead)kills++;
                dead=true;
            });
        }
        foreach(var t in U.FindObjectsByType<TransitionPoint>(FindObjectsSortMode.None)){
            var box=t.GetComponent<Collider2D>().bounds;
            Debug.Log($"MIX transition={t.name} dest={t.newSceneName} {t.transitionDestinationTag} min={box.min} max={box.max}");
        }
    }
    public void Write(float[] a,Journey j,int zone){
        int i=a.Length-RouteGauge.Extra-Extra;
        a[i++]=initial;a[i++]=damage;a[i++]=kills;
        a[i++]=j.failure==null?0:j.failure=="scene-order"?1:j.failure.StartsWith("items-")?2:3;
        int expected=j.stage<1?0:j.stage<2?1:j.stage<6?2:j.stage<7?3:j.stage<15?4:5;
        a[i++]=expected;
        a[i++]=j.acquired;
        a[i++]=j.stage==5 && j.point==8 && zone==3?1:0;
        a[i]=j.stage==6 && j.visit==3 && zone==2 && j.restored?1:0;
        if(j.visit!=expected && pending!=j.stage){
            pending=j.stage;
            Debug.Log($"MIX awaiting transition stage={pending} visit={j.visit} zone={zone} xy={a[3]},{a[4]}");
        }
    }
}
}
