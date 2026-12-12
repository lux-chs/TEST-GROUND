using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

/// <summary>
/// Automatically imports the Mixamo FBX clips in Assets/Deadweight/Animations as Humanoid
/// with proper looping/root-bake settings and wires WakeUp (Stand_Up), Sleep (Lying_Down_To_Bed),
/// TreadingWater, and Swimming states into CharacterController.controller.
/// </summary>
[InitializeOnLoad]
public static class DeadweightAnimationAutoSetup
{
    private const string AnimRoot = "Assets/Deadweight/Animations/";
    private const string ControllerPath = "Assets/3rdPerson+Fly/Animators/CharacterController.controller";

    private const string LyingDownPath = AnimRoot + "Lying_Down_To_Bed.fbx";
    private const string StandUpPath = AnimRoot + "Stand_Up.fbx";
    private const string SwimmingPath = AnimRoot + "Swimming.fbx";
    private const string TreadingWaterPath = AnimRoot + "Treading_Water.fbx";
    private const string CarryingPath = AnimRoot + "Carrying.fbx";
    private const string PickingUpPath = AnimRoot + "Picking_Up.fbx";
    private const string RifleAimPath = "Assets/3rdPerson+Fly/Animations/Idle/RifleAimIdle.fbx";
    private const string FishingRodModelPath = "Assets/Deadweight/Models/Fishing_Rod.fbx";
    private const string UpperBodyMaskPath = AnimRoot + "Fishing_UpperBody.mask";
    private const string CarryMaskPath = AnimRoot + "Carry_UpperBody.mask";
    public const string UpperBodyLayerName = "UpperBody";
    public const string CarryLayerName = "CarryLayer";

    static DeadweightAnimationAutoSetup()
    {
        EditorApplication.delayCall += RunAutoSetupOnce;
    }

    [MenuItem("Deadweight/Setup Animations & Animator")]
    public static void SetupAllAnimationsMenu()
    {
        ConfigureAndWireAll(forceRewire: true);
    }

    private static void RunAutoSetupOnce()
    {
        if (Application.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode) return;
        ConfigureAndWireAll(forceRewire: false);
    }

    private static void ConfigureAndWireAll(bool forceRewire)
    {
        bool anyReimported = false;
        anyReimported |= ConfigureHumanoidFbx(LyingDownPath, "Lying_Down_To_Bed", loop: false);
        anyReimported |= ConfigureHumanoidFbx(StandUpPath, "Stand_Up", loop: false);
        anyReimported |= ConfigureHumanoidFbx(SwimmingPath, "Swimming", loop: true);
        anyReimported |= ConfigureHumanoidFbx(TreadingWaterPath, "Treading_Water", loop: true);
        anyReimported |= ConfigureHumanoidFbx(CarryingPath, "Carrying", loop: true);
        anyReimported |= ConfigureHumanoidFbx(PickingUpPath, "Picking_Up", loop: false);
        anyReimported |= EnsureModelMeshReadable(FishingRodModelPath);

        if (anyReimported)
        {
            AssetDatabase.Refresh();
        }

        WireAnimatorController(forceRewire);
    }

