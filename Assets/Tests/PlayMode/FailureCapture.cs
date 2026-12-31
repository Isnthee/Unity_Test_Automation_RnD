using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestRunner;

[assembly: TestRunCallback(typeof(FinalQAPlayerReport))]

namespace EllenQA
{
    // PlayMode only. Keep the last completed render and two spaced samples on
    // the GPU. The hidden player uses the original camera offscreen.
    internal static class FailureCapture
    {
        sealed class Frame
        {
            internal RenderTexture image;
            internal int number=-1;
            internal double time;
            internal string scene;
            internal void Copy(RenderTargetIdentifier source, CommandBuffer cmd, Camera camera, double now)
            {
                int w=Application.isBatchMode ? 800 : camera.pixelWidth;
                int h=Application.isBatchMode ? 600 : camera.pixelHeight;
                if (image && (image.width!=w || image.height!=h)) Release();
                if (!image)
                    image=RenderTexture.GetTemporary(w,h,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);
                cmd.Blit(source,image);
                time=now;
                number=Time.frameCount;
                scene=camera.gameObject.scene.name;
            }
            internal void Release()
            {
                if (image) RenderTexture.ReleaseTemporary(image);
                image=null;
                number=-1;
            }
            internal void Save(string path, StringBuilder info)
            {
                if (!image || !image.IsCreated()) return;
                var previous=RenderTexture.active;
                var copy=new Texture2D(image.width,image.height,TextureFormat.RGB24,false);
                try
                {
                    RenderTexture.active=image;
                    copy.ReadPixels(new Rect(0,0,image.width,image.height),0,0,false);
                    copy.Apply(false);
                    File.WriteAllBytes(path,copy.EncodeToPNG());
                    info.AppendLine(FormattableString.Invariant(
                        $"{Path.GetFileName(path)} scene={scene} frame={number} realtime={time:F3} size={image.width}x{image.height}"));
                }
                finally
                {
                    RenderTexture.active=previous;
                    UnityEngine.Object.Destroy(copy);
                }
            }
        }

        static readonly Frame last=new Frame();
        static Frame sample=new Frame(), older=new Frame();
        static readonly Queue<string> errors=new Queue<string>();
        static string folder, current, problem;
        static Camera sourceCamera;
        static bool frozen;
        static int freezeFrame;
        static double lastHiddenSample;

        static string JobFolder()
        {
            var args=Environment.GetCommandLineArgs();
#if UNITY_EDITOR
            var job=UnityEditor.SessionState.GetString("EllenQA.Editor.CapturePath","");
            if (job.Length!=0) return job;
            int index=Array.IndexOf(args,"-testResults");
#else
            int index=Array.IndexOf(args,"-zeroXml");
#endif
            if (index<0 || index+1>=args.Length) return null;
            return Path.GetDirectoryName(Path.GetFullPath(args[index+1]));
        }

        internal static void Begin(string test)
        {
            Reset();
            try
            {
                if (!Application.isPlaying || !Regex.IsMatch(test,@"^EllenQA\.[A-Za-z0-9_.]+$")) return;
                var job=JobFolder();
                if (string.IsNullOrEmpty(job)) return;
#if UNITY_EDITOR
                // Ignore ordinary Test Runner sessions. Standalone creates its manifest after exit.
                if (!File.Exists(Path.Combine(job,"run.json"))) return;
#endif
                folder=Path.Combine(job,"Screens",test);
                current=test;
                Application.logMessageReceived+=OnLog;
                RenderPipelineManager.beginCameraRendering+=Attach;
            }
            catch (Exception e) { Reset(); Debug.LogWarning("QA capture unavailable: "+e.Message); }
        }

        static void OnLog(string message,string stack,LogType type)
        {
            if (type!=LogType.Error && type!=LogType.Exception && type!=LogType.Assert) return;
            if (errors.Count==16) errors.Dequeue();
            string entry=$"{DateTime.UtcNow:O} frame={Time.frameCount} {type} {message}\n{stack}";
            errors.Enqueue(entry.Length>16384 ? entry.Substring(0,16384) : entry);
        }

        static void Attach(ScriptableRenderContext context,Camera camera)
        {
            if (frozen || !camera || camera.cameraType!=CameraType.Game || camera.targetTexture ||
                camera==sourceCamera || camera.pixelWidth<1 || camera.pixelHeight<1) return;
            if (sourceCamera && sourceCamera.isActiveAndEnabled && !camera.CompareTag("MainCamera")) return;
            try
            {
                if (sourceCamera) CameraCaptureBridge.RemoveCaptureAction(sourceCamera,Record);
                sourceCamera=camera;
                CameraCaptureBridge.AddCaptureAction(camera,Record);
            }
            catch (Exception e) { problem=e.Message; }
        }

