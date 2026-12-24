using System;
using System.Linq;
using UnityEngine;

// Animation is presentation only. The deterministic simulation owns every hit.
[DefaultExecutionOrder(-100)]
public sealed class BossBattleActors : MonoBehaviour
{
    public RuntimeAnimatorController catController, bossController;
    public GameObject orcPrefab, demonPrefab;
    public GameObject[] weaponSlashPrefabs;
    public WeaponAttackArt weaponAttackArt;
    readonly WeaponAttackEffect weaponEffect=new WeaponAttackEffect();
    int weaponStyle;
    GameObject slash;
    ParticleSystem[] slashParticles;
    int slashTier;
    float slashSpeed=1;
    public int WeaponEffectTier => slashTier;
    Transform stage,cat,boss,originalBoss;
    int originalBossId;
    Animator catAnimator,bossAnimator;
    Vector3 home, bossScale;
    PoseSnapshot catPose, bossPose, originalBossPose;
    // Death clips animate transforms that idle does not key. Restore the authored rig,
    // then rebind so those unkeyed values cannot leak into the next battle.
    sealed class PoseSnapshot
    {
        readonly Transform[] nodes;
        readonly Vector3[] positions, scales;
        readonly Quaternion[] rotations;
        public PoseSnapshot(Transform root) {
            nodes=root.GetComponentsInChildren<Transform>(true);
            positions=nodes.Select(t=>t.localPosition).ToArray();
            rotations=nodes.Select(t=>t.localRotation).ToArray();
            scales=nodes.Select(t=>t.localScale).ToArray();
        }
        public void Restore() {
            for(int i=0;i<nodes.Length;i++) if(nodes[i]) {
                nodes[i].localPosition=positions[i];nodes[i].localRotation=rotations[i];nodes[i].localScale=scales[i];
            }
        }
    }
    // Remove last frame's additive pose before Animator evaluation, then layer the
    // impact over this frame's animated pose in LateUpdate. No attack state restart.
    sealed class HitRecoil
    {
        const float Duration=.32f;
        Transform target;
        Vector3 position,scale;
        Quaternion rotation;
        float age=Duration,direction,distance;
        bool applied;
        public bool Active=>age<Duration;
        public void Trigger(Transform victim,Transform attacker,SpriteRenderer[] renderers)
        {
            Remove();target=victim;age=.045f;direction=victim.position.x>=attacker.position.x?1:-1;
            var bounds=renderers[0].bounds;
            foreach(var renderer in renderers)if(renderer)bounds.Encapsulate(renderer.bounds);
            distance=Mathf.Clamp(bounds.size.y*.16f,.06f,.5f);
        }
        public void Remove()
        {
            if(applied&&target){target.localPosition=position;target.localRotation=rotation;target.localScale=scale;}
            applied=false;
        }
        public void Apply(float delta)
        {
            if(!Active||!target)return;
            float t=age/Duration;
            // Fast impact, small overshoot, then an exact return to the animated pose.
            float kick=t<.2f?Mathf.Sin(t/.2f*Mathf.PI*.5f):Mathf.Cos((t-.2f)/.8f*Mathf.PI*.5f);
            float rebound=Mathf.Sin(t*Mathf.PI*3)*(1-t)*.12f;
            float strength=kick*(1-t)+rebound;
            position=target.localPosition;rotation=target.localRotation;scale=target.localScale;
            var worldOffset=Vector3.right*(direction*distance*strength);
            target.localPosition=position+(target.parent?target.parent.InverseTransformVector(worldOffset):worldOffset);
            target.localRotation=rotation*Quaternion.Euler(0,0,-direction*13*strength);
            target.localScale=Vector3.Scale(scale,new Vector3(1-.18f*strength,1+.10f*strength,1));
            applied=true;age=Mathf.Min(Duration,age+delta);
        }
        public void Clear(){Remove();age=Duration;}
    }
    readonly HitRecoil catRecoil=new HitRecoil(),bossRecoil=new HitRecoil();
    const float HitStopDuration=.055f,ShakeDuration=.16f;
    float stoppedTime,catResumeSpeed,bossResumeSpeed,shakeRemaining;
    Transform stageCamera;
    Vector3 cameraPosition;
    bool cameraOffsetApplied,hitStopped;
    bool combatActive;
    public const float VictoryDuration=1.8f;
    const float VictoryHold=.16f;
    float victoryAge;
    bool victoryPlaying,deathStarted;
    Camera victoryCamera;
    float cameraSize,cameraFov;
    public bool IsFinishingVictory=>victoryPlaying&&victoryAge<VictoryDuration;
    public bool IsHitStopped=>hitStopped;
    public bool IsShaking=>shakeRemaining>0;
    public bool CatReacting=>catRecoil.Active;
    public bool BossReacting=>bossRecoil.Active;
    float catFlash,bossFlash;
    SpriteRenderer[] catRenderers,bossRenderers;
    public float RunProgress {get;private set;}
    public bool Ready => catAnimator && bossAnimator;
    public float CatAnimationSpeed => catAnimator ? (IsHitStopped?catResumeSpeed:catAnimator.speed) : 0;
    public Transform Cat => cat;
    public Transform Boss => boss;
    Vector3 authoredHome, stageBoss;
    Camera mobileCamera;
    float framedAspect;
    Vector3 previewCameraPosition, duelCameraPosition;

