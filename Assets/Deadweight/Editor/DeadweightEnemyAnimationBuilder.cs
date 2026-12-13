#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

/// <summary>
/// Generates expressive, full-body Humanoid muscle-space AnimationClips and builds complete
/// AnimatorControllers for Shadow/Robber enemies (Enemy_Shadow.controller) and the 3-Act Boss
/// (Boss_Monster.controller), combining custom horror clips with Mixamo Swimming/TreadingWater.
/// </summary>
[InitializeOnLoad]
public static class DeadweightEnemyAnimationBuilder
{
    public const string EnemyAnimFolder = "Assets/Deadweight/Animations/Enemies";
    public const string EnemyControllerPath = "Assets/Deadweight/Animations/Enemy_Shadow.controller";
    public const string BossControllerPath = "Assets/Deadweight/Animations/Boss_Monster.controller";

    private const string MixamoSwimPath = "Assets/Deadweight/Animations/Swimming.fbx";
    private const string MixamoTreadPath = "Assets/Deadweight/Animations/Treading_Water.fbx";
    private const string StraightLegsRebuildPrefKey = "Deadweight_EnemyAnimStraightLegs_V9_FluidWraith";

    private static HashSet<string> validMuscles;

    static DeadweightEnemyAnimationBuilder()
    {
        EditorApplication.delayCall += AutoRebuildIfNeeded;
    }

    private static void AutoRebuildIfNeeded()
    {
        if (Application.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode) return;
        if (EditorPrefs.GetBool(StraightLegsRebuildPrefKey, false)) return;
        EditorPrefs.SetBool(StraightLegsRebuildPrefKey, true);
        BuildAllEnemyAndBossAnimations();
    }

    public static void BatchRebuildAllAnimations()
    {
        BuildAllEnemyAndBossAnimations();
        Debug.Log("[Deadweight] BatchRebuildAllAnimations completed cleanly.");
    }

    [MenuItem("Tools/Deadweight/19. Rebuild Enemy & Boss Animations")]
    public static void BuildAllEnemyAndBossAnimations()
    {
        EnsureFolder("Assets/Deadweight", "Animations");
        EnsureFolder("Assets/Deadweight/Animations", "Enemies");

        CacheValidMuscleNames();

        // 1. Generate all Enemy clips
        AnimationClip enemySpawn  = SaveClip("Enemy_Spawn",  BuildEnemySpawnClip(),  loop: false);
        AnimationClip enemyIdle   = SaveClip("Enemy_Idle",   BuildEnemyIdleClip(),   loop: true);
        AnimationClip enemyChase  = SaveClip("Enemy_Chase",  BuildEnemyChaseClip(),  loop: true);
        AnimationClip enemyClimb  = SaveClip("Enemy_Climb",  BuildEnemyClimbClip(),  loop: true);
        AnimationClip enemyAttack = SaveClip("Enemy_Attack", BuildEnemyAttackClip(), loop: false);
        AnimationClip enemyKill   = SaveClip("Enemy_Kill",   BuildEnemyKillClip(),   loop: false);
        AnimationClip enemyHit    = SaveClip("Enemy_Hit",    BuildEnemyHitClip(),    loop: false);
        AnimationClip enemyDeath  = SaveClip("Enemy_Death",  BuildEnemyDeathClip(),  loop: false);

        // 2. Generate all Boss clips
        AnimationClip bossBreachEmerge = SaveClip("Boss_BreachEmerge",      BuildBossBreachEmergeClip(),      loop: false);
        AnimationClip bossAct2Shriek   = SaveClip("Boss_Act2StaggerShriek", BuildBossAct2StaggerShriekClip(), loop: false);
        AnimationClip bossIdle         = SaveClip("Boss_Idle",              BuildBossIdleClip(),              loop: true);
        AnimationClip bossChase        = SaveClip("Boss_Chase",             BuildBossChaseClip(),             loop: true);
        AnimationClip bossRoar         = SaveClip("Boss_Roar",              BuildBossRoarClip(),              loop: false);
        AnimationClip bossSlash        = SaveClip("Boss_AttackSlash",       BuildBossSlashClip(),             loop: false);
        AnimationClip bossHeavySmash   = SaveClip("Boss_HeavySmash",        BuildBossHeavySmashClip(),        loop: false);
        AnimationClip bossTelegraph    = SaveClip("Boss_LungeTelegraph",    BuildBossLungeTelegraphClip(),    loop: false);
        AnimationClip bossLungeAir     = SaveClip("Boss_LungeAir",          BuildBossLungeAirClip(),          loop: true);
        AnimationClip bossKill         = SaveClip("Boss_Kill",              BuildBossKillClip(),              loop: false);
        AnimationClip bossHit          = SaveClip("Boss_Hit",               BuildEnemyHitClip(),              loop: false);
        AnimationClip bossFakeDeath    = SaveClip("Boss_FakeDeath",         BuildBossFakeDeathClip(),         loop: false);
        AnimationClip bossResurrect    = SaveClip("Boss_Resurrect",         BuildBossResurrectClip(),         loop: false);
        AnimationClip bossDeath        = SaveClip("Boss_Death",             BuildBossDeathClip(),             loop: false);

        AnimationClip swimClip  = LoadFirstClip(MixamoSwimPath) ?? enemyChase;
        AnimationClip treadClip = LoadFirstClip(MixamoTreadPath) ?? enemyIdle;

        // 3. Build AnimatorControllers
        BuildEnemyAnimatorController(enemySpawn, enemyIdle, enemyChase, swimClip, treadClip, enemyClimb, enemyAttack, enemyKill, enemyHit, enemyDeath);
        BuildBossAnimatorController(bossBreachEmerge, bossAct2Shriek, bossIdle, bossChase, swimClip, bossRoar, bossSlash, bossHeavySmash, bossTelegraph, bossLungeAir, bossKill, bossHit, bossFakeDeath, bossResurrect, bossDeath);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        Debug.Log("[Deadweight] Built all 22 Enemy & Boss Humanoid AnimationClips and AnimatorControllers.");
    }

    // -------------------------------------------------------------------------
    // ANIMATOR CONTROLLER BUILDERS
    // -------------------------------------------------------------------------
    private static void BuildEnemyAnimatorController(
        AnimationClip spawn, AnimationClip idle, AnimationClip chase,
        AnimationClip swim, AnimationClip tread, AnimationClip climb,
        AnimationClip attack, AnimationClip kill, AnimationClip hit, AnimationClip death)
    {
        if (File.Exists(EnemyControllerPath)) AssetDatabase.DeleteAsset(EnemyControllerPath);
        AnimatorController ctrl = AnimatorController.CreateAnimatorControllerAtPath(EnemyControllerPath);

        ctrl.AddParameter("Speed", AnimatorControllerParameterType.Float);
        ctrl.AddParameter("SwimSpeed", AnimatorControllerParameterType.Float);
        ctrl.AddParameter("IsSwimming", AnimatorControllerParameterType.Bool);
        ctrl.AddParameter("IsClimbing", AnimatorControllerParameterType.Bool);
        ctrl.AddParameter("IsDead", AnimatorControllerParameterType.Bool);
        ctrl.AddParameter("Spawn", AnimatorControllerParameterType.Trigger);
        ctrl.AddParameter("Attack", AnimatorControllerParameterType.Trigger);
        ctrl.AddParameter("KillPlayer", AnimatorControllerParameterType.Trigger);
        ctrl.AddParameter("Hit", AnimatorControllerParameterType.Trigger);
        ctrl.AddParameter("Die", AnimatorControllerParameterType.Trigger);

        AnimatorStateMachine sm = ctrl.layers[0].stateMachine;

        AnimatorState stIdle   = sm.AddState("Idle",          new Vector3(240, 0, 0));   stIdle.motion = idle;
        AnimatorState stChase  = sm.AddState("Chase",         new Vector3(500, 0, 0));   stChase.motion = chase; stChase.speed = 1.15f;
        AnimatorState stSpawn  = sm.AddState("Spawn",         new Vector3(0, 0, 0));     stSpawn.motion = spawn;
        AnimatorState stSwim   = sm.AddState("Swimming",      new Vector3(500, 120, 0)); stSwim.motion = swim;   stSwim.speed = 1.32f;
        AnimatorState stTread  = sm.AddState("TreadingWater", new Vector3(240, 120, 0)); stTread.motion = tread;
        AnimatorState stClimb  = sm.AddState("Climbing",      new Vector3(500, 220, 0)); stClimb.motion = climb; stClimb.speed = 1.15f;
        AnimatorState stAttack = sm.AddState("Attack",        new Vector3(240, -140, 0)); stAttack.motion = attack; stAttack.speed = 1.15f;
        AnimatorState stHit    = sm.AddState("HitReact",      new Vector3(500, -140, 0)); stHit.motion = hit;
        AnimatorState stKill   = sm.AddState("KillPlayer",    new Vector3(0, -140, 0));  stKill.motion = kill;
        AnimatorState stDeath  = sm.AddState("Death",         new Vector3(0, 220, 0));   stDeath.motion = death;

        sm.defaultState = stIdle;

        // Spawn -> Idle
        var spawnExit = stSpawn.AddTransition(stIdle);
        spawnExit.hasExitTime = true; spawnExit.exitTime = 0.94f; spawnExit.duration = 0.14f;

        var anySpawn = sm.AddAnyStateTransition(stSpawn);
        anySpawn.canTransitionToSelf = false; anySpawn.hasExitTime = false; anySpawn.duration = 0.05f;
        anySpawn.AddCondition(AnimatorConditionMode.If, 0f, "Spawn");
        anySpawn.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsDead");

        // Land Idle <-> Chase
        var idleToChase = stIdle.AddTransition(stChase);
        idleToChase.hasExitTime = false; idleToChase.duration = 0.14f;
        idleToChase.AddCondition(AnimatorConditionMode.Greater, 0.15f, "Speed");
        idleToChase.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsSwimming");
        idleToChase.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsClimbing");

        var chaseToIdle = stChase.AddTransition(stIdle);
        chaseToIdle.hasExitTime = false; chaseToIdle.duration = 0.18f;
        chaseToIdle.AddCondition(AnimatorConditionMode.Less, 0.12f, "Speed");

        // Swimming / Treading
        var idleToSwim = stIdle.AddTransition(stSwim);
        idleToSwim.hasExitTime = false; idleToSwim.duration = 0.18f;
        idleToSwim.AddCondition(AnimatorConditionMode.If, 0f, "IsSwimming");
        idleToSwim.AddCondition(AnimatorConditionMode.Greater, 0.15f, "SwimSpeed");

        var chaseToSwim = stChase.AddTransition(stSwim);
        chaseToSwim.hasExitTime = false; chaseToSwim.duration = 0.18f;
        chaseToSwim.AddCondition(AnimatorConditionMode.If, 0f, "IsSwimming");

        var idleToTread = stIdle.AddTransition(stTread);
        idleToTread.hasExitTime = false; idleToTread.duration = 0.18f;
        idleToTread.AddCondition(AnimatorConditionMode.If, 0f, "IsSwimming");
        idleToTread.AddCondition(AnimatorConditionMode.Less, 0.15f, "SwimSpeed");

        var treadToSwim = stTread.AddTransition(stSwim);
        treadToSwim.hasExitTime = false; treadToSwim.duration = 0.16f;
        treadToSwim.AddCondition(AnimatorConditionMode.Greater, 0.15f, "SwimSpeed");

        var swimToTread = stSwim.AddTransition(stTread);
        swimToTread.hasExitTime = false; swimToTread.duration = 0.16f;
        swimToTread.AddCondition(AnimatorConditionMode.Less, 0.15f, "SwimSpeed");

        var swimToIdle = stSwim.AddTransition(stIdle);
        swimToIdle.hasExitTime = false; swimToIdle.duration = 0.16f;
        swimToIdle.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsSwimming");
        swimToIdle.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsClimbing");

        var treadToIdle = stTread.AddTransition(stIdle);
        treadToIdle.hasExitTime = false; treadToIdle.duration = 0.16f;
        treadToIdle.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsSwimming");
        treadToIdle.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsClimbing");

        // Climbing (from Swimming, Treading, Idle, or Chase)
        foreach (AnimatorState src in new[] { stIdle, stChase, stSwim, stTread })
        {
            var toClimb = src.AddTransition(stClimb);
            toClimb.hasExitTime = false; toClimb.duration = 0.12f;
            toClimb.AddCondition(AnimatorConditionMode.If, 0f, "IsClimbing");
        }
        var climbToChase = stClimb.AddTransition(stChase);
        climbToChase.hasExitTime = false; climbToChase.duration = 0.14f;
        climbToChase.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsClimbing");
        climbToChase.AddCondition(AnimatorConditionMode.Greater, 0.15f, "Speed");

        var climbToIdle = stClimb.AddTransition(stIdle);
        climbToIdle.hasExitTime = false; climbToIdle.duration = 0.14f;
        climbToIdle.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsClimbing");
        climbToIdle.AddCondition(AnimatorConditionMode.Less, 0.15f, "Speed");

        // Attack
        var anyAttack = sm.AddAnyStateTransition(stAttack);
        anyAttack.canTransitionToSelf = true; anyAttack.hasExitTime = false; anyAttack.duration = 0.08f;
        anyAttack.AddCondition(AnimatorConditionMode.If, 0f, "Attack");
        anyAttack.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsDead");

        var atkToChase = stAttack.AddTransition(stChase);
        atkToChase.hasExitTime = true; atkToChase.exitTime = 0.86f; atkToChase.duration = 0.14f;
        atkToChase.AddCondition(AnimatorConditionMode.Greater, 0.15f, "Speed");

        var atkToIdle = stAttack.AddTransition(stIdle);
        atkToIdle.hasExitTime = true; atkToIdle.exitTime = 0.88f; atkToIdle.duration = 0.14f;

        // Hit React
        var anyHit = sm.AddAnyStateTransition(stHit);
        anyHit.canTransitionToSelf = true; anyHit.hasExitTime = false; anyHit.duration = 0.05f;
        anyHit.AddCondition(AnimatorConditionMode.If, 0f, "Hit");
        anyHit.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsDead");

        var hitToIdle = stHit.AddTransition(stIdle);
        hitToIdle.hasExitTime = true; hitToIdle.exitTime = 0.85f; hitToIdle.duration = 0.12f;

        // Kill Player
        var anyKill = sm.AddAnyStateTransition(stKill);
        anyKill.canTransitionToSelf = false; anyKill.hasExitTime = false; anyKill.duration = 0.06f;
        anyKill.AddCondition(AnimatorConditionMode.If, 0f, "KillPlayer");
        anyKill.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsDead");

        // Death (terminal)
        var anyDie = sm.AddAnyStateTransition(stDeath);
        anyDie.canTransitionToSelf = false; anyDie.hasExitTime = false; anyDie.duration = 0.08f;
        anyDie.AddCondition(AnimatorConditionMode.If, 0f, "Die");

        EditorUtility.SetDirty(ctrl);
    }

