using System;
using System.Collections.Concurrent;
using Experiment1;
using UnityEngine;

namespace Experiment1.ARGlasses
{
    // The phone overlay is separate from the XREAL render surface. Tracking stays active.
    [DefaultExecutionOrder(-200)]
    public sealed class GlassesNotificationFlow : MonoBehaviour
    {
        private enum Phase { Setup, Waiting, Notification, Application }
        private enum SignalKind { NotificationShown, OpenPressed, ApplicationShown, PlacementDone, PlacementRetry }
        private struct Signal { public SignalKind Kind; public DateTimeOffset Time; public int Generation; }
        private readonly ConcurrentQueue<Signal> signals = new();
        private NotificationReceiver receiver;
        private InterventionController controller;
        private GlassesMarkerPlacement placement;
        private GlassesTextPresenter presenter;
        private ExperimentInterventionDogBridge dog;
        private Phase phase;
        private int generation;
        private bool notificationShownRecorded;
        private bool finishSeen;
        private bool resumeApplicationAfterSetup;
        private double returnToBlackDeadline;
        private double nextClockUpdate;

        private void Awake()
        {
            receiver = GetComponent<NotificationReceiver>();
            controller = GetComponent<InterventionController>();
            dog = GetComponent<ExperimentInterventionDogBridge>();
            placement = FindAnyObjectByType<GlassesMarkerPlacement>();
            presenter = FindAnyObjectByType<GlassesTextPresenter>();
            var existingRouter = GetComponent<NotificationCommandRouter>();
            if (existingRouter != null) existingRouter.enabled = false;
            if (receiver == null || controller == null || dog == null || placement == null || presenter == null)
            {
                Debug.LogError("[GlassesNotificationFlow] Required scene components are missing.", this);
                enabled = false;
                return;
            }
            placement.SetContentAllowed(false);
            placement.SetTextAllowed(false);
            placement.SetContentAllowed(true);
            phase = Phase.Setup;
            presenter.SetStateReporting(false);
        }
        private void OnEnable() { if (receiver != null) receiver.CommandReceived += Receive; }
        private void OnDisable() { if (receiver != null) receiver.CommandReceived -= Receive; }
        private void Start()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            CreatePhoneOverlay();
#endif
        }
        private void Receive(string command, DateTimeOffset receivedAt)
        {
            if (command == "RESET_EXPERIMENT") { ResetFlow(); return; }
            if (command != "SHOW_NOTIFICATION") { Debug.LogWarning("[GlassesNotificationFlow] Unknown command: " + command); return; }
            if (phase == Phase.Application) {
                if (finishSeen) { controller.RecordFlowEvent("notification_received", receivedAt); controller.RecordFlowEvent("notification_ignored_busy", receivedAt); }
                else controller.ReceiveNotification(receivedAt);
                return;
            }
            if (phase != Phase.Waiting)
            {
                controller.RecordFlowEvent("notification_received", receivedAt);
                controller.RecordFlowEvent("notification_ignored_busy", receivedAt);
                return;
            }
            controller.RecordFlowEvent("notification_received", receivedAt);
            phase = Phase.Notification;
            ShowNotification();
        }
        private void ResetFlow(bool automatic = false)
        {
            generation++;
            notificationShownRecorded = false;
            finishSeen = false;
            resumeApplicationAfterSetup = false;
            returnToBlackDeadline = 0;
            phase = Phase.Waiting;
            GetComponent<GlassesPhoneControls>()?.CloseSettings();
            presenter.SetStateReporting(false);
            placement.SetTextAllowed(false);
            placement.SetContentAllowed(false);
            dog.ResetForExperiment();
            controller.ResetIntervention();
            controller.RecordFlowEvent(automatic ? "experiment_auto_reset" : "experiment_reset", DateTimeOffset.Now);
#if UNITY_ANDROID && !UNITY_EDITOR
            ApplyPhonePhase(Phase.Waiting, generation);
#endif
        }
        public void BeginReposition()
        {
            if (phase != Phase.Application) return;
            resumeApplicationAfterSetup = true;
            phase = Phase.Setup;
            placement.SetTextAllowed(false);
            placement.SetContentAllowed(true);
            placement.RestartPlacement();
            controller.RecordFlowEvent("placement_retry_started", DateTimeOffset.Now);
#if UNITY_ANDROID && !UNITY_EDITOR
            ApplyPhonePhase(Phase.Setup, generation);
#endif
        }
        private void ShowNotification()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            ApplyPhonePhase(Phase.Notification, generation);
#else
            signals.Enqueue(new Signal { Kind = SignalKind.NotificationShown, Time = DateTimeOffset.Now, Generation = generation });
#endif
        }
        private void Update()
        {
            if (phase == Phase.Application && controller != null)
            {
                if (controller.State == InterventionState.Finish) finishSeen = true;
                else if (finishSeen && controller.State == InterventionState.Waiting)
                {
                    if (returnToBlackDeadline == 0) returnToBlackDeadline = Time.realtimeSinceStartupAsDouble + 3;
                    else if (Time.realtimeSinceStartupAsDouble >= returnToBlackDeadline) ResetFlow(true);
                }
            }
            while (signals.TryDequeue(out var signal))
            {
                if (signal.Generation != generation) continue;
                if (signal.Kind == SignalKind.NotificationShown && phase == Phase.Notification && !notificationShownRecorded)
                {
                    notificationShownRecorded = true;
                    controller.RecordFlowEvent("notification_screen_shown", signal.Time);
#if UNITY_ANDROID && !UNITY_EDITOR
                    Handheld.Vibrate();
#endif
                }
                else if (signal.Kind == SignalKind.PlacementRetry && phase == Phase.Setup)
                {
                    placement.RestartPlacement();
                }
                else if (signal.Kind == SignalKind.PlacementDone && phase == Phase.Setup && placement.HasPlacement)
                {
                    if (resumeApplicationAfterSetup)
                    {
                        resumeApplicationAfterSetup = false;
                        phase = Phase.Application;
                        placement.SetTextAllowed(true);
                        placement.SetContentAllowed(true);
                        controller.RecordFlowEvent("placement_retry_completed", DateTimeOffset.Now);
#if UNITY_ANDROID && !UNITY_EDITOR
                        ApplyPhonePhase(Phase.Application, generation, false);
#endif
                    }
                    else ResetFlow();
                }
                else if (signal.Kind == SignalKind.OpenPressed && phase == Phase.Notification)
                {
                    controller.RecordFlowEvent("app_open_pressed", signal.Time);
                    phase = Phase.Application;
                    presenter.SetStateReporting(true);
                    placement.SetTextAllowed(true);
                    placement.SetContentAllowed(true);
                    controller.ShowReceivedPrompt();
#if UNITY_ANDROID && !UNITY_EDITOR
                    ApplyPhonePhase(Phase.Application, generation);
#else
                    signals.Enqueue(new Signal { Kind = SignalKind.ApplicationShown, Time = DateTimeOffset.Now, Generation = generation });
#endif
                }
                else if (signal.Kind == SignalKind.ApplicationShown && phase == Phase.Application)
                    controller.RecordFlowEvent("app_screen_shown", signal.Time);
            }
#if UNITY_ANDROID && !UNITY_EDITOR
            if (phase == Phase.Setup && activity != null && setupDone != null)
            {
                bool placed = placement.HasPlacement;
                if (placed != lastPlacementStatus) {
                    lastPlacementStatus = placed;
                    activity.Call("runOnUiThread", new AndroidJavaRunnable(() => { if (!disposed && setupDone != null) setupDone.Call("setEnabled", placed); }));
                }
            }
            if (phase == Phase.Notification && Time.unscaledTimeAsDouble >= nextClockUpdate)
            {
                nextClockUpdate = Time.unscaledTimeAsDouble + 1;
                UpdateClock();
            }
#endif
        }
