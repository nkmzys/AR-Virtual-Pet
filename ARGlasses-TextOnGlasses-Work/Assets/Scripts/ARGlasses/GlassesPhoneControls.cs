using System.Collections.Concurrent;
using UnityEngine;
using UnityEngine.UI;

namespace Experiment1.ARGlasses
{
    // Source scene buttons remain the Editor preview. Android widgets live on the phone Activity.
    public sealed class GlassesPhoneControls : MonoBehaviour
    {
        [SerializeField] private InterventionController controller;
        [SerializeField] private Canvas previewCanvas;
        [SerializeField] private GameObject[] panels;
        [SerializeField] private Button[] buttons;
        [SerializeField] private string[] captions;
        [SerializeField] private string[] messages;
        private volatile int latestState;
        public string CurrentText => messages[latestState];
        [SerializeField] private Vector2[] buttonPositions;
        [SerializeField] private Vector2[] buttonSizes;
        private readonly ConcurrentQueue<int> clicks = new();
        private readonly ConcurrentQueue<(int index, int value)> settingsChanges = new();
        private GlassesTextPresenter presenter;
        private Light dogLight;
        private Transform dogRotationPivot;
        private Vector3 dogRotationDegrees;
        public Vector3 DogRotationDegrees => dogRotationDegrees;
        private Font previewFont;
        private void Awake()
        {
            if (controller.GetComponent<GlassesNotificationFlow>() != null)
            {
                presenter = FindAnyObjectByType<GlassesTextPresenter>();
                if (presenter != null) presenter.SetDisplayScale(0.5f);
                var lightObject = GameObject.Find("Dog Light");
                if (lightObject != null) dogLight = lightObject.GetComponent<Light>();
                var dog = FindAnyObjectByType<HealthBehaviorAnimationController>();
                if (dog != null)
                {
                    var dogTransform = dog.transform;
                    dogRotationPivot = new GameObject("Dog Rotation Adjustment").transform;
                    dogRotationPivot.SetParent(dogTransform.parent, false);
                    dogRotationPivot.localPosition = dogTransform.localPosition;
                    dogRotationPivot.localRotation = Quaternion.identity;
                    dogTransform.SetParent(dogRotationPivot, true);
                }
            }
            previewFont = Font.CreateDynamicFontFromOSFont(new[] { "Yu Gothic", "Meiryo", "Noto Sans CJK JP", "sans-serif" }, 42);
            if (previewFont != null) foreach (var label in previewCanvas.GetComponentsInChildren<Text>(true)) label.font = previewFont;
        }
        private void OnDestroy() { if (previewFont != null) Destroy(previewFont); }
        public void SetDogRotation(Vector3 degrees)
        {
            dogRotationDegrees = new Vector3(Mathf.Clamp(degrees.x, -180, 180),
                Mathf.Clamp(degrees.y, -180, 180), Mathf.Clamp(degrees.z, -180, 180));
            if (dogRotationPivot != null) dogRotationPivot.localRotation = Quaternion.Euler(dogRotationDegrees);
        }
        private void OnEnable()
        {
            controller.StateChanged += Show;
            buttons[0].onClick.AddListener(controller.Accept);
            buttons[1].onClick.AddListener(controller.Decline);
            buttons[2].onClick.AddListener(controller.Complete);
#if UNITY_ANDROID && !UNITY_EDITOR
            previewCanvas.enabled = false;
            CreateNative();
#endif
            Show(controller.State);
        }
        private void OnDisable()
        {
            controller.StateChanged -= Show;
            buttons[0].onClick.RemoveListener(controller.Accept);
            buttons[1].onClick.RemoveListener(controller.Decline);
            buttons[2].onClick.RemoveListener(controller.Complete);
#if UNITY_ANDROID && !UNITY_EDITOR
            RemoveNative();
#endif
        }
        private void Update()
        {
            while (settingsChanges.TryDequeue(out var change))
            {
                float v = change.value / 100f;
                if (change.index == 0 && presenter != null) presenter.SetDisplayScale(v);
                else if (change.index >= 1 && change.index <= 3 && presenter != null)
                {
                    var position = presenter.CurrentOffset;
                    if (change.index == 1) position.x = v;
                    else if (change.index == 2) position.y = v;
                    else position.z = v;
                    presenter.SetPanelOffset(position);
                }
                else if (change.index == 4 && dogLight != null) dogLight.intensity = v;
                else if (change.index >= 5 && change.index <= 7)
                {
                    var angles = dogRotationDegrees;
                    if (change.index == 5) angles.x = change.value;
                    else if (change.index == 6) angles.y = change.value;
                    else angles.z = change.value;
                    SetDogRotation(angles);
                }
            }
            while (clicks.TryDequeue(out var index))
            {
                if (index == 0) controller.Accept();
                else if (index == 1) controller.Decline();
                else if (index == 2) controller.Complete();
                else if (index == 3) controller.GetComponent<GlassesNotificationFlow>()?.BeginReposition();
                else if (index == 4 && presenter != null) { presenter.ResetCurrentProfile(); if (dogLight != null) dogLight.intensity = 3f; SetDogRotation(Vector3.zero); SyncSettings(); }
            }
        }
        private void Show(InterventionState state)
        {
            latestState = (int)state;
            if (presenter != null) { presenter.SelectForState(state); SyncSettings(); }
            for (int i = 0; i < panels.Length; i++)
            {
                var label = panels[i].transform.Find("MessageText").GetComponent<Text>();
                label.gameObject.SetActive(false);
                label.text = messages[i];
                panels[i].SetActive(i == (int)state);
            }
#if UNITY_ANDROID && !UNITY_EDITOR
            if (activity != null) activity.Call("runOnUiThread", new AndroidJavaRunnable(() => ApplyNativeState(state)));
#endif
        }
        public void CloseSettings()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (activity != null) activity.Call("runOnUiThread", new AndroidJavaRunnable(() => SetSettingsVisibleOnUi(false)));
#endif
        }
        private void SyncSettings()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (activity == null || presenter == null) return;
            var p = presenter.CurrentOffset;
            int[] values = { Mathf.RoundToInt(presenter.CurrentScale * 100) - 10,
                Mathf.RoundToInt(p.x * 100) + 50, Mathf.RoundToInt(p.y * 100) + 20,
                Mathf.RoundToInt(p.z * 100) + 50, Mathf.RoundToInt((dogLight != null ? dogLight.intensity : 3f) * 100),
                Mathf.RoundToInt(dogRotationDegrees.x) + 180, Mathf.RoundToInt(dogRotationDegrees.y) + 180, Mathf.RoundToInt(dogRotationDegrees.z) + 180 };
            activity.Call("runOnUiThread", new AndroidJavaRunnable(() => ApplySettingsValues(values)));
#endif
        }