    private static bool ConfigureHumanoidFbx(string assetPath, string clipName, bool loop)
    {
        ModelImporter importer = AssetImporter.GetAtPath(assetPath) as ModelImporter;
        if (importer == null) return false;

        bool changed = false;

        if (importer.animationType != ModelImporterAnimationType.Human)
        {
            importer.animationType = ModelImporterAnimationType.Human;
            changed = true;
        }

        if (importer.avatarSetup != ModelImporterAvatarSetup.CreateFromThisModel)
        {
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            changed = true;
        }

        if (!importer.importAnimation)
        {
            importer.importAnimation = true;
            changed = true;
        }

        ModelImporterClipAnimation[] clips = importer.clipAnimations;
        if (clips == null || clips.Length == 0)
        {
            clips = importer.defaultClipAnimations;
        }

        if (clips != null && clips.Length > 0)
        {
            ModelImporterClipAnimation c = clips[0];
            if (c.name != clipName || c.loopTime != loop || !c.lockRootRotation || !c.lockRootHeightY || !c.lockRootPositionXZ)
            {
                c.name = clipName;
                c.loopTime = loop;
                c.loopPose = loop;
                c.lockRootRotation = true;
                c.lockRootHeightY = true;
                c.lockRootPositionXZ = true;
                c.keepOriginalOrientation = true;
                c.keepOriginalPositionY = true;
                c.keepOriginalPositionXZ = true;
                clips[0] = c;
                importer.clipAnimations = clips;
                changed = true;
            }
        }

        if (changed)
        {
            importer.SaveAndReimport();
            Debug.Log($"[Deadweight] Configured Humanoid animation: {assetPath} (loop={loop})");
        }

        return changed;
    }

    private static bool EnsureModelMeshReadable(string assetPath)
    {
        ModelImporter importer = AssetImporter.GetAtPath(assetPath) as ModelImporter;
        if (importer == null || importer.isReadable) return false;

        importer.isReadable = true;
        importer.SaveAndReimport();
        Debug.Log($"[Deadweight] Enabled Read/Write on model mesh: {assetPath}");
        return true;
    }

