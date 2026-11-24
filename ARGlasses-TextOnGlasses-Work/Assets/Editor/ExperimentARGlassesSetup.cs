using System;
using System.IO;
using System.Linq;
using Experiment1;
using Experiment1.ARGlasses;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.UI;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;
using Unity.XR.CoreUtils;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

public static class ExperimentARGlassesSetup
{
    public const string ScenePath = "Assets/Experiment/Scenes/Experiment1ARGlasses.unity";
    [MenuItem("Tools/Experiment 1/AR Glasses/Create Scene")]
    public static void CreateScene()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Stop Play first.");
        if (File.Exists(ScenePath)) throw new InvalidOperationException("AR glasses scene already exists; open it instead of overwriting.");
        if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        AssetDatabase.CopyAsset("Assets/Experiment/Scenes/Experiment1Text.unity", ScenePath);
        var scene = EditorSceneManager.OpenScene(ScenePath);
        var controller = Object.FindAnyObjectByType<InterventionController>();
        var canvas = Object.FindAnyObjectByType<InterventionUIController>().GetComponent<Canvas>();
        var panels = new[] { "WaitingPanel", "PromptPanel", "ExercisePanel", "FinishPanel" }
            .Select(name => canvas.transform.Find(name).gameObject).ToArray();
        var messages = panels.Select(panel => panel.transform.Find("MessageText").GetComponent<Text>().text).ToArray();
        var buttons = new[] { panels[1].transform.Find("AcceptButton").GetComponent<Button>(),
            panels[1].transform.Find("DeclineButton").GetComponent<Button>(),
            panels[2].transform.Find("CompleteButton").GetComponent<Button>() };
        Object.DestroyImmediate(canvas.GetComponent<InterventionUIController>());
        foreach (var panel in panels) panel.transform.Find("MessageText").gameObject.SetActive(false);
        canvas.name = "BeamProControlsPreview";
        canvas.targetDisplay = 1;
        var phone = controller.gameObject.AddComponent<GlassesPhoneControls>();
        var phoneData = new SerializedObject(phone);
        Ref(phoneData, "controller", controller); Ref(phoneData, "previewCanvas", canvas);
        Refs(phoneData, "panels", panels); Refs(phoneData, "buttons", buttons);
        Strings(phoneData, "messages", messages);
        Strings(phoneData, "captions", buttons.Select(button => button.GetComponentInChildren<Text>(true).text).ToArray());
        Vectors(phoneData, "buttonPositions", buttons.Select(button => button.GetComponent<RectTransform>().anchoredPosition).ToArray());
        Vectors(phoneData, "buttonSizes", buttons.Select(button => button.GetComponent<RectTransform>().sizeDelta).ToArray());
        phoneData.ApplyModifiedPropertiesWithoutUndo();
        var stateData = new SerializedObject(controller);
        stateData.FindProperty("finishDisplaySeconds").floatValue = 23;
        stateData.ApplyModifiedPropertiesWithoutUndo();

        var camera = Object.FindAnyObjectByType<Camera>();
        camera.backgroundColor = Color.clear;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.nearClipPlane = 0.05f;
        var originObject = new GameObject("XREAL XR Origin", typeof(XROrigin), typeof(ARTrackedImageManager));
        var offset = new GameObject("Camera Offset"); offset.transform.SetParent(originObject.transform, false);
        camera.transform.SetParent(offset.transform, false);
        camera.transform.localPosition = Vector3.zero; camera.transform.localRotation = Quaternion.identity;
        var origin = originObject.GetComponent<XROrigin>();
        origin.Camera = camera; origin.CameraFloorOffsetObject = offset;
        origin.RequestedTrackingOriginMode = XROrigin.TrackingOriginMode.Device;
        origin.CameraYOffset = 0;
        camera.gameObject.AddComponent<ARCameraManager>();
        var pose = camera.gameObject.AddComponent<TrackedPoseDriver>();
        pose.positionInput = new InputActionProperty(new InputAction("HMD Position", InputActionType.Value, "<XRHMD>/centerEyePosition", expectedControlType: "Vector3"));
        pose.rotationInput = new InputActionProperty(new InputAction("HMD Rotation", InputActionType.Value, "<XRHMD>/centerEyeRotation", expectedControlType: "Quaternion"));
        new GameObject("AR Session", typeof(ARSession), typeof(ARInputManager));
        var manager = originObject.GetComponent<ARTrackedImageManager>();
        manager.referenceLibrary = AssetDatabase.LoadAssetAtPath<XRReferenceImageLibrary>("Assets/Markers/DogMarkerReferenceImageLibrary.asset");
        if (manager.referenceLibrary == null || manager.referenceLibrary.count == 0) throw new InvalidOperationException("Existing marker library missing.");
        manager.requestedMaxNumberOfMovingImages = 1;