    private static void BuildBossAnimatorController(
        AnimationClip breachEmerge, AnimationClip act2StaggerShriek,
        AnimationClip idle, AnimationClip chase, AnimationClip swim,
        AnimationClip roar, AnimationClip slash, AnimationClip heavySmash,
        AnimationClip telegraph, AnimationClip lungeAir, AnimationClip kill,
        AnimationClip hit, AnimationClip fakeDeath, AnimationClip resurrect, AnimationClip death)
    {
        if (File.Exists(BossControllerPath)) AssetDatabase.DeleteAsset(BossControllerPath);
        AnimatorController ctrl = AnimatorController.CreateAnimatorControllerAtPath(BossControllerPath);

        ctrl.AddParameter("Speed", AnimatorControllerParameterType.Float);
        ctrl.AddParameter("IsSwimming", AnimatorControllerParameterType.Bool);
        ctrl.AddParameter("IsLunging", AnimatorControllerParameterType.Bool);
        ctrl.AddParameter("IsDead", AnimatorControllerParameterType.Bool);
        ctrl.AddParameter("ActIndex", AnimatorControllerParameterType.Int);
        ctrl.AddParameter("BreachEmerge", AnimatorControllerParameterType.Trigger);
        ctrl.AddParameter("Act2Unleash", AnimatorControllerParameterType.Trigger);
        ctrl.AddParameter("Roar", AnimatorControllerParameterType.Trigger);
        ctrl.AddParameter("Attack", AnimatorControllerParameterType.Trigger);
        ctrl.AddParameter("HeavyAttack", AnimatorControllerParameterType.Trigger);
        ctrl.AddParameter("LungeTelegraph", AnimatorControllerParameterType.Trigger);
        ctrl.AddParameter("KillPlayer", AnimatorControllerParameterType.Trigger);
        ctrl.AddParameter("Hit", AnimatorControllerParameterType.Trigger);
        ctrl.AddParameter("FakeDeath", AnimatorControllerParameterType.Trigger);
        ctrl.AddParameter("Resurrect", AnimatorControllerParameterType.Trigger);
        ctrl.AddParameter("Die", AnimatorControllerParameterType.Trigger);

        AnimatorStateMachine sm = ctrl.layers[0].stateMachine;

        AnimatorState stBreach    = sm.AddState("BreachEmerge",       new Vector3(-240, 0, 0));    stBreach.motion = breachEmerge;
        AnimatorState stAct2      = sm.AddState("Act2StaggerShriek",  new Vector3(-240, -120, 0)); stAct2.motion = act2StaggerShriek;
        AnimatorState stIdle      = sm.AddState("Idle",               new Vector3(240, 0, 0));     stIdle.motion = idle;
        AnimatorState stChase     = sm.AddState("Chase",              new Vector3(520, 0, 0));     stChase.motion = chase; stChase.speed = 1.25f;
        AnimatorState stSwim      = sm.AddState("Swimming",           new Vector3(520, 120, 0));   stSwim.motion = swim;   stSwim.speed = 1.40f;
        AnimatorState stRoar      = sm.AddState("Roar",               new Vector3(0, -120, 0));    stRoar.motion = roar;
        AnimatorState stSlash     = sm.AddState("AttackSlash",        new Vector3(240, -140, 0));  stSlash.motion = slash; stSlash.speed = 1.20f;
        AnimatorState stHeavy     = sm.AddState("HeavySmash",         new Vector3(480, -140, 0));  stHeavy.motion = heavySmash; stHeavy.speed = 1.12f;
        AnimatorState stTelegraph = sm.AddState("LungeTelegraph",     new Vector3(240, 220, 0));   stTelegraph.motion = telegraph;
        AnimatorState stLungeAir  = sm.AddState("LungeAir",           new Vector3(520, 220, 0));   stLungeAir.motion = lungeAir;
        AnimatorState stHit       = sm.AddState("HitReact",           new Vector3(740, -140, 0));  stHit.motion = hit;
        AnimatorState stKill      = sm.AddState("KillPlayer",         new Vector3(0, -240, 0));    stKill.motion = kill;
        AnimatorState stFakeDeath = sm.AddState("FakeDeath",          new Vector3(0, 120, 0));     stFakeDeath.motion = fakeDeath;
        AnimatorState stResurrect = sm.AddState("Resurrect",          new Vector3(0, 220, 0));     stResurrect.motion = resurrect;
        AnimatorState stDeath     = sm.AddState("Death",              new Vector3(0, 340, 0));     stDeath.motion = death;

        sm.defaultState = stIdle;

        // Breach Emerge (Act I Intro) -> Idle
        var anyBreach = sm.AddAnyStateTransition(stBreach);
        anyBreach.canTransitionToSelf = false; anyBreach.hasExitTime = false; anyBreach.duration = 0.06f;
        anyBreach.AddCondition(AnimatorConditionMode.If, 0f, "BreachEmerge");
        anyBreach.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsDead");
        var breachToIdle = stBreach.AddTransition(stIdle);
        breachToIdle.hasExitTime = true; breachToIdle.exitTime = 0.94f; breachToIdle.duration = 0.18f;

        // Act II Stagger + Head-Clutch + Shockwave Shriek -> Idle
        var anyAct2 = sm.AddAnyStateTransition(stAct2);
        anyAct2.canTransitionToSelf = false; anyAct2.hasExitTime = false; anyAct2.duration = 0.08f;
        anyAct2.AddCondition(AnimatorConditionMode.If, 0f, "Act2Unleash");
        anyAct2.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsDead");
        var act2ToIdle = stAct2.AddTransition(stIdle);
        act2ToIdle.hasExitTime = true; act2ToIdle.exitTime = 0.95f; act2ToIdle.duration = 0.18f;

        // Idle <-> Chase <-> Swim
        var idleToChase = stIdle.AddTransition(stChase);
        idleToChase.hasExitTime = false; idleToChase.duration = 0.14f;
        idleToChase.AddCondition(AnimatorConditionMode.Greater, 0.15f, "Speed");
        idleToChase.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsSwimming");

        var chaseToIdle = stChase.AddTransition(stIdle);
        chaseToIdle.hasExitTime = false; chaseToIdle.duration = 0.18f;
        chaseToIdle.AddCondition(AnimatorConditionMode.Less, 0.12f, "Speed");

        var idleToSwim = stIdle.AddTransition(stSwim);
        idleToSwim.hasExitTime = false; idleToSwim.duration = 0.18f;
        idleToSwim.AddCondition(AnimatorConditionMode.If, 0f, "IsSwimming");
        idleToSwim.AddCondition(AnimatorConditionMode.Greater, 0.15f, "Speed");

        var chaseToSwim = stChase.AddTransition(stSwim);
        chaseToSwim.hasExitTime = false; chaseToSwim.duration = 0.18f;
        chaseToSwim.AddCondition(AnimatorConditionMode.If, 0f, "IsSwimming");

        var swimToChase = stSwim.AddTransition(stChase);
        swimToChase.hasExitTime = false; swimToChase.duration = 0.16f;
        swimToChase.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsSwimming");
        swimToChase.AddCondition(AnimatorConditionMode.Greater, 0.15f, "Speed");

        var swimToIdle = stSwim.AddTransition(stIdle);
        swimToIdle.hasExitTime = false; swimToIdle.duration = 0.18f;
        swimToIdle.AddCondition(AnimatorConditionMode.Less, 0.12f, "Speed");

        // Roar
        var anyRoar = sm.AddAnyStateTransition(stRoar);
        anyRoar.canTransitionToSelf = true; anyRoar.hasExitTime = false; anyRoar.duration = 0.10f;
        anyRoar.AddCondition(AnimatorConditionMode.If, 0f, "Roar");
        anyRoar.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsDead");
        var roarToIdle = stRoar.AddTransition(stIdle);
        roarToIdle.hasExitTime = true; roarToIdle.exitTime = 0.92f; roarToIdle.duration = 0.16f;

        // Slash Attack
        var anySlash = sm.AddAnyStateTransition(stSlash);
        anySlash.canTransitionToSelf = true; anySlash.hasExitTime = false; anySlash.duration = 0.08f;
        anySlash.AddCondition(AnimatorConditionMode.If, 0f, "Attack");
        anySlash.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsDead");
        var slashToChase = stSlash.AddTransition(stChase);
        slashToChase.hasExitTime = true; slashToChase.exitTime = 0.86f; slashToChase.duration = 0.12f;
        slashToChase.AddCondition(AnimatorConditionMode.Greater, 0.15f, "Speed");
        var slashToIdle = stSlash.AddTransition(stIdle);
        slashToIdle.hasExitTime = true; slashToIdle.exitTime = 0.88f; slashToIdle.duration = 0.14f;

        // Heavy Smash Attack
        var anyHeavy = sm.AddAnyStateTransition(stHeavy);
        anyHeavy.canTransitionToSelf = true; anyHeavy.hasExitTime = false; anyHeavy.duration = 0.08f;
        anyHeavy.AddCondition(AnimatorConditionMode.If, 0f, "HeavyAttack");
        anyHeavy.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsDead");
        var heavyToIdle = stHeavy.AddTransition(stIdle);
        heavyToIdle.hasExitTime = true; heavyToIdle.exitTime = 0.90f; heavyToIdle.duration = 0.14f;

        // Lunge Telegraph -> Lunge Air -> Idle
        var anyTele = sm.AddAnyStateTransition(stTelegraph);
        anyTele.canTransitionToSelf = false; anyTele.hasExitTime = false; anyTele.duration = 0.08f;
        anyTele.AddCondition(AnimatorConditionMode.If, 0f, "LungeTelegraph");
        anyTele.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsDead");

        var teleToAir = stTelegraph.AddTransition(stLungeAir);
        teleToAir.hasExitTime = false; teleToAir.duration = 0.08f;
        teleToAir.AddCondition(AnimatorConditionMode.If, 0f, "IsLunging");

        var airToIdle = stLungeAir.AddTransition(stIdle);
        airToIdle.hasExitTime = false; airToIdle.duration = 0.14f;
        airToIdle.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsLunging");

        // Hit React
        var anyHit = sm.AddAnyStateTransition(stHit);
        anyHit.canTransitionToSelf = true; anyHit.hasExitTime = false; anyHit.duration = 0.05f;
        anyHit.AddCondition(AnimatorConditionMode.If, 0f, "Hit");
        anyHit.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsDead");
        var hitToIdle = stHit.AddTransition(stIdle);
        hitToIdle.hasExitTime = true; hitToIdle.exitTime = 0.85f; hitToIdle.duration = 0.12f;

        // Fake Death -> Resurrect -> Idle (Act 2 -> Act 3 Plot Twist!)
        var anyFake = sm.AddAnyStateTransition(stFakeDeath);
        anyFake.canTransitionToSelf = false; anyFake.hasExitTime = false; anyFake.duration = 0.10f;
        anyFake.AddCondition(AnimatorConditionMode.If, 0f, "FakeDeath");

        var fakeToRes = stFakeDeath.AddTransition(stResurrect);
        fakeToRes.hasExitTime = false; fakeToRes.duration = 0.08f;
        fakeToRes.AddCondition(AnimatorConditionMode.If, 0f, "Resurrect");

        var anyRes = sm.AddAnyStateTransition(stResurrect);
        anyRes.canTransitionToSelf = false; anyRes.hasExitTime = false; anyRes.duration = 0.08f;
        anyRes.AddCondition(AnimatorConditionMode.If, 0f, "Resurrect");

        var resToIdle = stResurrect.AddTransition(stIdle);
        resToIdle.hasExitTime = true; resToIdle.exitTime = 0.94f; resToIdle.duration = 0.14f;

        // Kill Player
        var anyKill = sm.AddAnyStateTransition(stKill);
        anyKill.canTransitionToSelf = false; anyKill.hasExitTime = false; anyKill.duration = 0.06f;
        anyKill.AddCondition(AnimatorConditionMode.If, 0f, "KillPlayer");

        // True Final Death
        var anyDie = sm.AddAnyStateTransition(stDeath);
        anyDie.canTransitionToSelf = false; anyDie.hasExitTime = false; anyDie.duration = 0.10f;
        anyDie.AddCondition(AnimatorConditionMode.If, 0f, "Die");

        EditorUtility.SetDirty(ctrl);
    }

