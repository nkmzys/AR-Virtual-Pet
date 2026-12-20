using UnityEngine;
using UnityEngine.UI;

namespace Experiment1.ARGlasses
{
    public sealed class GlassesTextPresenter : MonoBehaviour
    {
        [SerializeField] private InterventionController controller;
        [SerializeField] private Text message;
        [SerializeField] private Transform placementRoot;
        [SerializeField] private Camera viewingCamera;
        [SerializeField] private Vector3 panelOffset = new Vector3(0, 0.30f, 0.22f);
        [SerializeField] private Vector2 panelSize = new Vector2(900, 400);
        [SerializeField, Min(0.00001f)] private float metersPerPixel = 0.00065f;
        [SerializeField, Min(1)] private int fontSize = 42;
        [SerializeField] private string[] messages;
        private Font runtimeFont;
        private bool ownsRuntimeFont;
        private RectTransform backgroundRect;
        private Texture2D roundedTexture;
        private Sprite roundedSprite;
        private bool reportVisibleState = true;
        private InterventionState previousState = InterventionState.Waiting;
        private float displayScale = 1f;
        private readonly Vector3[] offsets = { new Vector3(0, .25f, .03f), new Vector3(0, .29f, .03f),
            new Vector3(0, .29f, .02f), new Vector3(0, .24f, .04f) };
        private readonly float[] scales = { .5f, .5f, .5f, .5f };
        private int currentProfile;
        private bool accepted;
        public Vector3 CurrentOffset => panelOffset;
        public float CurrentScale => displayScale;
        public void SetDisplayScale(float value) { displayScale = Mathf.Clamp(value, 0.1f, 1f); scales[currentProfile] = displayScale; }
        public void SetPanelOffset(Vector3 value) { panelOffset = value; offsets[currentProfile] = value; }
        public void SelectForState(InterventionState state)
        {
            if (controller.GetComponent<GlassesNotificationFlow>() == null) return;
            if (state == InterventionState.Prompt) currentProfile = 0;
            else if (state == InterventionState.Exercise) currentProfile = 1;
            else if (state == InterventionState.Finish) currentProfile = accepted ? 2 : 3;
            else return;
            panelOffset = offsets[currentProfile]; displayScale = scales[currentProfile];
        }
        public void ResetCurrentProfile()
        {
            var defaults = new[] { new Vector3(0, .25f, .03f), new Vector3(0, .29f, .03f),
                new Vector3(0, .29f, .02f), new Vector3(0, .24f, .04f) };
            SetPanelOffset(defaults[currentProfile]); SetDisplayScale(.5f);
        }
        private void TrackChoice(string name, System.DateTimeOffset time)
        {
            if (name == "accepted") accepted = true;
            else if (name == "declined") accepted = false;
        }
        public void SetStateReporting(bool enabled) { reportVisibleState = enabled; }
        public string CurrentText => message.text;
        private void Awake()
        {
            var originalBackground = GetComponent<Image>();
            var backgroundObject = new GameObject("Message Background", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            backgroundRect = (RectTransform)backgroundObject.transform;
            backgroundRect.SetParent(transform, false);
            backgroundRect.SetAsFirstSibling();
            var background = backgroundObject.GetComponent<Image>();
            background.color = new Color32(224, 239, 246, 235);
            roundedTexture = new Texture2D(32, 32, TextureFormat.RGBA32, false);
            for (int y = 0; y < 32; y++) for (int x = 0; x < 32; x++)
            {
                float dx = Mathf.Max(7.5f - x, 0, x - 23.5f);
                float dy = Mathf.Max(7.5f - y, 0, y - 23.5f);
                float alpha = Mathf.Clamp01(8.0f - Mathf.Sqrt(dx * dx + dy * dy));
                roundedTexture.SetPixel(x, y, new Color(1, 1, 1, alpha));
            }
            roundedTexture.Apply();
            roundedSprite = Sprite.Create(roundedTexture, new Rect(0, 0, 32, 32), new Vector2(.5f, .5f), 100, 0,
                SpriteMeshType.FullRect, new Vector4(8, 8, 8, 8));
            background.sprite = roundedSprite;
            background.type = Image.Type.Sliced;
            background.raycastTarget = false;
            originalBackground.enabled = false;
            message.color = new Color32(52, 78, 98, 255);
            if (controller.GetComponent<GlassesNotificationFlow>() != null)
                runtimeFont = Resources.Load<Font>("Fonts/MPLUSRounded1c-Medium");
            if (runtimeFont == null)
            {
                runtimeFont = Font.CreateDynamicFontFromOSFont(new[] { "Yu Gothic", "Meiryo", "Noto Sans CJK JP", "sans-serif" }, 42);
                ownsRuntimeFont = true;
            }
            if (runtimeFont != null) message.font = runtimeFont;
        }
        private void OnEnable() { controller.StateChanged += Show; controller.ExperimentEvent += TrackChoice; Show(controller.State); }
        private void OnDisable() { if (controller != null) { controller.StateChanged -= Show; controller.ExperimentEvent -= TrackChoice; } }
        private void OnDestroy()
        {
            if (ownsRuntimeFont && runtimeFont != null) Destroy(runtimeFont);
            if (roundedSprite != null) Destroy(roundedSprite);
            if (roundedTexture != null) Destroy(roundedTexture);
        }
        private void Show(InterventionState state)
        {
            SelectForState(state);
            bool testFlow = controller.GetComponent<GlassesNotificationFlow>() != null;
            if (!(testFlow && previousState == InterventionState.Finish && state == InterventionState.Waiting))
                message.text = state == InterventionState.Finish && testFlow
                    ? "ARグラスを外して、\nPCの作業に戻ってください。" : messages[(int)state];
            previousState = state;
            // Same meaning as the existing condition: UI state applied, not a physical display timestamp.
            if (reportVisibleState) controller.ReportStateShown(state);
        }
        private void LateUpdate()
        {
            transform.position = placementRoot.TransformPoint(panelOffset);
            if (viewingCamera != null)
            {
                var direction = transform.position - viewingCamera.transform.position;
                if (direction.sqrMagnitude > 0.0001f) transform.rotation = Quaternion.LookRotation(direction, Vector3.up);
            }
            transform.localScale = Vector3.one * (metersPerPixel * displayScale);
            ((RectTransform)transform).sizeDelta = panelSize;
            message.rectTransform.sizeDelta = panelSize - new Vector2(40, 30);
            message.fontSize = fontSize;
            backgroundRect.sizeDelta = new Vector2(
                Mathf.Min(panelSize.x, message.preferredWidth + 40),
                Mathf.Min(panelSize.y, message.preferredHeight + 30));
        }
    }
}

