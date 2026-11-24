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
        [SerializeField] private Vector3 panelOffset = new Vector3(0, -0.22f, 0.35f);
        [SerializeField] private Vector2 panelSize = new Vector2(900, 400);
        [SerializeField, Min(0.00001f)] private float metersPerPixel = 0.00065f;
        [SerializeField, Min(1)] private int fontSize = 42;
        [SerializeField] private string[] messages;
        private Font runtimeFont;
        public string CurrentText => message.text;
        private void Awake()
        {
            runtimeFont = Font.CreateDynamicFontFromOSFont(new[] { "Yu Gothic", "Meiryo", "Noto Sans CJK JP", "sans-serif" }, 42);
            if (runtimeFont != null) message.font = runtimeFont;
        }
        private void OnEnable() { controller.StateChanged += Show; Show(controller.State); }
        private void OnDisable() { if (controller != null) controller.StateChanged -= Show; }
        private void OnDestroy() { if (runtimeFont != null) Destroy(runtimeFont); }
        private void Show(InterventionState state)
        {
            message.text = messages[(int)state];
            // Same meaning as the existing condition: UI state applied, not a physical display timestamp.
            controller.ReportStateShown(state);
        }
        private void LateUpdate()
        {
            transform.position = placementRoot.TransformPoint(panelOffset);
            if (viewingCamera != null)
            {
                var direction = transform.position - viewingCamera.transform.position;
                if (direction.sqrMagnitude > 0.0001f) transform.rotation = Quaternion.LookRotation(direction, Vector3.up);
            }
            transform.localScale = Vector3.one * metersPerPixel;
            ((RectTransform)transform).sizeDelta = panelSize;
            message.rectTransform.sizeDelta = panelSize - new Vector2(40, 30);
            message.fontSize = fontSize;
        }
    }
}