    // -------------------------------------------------------------------------
    // CUSTOM HUMANOID MUSCLE-SPACE ANIMATION CLIPS
    // -------------------------------------------------------------------------

    private static AnimationClip BuildEnemySpawnClip()
    {
        var b = new HumanoidClipBuilder(1.35f);
        // Rising from crouched/submerged fetal pose up to towering horror stance
        b.SetRootY((0.00f, 0.30f), (0.35f, 0.44f), (0.78f, 0.88f), (1.05f, 0.97f), (1.35f, 0.92f));
        b.Set("Spine Front-Back",     (0.00f, -0.78f), (0.40f, -0.60f), (0.85f,  0.22f), (1.15f, -0.18f), (1.35f, -0.24f));
        b.Set("Chest Front-Back",     (0.00f, -0.68f), (0.45f, -0.45f), (0.88f,  0.34f), (1.35f, -0.22f));
        b.Set("Neck Nod Down-Up",     (0.00f, -0.75f), (0.55f, -0.40f), (0.86f,  0.55f), (1.06f, -0.10f), (1.35f,  0.08f));
        b.Set("Head Nod Down-Up",     (0.00f, -0.65f), (0.60f, -0.20f), (0.86f,  0.60f), (1.12f, -0.05f), (1.35f,  0.10f));
        b.Set("Head Tilt Left-Right", (0.00f,  0.20f), (0.55f, -0.35f), (0.85f,  0.42f), (1.10f, -0.28f), (1.35f,  0.14f));

        // Clawing upward & outward as it erupts
        b.Set("Left Arm Down-Up",      (0.00f, -0.45f), (0.42f,  0.35f), (0.88f,  0.65f), (1.35f, -0.22f));
        b.Set("Right Arm Down-Up",     (0.00f, -0.50f), (0.46f,  0.42f), (0.88f,  0.62f), (1.35f, -0.20f));
        b.Set("Left Arm Front-Back",   (0.00f,  0.65f), (0.45f,  0.75f), (0.88f, -0.25f), (1.35f,  0.45f));
        b.Set("Right Arm Front-Back",  (0.00f,  0.62f), (0.48f,  0.70f), (0.88f, -0.28f), (1.35f,  0.48f));
        b.Set("Left Forearm Stretch",  (0.00f, -0.15f), (0.50f,  0.35f), (0.88f,  0.85f), (1.35f,  0.55f));
        b.Set("Right Forearm Stretch", (0.00f, -0.18f), (0.50f,  0.40f), (0.88f,  0.85f), (1.35f,  0.52f));
        b.SetClawedHands(1.35f);

        // Deep crouch -> standing tall & upright (+0.92 Lower Leg Stretch = straight legs in Unity Humanoid Muscle Space!)
        b.Set("Left Upper Leg Front-Back",  (0.00f,  0.75f), (0.55f,  0.38f), (1.00f,  0.04f), (1.35f,  0.05f));
        b.Set("Right Upper Leg Front-Back", (0.00f,  0.70f), (0.55f,  0.32f), (1.00f,  0.02f), (1.35f,  0.03f));
        b.Set("Left Lower Leg Stretch",     (0.00f, -0.45f), (0.55f,  0.28f), (1.00f,  0.92f), (1.35f,  0.90f));
        b.Set("Right Lower Leg Stretch",    (0.00f, -0.42f), (0.55f,  0.32f), (1.00f,  0.90f), (1.35f,  0.92f));
        return b.Build();
    }

    private static AnimationClip BuildEnemyIdleClip()
    {
        var b = new HumanoidClipBuilder(2.40f);
        b.SetRootY((0.0f, 0.96f), (0.6f, 0.98f), (1.2f, 0.95f), (1.8f, 0.97f), (2.4f, 0.96f));
        b.Set("Spine Front-Back",     (0.0f, -0.16f), (0.8f, -0.10f), (1.6f, -0.20f), (2.4f, -0.16f));
        b.Set("Chest Front-Back",     (0.0f, -0.14f), (0.9f, -0.08f), (1.7f, -0.18f), (2.4f, -0.14f));
        b.Set("Spine Left-Right",     (0.0f, -0.06f), (1.2f,  0.07f), (2.4f, -0.06f));
        b.Set("Head Tilt Left-Right", (0.0f,  0.18f), (0.7f,  0.22f), (0.85f, -0.26f), (1.6f, -0.20f), (1.78f, 0.24f), (2.4f, 0.18f));
        b.Set("Head Nod Down-Up",     (0.0f,  0.08f), (1.1f,  0.16f), (2.4f,  0.08f));

        b.Set("Left Arm Down-Up",      (0.0f, -0.52f), (1.2f, -0.44f), (2.4f, -0.52f));
        b.Set("Right Arm Down-Up",     (0.0f, -0.48f), (1.2f, -0.56f), (2.4f, -0.48f));
        b.Set("Left Arm Front-Back",   (0.0f,  0.22f), (1.2f,  0.32f), (2.4f,  0.22f));
        b.Set("Right Arm Front-Back",  (0.0f,  0.28f), (1.2f,  0.18f), (2.4f,  0.28f));
        b.Set("Left Forearm Stretch",  (0.0f,  0.58f), (1.2f,  0.48f), (2.4f,  0.58f));
        b.Set("Right Forearm Stretch", (0.0f,  0.52f), (1.2f,  0.62f), (2.4f,  0.52f));
        b.SetClawedHands(2.40f);

        // Standing upright on feet (+0.90 to +0.94 Lower Leg Stretch = natural straight knees, NO kneeling/squatting!)
        b.Set("Left Upper Leg Front-Back",  (0.0f,  0.05f), (1.2f,  0.07f), (2.4f,  0.05f));
        b.Set("Right Upper Leg Front-Back", (0.0f, -0.02f), (1.2f,  0.02f), (2.4f, -0.02f));
        b.Set("Left Lower Leg Stretch",     (0.0f,  0.90f), (1.2f,  0.88f), (2.4f,  0.90f));
        b.Set("Right Lower Leg Stretch",    (0.0f,  0.92f), (1.2f,  0.90f), (2.4f,  0.92f));
        return b.Build();
    }

