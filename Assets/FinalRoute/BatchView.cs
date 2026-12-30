namespace EllenQA.Final
{
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Gamekit2D;

// Batch players omit the normal screen pass. Draw the original game camera
// offscreen when a visibility-dependent renderer can enter its frustum.
// Unity performs culling and delivers its own renderer callbacks.
internal sealed class BatchView {
    sealed class Watch {
        public MovingPlatform platform;
        public Vector3 start;
        public Renderer[] renderers;
        public int first=-1, draws;
        public bool visible;
    }
    readonly List<Watch> watches=new List<Watch>();
    readonly Plane[] planes=new Plane[6];
    RenderTexture frame;
    RenderPipeline.StandardRequest request;
    public void Bind(){
        watches.Clear();
        foreach(var p in Object.FindObjectsByType<MovingPlatform>(FindObjectsSortMode.None)){
            if(!p.startMovingOnlyWhenVisible || !p.isMovingAtStart)continue;
            watches.Add(new Watch{platform=p,start=p.transform.position,renderers=p.GetComponentsInChildren<Renderer>()});
        }
        Debug.Log($"ZERO visibility dependencies={watches.Count} graphics={SystemInfo.graphicsDeviceType}");
    }
    public void Tick(Camera cam,int tick){
        if(!cam || !cam.isActiveAndEnabled || watches.Count==0)return;
        GeometryUtility.CalculateFrustumPlanes(cam,planes);
        bool draw=false;
        for(int i=watches.Count-1;i>=0;i--){
            var w=watches[i];
            if(!w.platform){watches.RemoveAt(i);continue;}
            Vector3 pos=w.platform.transform.position;
            if((pos-w.start).sqrMagnitude>.0001f){
                Debug.Log($"ZERO platform moved from={w.start} now={pos} first={w.first} tick={tick} renders={w.draws} visible={w.visible}");
                watches.RemoveAt(i);
                continue;
            }
            if(w.visible)continue;
            bool inside=false;
            foreach(var r in w.renderers){
                if(!r || !r.enabled || !r.gameObject.activeInHierarchy)continue;
                if(r.isVisible)w.visible=true;
                if(GeometryUtility.TestPlanesAABB(planes,r.bounds))inside=true;
            }
            if(!inside && !w.visible)continue;
            if(w.first<0){
                w.first=tick;
                Debug.Log($"ZERO platform in view pos={pos} camera={cam.transform.position} aspect={cam.aspect} size={cam.orthographicSize} tick={tick}");
            }
            if(!w.visible){draw=true;w.draws++;}
        }
        if(!draw || !Application.isBatchMode)return;
        if(!frame){
            if(SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null)throw new System.InvalidOperationException("No rendering device");
            frame=new RenderTexture(320,240,24,RenderTextureFormat.ARGB32);
            frame.Create();
            request=new RenderPipeline.StandardRequest{destination=frame};
        }
        RenderPipeline.SubmitRenderRequest(cam,request);
    }
    public void Close(){
        if(frame){frame.Release();Object.Destroy(frame);}
    }
}
}