        var root = new GameObject("Dog And Text Placement Root");
        root.transform.SetParent(originObject.transform, false);
        var dog = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Dog_Pomeranian/Base/Pomeranian.prefab"));
        dog.transform.SetParent(root.transform, false);
        dog.transform.localPosition = Vector3.zero;
        ApplyReferenceDogScale(dog.transform);
        if (dog.GetComponentInChildren<Animator>(true) == null) dog.AddComponent<Animator>();
        var health = dog.AddComponent<HealthBehaviorAnimationController>();
        var dogData = new SerializedObject(health);
        Ref(dogData, "targetAnimator", dog.GetComponentInChildren<Animator>(true));
        dogData.FindProperty("interventionControlled").boolValue = true;
        dogData.FindProperty("maximumBoundaryWait").floatValue = 0.25f;
        dogData.FindProperty("idlePauseSeconds").floatValue = 0.1f;
        string[] properties = { "idleController", "walkRequestController", "happyController", "veryHappyController", "sleepyController", "interventionRestingController" };
        string[] names = { "phase_1/my_pome_idle", "phase_1/my_pome_walk_request", "phase_1/my_pome_happy", "phase_1/my_pome_very_happy", "phase_1/my_pome_sleepy", "my_pome_1" };
        for (int i = 0; i < properties.Length; i++)
            Ref(dogData, properties[i], AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>("Assets/Dog_Pomeranian/Animator/" + names[i] + ".controller"));
        var idlePath = AssetDatabase.GUIDToAssetPath("c0cf8bcb6cf69634f8473cdcf2914d45");
        Ref(dogData, "transitionIdleClip", AssetDatabase.LoadAllAssetsAtPath(idlePath).OfType<AnimationClip>()
            .First(clip => AssetDatabase.TryGetGUIDAndLocalFileIdentifier(clip, out string guid, out long id) && id == 1827226128182048838));
        dogData.ApplyModifiedPropertiesWithoutUndo();
        var bridgeData = new SerializedObject(controller.gameObject.AddComponent<ExperimentInterventionDogBridge>());
        Ref(bridgeData, "controller", controller); Ref(bridgeData, "dog", health); bridgeData.ApplyModifiedPropertiesWithoutUndo();