    private static AnimationClip BuildEnemyChaseClip()
    {
        // Fast 0.64s feral horror sprint cycle (upright sprinting legs, arms lunging forward, predatory lean)
        float T = 0.64f;
        var b = new HumanoidClipBuilder(T);
        b.SetRootY((0.00f, 0.90f), (0.16f, 0.97f), (0.32f, 0.90f), (0.48f, 0.97f), (T, 0.90f));

        // Hunched forward aggressively with frantic torso twist
        b.Set("Spine Front-Back",       (0.00f, -0.32f), (0.16f, -0.26f), (0.32f, -0.34f), (0.48f, -0.26f), (T, -0.32f));
        b.Set("Chest Front-Back",       (0.00f, -0.26f), (0.32f, -0.28f), (T, -0.26f));
        b.Set("Spine Twist Left-Right", (0.00f, -0.28f), (0.32f,  0.28f), (T, -0.28f));
        b.Set("Chest Twist Left-Right", (0.00f, -0.24f), (0.32f,  0.24f), (T, -0.24f));
        b.Set("Head Nod Down-Up",       (0.00f,  0.34f), (0.16f,  0.26f), (0.32f,  0.36f), (0.48f,  0.26f), (T,  0.34f));
        b.Set("Head Tilt Left-Right",   (0.00f, -0.16f), (0.32f,  0.18f), (T, -0.16f));

        // Outstretched reaching/clawing arms alternating hungrily toward the player
        b.Set("Left Arm Down-Up",      (0.00f,  0.04f), (0.32f, -0.18f), (T,  0.04f));
        b.Set("Right Arm Down-Up",     (0.00f, -0.18f), (0.32f,  0.04f), (T, -0.18f));
        b.Set("Left Arm Front-Back",   (0.00f,  0.72f), (0.32f,  0.34f), (T,  0.72f));
        b.Set("Right Arm Front-Back",  (0.00f,  0.34f), (0.32f,  0.72f), (T,  0.34f));
        b.Set("Left Forearm Stretch",  (0.00f,  0.72f), (0.32f,  0.36f), (T,  0.72f));
        b.Set("Right Forearm Stretch", (0.00f,  0.36f), (0.32f,  0.72f), (T,  0.36f));
        b.SetClawedHands(T);

        // Powerful upright sprinting leg cycle (+0.92 planted stance leg, +0.22 bent swing knee)
        b.Set("Left Upper Leg Front-Back",  (0.00f,  0.58f), (0.16f,  0.08f), (0.32f, -0.52f), (0.48f,  0.26f), (T,  0.58f));
        b.Set("Right Upper Leg Front-Back", (0.00f, -0.52f), (0.16f,  0.26f), (0.32f,  0.58f), (0.48f,  0.08f), (T, -0.52f));
        b.Set("Left Lower Leg Stretch",     (0.00f,  0.84f), (0.16f,  0.94f), (0.32f,  0.28f), (0.48f,  0.18f), (T,  0.84f));
        b.Set("Right Lower Leg Stretch",    (0.00f,  0.28f), (0.16f,  0.18f), (0.32f,  0.84f), (0.48f,  0.94f), (T,  0.28f));
        b.Set("Left Foot Up-Down",          (0.00f,  0.18f), (0.16f, -0.18f), (0.32f, -0.28f), (0.48f,  0.10f), (T,  0.18f));
        b.Set("Right Foot Up-Down",         (0.00f, -0.28f), (0.16f,  0.10f), (0.32f,  0.18f), (0.48f, -0.18f), (T, -0.28f));
        return b.Build();
    }

    private static AnimationClip BuildEnemyClimbClip()
    {
        // Frantic alternating hand-over-hand scrambling climb onto boat/pier
        float T = 0.76f;
        var b = new HumanoidClipBuilder(T);
        b.SetRootY((0.00f, 0.84f), (0.19f, 0.92f), (0.38f, 0.84f), (0.57f, 0.92f), (T, 0.84f));
        b.Set("Spine Front-Back",       (0.00f, -0.36f), (0.38f, -0.36f), (T, -0.36f));
        b.Set("Spine Left-Right",       (0.00f,  0.24f), (0.38f, -0.24f), (T,  0.24f));
        b.Set("Spine Twist Left-Right", (0.00f,  0.26f), (0.38f, -0.26f), (T,  0.26f));
        b.Set("Head Nod Down-Up",       (0.00f,  0.45f), (0.38f,  0.45f), (T,  0.45f));

        // Left arm reaches high overhead while right arm pulls down against hull, then swap
        b.Set("Left Arm Down-Up",      (0.00f,  0.85f), (0.19f,  0.30f), (0.38f, -0.35f), (0.57f,  0.45f), (T,  0.85f));
        b.Set("Right Arm Down-Up",     (0.00f, -0.35f), (0.19f,  0.45f), (0.38f,  0.85f), (0.57f,  0.30f), (T, -0.35f));
        b.Set("Left Arm Front-Back",   (0.00f,  0.65f), (0.38f,  0.42f), (T,  0.65f));
        b.Set("Right Arm Front-Back",  (0.00f,  0.42f), (0.38f,  0.65f), (T,  0.42f));
        b.Set("Left Forearm Stretch",  (0.00f, -0.25f), (0.19f, -0.82f), (0.38f, -0.68f), (0.57f, -0.40f), (T, -0.25f));
        b.Set("Right Forearm Stretch", (0.00f, -0.68f), (0.19f, -0.40f), (0.38f, -0.25f), (0.57f, -0.82f), (T, -0.68f));
        b.SetClawedHands(T);

        // High knee scrambling drives opposite to reaching arm
        b.Set("Left Upper Leg Front-Back",  (0.00f,  0.15f), (0.38f,  0.88f), (T,  0.15f));
        b.Set("Right Upper Leg Front-Back", (0.00f,  0.88f), (0.38f,  0.15f), (T,  0.88f));
        b.Set("Left Lower Leg Stretch",     (0.00f, -0.28f), (0.38f, -0.88f), (T, -0.28f));
        b.Set("Right Lower Leg Stretch",    (0.00f, -0.88f), (0.38f, -0.28f), (T, -0.88f));
        return b.Build();
    }

    private static AnimationClip BuildEnemyAttackClip()
    {
        // Ferocious windup -> violent right claw lunge slash -> left follow-through
        float T = 0.78f;
        var b = new HumanoidClipBuilder(T);
        b.SetRootY((0.00f, 0.90f), (0.18f, 0.84f), (0.34f, 0.94f), (0.56f, 0.88f), (T, 0.90f));
        b.Set("Spine Front-Back",       (0.00f, -0.22f), (0.18f,  0.26f), (0.36f, -0.58f), (0.58f, -0.35f), (T, -0.22f));
        b.Set("Chest Front-Back",       (0.00f, -0.20f), (0.18f,  0.30f), (0.36f, -0.52f), (T, -0.20f));
        b.Set("Spine Twist Left-Right", (0.00f,  0.00f), (0.18f,  0.62f), (0.38f, -0.68f), (0.58f,  0.32f), (T,  0.00f));
        b.Set("Head Nod Down-Up",       (0.00f,  0.12f), (0.18f,  0.32f), (0.36f, -0.12f), (T,  0.12f));

        b.Set("Right Arm Down-Up",     (0.00f, -0.22f), (0.18f,  0.76f), (0.36f, -0.18f), (0.58f, -0.32f), (T, -0.22f));
        b.Set("Right Arm Front-Back",  (0.00f,  0.42f), (0.18f, -0.58f), (0.36f,  0.94f), (0.58f,  0.52f), (T,  0.42f));
        b.Set("Right Forearm Stretch", (0.00f,  0.52f), (0.18f,  0.15f), (0.36f,  0.94f), (T,  0.52f));

        b.Set("Left Arm Down-Up",      (0.00f, -0.26f), (0.36f,  0.58f), (0.56f, -0.14f), (T, -0.26f));
        b.Set("Left Arm Front-Back",   (0.00f,  0.45f), (0.36f, -0.32f), (0.56f,  0.88f), (T,  0.45f));
        b.Set("Left Forearm Stretch",  (0.00f,  0.52f), (0.36f,  0.18f), (0.56f,  0.92f), (T,  0.52f));
        b.SetClawedHands(T);

        b.Set("Left Upper Leg Front-Back",  (0.00f,  0.06f), (0.36f,  0.34f), (T,  0.06f));
        b.Set("Right Upper Leg Front-Back", (0.00f,  0.02f), (0.36f, -0.28f), (T,  0.02f));
        b.Set("Left Lower Leg Stretch",     (0.00f,  0.90f), (0.36f,  0.56f), (T,  0.90f));
        b.Set("Right Lower Leg Stretch",    (0.00f,  0.92f), (0.36f,  0.82f), (T,  0.92f));
        return b.Build();
    }

    private static AnimationClip BuildEnemyKillClip()
    {
        // Brutal close-up grabbing & mauling animation directly into the player/camera!
        float T = 1.50f;
        var b = new HumanoidClipBuilder(T);
        b.SetRootY((0.00f, 0.90f), (0.22f, 0.96f), (0.45f, 0.86f), (0.82f, 0.95f), (1.15f, 0.84f), (T, 0.94f));
        b.Set("Spine Front-Back",       (0.00f, -0.20f), (0.22f, -0.55f), (0.55f,  0.22f), (0.80f, -0.62f), (1.15f, -0.48f), (T,  0.34f));
        b.Set("Chest Front-Back",       (0.00f, -0.15f), (0.22f, -0.48f), (0.55f,  0.28f), (0.80f, -0.56f), (1.15f, -0.42f), (T,  0.42f));
        b.Set("Spine Twist Left-Right", (0.00f,  0.00f), (0.25f, -0.45f), (0.55f,  0.52f), (0.82f, -0.58f), (1.12f,  0.45f), (T,  0.00f));
        b.Set("Head Nod Down-Up",       (0.00f,  0.10f), (0.22f, -0.28f), (0.45f,  0.38f), (0.78f, -0.32f), (1.05f,  0.24f), (T,  0.62f));
        b.Set("Head Tilt Left-Right",   (0.00f,  0.00f), (0.22f, -0.42f), (0.45f,  0.44f), (0.70f, -0.38f), (0.95f,  0.35f), (T,  0.00f));

        // Double lunge grab -> tearing slashes -> triumphant scream
        b.Set("Left Arm Down-Up",      (0.00f,  0.20f), (0.22f,  0.45f), (0.55f,  0.72f), (0.82f, -0.12f), (1.15f,  0.65f), (T,  0.78f));
        b.Set("Right Arm Down-Up",     (0.00f,  0.20f), (0.22f,  0.48f), (0.55f, -0.10f), (0.82f,  0.70f), (1.15f, -0.15f), (T,  0.78f));
        b.Set("Left Arm Front-Back",   (0.00f,  0.50f), (0.22f,  0.96f), (0.55f,  0.82f), (0.82f,  0.95f), (1.15f,  0.88f), (T, -0.35f));
        b.Set("Right Arm Front-Back",  (0.00f,  0.50f), (0.22f,  0.96f), (0.55f,  0.94f), (0.82f,  0.80f), (1.15f,  0.96f), (T, -0.35f));
        b.Set("Left Forearm Stretch",  (0.00f,  0.55f), (0.22f,  0.92f), (0.55f,  0.15f), (0.82f,  0.92f), (1.15f,  0.22f), (T,  0.65f));
        b.Set("Right Forearm Stretch", (0.00f,  0.55f), (0.22f,  0.92f), (0.55f,  0.92f), (0.82f,  0.15f), (1.15f,  0.92f), (T,  0.65f));
        b.Set("Left Lower Leg Stretch",  (0.00f, 0.92f), (T, 0.92f));
        b.Set("Right Lower Leg Stretch", (0.00f, 0.92f), (T, 0.92f));
        b.SetClawedHands(T);
        return b.Build();
    }

    private static AnimationClip BuildEnemyHitClip()
    {
        float T = 0.36f;
        var b = new HumanoidClipBuilder(T);
        b.SetRootY((0.00f, 0.90f), (0.12f, 0.86f), (T, 0.90f));
        b.Set("Spine Front-Back",       (0.00f, -0.22f), (0.11f,  0.48f), (T, -0.22f));
        b.Set("Chest Front-Back",       (0.00f, -0.20f), (0.12f,  0.52f), (T, -0.20f));
        b.Set("Spine Twist Left-Right", (0.00f,  0.00f), (0.12f,  0.38f), (T,  0.00f));
        b.Set("Head Nod Down-Up",       (0.00f,  0.10f), (0.11f,  0.68f), (T,  0.10f));
        b.Set("Left Arm Down-Up",       (0.00f, -0.25f), (0.12f,  0.36f), (T, -0.25f));
        b.Set("Right Arm Down-Up",      (0.00f, -0.25f), (0.12f,  0.42f), (T, -0.25f));
        b.Set("Left Arm Front-Back",    (0.00f,  0.45f), (0.12f, -0.32f), (T,  0.45f));
        b.Set("Right Arm Front-Back",   (0.00f,  0.45f), (0.12f, -0.28f), (T,  0.45f));
        b.SetClawedHands(T);
        return b.Build();
    }