    private static void WireAnimatorController(bool forceRewire)
    {
        AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
        if (controller == null || controller.layers == null || controller.layers.Length == 0) return;

        AnimationClip lyingClip = LoadFirstClip(LyingDownPath);
        AnimationClip standUpClip = LoadFirstClip(StandUpPath);
        AnimationClip swimClip = LoadFirstClip(SwimmingPath);
        AnimationClip treadClip = LoadFirstClip(TreadingWaterPath);
        AnimationClip carryClip = LoadFirstClip(CarryingPath);
        AnimationClip pickupClip = LoadFirstClip(PickingUpPath);
        AnimationClip rifleAimClip = LoadFirstClip(RifleAimPath);

        if (lyingClip == null || standUpClip == null || swimClip == null || treadClip == null)
        {
            return;
        }

        AnimatorStateMachine baseSm = controller.layers[0].stateMachine;
        AnimatorState idleState = FindState(baseSm, "Idle") ?? baseSm.defaultState;
        if (idleState == null) return;

        bool hasCarryLayer = controller.layers.Any(l => l != null && l.name == CarryLayerName);
        AnimatorState existingPickup = FindState(baseSm, "PickingUp");
        bool carryAndPickupReady = (pickupClip == null || (existingPickup != null && existingPickup.speed >= 2.0f && existingPickup.transitions.Length >= 2 && HasParameter(controller, "PickUp")))
                                   && (carryClip == null || (hasCarryLayer && HasParameter(controller, "IsCarrying")));

        bool rifleAimReady = rifleAimClip == null || IsRifleAimWiredOnUpperBody(controller, rifleAimClip);

        bool alreadyWired = FindState(baseSm, "StandUp") != null
                            && FindState(baseSm, "LyingDown") != null
                            && FindState(baseSm, "TreadingWater") != null
                            && FindState(baseSm, "Swimming") != null
                            && HasParameter(controller, "IsSwimming")
                            && HasParameter(controller, "SwimSpeed")
                            && HasParameter(controller, "WakeUp")
                            && HasParameter(controller, "LieDown")
                            && HasParameter(controller, "BedAnimSpeed")
                            && FindState(baseSm, "LyingDown").speedParameterActive
                            && FindState(baseSm, "LyingDown").speedParameter == "BedAnimSpeed"
                            && carryAndPickupReady
                            && rifleAimReady;

        if (alreadyWired && !forceRewire)
        {
            // Still ensure motion clips are assigned in case of reimport
            AssignMotion(FindState(baseSm, "LyingDown"), lyingClip);
            AssignMotion(FindState(baseSm, "StandUp"), standUpClip);
            AssignMotion(FindState(baseSm, "Swimming"), swimClip);
            AssignMotion(FindState(baseSm, "TreadingWater"), treadClip);
            AssignMotion(FindState(baseSm, "PickingUp"), pickupClip);
            if (carryClip != null)
            {
                AnimatorControllerLayer existingCarry = controller.layers.FirstOrDefault(l => l != null && l.name == CarryLayerName);
                if (existingCarry != null && existingCarry.stateMachine != null)
                {
                    AssignMotion(FindState(existingCarry.stateMachine, "Carrying"), carryClip);
                }
            }
            return;
        }

        EnsureParameter(controller, "IsSwimming", AnimatorControllerParameterType.Bool);
        EnsureParameter(controller, "SwimSpeed", AnimatorControllerParameterType.Float);
        EnsureParameter(controller, "WakeUp", AnimatorControllerParameterType.Trigger);
        EnsureParameter(controller, "LieDown", AnimatorControllerParameterType.Trigger);
        EnsureFloatParameter(controller, "BedAnimSpeed", 1f);
        EnsureParameter(controller, "PickUp", AnimatorControllerParameterType.Trigger);
        EnsureParameter(controller, "IsCarrying", AnimatorControllerParameterType.Bool);

        AnimatorState lyingState = GetOrCreateState(baseSm, "LyingDown", new Vector3(-340f, 180f, 0f));
        AnimatorState standUpState = GetOrCreateState(baseSm, "StandUp", new Vector3(-110f, 180f, 0f));
        AnimatorState treadState = GetOrCreateState(baseSm, "TreadingWater", new Vector3(160f, 220f, 0f));
        AnimatorState swimState = GetOrCreateState(baseSm, "Swimming", new Vector3(410f, 220f, 0f));

        lyingState.motion = lyingClip;
        lyingState.speed = 1f;
        lyingState.speedParameterActive = true;
        lyingState.speedParameter = "BedAnimSpeed";
        standUpState.motion = standUpClip;
        treadState.motion = treadClip;
        swimState.motion = swimClip;

        // Clean existing transitions on our newly managed states to keep wiring idempotent
        ClearTransitionsTo(baseSm, lyingState);
        ClearTransitionsTo(baseSm, standUpState);
        ClearTransitionsTo(baseSm, treadState);
        ClearTransitionsTo(baseSm, swimState);
        lyingState.transitions = new AnimatorStateTransition[0];
        standUpState.transitions = new AnimatorStateTransition[0];
        treadState.transitions = new AnimatorStateTransition[0];
        swimState.transitions = new AnimatorStateTransition[0];

        // 1. Lie down in bed (Sleep)
        AnimatorStateTransition toLie = baseSm.AddAnyStateTransition(lyingState);
        toLie.canTransitionToSelf = false;
        toLie.hasExitTime = false;
        toLie.duration = 0.18f;
        toLie.AddCondition(AnimatorConditionMode.If, 0f, "LieDown");

        // 2. Wake up / Stand up from bed -> automatically returns to Idle when finished
        AnimatorStateTransition toStand = baseSm.AddAnyStateTransition(standUpState);
        toStand.canTransitionToSelf = false;
        toStand.hasExitTime = false;
        toStand.duration = 0.12f;
        toStand.AddCondition(AnimatorConditionMode.If, 0f, "WakeUp");

        AnimatorStateTransition lieToStand = lyingState.AddTransition(standUpState);
        lieToStand.hasExitTime = false;
        lieToStand.duration = 0.15f;
        lieToStand.AddCondition(AnimatorConditionMode.If, 0f, "WakeUp");

        AnimatorStateTransition standToIdle = standUpState.AddTransition(idleState);
        standToIdle.hasExitTime = true;
        standToIdle.exitTime = 0.92f;
        standToIdle.duration = 0.25f;

        // 3. Swimming & Treading Water
        AnimatorStateTransition toTread = baseSm.AddAnyStateTransition(treadState);
        toTread.canTransitionToSelf = false;
        toTread.hasExitTime = false;
        toTread.duration = 0.22f;
        toTread.AddCondition(AnimatorConditionMode.If, 0f, "IsSwimming");
        toTread.AddCondition(AnimatorConditionMode.Less, 0.15f, "SwimSpeed");

        AnimatorStateTransition toSwim = baseSm.AddAnyStateTransition(swimState);
        toSwim.canTransitionToSelf = false;
        toSwim.hasExitTime = false;
        toSwim.duration = 0.22f;
        toSwim.AddCondition(AnimatorConditionMode.If, 0f, "IsSwimming");
        toSwim.AddCondition(AnimatorConditionMode.Greater, 0.15f, "SwimSpeed");

        AnimatorStateTransition treadToSwim = treadState.AddTransition(swimState);
        treadToSwim.hasExitTime = false;
        treadToSwim.duration = 0.18f;
        treadToSwim.AddCondition(AnimatorConditionMode.Greater, 0.15f, "SwimSpeed");

        AnimatorStateTransition swimToTread = swimState.AddTransition(treadState);
        swimToTread.hasExitTime = false;
        swimToTread.duration = 0.18f;
        swimToTread.AddCondition(AnimatorConditionMode.Less, 0.15f, "SwimSpeed");

        AnimatorStateTransition treadToIdle = treadState.AddTransition(idleState);
        treadToIdle.hasExitTime = false;
        treadToIdle.duration = 0.22f;
        treadToIdle.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsSwimming");

        AnimatorStateTransition swimToIdle = swimState.AddTransition(idleState);
        swimToIdle.hasExitTime = false;
        swimToIdle.duration = 0.22f;
        swimToIdle.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsSwimming");

        // 4. Picking Up (fast, snappy full-body one-shot triggered by "PickUp", immediately exits on movement)
        if (pickupClip != null)
        {
            AnimatorState pickupState = GetOrCreateState(baseSm, "PickingUp", new Vector3(-110f, 300f, 0f));
            pickupState.motion = pickupClip;
            pickupState.speed = 2.5f; // Snappy pickup without stalling locomotion
            ClearTransitionsTo(baseSm, pickupState);
            pickupState.transitions = new AnimatorStateTransition[0];

            AnimatorStateTransition toPickup = baseSm.AddAnyStateTransition(pickupState);
            toPickup.canTransitionToSelf = false;
            toPickup.hasExitTime = false;
            toPickup.duration = 0.08f;
            toPickup.AddCondition(AnimatorConditionMode.If, 0f, "PickUp");

            AnimatorStateTransition pickupToIdle = pickupState.AddTransition(idleState);
            pickupToIdle.hasExitTime = true;
            pickupToIdle.exitTime = 0.62f;
            pickupToIdle.duration = 0.16f;

            // Allow immediate return to locomotion as soon as movement input resumes
            if (HasParameter(controller, "Speed"))
            {
                AnimatorStateTransition pickupToMove = pickupState.AddTransition(idleState);
                pickupToMove.hasExitTime = false;
                pickupToMove.duration = 0.12f;
                pickupToMove.AddCondition(AnimatorConditionMode.Greater, 0.12f, "Speed");
            }
        }

        // 5. Carrying (upper-body override layer blended smoothly by runtime when IsCarrying is true)
        if (carryClip != null)
        {
            AvatarMask carryMask = GetOrCreateCarryUpperBodyMask();
            AnimatorControllerLayer[] layers = controller.layers;
            int carryIdx = -1;
            for (int i = 0; i < layers.Length; i++)
            {
                if (layers[i] != null && layers[i].name == CarryLayerName)
                {
                    carryIdx = i;
                    break;
                }
            }

            if (carryIdx < 0)
            {
                controller.AddLayer(CarryLayerName);
                layers = controller.layers;
                carryIdx = layers.Length - 1;
            }

            AnimatorControllerLayer carryLayer = layers[carryIdx];
            carryLayer.avatarMask = carryMask;
            carryLayer.blendingMode = AnimatorLayerBlendingMode.Override;
            carryLayer.defaultWeight = 0f;
            carryLayer.iKPass = false;

            AnimatorStateMachine carrySm = carryLayer.stateMachine;
            AnimatorState carryState = GetOrCreateState(carrySm, "Carrying", new Vector3(260f, 110f, 0f));
            carryState.motion = carryClip;
            carryState.speed = 1f;
            carrySm.defaultState = carryState;

            layers[carryIdx] = carryLayer;
            controller.layers = layers;
        }

        // 6. Rifle ADS (Restore RifleAim state & Empty <-> RifleAim transitions on UpperBody layer!)
        if (rifleAimClip != null)
        {
            WireRifleAimOnUpperBody(controller, rifleAimClip);
        }

        EditorUtility.SetDirty(controller);
        AssetDatabase.SaveAssets();
        Debug.Log("[Deadweight] Wired LyingDown, StandUp, TreadingWater, Swimming, PickingUp, CarryLayer, and UpperBody RifleAim into CharacterController.controller.");
    }