#if UNITY_EDITOR
        private void OnGUI()
        {
            if (phase == Phase.Application) return;
            GUI.color = Color.black;
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
            GUI.color = Color.white;
            if (phase == Phase.Notification && GUI.Button(new Rect(20, 20, 260, 80), "健康管理アプリ：アプリを開く"))
                signals.Enqueue(new Signal { Kind = SignalKind.OpenPressed, Time = DateTimeOffset.Now, Generation = generation });
        }
#endif
#if UNITY_ANDROID && !UNITY_EDITOR
        private AndroidJavaObject activity, decor, root, notification, timeText, dateText, openButton, setup, setupDone, setupRetry;
        private OpenListener openListener;
        private SetupListener setupDoneListener, setupRetryListener;
        private bool disposed;
        private bool lastPlacementStatus;

        private static AndroidJavaObject Rounded(int color, float radius)
        {
            var drawable = new AndroidJavaObject("android.graphics.drawable.GradientDrawable");
            drawable.Call("setColor", color);
            drawable.Call("setCornerRadius", radius);
            return drawable;
        }
        private static void Place(AndroidJavaObject parent, AndroidJavaObject child, int x, int y, int width, int height)
        {
            using var lp = new AndroidJavaObject("android.widget.FrameLayout$LayoutParams", width, height);
            lp.Set("gravity", 0x33); lp.Set("leftMargin", x); lp.Set("topMargin", y);
            parent.Call("addView", child, lp);
        }
        private AndroidJavaObject Label(string value, int color, float sp, bool bold)
        {
            var label = new AndroidJavaObject("android.widget.TextView", activity);
            label.Call("setText", value); label.Call("setTextColor", color); label.Call("setTextSize", sp);
            label.Call("setGravity", 17);
            RoundedPhoneFont.Apply(activity, label);
            return label;
        }
        private void CreatePhoneOverlay()
        {
            disposed = false;
            using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
            activity = player.GetStatic<AndroidJavaObject>("currentActivity");
            activity.Call("runOnUiThread", new AndroidJavaRunnable(() =>
            {
                if (disposed) return;
                try
                {
                    using var window = activity.Call<AndroidJavaObject>("getWindow");
                    decor = window.Call<AndroidJavaObject>("getDecorView");
                    using var resources = activity.Call<AndroidJavaObject>("getResources");
                    using var metrics = resources.Call<AndroidJavaObject>("getDisplayMetrics");
                    int w = decor.Call<int>("getWidth"), h = decor.Call<int>("getHeight");
                    if (w <= 0) w = metrics.Get<int>("widthPixels");
                    if (h <= 0) h = metrics.Get<int>("heightPixels");
                    float density = metrics.Get<float>("density");
                    root = new AndroidJavaObject("android.widget.FrameLayout", activity);
                    root.Call("setBackgroundColor", unchecked((int)0xff000000));
                    setup = new AndroidJavaObject("android.widget.FrameLayout", activity);
                    setup.Call("setBackgroundColor", unchecked((int)0xfffff9ed));
                    using (var instructions = Label("マーカーを読み取り、犬の位置を確認してください。", unchecked((int)0xff344e62), 19, false))
                        Place(setup, instructions, (int)(w * .05f), (int)(h * .26f), (int)(w * .9f), (int)(h * .12f));
                    setupDone = new AndroidJavaObject("android.widget.Button", activity);
                    setupDone.Call("setText", "調整終了"); RoundedPhoneFont.Apply(activity, setupDone);
                    setupDone.Call("setEnabled", false);
                    setupDoneListener = new SetupListener(this, SignalKind.PlacementDone);
                    setupDone.Call("setOnClickListener", setupDoneListener);
                    Place(setup, setupDone, (int)(w * .12f), (int)(h * .45f), (int)(w * .76f), (int)(h * .08f));
                    setupRetry = new AndroidJavaObject("android.widget.Button", activity);
                    setupRetry.Call("setText", "もう一度位置合わせ"); RoundedPhoneFont.Apply(activity, setupRetry);
                    setupRetryListener = new SetupListener(this, SignalKind.PlacementRetry);
                    setupRetry.Call("setOnClickListener", setupRetryListener);
                    Place(setup, setupRetry, (int)(w * .12f), (int)(h * .56f), (int)(w * .76f), (int)(h * .08f));
                    Place(root, setup, 0, 0, -1, -1);
                    notification = new AndroidJavaObject("android.widget.FrameLayout", activity);
                    using (var orient = new AndroidJavaClass("android.graphics.drawable.GradientDrawable$Orientation"))
                    using (var topBottom = orient.GetStatic<AndroidJavaObject>("TOP_BOTTOM"))
                    using (var gradient = new AndroidJavaObject("android.graphics.drawable.GradientDrawable", topBottom,
                        new int[] { unchecked((int)0xff647e91), unchecked((int)0xff263a4c) }))
                        notification.Call("setBackground", gradient);
                    timeText = Label("", unchecked((int)0xffffffff), 64, false);
                    dateText = Label("", unchecked((int)0xffffffff), 20, false);
                    Place(notification, timeText, 0, (int)(h * .12f), w, (int)(h * .10f));
                    Place(notification, dateText, 0, (int)(h * .23f), w, (int)(h * .05f));
                    using var card = new AndroidJavaObject("android.widget.FrameLayout", activity);
                    using (var cardBg = Rounded(unchecked((int)0xfff9fbfc), 20 * density)) card.Call("setBackground", cardBg);
                    int cw = (int)(w * .88f);
                    int previousCardHeight = (int)(h * .35f);
                    int iconSize = (int)Mathf.Min(cw * .14f, previousCardHeight * .18f);
                    int headerTop = (int)(previousCardHeight * .06f);
                    using var icon = new AndroidJavaObject("android.widget.ImageView", activity);
                    using (var assets = activity.Call<AndroidJavaObject>("getAssets"))
                    using (var input = assets.Call<AndroidJavaObject>("open", "images/HealthcareAppIconBlue.png"))
                    using (var drawableClass = new AndroidJavaClass("android.graphics.drawable.Drawable"))
                    using (var iconDrawable = drawableClass.CallStatic<AndroidJavaObject>("createFromStream", input, "healthcare"))
                        icon.Call("setImageDrawable", iconDrawable);
                    Place(card, icon, (int)(cw * .06f), headerTop, iconSize, iconSize);
                    using var title = Label("健康管理アプリ", unchecked((int)0xff344e62), 18, true);
                    title.Call("setGravity", 0x13);
                    Place(card, title, (int)(cw * .23f), headerTop, (int)(cw * .70f), iconSize);
                    using var body = Label("健康管理アプリからのお知らせです。\nARグラスをかけて、\n「アプリを開く」を押してください。", unchecked((int)0xff344e62), 16, false);
                    body.Call("setGravity", 0x33);
                    int bodyWidth = (int)(cw * .88f);
                    using (var measureSpec = new AndroidJavaClass("android.view.View$MeasureSpec"))
                    {
                        int exactWidth = measureSpec.CallStatic<int>("makeMeasureSpec", bodyWidth, 0x40000000);
                        int unspecifiedHeight = measureSpec.CallStatic<int>("makeMeasureSpec", 0, 0);
                        body.Call("measure", exactWidth, unspecifiedHeight);
                    }
                    int bodyHeight = body.Call<int>("getMeasuredHeight");
                    int bodyTop = headerTop + iconSize + Mathf.RoundToInt(10 * density);
                    Place(card, body, (int)(cw * .06f), bodyTop, bodyWidth, bodyHeight);
                    openButton = new AndroidJavaObject("android.widget.Button", activity);
                    openButton.Call("setText", "アプリを開く"); openButton.Call("setAllCaps", false);
                    RoundedPhoneFont.Apply(activity, openButton);
                    openButton.Call("setTextColor", unchecked((int)0xff344e62));
                    using (var buttonBg = Rounded(unchecked((int)0xffacd4e8), 14 * density)) openButton.Call("setBackground", buttonBg);
                    openListener = new OpenListener(this); openButton.Call("setOnClickListener", openListener);
                    int buttonTop = bodyTop + bodyHeight + Mathf.RoundToInt(12 * density);
                    int buttonHeight = Mathf.Max(Mathf.RoundToInt(48 * density), (int)(previousCardHeight * .18f));
                    int ch = buttonTop + buttonHeight + Mathf.RoundToInt(14 * density);
                    Place(card, openButton, (int)(cw * .08f), buttonTop, (int)(cw * .84f), buttonHeight);
                    Place(notification, card, (w - cw) / 2, (int)(h * .36f), cw, ch);
                    Place(root, notification, 0, 0, -1, -1);
                    using var rootParams = new AndroidJavaObject("android.widget.FrameLayout$LayoutParams", -1, -1);
                    decor.Call("addView", root, rootParams); root.Call("bringToFront");
                    ApplyPhonePhaseOnUi(phase, generation);
                }
                catch (Exception error) { Debug.LogError("[GlassesNotificationFlow] Phone overlay failed: " + error); }
            }));
        }
        private void ApplyPhonePhase(Phase target, int serial, bool reportApplication = true)
        {
            if (activity == null) return;
            activity.Call("runOnUiThread", new AndroidJavaRunnable(() => ApplyPhonePhaseOnUi(target, serial, reportApplication)));
        }
        private void ApplyPhonePhaseOnUi(Phase target, int serial, bool reportApplication = true)
        {
            if (disposed || root == null || serial != generation) return;
            root.Call("setVisibility", target == Phase.Application ? 8 : 0);
            setup.Call("setVisibility", target == Phase.Setup ? 0 : 8);
            notification.Call("setVisibility", target == Phase.Notification ? 0 : 8);
            if (target == Phase.Notification) { RefreshClockOnUi(); root.Call("bringToFront"); }
            if (target == Phase.Waiting || target == Phase.Setup) root.Call("bringToFront");
            if (target == Phase.Notification || (target == Phase.Application && reportApplication))
                signals.Enqueue(new Signal { Kind = target == Phase.Notification ? SignalKind.NotificationShown : SignalKind.ApplicationShown,
                    Time = DateTimeOffset.Now, Generation = serial });
        }
        private void UpdateClock()
        {
            if (activity != null) activity.Call("runOnUiThread", new AndroidJavaRunnable(() => { if (!disposed && notification != null) RefreshClockOnUi(); }));
        }
        private void RefreshClockOnUi()
        {
            var now = DateTime.Now;
            timeText.Call("setText", now.ToString("HH:mm"));
            dateText.Call("setText", now.ToString("M月d日 dddd", System.Globalization.CultureInfo.GetCultureInfo("ja-JP")));
        }
        private void OnDestroy()
        {
            if (activity == null) return;
            activity.Call("runOnUiThread", new AndroidJavaRunnable(() =>
            {
                disposed = true;
                if (root != null) decor?.Call("removeView", root);
                setupDone?.Dispose(); setupRetry?.Dispose(); setup?.Dispose(); openButton?.Dispose(); timeText?.Dispose(); dateText?.Dispose(); notification?.Dispose(); root?.Dispose(); decor?.Dispose();
            }));
        }
        private sealed class OpenListener : AndroidJavaProxy
        {
            private readonly GlassesNotificationFlow owner;
            public OpenListener(GlassesNotificationFlow owner) : base("android.view.View$OnClickListener") { this.owner = owner; }
            public void onClick(AndroidJavaObject view) => owner.signals.Enqueue(new Signal {
                Kind = SignalKind.OpenPressed, Time = DateTimeOffset.Now, Generation = owner.generation });
        }
        private sealed class SetupListener : AndroidJavaProxy
        {
            private readonly GlassesNotificationFlow owner;
            private readonly SignalKind kind;
            public SetupListener(GlassesNotificationFlow owner, SignalKind kind) : base("android.view.View$OnClickListener") { this.owner = owner; this.kind = kind; }
            public void onClick(AndroidJavaObject view) => owner.signals.Enqueue(new Signal { Kind = kind, Time = DateTimeOffset.Now, Generation = owner.generation });
        }
#endif
    }
}
