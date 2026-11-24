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
        private Font previewFont;
        private void Awake()
        {
            previewFont = Font.CreateDynamicFontFromOSFont(new[] { "Yu Gothic", "Meiryo", "Noto Sans CJK JP", "sans-serif" }, 42);
            if (previewFont != null) foreach (var label in previewCanvas.GetComponentsInChildren<Text>(true)) label.font = previewFont;
        }
        private void OnDestroy() { if (previewFont != null) Destroy(previewFont); }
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
            while (clicks.TryDequeue(out var index))
            {
                if (index == 0) controller.Accept();
                else if (index == 1) controller.Decline();
                else if (index == 2) controller.Complete();
            }
        }
        private void Show(InterventionState state)
        {
            latestState = (int)state;
            for (int i = 0; i < panels.Length; i++)
            {
                var label = panels[i].transform.Find("MessageText").GetComponent<Text>();
                label.gameObject.SetActive(true);
                label.text = messages[i];
                panels[i].SetActive(i == (int)state);
            }
#if UNITY_ANDROID && !UNITY_EDITOR
            if (activity != null) activity.Call("runOnUiThread", new AndroidJavaRunnable(() => ApplyNativeState(state)));
#endif
        }
#if UNITY_ANDROID && !UNITY_EDITOR
        private AndroidJavaObject activity, phoneRoot, decor, nativeMessage;
        private readonly AndroidJavaObject[] nativeButtons = new AndroidJavaObject[3];
        private readonly ClickListener[] listeners = new ClickListener[3];
        private bool nativeDisposed;
        private void CreateNative()
        {
            nativeDisposed = false;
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
                    phoneRoot.Call("setBackgroundColor", unchecked((int)0xff0a0f17));
                    // The Unity Activity owns the phone surface; XREAL renders the glasses separately.
                    using var resources = activity.Call<AndroidJavaObject>("getResources");
                    using var metrics = resources.Call<AndroidJavaObject>("getDisplayMetrics");
                    float width = decor.Call<int>("getWidth");
                    float height = decor.Call<int>("getHeight");
                    if (width <= 0) width = metrics.Get<int>("widthPixels");
                    if (height <= 0) height = metrics.Get<int>("heightPixels");
                    float scale = Mathf.Sqrt(width / 1080f * height / 1920f);
                    float scaledDensity = metrics.Get<float>("scaledDensity");
                    // Keep the message above the existing controls. Long Japanese text can scroll.
                    using var scroll = new AndroidJavaObject("android.widget.ScrollView", activity);
                    scroll.Call("setFillViewport", true);
                    nativeMessage = new AndroidJavaObject("android.widget.TextView", activity);
                    nativeMessage.Call("setTextColor", unchecked((int)0xffffffff));
                    nativeMessage.Call("setTextSize", 42f * scale / scaledDensity);
                    nativeMessage.Call("setGravity", 17);
                    nativeMessage.Call("setPadding", 16, 16, 16, 16);
                    using var messageParameters = new AndroidJavaObject("android.widget.FrameLayout$LayoutParams", -1, -2);
                    scroll.Call("addView", nativeMessage, messageParameters);
                    using var scrollParameters = new AndroidJavaObject("android.widget.FrameLayout$LayoutParams",
                        Mathf.RoundToInt(width - 64f * scale), Mathf.RoundToInt(height * 0.42f));
                    scrollParameters.Set("gravity", 0x33);
                    scrollParameters.Set("leftMargin", Mathf.RoundToInt(32f * scale));
                    scrollParameters.Set("topMargin", Mathf.RoundToInt(height * 0.05f));
                    phoneRoot.Call("addView", scroll, scrollParameters);
                    for (int i = 0; i < 3; i++)
                    {
                        var button = new AndroidJavaObject("android.widget.Button", activity);
                        nativeButtons[i] = button;
                        button.Call("setText", captions[i]);
                        button.Call("setAllCaps", false);
                        button.Call("setTextSize", 42f * scale / scaledDensity);
                        button.Call("setTextColor", unchecked((int)0xffffffff));
                        button.Call("setBackgroundColor", unchecked((int)0xff1f5999));
                        listeners[i] = new ClickListener(this, i);
                        button.Call("setOnClickListener", listeners[i]);
                        using var parameters = new AndroidJavaObject("android.widget.FrameLayout$LayoutParams",
                            Mathf.RoundToInt(buttonSizes[i].x * scale), Mathf.RoundToInt(buttonSizes[i].y * scale));
                        parameters.Set("gravity", 0x33);
                        parameters.Set("leftMargin", Mathf.RoundToInt(width / 2 + buttonPositions[i].x * scale - buttonSizes[i].x * scale / 2));
                        parameters.Set("topMargin", Mathf.RoundToInt(height / 2 - buttonPositions[i].y * scale - buttonSizes[i].y * scale / 2));
                        phoneRoot.Call("addView", button, parameters);
                    }
                    using var rootParameters = new AndroidJavaObject("android.widget.FrameLayout$LayoutParams", -1, -1);
                    decor.Call("addView", phoneRoot, rootParameters);
                    phoneRoot.Call("bringToFront");
                    ApplyNativeState((InterventionState)latestState);
                    Debug.Log("[ARGlasses] Phone text attached to Unity Activity.");
                }
                catch (System.Exception error) { Debug.LogError("[ARGlasses] Phone controls failed: " + error); }
            }));
        }
        private void ApplyNativeState(InterventionState state)
        {
            if (phoneRoot == null || nativeDisposed) return;
            nativeMessage?.Call("setText", messages[(int)state]);
            for (int i = 0; i < 3; i++)
            {
                bool visible = i < 2 ? state == InterventionState.Prompt : state == InterventionState.Exercise;
                nativeButtons[i]?.Call("setVisibility", visible ? 0 : 8);
            }
        }
        private void RemoveNative()
        {
            if (activity == null) return;
            activity.Call("runOnUiThread", new AndroidJavaRunnable(() =>
            {
                nativeDisposed = true;
                if (phoneRoot != null) decor?.Call("removeView", phoneRoot);
                foreach (var button in nativeButtons) button?.Dispose();
                nativeMessage?.Dispose(); nativeMessage = null;
                phoneRoot?.Dispose(); decor?.Dispose();
                phoneRoot = null;
            }));
        }
        private sealed class ClickListener : AndroidJavaProxy
        {
            private readonly GlassesPhoneControls owner;
            private readonly int index;
            public ClickListener(GlassesPhoneControls owner, int index) : base("android.view.View$OnClickListener")
            { this.owner = owner; this.index = index; }
            public void onClick(AndroidJavaObject view) => owner.clicks.Enqueue(index);
        }
#endif
    }
}