    private static bool IsRifleAimWiredOnUpperBody(AnimatorController controller, AnimationClip rifleAimClip)
    {
        if (controller == null || !HasParameter(controller, "Aim")) return false;
        AnimatorControllerLayer upperLayer = controller.layers.FirstOrDefault(l => l != null && l.name == UpperBodyLayerName);
        if (upperLayer == null || upperLayer.stateMachine == null) return false;

        AnimatorState emptyState = FindState(upperLayer.stateMachine, "Empty");
        AnimatorState rifleAimState = FindState(upperLayer.stateMachine, "RifleAim");
        if (emptyState == null || rifleAimState == null || rifleAimState.motion != rifleAimClip) return false;

        bool hasEnter = emptyState.transitions.Any(t =>
            t.destinationState == rifleAimState &&
            t.conditions.Any(c => c.parameter == "Aim" && c.mode == AnimatorConditionMode.If));
        bool hasExit = rifleAimState.transitions.Any(t =>
            t.destinationState == emptyState &&
            t.conditions.Any(c => c.parameter == "Aim" && c.mode == AnimatorConditionMode.IfNot));
        return hasEnter && hasExit;
    }

    private static void WireRifleAimOnUpperBody(AnimatorController controller, AnimationClip rifleAimClip)
    {
        EnsureParameter(controller, "Aim", AnimatorControllerParameterType.Bool);

        AnimatorControllerLayer[] layers = controller.layers;
        int upperIdx = -1;
        for (int i = 0; i < layers.Length; i++)
        {
            if (layers[i] != null && layers[i].name == UpperBodyLayerName)
            {
                upperIdx = i;
                break;
            }
        }

        if (upperIdx < 0)
        {
            controller.AddLayer(UpperBodyLayerName);
            layers = controller.layers;
            upperIdx = layers.Length - 1;
        }

        AnimatorControllerLayer upperLayer = layers[upperIdx];
        AvatarMask mask = AssetDatabase.LoadAssetAtPath<AvatarMask>(UpperBodyMaskPath);
        if (mask == null)
        {
            mask = new AvatarMask();
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.Root, false);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftLeg, false);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightLeg, false);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.Body, true);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.Head, true);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftArm, true);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightArm, true);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftFingers, true);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightFingers, true);
            AssetDatabase.CreateAsset(mask, UpperBodyMaskPath);
        }

        upperLayer.avatarMask = mask;
        upperLayer.blendingMode = AnimatorLayerBlendingMode.Override;
        // AimBehaviourBasic blends UpperBody weight cleanly 0 -> 1 when ADS is active so non-ADS states stay clean
        upperLayer.defaultWeight = 0f;
        upperLayer.iKPass = false;

        AnimatorStateMachine sm = upperLayer.stateMachine;
        AnimatorState emptyState = GetOrCreateState(sm, "Empty", new Vector3(240f, 120f, 0f));
        AnimatorState rifleAimState = GetOrCreateState(sm, "RifleAim", new Vector3(520f, 120f, 0f));
        emptyState.motion = null;
        rifleAimState.motion = rifleAimClip;
        rifleAimState.speed = 1f;
        sm.defaultState = emptyState;

        // Clean any old Aim transitions to keep wiring idempotent
        emptyState.transitions = emptyState.transitions
            .Where(t => t.destinationState != rifleAimState)
            .ToArray();
        rifleAimState.transitions = new AnimatorStateTransition[0];

        AnimatorStateTransition toAim = emptyState.AddTransition(rifleAimState);
        toAim.hasExitTime = false;
        toAim.duration = 0.12f;
        toAim.AddCondition(AnimatorConditionMode.If, 0f, "Aim");

        AnimatorStateTransition exitAim = rifleAimState.AddTransition(emptyState);
        exitAim.hasExitTime = false;
        exitAim.duration = 0.14f;
        exitAim.AddCondition(AnimatorConditionMode.IfNot, 0f, "Aim");

        layers[upperIdx] = upperLayer;
        controller.layers = layers;
    }

    private static AvatarMask GetOrCreateCarryUpperBodyMask()
    {
        AvatarMask mask = AssetDatabase.LoadAssetAtPath<AvatarMask>(CarryMaskPath);
        if (mask == null)
        {
            mask = new AvatarMask();
            AssetDatabase.CreateAsset(mask, CarryMaskPath);
        }

        // Arms & fingers ONLY so CarryLayer poses both hands without ever overriding Base Layer root motion or legs
        mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.Root, false);
        mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.Body, false);
        mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.Head, false);
        mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftLeg, false);
        mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightLeg, false);
        mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftArm, true);
        mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightArm, true);
        mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftFingers, true);
        mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightFingers, true);
        mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftFootIK, false);
        mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightFootIK, false);
        mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftHandIK, false);
        mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightHandIK, false);
        EditorUtility.SetDirty(mask);
        return mask;
    }

    private static AnimationClip LoadFirstClip(string fbxPath)
    {
        Object[] assets = AssetDatabase.LoadAllAssetsAtPath(fbxPath);
        if (assets == null) return null;
        return assets.OfType<AnimationClip>().FirstOrDefault(c => c != null && !c.name.StartsWith("__preview__"));
    }

    private static void AssignMotion(AnimatorState state, AnimationClip clip)
    {
        if (state != null && clip != null && state.motion != clip)
        {
            state.motion = clip;
        }
    }

    private static AnimatorState FindState(AnimatorStateMachine sm, string name)
    {
        foreach (ChildAnimatorState child in sm.states)
        {
            if (child.state != null && child.state.name == name) return child.state;
        }
        return null;
    }

    private static AnimatorState GetOrCreateState(AnimatorStateMachine sm, string name, Vector3 pos)
    {
        AnimatorState existing = FindState(sm, name);
        if (existing != null) return existing;
        return sm.AddState(name, pos);
    }

    private static void ClearTransitionsTo(AnimatorStateMachine sm, AnimatorState target)
    {
        sm.anyStateTransitions = sm.anyStateTransitions
            .Where(t => t != null && t.destinationState != target)
            .ToArray();
    }

    private static bool HasParameter(AnimatorController ctrl, string name)
    {
        return ctrl.parameters.Any(p => p.name == name);
    }

    private static void EnsureParameter(AnimatorController ctrl, string name, AnimatorControllerParameterType type)
    {
        if (!HasParameter(ctrl, name))
        {
            ctrl.AddParameter(name, type);
        }
    }

    private static void EnsureFloatParameter(AnimatorController ctrl, string name, float defaultFloat)
    {
        if (!HasParameter(ctrl, name))
        {
            ctrl.AddParameter(new AnimatorControllerParameter
            {
                name = name,
                type = AnimatorControllerParameterType.Float,
                defaultFloat = defaultFloat
            });
        }
    }
}
