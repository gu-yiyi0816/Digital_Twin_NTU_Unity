#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Batch entry point for the independent NTU traffic research project.</summary>
public static class ResearchProjectBuild
{
    const string ScenePath="Assets/Scenes/NTU_3D_SUMO.unity";
    const string ModelPath="Assets/Models/Campus/NTU 3D Model Draft_0.obj";
    const string ModelGuid="50d890c0b60c3ed48afece712e564779";

    [MenuItem("Research/Prepare Independent Scene")]
    public static void Prepare()
    {
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        if(AssetDatabase.AssetPathToGUID(ModelPath)!=ModelGuid)
            throw new InvalidOperationException("The verified campus OBJ GUID does not match the copied asset.");
        var model=AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
        if(model==null)throw new FileNotFoundException("Campus model has not imported correctly",ModelPath);
        var font=Resources.Load<Font>("SmartCampus/NotoSansCJKsc-Regular");
        if(font==null)throw new FileNotFoundException("Required Chinese font resource is missing.");
        EnsureRuntimeShaders();
        PlayerSettings.companyName="Campus Research";
        PlayerSettings.productName="NTU Traffic Research";
        PlayerSettings.bundleVersion="0.2.0";
        PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.Standalone,"research.ntu.traffictwin");
        PlayerSettings.SetScriptingBackend(BuildTargetGroup.Standalone,ScriptingImplementation.Mono2x);
        PlayerSettings.SetManagedStrippingLevel(BuildTargetGroup.Standalone,ManagedStrippingLevel.Low);
        PlayerSettings.SetScriptingDefineSymbolsForGroup(BuildTargetGroup.Standalone,"");
        PlayerSettings.runInBackground=true;
        PlayerSettings.fullScreenMode=FullScreenMode.Windowed;
        PlayerSettings.defaultScreenWidth=1600;PlayerSettings.defaultScreenHeight=900;
        PlayerSettings.resizableWindow=true;
        // Runtime transport is hard-coded to loopback; no remote service is assumed.
        PlayerSettings.insecureHttpOption=InsecureHttpOption.AlwaysAllowed;
        QualitySettings.vSyncCount=0;QualitySettings.antiAliasing=2;

        var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        var campus=(GameObject)PrefabUtility.InstantiatePrefab(model,scene);
        campus.name="NTU 3D Model Draft_0";
        campus.transform.SetPositionAndRotation(new Vector3(0,-1,0),Quaternion.identity);
        campus.transform.localScale=Vector3.one;
        var lightGo=new GameObject("Directional Light",typeof(Light));
        lightGo.transform.rotation=Quaternion.Euler(45,-30,0);
        var light=lightGo.GetComponent<Light>();light.type=LightType.Directional;light.intensity=1;
        light.color=new Color(1f,.97f,.91f);light.shadows=LightShadows.Soft;
        RenderSettings.ambientMode=AmbientMode.Flat;RenderSettings.ambientLight=new Color(.43f,.48f,.53f);
        // No legacy startup component or scene asset is copied. The research-only runtime
        // bootstrap attaches Client/World/Workbench after this named scene is loaded.
        Directory.CreateDirectory(Path.Combine(Application.dataPath,"Scenes"));
        if(!EditorSceneManager.SaveScene(scene,ScenePath))throw new IOException("Failed to save independent research scene.");
        EditorBuildSettings.scenes=new[]{new EditorBuildSettingsScene(ScenePath,true)};
        AssetDatabase.SaveAssets();
        Debug.Log("[ResearchProjectBuild] Prepared standalone scene and explicitly preserved runtime shaders.");
    }

    static void EnsureRuntimeShaders()
    {
        var assets=AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/GraphicsSettings.asset");
        if(assets.Length==0)throw new InvalidOperationException("GraphicsSettings asset cannot be loaded.");
        var serialized=new SerializedObject(assets[0]);
        var shaders=serialized.FindProperty("m_AlwaysIncludedShaders");
        if(shaders==null)throw new InvalidOperationException("Always-included shader setting is unavailable.");
        foreach(string name in new[]{"Unlit/Color","Sprites/Default","UI/Default"})
        {
            var shader=Shader.Find(name);
            if(shader==null)throw new InvalidOperationException("Required built-in shader unavailable: "+name);
            bool found=false;
            for(int i=0;i<shaders.arraySize;i++)if(shaders.GetArrayElementAtIndex(i).objectReferenceValue==shader){found=true;break;}
            if(!found){int index=shaders.arraySize;shaders.InsertArrayElementAtIndex(index);shaders.GetArrayElementAtIndex(index).objectReferenceValue=shader;}
        }
        serialized.ApplyModifiedPropertiesWithoutUndo();
    }

    [MenuItem("Research/Build Windows 64")]
    public static void BuildWindows()
    {
        Prepare();
        string project=Path.GetFullPath(Path.Combine(Application.dataPath,".."));
        string output=Path.GetFullPath(Path.Combine(project,"..","Build","NTU_TrafficResearch.exe"));
        var args=Environment.GetCommandLineArgs();
        for(int i=0;i+1<args.Length;i++)if(args[i]=="-research-build-output")output=Path.GetFullPath(args[i+1]);
        Directory.CreateDirectory(Path.GetDirectoryName(output));
        var options=new BuildPlayerOptions{scenes=new[]{ScenePath},locationPathName=output,
            target=BuildTarget.StandaloneWindows64,options=BuildOptions.None};
        var report=BuildPipeline.BuildPlayer(options);
        string summary=JsonUtility.ToJson(new BuildSummaryRecord{result=report.summary.result.ToString(),
            output=output,totalBytes=report.summary.totalSize,warnings=report.summary.totalWarnings,errors=report.summary.totalErrors,
            finishedAt=DateTime.Now.ToString("O")},true);
        File.WriteAllText(Path.Combine(Path.GetDirectoryName(output),"build-summary.json"),summary);
        if(report.summary.result!=BuildResult.Succeeded)throw new InvalidOperationException("Research player build failed: "+summary);
        Debug.Log("[ResearchProjectBuild] "+summary);
    }
    [Serializable] sealed class BuildSummaryRecord
    {
        public string result,output,finishedAt;public ulong totalBytes;public int warnings,errors;
    }
}
#endif
