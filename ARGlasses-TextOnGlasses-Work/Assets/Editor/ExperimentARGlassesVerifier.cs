using System;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using Experiment1;
using Experiment1.ARGlasses;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Rendering;
using UnityEngine.XR.ARSubsystems;
using Object = UnityEngine.Object;

[InitializeOnLoad]
public static class ExperimentARGlassesVerifier
{
    static ExperimentARGlassesVerifier() { EditorApplication.playModeStateChanged += Changed; }
    private static int phase;
    private static double deadline, finishStart;
    private static InterventionController controller;
    private static HealthBehaviorAnimationController dog;
    private static GlassesTextPresenter presenter;
    private static Button[] buttons;
    private static string csv, failure;
    private static Task<string> delivery;
    private static string[] messages;
    private static readonly string[] Expected = { "waiting_shown", "notification_received", "prompt_shown", "accepted", "exercise_shown", "exercise_completed", "finish_shown", "waiting_returned", "notification_received", "prompt_shown", "declined", "finish_shown", "waiting_returned" };
    [MenuItem("Tools/Experiment 1/AR Glasses/Verify Editor Flow")]
    public static void Start()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new Exception("Stop Play first.");
        File.WriteAllText("Library/ExperimentARGlasses-result.txt", "RUNNING");
        File.WriteAllText("Library/ExperimentARGlasses-trace.txt", "Start\n");
        var textScene = EditorSceneManager.OpenScene("Assets/Experiment/Scenes/Experiment1Text.unity");
        var sourceCanvas = Object.FindAnyObjectByType<InterventionUIController>().transform;
        messages = new[] { "WaitingPanel", "PromptPanel", "ExercisePanel", "FinishPanel" }
            .Select(name => sourceCanvas.Find(name + "/MessageText").GetComponent<Text>().text).ToArray();
        ExperimentARGlassesSetup.ConfigureScene();
        var data = new SerializedObject(Object.FindAnyObjectByType<GlassesTextPresenter>());
        for (int i = 0; i < 4; i++) Require(data.FindProperty("messages").GetArrayElementAtIndex(i).stringValue == messages[i], "Text differs from text condition.");
        var stateData = new SerializedObject(Object.FindAnyObjectByType<InterventionController>());
        Require(stateData.FindProperty("finishDisplaySeconds").floatValue == 23f, "Finish must be 23 seconds.");
        SessionState.SetBool("ARGlassesVerify", true);
        SessionState.SetString("ARGlassesFailure", "");
        EditorApplication.isPlaying = true;
    }
    private static void Changed(PlayModeStateChange change)
    {
        File.AppendAllText("Library/ExperimentARGlasses-trace.txt", change + " active=" + SessionState.GetBool("ARGlassesVerify", false) + "\n");
        if (!SessionState.GetBool("ARGlassesVerify", false)) return;
        if (change == PlayModeStateChange.EnteredPlayMode)
        {
            var data = new SerializedObject(Object.FindAnyObjectByType<GlassesTextPresenter>());
            messages = Enumerable.Range(0, 4).Select(i => data.FindProperty("messages").GetArrayElementAtIndex(i).stringValue).ToArray();
            Application.runInBackground = true;
            phase = 0; deadline = EditorApplication.timeSinceStartup + 15;
            EditorApplication.update += Tick;
        }
        if (change == PlayModeStateChange.EnteredEditMode && SessionState.GetBool("ARGlassesVerify", false))
        {
            csv = SessionState.GetString("ARGlassesCsv", "");
            failure = SessionState.GetString("ARGlassesFailure", ""); if (failure == "") failure = null;
            SessionState.SetBool("ARGlassesVerify", false);
            EditorApplication.playModeStateChanged -= Changed;
            if (failure == null)
            {
                try
                {
                    var events = File.ReadAllLines(csv).Skip(1).Select(line => line.Substring(line.IndexOf(',') + 1)).ToArray();
                    Require(events.SequenceEqual(Expected), "CSV order: " + string.Join(",", events));
                    foreach (var line in File.ReadAllLines(csv).Skip(1)) DateTimeOffset.Parse(line.Substring(0, line.IndexOf(',')));
                    using (File.Open(csv, FileMode.Open, FileAccess.Read, FileShare.None)) { }
                }
                catch (Exception error) { failure = error.ToString(); }
            }
            var report = failure == null ? "PASS: source texts; 23-second Finish both paths; actual TCP; existing button callbacks; six dog behaviors; marker loss/reacquisition without animation reset; world pose independent of camera; exact 13-event CSV and timestamp parsing.\nNOT VERIFIED: XREAL hardware, physical marker, native phone controls, visual readability.\nCSV: " + csv : "FAIL: " + failure;
            File.WriteAllText("Library/ExperimentARGlasses-result.txt", report);
            Debug.Log(report);
            if (Environment.GetCommandLineArgs().Contains("-executeMethod")) EditorApplication.Exit(failure == null ? 0 : 1);
        }
    }
    private static void Tick()
    {
        try
        {
            if (EditorApplication.timeSinceStartup > deadline) throw new Exception("Timeout at phase " + phase);
            switch (phase)
            {
                case 0:
                    File.AppendAllText("Library/ExperimentARGlasses-trace.txt", "Tick started\n");
                    controller = Object.FindAnyObjectByType<InterventionController>();
                    dog = Object.FindAnyObjectByType<HealthBehaviorAnimationController>();
                    presenter = Object.FindAnyObjectByType<GlassesTextPresenter>();
                    var phone = new SerializedObject(Object.FindAnyObjectByType<GlassesPhoneControls>());
                    buttons = Enumerable.Range(0, 3).Select(i => (Button)phone.FindProperty("buttons").GetArrayElementAtIndex(i).objectReferenceValue).ToArray();
                    csv = Object.FindAnyObjectByType<ExperimentLogger>().LogFilePath;
                    Require(File.Exists(csv), "No CSV.");
                    Check(InterventionState.Waiting, "my_pome_idle");
                    TestPlacement();
                    delivery = Send(); phase = 1; break;
                case 1:
                    if (controller.State != InterventionState.Prompt) break;
                    if (!delivery.IsCompleted) break;
                    Require(delivery.Result.StartsWith("QUEUED SHOW_NOTIFICATION"), "TCP not acknowledged.");
                    Check(InterventionState.Prompt, "my_pome_walk_request");
                    if (dog.IsTransitioning) break;
                    CaptureWorld();
                    buttons[0].onClick.Invoke(); phase = 2; break;
                case 2:
                    Check(InterventionState.Exercise, "my_pome_happy");
                    if (dog.IsTransitioning) break;
                    buttons[2].onClick.Invoke(); finishStart = EditorApplication.timeSinceStartup;
                    deadline = finishStart + 28; phase = 3; break;
                case 3:
                    if (controller.State == InterventionState.Finish) { Check(InterventionState.Finish, "my_pome_very_happy"); break; }
                    Require(EditorApplication.timeSinceStartup - finishStart >= 22.9, "Finish too short.");
                    Check(InterventionState.Waiting, "my_pome_1");
                    if (dog.IsTransitioning) break;
                    delivery = Send(); deadline = EditorApplication.timeSinceStartup + 15; phase = 4; break;
                case 4:
                    if (controller.State != InterventionState.Prompt) break;
                    Check(InterventionState.Prompt, "my_pome_walk_request");
                    if (dog.IsTransitioning || !delivery.IsCompleted) break;
                    Require(delivery.Result.StartsWith("QUEUED SHOW_NOTIFICATION"), "Second TCP not acknowledged.");
                    buttons[1].onClick.Invoke(); finishStart = EditorApplication.timeSinceStartup;
                    deadline = finishStart + 28; phase = 5; break;
                case 5:
                    if (controller.State == InterventionState.Finish) { Check(InterventionState.Finish, "my_pome_sleepy"); break; }
                    Require(EditorApplication.timeSinceStartup - finishStart >= 22.9, "Decline Finish too short.");
                    Check(InterventionState.Waiting, "my_pome_1");
                    if (dog.IsTransitioning) break;
                    Finish(); break;
            }
        }
        catch (Exception error) { failure = error.ToString(); Finish(); }
    }
    private static void Finish()
    {
        SessionState.SetString("ARGlassesCsv", csv ?? "");
        SessionState.SetString("ARGlassesFailure", failure ?? "");
        EditorApplication.update -= Tick; EditorApplication.isPlaying = false;
    }
    private static void Check(InterventionState state, string behavior)
    {
        Require(dog.transform.parent.name == "Dog Size Root" && Vector3.Distance(dog.transform.parent.lossyScale, Vector3.one * 0.33f) < 0.0001f, "Dog physical scale must match reference DogRoot (0.33)." );
        Require(controller.State == state, "Unexpected state " + controller.State);
        var phone = new SerializedObject(Object.FindAnyObjectByType<GlassesPhoneControls>());
        var panels = phone.FindProperty("panels");
        for (int i = 0; i < panels.arraySize; i++)
        {
            var panel = (GameObject)panels.GetArrayElementAtIndex(i).objectReferenceValue;
            Require(!panel.transform.Find("MessageText").gameObject.activeSelf, "Phone message must be hidden.");
        }
        Require(presenter.CurrentText == messages[(int)state], "Presented text mismatch.");
        if (!dog.IsTransitioning) Require(dog.CurrentBehaviorName == behavior, "Dog mismatch: " + dog.CurrentBehaviorName + " expected " + behavior);
    }
    private static void TestPlacement()
    {
        var placement = Object.FindAnyObjectByType<GlassesMarkerPlacement>();
        var data = new SerializedObject(placement);
        var root = (Transform)data.FindProperty("placementRoot").objectReferenceValue;
        var canvas = (Canvas)data.FindProperty("textCanvas").objectReferenceValue;
        Require(!placement.HasPlacement && !canvas.enabled, "Visible before marker.");
        var id = new TrackableId(1, 1); var pose = new Pose(new Vector3(0, -0.5f, 2), Quaternion.identity);
        string before = dog.CurrentBehaviorName;
        for (int i = 0; i < 3; i++) placement.ProcessObservation(id, "dog_pome_marker", TrackingState.Tracking, pose);
        Require(placement.HasPlacement && canvas.enabled && Vector3.Distance(root.position, pose.position) < 0.001f, "First placement failed.");
        var moved = new Pose(new Vector3(1, -0.5f, 2), Quaternion.identity);
        placement.ProcessObservation(id, "dog_pome_marker", TrackingState.Tracking, moved);
        Require(Vector3.Distance(root.position, pose.position) < 0.001f, "Continuous tracking jitter moved dog.");
        var camera = Camera.main; var previous = camera.transform.position;
        camera.transform.position += Vector3.right;
        Require(Vector3.Distance(root.position, pose.position) < 0.001f, "Dog follows head.");
        camera.transform.position = previous;
        placement.ProcessObservation(id, "dog_pome_marker", TrackingState.Limited, moved);
        Require(canvas.enabled && Vector3.Distance(root.position, pose.position) < 0.001f, "Lost marker hid/moved dog.");
        for (int i = 0; i < 3; i++) placement.ProcessObservation(id, "dog_pome_marker", TrackingState.Tracking, moved);
        Require(Vector3.Distance(root.position, moved.position) < 0.001f, "Reacquisition failed.");
        Require(dog.CurrentBehaviorName == before, "Placement reset animation.");
        placement.ProcessObservation(id, "dog_pome_marker", TrackingState.Limited, pose);
        for (int i = 0; i < 3; i++) placement.ProcessObservation(id, "dog_pome_marker", TrackingState.Tracking, pose);
    }
    private static void CaptureWorld()
    {
        var camera = Camera.main;
        var target = RenderTexture.GetTemporary(1024, 1024, 24);
        var previousTarget = camera.targetTexture;
        var previousActive = RenderTexture.active;
        var image = new Texture2D(1024, 1024, TextureFormat.RGB24, false);
        try
        {
            Canvas.ForceUpdateCanvases();
            var request = new RenderPipeline.StandardRequest { destination = target };
            if (RenderPipeline.SupportsRenderRequest(camera, request)) RenderPipeline.SubmitRenderRequest(camera, request);
            else { camera.targetTexture = target; camera.Render(); }
            RenderTexture.active = target;
            image.ReadPixels(new Rect(0, 0, 1024, 1024), 0, 0); image.Apply();
            File.WriteAllBytes("Library/ExperimentARGlasses-prompt.png", image.EncodeToPNG());
        }
        finally
        {
            camera.targetTexture = previousTarget; RenderTexture.active = previousActive;
            RenderTexture.ReleaseTemporary(target); Object.DestroyImmediate(image);
        }
    }
    private static Task<string> Send() => Task.Run(() =>
    {
        using var client = new TcpClient(); client.Connect("127.0.0.1", 5055);
        using var stream = client.GetStream(); stream.ReadTimeout = 3000;
        var bytes = Encoding.ASCII.GetBytes("SHOW_NOTIFICATION\n"); stream.Write(bytes, 0, bytes.Length);
        using var reader = new StreamReader(stream); return reader.ReadLine();
    });
    private static void Require(bool value, string message) { if (!value) throw new Exception(message); }
}



