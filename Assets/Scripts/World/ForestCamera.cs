using System;
using DG.Tweening;
using UnityEngine;

namespace MyFreshMushroom
{
    [RequireComponent(typeof(Camera))]
    public sealed class ForestCamera : MonoBehaviour
    {
        [SerializeField] private ForestGridView forest;
        [SerializeField] private SpriteRenderer panBackground;
        [Tooltip("Start with the scene camera's position and orthographic size, within the forest camera limits.")]
        [SerializeField] private bool useSceneCameraOnStart;
        [SerializeField, Min(0)] private float margin = 0.9f;
        [SerializeField, Min(0.1f)] private float minimumZoom = 1.5f;
        [SerializeField, Min(0.01f)] private float zoomSensitivity = 0.2f;
        [SerializeField, Min(0)] private float restorationFocusSeconds = 0.65f;
        [SerializeField, Min(0.1f)] private float restorationOrthographicSize = 8f;
        private Camera targetCamera;
        private float previousAspect;
        private float maximumZoom;
        private Tween focusTween;
        private Action onFocusFinished;

        private void OnEnable()
        {
            targetCamera = GetComponent<Camera>();
            if (maximumZoom <= 0) ApplyStartView();
        }

        // A single aspect check is needed to keep the map visible when Game view is resized.
        private void LateUpdate()
        {
            if (maximumZoom <= 0) ApplyStartView();
            else if (targetCamera.aspect != previousAspect) UpdateZoomLimit();
        }

        private void ApplyStartView()
        {
            if (!useSceneCameraOnStart)
            {
                ShowWholeMap();
                return;
            }

            Vector3 position = transform.position;
            float size = targetCamera.orthographicSize;
            UpdateZoomLimit();
            if (maximumZoom <= 0) return;
            targetCamera.orthographicSize = ClampZoom(size);
            transform.position = ClampToPanBounds(position);
        }

        private void OnDisable() => FinishFocus();

        public void ShowWholeMap()
        {
            FinishFocus();
            UpdateZoomLimit();
            if (maximumZoom <= 0) return;
            targetCamera.orthographicSize = maximumZoom;
            Vector3 centre = forest.MapBounds.center;
            centre.z = transform.position.z;
            transform.position = ClampToPanBounds(centre);
        }

        internal bool TryFocus(Vector3 centre, Action finished)
        {
            if (!isActiveAndEnabled || focusTween != null) return false;
            centre.z = transform.position.z;
            float targetSize = ClampZoom(restorationOrthographicSize);
            if (restorationFocusSeconds <= 0 ||
                (transform.position == centre && Mathf.Approximately(targetCamera.orthographicSize, targetSize)))
            {
                targetCamera.orthographicSize = targetSize;
                transform.position = ClampToPanBounds(centre);
                return false;
            }

            var start = transform.position;
            float startSize = targetCamera.orthographicSize;
            onFocusFinished = finished;
            focusTween = DOVirtual.Float(0f, 1f, restorationFocusSeconds, progress =>
            {
                float size = Mathf.Lerp(startSize, ClampZoom(restorationOrthographicSize), progress);
                targetCamera.orthographicSize = ClampZoom(size);
                transform.position = ClampToPanBounds(Vector3.Lerp(start, centre, progress));
            }).SetEase((time, length, _, _) => Mathf.SmoothStep(0f, 1f, time / length))
                .SetUpdate(UpdateType.Late, true)
                .OnComplete(FinishFocus);
            return true;
        }

        internal void FinishFocus()
        {
            focusTween?.Kill();
            focusTween = null;
            var finished = onFocusFinished;
            onFocusFinished = null;
            finished?.Invoke();
        }

        private void UpdateZoomLimit()
        {
            if (forest == null || targetCamera.aspect <= 0) return;
            forest.Initialize();
            previousAspect = targetCamera.aspect;
            targetCamera.orthographic = true;
            bool wasFullyZoomedOut = targetCamera.orthographicSize >= maximumZoom;
            Vector3 extents = forest.MapBounds.extents;
            maximumZoom = Mathf.Max(minimumZoom, extents.y + margin, (extents.x + margin) / previousAspect);
            if (panBackground != null)
            {
                Vector3 backgroundExtents = panBackground.bounds.extents;
                maximumZoom = Mathf.Min(maximumZoom, backgroundExtents.y, backgroundExtents.x / previousAspect);
            }

            targetCamera.orthographicSize = wasFullyZoomedOut
                ? maximumZoom
                : Mathf.Min(targetCamera.orthographicSize, maximumZoom);
            transform.position = ClampToPanBounds(transform.position);
        }

        public void Pan(Vector2 previous, Vector2 current)
        {
            Move(ScreenToWorld(previous) - ScreenToWorld(current));
        }

        public void Zoom(Vector2 pointer, float scroll)
        {
            Vector3 before = ScreenToWorld(pointer);
            targetCamera.orthographicSize = ClampZoom(targetCamera.orthographicSize * Mathf.Exp(-scroll * zoomSensitivity));
            Move(before - ScreenToWorld(pointer));
        }

        private float ClampZoom(float size) => Mathf.Clamp(size, Mathf.Min(minimumZoom, maximumZoom), maximumZoom);

        private Vector3 ScreenToWorld(Vector2 pointer) =>
            targetCamera.ScreenToWorldPoint(new Vector3(pointer.x, pointer.y, targetCamera.nearClipPlane));

        private void Move(Vector3 delta) => transform.position = ClampToPanBounds(transform.position + delta);

        private Vector3 ClampToPanBounds(Vector3 position)
        {
            Bounds bounds = panBackground != null ? panBackground.bounds : forest.MapBounds;
            Vector3 travel = bounds.extents;
            if (panBackground != null)
            {
                float halfHeight = targetCamera.orthographicSize;
                travel.x = Mathf.Max(0, travel.x - halfHeight * targetCamera.aspect);
                travel.y = Mathf.Max(0, travel.y - halfHeight);
            }

            position.x = Mathf.Clamp(position.x, bounds.center.x - travel.x, bounds.center.x + travel.x);
            position.y = Mathf.Clamp(position.y, bounds.center.y - travel.y, bounds.center.y + travel.y);
            return position;
        }
    }
}