#if UNITY_ANDROID && !UNITY_EDITOR
        private AndroidJavaObject activity, phoneRoot, decor, settingsPanel, settingsScroll, settingsContent, settingsButton, closeButton, resetButton, placementButton;
        private readonly AndroidJavaObject[] settingLabels = new AndroidJavaObject[8];
        private readonly AndroidJavaObject[] settingSliders = new AndroidJavaObject[8];
        private readonly SizeListener[] sizeListeners = new SizeListener[8];
        private SettingsButtonListener settingsButtonListener, closeButtonListener, resetButtonListener, placementButtonListener;
        private readonly AndroidJavaObject[] nativeButtons = new AndroidJavaObject[3];
        private readonly ClickListener[] listeners = new ClickListener[3];
        private bool nativeDisposed;
        private bool settingsVisible;
        private bool syncingSettings;
        private void CreateNative()
        {
            nativeDisposed = false;
            bool useCreamBackground = controller.GetComponent<GlassesNotificationFlow>() != null;
            using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
            activity = player.GetStatic<AndroidJavaObject>("currentActivity");
            activity.Call("runOnUiThread", new AndroidJavaRunnable(() =>
            {
                if (nativeDisposed) return;
                try
                {
                    using var window = activity.Call<AndroidJavaObject>("getWindow");
                    decor = window.Call<AndroidJavaObject>("getDecorView");
                    phoneRoot = new AndroidJavaObject("android.widget.FrameLayout", activity);
                    phoneRoot.Call("setBackgroundColor", useCreamBackground ? unchecked((int)0xfffff9ed) : unchecked((int)0xff0a0f17));
                    // The Activity surface is the Beam Pro screen; the XREAL compositor renders the glasses.
                    using var resources = activity.Call<AndroidJavaObject>("getResources");
                    using var metrics = resources.Call<AndroidJavaObject>("getDisplayMetrics");
                    float width = decor.Call<int>("getWidth");
                    float height = decor.Call<int>("getHeight");
                    if (width <= 0) width = metrics.Get<int>("widthPixels");
                    if (height <= 0) height = metrics.Get<int>("heightPixels");
                    float scale = Mathf.Sqrt(width / 1080f * height / 1920f);
                    float scaledDensity = metrics.Get<float>("scaledDensity");
                    for (int i = 0; i < 3; i++)
                    {
                        var button = new AndroidJavaObject("android.widget.Button", activity);
                        nativeButtons[i] = button;
                        button.Call("setText", captions[i]);
                        if (useCreamBackground) RoundedPhoneFont.Apply(activity, button);
                        button.Call("setAllCaps", false);
                        button.Call("setTextSize", 42f * scale / scaledDensity);
                        button.Call("setTextColor", unchecked((int)0xff344e62));
                        using (var buttonBackground = new AndroidJavaObject("android.graphics.drawable.GradientDrawable"))
                        {
                            buttonBackground.Call("setColor", unchecked((int)0xffacd4e8));
                            buttonBackground.Call("setCornerRadius", 18f * metrics.Get<float>("density"));
                            button.Call("setBackground", buttonBackground);
                        }
                        listeners[i] = new ClickListener(this, i);
                        button.Call("setOnClickListener", listeners[i]);
                        using var parameters = new AndroidJavaObject("android.widget.FrameLayout$LayoutParams",
                            Mathf.RoundToInt(buttonSizes[i].x * scale), Mathf.RoundToInt(buttonSizes[i].y * scale));
                        parameters.Set("gravity", 0x33);
                        parameters.Set("leftMargin", Mathf.RoundToInt(width / 2 + buttonPositions[i].x * scale - buttonSizes[i].x * scale / 2));
                        parameters.Set("topMargin", Mathf.RoundToInt(height / 2 - buttonPositions[i].y * scale - buttonSizes[i].y * scale / 2));
                        phoneRoot.Call("addView", button, parameters);
                    }
                    if (useCreamBackground)
                    {
                        settingsButton = CreateButton("設定");
                        int gearId = resources.Call<int>("getIdentifier", "ic_menu_manage", "drawable", "android");
                        if (gearId != 0) settingsButton.Call("setCompoundDrawablesWithIntrinsicBounds", gearId, 0, 0, 0);
                        settingsButtonListener = new SettingsButtonListener(this, 0);
                        settingsButton.Call("setOnClickListener", settingsButtonListener);
                        Place(phoneRoot, settingsButton, (int)(width * .70f), (int)(height * .04f), (int)(width * .25f), (int)(height * .07f));
                        settingsPanel = new AndroidJavaObject("android.widget.FrameLayout", activity);
                        settingsPanel.Call("setBackgroundColor", unchecked((int)0xfffff9ed));
                        settingsPanel.Call("setClickable", true);
                        settingsScroll = new AndroidJavaObject("android.widget.ScrollView", activity);
                        settingsContent = new AndroidJavaObject("android.widget.FrameLayout", activity);
                        using (var contentParams = new AndroidJavaObject("android.widget.FrameLayout$LayoutParams", -1, (int)(height * 1.25f)))
                            settingsScroll.Call("addView", settingsContent, contentParams);
                        Place(settingsPanel, settingsScroll, 0, 0, (int)width, (int)(height * .81f));
                        placementButton = CreateButton("犬の位置を再調整");
                        placementButtonListener = new SettingsButtonListener(this, 3);
                        placementButton.Call("setOnClickListener", placementButtonListener);
                        Place(settingsContent, placementButton, (int)(width * .08f), (int)(height * .02f), (int)(width * .84f), (int)(height * .065f));
                        string[] names = { "文字サイズ", "左右 X", "上下 Y", "奥行 Z", "犬のライト", "犬の角度 X", "犬の角度 Y", "犬の角度 Z" };
                        int[] maxima = { 90, 100, 100, 100, 500, 360, 360, 360 };
                        int[] initial = { 40, 50, 45, 53, 300, 180, 180, 180 };
                        for (int i = 0; i < names.Length; i++)
                        {
                            var label = new AndroidJavaObject("android.widget.TextView", activity);
                            settingLabels[i] = label;
                            label.Call("setTextColor", unchecked((int)0xff344e62)); label.Call("setTextSize", 16f);
                            RoundedPhoneFont.Apply(activity, label);
                            var slider = new AndroidJavaObject("android.widget.SeekBar", activity);
                            settingSliders[i] = slider; slider.Call("setMax", maxima[i]); slider.Call("setProgress", initial[i]);
                            sizeListeners[i] = new SizeListener(this, i, names[i]);
                            slider.Call("setOnSeekBarChangeListener", sizeListeners[i]);
                            syncingSettings = true;
                            sizeListeners[i].onProgressChanged(slider, initial[i], false);
                            syncingSettings = false;
                            float top = .10f + i * .135f;
                            Place(settingsContent, label, (int)(width * .08f), (int)(height * top), (int)(width * .84f), (int)(height * .045f));
                            Place(settingsContent, slider, (int)(width * .08f), (int)(height * (top + .045f)), (int)(width * .84f), (int)(height * .06f));
                        }
                        resetButton = CreateButton("初期値に戻す");
                        resetButtonListener = new SettingsButtonListener(this, 2);
                        resetButton.Call("setOnClickListener", resetButtonListener);
                        Place(settingsPanel, resetButton, (int)(width * .08f), (int)(height * .83f), (int)(width * .40f), (int)(height * .07f));
                        closeButton = CreateButton("閉じる");
                        closeButtonListener = new SettingsButtonListener(this, 1);
                        closeButton.Call("setOnClickListener", closeButtonListener);
                        Place(settingsPanel, closeButton, (int)(width * .52f), (int)(height * .83f), (int)(width * .40f), (int)(height * .07f));
                        settingsPanel.Call("setVisibility", 8);
                    }
                    using var rootParameters = new AndroidJavaObject("android.widget.FrameLayout$LayoutParams", -1, -1);
                    decor.Call("addView", phoneRoot, rootParameters);
                    phoneRoot.Call("bringToFront");
                    if (settingsPanel != null)
                    {
                        using var settingsParams = new AndroidJavaObject("android.widget.FrameLayout$LayoutParams", -1, -1);
                        decor.Call("addView", settingsPanel, settingsParams);
                        settingsPanel.Call("setElevation", 100f * metrics.Get<float>("density"));
                    }
                    ApplyNativeState((InterventionState)latestState);
                }
                catch (System.Exception error) { Debug.LogError("[ARGlasses] Phone controls failed: " + error); }
            }));
        }
        private void ApplyNativeState(InterventionState state)
        {
            if (phoneRoot == null || nativeDisposed) return;
            for (int i = 0; i < 3; i++)
            {
                bool visible = !settingsVisible && (i < 2 ? state == InterventionState.Prompt : state == InterventionState.Exercise);
                nativeButtons[i]?.Call("setVisibility", visible ? 0 : 8);
                nativeButtons[i]?.Call("setEnabled", visible);
            }
        }
        private void RemoveNative()
        {
            if (activity == null) return;
            activity.Call("runOnUiThread", new AndroidJavaRunnable(() =>
            {
                nativeDisposed = true;
                if (phoneRoot != null) decor?.Call("removeView", phoneRoot);
                if (settingsPanel != null) decor?.Call("removeView", settingsPanel);
                foreach (var button in nativeButtons) button?.Dispose();
                foreach (var slider in settingSliders) slider?.Dispose();
                foreach (var label in settingLabels) label?.Dispose();
                settingsButton?.Dispose(); closeButton?.Dispose(); resetButton?.Dispose(); placementButton?.Dispose(); settingsContent?.Dispose(); settingsScroll?.Dispose(); settingsPanel?.Dispose();
                phoneRoot?.Dispose(); decor?.Dispose();
                phoneRoot = null;
            }));
        }
        private void SetSettingsVisibleOnUi(bool visible)
        {
            if (nativeDisposed || settingsPanel == null || phoneRoot == null) return;
            settingsVisible = visible;
            ApplyNativeState((InterventionState)latestState);
            phoneRoot.Call("setVisibility", visible ? 8 : 0);
            settingsPanel.Call("setVisibility", visible ? 0 : 8);
            if (visible) settingsPanel.Call("bringToFront");
        }
        private void ApplySettingsValues(int[] values)
        {
            if (nativeDisposed || settingSliders[0] == null) return;
            syncingSettings = true;
            try
            {
                for (int i = 0; i < values.Length; i++)
                {
                    settingSliders[i].Call("setProgress", values[i]);
                    sizeListeners[i].onProgressChanged(settingSliders[i], settingSliders[i].Call<int>("getProgress"), false);
                }
            }
            finally { syncingSettings = false; }
        }
        private sealed class ClickListener : AndroidJavaProxy
        {
            private readonly GlassesPhoneControls owner;
            private readonly int index;
            public ClickListener(GlassesPhoneControls owner, int index) : base("android.view.View$OnClickListener")
            { this.owner = owner; this.index = index; }
            public void onClick(AndroidJavaObject view) => owner.clicks.Enqueue(index);
        }
        private AndroidJavaObject CreateButton(string caption)
        {
            var button = new AndroidJavaObject("android.widget.Button", activity);
            button.Call("setText", caption); button.Call("setAllCaps", false);
            button.Call("setTextColor", unchecked((int)0xff344e62));
            RoundedPhoneFont.Apply(activity, button);
            using var background = new AndroidJavaObject("android.graphics.drawable.GradientDrawable");
            background.Call("setColor", unchecked((int)0xffacd4e8)); background.Call("setCornerRadius", 20f);
            button.Call("setBackground", background);
            return button;
        }
        private static void Place(AndroidJavaObject parent, AndroidJavaObject child, int x, int y, int w, int h)
        {
            using var lp = new AndroidJavaObject("android.widget.FrameLayout$LayoutParams", w, h);
            lp.Set("leftMargin", x); lp.Set("topMargin", y); parent.Call("addView", child, lp);
        }
        private sealed class SizeListener : AndroidJavaProxy
        {
            private readonly GlassesPhoneControls owner;
            private readonly int index;
            private readonly string caption;
            public SizeListener(GlassesPhoneControls owner, int index, string caption) : base("android.widget.SeekBar$OnSeekBarChangeListener")
            { this.owner = owner; this.index = index; this.caption = caption; }
            public void onProgressChanged(AndroidJavaObject seekBar, int progress, bool fromUser)
            {
                int value = index == 0 ? progress + 10 : index == 1 || index == 3 ? progress - 50 : index == 2 ? progress - 20 : index >= 5 ? progress - 180 : progress;
                string suffix = index == 0 ? value + "%" : index == 4 ? (value / 100f).ToString("F2") : index >= 5 ? value + "°" : (value / 100f).ToString("F2") + " m";
                owner.settingLabels[index]?.Call("setText", caption + "：" + suffix);
                if (!owner.syncingSettings) owner.settingsChanges.Enqueue((index, value));
            }
            public void onStartTrackingTouch(AndroidJavaObject seekBar) { }
            public void onStopTrackingTouch(AndroidJavaObject seekBar) { }
        }
        private sealed class SettingsButtonListener : AndroidJavaProxy
        {
            private readonly GlassesPhoneControls owner;
            private readonly int action;
            public SettingsButtonListener(GlassesPhoneControls owner, int action) : base("android.view.View$OnClickListener")
            { this.owner = owner; this.action = action; }
            public void onClick(AndroidJavaObject view)
            {
                if (action == 0) owner.SetSettingsVisibleOnUi(true);
                else if (action == 1 || action == 3) {
                    owner.SetSettingsVisibleOnUi(false);
                    if (action == 3) owner.clicks.Enqueue(3);
                }
                else owner.clicks.Enqueue(4);
            }
        }

#endif
    }
}

