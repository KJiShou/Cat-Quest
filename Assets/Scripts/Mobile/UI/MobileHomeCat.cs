using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;

// The home and equipment cameras share one scene actor. Take a temporary pose
// only while visible and give back the exact transform and animation on exit.
internal sealed class MobileCatPose
{
    private Animator actor;
    private SpriteRenderer sprite;
    private AnimatorStateInfo previous;
    private RuntimeAnimatorController controller;
    private AnimatorUpdateMode updateMode;
    private bool flipped;
    private float speed;

    internal bool Active => actor && actor.isActiveAndEnabled && !UiMotion.Reduced;
    internal Vector3 Origin { get; private set; }
    internal Vector3 Position { set => actor.transform.position = value; }
    internal void FaceLeft(bool left) => sprite.flipX = left != flipped;

    internal bool Begin(CharacterHomePreview view)
    {
        Restore();
        if (UiMotion.Reduced || !view || !view.isActiveAndEnabled || !view.previewCamera) return false;
        var animator = view.CharacterAnimator;
        if (!view.character || !animator || !animator.isActiveAndEnabled || !animator.runtimeAnimatorController) return false;
        actor = animator;
        sprite = view.character;
        Origin = actor.transform.position;
        previous = actor.GetCurrentAnimatorStateInfo(0);
        controller = actor.runtimeAnimatorController;
        speed = actor.speed;
        flipped = sprite.flipX;
        updateMode = actor.updateMode;
        actor.updateMode = AnimatorUpdateMode.UnscaledTime;
        return true;
    }

    internal void UseController(RuntimeAnimatorController other)
    {
        actor.runtimeAnimatorController = other;
        actor.Update(0);
    }

    internal void Play(string state, float rate = 1)
    {
        int hash = Animator.StringToHash(actor.GetLayerName(0) + "." + state);
        if (!actor.HasState(0, hash)) return;
        actor.speed = rate;
        actor.Play(hash, 0, 0);
    }

    internal void Restore()
    {
        if (!actor) return;
        if (actor.runtimeAnimatorController != controller) actor.runtimeAnimatorController = controller;
        actor.transform.position = Origin;
        sprite.flipX = flipped;
        actor.updateMode = updateMode;
        actor.speed = speed;
        if (previous.fullPathHash != 0 && actor.isActiveAndEnabled)
        {
            actor.Play(previous.fullPathHash, 0, previous.normalizedTime);
            actor.Update(0);
        }
        actor = null;
    }
}

[DisallowMultipleComponent]
public sealed class MobileHomeCat : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
{
    private readonly MobileCatPose pose = new();
    private CharacterHomePreview view;
    private MobileCatEffects effects;
    private int? finger;
    private Vector2 down;
    private float pressedAt;
    private bool departing;
    private float Height => view.previewCamera.orthographicSize * 2;

    internal void Bind(CharacterHomePreview preview) => view = preview;

    public void OnPointerDown(PointerEventData data)
    {
        if (finger.HasValue || data.button != PointerEventData.InputButton.Left ||
            !CanInteract() || !OverCat(data)) return;
        finger = data.pointerId;
        down = data.position;
        pressedAt = Time.unscaledTime;
    }

    public void OnPointerUp(PointerEventData data)
    {
        if (data.pointerId != finger) return;
        finger = null;
        if (!CanInteract() || Time.unscaledTime - pressedAt > .85f) return;
        Vector2 delta = (data.position - down) / MobileMainNavigation.DisplayDensity;
        bool swipe = delta.y >= 26 && delta.y > Mathf.Abs(delta.x) * 1.25f;
        if (!swipe && (delta.sqrMagnitude > 14 * 14 || !OverCat(data))) return;
        if (!pose.Begin(view)) return;
        if (effects) effects.Clear();
        StartCoroutine(swipe ? Flip() : Pet());
    }

    private bool CanInteract() => isActiveAndEnabled && !departing && !pose.Active && !UiMotion.Reduced &&
        view && view.isActiveAndEnabled && view.character && view.previewCamera;