    // Reframe the live stage only. Keep the original camera depth, sword range and run duration.
    void FrameMobileStage()
    {
        if (!mobileCamera || victoryPlaying || exiting) return;
        float aspect = (float)Screen.width / Mathf.Max(1, Screen.height);
        if (Mathf.Approximately(aspect, framedAspect)) return;
        framedAspect = aspect;
        bool tall = aspect < 1;
        // The Old Forest actors are smaller in world space than the forest and lava casts.
        float span = originalBossId == 2 ? 17f : 21.5f;
        float separation = stageBoss.x - authoredHome.x;
        float height = tall ? Mathf.Max(span, span * .405f / aspect)
            : Mathf.Max(span * .62f, separation / (.49f * aspect));
        float width = height * aspect;
        home = authoredHome;
        if (tall) home.x = stageBoss.x - Mathf.Min(separation, .47f * width);
        if (!combatActive && RunProgress < 1f)
        {
            var position = home;
            position.x = Mathf.Lerp(home.x, stageBoss.x - Mathf.Abs(bossScale.x) * 1.25f, RunProgress);
            cat.position = position;
        }
        var camera = mobileCamera.transform;
        float depth = stageBoss.z - camera.position.z;
        previewCameraPosition = new Vector3((home.x + stageBoss.x) * .5f, stageBoss.y + height * .15f, camera.position.z);
        duelCameraPosition = previewCameraPosition;
        duelCameraPosition.x = stageBoss.x - Mathf.Abs(bossScale.x) * .625f;
        duelCameraPosition.y += height * .04f;
        FollowApproach();
        mobileCamera.fieldOfView = 2 * Mathf.Atan(height / (2 * depth)) * Mathf.Rad2Deg;
    }
    // Use absolute endpoints so hit shake, re-entry and orientation changes cannot accumulate drift.
    void FollowApproach()
    {
        if (!mobileCamera) return;
        float follow = UiMotion.Reduced ? 0 : Mathf.SmoothStep(0, 1, RunProgress);
        mobileCamera.transform.position = Vector3.Lerp(previewCameraPosition, duelCameraPosition, follow);
    }

