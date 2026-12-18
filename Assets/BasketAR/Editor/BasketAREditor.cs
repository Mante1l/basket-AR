using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.XR.Management;
using Basket.FloorAR;

public static class BasketAREditor
{
    const string ScenePath="Assets/BasketAR/BasketAR.unity";
    const string SettingsPath="Assets/BasketAR/BasketXRSettings.asset";

    // Safe to run repeatedly. Only add this project's loaders/features, never replace settings.
    [InitializeOnLoadMethod]
    static void Schedule()
    {
        if(!Application.isBatchMode) EditorApplication.delayCall+=ConfigureWhenReady;
    }
    static void ConfigureWhenReady()
    {
        if(EditorApplication.isPlayingOrWillChangePlaymode)return;
        if(EditorApplication.isCompiling || EditorApplication.isUpdating)
        {EditorApplication.delayCall+=ConfigureWhenReady;return;}
        try {Configure();} catch(Exception e) {Debug.LogError("Basket AR setup: "+e.Message);}
    }
    [MenuItem("Basket AR/Configure mobile AR")]
    public static void Configure()
    {
        if(!EditorBuildSettings.TryGetConfigObject(XRGeneralSettings.k_SettingsKey,out XRGeneralSettingsPerBuildTarget settings) || !settings)
        {
            settings=AssetDatabase.LoadAssetAtPath<XRGeneralSettingsPerBuildTarget>(SettingsPath);
            if(!settings)
            {
                settings=ScriptableObject.CreateInstance<XRGeneralSettingsPerBuildTarget>();
                AssetDatabase.CreateAsset(settings,SettingsPath);
            }
            EditorBuildSettings.AddConfigObject(XRGeneralSettings.k_SettingsKey,settings,true);
        }
        ConfigureTarget(settings,BuildTargetGroup.Android,BuildTarget.Android,"UnityEngine.XR.ARCore.ARCoreLoader");
        ConfigureTarget(settings,BuildTargetGroup.iOS,BuildTarget.iOS,"UnityEngine.XR.ARKit.ARKitLoader");
        var type=TypeCache.GetTypesDerivedFrom<ScriptableRendererFeature>().FirstOrDefault(t=>t.Name=="ARBackgroundRendererFeature");
        if(type==null)throw new InvalidOperationException("AR Foundation URP background renderer unavailable.");
        foreach(string path in new[]{"Assets/Settings/Mobile_Renderer.asset","Assets/Settings/PC_Renderer.asset"})
        {
            var data=AssetDatabase.LoadAssetAtPath<UniversalRendererData>(path);
            if(!data)throw new InvalidOperationException("Missing URP renderer: "+path);
            if(data.rendererFeatures.Any(f=>f && f.GetType()==type))continue;
            var feature=(ScriptableRendererFeature)ScriptableObject.CreateInstance(type);
            feature.name="Basket AR camera background";feature.SetActive(true);
            AssetDatabase.AddObjectToAsset(feature,data);data.rendererFeatures.Add(feature);
            // Keep the serialized local IDs next to the feature list. Existing features retain their order.
            EditorUtility.SetDirty(feature);EditorUtility.SetDirty(data);AssetDatabase.SaveAssets();
            var so=new SerializedObject(data);var map=so.FindProperty("m_RendererFeatureMap");
            if(map!=null)
            {
                map.arraySize=data.rendererFeatures.Count;
                for(int i=0;i<map.arraySize;i++)
                    if(data.rendererFeatures[i] && AssetDatabase.TryGetGUIDAndLocalFileIdentifier(data.rendererFeatures[i],out string _,out long id))
                        map.GetArrayElementAtIndex(i).longValue=id;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
            EditorUtility.SetDirty(data);
        }
        AssetDatabase.SaveAssets();
    }
    static void ConfigureTarget(XRGeneralSettingsPerBuildTarget all,BuildTargetGroup group,BuildTarget target,string type)
    {
        try { Loader(all,group,type); }
        catch(Exception ex)
        {
            // Lack of the other OS build module must not disable Android / iOS or desktop preview.
            Debug.LogWarning("Basket AR: "+target+" loader not configured ("+ex.Message+"). "
                +(BuildPipeline.IsBuildTargetSupported(group,target)?"Rerun Basket AR/Configure mobile AR.":"Install its Unity build module before exporting to this platform."));
        }
    }
    public static bool HasPlatformLoader(BuildTargetGroup target)
    {
        if(!EditorBuildSettings.TryGetConfigObject(XRGeneralSettings.k_SettingsKey,out XRGeneralSettingsPerBuildTarget all)||!all)return false;
        var manager=all.ManagerSettingsForBuildTarget(target);
        string required=target==BuildTargetGroup.Android?"UnityEngine.XR.ARCore.ARCoreLoader":"UnityEngine.XR.ARKit.ARKitLoader";
        return manager && manager.activeLoaders.Any(l=>l&&l.GetType().FullName==required);
    }
    static void Loader(XRGeneralSettingsPerBuildTarget all,BuildTargetGroup target,string type)
    {
        if(!all.HasManagerSettingsForBuildTarget(target))
        {all.CreateDefaultManagerSettingsForBuildTarget(target);EditorUtility.SetDirty(all);}
        var manager=all.ManagerSettingsForBuildTarget(target);
        if(!manager)throw new InvalidOperationException("Missing XR manager: "+target);
        if(manager.activeLoaders.Any(l=>l&&l.GetType().FullName==type))return;
        if(!XRPackageMetadataStore.AssignLoader(manager,type,target))
            throw new InvalidOperationException("Cannot enable "+type+" for "+target+". Install the mobile build module and rerun Basket AR/Configure mobile AR.");
        EditorUtility.SetDirty(manager);EditorUtility.SetDirty(all);
    }
    [MenuItem("Basket AR/Open AR scene")]
    static void Open()
    {
        if(EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())EditorSceneManager.OpenScene(ScenePath);
    }
    // Pass this to -executeMethod on a clean batch import. Throws/nonzero rather than a false pass.
    [MenuItem("Basket AR/Validate scene and scoring")]
    public static void ValidateBatch()
    {
        if(!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())return;
        Configure();
        var scene=EditorSceneManager.OpenScene(ScenePath);
        var game=scene.GetRootGameObjects().Select(r=>r.GetComponent<BasketARGame>()).FirstOrDefault(g=>g);
        Check(game && game.hoopMesh && game.netMesh && game.ballMesh && game.ballMaterial && game.hoopAlbedo,"Missing referenced art or script.");
        Check(game.ballMaterial.shader.isSupported || SystemInfo.graphicsDeviceType==UnityEngine.Rendering.GraphicsDeviceType.Null,"Ball shader unsupported.");
        Check(EditorBuildSettings.scenes.Where(s=>s.enabled).First().path==ScenePath,"AR scene is not first.");
        Check(BasketCourt.MadeBasket(Vector3.up,Vector3.down,.255f,.11f),"Center shot not recognized.");
        Check(!BasketCourt.MadeBasket(Vector3.down,Vector3.up,.255f,.11f),"Upward shot scored.");
        Check(!BasketCourt.MadeBasket(Vector3.up+Vector3.right*.17f,Vector3.down+Vector3.right*.17f,.255f,.11f),"Outside shot scored.");
        Check(!BasketCourt.MadeBasket(new Vector3(0,.15f,0),new Vector3(0,.02f,0),.255f,.11f),"Partial crossing scored.");
        foreach(var pair in new[]{(BuildTargetGroup.Android,BuildTarget.Android),(BuildTargetGroup.iOS,BuildTarget.iOS)})
        {
            bool enabled=HasPlatformLoader(pair.Item1);
            Debug.Log("BASKET_AR_TARGET "+pair.Item1+" loader="+enabled+" module="+BuildPipeline.IsBuildTargetSupported(pair.Item1,pair.Item2));
            if(BuildPipeline.IsBuildTargetSupported(pair.Item1,pair.Item2))Check(enabled,"Missing XR loader for installed "+pair.Item2);
        }
        Debug.Log("BASKET_AR_VALIDATION_OK: scene, original meshes, URP background and score geometry validated. See BASKET_AR_TARGET for each mobile platform.");
    }
    static void Check(bool v,string message){if(!v)throw new InvalidOperationException(message);}
}
public sealed class BasketARBuildGuard : UnityEditor.Build.IPreprocessBuildWithReport
{
    public int callbackOrder => -90;
    public void OnPreprocessBuild(UnityEditor.Build.Reporting.BuildReport report)
    {
        var g=BuildPipeline.GetBuildTargetGroup(report.summary.platform);
        if(g!=BuildTargetGroup.Android && g!=BuildTargetGroup.iOS)return;
        if(!BasketAREditor.HasPlatformLoader(g))
            throw new UnityEditor.Build.BuildFailedException("Basket AR: mobile XR loader is missing for "+g+". Install its build module, then use Basket AR/Configure mobile AR.");
    }
}