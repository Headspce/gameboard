using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Creates the minimal TV Static prototype scene: one GameObject carrying
/// TVPrototype (which builds the entire UI in code at runtime), plus a
/// plain main camera. Saves to Assets/Scenes/TVPrototype.unity and makes it
/// the ONLY enabled build scene, so the TV build never touches GameBoard.
/// Invoked from CI via BuildTVScript.BuildAndroid.
/// </summary>
public static class BuildTVScene
{
    public const string ScenePath = "Assets/Scenes/TVPrototype.unity";

    public static void Build()
    {
        Directory.CreateDirectory("Assets/Scenes");
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        var camGo = new GameObject("Main Camera");
        camGo.tag = "MainCamera";
        var cam = camGo.AddComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.04f, 0.04f, 0.07f);
        SceneManager.MoveGameObjectToScene(camGo, scene);

        var tvGo = new GameObject("TVPrototype");
        tvGo.AddComponent<TVPrototype>();
        SceneManager.MoveGameObjectToScene(tvGo, scene);

        EditorSceneManager.SaveScene(scene, ScenePath);
        EditorBuildSettings.scenes = new[]
        {
            new EditorBuildSettingsScene(ScenePath, true),
        };
        Debug.Log("BuildTVScene: saved " + ScenePath);
    }
}
