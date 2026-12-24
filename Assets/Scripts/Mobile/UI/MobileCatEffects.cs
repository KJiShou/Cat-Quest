using System.Collections;
using UnityEngine;
using UnityEngine.UI;

// A non-interactive overlay shared by the forest and the existing HUD portrait.
public sealed class MobileCatEffects : MonoBehaviour
{
    [SerializeField] private Image heart;
    [SerializeField] private Image[] sparks;
    [SerializeField] private WeaponAttackArt weaponArt;

    internal static MobileCatEffects Template => Resources.Load<MobileCatEffects>("UI/MobileCatEffects");
    internal WeaponAttackArt WeaponArt => weaponArt;

    private Image[] dust;
    private RectTransform portrait;
    private Vector2 rest;
    private Quaternion angle;
    private bool arrived;

    internal static MobileCatEffects Create(Transform parent)
    {
        var template = Template;
        return template ? Instantiate(template, parent, false) : null;
    }

    private void PlaceAtCat(CharacterHomePreview view)
    {
        Clear();
        var camera = view.previewCamera;
        var bounds = view.character.bounds;
        var rect = (RectTransform)transform;
        var region = (RectTransform)view.transform;
        var center = bounds.center - new Vector3(bounds.extents.x * .14f, bounds.extents.y * .10f);
        rect.anchorMin = rect.anchorMax = camera.WorldToViewportPoint(center);
        rect.sizeDelta = Vector2.one * (region.rect.height * bounds.extents.y / (2 * camera.orthographicSize));
        rect.anchoredPosition = Vector2.zero;
    }

    internal void Pet(CharacterHomePreview view)
    {
        PlaceAtCat(view);
        StartCoroutine(FloatHeart());
    }

    internal void Land(CharacterHomePreview view, bool completed = false)
    {
        PlaceAtCat(view);
        if (dust == null)
        {
            // Only the forest needs landing particles. Reuse its non-interactive template.
            dust = new Image[6];
            for (int i = 0; i < dust.Length; i++)
            {
                dust[i] = Instantiate(sparks[0], transform, false);
                dust[i].name = "Dust";
                MobileTheme.Circle(dust[i], new Color32(255, 232, 157, 255));
            }
        }
        StartCoroutine(Landing(completed));
    }

    internal void WatchReward(RectTransform face)
    {
        Clear();
        portrait = face;
        rest = face.anchoredPosition;
        angle = face.localRotation;
        var rect = (RectTransform)transform;
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        StartCoroutine(Watch());
    }

    internal void RewardArrived()
    {
        if (portrait) arrived = true;
    }

    private IEnumerator Watch()
    {
        float t = 0;
        // Follow the actual first EXP arrival. A hidden/cleared flight must never leave a raised head.
        while (!arrived && t < 1.55f && portrait && !UiMotion.Reduced)
        {
            float look = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.16f, .76f, t));
            Tilt(look, 0);
            yield return null;
            t += Time.unscaledDeltaTime;
        }
        if (arrived && portrait && !UiMotion.Reduced)
        {
            for (t = 0; t < .48f && portrait && !UiMotion.Reduced; t += Time.unscaledDeltaTime)
            {
                float u = t / .48f;
                Tilt(1 - Mathf.SmoothStep(0, 1, u), Mathf.Sin(Mathf.PI * Mathf.Clamp01(u * 1.35f)));
                Flash(u, .46f);
                yield return null;
            }
        }
        ResetVisuals();
    }

    private void Tilt(float look, float hop)
    {
        float size = ((RectTransform)transform).rect.height;
        portrait.anchoredPosition = rest + size * new Vector2(.026f * look, .048f * look + .072f * hop);
        portrait.localRotation = angle * Quaternion.Euler(0, 0, 5 * look - 8 * hop);
    }

    private IEnumerator FloatHeart()
    {
        for (float t = 0; t < .78f && !UiMotion.Reduced; t += Time.unscaledDeltaTime)
        {
            float u = t / .78f;
            float fade = 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.66f, 1, u));
            float size = .26f * (1 - Mathf.Pow(1 - Mathf.Clamp01(u * 4), 3));
            var pos = new Vector2(.16f + .06f * Mathf.Sin(u * Mathf.PI), .59f + .32f * (1 - (1 - u) * (1 - u)));
            Draw(heart, pos, size, fade);
            Draw(sparks[0], pos + new Vector2(.17f, -.04f), .1f * Mathf.Sin(u * Mathf.PI), fade);
            Draw(sparks[1], pos + new Vector2(-.16f, .06f), .07f * Mathf.Sin(u * Mathf.PI), fade);
            yield return null;
        }
        ResetVisuals();
    }

    private IEnumerator Landing(bool completed)
    {
        float duration = completed ? .62f : .27f;
        for (float t = 0; t < duration && !UiMotion.Reduced; t += Time.unscaledDeltaTime)
        {
            float u = Mathf.Clamp01(t / .27f);
            for (int i = 0; i < dust.Length; i++)
            {
                int step = 1 + i / 2;
                float x = (i % 2 == 0 ? -step : step) * Mathf.Lerp(.05f, .12f, 1 - (1 - u) * (1 - u));
                float y = -.51f + (.14f - .02f * step) * Mathf.Sin(Mathf.PI * u);
                Draw(dust[i], new Vector2(x, y), .08f - .013f * step, 1 - u);
            }
            if (completed && t >= .08f) Flash((t - .08f) / .54f, .55f);
            yield return null;
        }
        ResetVisuals();
    }

    private void Flash(float u, float radius)
    {
        // Keep the lower half of the portrait clear for the level badge.
        int count = portrait ? 4 : sparks.Length;
        float scale = Mathf.Sin(Mathf.PI * u);
        for (int i = 0; i < count; ++i)
        {
            float a = portrait ? Mathf.PI * i / (count - 1) : 2 * Mathf.PI * i / count + .42f;
            var pos = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radius * (1 - .42f * (1 - u) * (1 - u));
            Draw(sparks[i], pos, (i % 2 == 0 ? .19f : .125f) * scale, Mathf.Clamp01(scale * 2));
        }
    }

    private void Draw(Image image, Vector2 offset, float size, float alpha)
    {
        var height = ((RectTransform)transform).rect.height;
        image.enabled = true;
        image.rectTransform.anchoredPosition = height * offset;
        image.rectTransform.sizeDelta = Vector2.one * (height * size);
        var color = image.color;
        color.a = alpha;
        image.color = color;
    }

    internal void Clear()
    {
        StopAllCoroutines();
        ResetVisuals();
    }

    private void ResetVisuals()
    {
        if (portrait)
        {
            portrait.anchoredPosition = rest;
            portrait.localRotation = angle;
        }
        portrait = null;
        arrived = false;
        heart.enabled = false;
        foreach (var spark in sparks) spark.enabled = false;
        if (dust != null) foreach (var particle in dust) particle.enabled = false;
    }

    private void OnDisable() => Clear();
    private void OnApplicationFocus(bool focused) { if (!focused) Clear(); }
    private void OnApplicationPause(bool paused) { if (paused) Clear(); }
}