    private static AnimationClip BuildEnemyDeathClip()
    {
        // Dramatic recoil -> knees buckle -> slams flat onto ground/water with final twitch!
        float T = 1.55f;
        var b = new HumanoidClipBuilder(T);
        b.SetRootY((0.00f, 0.90f), (0.28f, 0.82f), (0.64f, 0.48f), (1.06f, 0.14f), (1.26f, 0.16f), (T, 0.13f));
        // Pitch the whole body backward onto the floor (-84 deg around X)
        b.SetRootPitchDegrees((0.00f, 0f), (0.28f, -14f), (0.64f, -34f), (1.04f, -86f), (1.22f, -80f), (T, -86f));

        b.Set("Spine Front-Back",       (0.00f, -0.22f), (0.28f,  0.46f), (0.64f, -0.20f), (1.06f,  0.10f), (T,  0.06f));
        b.Set("Chest Front-Back",       (0.00f, -0.20f), (0.28f,  0.44f), (0.64f, -0.15f), (1.06f,  0.08f), (T,  0.04f));
        b.Set("Head Nod Down-Up",       (0.00f,  0.10f), (0.28f,  0.65f), (0.68f, -0.35f), (1.08f,  0.22f), (1.30f, -0.10f), (T, 0.16f));
        b.Set("Head Tilt Left-Right",   (0.00f,  0.00f), (0.50f,  0.35f), (1.08f,  0.55f), (T,  0.55f));

        b.Set("Left Arm Down-Up",      (0.00f, -0.25f), (0.28f,  0.48f), (0.68f, -0.10f), (1.08f, -0.58f), (1.28f, -0.44f), (T, -0.58f));
        b.Set("Right Arm Down-Up",     (0.00f, -0.25f), (0.28f,  0.55f), (0.68f, -0.18f), (1.08f, -0.62f), (1.32f, -0.48f), (T, -0.62f));
        b.Set("Left Arm Front-Back",   (0.00f,  0.42f), (0.28f, -0.28f), (1.08f, -0.20f), (T, -0.20f));
        b.Set("Right Arm Front-Back",  (0.00f,  0.45f), (0.28f, -0.35f), (1.08f, -0.15f), (T, -0.15f));
        b.Set("Left Forearm Stretch",  (0.00f,  0.55f), (0.28f,  0.25f), (1.08f,  0.86f), (T,  0.86f));
        b.Set("Right Forearm Stretch", (0.00f,  0.52f), (0.28f,  0.22f), (1.08f,  0.82f), (T,  0.82f));

        b.Set("Left Upper Leg Front-Back",  (0.00f,  0.06f), (0.60f,  0.48f), (1.08f,  0.06f), (T,  0.04f));
        b.Set("Right Upper Leg Front-Back", (0.00f,  0.04f), (0.60f,  0.34f), (1.08f,  0.02f), (T,  0.02f));
        b.Set("Left Lower Leg Stretch",     (0.00f,  0.90f), (0.60f, -0.35f), (1.08f,  0.86f), (T,  0.88f));
        b.Set("Right Lower Leg Stretch",    (0.00f,  0.92f), (0.60f, -0.28f), (1.08f,  0.88f), (T,  0.90f));
        return b.Build();
    }

    // -------------------------------------------------------------------------
    // BOSS-SPECIFIC HUMANOID ANIMATION CLIPS
    // -------------------------------------------------------------------------

    private static AnimationClip BuildBossBreachEmergeClip()
    {
        // Act I Breach Intro: eerie pale spectral figure rising smoothly out of boiling black water
        float T = 1.75f;
        var b = new HumanoidClipBuilder(T);
        b.SetRootY((0.00f, 0.34f), (0.45f, 0.56f), (1.05f, 0.92f), (1.42f, 1.00f), (T, 0.94f));
        b.SetRootPitchDegrees((0.00f, -18f), (0.65f, -10f), (1.25f, 4f), (T, 0f));

        b.Set("Spine Front-Back",     (0.00f, -0.70f), (0.55f, -0.46f), (1.15f,  0.22f), (T, -0.16f));
        b.Set("Chest Front-Back",     (0.00f, -0.64f), (0.60f, -0.36f), (1.20f,  0.28f), (T, -0.14f));
        b.Set("Neck Nod Down-Up",     (0.00f, -0.72f), (0.62f, -0.32f), (1.18f,  0.40f), (T,  0.06f));
        b.Set("Head Nod Down-Up",     (0.00f, -0.68f), (0.68f, -0.22f), (1.18f,  0.46f), (T,  0.06f));
        b.Set("Head Tilt Left-Right", (0.00f,  0.18f), (0.65f, -0.26f), (1.22f,  0.30f), (T,  0.22f));

        // Arms rise dripping from the water and settle cleanly down at sides into floating wraith drift
        b.Set("Left Arm Down-Up",      (0.00f, -0.62f), (0.60f, -0.22f), (1.20f, -0.34f), (T, -0.68f));
        b.Set("Right Arm Down-Up",     (0.00f, -0.62f), (0.60f, -0.22f), (1.20f, -0.34f), (T, -0.68f));
        b.Set("Left Arm Front-Back",   (0.00f,  0.35f), (0.60f,  0.30f), (1.20f, -0.18f), (T, -0.08f));
        b.Set("Right Arm Front-Back",  (0.00f,  0.35f), (0.60f,  0.30f), (1.20f, -0.18f), (T, -0.08f));
        b.Set("Left Forearm Stretch",  (0.00f,  0.22f), (0.60f,  0.48f), (1.20f,  0.60f), (T,  0.54f));
        b.Set("Right Forearm Stretch", (0.00f,  0.22f), (0.60f,  0.48f), (1.20f,  0.60f), (T,  0.54f));
        b.SetClawedHands(T);

        b.Set("Left Upper Leg Front-Back",  (0.00f,  0.42f), (0.85f,  0.14f), (T,  0.04f));
        b.Set("Right Upper Leg Front-Back", (0.00f,  0.36f), (0.85f,  0.10f), (T,  0.02f));
        b.Set("Left Lower Leg Stretch",     (0.00f,  0.18f), (0.85f,  0.76f), (T,  0.92f));
        b.Set("Right Lower Leg Stretch",    (0.00f,  0.22f), (0.85f,  0.78f), (T,  0.90f));
        return b.Build();
    }

    private static AnimationClip BuildBossAct2StaggerShriekClip()
    {
        // Act I -> Act II ("ACT II: UNLEASHED"): staggers backward, clutches head in agony, then unleashes a shockwave shriek!
        float T = 2.20f;
        var b = new HumanoidClipBuilder(T);
        b.SetRootY((0.00f, 0.94f), (0.28f, 0.84f), (0.72f, 0.78f), (1.12f, 1.06f), (1.72f, 1.02f), (T, 0.94f));
        b.SetRootPitchDegrees((0.00f, 0f), (0.28f, -12f), (0.72f, -6f), (1.14f, 10f), (1.74f, 6f), (T, 0f));

        // Phase A (0.00 - 0.80): Stagger back & hunch clutching head; Phase B (0.80 - 1.75): Arch back in shockwave shriek
        b.Set("Spine Front-Back",       (0.00f, -0.14f), (0.28f,  0.32f), (0.68f, -0.52f), (1.10f,  0.68f), (1.68f,  0.60f), (T, -0.22f));
        b.Set("Chest Front-Back",       (0.00f, -0.12f), (0.28f,  0.36f), (0.68f, -0.58f), (1.10f,  0.74f), (1.68f,  0.66f), (T, -0.18f));
        b.Set("Spine Twist Left-Right", (0.00f,  0.00f), (0.30f, -0.28f), (0.58f,  0.30f), (0.85f, -0.18f), (1.20f,  0.00f), (T,  0.00f));
        b.Set("Neck Nod Down-Up",       (0.00f,  0.05f), (0.34f, -0.42f), (0.68f, -0.62f), (1.12f,  0.80f), (1.68f,  0.74f), (T,  0.08f));
        b.Set("Head Nod Down-Up",       (0.00f,  0.06f), (0.34f, -0.50f), (0.68f, -0.68f), (1.12f,  0.88f), (1.42f,  0.78f), (1.68f, 0.86f), (T, 0.08f));
        b.Set("Head Tilt Left-Right",   (0.00f,  0.00f), (0.26f, -0.45f), (0.48f,  0.48f), (0.70f, -0.42f), (1.12f,  0.16f), (1.42f, -0.18f), (T, 0.00f));

        // Hands clutch head in agony (0.28 - 0.78), spread moderately for shockwave shriek (1.05 - 1.65), then lower cleanly to relaxed sides!
        b.Set("Left Arm Down-Up",      (0.00f, -0.66f), (0.30f,  0.22f), (0.72f,  0.26f), (1.12f, -0.05f), (1.65f, -0.18f), (T, -0.68f));
        b.Set("Right Arm Down-Up",     (0.00f, -0.66f), (0.30f,  0.22f), (0.72f,  0.26f), (1.12f, -0.05f), (1.65f, -0.18f), (T, -0.68f));
        b.Set("Left Arm Front-Back",   (0.00f, -0.08f), (0.30f,  0.52f), (0.72f,  0.56f), (1.12f, -0.35f), (1.65f, -0.28f), (T, -0.08f));
        b.Set("Right Arm Front-Back",  (0.00f, -0.08f), (0.30f,  0.52f), (0.72f,  0.56f), (1.12f, -0.35f), (1.65f, -0.28f), (T, -0.08f));
        b.Set("Left Forearm Stretch",  (0.00f,  0.54f), (0.30f, -0.45f), (0.72f, -0.48f), (1.12f,  0.66f), (1.65f,  0.60f), (T,  0.54f));
        b.Set("Right Forearm Stretch", (0.00f,  0.54f), (0.30f, -0.45f), (0.72f, -0.48f), (1.12f,  0.66f), (1.65f,  0.60f), (T,  0.54f));
        b.SetClawedHands(T);

        // Staggered stance legs -> planted tall for the shriek
        b.Set("Left Upper Leg Front-Back",  (0.00f,  0.04f), (0.32f,  0.32f), (0.72f,  0.22f), (1.12f,  0.04f), (T,  0.06f));
        b.Set("Right Upper Leg Front-Back", (0.00f,  0.02f), (0.32f, -0.22f), (0.72f, -0.14f), (1.12f,  0.02f), (T,  0.04f));
        b.Set("Left Lower Leg Stretch",     (0.00f,  0.90f), (0.32f,  0.54f), (0.72f,  0.62f), (1.12f,  0.94f), (T,  0.92f));
        b.Set("Right Lower Leg Stretch",    (0.00f,  0.92f), (0.32f,  0.68f), (0.72f,  0.70f), (1.12f,  0.94f), (T,  0.92f));
        return b.Build();
    }

