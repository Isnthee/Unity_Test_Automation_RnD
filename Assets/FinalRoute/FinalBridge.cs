namespace EllenQA.Final
{
using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using Gamekit2D;
using Input=Gamekit2D.PlayerInput;


// PlayMode test adapter for a single full game. Only the model's eight virtual
// keyboard bits may change player input. No training, replay or scene placement.
[UnityEngine.Scripting.Preserve]
[DefaultExecutionOrder(30000)]
public sealed class FinalBridge : MonoBehaviour {
    public const string ModelSha256 = "1645b76e7992a7e87d2047780379e4abf47513a1db52ebd06be2638cad087516";
    const int maxTicks = 30000; // observation normalization only; timeout uses the real stopwatch
    const int interval = 4;
    public static FinalBridge Current { get; private set; }
    public static string Result { get; private set; }
    public static int Completed => Current.journey.stage;
    public static int Recoveries => Current.forced + Current.deaths;
    public static int Resumed => Current.resumed;
    public static int Arrivals => Current.journey.byArrival;
    public static int Graces => Current.journey.byGrace;
    public static int Mismatches => Current.errors;
    public static int Actions => Current.step;
    public static int Items => Current.journey.acquired;
    public static int Deaths => Current.deaths;
    public static int Forced => Current.forced;
    public static int Visits => Current.scenes.Count;
    public static string SceneOrder => string.Join(",",Current.scenes);
    public static string[] History => Current.history.ToArray();

    public static string Arg(string name,string fallback="") {
#if UNITY_EDITOR
        var args=EllenRun.LaunchArguments;
#else
        var args=Environment.GetCommandLineArgs();
#endif
        int index=Array.IndexOf(args,"-zero"+name);
        return index>=0 && index+1<args.Length ? args[index+1] : fallback;
    }

    public static void Begin() {
        if(Current)throw new InvalidOperationException("Final model is already running");
        if(!string.Equals(Arg("Identity"), ModelSha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Unexpected model identity");
        if(Arg("Token").Length!=48)throw new InvalidOperationException("Invalid session token");
        if(Arg("Practice")!="" || Arg("Research")!="" || Arg("Fast","0")!="0")
            throw new InvalidOperationException("Full real-time runs only");
        Result=null;
        var root=new GameObject("EllenQA 9034");
        DontDestroyOnLoad(root);
        Current=root.AddComponent<FinalBridge>();
        try { Current.Connect(); }
        catch { Stop(); throw; }
    }

    static readonly Key[] keys={Key.A,Key.D,Key.W,Key.S,Key.Space,Key.K,Key.O,Key.E};
    Journey journey=new Journey();
    Effects effects=new Effects();
    BatchView view=new BatchView();
    readonly GoExtra go=new GoExtra();
    readonly Sensors sensors=new Sensors();
    readonly RouteMetrics metrics=new RouteMetrics();
    readonly RouteGauge gauge=new RouteGauge();
    readonly float[] data=new float[Sensors.Size + RouteMetrics.Extra + GoExtra.Size];
    readonly byte[] buffer=new byte[625 * sizeof(float)];
    int previousFps, previousVSync;
    UnityEngine.Random.State previousRandom;
    readonly System.Diagnostics.Stopwatch wall=new System.Diagnostics.Stopwatch();
    double firstReadyTime = -1;
    int firstReadyFrame;
    readonly System.Collections.Generic.List<int> scenes=new System.Collections.Generic.List<int>();
    readonly System.Collections.Generic.List<string> history=new System.Collections.Generic.List<string>(16);
    int observedHp,observedItems;
    Keyboard device;
    TcpClient tcp;
    NetworkStream io;
    PlayerCharacter player;
    CharacterController2D cc;
    Camera cam;
    float capture,scale,start;
    bool bg,disposed,waiting,resumePending,hadControl;
    int ignoredContacts;
    InputSettings.BackgroundBehavior focus;
#if UNITY_EDITOR
    InputSettings.EditorInputBehaviorInPlayMode editorFocus;
#endif
    int zone,mask,step,ticks,last,errors,loss,forced,deaths,resumed,health,observed,shots,maxGap;
    int goalTick=-1,goalFrame,previousShots;
    Scene loadedScene;
    string identity;
    int ReadInt(){
        int n=0;
        while(n<4){int r=io.Read(buffer,n,4-n); if(r==0)throw new EndOfStreamException();n+=r;}
        return BitConverter.ToInt32(buffer,0);
    }
    void Connect(){
        previousRandom=UnityEngine.Random.state;
        previousFps=Application.targetFrameRate;
        previousVSync=QualitySettings.vSyncCount;
        scale=Time.timeScale;capture=Time.captureDeltaTime;bg=Application.runInBackground;
        focus=InputSystem.settings.backgroundBehavior;
        InputSystem.settings.backgroundBehavior=InputSettings.BackgroundBehavior.IgnoreFocus;
#if UNITY_EDITOR
        editorFocus=InputSystem.settings.editorInputBehaviorInPlayMode;
        InputSystem.settings.editorInputBehaviorInPlayMode=InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
#endif
        Application.runInBackground=true;
        if(data.Length!=625 || !BitConverter.IsLittleEndian)
            throw new InvalidOperationException("Model protocol requires 625 little-endian floats");
        if(Mathf.Abs(Time.fixedDeltaTime-.02f)>1e-6f)
            throw new InvalidOperationException("Expected the original 50 Hz physics setting");
        Time.timeScale=1f;
        Time.captureDeltaTime=0f;
        QualitySettings.vSyncCount=0;
        Application.targetFrameRate=60;
        int seed=int.Parse(Arg("Seed"));
        UnityEngine.Random.InitState(seed);
        device=InputSystem.AddDevice<Keyboard>("FinalRouteKeyboard");
        tcp=new TcpClient(){NoDelay=true,ReceiveTimeout=15000,SendTimeout=15000};
        tcp.Connect(IPAddress.Loopback,int.Parse(Arg("Port")));
        io=tcp.GetStream();
        var token=System.Text.Encoding.ASCII.GetBytes(Arg("Token"));
        io.Write(token,0,token.Length);
        identity=ModelSha256;
        Debug.Log($"ELLEN_QA MODEL seed={seed} hash={identity} speed={Time.timeScale} capture={Time.captureDeltaTime} musicListener={AudioListener.volume}");
        SceneManager.sceneLoaded+=Loaded;
    }
    void Loaded(Scene scene,LoadSceneMode mode){
        if(scene.name.StartsWith("Zone") && scene!=loadedScene){
            // A door may finish a stage during the scene change. Record the last
            // actual inventory and health seen in the departing scene.
            int stage=journey.stage;
            int nextZone=int.Parse(scene.name.Substring(4));
            journey.Arrive(nextZone);
            if(journey.stage>stage)history.Add($"{stage}|{zone}|{observedHp}|{observedItems}");
            loadedScene=scene;zone=nextZone;scenes.Add(zone);
            player=null;cc=null;cam=null;
            sensors.BreakMotion();
            if(!wall.IsRunning){wall.Start();start=Time.time;}
            Debug.Log($"ZERO scene={zone} tick={ticks} dt={Time.fixedDeltaTime} capture={Time.captureDeltaTime} screen={Screen.width}x{Screen.height} id={identity}");
        }
    }
    void Hurt(Damager source,Damageable d){
        loss+=Math.Max(0,health-Math.Max(0,d.CurrentHealth));health=d.CurrentHealth;
        if(source && source.forceRespawn && health>0){
            // OnHurt invokes ReleaseControl synchronously. Repeated hits while the
            // original coroutine owns input are contacts, not additional respawns.
            if(waiting || !hadControl || Input.Instance.HaveControl){ignoredContacts++;return;}
            forced++;waiting=true;hadControl=false;
        }
    }
    void Died(Damager source,Damageable d){deaths++;waiting=true;}
    void FixedUpdate(){
        if(wall.IsRunning)ticks++;
        if(Input.Instance)hadControl=Input.Instance.HaveControl;
    }
    void LateUpdate(){
        if(disposed || zone==0)return;
        try { Advance(); }
        catch(Exception e){ Debug.LogException(e); End("exception"); }
    }
    static int Buttons(Input i,int k){
        bool B(InputComponent.InputButton b)=>k==0?b.Held:k==1?b.Down:b.Up;
        return (B(i.Jump)?16:0)|(B(i.MeleeAttack)?32:0)|(B(i.RangedAttack)?64:0)|(B(i.Interact)?128:0);
    }
    void Advance(){
        if(!player){
            player=PlayerCharacter.PlayerInstance;
            if(!player)return;
            cc=player.GetComponent<CharacterController2D>();cam=FindFirstObjectByType<Camera>();
            effects.Bind();
            metrics.Bind(zone);
            go.Bind(zone);
            view.Bind();
            player.damageable.OnTakeDamage.AddListener(Hurt);
            player.damageable.OnDie.AddListener(Died);
            health=player.damageable.CurrentHealth;
        }
        var input=Input.Instance;
        if(!input || !player.inventoryController)return;
        hadControl=input.HaveControl;
        if(!hadControl || SceneController.Transitioning || waiting || resumePending)
            sensors.BreakMotion();
        if(hadControl && !SceneController.Transitioning)effects.Check(cc);
        if(!cam)cam=FindFirstObjectByType<Camera>();
        if(!Mathf.Approximately(Time.timeScale,1f) || Time.captureDeltaTime!=0f)
            throw new InvalidOperationException("Game speed changed during the test");
        view.Tick(cam,ticks);
        health=player.damageable.CurrentHealth;
        int bits=Sensors.Inventory(player);
        if(zone==3)gauge.Observe(ticks,player.transform.position,
            hadControl && health>0 && !waiting && !resumePending && !SceneController.Transitioning,cc.IsGrounded,journey.stage);
        if(!SceneController.Transitioning || journey.restored){
            int stage=journey.stage;
            observedHp=health;
            observedItems=bits;
            journey.Sample(player,cc,bits);
            if(journey.stage>stage)history.Add($"{stage}|{zone}|{health}|{bits}");
        }
        if(step>0){
            observed=0;
            for(int k=0;k<8;k++)if(device[keys[k]].isPressed)observed|=1<<k;
            if(observed!=mask)errors++;
            else if(resumePending && input.HaveControl){resumed++;resumePending=false;}
        }
        if(journey.stage==16 && goalTick<0){goalTick=ticks;goalFrame=Time.frameCount;}
        var pos=player.transform.position;
        bool confirmed=goalTick>=0 && ticks>goalTick && Time.frameCount>goalFrame+1;
        bool deadline=wall.Elapsed.TotalSeconds>=600;
        bool success=confirmed && !deadline && Journey.Door(player,bits) && errors==0 && journey.failure==null &&
            journey.restored && scenes.Count==6 && zone==2 && forced+deaths==resumed;
        int done=success?1:deadline?2:journey.failure!=null?3:confirmed?4:0;
        if(done==0 && step>0 && ticks-last<interval)return;
        // Scene activation can take the entire original observation window.
        // Count only frames with the player and input ready. Keep time running,
        // independent of whether the music is actually playing or audible.
        if(step==0 && !deadline){
            if(firstReadyTime<0){
                firstReadyTime=wall.Elapsed.TotalSeconds;
                firstReadyFrame=Time.frameCount;
            }
            if(ticks<2 || Time.frameCount-firstReadyFrame<5 || wall.Elapsed.TotalSeconds-firstReadyTime<0.25)return;
        }
        int gap=ticks-last;
        if(step>0)maxGap=Math.Max(maxGap,gap);
        if((bits&2)!=0){
            int active=FindObjectsByType<Bullet>(FindObjectsSortMode.None).Length;
            shots+=Math.Max(0,active-previousShots);previousShots=active;
        }
        data[0]=step;data[1]=ticks;data[2]=zone;data[3]=pos.x;data[4]=pos.y;data[5]=health;
        data[6]=bits;data[7]=journey.stage;data[8]=journey.point;data[9]=done;data[10]=gap;data[11]=observed;
        data[12]=errors;data[13]=loss;data[14]=forced;data[15]=deaths;data[16]=resumed;
        data[17]=input.HaveControl?1:0;data[18]=SceneController.Transitioning?1:0;
        data[19]=cam?cam.aspect:0;data[20]=cam?cam.orthographicSize:0;
        data[21]=Time.fixedDeltaTime;data[22]=Time.time-start;data[23]=(float)wall.Elapsed.TotalSeconds;
        data[24]=mask;data[25]=Buttons(input,0);data[26]=Buttons(input,1);data[27]=Buttons(input,2);
        data[28]=input.Horizontal.Value;data[29]=input.Vertical.Value;data[30]=shots;data[31]=maxGap;
        data[32]=cam?cam.transform.position.x:0;data[33]=cam?cam.transform.position.y:0;
        data[34]=Screen.width;data[35]=Screen.height;data[36]=journey.visit;
        // Telemetry only. The actor still receives the original grounded flag.
        data[37]=cc.IsGrounded?(effects.Riding?2:1):0;
        data[38]=effects.Boarded;data[39]=effects.Count;
        sensors.Write(data,player,cc,zone,mask,bits,cam);
        gauge.Write(data,maxTicks,pos,journey.stage,journey.point);
        metrics.Write(data,journey,zone);
        go.Write(data,journey,pos);
        Buffer.BlockCopy(data,0,buffer,0,buffer.Length);
        io.Write(buffer,0,buffer.Length);
        if(done!=0){
            End(success?"success":journey.failure??(deadline?"timeout":"unconfirmed"));
            return;
        }
        int action=ReadInt();
        if(action<0 || action>255){End("stopped");return;}
        var state=new KeyboardState();
        for(int k=0;k<8;k++)if((action&(1<<k))!=0)state.Set(keys[k],true);
        InputSystem.QueueStateEvent(device,state);
        if(waiting && input.HaveControl && health>0){resumePending=true;waiting=false;}
        last=ticks;mask=action;step++;
    }
    void End(string reason){
        Result=errors>0?"input-mismatch":reason;
        Debug.Log($"ZERO result={Result} scene={zone} stage={journey.stage} tick={ticks} recovery={forced+deaths}/{resumed} ignoredContacts={ignoredContacts} mismatch={errors} steps={step} id={identity}");
        Cleanup();
    }
    void Cleanup(){
        if(disposed)return;
        disposed=true;
        view.Close();
        SceneManager.sceneLoaded-=Loaded;
        if(player){
            player.damageable.OnTakeDamage.RemoveListener(Hurt);
            player.damageable.OnDie.RemoveListener(Died);
        }
        if(device!=null && device.added)InputSystem.RemoveDevice(device);
        InputSystem.settings.backgroundBehavior=focus;
#if UNITY_EDITOR
        InputSystem.settings.editorInputBehaviorInPlayMode=editorFocus;
#endif
        Time.timeScale=scale; Time.captureDeltaTime=capture;Application.runInBackground=bg;
        UnityEngine.Random.state=previousRandom;
        QualitySettings.vSyncCount=previousVSync;
        Application.targetFrameRate=previousFps;
        tcp?.Dispose();
    }
    public static void Stop(){
        if(!Current)return;
        var bridge=Current;
        bridge.Cleanup();
        Destroy(bridge.gameObject);
        Current=null;
    }
    void OnDestroy(){Cleanup();}
}
}
