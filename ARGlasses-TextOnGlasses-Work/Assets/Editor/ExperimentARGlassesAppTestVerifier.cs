using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Experiment1;
using Experiment1.ARGlasses;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.XR.ARSubsystems;

[InitializeOnLoad]
public static class ExperimentARGlassesAppTestVerifier
{
    private const string ResultPath = "Library/ExperimentARGlassesAppTest-result.txt";
    private static readonly List<string> Events = new();
    private static GlassesNotificationFlow flow;
    private static InterventionController controller;
    private static GlassesMarkerPlacement placement;
    private static GlassesTextPresenter presenter;
    private static Canvas textCanvas;
    private static int stage;
    private static double deadline;

    static ExperimentARGlassesAppTestVerifier() => EditorApplication.playModeStateChanged += OnPlayMode;

    public static void Start()
    {
        File.WriteAllText(ResultPath, "RUNNING");
        EditorSceneManager.OpenScene("Assets/Experiment/Scenes/Experiment1ARGlassesAppTest.unity");
        SessionState.SetBool("ARAppTestActive", true);
        SessionState.SetString("ARAppTestFailure", "");
        EditorApplication.isPlaying = true;
    }
    private static void OnPlayMode(PlayModeStateChange change)
    {
        if (!SessionState.GetBool("ARAppTestActive", false)) return;
        if (change == PlayModeStateChange.EnteredPlayMode)
        {
            Application.runInBackground = true;
            Events.Clear(); stage = 0; deadline = EditorApplication.timeSinceStartup + 30;
            flow = UnityEngine.Object.FindAnyObjectByType<GlassesNotificationFlow>();
            controller = UnityEngine.Object.FindAnyObjectByType<InterventionController>();
            placement = UnityEngine.Object.FindAnyObjectByType<GlassesMarkerPlacement>();
            presenter = UnityEngine.Object.FindAnyObjectByType<GlassesTextPresenter>();
            if (controller != null) controller.ExperimentEvent += Record;
            EditorApplication.update += Tick;
        }
        if (change == PlayModeStateChange.EnteredEditMode)
        {
            SessionState.SetBool("ARAppTestActive", false);
            string failure = SessionState.GetString("ARAppTestFailure", "");
            File.WriteAllText(ResultPath, string.IsNullOrEmpty(failure)
                ? "PASS: pre-scan visibility, notification gating and event order, open, intervention, reset, and repeat notification. Android native UI and real hardware are not tested."
                : "FAIL: " + failure);
            if (Application.isBatchMode) EditorApplication.Exit(string.IsNullOrEmpty(failure) ? 0 : 1);
        }
    }
    private static void Record(string name, DateTimeOffset time) => Events.Add(name);
    private static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }
    private static void Receive(string command) => typeof(GlassesNotificationFlow)
        .GetMethod("Receive", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(flow, new object[] { command, DateTimeOffset.Now });
    private static void PressOpen() => SendSignal("OpenPressed");
    private static void SendSignal(string kind)
    {
        var type = typeof(GlassesNotificationFlow);
        var signalType = type.GetNestedType("Signal", BindingFlags.NonPublic);
        var kindType = type.GetNestedType("SignalKind", BindingFlags.NonPublic);
        var signal = Activator.CreateInstance(signalType);
        signalType.GetField("Kind").SetValue(signal, Enum.Parse(kindType, kind));
        signalType.GetField("Time").SetValue(signal, DateTimeOffset.Now);
        signalType.GetField("Generation").SetValue(signal, type.GetField("generation", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(flow));
        var queue = type.GetField("signals", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(flow);
        queue.GetType().GetMethod("Enqueue").Invoke(queue, new[] { signal });
    }
    private static void Tick()
    {
        try
        {
            Require(EditorApplication.timeSinceStartup < deadline, "Timed out.");
            Require(flow != null && controller != null && placement != null, "Missing scene components.");
            switch (stage)
            {
                case 0:
                    Require(UnityEngine.Object.FindAnyObjectByType<HealthBehaviorInputUI>() == null,
                        "Legacy health input UI must not be created in the app test scene.");
                    textCanvas = (Canvas)new SerializedObject(placement).FindProperty("textCanvas").objectReferenceValue;
                    var id = new TrackableId(1, 1);
                    for (int i = 0; i < 3; i++) placement.ProcessObservation(id, "dog_pome_marker", TrackingState.Tracking, new Pose(Vector3.zero, Quaternion.identity));
                    Require(placement.HasPlacement && !textCanvas.enabled, "Pre-scan should retain placement but hide text.");
                    SendSignal("PlacementRetry"); stage = 9; break;
                case 1:
                    if (!Events.Contains("notification_screen_shown")) return;
                    Require(controller.State == InterventionState.Waiting && !textCanvas.enabled, "Notification must not start proposal.");
                    Receive("SHOW_NOTIFICATION"); PressOpen(); stage++; break;
                case 2:
                    if (!Events.Contains("app_screen_shown")) return;
                    Require(controller.State == InterventionState.Prompt && textCanvas.enabled, "Opening should reveal proposal.");
                    Require((presenter.CurrentOffset - new Vector3(0, .25f, .03f)).sqrMagnitude < 1e-8f, "Proposal position incorrect.");
                    presenter.SetDisplayScale(.42f);
                    Require(Events.IndexOf("notification_screen_shown") < Events.IndexOf("app_open_pressed") &&
                        Events.IndexOf("app_open_pressed") < Events.IndexOf("app_screen_shown"), "Incorrect event order.");
                    Require(Events.Contains("notification_ignored_busy"), "Duplicate notification not ignored.");
                    var positionRoot = (Transform)new SerializedObject(placement).FindProperty("placementRoot").objectReferenceValue;
                    var fixedPosition = positionRoot.position;
                    var controls = UnityEngine.Object.FindAnyObjectByType<GlassesPhoneControls>();
                    var dog = UnityEngine.Object.FindAnyObjectByType<HealthBehaviorAnimationController>();
                    Require(controls != null && dog != null && dog.transform.parent.name == "Dog Rotation Adjustment", "Dog rotation pivot missing.");
                    var pivot = dog.transform.parent;
                    var originalDogRotation = dog.transform.localRotation;
                    var originalTextPosition = presenter.transform.position;
                    controls.SetDogRotation(new Vector3(10, -25, 15));
                    Require(Quaternion.Angle(pivot.localRotation, Quaternion.Euler(10, -25, 15)) < .01f &&
                        Quaternion.Angle(dog.transform.localRotation, originalDogRotation) < .01f,
                        "Dog angle must adjust the pivot without changing the original dog rotation.");
                    Require(positionRoot.position == fixedPosition && presenter.transform.position == originalTextPosition,
                        "Dog rotation must not move the placement or text panel.");
                    controls.SetDogRotation(Vector3.zero);
                    positionRoot.localPosition += Vector3.one;
                    typeof(GlassesMarkerPlacement).GetMethod("LateUpdate", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(placement, null);
                    Require(positionRoot.position == fixedPosition, "Locked placement was not restored.");
                    var otherId = new TrackableId(8, 8);
                    placement.ProcessObservation(new TrackableId(2, 2), "dog_pome_marker", TrackingState.None, new Pose(Vector3.one, Quaternion.identity));
                    for (int i = 0; i < 3; i++) placement.ProcessObservation(otherId, "dog_pome_marker", TrackingState.Tracking, new Pose(Vector3.one, Quaternion.identity));
                    Require(positionRoot.position == fixedPosition, "Placement moved after reacquisition with another trackable ID.");
                    flow.BeginReposition(); stage = 11; break;
                case 3:
                    Require(controller.State == InterventionState.Waiting && !textCanvas.enabled && placement.HasPlacement,
                        "Reset should hide content, reset state, and retain tracking placement.");
                    Require(Events.Contains("experiment_reset"), "Missing reset event.");
                    Receive("SHOW_NOTIFICATION"); stage++; break;
                case 4:
                    if (Events.FindAll(e => e == "notification_screen_shown").Count < 2) return;
                    PressOpen(); stage++; break;
                case 5:
                    if (controller.State != InterventionState.Prompt) return;
                    Require(Mathf.Approximately(presenter.CurrentScale, .42f), "Proposal scale should be retained separately.");
                    controller.Decline(); stage++; break;
                case 6:
                    if (controller.State != InterventionState.Finish) return;
                    Require((presenter.CurrentOffset - new Vector3(0, .24f, .04f)).sqrMagnitude < 1e-8f && Mathf.Approximately(presenter.CurrentScale, .5f), "Decline profile incorrect.");
                    typeof(InterventionController).GetField("finishDeadline", BindingFlags.Instance | BindingFlags.NonPublic)
                        .SetValue(controller, 0d);
                    stage++; break;
                case 7:
                    if (!Events.Contains("experiment_auto_reset")) return;
                    Require(controller.State == InterventionState.Waiting && !textCanvas.enabled && placement.HasPlacement,
                        "Automatic reset should hide content and retain placement.");
                    Receive("SHOW_NOTIFICATION"); stage++; break;
                case 8:
                    if (Events.FindAll(e => e == "notification_screen_shown").Count < 3) return;
                    Finish(null); break;
                case 9:
                    if (placement.HasPlacement) return;
                    var secondId = new TrackableId(2, 2);
                    for (int i = 0; i < 3; i++) placement.ProcessObservation(secondId, "dog_pome_marker", TrackingState.Tracking, new Pose(Vector3.zero, Quaternion.identity));
                    Require(placement.HasPlacement && !textCanvas.enabled, "Retry should reacquire marker without showing text.");
                    SendSignal("PlacementDone"); stage = 10; break;
                case 10:
                    if (!Events.Contains("experiment_reset")) return;
                    Receive("SHOW_NOTIFICATION"); stage = 1; break;
                case 11:
                    Require(!placement.HasPlacement && !textCanvas.enabled, "Reposition must clear placement and hide text.");
                    var thirdId = new TrackableId(3, 3);
                    for (int i = 0; i < 3; i++) placement.ProcessObservation(thirdId, "dog_pome_marker", TrackingState.Tracking, new Pose(Vector3.one, Quaternion.identity));
                    Require(placement.HasPlacement && !textCanvas.enabled, "Reposition must reacquire without showing text.");
                    SendSignal("PlacementDone"); stage = 12; break;
                case 12:
                    if (!Events.Contains("placement_retry_completed")) return;
                    Require(controller.State == InterventionState.Prompt && textCanvas.enabled, "Reposition should restore the proposal.");
                    controller.Accept();
                    Require((presenter.CurrentOffset - new Vector3(0, .29f, .03f)).sqrMagnitude < 1e-8f && Mathf.Approximately(presenter.CurrentScale, .5f), "Exercise profile incorrect.");
                    controller.Complete();
                    Require((presenter.CurrentOffset - new Vector3(0, .29f, .02f)).sqrMagnitude < 1e-8f && Mathf.Approximately(presenter.CurrentScale, .5f), "Completion profile incorrect.");
                    Receive("RESET_EXPERIMENT"); stage = 3; break;
            }
        }
        catch (Exception error) { Finish(error.ToString()); }
    }
    private static void Finish(string error)
    {
        EditorApplication.update -= Tick;
        if (controller != null) controller.ExperimentEvent -= Record;
        SessionState.SetString("ARAppTestFailure", error ?? "");
        EditorApplication.isPlaying = false;
    }
}
