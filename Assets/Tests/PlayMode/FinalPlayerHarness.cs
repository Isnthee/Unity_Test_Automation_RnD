using System;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.TestRunner;
using NUnit.Framework.Interfaces;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.TestTools;
[assembly:TestPlayerBuildModifier(typeof(FinalQAPlayerBuild))]
[assembly:PostBuildCleanup(typeof(FinalQAPlayerBuild))]
public class FinalQAPlayerBuild : ITestPlayerBuildModifier, IPostBuildCleanup {
    static bool creating;
    public BuildPlayerOptions ModifyOptions(BuildPlayerOptions o) {
        var a=Environment.GetCommandLineArgs();
        int i=Array.IndexOf(a,"-qaTestOutput");
        if(i<0)return o;
        creating=true;
        o.options &= ~BuildOptions.AutoRunPlayer;
        o.locationPathName=Path.GetFullPath(a[i+1]);
        var gameScenes=new[]{"Zone1","Zone2","Zone3","Zone4","Zone5","Start","UI/UIMenus","UI/Loading"}
            .Select(s=>"Assets/2DGamekit/Scenes/"+s+".unity");
        o.scenes=o.scenes.Take(1).Concat(gameScenes).ToArray();
        return o;
    }
    public void Cleanup(){
        if(creating)EditorApplication.delayCall+=()=>EditorApplication.Exit(0);
    }
}
#endif
public class FinalQAPlayerReport : ITestRunCallback {
    public void RunStarted(ITest tests){}
    public void TestStarted(ITest test){
        if(!test.IsSuite) EllenQA.FailureCapture.Begin(test.FullName);
    }
    public void TestFinished(ITestResult result){
        if(!result.Test.IsSuite)
            EllenQA.FailureCapture.End(result.Test.FullName,result.ResultState.Status == TestStatus.Failed);
    }
    public void RunFinished(ITestResult result){
        EllenQA.FailureCapture.Reset();
#if !UNITY_EDITOR
        var a=Environment.GetCommandLineArgs();
        int i=Array.IndexOf(a,"-zeroXml");
        if(i<0)return;
        File.WriteAllText(a[i+1],result.ToXml(true).OuterXml);
        Debug.Log("FINAL UTF "+result.ResultState+" "+result.PassCount+" passed");
        Application.Quit(result.ResultState.Status==TestStatus.Passed && result.PassCount==1?0:1);
#endif
    }
}
