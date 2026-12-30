namespace EllenQA.Final
{
using System.Collections.Generic;
using UnityEngine;
using Gamekit2D;
using U=UnityEngine.Object;

// Observe the game's events without invoking them or altering their targets.
internal sealed class Effects {
    readonly HashSet<string> events=new HashSet<string>();
    readonly HashSet<string> boarded=new HashSet<string>();
    readonly Dictionary<MovingPlatform,string> platforms=new Dictionary<MovingPlatform,string>();
    public int Count=>events.Count;
    public int Boarded=>boarded.Count;
    public bool Riding {get; private set;}
    static string Id(Component item){
        string key=item.gameObject.scene.name;
        for(Transform t=item.transform;t;t=t.parent)key+="/"+t.name+"#"+t.GetSiblingIndex();
        return key;
    }
    public void Bind(){
        platforms.Clear();
        foreach(var platform in U.FindObjectsByType<MovingPlatform>(FindObjectsSortMode.None))
            platforms[platform]=Id(platform);
        foreach(var pad in U.FindObjectsByType<PressurePad>(FindObjectsSortMode.None)){
            var key="pad"+Id(pad);
            pad.OnPressed?.AddListener(()=>events.Add(key));
        }
        foreach(var trigger in U.FindObjectsByType<InteractOnTrigger2D>(FindObjectsSortMode.None)){
            if(trigger.layers.value!=(1<<19))continue;
            var key="switch"+Id(trigger);
            trigger.OnEnter?.AddListener(()=>events.Add(key));
        }
        foreach(var item in U.FindObjectsByType<Damageable>(FindObjectsSortMode.None)){
            if(item.GetComponent<PlayerCharacter>() || item.GetComponent<EnemyBehaviour>())continue;
            var key="break"+Id(item);
            item.OnDie?.AddListener((src,dst)=>{if(src)events.Add(key);});
        }
    }
    public void Check(CharacterController2D controller){
        Riding=false;
        if(!controller.IsGrounded)return;
        foreach(var col in controller.GroundColliders){
            if(col && PhysicsHelper.TryGetMovingPlatform(col,out var platform) && platform &&
               platforms.TryGetValue(platform,out var key)){Riding=true;boarded.Add(key);}
        }
    }
}
}