        var panelObject = new GameObject("Glasses Foot Panel", typeof(RectTransform), typeof(Canvas), typeof(Image), typeof(GlassesTextPresenter));
        panelObject.transform.SetParent(root.transform, false);
        var textCanvas = panelObject.GetComponent<Canvas>(); textCanvas.renderMode = RenderMode.WorldSpace; textCanvas.worldCamera = camera;
        panelObject.GetComponent<Image>().color = new Color(0.06f, 0.08f, 0.12f, 0.85f);
        panelObject.GetComponent<Image>().raycastTarget = false;
        var messageObject = new GameObject("MessageText", typeof(RectTransform), typeof(Text)); messageObject.transform.SetParent(panelObject.transform, false);
        var message = messageObject.GetComponent<Text>();
        message.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        message.alignment = TextAnchor.MiddleCenter; message.color = Color.white; message.raycastTarget = false;
        var presenterData = new SerializedObject(panelObject.GetComponent<GlassesTextPresenter>());
        Ref(presenterData, "controller", controller); Ref(presenterData, "message", message);
        Ref(presenterData, "placementRoot", root.transform); Ref(presenterData, "viewingCamera", camera);
        Strings(presenterData, "messages", messages); presenterData.ApplyModifiedPropertiesWithoutUndo();
        var placement = originObject.AddComponent<GlassesMarkerPlacement>();
        var placementData = new SerializedObject(placement);
        Ref(placementData, "imageManager", manager); Ref(placementData, "placementRoot", root.transform);
        Ref(placementData, "viewingCamera", camera); Ref(placementData, "textCanvas", textCanvas);
        Refs(placementData, "dogRenderers", dog.GetComponentsInChildren<Renderer>(true)); placementData.ApplyModifiedPropertiesWithoutUndo();
        foreach (var renderer in dog.GetComponentsInChildren<Renderer>(true)) renderer.enabled = false;
        textCanvas.enabled = false;
        var light = new GameObject("Dog Light", typeof(Light)).GetComponent<Light>();
        light.type = LightType.Directional; light.intensity = 1.2f; light.transform.rotation = Quaternion.Euler(45, -30, 0);
        RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = new Color(0.65f, 0.65f, 0.65f);
        EditorSceneManager.SaveScene(scene);
        ConfigureScene();
        AssetDatabase.SaveAssets();
        File.WriteAllText("Library/ExperimentARGlasses-setup.txt", "PASS: created " + ScenePath + "; texts and buttons copied from text scene; Finish=23s; XREAL reference library retained.");
    }
    [MenuItem("Tools/Experiment 1/AR Glasses/Open Scene")]
    public static void OpenScene() => EditorSceneManager.OpenScene(ScenePath);
    public static void ConfigureScene()
    {
        var scene = EditorSceneManager.OpenScene(ScenePath);
        var canvas = Object.FindAnyObjectByType<GlassesPhoneControls>();
        var phoneData = new SerializedObject(canvas);
        ((Canvas)phoneData.FindProperty("previewCanvas").objectReferenceValue).targetDisplay = 1;
        var textData = new SerializedObject(Object.FindAnyObjectByType<GlassesTextPresenter>());
        var phoneMessages = Enumerable.Range(0, 4).Select(i => textData.FindProperty("messages").GetArrayElementAtIndex(i).stringValue).ToArray();
        Strings(phoneData, "messages", phoneMessages);
        phoneData.ApplyModifiedPropertiesWithoutUndo();
        for (int i = 0; i < 4; i++)
        {
            var panel = (GameObject)phoneData.FindProperty("panels").GetArrayElementAtIndex(i).objectReferenceValue;
            var label = panel.transform.Find("MessageText").GetComponent<Text>();
            label.text = phoneMessages[i];
            label.gameObject.SetActive(false);
        }

        var health = Object.FindAnyObjectByType<HealthBehaviorAnimationController>();
        ApplyReferenceDogScale(health.transform);
        var animator = health.GetComponentInChildren<Animator>(true);
        if (animator == null) animator = health.gameObject.AddComponent<Animator>();
        var dogData = new SerializedObject(health); Ref(dogData, "targetAnimator", animator); dogData.ApplyModifiedPropertiesWithoutUndo();
        var pose = Camera.main.GetComponent<TrackedPoseDriver>();
        pose.trackingStateInput = new InputActionProperty(new InputAction("HMD Tracking State", InputActionType.Value, "<XRHMD>/trackingState", expectedControlType: "Integer"));
        EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene);
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
    }
    // Match the reference project's DogRoot: keep physical size outside the animated model.
    private static void ApplyReferenceDogScale(Transform dog)
    {
        var scaleRoot = dog.parent;
        if (scaleRoot == null || scaleRoot.name != "Dog Size Root")
        {
            var previousParent = dog.parent;
            scaleRoot = new GameObject("Dog Size Root").transform;
            scaleRoot.SetParent(previousParent, false);
            dog.SetParent(scaleRoot, false);
        }
        scaleRoot.localPosition = Vector3.zero;
        scaleRoot.localRotation = Quaternion.identity;
        scaleRoot.localScale = Vector3.one * 0.33f;
        dog.localScale = Vector3.one;
    }
    public static void Ref(SerializedObject data, string property, Object value) => data.FindProperty(property).objectReferenceValue = value;
    private static void Refs(SerializedObject data, string name, Object[] values)
    { var p = data.FindProperty(name); p.arraySize = values.Length; for (int i = 0; i < values.Length; i++) p.GetArrayElementAtIndex(i).objectReferenceValue = values[i]; }
    private static void Strings(SerializedObject data, string name, string[] values)
    { var p = data.FindProperty(name); p.arraySize = values.Length; for (int i = 0; i < values.Length; i++) p.GetArrayElementAtIndex(i).stringValue = values[i]; }
    private static void Vectors(SerializedObject data, string name, Vector2[] values)
    { var p = data.FindProperty(name); p.arraySize = values.Length; for (int i = 0; i < values.Length; i++) p.GetArrayElementAtIndex(i).vector2Value = values[i]; }
}


