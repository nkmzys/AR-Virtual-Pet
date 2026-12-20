using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace Experiment1.ARGlasses
{
    // Only the placement root moves. The animated dog stays enabled throughout tracking loss.
    public sealed class GlassesMarkerPlacement : MonoBehaviour
    {
        [SerializeField] private ARTrackedImageManager imageManager;
        [SerializeField] private Transform placementRoot;
        [SerializeField] private Camera viewingCamera;
        [SerializeField] private Renderer[] dogRenderers;
        [SerializeField] private Canvas textCanvas;
        [SerializeField] private string markerName = "dog_pome_marker";
        [SerializeField] private Vector3 markerOffset;
        [SerializeField] private float yawOffset;
        [SerializeField, Min(1)] private int stableSamples = 3;
        [SerializeField, Min(0.001f)] private float stabilityDistance = 0.03f;
        [SerializeField] private bool showScanningGuide = true;
        private readonly Color scanningGuideColor = Color.white;
        private const float scanningGuideScreenSize = 0.55f;
        private const float scanningGuideDistance = 1.2f;
        private const float scanningGuideLineWidth = 0.01f;
        private Transform guideRoot;
        private LineRenderer[] guideLines;
        private Material guideMaterial;
        private readonly Dictionary<TrackableId, Acquisition> acquisitions = new();
        private sealed class Acquisition { public int samples; public Vector3 lastPosition; public bool placed; }
        public bool HasPlacement { get; private set; }
        private bool contentAllowed = true;
        private bool showText = true;
        private Vector3 lockedLocalPosition;
        private Quaternion lockedLocalRotation;
        public void SetTextAllowed(bool allowed) { showText = allowed; SetVisible(HasPlacement && contentAllowed); }
        public void RestartPlacement()
        {
            acquisitions.Clear();
            HasPlacement = false;
            SetVisible(false);
            if (guideRoot != null) guideRoot.gameObject.SetActive(true);
            if (imageManager != null && !imageManager.enabled) imageManager.enabled = true;
        }

        public void SetContentAllowed(bool allowed)
        {
            contentAllowed = allowed;
            SetVisible(HasPlacement && allowed);
        }

        private void Awake()
        {
            SetVisible(false);
            if (showScanningGuide) CreateScanningGuide();
            Debug.Log("[GlassesMarkerPlacement] Waiting for marker: " + markerName);
        }
        private void OnEnable()
        {
            if (imageManager != null) imageManager.trackablesChanged.AddListener(OnImagesChanged);
        }
        private void OnDisable()
        {
            if (imageManager != null) imageManager.trackablesChanged.RemoveListener(OnImagesChanged);
            acquisitions.Clear();
        }
        private void OnImagesChanged(ARTrackablesChangedEventArgs<ARTrackedImage> changes)
        {
            foreach (var image in changes.added) ProcessObservation(image.trackableId, image.referenceImage.name,
                image.trackingState, new Pose(image.transform.position, image.transform.rotation));
            foreach (var image in changes.updated) ProcessObservation(image.trackableId, image.referenceImage.name,
                image.trackingState, new Pose(image.transform.position, image.transform.rotation));
            foreach (var removed in changes.removed) acquisitions.Remove(removed.Key);
        }
        // Shared by actual tracking and the Editor verifier; no camera-follow fallback.
        public void ProcessObservation(TrackableId id, string name, TrackingState state, Pose pose)
        {
            if (HasPlacement || name != markerName || placementRoot == null) return;
            if (state != TrackingState.Tracking) { acquisitions.Remove(id); return; }
            if (!acquisitions.TryGetValue(id, out var acquisition))
                acquisitions[id] = acquisition = new Acquisition();
            if (acquisition.placed) return;
            if (acquisition.samples > 0 && Vector3.Distance(pose.position, acquisition.lastPosition) > stabilityDistance)
                acquisition.samples = 0;
            acquisition.lastPosition = pose.position;
            if (++acquisition.samples < stableSamples) return;
            var position = pose.position + pose.rotation * markerOffset;
            var forward = viewingCamera != null ? viewingCamera.transform.position - position : pose.rotation * Vector3.forward;
            forward = Vector3.ProjectOnPlane(forward, Vector3.up);
            var rotation = forward.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(forward, Vector3.up) : Quaternion.identity;
            placementRoot.SetPositionAndRotation(position, rotation * Quaternion.Euler(0, yawOffset, 0));
            lockedLocalPosition = placementRoot.localPosition;
            lockedLocalRotation = placementRoot.localRotation;
            acquisition.placed = true;
            HasPlacement = true;
            SetVisible(contentAllowed);
            if (guideRoot != null) guideRoot.gameObject.SetActive(false);
            Debug.Log("[GlassesMarkerPlacement] Marker placed at " + position);

        }
    private void LateUpdate()
    {
        if (HasPlacement)
        {
            if (placementRoot != null)
                placementRoot.SetLocalPositionAndRotation(lockedLocalPosition, lockedLocalRotation);
            if (imageManager != null && imageManager.enabled) imageManager.enabled = false;
            return;
        }
        if (!showScanningGuide || HasPlacement || guideRoot == null)
        {
            return;
        }

        Camera camera = viewingCamera != null ? viewingCamera : Camera.main;
        if (camera == null)
        {
            return;
        }

        guideRoot.gameObject.SetActive(true);
        guideRoot.SetPositionAndRotation(
            camera.transform.position + camera.transform.forward * scanningGuideDistance,
            camera.transform.rotation);

        float squareSize = 2f * scanningGuideDistance * Mathf.Tan(camera.fieldOfView * 0.5f * Mathf.Deg2Rad) * scanningGuideScreenSize;
        float cornerLength = squareSize * 0.2f;

        Vector3 topLeft = new Vector3(-squareSize * 0.5f, squareSize * 0.5f, 0f);
        Vector3 topRight = new Vector3(squareSize * 0.5f, squareSize * 0.5f, 0f);
        Vector3 bottomLeft = new Vector3(-squareSize * 0.5f, -squareSize * 0.5f, 0f);
        Vector3 bottomRight = new Vector3(squareSize * 0.5f, -squareSize * 0.5f, 0f);

        SetCorner(0, topLeft, Vector3.right, Vector3.down, cornerLength);
        SetCorner(2, topRight, Vector3.left, Vector3.down, cornerLength);
        SetCorner(4, bottomLeft, Vector3.right, Vector3.up, cornerLength);
        SetCorner(6, bottomRight, Vector3.left, Vector3.up, cornerLength);
    }

    private void CreateScanningGuide()
    {
        guideMaterial = new Material(Shader.Find("Sprites/Default"));
        guideMaterial.color = scanningGuideColor;

        guideRoot = new GameObject("Dog Marker Scanning Guide").transform;
        guideLines = new LineRenderer[8];

        for (int i = 0; i < guideLines.Length; i++)
        {
            var lineObject = new GameObject($"Guide Line {i}");
            lineObject.transform.SetParent(guideRoot, false);

            var line = lineObject.AddComponent<LineRenderer>();
            line.useWorldSpace = false;
            line.positionCount = 2;
            line.startWidth = scanningGuideLineWidth;
            line.endWidth = scanningGuideLineWidth;
            line.material = guideMaterial;
            line.startColor = scanningGuideColor;
            line.endColor = scanningGuideColor;
            line.numCapVertices = 2;
            guideLines[i] = line;
        }
    }

    private void SetCorner(int lineIndex, Vector3 corner, Vector3 horizontalDirection, Vector3 verticalDirection, float length)
    {
        guideLines[lineIndex].SetPosition(0, corner);
        guideLines[lineIndex].SetPosition(1, corner + horizontalDirection * length);
        guideLines[lineIndex + 1].SetPosition(0, corner);
        guideLines[lineIndex + 1].SetPosition(1, corner + verticalDirection * length);
    }


        private void OnDestroy()
        {
            if (guideRoot != null) Destroy(guideRoot.gameObject);
            if (guideMaterial != null) Destroy(guideMaterial);
        }
        private void SetVisible(bool visible)
        {
            foreach (var renderer in dogRenderers) if (renderer != null) renderer.enabled = visible;
            if (textCanvas != null) textCanvas.enabled = visible && showText;
        }
    }
}