        static void Record(RenderTargetIdentifier source,CommandBuffer cmd)
        {
            if (frozen || !sourceCamera || last.number==Time.frameCount) return;
            try
            {
                double now=Time.realtimeSinceStartupAsDouble;
                last.Copy(source,cmd,sourceCamera,now);
                if (sample.number<0 || now-sample.time>=.25)
                {
                    var slot=older; older=sample; sample=slot;
                    sample.Copy(source,cmd,sourceCamera,now);
                }
            }
            catch (Exception e) { problem=e.Message; }
        }

        // -batchmode has no regular screen pass. Keep spaced renders of the
        // same game camera, without another camera or a desktop screenshot.
        internal static void SampleHiddenPlayer(bool force=false)
        {
            if (!Application.isBatchMode || current==null || frozen) return;
            double now=Time.realtimeSinceStartupAsDouble;
            if (!force && now-lastHiddenSample<.25) return;
            lastHiddenSample=now;
            var camera=Camera.main ?? UnityEngine.Object.FindFirstObjectByType<Camera>();
            if (!camera || !camera.isActiveAndEnabled || camera.cameraType!=CameraType.Game) return;
            var image=RenderTexture.GetTemporary(800,600,24,RenderTextureFormat.ARGB32);
            try
            {
                var request=new RenderPipeline.StandardRequest{destination=image};
                RenderPipeline.SubmitRenderRequest(camera,request);
                // The normal capture hook is skipped for offscreen cameras.
                if (last.number==Time.frameCount) return;
                using (var cmd = new CommandBuffer())
                {
                    last.Copy(image,cmd,camera,now);
                    if (sample.number<0 || now-sample.time>=.25)
                    {
                        var slot=older; older=sample; sample=slot;
                        sample.Copy(image,cmd,camera,now);
                    }
                    Graphics.ExecuteCommandBuffer(cmd);
                }
            }
            catch (Exception e) { problem=e.Message; }
            finally { RenderTexture.ReleaseTemporary(image); }
        }

        // Freeze before fixture cleanup changes the scene or removes input.
        internal static void Freeze()
        {
            if (frozen || current==null) return;
            frozen=true;
            freezeFrame=Time.frameCount;
        }

        // A functional check can fail while the main run continues. Keep the
        // camera rolling for the next check and for the main NUnit result.
        internal static void Checkpoint(string id)
        {
            if (current==null || !Regex.IsMatch(id,@"^(AI|PM)-[0-9]{2}$")) return;
            SampleHiddenPlayer(true);
            try { SaveFrames(Path.Combine(Path.GetDirectoryName(folder),id),id,Time.frameCount); }
            catch (Exception e) { Debug.LogWarning("QA checkpoint capture: "+e.Message); }
        }

        internal static void End(string test,bool failed)
        {
            if (current!=test) return;
            try
            {
                Freeze();
                if (!failed) return;
                SaveFrames(folder,test,freezeFrame);
            }
            catch (Exception e) { Debug.LogWarning("QA failure capture: "+e.Message); }
            finally { Reset(); }
        }

        static void SaveFrames(string folder,string test,int freezeFrame)
        {
                Directory.CreateDirectory(folder);
                if (errors.Count>0)
                    File.WriteAllLines(Path.Combine(folder,"runtime.log"),errors);
                var info=new StringBuilder().AppendLine($"Test={test}\nUTC={DateTime.UtcNow:O} freezeFrame={freezeFrame}");
                if (!string.IsNullOrEmpty(problem)) info.AppendLine("Capture warning: "+problem);
                if (!last.image) info.AppendLine("No completed game camera frame.");
                last.Save(Path.Combine(folder,"failure.png"),info);
                var before=older.number>=0 ? older : sample;
                if (before.number>=0 && before.number<last.number)
                    before.Save(Path.Combine(folder,"before.png"),info);
                File.WriteAllText(Path.Combine(folder,"capture.txt"),info.ToString());
        }

        internal static void Reset()
        {
            RenderPipelineManager.beginCameraRendering-=Attach;
            Application.logMessageReceived-=OnLog;
            if (sourceCamera) CameraCaptureBridge.RemoveCaptureAction(sourceCamera,Record);
            sourceCamera=null;
            last.Release(); sample.Release(); older.Release();
            folder=current=problem=null;
            lastHiddenSample=0;
            frozen=false;
            errors.Clear();
        }
    }
}
