using System.Collections;
using UnityEngine;

// This component belongs to the mobile Equipment viewport, never to the shared ninja.
[DisallowMultipleComponent]
public sealed class MobileWeaponPreview : MonoBehaviour
{
    private readonly MobileCatPose pose = new();
    private readonly WeaponAttackEffect effect = new();
    private CharacterHomePreview view;
    private float initialSize;
    private int loadedStyle;

    internal void Play(CharacterHomePreview preview, string id)
    {
        StopPreview();
        if (!pose.Begin(preview)) return;
        view = preview;
        initialSize = view.backgroundOrthographicSize;
        int style = WeaponAttackArt.Style(id);
        if (style != 0)
        {
            var template = MobileCatEffects.Template;
            var art = template ? template.WeaponArt : null;
            if (!art || !art.unarmedCombat) { StopPreview(); return; }
            pose.UseController(art.unarmedCombat);
            if (loadedStyle != style)
            {
                effect.Configure(art.Effect(style), view.character.transform.parent, style, view.character);
                loadedStyle = style;
            }
        }
        StartCoroutine(TryWeapon(style));
    }

    private IEnumerator TryWeapon(int style)
    {
        // Keep the blade arc inside the gap between the header and the backpack.
        const float closeUp = .88f;
        yield return Zoom(1, closeUp, .15f);
        if (pose.Active)
        {
            pose.Play(style == 0 ? "ninja-slash" : "Attack");
            float duration = style == 0 ? .5f : .625f;
            bool impact = false;
            for (float t = 0; t < duration && pose.Active; t += Time.unscaledDeltaTime)
            {
                if (!impact && style != 0 && t >= duration * .45f)
                {
                    impact = true;
                    var source = view.character.bounds;
                    var target = new Bounds(source.center + Vector3.right * source.size.y * .88f, source.size);
                    effect.Play(source, target, 1);
                }
                yield return null;
            }
        }
        if (pose.Active)
        {
            pose.Play(style == 0 ? "ninja-idle" : "Idle");
            yield return Zoom(closeUp, 1, .27f);
        }
        Restore();
    }

    private IEnumerator Zoom(float from, float to, float duration)
    {
        for (float t = 0; t < duration && pose.Active; t += Time.unscaledDeltaTime)
        {
            view.backgroundOrthographicSize = initialSize * Mathf.SmoothStep(from, to, t / duration);
            yield return null;
        }
        if (pose.Active) view.backgroundOrthographicSize = initialSize * to;
    }

    private void Restore()
    {
        effect.Stop();
        pose.Restore();
        if (view) view.backgroundOrthographicSize = initialSize;
        view = null;
    }

    internal void StopPreview()
    {
        StopAllCoroutines();
        Restore();
    }

    private void OnDisable() => StopPreview();
    private void OnApplicationFocus(bool focused) { if (!focused) StopPreview(); }
    private void OnApplicationPause(bool paused) { if (paused) StopPreview(); }
    private void OnDestroy() => effect.Clear();
}