    private bool OverCat(PointerEventData data)
    {
        var surface = (RectTransform)view.transform;
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(surface, data.position,
                data.pressEventCamera, out var local) || !surface.rect.Contains(local)) return false;
        var camera = view.previewCamera;
        var bounds = view.character.bounds;
        if (bounds.extents.x <= 0 || bounds.extents.y <= 0) return false;
        Vector2 uv = Rect.PointToNormalized(surface.rect, local);
        var point = camera.ViewportToWorldPoint(new Vector3(uv.x, uv.y, bounds.center.z - camera.transform.position.z));
        // The ninja sequence includes transparent padding and space for the sword.
        float x = (point.x - bounds.center.x) / bounds.extents.x;
        float y = (point.y - bounds.center.y) / bounds.extents.y;
        return x >= -.52f && x <= .29f && y >= -.67f && y <= .43f;
    }

    private MobileCatEffects Effects => effects ? effects : effects = MobileCatEffects.Create(view.transform);

    private IEnumerator Pet()
    {
        pose.Play("ninja-idle active", 1.5f);
        if (Effects) effects.Pet(view);
        for (float t = 0; t < .8f && pose.Active; t += Time.unscaledDeltaTime)
        {
            pose.Position = pose.Origin + Vector3.up * (Height * .007f * Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / .32f)));
            yield return null;
        }
        pose.Restore();
    }

    private IEnumerator Flip()
    {
        pose.Play("ninja-crouch");
        yield return new WaitForSecondsRealtime(.10f);
        if (pose.Active)
        {
            pose.Play("ninja-jump A", 2);
            bool rolling = false, falling = false;
            for (float t = 0; t < .57f && pose.Active; t += Time.unscaledDeltaTime)
            {
                if (t >= .14f && !rolling) { pose.Play("ninja-air roll", .88f); rolling = true; }
                if (t >= .425f && !falling) { pose.Play("ninja-jump B", 2); falling = true; }
                pose.Position = pose.Origin + Vector3.up * (Height * .12f * Mathf.Sin(Mathf.PI * t / .57f));
                yield return null;
            }
        }
        yield return Land();
        pose.Restore();
    }

    private IEnumerator Land(bool completed = false)
    {
        if (!pose.Active) yield break;
        pose.Position = pose.Origin;
        if (Effects) effects.Land(view, completed);
        pose.Play("ninja-crouch");
        yield return new WaitForSecondsRealtime(.08f);
    }

    private void Path(out Vector3 ground, out Vector3 edge)
    {
        float width = Height * view.previewCamera.aspect;
        ground = pose.Origin + new Vector3(Mathf.Min(width * .28f, Height * .15f), -Height * .075f);
        edge = new Vector3(view.previewCamera.transform.position.x + width * .5f +
            view.character.bounds.extents.x * .65f, ground.y, ground.z);
    }

    private IEnumerator Jump(Vector3 from, Vector3 to, float duration, float lift)
    {
        pose.Play("ninja-jump A");
        bool falling = false;
        for (float elapsed = 0; elapsed < duration && pose.Active; elapsed += Time.unscaledDeltaTime)
        {
            float t = elapsed / duration;
            if (t >= .42f && !falling) { pose.Play("ninja-jump B"); falling = true; }
            pose.Position = Vector3.Lerp(from, to, t) + Vector3.up * (Mathf.Sin(t * Mathf.PI) * lift);
            yield return null;
        }
    }

    // The training overlay owns this coroutine and the wipe after the cat leaves.
    internal IEnumerator Depart()
    {
        ResetPose();
        if (!pose.Begin(view)) yield break;
        departing = true;
        Path(out var ground, out var edge);
        yield return Jump(pose.Origin, ground, .66f, Height * .055f);
        if (!pose.Active) yield break;
        pose.Position = ground;
        if (Effects) effects.Land(view);
        bool wide = view.previewCamera.aspect > 1;
        pose.Play(wide ? "ninja-run" : "ninja-walk", wide ? 1.6f : 1);
        for (float elapsed = 0; elapsed < .92f && pose.Active; elapsed += Time.unscaledDeltaTime)
        {
            pose.Position = Vector3.Lerp(ground, edge, elapsed / .92f);
            yield return null;
        }
        if (pose.Active) pose.Position = edge;
    }

    internal void ReturnHome(bool completed)
    {
        ResetPose();
        if (pose.Begin(view)) StartCoroutine(Return(completed));
    }

    private IEnumerator Return(bool completed)
    {
        Path(out var ground, out var edge);
        pose.FaceLeft(true);
        pose.Play("ninja-run", 1.35f);
        float duration = view.previewCamera.aspect > 1 ? .60f : .33f;
        for (float elapsed = 0; elapsed < duration && pose.Active; elapsed += Time.unscaledDeltaTime)
        {
            pose.Position = Vector3.Lerp(edge, ground, elapsed / duration);
            yield return null;
        }
        if (pose.Active) yield return Jump(ground, pose.Origin, .55f, Height * .083f);
        yield return Land(completed);
        pose.Restore();
    }

    internal void ResetPose()
    {
        StopAllCoroutines();
        departing = false;
        finger = null;
        pose.Restore();
        if (effects) effects.Clear();
    }

    private void OnDisable() => ResetPose();
    private void OnApplicationFocus(bool focused) { if (!focused) ResetPose(); }
    private void OnApplicationPause(bool paused) { if (paused) ResetPose(); }
}