    public void Bind(Transform root)
    {
        if(stage==root) return;
        ClearReactions();ClearSlash();
        stage=root;stageCamera=stage.GetComponentInChildren<Camera>(true)?.transform;cat=stage.Find("Ninja Cat");
        originalBoss=stage.Find("Cyclope");originalBossId=1;
        if(!originalBoss){originalBoss=stage.Find("Orc");originalBossId=2;}
        if(!originalBoss){originalBoss=stage.Find("Demon");originalBossId=3;}
        boss=originalBoss;
        home=authoredHome=cat.position;bossScale=boss.localScale;
        stageBoss=boss.position;
        mobileCamera=MobileMainNavigation.UseAdaptiveLayout && stageCamera ? stageCamera.GetComponent<Camera>() : null;
        framedAspect=0;
        FrameMobileStage();
        catPose=new PoseSnapshot(cat);originalBossPose=bossPose=new PoseSnapshot(boss);
        catAnimator=cat.GetComponentInChildren<Animator>();catAnimator.runtimeAnimatorController=catController;
        catRenderers=cat.GetComponentsInChildren<SpriteRenderer>();
        ConfigureBoss();ResetPose();
    }
    public void Select(int id)
    {
        if(!stage) return;
        ClearReactions();
        if(boss && boss!=originalBoss) Destroy(boss.gameObject);
        originalBoss.gameObject.SetActive(id==originalBossId);
        originalBossPose.Restore();
        if(id==originalBossId) {boss=originalBoss;bossPose=originalBossPose;}
        else {
            boss=Instantiate(id==2?orcPrefab:demonPrefab,stage).transform;
            boss.position=originalBoss.position;boss.rotation=originalBoss.rotation;boss.localScale=bossScale;
            bossPose=new PoseSnapshot(boss);
        }
        ConfigureBoss();ResetPose();
    }
    void ConfigureBoss()
    {
        foreach(var demo in boss.GetComponentsInChildren<MonsterCharacterAnimation>(true)) demo.enabled=false;
        bossAnimator=boss.GetComponentInChildren<Animator>();bossAnimator.runtimeAnimatorController=bossController;
        bossRenderers=boss.GetComponentsInChildren<SpriteRenderer>();
        foreach(var a in new[]{catAnimator,bossAnimator}) {a.cullingMode=AnimatorCullingMode.AlwaysAnimate;a.updateMode=AnimatorUpdateMode.UnscaledTime;}
    }
    void Play(Animator animator,string state,float speed=1,float normalized=0)
    {
        if(!animator || !animator.isActiveAndEnabled)return;
        animator.speed=speed;animator.Play(state,0,normalized);animator.Update(0);
    }
    public void ResetPose()
    {
        exiting=false;
        combatActive=false;ClearReactions();StopSlash();
        if(!Ready)return;
        catPose.Restore();bossPose.Restore();
        if(catAnimator.isActiveAndEnabled)catAnimator.Rebind();
        if(bossAnimator.isActiveAndEnabled)bossAnimator.Rebind();
        cat.position=home;RunProgress=0;catFlash=bossFlash=0;
        FollowApproach();
        Play(catAnimator,"Idle");Play(bossAnimator,"Idle");Tint(catRenderers,Color.white);Tint(bossRenderers,Color.white);
    }
    public void StartRun(){RunProgress=0;Play(catAnimator,"Run");}
    public bool Run(float delta)
    {
        RunProgress=Mathf.Min(1,RunProgress+delta/1.1f);
        // Keep the authored ground height. Stop within sword reach of the boss.
        var dest=home;dest.x=boss.position.x-Mathf.Abs(bossScale.x)*1.25f;
        cat.position=Vector3.Lerp(home,dest,RunProgress);
        FollowApproach();
        return RunProgress>=1;
    }
    Vector3 exitFrom,exitTo;
    bool exiting;
    Color exitBossTint;
    float exitProgress;
    public void StartExit(Camera camera)
    {
        exitBossTint=bossRenderers[0].color;exiting=true;
        combatActive=false;
        if(!victoryPlaying)ClearReactions();
        StopSlash();Tint(bossRenderers,exitBossTint);
        // Restore the cat rig after a defeat without teleporting it back home.
        var position=cat.position;catPose.Restore();catAnimator.Rebind();cat.position=position;
        Play(catAnimator,"Run");
        exitFrom=cat.position;exitTo=exitFrom;exitProgress=0;
        var point=camera.WorldToViewportPoint(exitFrom);
        exitTo.x=camera.ViewportToWorldPoint(new Vector3(1.2f,point.y,point.z)).x;
    }
    public bool Exit(float delta)
    {
        exitProgress=Mathf.Min(1,exitProgress+delta/1.1f);
        cat.position=Vector3.Lerp(exitFrom,exitTo,exitProgress);
        return exitProgress>=1;
    }
    float AttackLength(Animator animator)=>animator.runtimeAnimatorController.animationClips.First(c=>c.name.Contains("slash")||c.name.Contains("attack-smash")).length;
    public void StartCombat(CombatStats catStats,CombatStats bossStats,string weaponId=null)
    {
        ClearReactions();combatActive=true;
        weaponStyle=WeaponAttackArt.Style(weaponId);
        catAnimator.runtimeAnimatorController=weaponStyle!=0&&weaponAttackArt?weaponAttackArt.unarmedCombat:catController;
        ConfigureSlash(weaponId,(float)catStats.aspd);
        // One whole attack cycle per 1 / ASPD seconds. Impact sits halfway through a cycle.
        Play(catAnimator,"Attack",catAnimator.runtimeAnimatorController.animationClips.First(c=>c.name.Contains(weaponStyle!=0&&weaponAttackArt?"pull lever":"slash")).length*(float)catStats.aspd,.5f);
        Play(bossAnimator,"Attack",AttackLength(bossAnimator)*(float)bossStats.aspd,.5f);
    }
    public void Hit(bool catAttacks)
    {
        if(!combatActive||!Ready||!isActiveAndEnabled)return;
        if(catAttacks){bossFlash=.13f;if(!UiMotion.Reduced){bossRecoil.Trigger(boss,cat,bossRenderers);PlaySlash();}}
        else {catFlash=.13f;if(!UiMotion.Reduced)catRecoil.Trigger(cat,boss,catRenderers);}
        if(UiMotion.Reduced)return;
        // Simultaneous hits share one bounded freeze instead of extending it.
        if(!IsHitStopped){
            catResumeSpeed=catAnimator.speed;bossResumeSpeed=bossAnimator.speed;
            catAnimator.speed=bossAnimator.speed=0;stoppedTime=0;hitStopped=true;
        }
        shakeRemaining=ShakeDuration;
    }
    void ReleaseHitStop(bool catchUp)
    {
        if(!IsHitStopped)return;
        hitStopped=false;
        if(catAnimator){catAnimator.speed=catResumeSpeed;if(catchUp&&catAnimator.isActiveAndEnabled)catAnimator.Update(stoppedTime);}
        if(bossAnimator){bossAnimator.speed=bossResumeSpeed;if(catchUp&&bossAnimator.isActiveAndEnabled)bossAnimator.Update(stoppedTime);}
        stoppedTime=0;
    }
    void RemoveCameraOffset()
    {
        if(cameraOffsetApplied&&stageCamera)stageCamera.localPosition=cameraPosition;
        cameraOffsetApplied=false;
    }
    void ClearReactions()
    {
        ClearVictory();
        ReleaseHitStop(false);RemoveCameraOffset();shakeRemaining=0;
        catRecoil.Clear();bossRecoil.Clear();catFlash=bossFlash=0;
        Tint(catRenderers,Color.white);Tint(bossRenderers,Color.white);
    }
    void ConfigureSlash(string weaponId,float attackSpeed){
        int tier=EquipmentRules.Find(weaponId)?.Tier??1;
        slashSpeed=Mathf.Max(1,attackSpeed);
        if(slash&&slashTier==tier&&weaponStyle==0)return;
        ClearSlash();slashTier=tier;
        if(weaponStyle!=0&&weaponAttackArt){weaponEffect.Configure(weaponAttackArt.Effect(weaponStyle),stage,weaponStyle,catRenderers[0]);return;}
        if(!stage||weaponSlashPrefabs==null||weaponSlashPrefabs.Length<tier||!weaponSlashPrefabs[tier-1])return;
        slash=Instantiate(weaponSlashPrefabs[tier-1],stage);slash.name="Weapon Slash Grade "+tier;
        slashParticles=slash.GetComponentsInChildren<ParticleSystem>(true);
        foreach(var ps in slashParticles){ps.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);var main=ps.main;main.loop=false;main.playOnAwake=false;main.useUnscaledTime=true;main.scalingMode=ParticleSystemScalingMode.Hierarchy;}
        var reference=catRenderers.FirstOrDefault();
        foreach(var renderer in slash.GetComponentsInChildren<ParticleSystemRenderer>(true)){if(reference)renderer.sortingLayerID=reference.sortingLayerID;renderer.sortingOrder=Mathf.Max(catRenderers.Max(r=>r.sortingOrder),bossRenderers.Max(r=>r.sortingOrder))+2;}
    }
    void PlaySlash(){
        if(!Ready)return;
        if(weaponStyle!=0){weaponEffect.Play(catRenderers[0].bounds,bossRenderers[0].bounds,slashSpeed);return;}
        if(!slash||slashParticles==null)return;
        var bounds=catRenderers[0].bounds;
        foreach(var renderer in catRenderers)bounds.Encapsulate(renderer.bounds);
        var point=bounds.center;point.x=Mathf.Lerp(bounds.center.x,bossRenderers[0].bounds.center.x,.6f);
        slash.transform.position=point;slash.transform.rotation=Quaternion.identity;
        slash.transform.localScale=Vector3.one*(Mathf.Max(.5f,bounds.size.y*1.4f)*.65f);
        foreach(var ps in slashParticles){ps.Stop(false,ParticleSystemStopBehavior.StopEmittingAndClear);var main=ps.main;main.simulationSpeed=slashSpeed;ps.Play(false);}
    }
    void StopSlash(){weaponEffect.Stop();if(slashParticles!=null)foreach(var ps in slashParticles)if(ps)ps.Stop(false,ParticleSystemStopBehavior.StopEmittingAndClear);}
    void ClearSlash(){weaponEffect.Clear();StopSlash();if(slash)Destroy(slash);slash=null;slashParticles=null;}
    void OnDisable(){combatActive=false;ClearReactions();StopSlash();}
    void OnApplicationFocus(bool focus){if(!focus){StopSlash();if(victoryPlaying)Finish(BattleOutcome.Victory);else ClearReactions();}}
    void OnDestroy(){ClearSlash();}
    public void Finish(BattleOutcome outcome)
    {
        exiting=false;
        combatActive=false;ClearReactions();StopSlash();
        Play(catAnimator,outcome==BattleOutcome.Defeat?"Die":"Idle");
        Play(bossAnimator,outcome==BattleOutcome.Victory?"Die":"Idle");
    }
    // Called only after a committed victory. Freeze the final attack pose, then
    // let the existing death clip breathe; never change global or simulation time.
    public void CelebrateVictory()
    {
        if(!Ready||!isActiveAndEnabled||victoryPlaying)return;
        combatActive=false;ClearReactions();StopSlash();
        victoryPlaying=true;deathStarted=false;victoryAge=0;
        catAnimator.speed=bossAnimator.speed=0;
        victoryCamera=stageCamera?stageCamera.GetComponent<Camera>():null;
        if(victoryCamera){cameraSize=victoryCamera.orthographicSize;cameraFov=victoryCamera.fieldOfView;}
    }
    void ClearVictory()
    {
        if(!victoryPlaying)return;
        victoryPlaying=false;
        if(victoryCamera){victoryCamera.orthographicSize=cameraSize;victoryCamera.fieldOfView=cameraFov;}
        victoryCamera=null;
        if(catAnimator)catAnimator.speed=1;
        if(bossAnimator)bossAnimator.speed=1;
    }
    void TickVictory(float delta)
    {
        victoryAge=Mathf.Min(VictoryDuration,victoryAge+delta);
        if(!deathStarted&&victoryAge>=VictoryHold){
            deathStarted=true;if(!exiting)Play(catAnimator,"Idle");Play(bossAnimator,"Die",.55f);
        }
        if(victoryCamera){
            float zoom=UiMotion.Reduced?0:Mathf.SmoothStep(0,1,victoryAge/.4f)*(1-Mathf.SmoothStep(0,1,(victoryAge-1.25f)/.55f));
            victoryCamera.orthographicSize=cameraSize*(1-.06f*zoom);
            victoryCamera.fieldOfView=cameraFov*(1-.06f*zoom);
        }
        if(!UiMotion.Reduced&&stageCamera&&victoryAge<.45f){
            cameraPosition=stageCamera.localPosition;
            float strength=1-victoryAge/.45f;
            stageCamera.localPosition=cameraPosition+new Vector3(Mathf.Sin(victoryAge*65),Mathf.Sin(victoryAge*49)*.45f,0)*(.085f*strength*strength);
            cameraOffsetApplied=true;
        }
        float glow=1-Mathf.SmoothStep(0,1,victoryAge/.5f);
        var tint=Color.Lerp(Color.white,new Color(1,.78f,.48f),glow);
        tint.a=1-Mathf.SmoothStep(0,1,(victoryAge-1.15f)/.65f);
        Tint(bossRenderers,tint);
        // Hold the faded corpse until dismissal/reset; don't flash back to white.
    }
    void Update()
    {
        catRecoil.Remove();bossRecoil.Remove();RemoveCameraOffset();
        FrameMobileStage();
        if(UiMotion.Reduced){ReleaseHitStop(true);shakeRemaining=0;catRecoil.Clear();bossRecoil.Clear();StopSlash();}
        if(victoryPlaying)return;
        if(IsHitStopped){
            stoppedTime+=Time.unscaledDeltaTime;
            if(stoppedTime>=HitStopDuration)ReleaseHitStop(true);
        }
        shakeRemaining=Mathf.Max(0,shakeRemaining-Time.unscaledDeltaTime);
        if(IsHitStopped)return;
        catFlash=Mathf.Max(0,catFlash-Time.unscaledDeltaTime);bossFlash=Mathf.Max(0,bossFlash-Time.unscaledDeltaTime);
        Tint(catRenderers,catFlash>0?new Color(1,.4f,.4f):Color.white);
        Tint(bossRenderers,exiting?exitBossTint:bossFlash>0?new Color(1,.4f,.4f):Color.white);
    }
    void LateUpdate()
    {
        if(victoryPlaying){TickVictory(Time.unscaledDeltaTime);return;}
        float delta=IsHitStopped?0:Time.unscaledDeltaTime;
        catRecoil.Apply(delta);bossRecoil.Apply(delta);
        // Shake only the arena camera, never the Canvas, HUD layout or input targets.
        if(stageCamera&&IsShaking){
            cameraPosition=stageCamera.localPosition;
            float strength=shakeRemaining/ShakeDuration,age=ShakeDuration-shakeRemaining;
            stageCamera.localPosition=cameraPosition+new Vector3(Mathf.Cos(age*105),Mathf.Sin(age*83)*.6f,0)*(.045f*strength*strength);
            cameraOffsetApplied=true;
        }
        Tint(catRenderers,catFlash>0?new Color(1,.4f,.4f):Color.white);
        Tint(bossRenderers,exiting?exitBossTint:bossFlash>0?new Color(1,.4f,.4f):Color.white);
    }
    static void Tint(SpriteRenderer[] renderers,Color color){if(renderers!=null)foreach(var r in renderers)if(r)r.color=color;}
}
