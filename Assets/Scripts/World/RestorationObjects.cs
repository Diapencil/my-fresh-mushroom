using System;
using System.Collections.Generic;
using DG.Tweening;
using UnityEngine;

namespace MyFreshMushroom
{
    [DisallowMultipleComponent]
    public sealed class RestorationObjects : MonoBehaviour
    {
        [SerializeField] private RestorationGroup moss = new RestorationGroup(0.1f, 1.2f, 0.06f, Ease.InOutSine);
        [SerializeField] private RestorationGroup trees = new RestorationGroup(0.2f, 1.55f, 0.3f, Ease.OutCubic);
        [SerializeField] private RestorationGroup leaves = new RestorationGroup(0.3f, 1.1f, 0.16f, Ease.OutBack, 0.95f);
        [SerializeField] private RestorationGroup flowers = new RestorationGroup(0.4f, 0.55f, 0.09f, Ease.OutBack, 1.35f, 0.1f);
        [SerializeField] private RestorationGroup mushrooms = new RestorationGroup(0.7f, 0.65f, 0.12f, Ease.OutBack, 1.5f);
        [SerializeField] private RestorationGroup grass = new RestorationGroup(0.4f, 0.55f, 0.09f, Ease.OutBack, 1.35f, 0.1f);

        internal void InsertInto(Sequence sequence, Func<Vector3, float> arrival)
        {
            var mossTimes = new Dictionary<Transform, float>();
            moss.Insert(sequence, arrival, RestorationMotion.Fade, mossTimes);
            trees.Insert(sequence, arrival, RestorationMotion.Grow);
            leaves.Insert(sequence, arrival, RestorationMotion.Grow);
            flowers.Insert(sequence, arrival, RestorationMotion.Grow);
            mushrooms.Insert(sequence, arrival, RestorationMotion.Grow, mossTimes);
            grass.Insert(sequence, arrival, RestorationMotion.Grow);
        }
    }

    internal enum RestorationMotion { Grow, Fade, Remove }

    [Serializable]
    internal sealed class RestorationGroup
    {
        [Serializable]
        private sealed class Entry
        {
            public Transform target;
            [Tooltip("Optional ground contact point. Use the same anchor for moss and its mushrooms.")]
            public Transform timingAnchor;
            [Tooltip("Optional shadow to fade with a growing tree or disappearing branch.")]
            public SpriteRenderer shadow;
        }

        [SerializeField] private Entry[] targets = Array.Empty<Entry>();
        [SerializeField] private float offset;
        [SerializeField, Min(0.01f)] private float duration;
        [SerializeField, Min(0)] private float interval;
        [SerializeField] private Ease ease;
        [SerializeField, Min(0)] private float overshoot;
        [SerializeField, Min(0)] private float durationVariation;

        internal RestorationGroup(float offset, float duration, float interval, Ease ease,
            float overshoot = 1f, float durationVariation = 0f)
        {
            this.offset = offset;
            this.duration = duration;
            this.interval = interval;
            this.ease = ease;
            this.overshoot = overshoot;
            this.durationVariation = durationVariation;
        }

        internal void Insert(Sequence sequence, Func<Vector3, float> arrival, RestorationMotion motion,
            Dictionary<Transform, float> mossTimes = null)
        {
            var schedule = new List<(Entry entry, Transform anchor, float start, int index)>();
            for (int i = 0; i < targets.Length; i++)
            {
                var entry = targets[i];
                if (entry?.target == null) continue;
                var anchor = entry.timingAnchor != null ? entry.timingAnchor : entry.target;
                float start = Mathf.Max(0f, arrival(anchor.position) + offset);
                if (motion == RestorationMotion.Grow && mossTimes != null && mossTimes.TryGetValue(anchor, out float ready))
                    start = Mathf.Max(start, ready);
                schedule.Add((entry, anchor, start, i));
            }

            // Keep Inspector order for a shared anchor. Only stagger arrivals that would overlap.
            schedule.Sort((a, b) => a.start == b.start ? a.index.CompareTo(b.index) : a.start.CompareTo(b.start));
            float next = 0f;
            foreach (var item in schedule)
            {
                var target = item.entry.target;
                var shadow = item.entry.shadow;
                float start = Mathf.Max(next, item.start);
                next = start + interval;
                float seconds = Mathf.Max(0.01f, duration + (item.index % 3 - 1) * durationVariation);
                if (motion == RestorationMotion.Grow)
                {
                    var scale = target.localScale;
                    target.localScale = Vector3.zero;
                    sequence.Insert(start, target.DOScale(scale, seconds).SetEase(ease, overshoot));
                    if (shadow != null) FadeIn(sequence, shadow, start, seconds, Ease.OutCubic);
                }
                else if (motion == RestorationMotion.Remove)
                {
                    sequence.Insert(start, target.DOScale(Vector3.zero, seconds).SetEase(ease, overshoot)
                        .OnComplete(() => { if (target != null) target.gameObject.SetActive(false); }));
                    if (target.TryGetComponent<SpriteRenderer>(out var sprite))
                        sequence.Insert(start, sprite.DOFade(0f, seconds).SetEase(ease));
                    if (shadow != null) sequence.Insert(start, shadow.DOFade(0f, seconds).SetEase(ease));
                }
                else
                {
                    foreach (var sprite in target.GetComponentsInChildren<SpriteRenderer>())
                        FadeIn(sequence, sprite, start, seconds, ease);
                    if (mossTimes != null) mossTimes[item.anchor] = start + seconds * 0.5f;
                }
            }
        }

        private static void FadeIn(Sequence sequence, SpriteRenderer sprite, float start, float seconds, Ease ease)
        {
            var color = sprite.color;
            float alpha = color.a;
            color.a = 0f;
            sprite.color = color;
            sequence.Insert(start, sprite.DOFade(alpha, seconds).SetEase(ease));
        }
    }
}