    private static AnimationClip BuildBossIdleClip()
    {
        // Haunting weightless floating wraith idle: arms hanging naturally at sides with gentle spectral drift (ZERO Y-pose!)
        float T = 3.20f;
        var b = new HumanoidClipBuilder(T);
        b.SetRootY((0.00f, 0.94f), (1.60f, 1.02f), (T, 0.94f));
        b.Set("Spine Front-Back",     (0.00f, -0.06f), (1.60f,  0.04f), (T, -0.06f));
        b.Set("Chest Front-Back",     (0.00f, -0.05f), (1.60f,  0.06f), (T, -0.05f));
        b.Set("Spine Left-Right",     (0.00f, -0.04f), (1.60f,  0.04f), (T, -0.04f));
        b.Set("Head Tilt Left-Right", (0.00f,  0.10f), (1.60f, -0.10f), (T,  0.10f));
        b.Set("Head Nod Down-Up",     (0.00f, -0.04f), (1.60f,  0.06f), (T, -0.04f));

        // Relaxed hanging spectral arms at sides (-0.68 = comfortably down at sides, elbows softly bent)
        b.Set("Left Arm Down-Up",      (0.00f, -0.68f), (1.60f, -0.60f), (T, -0.68f));
        b.Set("Right Arm Down-Up",     (0.00f, -0.68f), (1.60f, -0.60f), (T, -0.68f));
        b.Set("Left Arm Front-Back",   (0.00f, -0.08f), (1.60f,  0.04f), (T, -0.08f));
        b.Set("Right Arm Front-Back",  (0.00f, -0.08f), (1.60f,  0.04f), (T, -0.08f));
        b.Set("Left Forearm Stretch",  (0.00f,  0.54f), (1.60f,  0.64f), (T,  0.54f));
        b.Set("Right Forearm Stretch", (0.00f,  0.54f), (1.60f,  0.64f), (T,  0.54f));
        b.SetClawedHands(T);

        b.Set("Left Upper Leg Front-Back",  (0.00f, -0.04f), (1.60f, -0.08f), (T, -0.04f));
        b.Set("Right Upper Leg Front-Back", (0.00f, -0.06f), (1.60f, -0.02f), (T, -0.06f));
        b.Set("Left Lower Leg Stretch",     (0.00f,  0.86f), (1.60f,  0.80f), (T,  0.86f));
        b.Set("Right Lower Leg Stretch",    (0.00f,  0.84f), (1.60f,  0.88f), (T,  0.84f));
        return b.Build();
    }

    private static AnimationClip BuildBossChaseClip()
    {
        // Fluid floating spectral glide over the waves: slight forward lean, arms trailing softly back & down (no awkward stomping!)
        float T = 2.00f;
        var b = new HumanoidClipBuilder(T);
        b.SetRootY((0.00f, 0.94f), (1.00f, 1.04f), (T, 0.94f));
        b.Set("Spine Front-Back",       (0.00f, -0.18f), (1.00f, -0.12f), (T, -0.18f));
        b.Set("Chest Front-Back",       (0.00f, -0.14f), (1.00f, -0.08f), (T, -0.14f));
        b.Set("Spine Twist Left-Right", (0.00f, -0.08f), (1.00f,  0.08f), (T, -0.08f));
        b.Set("Head Nod Down-Up",       (0.00f,  0.14f), (1.00f,  0.18f), (T,  0.14f));
        b.Set("Head Tilt Left-Right",   (0.00f, -0.08f), (1.00f,  0.08f), (T, -0.08f));

        // Arms hang relaxed & trail softly behind her gliding motion
        b.Set("Left Arm Down-Up",      (0.00f, -0.64f), (1.00f, -0.56f), (T, -0.64f));
        b.Set("Right Arm Down-Up",     (0.00f, -0.64f), (1.00f, -0.56f), (T, -0.64f));
        b.Set("Left Arm Front-Back",   (0.00f, -0.24f), (1.00f, -0.16f), (T, -0.24f));
        b.Set("Right Arm Front-Back",  (0.00f, -0.24f), (1.00f, -0.16f), (T, -0.24f));
        b.Set("Left Forearm Stretch",  (0.00f,  0.56f), (1.00f,  0.66f), (T,  0.56f));
        b.Set("Right Forearm Stretch", (0.00f,  0.56f), (1.00f,  0.66f), (T,  0.56f));
        b.SetClawedHands(T);

        // Weightless hovering legs trailing gently downward
        b.Set("Left Upper Leg Front-Back",  (0.00f, -0.12f), (1.00f, -0.18f), (T, -0.12f));
        b.Set("Right Upper Leg Front-Back", (0.00f, -0.18f), (1.00f, -0.10f), (T, -0.18f));
        b.Set("Left Lower Leg Stretch",     (0.00f,  0.76f), (1.00f,  0.70f), (T,  0.76f));
        b.Set("Right Lower Leg Stretch",    (0.00f,  0.72f), (1.00f,  0.78f), (T,  0.72f));
        return b.Build();
    }

    private static AnimationClip BuildBossRoarClip()
    {
        // Dramatic water-breach / act-transition scream: coils down -> throws arms wide and screams skyward -> glares forward!
        float T = 1.65f;
        var b = new HumanoidClipBuilder(T);
        b.SetRootY((0.00f, 0.82f), (0.26f, 0.72f), (0.58f, 1.06f), (1.18f, 1.04f), (T, 0.94f));
        b.Set("Spine Front-Back",       (0.00f, -0.35f), (0.26f, -0.55f), (0.58f,  0.65f), (1.18f,  0.58f), (T, -0.18f));
        b.Set("Chest Front-Back",       (0.00f, -0.30f), (0.26f, -0.45f), (0.58f,  0.72f), (1.18f,  0.65f), (T, -0.15f));
        b.Set("Neck Nod Down-Up",       (0.00f, -0.30f), (0.26f, -0.50f), (0.58f,  0.78f), (1.18f,  0.72f), (T,  0.08f));
        b.Set("Head Nod Down-Up",       (0.00f, -0.20f), (0.26f, -0.40f), (0.58f,  0.85f), (0.85f,  0.74f), (1.05f, 0.88f), (T, 0.06f));
        b.Set("Head Tilt Left-Right",   (0.00f,  0.00f), (0.65f, -0.18f), (0.85f,  0.22f), (1.05f, -0.16f), (T, 0.00f));

        // Arms thrown wide & high during the shriek!
        b.Set("Left Arm Down-Up",      (0.00f, -0.20f), (0.26f, -0.40f), (0.58f,  0.75f), (1.18f,  0.68f), (T, -0.12f));
        b.Set("Right Arm Down-Up",     (0.00f, -0.20f), (0.26f, -0.40f), (0.58f,  0.75f), (1.18f,  0.68f), (T, -0.12f));
        b.Set("Left Arm Front-Back",   (0.00f,  0.40f), (0.26f,  0.72f), (0.58f, -0.62f), (1.18f, -0.55f), (T,  0.26f));
        b.Set("Right Arm Front-Back",  (0.00f,  0.40f), (0.26f,  0.72f), (0.58f, -0.62f), (1.18f, -0.55f), (T,  0.26f));
        b.Set("Left Forearm Stretch",  (0.00f,  0.55f), (0.26f,  0.20f), (0.58f,  0.82f), (1.18f,  0.76f), (T,  0.62f));
        b.Set("Right Forearm Stretch", (0.00f,  0.55f), (0.26f,  0.20f), (0.58f,  0.82f), (1.18f,  0.76f), (T,  0.62f));
        b.Set("Left Lower Leg Stretch",  (0.00f,  0.90f), (0.26f,  0.65f), (0.58f,  0.96f), (T,  0.92f));
        b.Set("Right Lower Leg Stretch", (0.00f,  0.90f), (0.26f,  0.65f), (0.58f,  0.96f), (T,  0.92f));
        b.SetClawedHands(T);
        return b.Build();
    }

    private static AnimationClip BuildBossSlashClip()
    {
        // Rapid double cross-claw boss combo!
        float T = 0.82f;
        var b = new HumanoidClipBuilder(T);
        b.SetRootY((0.00f, 0.94f), (0.16f, 0.86f), (0.34f, 0.98f), (0.58f, 0.90f), (T, 0.94f));
        b.Set("Spine Front-Back",       (0.00f, -0.18f), (0.16f,  0.34f), (0.34f, -0.60f), (0.58f, -0.52f), (T, -0.18f));
        b.Set("Spine Twist Left-Right", (0.00f,  0.00f), (0.16f,  0.72f), (0.36f, -0.78f), (0.58f,  0.72f), (T,  0.00f));
        b.Set("Chest Twist Left-Right", (0.00f,  0.00f), (0.16f,  0.65f), (0.36f, -0.72f), (0.58f,  0.65f), (T,  0.00f));

        b.Set("Right Arm Down-Up",     (0.00f, -0.12f), (0.16f,  0.84f), (0.36f, -0.22f), (0.58f, -0.30f), (T, -0.12f));
        b.Set("Right Arm Front-Back",  (0.00f,  0.26f), (0.16f, -0.65f), (0.36f,  0.96f), (0.58f, -0.22f), (T,  0.26f));
        b.Set("Right Forearm Stretch", (0.00f, -0.36f), (0.16f, -0.80f), (0.36f,  0.14f), (T, -0.36f));

        b.Set("Left Arm Down-Up",      (0.00f, -0.12f), (0.36f,  0.84f), (0.58f, -0.22f), (T, -0.12f));
        b.Set("Left Arm Front-Back",   (0.00f,  0.26f), (0.36f, -0.60f), (0.58f,  0.96f), (T,  0.26f));
        b.Set("Left Forearm Stretch",  (0.00f, -0.36f), (0.36f, -0.80f), (0.58f,  0.14f), (T, -0.36f));
        b.SetClawedHands(T);
        return b.Build();
    }

    private static AnimationClip BuildBossHeavySmashClip()
    {
        // Towering overhead double-handed slam!
        float T = 1.08f;
        var b = new HumanoidClipBuilder(T);
        b.SetRootY((0.00f, 0.94f), (0.38f, 1.08f), (0.58f, 0.70f), (0.76f, 0.74f), (T, 0.94f));
        b.Set("Spine Front-Back", (0.00f, -0.16f), (0.38f,  0.58f), (0.58f, -0.78f), (0.76f, -0.72f), (T, -0.16f));
        b.Set("Chest Front-Back", (0.00f, -0.14f), (0.38f,  0.62f), (0.58f, -0.72f), (0.76f, -0.66f), (T, -0.14f));
        b.Set("Head Nod Down-Up", (0.00f,  0.08f), (0.38f,  0.65f), (0.58f, -0.35f), (T,  0.08f));

        b.Set("Left Arm Down-Up",      (0.00f, -0.12f), (0.38f,  0.95f), (0.58f, -0.48f), (0.76f, -0.45f), (T, -0.12f));
        b.Set("Right Arm Down-Up",     (0.00f, -0.12f), (0.38f,  0.95f), (0.58f, -0.48f), (0.76f, -0.45f), (T, -0.12f));
        b.Set("Left Arm Front-Back",   (0.00f,  0.26f), (0.38f,  0.30f), (0.58f,  0.88f), (0.76f,  0.82f), (T,  0.26f));
        b.Set("Right Arm Front-Back",  (0.00f,  0.26f), (0.38f,  0.30f), (0.58f,  0.88f), (0.76f,  0.82f), (T,  0.26f));
        b.Set("Left Forearm Stretch",  (0.00f, -0.35f), (0.38f, -0.42f), (0.58f,  0.12f), (T, -0.35f));
        b.Set("Right Forearm Stretch", (0.00f, -0.35f), (0.38f, -0.42f), (0.58f,  0.12f), (T, -0.35f));
        b.SetClawedHands(T);

        b.Set("Left Upper Leg Front-Back",  (0.00f,  0.08f), (0.58f,  0.62f), (T,  0.08f));
        b.Set("Right Upper Leg Front-Back", (0.00f,  0.08f), (0.58f,  0.58f), (T,  0.08f));
        b.Set("Left Lower Leg Stretch",     (0.00f, -0.14f), (0.58f, -0.72f), (T, -0.14f));
        b.Set("Right Lower Leg Stretch",    (0.00f, -0.14f), (0.58f, -0.68f), (T, -0.14f));
        return b.Build();
    }

    private static AnimationClip BuildBossLungeTelegraphClip()
    {
        float T = 0.55f;
        var b = new HumanoidClipBuilder(T);
        b.SetRootY((0.00f, 0.92f), (0.35f, 0.58f), (T, 0.54f));
        b.Set("Spine Front-Back",      (0.00f, -0.18f), (0.38f, -0.68f), (T, -0.74f));
        b.Set("Head Nod Down-Up",      (0.00f,  0.10f), (0.38f,  0.65f), (T,  0.72f));
        b.Set("Left Arm Down-Up",      (0.00f, -0.12f), (0.38f, -0.32f), (T, -0.25f));
        b.Set("Right Arm Down-Up",     (0.00f, -0.12f), (0.38f, -0.32f), (T, -0.25f));
        b.Set("Left Arm Front-Back",   (0.00f,  0.26f), (0.38f, -0.74f), (T, -0.82f));
        b.Set("Right Arm Front-Back",  (0.00f,  0.26f), (0.38f, -0.74f), (T, -0.82f));
        b.Set("Left Forearm Stretch",  (0.00f, -0.35f), (T, -0.65f));
        b.Set("Right Forearm Stretch", (0.00f, -0.35f), (T, -0.65f));
        b.SetClawedHands(T);

        b.Set("Left Upper Leg Front-Back",  (0.00f,  0.12f), (T,  0.84f));
        b.Set("Right Upper Leg Front-Back", (0.00f,  0.08f), (T,  0.78f));
        b.Set("Left Lower Leg Stretch",     (0.00f, -0.16f), (T, -0.88f));
        b.Set("Right Lower Leg Stretch",    (0.00f, -0.14f), (T, -0.84f));
        return b.Build();
    }

    private static AnimationClip BuildBossLungeAirClip()
    {
        float T = 0.65f;
        var b = new HumanoidClipBuilder(T);
        b.SetRootY((0.00f, 0.98f), (0.32f, 1.04f), (T, 0.98f));
        b.Set("Spine Front-Back",      (0.00f, -0.45f), (0.32f, -0.58f), (T, -0.45f));
        b.Set("Head Nod Down-Up",      (0.00f,  0.55f), (0.32f,  0.62f), (T,  0.55f));
        b.Set("Left Arm Down-Up",      (0.00f,  0.65f), (0.32f,  0.76f), (T,  0.65f));
        b.Set("Right Arm Down-Up",     (0.00f,  0.65f), (0.32f,  0.76f), (T,  0.65f));
        b.Set("Left Arm Front-Back",   (0.00f,  0.94f), (0.32f,  0.98f), (T,  0.94f));
        b.Set("Right Arm Front-Back",  (0.00f,  0.94f), (0.32f,  0.98f), (T,  0.94f));
        b.Set("Left Forearm Stretch",  (0.00f,  0.08f), (0.32f,  0.16f), (T,  0.08f));
        b.Set("Right Forearm Stretch", (0.00f,  0.08f), (0.32f,  0.16f), (T,  0.08f));
        b.SetClawedHands(T);

        // Legs swept back in airborne predatory leap
        b.Set("Left Upper Leg Front-Back",  (0.00f, -0.48f), (0.32f, -0.60f), (T, -0.48f));
        b.Set("Right Upper Leg Front-Back", (0.00f, -0.35f), (0.32f, -0.50f), (T, -0.35f));
        b.Set("Left Lower Leg Stretch",     (0.00f, -0.78f), (0.32f, -0.86f), (T, -0.78f));
        b.Set("Right Lower Leg Stretch",    (0.00f, -0.68f), (0.32f, -0.78f), (T, -0.68f));
        return b.Build();
    }

    private static AnimationClip BuildBossKillClip()
    {
        // Terrifying towering grab & face-in-camera screech!
        float T = 1.65f;
        var b = new HumanoidClipBuilder(T);
        b.SetRootY((0.00f, 0.94f), (0.28f, 1.06f), (0.62f, 0.92f), (1.10f, 1.02f), (T, 0.88f));
        b.Set("Spine Front-Back",       (0.00f, -0.15f), (0.28f, -0.55f), (0.68f, -0.45f), (1.08f,  0.48f), (T, -0.60f));
        b.Set("Chest Front-Back",       (0.00f, -0.12f), (0.28f, -0.50f), (0.68f, -0.35f), (1.08f,  0.55f), (T, -0.52f));
        b.Set("Head Nod Down-Up",       (0.00f,  0.10f), (0.28f,  0.42f), (0.68f, -0.22f), (1.08f,  0.76f), (T, -0.18f));
        b.Set("Head Tilt Left-Right",   (0.00f,  0.00f), (0.35f, -0.38f), (0.65f,  0.40f), (0.95f, -0.32f), (T,  0.00f));

        b.Set("Left Arm Down-Up",      (0.00f,  0.22f), (0.28f,  0.65f), (0.68f,  0.52f), (1.08f,  0.84f), (T, -0.20f));
        b.Set("Right Arm Down-Up",     (0.00f,  0.22f), (0.28f,  0.65f), (0.68f,  0.52f), (1.08f,  0.84f), (T, -0.20f));
        b.Set("Left Arm Front-Back",   (0.00f,  0.55f), (0.28f,  0.96f), (0.68f,  0.90f), (1.08f, -0.45f), (T,  0.92f));
        b.Set("Right Arm Front-Back",  (0.00f,  0.55f), (0.28f,  0.96f), (0.68f,  0.90f), (1.08f, -0.45f), (T,  0.92f));
        b.Set("Left Forearm Stretch",  (0.00f, -0.35f), (0.28f,  0.08f), (0.68f, -0.68f), (1.08f, -0.20f), (T,  0.08f));
        b.Set("Right Forearm Stretch", (0.00f, -0.35f), (0.28f,  0.08f), (0.68f, -0.68f), (1.08f, -0.20f), (T,  0.08f));
        b.SetClawedHands(T);
        return b.Build();
    }

    private static AnimationClip BuildBossFakeDeathClip()
    {
        // Act II -> Act III FAKE-OUT DEFEAT: collapses smoothly backward onto the water surface, floating motionless!
        float T = 1.50f;
        var b = new HumanoidClipBuilder(T);
        b.SetRootY((0.00f, 0.94f), (0.36f, 0.78f), (0.85f, 0.36f), (1.28f, 0.14f), (T, 0.13f));
        b.SetRootPitchDegrees((0.00f, 0f), (0.36f, -18f), (0.85f, -56f), (1.28f, -84f), (T, -84f));

        b.Set("Spine Front-Back",     (0.00f, -0.15f), (0.36f,  0.42f), (0.90f, -0.10f), (T,  0.08f));
        b.Set("Chest Front-Back",     (0.00f, -0.12f), (0.36f,  0.38f), (0.90f, -0.06f), (T,  0.06f));
        b.Set("Neck Nod Down-Up",     (0.00f,  0.05f), (0.36f,  0.45f), (1.10f,  0.18f), (T,  0.16f));
        b.Set("Head Nod Down-Up",     (0.00f,  0.08f), (0.36f,  0.48f), (1.10f,  0.22f), (T,  0.20f));
        b.Set("Head Tilt Left-Right", (0.00f,  0.00f), (0.85f,  0.32f), (T,  0.42f));

        b.Set("Left Arm Down-Up",      (0.00f, -0.12f), (0.40f,  0.38f), (1.15f, -0.42f), (T, -0.46f));
        b.Set("Right Arm Down-Up",     (0.00f, -0.12f), (0.40f,  0.42f), (1.15f, -0.46f), (T, -0.50f));
        b.Set("Left Arm Front-Back",   (0.00f,  0.26f), (0.40f, -0.18f), (1.15f, -0.26f), (T, -0.26f));
        b.Set("Right Arm Front-Back",  (0.00f,  0.26f), (0.40f, -0.16f), (1.15f, -0.22f), (T, -0.22f));
        b.Set("Left Forearm Stretch",  (0.00f,  0.60f), (0.40f,  0.35f), (1.15f,  0.80f), (T,  0.82f));
        b.Set("Right Forearm Stretch", (0.00f,  0.60f), (0.40f,  0.32f), (1.15f,  0.78f), (T,  0.80f));

        b.Set("Left Upper Leg Front-Back",  (0.00f,  0.06f), (0.75f,  0.22f), (T,  0.06f));
        b.Set("Right Upper Leg Front-Back", (0.00f,  0.04f), (0.75f,  0.14f), (T,  0.04f));
        b.Set("Left Lower Leg Stretch",     (0.00f,  0.90f), (0.75f,  0.52f), (T,  0.84f));
        b.Set("Right Lower Leg Stretch",    (0.00f,  0.92f), (0.75f,  0.58f), (T,  0.86f));
        return b.Build();
    }

    private static AnimationClip BuildBossResurrectClip()
    {
        // Act III CONTINUOUS 3-SECOND RESURRECTION:
        // 0.00 - 0.85s: floating motionless -> violent spasmodic twitching on water
        // 0.85 - 2.35s: levitates smoothly upright out of water with arched back & head tilted far back
        // 2.35 - 3.00s: snaps gaze down toward the fisherman, landing into combat hover!
        float T = 3.00f;
        var b = new HumanoidClipBuilder(T);
        b.SetRootY((0.00f, 0.13f), (0.45f, 0.16f), (0.85f, 0.28f), (1.45f, 0.88f), (2.10f, 1.12f), (2.55f, 1.04f), (T, 0.94f));
        b.SetRootPitchDegrees((0.00f, -84f), (0.42f, -80f), (0.82f, -68f), (1.45f, -22f), (2.05f, 12f), (2.55f, 4f), (T, 0f));

        // Spine arches dramatically as she levitates upward
        b.Set("Spine Front-Back",     (0.00f,  0.08f), (0.35f, -0.18f), (0.65f,  0.26f), (1.35f,  0.64f), (2.05f,  0.76f), (2.55f,  0.40f), (T, -0.18f));
        b.Set("Chest Front-Back",     (0.00f,  0.06f), (0.35f, -0.22f), (0.65f,  0.32f), (1.35f,  0.70f), (2.05f,  0.82f), (2.55f,  0.46f), (T, -0.15f));
        b.Set("Spine Twist Left-Right", (0.00f, 0.00f), (0.20f, -0.34f), (0.38f, 0.36f), (0.56f, -0.32f), (0.76f, 0.28f), (1.20f, 0.00f), (T, 0.00f));

        // Violent erratic neck/head spasms early, then head tilted far back skyward during levitation, then sharp snap forward
        b.Set("Neck Nod Down-Up",     (0.00f,  0.16f), (0.22f, -0.35f), (0.42f,  0.48f), (0.66f, -0.24f), (1.25f,  0.84f), (2.15f,  0.88f), (2.60f,  0.14f), (T, 0.06f));
        b.Set("Head Nod Down-Up",     (0.00f,  0.20f), (0.22f, -0.45f), (0.42f,  0.58f), (0.66f, -0.32f), (1.25f,  0.92f), (2.15f,  0.94f), (2.60f,  0.10f), (T, 0.06f));
        b.Set("Head Tilt Left-Right", (0.00f,  0.42f), (0.18f, -0.58f), (0.34f,  0.56f), (0.50f, -0.52f), (0.68f,  0.48f), (0.86f, -0.38f), (1.35f, 0.14f), (1.85f, -0.16f), (2.45f, 0.00f), (T, 0.00f));

        // Arms twitch, spread moderately during levitation, then lower cleanly back to relaxed hanging sides (NEVER locked up!)
        b.Set("Left Arm Down-Up",      (0.00f, -0.54f), (0.26f, -0.22f), (0.52f, -0.44f), (0.82f, -0.18f), (1.50f, -0.05f), (2.15f, -0.12f), (T, -0.68f));
        b.Set("Right Arm Down-Up",     (0.00f, -0.54f), (0.32f, -0.20f), (0.58f, -0.42f), (0.86f, -0.18f), (1.50f, -0.05f), (2.15f, -0.12f), (T, -0.68f));
        b.Set("Left Arm Front-Back",   (0.00f, -0.18f), (0.38f,  0.24f), (0.72f, -0.20f), (1.50f, -0.34f), (2.15f, -0.28f), (T, -0.08f));
        b.Set("Right Arm Front-Back",  (0.00f, -0.18f), (0.44f,  0.24f), (0.76f, -0.20f), (1.50f, -0.34f), (2.15f, -0.28f), (T, -0.08f));
        b.Set("Left Forearm Stretch",  (0.00f,  0.68f), (0.40f,  0.25f), (0.78f,  0.55f), (1.55f,  0.68f), (2.20f,  0.64f), (T,  0.54f));
        b.Set("Right Forearm Stretch", (0.00f,  0.68f), (0.46f,  0.25f), (0.82f,  0.55f), (1.55f,  0.68f), (2.20f,  0.64f), (T,  0.54f));
        b.SetClawedHands(T);

        // Legs hang eerily downward during levitation, then straighten cleanly for water glide
        b.Set("Left Upper Leg Front-Back",  (0.00f,  0.06f), (0.80f, -0.14f), (1.65f, -0.22f), (2.35f,  0.04f), (T,  0.06f));
        b.Set("Right Upper Leg Front-Back", (0.00f,  0.04f), (0.80f, -0.10f), (1.65f, -0.16f), (2.35f,  0.02f), (T,  0.04f));
        b.Set("Left Lower Leg Stretch",     (0.00f,  0.84f), (0.80f,  0.52f), (1.65f,  0.68f), (2.35f,  0.92f), (T,  0.92f));
        b.Set("Right Lower Leg Stretch",    (0.00f,  0.86f), (0.80f,  0.56f), (1.65f,  0.72f), (2.35f,  0.92f), (T,  0.92f));
        return b.Build();
    }

    private static AnimationClip BuildBossDeathClip()
    {
        // True Final Act 3 defeat: dramatic stagger -> tragic collapse to knees -> falls limp onto ground/waves
        float T = 2.35f;
        var b = new HumanoidClipBuilder(T);
        b.SetRootY((0.00f, 0.94f), (0.48f, 0.86f), (1.12f, 0.44f), (1.82f, 0.14f), (T, 0.12f));
        b.SetRootPitchDegrees((0.00f, 0f), (0.48f, -12f), (1.12f, -26f), (1.82f, -86f), (T, -88f));

        b.Set("Spine Front-Back",     (0.00f, -0.16f), (0.45f,  0.55f), (1.12f, -0.25f), (1.82f,  0.12f), (T,  0.08f));
        b.Set("Chest Front-Back",     (0.00f, -0.14f), (0.45f,  0.58f), (1.12f, -0.20f), (1.82f,  0.10f), (T,  0.06f));
        b.Set("Head Nod Down-Up",     (0.00f,  0.08f), (0.45f,  0.72f), (1.12f,  0.35f), (1.82f,  0.15f), (T,  0.12f));
        b.Set("Head Tilt Left-Right", (0.00f,  0.00f), (0.70f, -0.30f), (1.50f,  0.45f), (T,  0.48f));

        b.Set("Left Arm Down-Up",      (0.00f, -0.12f), (0.48f,  0.62f), (1.15f, -0.20f), (1.85f, -0.62f), (T, -0.64f));
        b.Set("Right Arm Down-Up",     (0.00f, -0.12f), (0.48f,  0.68f), (1.15f, -0.26f), (1.85f, -0.66f), (T, -0.66f));
        b.Set("Left Arm Front-Back",   (0.00f,  0.26f), (0.48f, -0.35f), (1.15f,  0.38f), (1.85f, -0.22f), (T, -0.22f));
        b.Set("Right Arm Front-Back",  (0.00f,  0.26f), (0.48f, -0.35f), (1.15f,  0.32f), (1.85f, -0.18f), (T, -0.18f));
        b.Set("Left Forearm Stretch",  (0.00f, -0.35f), (0.48f, -0.62f), (1.85f, -0.12f), (T, -0.12f));
        b.Set("Right Forearm Stretch", (0.00f, -0.35f), (0.48f, -0.68f), (1.85f, -0.14f), (T, -0.14f));

        b.Set("Left Upper Leg Front-Back",  (0.00f,  0.10f), (1.12f,  0.65f), (1.85f,  0.08f), (T,  0.06f));
        b.Set("Right Upper Leg Front-Back", (0.00f,  0.08f), (1.12f,  0.55f), (1.85f,  0.04f), (T,  0.02f));
        b.Set("Left Lower Leg Stretch",     (0.00f, -0.14f), (1.12f, -0.84f), (1.85f, -0.12f), (T, -0.10f));
        b.Set("Right Lower Leg Stretch",    (0.00f, -0.14f), (1.12f, -0.78f), (1.85f, -0.10f), (T, -0.10f));
        return b.Build();
    }

    // -------------------------------------------------------------------------
    // HELPERS
    // -------------------------------------------------------------------------

    private sealed class HumanoidClipBuilder
    {
        private readonly float duration;
        private readonly Dictionary<string, AnimationCurve> curves = new Dictionary<string, AnimationCurve>();

        public HumanoidClipBuilder(float durationSeconds)
        {
            duration = Mathf.Max(0.1f, durationSeconds);
            // Default identity root orientation & horizontal center so clip never drifts
            SetRaw("RootT.x", (0f, 0f), (duration, 0f));
            SetRaw("RootT.z", (0f, 0f), (duration, 0f));
            SetRootPitchDegrees((0f, 0f), (duration, 0f));
        }

        public void SetRootY(params (float t, float v)[] keys)
        {
            SetRaw("RootT.y", keys);
        }

        public void SetRootPitchDegrees(params (float t, float pitchDeg)[] keys)
        {
            var qx = new AnimationCurve();
            var qy = new AnimationCurve();
            var qz = new AnimationCurve();
            var qw = new AnimationCurve();
            for (int i = 0; i < keys.Length; i++)
            {
                Quaternion q = Quaternion.Euler(keys[i].pitchDeg, 0f, 0f);
                qx.AddKey(new Keyframe(keys[i].t, q.x));
                qy.AddKey(new Keyframe(keys[i].t, q.y));
                qz.AddKey(new Keyframe(keys[i].t, q.z));
                qw.AddKey(new Keyframe(keys[i].t, q.w));
            }
            SmoothCurve(qx); SmoothCurve(qy); SmoothCurve(qz); SmoothCurve(qw);
            curves["RootQ.x"] = qx;
            curves["RootQ.y"] = qy;
            curves["RootQ.z"] = qz;
            curves["RootQ.w"] = qw;
        }

        public void Set(string muscleName, params (float t, float v)[] keys)
        {
            if (validMuscles != null && !validMuscles.Contains(muscleName))
            {
                Debug.LogWarning($"[DeadweightAnimBuilder] Unknown Humanoid muscle '{muscleName}' skipped.");
                return;
            }
            SetRaw(muscleName, keys);
        }

        public void SetClawedHands(float totalDuration)
        {
            string[] fingerMuscles =
            {
                "Left Index 1 Stretched", "Left Index 2 Stretched", "Left Index 3 Stretched",
                "Right Index 1 Stretched", "Right Index 2 Stretched", "Right Index 3 Stretched",
                "Left Hand Down-Up", "Right Hand Down-Up"
            };
            for (int i = 0; i < fingerMuscles.Length; i++)
            {
                string m = fingerMuscles[i];
                if (validMuscles != null && !validMuscles.Contains(m)) continue;
                float val = m.Contains("Hand Down-Up") ? -0.35f : -0.55f;
                SetRaw(m, (0f, val), (totalDuration, val));
            }
        }

        private void SetRaw(string propertyName, params (float t, float v)[] keys)
        {
            var curve = new AnimationCurve();
            for (int i = 0; i < keys.Length; i++)
            {
                curve.AddKey(new Keyframe(keys[i].t, keys[i].v));
            }
            SmoothCurve(curve);
            curves[propertyName] = curve;
        }

        private static void SmoothCurve(AnimationCurve c)
        {
            for (int i = 0; i < c.length; i++)
            {
                AnimationUtility.SetKeyLeftTangentMode(c, i, AnimationUtility.TangentMode.Auto);
                AnimationUtility.SetKeyRightTangentMode(c, i, AnimationUtility.TangentMode.Auto);
            }
        }

        public AnimationClip Build()
        {
            var clip = new AnimationClip { frameRate = 60f };
            foreach (var kvp in curves)
            {
                clip.SetCurve(string.Empty, typeof(Animator), kvp.Key, kvp.Value);
            }
            return clip;
        }
    }

    private static AnimationClip SaveClip(string clipName, AnimationClip generated, bool loop)
    {
        generated.name = clipName;
        AnimationClipSettings settings = AnimationUtility.GetAnimationClipSettings(generated);
        settings.loopTime = loop;
        settings.loopBlend = loop;
        settings.keepOriginalOrientation = true;
        settings.keepOriginalPositionY = true;
        settings.keepOriginalPositionXZ = true;
        settings.heightFromFeet = false;
        AnimationUtility.SetAnimationClipSettings(generated, settings);

        string path = $"{EnemyAnimFolder}/{clipName}.anim";
        AnimationClip existing = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
        if (existing != null)
        {
            EditorUtility.CopySerialized(generated, existing);
            EditorUtility.SetDirty(existing);
            UnityEngine.Object.DestroyImmediate(generated);
            return existing;
        }

        AssetDatabase.CreateAsset(generated, path);
        return generated;
    }

    private static AnimationClip LoadFirstClip(string assetPath)
    {
        AnimationClip direct = AssetDatabase.LoadAssetAtPath<AnimationClip>(assetPath);
        if (direct != null && !direct.name.StartsWith("__preview__")) return direct;
        foreach (UnityEngine.Object obj in AssetDatabase.LoadAllAssetsAtPath(assetPath))
        {
            if (obj is AnimationClip c && !c.name.StartsWith("__preview__")) return c;
        }
        return null;
    }

    private static void CacheValidMuscleNames()
    {
        validMuscles = new HashSet<string>(HumanTrait.MuscleName);
    }

    private static void EnsureFolder(string parent, string folderName)
    {
        string full = parent + "/" + folderName;
        if (!AssetDatabase.IsValidFolder(full)) AssetDatabase.CreateFolder(parent, folderName);
    }
}
#endif
