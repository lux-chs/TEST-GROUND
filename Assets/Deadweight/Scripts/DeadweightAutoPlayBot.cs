using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Developer Auto-Play Bot Cheat for Deadweight / Blackwater Harbor.
/// Supports independent Auto Fire (aimbot + real RifleShooter firing), Auto Move & Combat kiting
/// (real BasicBehaviour locomotion + strafing), and Full Auto-Play Game Completion toward a chosen ending:
///   - Ending 1: Clear Waters (Defeat Day 5 Boss with Sanity >= 50%, then walk to & open Cabin Basement)
///   - Ending 2: The Pill's Lie (Defeat Day 5 Boss with Sanity < 50%)
///   - Ending 3: Consumed by the Deep (Drain to 0% Sanity on Day 5)
///
/// Accessed via the Developer Panel's [BOT / CHEAT] tab. Hotkey [F8] toggles bot pause/resume once unlocked.
/// </summary>
public class DeadweightAutoPlayBot : MonoBehaviour
{
    public enum TargetEnding
    {
        Ending1_ClearWaters = 0,
        Ending2_ThePillsLie = 1,
        Ending3_ConsumedByTheDeep = 2
    }

    public static DeadweightAutoPlayBot Instance { get; private set; }

    [Header("Bot Toggles")]
    [SerializeField] private bool autoFireEnabled;
    [SerializeField] private bool autoMoveEnabled;
    [SerializeField] private bool autoFinishGameEnabled;
    [SerializeField] private bool botGodModeAndInfAmmo = false;
    [SerializeField] private TargetEnding selectedEnding = TargetEnding.Ending1_ClearWaters;

    public bool AutoFireEnabled => autoFireEnabled;
    public bool AutoMoveEnabled => autoMoveEnabled;
    public bool AutoFinishGameEnabled => autoFinishGameEnabled;
    public bool BotGodModeAndInfAmmo => botGodModeAndInfAmmo;
    public TargetEnding SelectedEnding => selectedEnding;
    public bool IsAnyBotModeActive => autoFireEnabled || autoMoveEnabled || autoFinishGameEnabled;
    public string CurrentActionStatus { get; private set; } = "IDLE";

    // Cached player & game components
    private BasicBehaviour playerBehaviour;
    private AimBehaviourBasic aimBehaviour;
    private ThirdPersonOrbitCamBasic orbitCam;
    private RifleShooter rifleShooter;
    private FishingController fishingController;
    private HotbarManager hotbar;
    private PlayerHealth playerHealth;

    // Combat, boat, fishing & navigation runtime state
    private float strafeDirection = 1f;
    private float nextStrafeFlipTime;
    private float nextNpcInteractTime;
    private float nextReelTapTime;
    private float nextEnding3DrainTime;
    private float lastManualMouseLookTime = -10f;
    private float boatSailStuckTimer;
    private float boatUnstuckReverseUntil;
    private float boatUnstuckSteerDir = 1f;
    private Vector3 lastBoatProgressPos;
    private bool soldFishThisMorning;
    private int lastMorningDaySold = -1;
    private Vector3 lastProgressPos;
    private float stuckTimer;
    private float unstuckStrafeUntil;
    private float doorPauseUntil;
    private float cabinExitElapsed;
    private bool wasDrivingMovement;
    private bool wasDrivingAim;

    // Cabin / interior A* waypoint follower + outdoor town road & store doorway follower
    private readonly List<Vector3> navWaypoints = new List<Vector3>(32);
    private int navWaypointIndex;
    private Vector3 lastNavGoal = new Vector3(9999f, 0f, 9999f);
    private float nextNavRepathTime;
    private readonly List<Vector3> outdoorWaypoints = new List<Vector3>(24);
    private int outdoorWaypointIndex;
    private Vector3 lastOutdoorGoal = new Vector3(9999f, 0f, 9999f);
    private float nextOutdoorRepathTime;
    private FurnishedCabinDoor[] cachedCabinDoors;
    private SwingDoor[] cachedSwingDoors;
    private float nextDoorCacheTime;

    // Compact on-screen bot badge (shown only while bot is active)
    private GameObject hudBadgeCanvas;
    private GameObject hudBadgeRoot;
    private TextMeshProUGUI hudBadgeText;

    public static DeadweightAutoPlayBot GetOrCreate()
    {
        if (Instance != null) return Instance;
        DeadweightAutoPlayBot existing = FindAnyObjectByType<DeadweightAutoPlayBot>();
        if (existing != null)
        {
            Instance = existing;
            return existing;
        }
        GameObject go = new GameObject("Deadweight_AutoPlayBot");
        Instance = go.AddComponent<DeadweightAutoPlayBot>();
        return Instance;
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
    }

    private void OnDestroy()
    {
        ReleaseAllBotOverrides();
        if (hudBadgeCanvas != null) Destroy(hudBadgeCanvas);
        if (Instance == this) Instance = null;
    }

    public void SetAutoFire(bool enabled)
    {
        autoFireEnabled = enabled;
        if (!IsAnyBotModeActive) ReleaseAllBotOverrides();
        RefreshHudBadge();
    }

    public void SetAutoMove(bool enabled)
    {
        autoMoveEnabled = enabled;
        if (!IsAnyBotModeActive) ReleaseAllBotOverrides();
        RefreshHudBadge();
    }

    public void SetAutoFinishGame(bool enabled)
    {
        autoFinishGameEnabled = enabled;
        if (enabled)
        {
            autoFireEnabled = true;
            autoMoveEnabled = true;
            stuckTimer = 0f;
            boatSailStuckTimer = 0f;
            nextNpcInteractTime = Time.time + 0.35f;
            nextReelTapTime = 0f;
            nextEnding3DrainTime = Time.time + 1.2f;

            // Ensure gameplay is unpaused & running at normal speed when launching Full Auto-Play
            EnsureUnpausedForBot();

            // If still on Main Menu / Lobby, immediately start Day 1!
            if (DeadweightMenuLobby.Instance != null && GameFlowManager.Instance != null && !GameFlowManager.Instance.IsGameplayActive)
            {
                DeadweightMenuLobby.Instance.StartGameplayRun();
            }

            // Close Dev Free Cam if active so the bot's real third-person camera & controls run cleanly
            if (DeadweightDevPreviewPanel.Instance != null && DeadweightDevPreviewPanel.Instance.IsFreeCamActive)
            {
                DeadweightDevPreviewPanel.Instance.SetFreeCamActive(false);
            }

            DeadweightHUD.Instance?.ShowNotification(
                $"[BOT] Full Auto-Play ENABLED -> Target: {GetEndingDisplayName(selectedEnding)}  ([F8] to stop)",
                3.6f);
        }
        else
        {
            autoFireEnabled = false;
            autoMoveEnabled = false;
            ReleaseAllBotOverrides();
            DeadweightHUD.Instance?.ShowNotification("[BOT] Auto-Play stopped. Manual control restored.", 2.4f);
        }
        RefreshHudBadge();
    }

    public void SetBotGodModeAndInfAmmo(bool enabled)
    {
        botGodModeAndInfAmmo = enabled;
        CachePlayerComponents();
        SyncCheatProtections();
        if (enabled && playerHealth != null)
        {
            if (playerHealth.IsDead) playerHealth.ReviveForDevPreview();
            else playerHealth.Heal(playerHealth.maxHealth);
        }
    }

    public void SetTargetEnding(TargetEnding ending)
    {
        selectedEnding = ending;
        DeadweightHUD.Instance?.ShowNotification($"[BOT] Target Ending set: {GetEndingDisplayName(ending)}", 2.4f);
        RefreshHudBadge();
    }

    /// <summary>
    /// Jumps cleanly to Day 5 Sunset on the Pier with Rifle & Pills unlocked, and launches the Full Auto-Play Bot
    /// to hook the Boss, fight & defeat her (or drain Sanity for Ending 3), and complete the chosen ending.
    /// </summary>
    public void StartDay5BossRunWithBot()
    {
        EnsureUnpausedForBot();

        // Close lobby/menu if open
        if (DeadweightMenuLobby.Instance != null && GameFlowManager.Instance != null && !GameFlowManager.Instance.IsGameplayActive)
        {
            DeadweightMenuLobby.Instance.StartGameplayRun();
        }

        if (DeadweightDevPreviewPanel.Instance != null && DeadweightDevPreviewPanel.Instance.IsFreeCamActive)
        {
            DeadweightDevPreviewPanel.Instance.SetFreeCamActive(false);
        }

        CachePlayerComponents();
        if (playerHealth != null && playerHealth.IsDead)
        {
            playerHealth.ReviveForDevPreview();
        }
        else if (playerHealth != null)
        {
            playerHealth.Heal(playerHealth.maxHealth);
        }

        // Disembark boat cleanly if aboard
        BoatController boat = BoatController.ActiveBoat != null ? BoatController.ActiveBoat : FindAnyObjectByType<BoatController>();
        if (boat != null && boat.IsPlayerAboard)
        {
            boat.DisembarkBoat();
        }

        // Prepare Day 5 Sunset with Fish Cooler stowed on the boat so the bot sails out, hooks & reels the Boss authentically!
        FishBoxChest cooler = FishBoxChest.Instance ?? FindAnyObjectByType<FishBoxChest>();
        if (playerBehaviour != null)
        {
            Rigidbody rb = playerBehaviour.GetRigidBody;
            if (rb != null)
            {
                rb.linearVelocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
            }
            playerBehaviour.transform.SetPositionAndRotation(new Vector3(0f, 0.56f, 11.4f), Quaternion.identity);
            if (orbitCam != null) orbitCam.SetAngles(0f, -8f);
            if (cooler != null && !cooler.IsCarriedByPlayer && !cooler.IsOnBoat)
            {
                cooler.PickUpByPlayer(playerBehaviour.transform);
            }
        }

        if (boat != null)
        {
            boat.ResetDailyObjectiveState();
            boat.TeleportBoat(new Vector3(4.4f, -0.10f, 12.8f), 90f);
        }

        BlackwaterLoopManager.Instance?.StopActiveVoyage();

        float startSanity = selectedEnding switch
        {
            TargetEnding.Ending1_ClearWaters => 88f,
            TargetEnding.Ending2_ThePillsLie => 34f,
            _ => 26f
        };

        InsanityManager mgr = InsanityManager.Instance;
        if (mgr != null)
        {
            mgr.PrepareDay5BossForBot(startSanity);
        }

        // Reset basement door locked until Boss defeat reveals the truth
        BasementDoor door = FindAnyObjectByType<BasementDoor>();
        if (door != null) door.ResetForDevPreview(unlocked: false);

        SetAutoFinishGame(true);
        DeadweightHUD.Instance?.ShowNotification(
            $"[BOT] Day 5 Boss Run started -> Target: {GetEndingDisplayName(selectedEnding)}",
            3.5f);
    }

    private static void EnsureUnpausedForBot()
    {
        if (GameFlowManager.Instance != null && !GameFlowManager.Instance.IsGameplayActive)
        {
            GameFlowManager.Instance.ResumeFromPause();
        }
        if (DeadweightDevPreviewPanel.Instance != null && DeadweightDevPreviewPanel.Instance.DevTimeScale <= 0.01f)
        {
            DeadweightDevPreviewPanel.Instance.SetDevTimeScale(1f);
        }
        else if (Time.timeScale <= 0.01f)
        {
            Time.timeScale = 1f;
        }
    }

    public static string GetEndingDisplayName(TargetEnding ending)
    {
        return ending switch
        {
            TargetEnding.Ending1_ClearWaters => "ENDING 1: CLEAR WATERS",
            TargetEnding.Ending2_ThePillsLie => "ENDING 2: THE PILL'S LIE",
            TargetEnding.Ending3_ConsumedByTheDeep => "ENDING 3: CONSUMED BY DEEP",
            _ => "ENDING 1"
        };
    }

    private void Update()
    {
        // Quick [F8] hotkey to stop or resume Auto-Play once Developer Panel is unlocked
        if (DeadweightDevPreviewPanel.IsUnlocked && Input.GetKeyDown(KeyCode.F8))
        {
            if (IsAnyBotModeActive)
            {
                SetAutoFinishGame(false);
            }
            else
            {
                SetAutoFinishGame(true);
            }
        }

        // Track manual mouse look so the bot NEVER fights or locks the user's free 360-degree camera movement
        if (Cursor.lockState == CursorLockMode.Locked
            && (Mathf.Abs(Input.GetAxis("Mouse X")) > 0.05f || Mathf.Abs(Input.GetAxis("Mouse Y")) > 0.05f))
        {
            lastManualMouseLookTime = Time.unscaledTime;
        }

        // Always keep standalone Dev God Mode & Infinite Ammo synced even when Auto-Play / Auto-Fire / Auto-Move are OFF!
        CachePlayerComponents();
        SyncCheatProtections();
        if (botGodModeAndInfAmmo && playerHealth != null && !playerHealth.IsDead && playerHealth.CurrentHealth < playerHealth.maxHealth)
        {
            playerHealth.Heal(playerHealth.maxHealth);
        }

        if (!IsAnyBotModeActive)
        {
            CurrentActionStatus = botGodModeAndInfAmmo ? "GOD MODE ACTIVE (MANUAL)" : "IDLE";
            RefreshHudBadge();
            return;
        }

        // Pause bot cleanly during cutscenes, bed sleep sequences, end screens, or menus
        if (IsBotPausedByGameState())
        {
            ReleaseMovementAndAimOnly();
            CurrentActionStatus = IsCutsceneOrEndingPlaying() ? "WATCHING CUTSCENE / ENDING" : "PAUSED (MENU / BED)";
            RefreshHudBadge();
            return;
        }

        if (playerBehaviour == null)
        {
            CurrentActionStatus = "NO PLAYER FOUND";
            RefreshHudBadge();
            return;
        }

        // If player is dead during non-Ending3 bot run, revive cleanly if God Mode is on
        if (playerHealth != null && playerHealth.IsDead)
        {
            if (botGodModeAndInfAmmo && selectedEnding != TargetEnding.Ending3_ConsumedByTheDeep)
            {
                playerHealth.ReviveForDevPreview();
            }
            else
            {
                ReleaseMovementAndAimOnly();
                CurrentActionStatus = "PLAYER DEAD";
                RefreshHudBadge();
                return;
            }
        }

        // Keep HP topped up when bot God Mode is enabled
        if (botGodModeAndInfAmmo && playerHealth != null && playerHealth.CurrentHealth < playerHealth.maxHealth * 0.75f)
        {
            playerHealth.Heal(playerHealth.maxHealth);
        }

        // Wait smoothly while the player is playing a real pickup animation (e.g. grabbing the Fish Cooler)
        if (PlayerCarryPickupAnimator.IsPlayerPickingUp)
        {
            ReleaseMovementAndAimOnly();
            CurrentActionStatus = "PICKING UP FISH COOLER";
            RefreshHudBadge();
            return;
        }

        // Wait patiently during Boss water-breach intro cutscene (NEVER skip the Boss breach!)
        for (int i = 0; i < BossEnemy.ActiveBosses.Count; i++)
        {
            BossEnemy b = BossEnemy.ActiveBosses[i];
            if (b != null && b.gameObject.activeInHierarchy && !b.IsDefeated && b.IsBreachingIntro)
            {
                ReleaseMovementAndAimOnly();
                fishingController?.ClearBotFishingInput();
                BoatController.ActiveBoat?.SetBotBoatInput(0f, 0f);
                AimCameraAtDirection(b.transform.position - playerBehaviour.transform.position, pitchDeg: -4f, lerpSpeed: 6f);
                CurrentActionStatus = "WATCHING BOSS BREACH...";
                RefreshHudBadge();
                return;
            }
        }

        // Wait patiently while Boss is playing her final collapse/death animation (never cast rod during death beat!)
        if (BossEnemy.IsAnyBossDying)
        {
            ReleaseMovementAndAimOnly();
            fishingController?.CancelFishingForBot();
            BoatController.ActiveBoat?.SetBotBoatInput(0f, 0f);
            CurrentActionStatus = "BOSS DEFEATED — WATCHING COLLAPSE...";
            RefreshHudBadge();
            return;
        }

        // Find active combat threats (Boss or Shadow Enemies)
        BossEnemy activeBoss = FindActiveTargetableBoss();
        ShadowEnemy nearestShadow = FindNearestActiveShadow(playerBehaviour.transform.position);
        bool hasThreat = activeBoss != null || nearestShadow != null;
        bool aboardBoat = BoatController.ActiveBoat != null && BoatController.ActiveBoat.IsPlayerAboard;

        // Manage Sanity continuously when Full Auto-Play is running so the exact selected ending triggers!
        if (autoFinishGameEnabled)
        {
            ManageSanityForSelectedEnding(activeBoss);
        }

        // ------------------------------------------------------------------
        // PRIORITY 1: COMBAT (Auto Fire and/or Auto Move Kiting — works on foot AND aboard the boat!)
        // ------------------------------------------------------------------
        if (hasThreat)
        {
            // Cancel any in-progress fishing cast cleanly so the player equips the Rifle to fight
            fishingController?.CancelFishingForBot();

            Transform threatTf = activeBoss != null ? activeBoss.transform : nearestShadow.transform;
            Vector3 aimPoint = GetTargetAimPoint(threatTf, isBoss: activeBoss != null);
            bool isBossTarget = activeBoss != null;

            // Ending 3 special case on Day 5: ONLY hold fire against the Boss so Sanity drains cleanly to 0%
            // (NEVER hold fire against Shadow Enemies, or Night Ambush deadlocks!)
            bool holdFireForEnding3 = isBossTarget
                                      && autoFinishGameEnabled
                                      && selectedEnding == TargetEnding.Ending3_ConsumedByTheDeep
                                      && InsanityManager.Instance != null
                                      && InsanityManager.Instance.IsLastDay;

            if (autoFireEnabled && !holdFireForEnding3)
            {
                EnsureRifleEquippedForCombat();
                AimCameraAndPlayerAt(aimPoint);
                if (aimBehaviour != null)
                {
                    aimBehaviour.SetBotForceAim(true);
                    wasDrivingAim = true;
                }
                if (rifleShooter != null)
                {
                    rifleShooter.BotTryFireAt(aimPoint);
                }
            }
            else
            {
                ReleaseAimOnly();
                if (holdFireForEnding3)
                {
                    AimCameraAndPlayerAt(aimPoint);
                }
            }

            // Auto-use HP Pills during combat if God Mode is OFF and HP drops below 60%
            if (!botGodModeAndInfAmmo && playerHealth != null && !playerHealth.IsDead
                && playerHealth.NormalizedHealth < 0.60f
                && BlackwaterLoopManager.Instance != null && BlackwaterLoopManager.Instance.hpPills > 0)
            {
                BlackwaterLoopManager.Instance.UseHpPill();
            }

            if (aboardBoat)
            {
                // Actively kite the boat away in open water when the Boss closes in (instead of sitting stationary!)
                if (isBossTarget && autoMoveEnabled && !holdFireForEnding3 && BoatController.ActiveBoat != null)
                {
                    BoatController activeBoat = BoatController.ActiveBoat;
                    Vector3 bPos = activeBoat.transform.position;
                    Vector3 away = bPos - threatTf.position;
                    away.y = 0f;
                    float distToBoss = away.magnitude;
                    if (distToBoss < 13.5f)
                    {
                        if (away.sqrMagnitude < 0.01f) away = Vector3.forward;
                        away.Normalize();
                        // Keep boat out in open deep water (z >= 26, |x| <= 55)
                        if (bPos.z < 26f) away = (away + Vector3.forward * 1.4f).normalized;
                        if (bPos.z > 72f) away = (away + Vector3.back * 1.2f).normalized;
                        if (bPos.x > 48f) away = (away + Vector3.left * 1.1f).normalized;
                        if (bPos.x < -48f) away = (away + Vector3.right * 1.1f).normalized;

                        float ang = Vector3.SignedAngle(activeBoat.VisualBowForward, away, Vector3.up);
                        float steer = Mathf.Clamp(ang / 40f, -1f, 1f);
                        float throttle = Mathf.Abs(ang) > 105f ? -0.65f : 0.88f;
                        activeBoat.SetBotBoatInput(throttle, steer);
                    }
                    else
                    {
                        activeBoat.SetBotBoatInput(0f, 0f);
                    }
                }
                else
                {
                    BoatController.ActiveBoat?.SetBotBoatInput(0f, 0f);
                }
                ReleaseMovementOnly();
            }
            else if (autoMoveEnabled)
            {
                DriveCombatMovement(threatTf.position, isBossTarget);
            }
            else
            {
                ReleaseMovementOnly();
            }

            string tgtName = isBossTarget ? "BOSS (THE WIFE)" : $"SHADOW ({ShadowEnemy.ActiveEnemies.Count})";
            CurrentActionStatus = holdFireForEnding3
                ? $"ENDING 3: FACING {tgtName} (DRAINING SANITY)"
                : $"COMBAT: FIGHTING {tgtName}";
            RefreshHudBadge();
            return;
        }

        // No active threat -> release ADS aim
        ReleaseAimOnly();

        // ------------------------------------------------------------------
        // PRIORITY 2: FULL GAME AUTOMATION (5-Day Loop -> Selected Ending)
        // ------------------------------------------------------------------
        if (autoFinishGameEnabled)
        {
            RunFullGameLoopStep();
        }
        else
        {
            ReleaseMovementOnly();
            CurrentActionStatus = (autoFireEnabled && autoMoveEnabled)
                ? "SCANNING FOR ENEMIES (MOVE+FIRE)"
                : (autoFireEnabled ? "AUTO-FIRE READY (SCANNING)" : "AUTO-MOVE READY (SCANNING)");
        }

        RefreshHudBadge();
    }

    private void RunFullGameLoopStep()
    {
        InsanityManager mgr = InsanityManager.Instance;
        BlackwaterLoopManager loop = BlackwaterLoopManager.Instance;
        DeadweightInventory inv = DeadweightInventory.Instance;
        BoatController boat = BoatController.ActiveBoat != null ? BoatController.ActiveBoat : FindAnyObjectByType<BoatController>();
        FishBoxChest cooler = FishBoxChest.Instance != null ? FishBoxChest.Instance : FindAnyObjectByType<FishBoxChest>();

        if (mgr == null)
        {
            ReleaseMovementOnly();
            CurrentActionStatus = "WAITING FOR GAME MANAGER";
            return;
        }

        // ------------------------------------------------------------------
        // 1. POST-BOSS ENDING 1 FLOW: Boss defeated with Peace Restored ->
        //    sail back to pier if aboard, disembark, walk to Cabin Basement & open it!
        // ------------------------------------------------------------------
        if (mgr.IsBossDefeated || mgr.IsPeaceRestored)
        {
            fishingController?.CancelFishingForBot();

            if (boat != null && boat.IsPlayerAboard)
            {
                if (SailBoatBackToPierAndDisembark(boat))
                {
                    CurrentActionStatus = "DISEMBARKING AT PIER (ENDING 1)";
                }
                else
                {
                    CurrentActionStatus = "SAILING BACK TO PIER (ENDING 1)";
                }
                return;
            }

            BasementDoor door = FindAnyObjectByType<BasementDoor>();
            if (door != null && !door.IsOpen)
            {
                if (!door.IsUnlocked) door.UnlockDoor();
                door.GetApproachPointAndFacing(out Vector3 doorApproach, out _);
                if (MoveTowardWorldPoint(doorApproach, stopDistance: 1.85f, sprint: true))
                {
                    ReleaseMovementOnly();
                    CurrentActionStatus = "OPENING CABIN BASEMENT (ENDING 1)";
                    door.TriggerOpenBasementForBot();
                }
                else
                {
                    CurrentActionStatus = "WALKING TO CABIN BASEMENT (ENDING 1)";
                }
                return;
            }

            ReleaseMovementOnly();
            CurrentActionStatus = "ENDING SEQUENCE ACTIVE";
            return;
        }

        // ------------------------------------------------------------------
        // 2. MORNING FREE ROAM (Days 1-5): Authentic normal gameplay!
        //    Pick up Fish Cooler -> Day 3+ animated story unlocks (Rusty Pete & Barnaby) ->
        //    Sell catches & buy animated Rod/Gun upgrades -> Talk to Foreman Vance to start shift.
        // ------------------------------------------------------------------
        if (mgr.CurrentPhase == InsanityManager.DailyPhase.Morning_FreeRoam)
        {
            fishingController?.CancelFishingForBot();
            if (lastMorningDaySold != mgr.currentDay)
            {
                lastMorningDaySold = mgr.currentDay;
                soldFishThisMorning = false;
            }

            if (boat != null && boat.IsPlayerAboard)
            {
                // If we are on Day 3+ and still need Sister Mara's Boat Spotlight, sail to Lighthouse Island instead of returning to pier!
                bool needSisterMaraNow = mgr.currentDay >= 3 && loop != null && !loop.spotlightUnlocked;
                if (needSisterMaraNow)
                {
                    if (boat.IsNearLighthouseDock)
                    {
                        boat.SetBotBoatInput(0f, 0f);
                        boat.DisembarkBoat();
                        CurrentActionStatus = $"DAY {mgr.currentDay}: DOCKED AT LIGHTHOUSE ISLAND";
                    }
                    else
                    {
                        Vector3 lhDock = BlackwaterTownBuilder.GetLiveLighthouseDockCenter();
                        SailBoatToward(boat, lhDock + new Vector3(5.5f, 0f, -2.5f));
                        CurrentActionStatus = $"DAY {mgr.currentDay}: SAILING TO SISTER MARA";
                    }
                    return;
                }

                SailBoatBackToPierAndDisembark(boat);
                CurrentActionStatus = $"DAY {mgr.currentDay}: DOCKING AT PIER";
                return;
            }

            // If we are currently standing on Lighthouse Island, talk to Sister Mara to unlock Boat Spotlight, then re-board boat!
            bool onLighthouseIsland = playerBehaviour.transform.position.z > 22f
                                      && playerBehaviour.transform.position.x < -12f
                                      && (boat == null || !boat.IsPlayerAboard);
            if (onLighthouseIsland)
            {
                if (loop != null && !loop.spotlightUnlocked)
                {
                    Transform mara = FindNpcTransform(HarborNPC.NPCRole.SisterMara_Lighthouse);
                    Vector3 maraPos = mara != null ? mara.position : BlackwaterTownBuilder.SisterMaraNpcPos;
                    if (MoveTowardWorldPoint(maraPos, stopDistance: 3.6f, sprint: true))
                    {
                        ReleaseMovementOnly();
                        AimCameraAtDirection(maraPos - playerBehaviour.transform.position, pitchDeg: -4f, lerpSpeed: 10f);
                        if (Time.time >= nextNpcInteractTime)
                        {
                            nextNpcInteractTime = Time.time + 1.4f;
                            loop.UnlockSpotlightFromStory(mara, playCutscene: true);
                        }
                        CurrentActionStatus = $"DAY {mgr.currentDay}: UNLOCKING SPOTLIGHT (SISTER MARA)";
                    }
                    else
                    {
                        CurrentActionStatus = $"DAY {mgr.currentDay}: WALKING TO SISTER MARA";
                    }
                    return;
                }

                // Spotlight unlocked — re-board boat at Lighthouse dock to return to pier!
                if (boat != null)
                {
                    Vector3 dockPos = BlackwaterTownBuilder.GetLiveLighthouseDisembarkPos();
                    Vector3 playerPos = playerBehaviour.transform.position;
                    float dBoat = Vector2.Distance(
                        new Vector2(playerPos.x, playerPos.z),
                        new Vector2(boat.transform.position.x, boat.transform.position.z));
                    float boardReach = Mathf.Max(6.8f, boat.boardInteractDistance);
                    if (dBoat <= boardReach)
                    {
                        ReleaseMovementOnly();
                        boat.BoardBoat();
                        boatSailStuckTimer = 0f;
                        lastBoatProgressPos = boat.transform.position;
                        CurrentActionStatus = $"DAY {mgr.currentDay}: BOARDING BOAT FROM LIGHTHOUSE";
                    }
                    else if (PlayerWaterSwimming.IsPlayerSwimming)
                    {
                        SwimTowardWorldPoint(boat.transform.position, sprint: true);
                        CurrentActionStatus = $"DAY {mgr.currentDay}: SWIMMING TO BOAT AT LIGHTHOUSE";
                    }
                    else if (MoveTowardWorldPoint(dockPos, stopDistance: 1.5f, sprint: true))
                    {
                        ReleaseMovementOnly();
                        if (dBoat <= Mathf.Max(18f, BlackwaterTownBuilder.LighthouseDockRadius + 3f))
                        {
                            boat.BoardBoat();
                            boatSailStuckTimer = 0f;
                            lastBoatProgressPos = boat.transform.position;
                            CurrentActionStatus = $"DAY {mgr.currentDay}: BOARDING BOAT FROM LIGHTHOUSE";
                        }
                        else
                        {
                            CurrentActionStatus = $"DAY {mgr.currentDay}: WAITING AT LIGHTHOUSE DOCK";
                        }
                    }
                    else
                    {
                        CurrentActionStatus = $"DAY {mgr.currentDay}: RETURNING TO LIGHTHOUSE DOCK";
                    }
                    return;
                }
            }

            // Step 2A: Pick up the Fish Cooler from the cabin table/ground with the REAL pickup animation!
            if (cooler != null && cooler.CurrentState == FishBoxChest.BoxState.PlacedOnGround)
            {
                if (MoveTowardWorldPoint(cooler.transform.position, stopDistance: 1.85f, sprint: false))
                {
                    ReleaseMovementOnly();
                    AimCameraAtDirection(cooler.transform.position - playerBehaviour.transform.position, pitchDeg: -10f, lerpSpeed: 10f);
                    if (Time.time >= nextNpcInteractTime)
                    {
                        nextNpcInteractTime = Time.time + 1.0f;
                        cooler.BeginPickUpWithAnimation(playerBehaviour.transform);
                    }
                    CurrentActionStatus = $"DAY {mgr.currentDay}: PICKING UP FISH COOLER";
                }
                else
                {
                    CurrentActionStatus = $"DAY {mgr.currentDay}: WALKING TO FISH COOLER";
                }
                return;
            }

            // Step 2B: Day 3+ Story Unlock — Hunting Rifle from Rusty Pete (FULL animated unlock cutscene!)
            if (mgr.currentDay >= 3 && loop != null && !loop.gunUnlocked)
            {
                Transform pete = FindNpcTransform(HarborNPC.NPCRole.RustyPete_Gunsmith);
                Vector3 petePos = pete != null ? pete.position : HarborPathwayBuilder.RustyPetePos;
                if (MoveTowardWorldPoint(petePos, stopDistance: 3.4f, sprint: true))
                {
                    ReleaseMovementOnly();
                    AimCameraAtDirection(petePos - playerBehaviour.transform.position, pitchDeg: -4f, lerpSpeed: 10f);
                    if (Time.time >= nextNpcInteractTime)
                    {
                        nextNpcInteractTime = Time.time + 1.4f;
                        loop.UnlockGunFromStory(pete, playCutscene: true);
                    }
                    CurrentActionStatus = $"DAY {mgr.currentDay}: UNLOCKING RIFLE (RUSTY PETE)";
                }
                else
                {
                    CurrentActionStatus = $"DAY {mgr.currentDay}: WALKING TO RUSTY PETE";
                }
                return;
            }

            // Step 2C: Day 3+ Story Unlock — Sanity & HP Pills from Barnaby (FULL animated unlock cutscene!)
            if (mgr.currentDay >= 3 && loop != null && !loop.pillsUnlocked)
            {
                Transform barnaby = FindNpcTransform(HarborNPC.NPCRole.Barnaby_Shopkeeper);
                Vector3 barnabyPos = barnaby != null ? barnaby.position : HarborPathwayBuilder.BarnabyPos;
                if (MoveTowardWorldPoint(barnabyPos, stopDistance: 3.4f, sprint: true))
                {
                    ReleaseMovementOnly();
                    AimCameraAtDirection(barnabyPos - playerBehaviour.transform.position, pitchDeg: -4f, lerpSpeed: 10f);
                    if (Time.time >= nextNpcInteractTime)
                    {
                        nextNpcInteractTime = Time.time + 1.4f;
                        loop.UnlockPillsFromStory(barnaby, playCutscene: true);
                    }
                    CurrentActionStatus = $"DAY {mgr.currentDay}: UNLOCKING PILLS (BARNABY)";
                }
                else
                {
                    CurrentActionStatus = $"DAY {mgr.currentDay}: WALKING TO BARNABY";
                }
                return;
            }

            // Step 2D: Visit Barnaby to sell caught fish & buy affordable Rod upgrades (FULL animated upgrade cutscene!)
            int nextRodTier = GetNextAffordableRodTier(inv);
            bool shouldVisitBarnaby = inv != null && ((!soldFishThisMorning && inv.CaughtItems.Count > 0) || nextRodTier >= 0);
            if (shouldVisitBarnaby)
            {
                Transform barnaby = FindNpcTransform(HarborNPC.NPCRole.Barnaby_Shopkeeper);
                Vector3 barnabyPos = barnaby != null ? barnaby.position : HarborPathwayBuilder.BarnabyPos;
                if (MoveTowardWorldPoint(barnabyPos, stopDistance: 3.5f, sprint: true))
                {
                    ReleaseMovementOnly();
                    AimCameraAtDirection(barnabyPos - playerBehaviour.transform.position, pitchDeg: -4f, lerpSpeed: 10f);
                    if (Time.time >= nextNpcInteractTime)
                    {
                        nextNpcInteractTime = Time.time + 1.2f;
                        if (inv.CaughtItems.Count > 0)
                        {
                            inv.BotSellAllCaughtFish();
                            soldFishThisMorning = true;
                        }
                        int rodToBuy = GetNextAffordableRodTier(inv);
                        if (rodToBuy >= 0 && inv.UpgradeRod(rodToBuy))
                        {
                            inv.EquipRod(rodToBuy);
                        }
                        else
                        {
                            soldFishThisMorning = true;
                        }
                    }
                    CurrentActionStatus = $"DAY {mgr.currentDay}: SHOPPING & UPGRADING AT BARNABY";
                }
                else
                {
                    CurrentActionStatus = $"DAY {mgr.currentDay}: WALKING TO BARNABY'S SHOP";
                }
                return;
            }

            // Step 2E: Visit Rusty Pete on Day 3+ for affordable Rifle upgrades (FULL animated upgrade cutscene!)
            int nextGunTier = (mgr.currentDay >= 3 && loop != null && loop.gunUnlocked) ? GetNextAffordableGunTier(inv) : -1;
            if (nextGunTier >= 0)
            {
                Transform pete = FindNpcTransform(HarborNPC.NPCRole.RustyPete_Gunsmith);
                Vector3 petePos = pete != null ? pete.position : HarborPathwayBuilder.RustyPetePos;
                if (MoveTowardWorldPoint(petePos, stopDistance: 3.5f, sprint: true))
                {
                    ReleaseMovementOnly();
                    AimCameraAtDirection(petePos - playerBehaviour.transform.position, pitchDeg: -4f, lerpSpeed: 10f);
                    if (Time.time >= nextNpcInteractTime)
                    {
                        nextNpcInteractTime = Time.time + 1.2f;
                        if (inv.UpgradeGun(nextGunTier))
                        {
                            inv.EquipGun(nextGunTier);
                        }
                    }
                    CurrentActionStatus = $"DAY {mgr.currentDay}: UPGRADING RIFLE AT RUSTY PETE";
                }
                else
                {
                    CurrentActionStatus = $"DAY {mgr.currentDay}: WALKING TO RUSTY PETE FOR UPGRADE";
                }
                return;
            }

            // Step 2E-bis: Day 3+ Story Unlock — Boat Spotlight from Sister Mara on Lighthouse Island!
            if (mgr.currentDay >= 3 && loop != null && !loop.spotlightUnlocked && boat != null)
            {
                Vector3 playerPos = playerBehaviour.transform.position;
                Vector3 boatPos = boat.transform.position;
                float distToBoat = Vector2.Distance(new Vector2(playerPos.x, playerPos.z), new Vector2(boatPos.x, boatPos.z));
                float boardReach = Mathf.Max(5.8f, boat.boardInteractDistance - 0.35f);
                if (distToBoat <= boardReach && (PlayerWaterSwimming.IsPlayerSwimming || playerPos.z >= 7.5f))
                {
                    ReleaseMovementOnly();
                    boat.BoardBoat();
                    boatSailStuckTimer = 0f;
                    lastBoatProgressPos = boat.transform.position;
                    CurrentActionStatus = $"DAY {mgr.currentDay}: BOARDING BOAT FOR SISTER MARA";
                    return;
                }
                Vector3 pierBoardSpot = new Vector3(0.0f, 0.52f, Mathf.Clamp(boatPos.z, 9.6f, 13.8f));
                if (playerPos.z < 7.2f && Mathf.Abs(playerPos.x) > 1.6f)
                {
                    MoveTowardWorldPoint(new Vector3(0f, 0.52f, 6.2f), stopDistance: 1.1f, sprint: true);
                }
                else
                {
                    MoveTowardWorldPoint(pierBoardSpot, stopDistance: 1.35f, sprint: true);
                }
                CurrentActionStatus = $"DAY {mgr.currentDay}: WALKING TO BOAT (SISTER MARA)";
                return;
            }

            // Step 2F: Talk to Foreman Vance to begin the Sunset Shift!
            Vector3 vancePos = GetVancePosition();
            if (MoveTowardWorldPoint(vancePos, stopDistance: 3.6f, sprint: true))
            {
                ReleaseMovementOnly();
                AimCameraAtDirection(vancePos - playerBehaviour.transform.position, pitchDeg: -4f, lerpSpeed: 10f);
                if (Time.time >= nextNpcInteractTime)
                {
                    nextNpcInteractTime = Time.time + 1.5f;
                    mgr.BeginDailyQuestWithSunsetTransition();
                }
                CurrentActionStatus = $"DAY {mgr.currentDay}: STARTING SHIFT WITH VANCE";
            }
            else
            {
                bool stillInCabin = CabinNavigationGrid.HasValidGrid
                    && !CabinNavigationGrid.IsPositionOnOutsideOfMainDoor(playerBehaviour.transform.position, 0.50f)
                    && CabinNavigationGrid.IsPositionInsideCabinFootprint(playerBehaviour.transform.position, 0.08f);
                CurrentActionStatus = stillInCabin
                    ? $"DAY {mgr.currentDay}: EXITING CABIN DOOR"
                    : $"DAY {mgr.currentDay}: WALKING TO FOREMAN VANCE";
            }
            return;
        }

        // ------------------------------------------------------------------
        // 3. SUNSET SHIFT ACTIVE: Carry Fish Cooler -> Board Boat -> Sail to Deep Water ->
        //    Fish authentically using FishingController (Quota + Day 5 Boss Hook!)
        // ------------------------------------------------------------------
        if (mgr.CurrentPhase == InsanityManager.DailyPhase.Sunset_QuestActive)
        {
            // Step 3A: Make sure the Fish Cooler is picked up & brought with us!
            if (cooler != null && cooler.CurrentState == FishBoxChest.BoxState.PlacedOnGround)
            {
                fishingController?.CancelFishingForBot();
                if (boat != null && boat.IsPlayerAboard)
                {
                    SailBoatBackToPierAndDisembark(boat);
                    CurrentActionStatus = $"DAY {mgr.currentDay}: RETURNING FOR FISH COOLER";
                    return;
                }

                if (MoveTowardWorldPoint(cooler.transform.position, stopDistance: 1.85f, sprint: true))
                {
                    ReleaseMovementOnly();
                    AimCameraAtDirection(cooler.transform.position - playerBehaviour.transform.position, pitchDeg: -10f, lerpSpeed: 10f);
                    if (Time.time >= nextNpcInteractTime)
                    {
                        nextNpcInteractTime = Time.time + 1.0f;
                        cooler.BeginPickUpWithAnimation(playerBehaviour.transform);
                    }
                    CurrentActionStatus = $"DAY {mgr.currentDay}: PICKING UP FISH COOLER";
                }
                else
                {
                    CurrentActionStatus = $"DAY {mgr.currentDay}: FETCHING FISH COOLER";
                }
                return;
            }

            // Step 3B: Walk onto the wooden pier OR swim out to the Fishing Boat if it is far from the pier!
            if (boat != null && !boat.IsPlayerAboard)
            {
                fishingController?.CancelFishingForBot();
                Vector3 playerPos = playerBehaviour.transform.position;
                Vector3 boatPos = boat.transform.position;
                float distToBoat = Vector2.Distance(new Vector2(playerPos.x, playerPos.z), new Vector2(boatPos.x, boatPos.z));
                float boardReach = Mathf.Max(5.2f, boat.boardInteractDistance - 0.55f);

                // Board immediately whenever within reach (either from the wooden pier OR while swimming beside the hull!)
                if (distToBoat <= boardReach && (PlayerWaterSwimming.IsPlayerSwimming || playerPos.z >= 7.8f))
                {
                    ReleaseMovementOnly();
                    boat.BoardBoat();
                    boatSailStuckTimer = 0f;
                    lastBoatProgressPos = boat.transform.position;
                    CurrentActionStatus = $"DAY {mgr.currentDay}: BOARDING FISHING BOAT";
                    return;
                }

                // Determine whether the boat is moored close enough to board from the wooden pier
                Vector3 pierBoardSpot = new Vector3(0.0f, 0.52f, Mathf.Clamp(boatPos.z, 9.6f, 13.8f));
                float boatDistFromPier = Vector2.Distance(new Vector2(pierBoardSpot.x, pierBoardSpot.z), new Vector2(boatPos.x, boatPos.z));
                bool boatReachableFromPier = !PlayerWaterSwimming.IsPlayerSwimming
                                             && (boat.IsNearPier || boatDistFromPier <= Mathf.Max(6.8f, boat.boardInteractDistance + 1.2f))
                                             && boatPos.z <= 22.5f
                                             && Mathf.Abs(boatPos.x) <= 10.5f;

                if (boatReachableFromPier)
                {
                    // Walk along the wooden pier centerline (never step off the side into the water!)
                    if (playerPos.z < 7.2f && Mathf.Abs(playerPos.x) > 1.6f)
                    {
                        MoveTowardWorldPoint(new Vector3(0f, 0.52f, 6.2f), stopDistance: 1.1f, sprint: true);
                    }
                    else
                    {
                        MoveTowardWorldPoint(pierBoardSpot, stopDistance: 1.25f, sprint: true);
                    }
                    CurrentActionStatus = $"DAY {mgr.currentDay}: WALKING ON PIER TO BOAT ({Mathf.RoundToInt(distToBoat)}m)";
                    return;
                }

                // Boat is FAR out in the water (or we're already swimming): walk into the water & SWIM straight to it!
                if (PlayerWaterSwimming.IsPlayerSwimming)
                {
                    SwimTowardWorldPoint(boatPos, sprint: true);
                    CurrentActionStatus = $"DAY {mgr.currentDay}: SWIMMING TO BOAT ({Mathf.RoundToInt(distToBoat)}m)";
                }
                else
                {
                    // Pick an open sandy beach entry point clear of the wooden pier rails (|x| >= 4.2m) so we wade straight in
                    float swimEntryX = Mathf.Abs(boatPos.x) >= 4.2f
                        ? Mathf.Clamp(boatPos.x, -52f, 52f)
                        : (boatPos.x >= 0f ? 5.2f : -5.2f);
                    Vector3 waterEntryPoint = new Vector3(swimEntryX, 0f, BlackwaterWaterPhysics.ShorelineZ + 3.2f);
                    MoveTowardWorldPoint(waterEntryPoint, stopDistance: 0.6f, sprint: true, allowWaterEntry: true);
                    CurrentActionStatus = $"DAY {mgr.currentDay}: HEADING TO WATER TO SWIM TO BOAT ({Mathf.RoundToInt(distToBoat)}m)";
                }
                return;
            }

            // Step 3C: Sail the Boat out to Deep Water fishing grounds & face open ocean!
            if (boat != null && boat.IsPlayerAboard)
            {
                Vector3 deepFishingSpot = new Vector3(4.5f, 0f, 38.0f);
                bool inDeepWaterZone = boat.IsInDeepWater && boat.transform.position.z >= 31.5f;
                bool facingOpenSea = boat.VisualBowForward.z >= 0.45f;

                if (!inDeepWaterZone)
                {
                    fishingController?.CancelFishingForBot();
                    SailBoatToward(boat, deepFishingSpot);
                    CurrentActionStatus = $"DAY {mgr.currentDay}: SAILING TO DEEP WATER";
                    return;
                }

                if (!facingOpenSea && (fishingController == null || fishingController.CurrentState == FishingController.FishingState.Idle))
                {
                    // Pivot gently toward open sea (+Z) so the fishing cast always lands in clear deep water
                    float angleToSea = Vector3.SignedAngle(boat.VisualBowForward, Vector3.forward, Vector3.up);
                    float steer = Mathf.Clamp(angleToSea / 35f, -1f, 1f);
                    boat.SetBotBoatInput(0.18f, steer);
                    CurrentActionStatus = $"DAY {mgr.currentDay}: ALIGNING BOAT TO SEA";
                    return;
                }

                // Stop boat cleanly so FishingController activates BoatFishingZone
                boat.SetBotBoatInput(0f, 0f);
                if (!boat.IsStoppedForFishing)
                {
                    CurrentActionStatus = $"DAY {mgr.currentDay}: ANCHORING BOAT TO FISH";
                    return;
                }
            }
            else
            {
                // Fallback if scene somehow has no boat: walk to pier fishing spot
                Vector3 fishingSpot = new Vector3(0f, 0.48f, 13.0f);
                if (!MoveTowardWorldPoint(fishingSpot, stopDistance: 1.35f, sprint: true))
                {
                    CurrentActionStatus = $"DAY {mgr.currentDay}: WALKING TO PIER";
                    return;
                }
                ReleaseMovementOnly();
            }

            // Step 3D: Fish authentically through FishingController (Charging -> Casting -> Waiting -> Hooked -> Reeling!)
            EquipItemType(ItemType.FishingRod);
            RunRealBotFishingStep(mgr, boat);
            return;
        }

        // ------------------------------------------------------------------
        // 4. NIGHT TURN-IN REQUIRED (Days 1-4): Sail back to pier -> Disembark -> Turn in to Foreman Vance
        // ------------------------------------------------------------------
        if (mgr.CanTurnInQuest)
        {
            fishingController?.CancelFishingForBot();

            if (boat != null && boat.IsPlayerAboard)
            {
                if (SailBoatBackToPierAndDisembark(boat))
                {
                    CurrentActionStatus = $"DAY {mgr.currentDay}: DISEMBARKING AT PIER";
                }
                else
                {
                    CurrentActionStatus = $"DAY {mgr.currentDay}: SAILING BACK TO HARBOR";
                }
                return;
            }

            Vector3 vancePos = GetVancePosition();
            if (MoveTowardWorldPoint(vancePos, stopDistance: 3.6f, sprint: true))
            {
                ReleaseMovementOnly();
                AimCameraAtDirection(vancePos - playerBehaviour.transform.position, pitchDeg: -4f, lerpSpeed: 10f);
                if (Time.time >= nextNpcInteractTime)
                {
                    nextNpcInteractTime = Time.time + 1.0f;
                    int pay = mgr.TurnInDailyQuest();
                    DeadweightHUD.Instance?.ShowNotification($"[BOT] Turned in Day {mgr.currentDay} shift (+${pay}). Heading to Cabin bed!", 3.0f);
                }
                CurrentActionStatus = $"DAY {mgr.currentDay}: TURNING IN SHIFT";
            }
            else
            {
                CurrentActionStatus = $"DAY {mgr.currentDay}: RETURNING TO VANCE";
            }
            return;
        }

        // ------------------------------------------------------------------
        // 5. NIGHT READY TO SLEEP (Days 1-4): Walk home to Cabin bed & sleep to next day
        // ------------------------------------------------------------------
        if (mgr.IsReadyToSleep)
        {
            fishingController?.CancelFishingForBot();

            if (boat != null && boat.IsPlayerAboard)
            {
                SailBoatBackToPierAndDisembark(boat);
                CurrentActionStatus = $"DAY {mgr.currentDay}: SAILING BACK TO PIER";
                return;
            }

            Vector3 sleepTarget = GetCabinSleepTarget();
            if (MoveTowardWorldPoint(sleepTarget, stopDistance: 2.9f, sprint: true))
            {
                ReleaseMovementOnly();
                if (Time.time >= nextNpcInteractTime)
                {
                    nextNpcInteractTime = Time.time + 2.0f;
                    mgr.SleepToNextDay();
                }
                CurrentActionStatus = $"DAY {mgr.currentDay}: SLEEPING TO DAY {mgr.currentDay + 1}";
            }
            else
            {
                CurrentActionStatus = $"DAY {mgr.currentDay}: WALKING TO CABIN BED";
            }
            return;
        }

        ReleaseMovementOnly();
        CurrentActionStatus = $"DAY {mgr.currentDay}: {mgr.CurrentPhase}";
    }

    /// <summary>
    /// Drives the real FishingController state machine (Charging -> Casting -> Waiting -> Hooked -> Reeling)
    /// with tension-safe reeling during calm/thrash cycles, handling both quota catches and the Day 5 Boss haul.
    /// </summary>
    private void RunRealBotFishingStep(InsanityManager mgr, BoatController boat)
    {
        if (fishingController == null)
        {
            CurrentActionStatus = $"DAY {mgr.currentDay}: FISHING CONTROLLER MISSING";
            return;
        }

        bool isBossReady = mgr.IsBossCatchReady;
        FishingController.FishingState state = fishingController.CurrentState;

        // Only gently orient camera on Idle/Charging (and never fight manual mouse movement) so user can orbit freely anywhere!
        if (state == FishingController.FishingState.Idle || state == FishingController.FishingState.Charging)
        {
            Vector3 seaDir = boat != null && boat.VisualBowForward.z > 0.3f ? boat.VisualBowForward : Vector3.forward;
            AimCameraAtDirection(seaDir, pitchDeg: -14f, lerpSpeed: 8f);
        }

        switch (state)
        {
            case FishingController.FishingState.Idle:
                // Start holding [LMB] to charge cast
                fishingController.SetBotFishingInput(holdReel: true, tapPulse: true);
                CurrentActionStatus = isBossReady
                    ? "DAY 5: CASTING LINE FOR THE BOSS..."
                    : $"DAY {mgr.currentDay}: CASTING ({mgr.CatchesToday}/{mgr.TargetCatchesToday})";
                break;

            case FishingController.FishingState.Charging:
                if (fishingController.ChargeProgress >= 0.56f)
                {
                    // Release cast cleanly over deep water!
                    fishingController.SetBotFishingInput(holdReel: false);
                }
                else
                {
                    fishingController.SetBotFishingInput(holdReel: true);
                }
                CurrentActionStatus = isBossReady
                    ? "DAY 5: CHARGING BOSS CAST..."
                    : $"DAY {mgr.currentDay}: CHARGING CAST ({mgr.CatchesToday}/{mgr.TargetCatchesToday})";
                break;

            case FishingController.FishingState.Casting:
            case FishingController.FishingState.Waiting:
                fishingController.SetBotFishingInput(holdReel: false);
                CurrentActionStatus = isBossReady
                    ? "DAY 5: WAITING FOR BOSS BITE..."
                    : $"DAY {mgr.currentDay}: WAITING FOR BITE ({mgr.CatchesToday}/{mgr.TargetCatchesToday})";
                break;

            case FishingController.FishingState.Hooked:
                // Strike immediately to set the hook!
                fishingController.SetBotFishingInput(holdReel: true, tapPulse: true);
                nextReelTapTime = Time.time + 0.22f;
                CurrentActionStatus = isBossReady || fishingController.IsReelingBoss
                    ? "DAY 5: HOOKED THE BOSS! SETTING HOOK!"
                    : $"DAY {mgr.currentDay}: BITE! SETTING HOOK ({mgr.CatchesToday}/{mgr.TargetCatchesToday})";
                break;

            case FishingController.FishingState.Reeling:
                bool thrashing = fishingController.IsFishThrashing;
                float tension = fishingController.NormalizedTension;
                bool shouldReel = !thrashing && tension < 0.72f;
                bool tapNow = false;
                if (shouldReel && Time.time >= nextReelTapTime && tension < 0.56f)
                {
                    tapNow = true;
                    nextReelTapTime = Time.time + 0.24f;
                }
                fishingController.SetBotFishingInput(holdReel: shouldReel, tapPulse: tapNow);
                CurrentActionStatus = isBossReady || fishingController.IsReelingBoss
                    ? (shouldReel ? "DAY 5: REELING IN THE BOSS!" : "DAY 5: EASING LINE (BOSS SURGING)")
                    : (shouldReel
                        ? $"DAY {mgr.currentDay}: REELING CATCH ({mgr.CatchesToday}/{mgr.TargetCatchesToday})"
                        : $"DAY {mgr.currentDay}: EASING LINE ({mgr.CatchesToday}/{mgr.TargetCatchesToday})");
                break;
        }
    }

    private void SailBoatToward(BoatController boat, Vector3 targetWorld)
    {
        if (boat == null) return;
        Vector3 boatPos = boat.transform.position;
        Vector3 toTarget = new Vector3(targetWorld.x - boatPos.x, 0f, targetWorld.z - boatPos.z);
        float dist = toTarget.magnitude;
        if (dist < 0.5f)
        {
            boat.SetBotBoatInput(0f, 0f);
            return;
        }

        // Clear the wooden pier (x in [-2.6, 2.6], z in [7, 17]) safely on the east side
        if (boatPos.z < 18.5f && targetWorld.z > 24f && boatPos.x > -1.5f && boatPos.x < 4.5f)
        {
            toTarget = new Vector3(6.5f - boatPos.x, 0f, 25f - boatPos.z);
        }

        // Actively reverse & steer clear if unstuck maneuver is in progress
        if (Time.time < boatUnstuckReverseUntil)
        {
            boat.SetBotBoatInput(-0.75f, boatUnstuckSteerDir);
            return;
        }

        Vector3 desiredDir = ApplyBoatBuoyAvoidance(boatPos, toTarget.normalized, dist);
        float signedAngle = Vector3.SignedAngle(boat.VisualBowForward, desiredDir, Vector3.up);
        float steer = Mathf.Clamp(signedAngle / 35f, -1f, 1f);
        float throttle = Mathf.Abs(signedAngle) > 78f ? 0.20f : (Mathf.Abs(signedAngle) > 40f ? 0.60f : 1.0f);
        if (dist < 6.0f) throttle *= Mathf.Clamp01(dist / 6.0f);

        boat.SetBotBoatInput(throttle, steer);

        // Reliable cumulative-displacement stuck detection (immune to per-frame wave/collision jitter)
        float movedFromAnchor = Vector2.Distance(new Vector2(boatPos.x, boatPos.z), new Vector2(lastBoatProgressPos.x, lastBoatProgressPos.z));
        if (movedFromAnchor >= 0.85f)
        {
            boatSailStuckTimer = 0f;
            lastBoatProgressPos = boatPos;
        }
        else
        {
            boatSailStuckTimer += Time.deltaTime;
            if (boatSailStuckTimer > 2.2f && boatSailStuckTimer <= 4.2f)
            {
                boatUnstuckSteerDir = -boatUnstuckSteerDir;
                boatUnstuckReverseUntil = Time.time + 1.15f;
                boatSailStuckTimer = 2.25f;
            }
            else if (boatSailStuckTimer > 4.2f)
            {
                boatSailStuckTimer = 0f;
                Vector3 side = Vector3.Cross(Vector3.up, desiredDir).normalized * boatUnstuckSteerDir;
                Vector3 nudge = boatPos + side * 3.2f - desiredDir * 1.4f;
                nudge.z = Mathf.Clamp(nudge.z, 12.5f, 70.0f);
                boat.TeleportBoat(nudge, boat.transform.eulerAngles.y);
                lastBoatProgressPos = nudge;
            }
        }
    }

    private static Vector3 ApplyBoatBuoyAvoidance(Vector3 boatPos, Vector3 desiredDir, float distToTarget)
    {
        if (distToTarget < 3.0f) return desiredDir;

        Vector3 right = Vector3.Cross(Vector3.up, desiredDir).normalized;
        float lookAhead = Mathf.Min(11.0f, distToTarget);
        const float clearanceRadius = 3.4f;

        Vector3[] buoyChecks =
        {
            new Vector3(0f, 0f, BlackwaterWaterPhysics.GetDeepWaterBuoyZ()),
            new Vector3(-8f, 0f, 22f),
            new Vector3(-22f, 0f, 36f),
            new Vector3(-33f, 0f, 47f)
        };

        GameObject deepBuoy = GameObject.Find("DeepWater_FishingBuoy");
        if (deepBuoy != null)
        {
            buoyChecks[0] = new Vector3(deepBuoy.transform.position.x, 0f, deepBuoy.transform.position.z);
        }

        Vector3 steerBias = Vector3.zero;
        for (int i = 0; i < buoyChecks.Length; i++)
        {
            Vector3 toBuoy = new Vector3(buoyChecks[i].x - boatPos.x, 0f, buoyChecks[i].z - boatPos.z);
            float forwardProj = Vector3.Dot(toBuoy, desiredDir);
            if (forwardProj < -0.5f || forwardProj > lookAhead) continue;

            float lateral = Vector3.Dot(toBuoy, right);
            if (Mathf.Abs(lateral) < clearanceRadius)
            {
                float avoidSide = lateral >= 0f ? -1f : 1f;
                float weight = (1f - Mathf.Abs(lateral) / clearanceRadius) * (1f - Mathf.Clamp01(forwardProj / lookAhead) * 0.4f);
                steerBias += right * (avoidSide * weight * 1.45f);
            }
        }

        if (steerBias.sqrMagnitude > 0.001f)
        {
            return (desiredDir + steerBias).normalized;
        }
        return desiredDir;
    }

    private bool SailBoatBackToPierAndDisembark(BoatController boat)
    {
        if (boat == null || !boat.IsPlayerAboard) return true;

        if (boat.IsNearPier)
        {
            boat.SetBotBoatInput(0f, 0f);
            boat.DisembarkBoat();
            boatSailStuckTimer = 0f;
            return true;
        }

        Vector3 dockApproach = new Vector3(5.2f, 0f, 15.2f);
        SailBoatToward(boat, dockApproach);
        return false;
    }

    private static int GetNextAffordableRodTier(DeadweightInventory inv)
    {
        if (inv == null || inv.rodTiers == null) return -1;
        inv.ApplyConfiguredGearPrices();
        for (int i = 1; i < inv.rodTiers.Count; i++)
        {
            DeadweightInventory.GearTier tier = inv.rodTiers[i];
            if (tier != null && !tier.purchased && inv.money >= tier.price)
            {
                return i;
            }
        }
        return -1;
    }

    private static int GetNextAffordableGunTier(DeadweightInventory inv)
    {
        if (inv == null || inv.gunTiers == null) return -1;
        inv.ApplyConfiguredGearPrices();
        for (int i = 1; i < inv.gunTiers.Count; i++)
        {
            DeadweightInventory.GearTier tier = inv.gunTiers[i];
            if (tier != null && !tier.purchased && inv.money >= tier.price)
            {
                return i;
            }
        }
        return -1;
    }

    private void ManageSanityForSelectedEnding(BossEnemy activeBoss)
    {
        InsanityManager mgr = InsanityManager.Instance;
        if (mgr == null || mgr.IsPeaceRestored || mgr.IsBossDefeated) return;

        // Days 1-4: keep sanity safe so the bot cleanly reaches Day 5
        if (!mgr.IsLastDay)
        {
            if (mgr.SanityPercent < 25f)
            {
                mgr.SetSanityPercentExactForBot(75f);
            }
            return;
        }

        // Day 5: shape Sanity precisely for the user's chosen ending!
        switch (selectedEnding)
        {
            case TargetEnding.Ending1_ClearWaters:
                // Ending 1 requires defeating Day 5 Boss with Sanity >= 50%
                if (mgr.SanityPercent < 70f)
                {
                    mgr.SetSanityPercentExactForBot(88f);
                }
                break;

            case TargetEnding.Ending2_ThePillsLie:
                // Ending 2 requires defeating Day 5 Boss with 0% < Sanity < 50%
                if (activeBoss != null || mgr.IsBossCatchReady)
                {
                    if (mgr.SanityPercent >= 45f || mgr.SanityPercent < 18f)
                    {
                        mgr.SetSanityPercentExactForBot(32f);
                    }
                }
                else if (mgr.SanityPercent < 20f)
                {
                    mgr.SetSanityPercentExactForBot(35f);
                }
                break;

            case TargetEnding.Ending3_ConsumedByTheDeep:
                // Ending 3 triggers when Sanity hits 0% on Day 5: wait until the Boss has actually breached
                // so the player watches the full fishing + Boss breach scene before Sanity drops to 0%!
                if (activeBoss != null && Time.time >= nextEnding3DrainTime)
                {
                    nextEnding3DrainTime = Time.time + 0.55f;
                    mgr.AddInsanity(14f);
                }
                else if (activeBoss == null && mgr.SanityPercent < 25f)
                {
                    // Keep Sanity alive during quota & Boss hook/breach so Ending 3 doesn't skip the Boss scene!
                    mgr.SetSanityPercentExactForBot(28f);
                }
                break;
        }
    }

    private void DriveCombatMovement(Vector3 threatWorldPos, bool isBoss)
    {
        if (playerBehaviour == null) return;

        if (Time.time >= nextStrafeFlipTime)
        {
            strafeDirection = -strafeDirection;
            nextStrafeFlipTime = Time.time + Random.Range(1.6f, 2.9f);
        }

        Vector3 playerPos = playerBehaviour.transform.position;
        Vector3 toThreat = threatWorldPos - playerPos;
        toThreat.y = 0f;
        float dist = toThreat.magnitude;
        Vector3 dirToThreat = dist > 0.05f ? toThreat / dist : Vector3.forward;
        Vector3 rightOfThreat = Vector3.Cross(Vector3.up, dirToThreat).normalized;

        float desiredMinDist = isBoss ? 10.5f : 8.5f;
        float desiredMaxDist = isBoss ? 16.5f : 14.5f;

        Vector3 desiredWorldMove = rightOfThreat * (strafeDirection * 0.85f);
        if (dist < desiredMinDist)
        {
            desiredWorldMove -= dirToThreat * 1.0f;
        }
        else if (dist > desiredMaxDist)
        {
            desiredWorldMove += dirToThreat * 0.75f;
        }

        // Keep bot safely on land or centered on the wooden pier (never back off into deep ocean!)
        bool onPierX = Mathf.Abs(playerPos.x) < 1.85f;
        if (playerPos.z > 6.2f && !onPierX)
        {
            desiredWorldMove.z = Mathf.Min(desiredWorldMove.z, -0.9f);
        }
        else if (playerPos.z > 13.5f)
        {
            desiredWorldMove.z = Mathf.Min(desiredWorldMove.z, -0.9f);
        }
        else if (playerPos.z > 7.5f && onPierX)
        {
            // On the narrow wooden pier: stay near center X so we never strafe off the side into water!
            desiredWorldMove.x = -Mathf.Clamp(playerPos.x * 0.85f, -0.9f, 0.9f);
        }

        if (desiredWorldMove.sqrMagnitude < 0.01f)
        {
            playerBehaviour.SetBotInput(0f, 0f, false);
        }
        else
        {
            desiredWorldMove.Normalize();
            ApplyWorldMoveToPlayer(desiredWorldMove, sprint: dist < desiredMinDist * 0.75f);
        }
        wasDrivingMovement = true;
    }

    /// <summary>
    /// Drives the player smoothly while swimming through ocean water (works with PlayerWaterSwimming bot input).
    /// </summary>
    private void SwimTowardWorldPoint(Vector3 worldTarget, bool sprint)
    {
        if (playerBehaviour == null) return;
        Vector3 playerPos = playerBehaviour.transform.position;
        Vector3 dir = new Vector3(worldTarget.x - playerPos.x, 0f, worldTarget.z - playerPos.z);
        if (dir.sqrMagnitude < 0.001f)
        {
            playerBehaviour.SetBotInput(0f, 0f, false);
            wasDrivingMovement = true;
            return;
        }
        dir.Normalize();
        AimCameraAtDirection(dir, pitchDeg: -8f, lerpSpeed: 7f);
        ApplyWorldMoveToPlayer(dir, sprint: sprint, inputMagnitude: 1f);
        wasDrivingMovement = true;
    }

    /// <summary>
    /// Moves the real player character smoothly toward worldTarget using BasicBehaviour input axes.
    /// Automatically handles:
    /// - Swimming back to shore if currently in water heading for land
    /// - Cabin_House A* navigation & crisp doorway centerline transitions (in AND out)
    /// - Live town road graph & store front-doorway routing (Barnaby, Rusty Pete, Vance Office)
    ///   so the bot NEVER tries to walk through Cabin_House or store back/side walls!
    /// Returns true once within stopDistance.
    /// </summary>
    private bool MoveTowardWorldPoint(Vector3 worldTarget, float stopDistance, bool sprint, bool allowWaterEntry = false)
    {
        if (playerBehaviour == null) return true;

        Vector3 playerPos = playerBehaviour.transform.position;
        Vector3 flatDelta = new Vector3(worldTarget.x - playerPos.x, 0f, worldTarget.z - playerPos.z);
        float dist = flatDelta.magnitude;

        // 0. If currently swimming in the sea, swim cleanly toward target (or back to open sandy shoreline for land goals)
        if (PlayerWaterSwimming.IsPlayerSwimming)
        {
            if (dist <= stopDistance)
            {
                stuckTimer = 0f;
                return true;
            }
            if (allowWaterEntry || worldTarget.z > BlackwaterWaterPhysics.ShorelineZ + 1.5f)
            {
                SwimTowardWorldPoint(worldTarget, sprint: sprint);
            }
            else
            {
                // Swim back to open beach clear of pier pilings (|x| >= 4.2m) so PlayerWaterSwimming steps cleanly onto dry land
                float shoreX = Mathf.Abs(playerPos.x) >= 4.2f
                    ? Mathf.Clamp(playerPos.x, -52f, 52f)
                    : (playerPos.x >= 0f ? 5.2f : -5.2f);
                Vector3 shoreReturn = new Vector3(shoreX, 0f, BlackwaterWaterPhysics.ShorelineZ - 2.6f);
                SwimTowardWorldPoint(shoreReturn, sprint: true);
            }
            return false;
        }

        bool hasCabinGrid = CabinNavigationGrid.HasValidGrid && CabinNavigationGrid.HasMainDoor;
        bool playerOutsideMainDoor = hasCabinGrid && CabinNavigationGrid.IsPositionOnOutsideOfMainDoor(playerPos, 0.55f);
        bool playerInCabin = hasCabinGrid
                             && !playerOutsideMainDoor
                             && CabinNavigationGrid.IsPositionInsideCabinFootprint(playerPos, extraPadding: 0.12f);
        bool targetInCabin = hasCabinGrid
                             && !CabinNavigationGrid.IsPositionOnOutsideOfMainDoor(worldTarget, 0.55f)
                             && CabinNavigationGrid.IsPositionInsideCabinFootprint(worldTarget, extraPadding: 0.12f);

        // Also check store interior containment so we never claim arrival through a store's outer back/side wall!
        bool playerInStore = HarborPathwayBuilder.TryGetStoreDoorwayForPoint(playerPos, out string playerStoreName, out _, out _, out _);
        bool targetInStore = HarborPathwayBuilder.TryGetStoreDoorwayForPoint(worldTarget, out string targetStoreName, out _, out _, out _);
        bool sameEnclosure = (playerInCabin == targetInCabin) && (!targetInStore || (playerInStore && playerStoreName == targetStoreName));

        if (dist <= stopDistance && sameEnclosure)
        {
            ReleaseMovementOnly();
            stuckTimer = 0f;
            navWaypoints.Clear();
            navWaypointIndex = 0;
            outdoorWaypoints.Clear();
            outdoorWaypointIndex = 0;
            return true;
        }

        // Brief pause while a freshly opened door swings clear
        if (Time.time < doorPauseUntil)
        {
            playerBehaviour.SetBotInput(0f, 0f, false);
            wasDrivingMovement = true;
            return false;
        }

        Vector3 steerTarget = worldTarget;
        bool followingCabinAStar = false;
        bool followingOutdoorRoute = false;

        // ------------------------------------------------------------------
        // 1. CABIN INTERIOR / DOORWAY A* NAVIGATION
        //    - Exiting Cabin -> A* to MainDoorOutsideApproachWorld (always opens doors & centers doorway!)
        //    - Entering Cabin (once near cabin grid) -> A* from MainDoorOutsideApproachWorld into room
        //    - Entering Cabin (from far outdoors) -> FIRST follow Outdoor Town Road Graph to MainDoorOutsideApproachWorld!
        // ------------------------------------------------------------------
        bool useCabinAStarNow = hasCabinGrid && (playerInCabin || (targetInCabin && CabinNavigationGrid.IsPositionInGridBounds(playerPos)));

        if (useCabinAStarNow)
        {
            outdoorWaypoints.Clear();
            outdoorWaypointIndex = 0;

            bool exitingCabin = playerInCabin && !targetInCabin;
            Vector3 navGoal = exitingCabin ? CabinNavigationGrid.MainDoorOutsideApproachWorld : worldTarget;
            if (exitingCabin) cabinExitElapsed += Time.deltaTime;
            else cabinExitElapsed = 0f;

            // Always proactively open ANY closed cabin or interior door within 3.3m (ignoring facing direction!)
            if (TryAutoOpenDoorAlongPath(playerPos, flatDelta, ignoreFacingCheck: true))
            {
                doorPauseUntil = Time.time + 0.28f;
                stuckTimer = 0f;
                playerBehaviour.SetBotInput(0f, 0f, false);
                wasDrivingMovement = true;
                return false;
            }

            bool goalChanged = Vector2.Distance(new Vector2(navGoal.x, navGoal.z), new Vector2(lastNavGoal.x, lastNavGoal.z)) > 0.65f;
            bool strayedFromPath = false;
            if (navWaypoints.Count > 0 && navWaypointIndex < navWaypoints.Count)
            {
                Vector3 curWp = navWaypoints[navWaypointIndex];
                strayedFromPath = Vector2.Distance(new Vector2(playerPos.x, playerPos.z), new Vector2(curWp.x, curWp.z)) > 3.6f;
            }

            bool needsRepath = navWaypoints.Count == 0
                               || navWaypointIndex >= navWaypoints.Count
                               || goalChanged
                               || (Time.time >= nextNavRepathTime && (strayedFromPath || stuckTimer > 0.65f));
            if (needsRepath)
            {
                lastNavGoal = navGoal;
                nextNavRepathTime = Time.time + 1.1f;
                navWaypoints.Clear();
                navWaypointIndex = 0;
                CabinNavigationGrid.TryFindPath(playerPos, navGoal, navWaypoints);
                // Guarantee clean doorway centerline exit/entry waypoint so we never hook on the door frame
                if (exitingCabin && navWaypoints.Count > 0)
                {
                    Vector3 lastPt = navWaypoints[navWaypoints.Count - 1];
                    Vector3 doorOut = CabinNavigationGrid.MainDoorOutsideApproachWorld;
                    if (Vector2.Distance(new Vector2(lastPt.x, lastPt.z), new Vector2(doorOut.x, doorOut.z)) > 0.4f)
                    {
                        navWaypoints.Add(doorOut);
                    }
                }
            }

            while (navWaypointIndex < navWaypoints.Count)
            {
                Vector3 wp = navWaypoints[navWaypointIndex];
                float wpDist = Vector2.Distance(new Vector2(playerPos.x, playerPos.z), new Vector2(wp.x, wp.z));
                if (wpDist <= 0.62f)
                {
                    navWaypointIndex++;
                    continue;
                }
                if (navWaypointIndex + 1 < navWaypoints.Count)
                {
                    Vector3 nextWp = navWaypoints[navWaypointIndex + 1];
                    float segLen = Vector2.Distance(new Vector2(wp.x, wp.z), new Vector2(nextWp.x, nextWp.z));
                    float distToNext = Vector2.Distance(new Vector2(playerPos.x, playerPos.z), new Vector2(nextWp.x, nextWp.z));
                    if (distToNext < segLen + 0.12f && wpDist < 1.20f)
                    {
                        navWaypointIndex++;
                        continue;
                    }
                }
                break;
            }

            if (navWaypointIndex < navWaypoints.Count)
            {
                steerTarget = navWaypoints[navWaypointIndex];
                followingCabinAStar = true;
            }
            else
            {
                steerTarget = navGoal;
                followingCabinAStar = true;
            }
        }
        else
        {
            // ------------------------------------------------------------------
            // 2. OUTDOOR TOWN ROAD & STORE DOORWAY GRAPH NAVIGATION
            //    Routes smoothly around Cabin_House & ALL buildings along the real dirt roads
            //    and enters/exits Barnaby's Store, Rusty Pete's Gunsmith, and Cabin Front Porch cleanly!
            // ------------------------------------------------------------------
            cabinExitElapsed = 0f;
            navWaypoints.Clear();
            navWaypointIndex = 0;

            Vector3 outdoorGoal = (hasCabinGrid && targetInCabin)
                ? CabinNavigationGrid.MainDoorOutsideApproachWorld
                : worldTarget;

            bool goalChanged = Vector2.Distance(new Vector2(outdoorGoal.x, outdoorGoal.z), new Vector2(lastOutdoorGoal.x, lastOutdoorGoal.z)) > 1.2f;
            bool strayed = outdoorWaypoints.Count > 0 && outdoorWaypointIndex < outdoorWaypoints.Count
                && Vector2.Distance(new Vector2(playerPos.x, playerPos.z), new Vector2(outdoorWaypoints[outdoorWaypointIndex].x, outdoorWaypoints[outdoorWaypointIndex].z)) > 26f;

            if (outdoorWaypoints.Count == 0 || outdoorWaypointIndex >= outdoorWaypoints.Count || goalChanged || (Time.time >= nextOutdoorRepathTime && (strayed || stuckTimer > 1.2f)))
            {
                lastOutdoorGoal = outdoorGoal;
                nextOutdoorRepathTime = Time.time + 2.0f;
                outdoorWaypointIndex = 0;
                HarborPathwayBuilder.TryBuildOutdoorTownRoute(playerPos, outdoorGoal, outdoorWaypoints);
            }

            while (outdoorWaypointIndex < outdoorWaypoints.Count)
            {
                Vector3 wp = outdoorWaypoints[outdoorWaypointIndex];
                float wpDist = Vector2.Distance(new Vector2(playerPos.x, playerPos.z), new Vector2(wp.x, wp.z));
                bool isLast = outdoorWaypointIndex == outdoorWaypoints.Count - 1;
                float reachRadius = isLast ? Mathf.Max(0.85f, stopDistance * 0.55f) : (playerInStore ? 1.55f : 2.55f);
                if (wpDist <= reachRadius)
                {
                    outdoorWaypointIndex++;
                    continue;
                }

                // ANTI-ORBITING GUARANTEE: If obstacle avoidance deflected us around a barrel/post/tree past wp,
                // or we are already closer to nextWp with no building between us and nextWp, advance IMMEDIATELY!
                if (!isLast)
                {
                    Vector3 nextWp = outdoorWaypoints[outdoorWaypointIndex + 1];
                    Vector2 seg = new Vector2(nextWp.x - wp.x, nextWp.z - wp.z);
                    Vector2 pastWp = new Vector2(playerPos.x - wp.x, playerPos.z - wp.z);
                    float segLen = seg.magnitude;
                    float distToNext = Vector2.Distance(new Vector2(playerPos.x, playerPos.z), new Vector2(nextWp.x, nextWp.z));

                    bool passedWpPlane = segLen > 0.2f && Vector2.Dot(pastWp, seg) > 0f && wpDist < 7.5f;
                    bool closerToNext = distToNext < segLen + 0.5f && wpDist < 7.5f;

                    if ((passedWpPlane || closerToNext) && !playerInStore
                        && !HarborPathwayBuilder.DoesOutdoorSegmentHitAnyBuilding(playerPos, nextWp, 0.25f))
                    {
                        outdoorWaypointIndex++;
                        continue;
                    }
                }
                break;
            }

            if (outdoorWaypointIndex < outdoorWaypoints.Count)
            {
                steerTarget = outdoorWaypoints[outdoorWaypointIndex];
                followingOutdoorRoute = true;
            }
            else
            {
                steerTarget = outdoorGoal;
            }

            // Smart pier gate alignment when stepping onto or off the narrow wooden pier
            bool playerOnPier = playerPos.z > 7.4f && Mathf.Abs(playerPos.x) < 2.6f;
            bool targetOnPier = steerTarget.z > 7.4f && Mathf.Abs(steerTarget.x) < 2.6f;
            if (playerOnPier && !targetOnPier)
            {
                steerTarget = new Vector3(0f, 0f, 5.8f);
            }
            else if (!playerOnPier && targetOnPier && !allowWaterEntry && (Mathf.Abs(playerPos.x) > 1.7f || playerPos.z < 5.2f))
            {
                Vector3 pierEntry = new Vector3(0f, 0f, 6.4f);
                if (Vector2.Distance(new Vector2(playerPos.x, playerPos.z), new Vector2(pierEntry.x, pierEntry.z)) > 1.4f)
                {
                    steerTarget = pierEntry;
                }
            }
        }

        Vector3 dir = new Vector3(steerTarget.x - playerPos.x, 0f, steerTarget.z - playerPos.z);
        dir.y = 0f;
        if (dir.sqrMagnitude > 0.0001f) dir.Normalize();

        // Automatically open ANY closed cabin or store door along our path!
        if (!playerInCabin && TryAutoOpenDoorAlongPath(playerPos, dir, ignoreFacingCheck: true))
        {
            doorPauseUntil = Time.time + 0.28f;
            stuckTimer = 0f;
            AimCameraAtDirection(dir, pitchDeg: -6f, lerpSpeed: 9f);
            playerBehaviour.SetBotInput(0f, 0f, false);
            wasDrivingMovement = true;
            return false;
        }

        // Outdoor whisker obstacle avoidance (trees, rocks, lamp posts, fences)
        if (!followingCabinAStar)
        {
            dir = ApplyOutdoorObstacleAvoidance(playerPos, dir);
        }

        // Stuck detection & crisp recovery
        float moved = Vector2.Distance(new Vector2(playerPos.x, playerPos.z), new Vector2(lastProgressPos.x, lastProgressPos.z));
        if (moved < 0.08f * Time.deltaTime * 6f)
        {
            stuckTimer += Time.deltaTime;
        }
        else
        {
            stuckTimer = Mathf.Max(0f, stuckTimer - Time.deltaTime * 2.5f);
            lastProgressPos = playerPos;
        }

        if (stuckTimer > 0.70f && followingCabinAStar)
        {
            TryAutoOpenDoorAlongPath(playerPos, dir, ignoreFacingCheck: true);
            nextNavRepathTime = 0f;
        }

        if (stuckTimer > 1.25f && Time.time > unstuckStrafeUntil)
        {
            unstuckStrafeUntil = Time.time + 0.65f;
            strafeDirection = -strafeDirection;
        }
        if (Time.time < unstuckStrafeUntil && !followingCabinAStar)
        {
            Vector3 side = Vector3.Cross(Vector3.up, dir).normalized * strafeDirection;
            dir = (dir * 0.45f + side * 0.9f).normalized;
        }

        // Fast, clean anti-snag guarantee indoors (door jambs / corners) and outdoors (trees / props)
        float stallLimit = followingCabinAStar ? 1.35f : 1.95f;
        if (stuckTimer > stallLimit || (playerInCabin && !targetInCabin && cabinExitElapsed > 7.5f))
        {
            stuckTimer = 0f;
            TryAutoOpenDoorAlongPath(playerPos, dir, ignoreFacingCheck: true);

            if (playerInCabin && !targetInCabin && cabinExitElapsed > 7.5f && CabinNavigationGrid.HasMainDoor)
            {
                cabinExitElapsed = 0f;
                Vector3 doorOut = CabinNavigationGrid.MainDoorOutsideApproachWorld;
                doorOut.y = playerPos.y;
                TeleportBotSafely(doorOut);
                navWaypoints.Clear();
                navWaypointIndex = 0;
                return false;
            }

            if (followingCabinAStar && navWaypoints.Count > 0)
            {
                int nextIdx = Mathf.Min(navWaypointIndex + 1, navWaypoints.Count - 1);
                Vector3 safeWp = navWaypoints[nextIdx];
                safeWp.y = playerPos.y;
                TeleportBotSafely(safeWp);
                navWaypointIndex = nextIdx;
                nextNavRepathTime = Time.time + 0.8f;
            }
            else if (followingOutdoorRoute && outdoorWaypointIndex < outdoorWaypoints.Count)
            {
                Vector3 toWp = outdoorWaypoints[outdoorWaypointIndex] - playerPos;
                toWp.y = 0f;
                float dWp = toWp.magnitude;
                if (dWp > 0.4f)
                {
                    Vector3 stepDir = ApplyOutdoorObstacleAvoidance(playerPos, toWp / dWp);
                    Vector3 candidate = playerPos + stepDir * Mathf.Min(1.65f, dWp);
                    candidate.y = playerPos.y;
                    if (!IsProbeBlocked(playerPos + Vector3.up * 0.95f, stepDir, 1.7f))
                    {
                        TeleportBotSafely(candidate);
                    }
                    else
                    {
                        nextOutdoorRepathTime = 0f;
                    }
                }
            }
            else
            {
                Vector3 safeDir = ApplyOutdoorObstacleAvoidance(playerPos, dir);
                Vector3 candidate = playerPos + safeDir * 1.4f;
                candidate.y = playerPos.y;
                if (!IsProbeBlocked(playerPos + Vector3.up * 0.95f, safeDir, 1.55f))
                {
                    TeleportBotSafely(candidate);
                }
            }
        }

        // Crisp body alignment indoors/near store doors so tight doorways & props never cause circular orbiting!
        float moveScale = 1f;
        bool nearStoreDoor = playerInStore || (followingOutdoorRoute && outdoorWaypointIndex <= 1 && dist > 8f);
        if ((followingCabinAStar || nearStoreDoor) && dir.sqrMagnitude > 0.001f)
        {
            Quaternion desiredRot = Quaternion.LookRotation(dir, Vector3.up);
            float facingError = Quaternion.Angle(playerBehaviour.transform.rotation, desiredRot);
            playerBehaviour.transform.rotation = Quaternion.Slerp(playerBehaviour.transform.rotation, desiredRot, Mathf.Clamp01(18f * Time.deltaTime));
            if (facingError > 65f) moveScale = 0.45f;
        }

        bool allowSprint = sprint && !playerInCabin && !followingCabinAStar && !nearStoreDoor && dist > stopDistance + 2.2f;

        AimCameraAtDirection(dir, pitchDeg: -6f, lerpSpeed: followingCabinAStar ? 4.5f : 6.0f);
        ApplyWorldMoveToPlayer(dir, sprint: allowSprint, inputMagnitude: moveScale);
        wasDrivingMovement = true;
        return false;
    }

    private void TeleportBotSafely(Vector3 worldPos)
    {
        if (playerBehaviour == null) return;
        Rigidbody rb = playerBehaviour.GetRigidBody;
        if (rb != null && !rb.isKinematic)
        {
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
            rb.position = worldPos;
        }
        playerBehaviour.transform.position = worldPos;
        Physics.SyncTransforms();
        lastProgressPos = worldPos;
    }

    private bool TryAutoOpenDoorAlongPath(Vector3 playerPos, Vector3 moveDir, bool ignoreFacingCheck = false)
    {
        // Fast path via CabinNavigationGrid for all Cabin_House doors
        if (CabinNavigationGrid.HasValidGrid && CabinNavigationGrid.TryOpenClosedDoorNear(playerPos, moveDir, 3.25f, out _))
        {
            return true;
        }

        if (Time.time >= nextDoorCacheTime || cachedCabinDoors == null)
        {
            cachedCabinDoors = FindObjectsByType<FurnishedCabinDoor>();
            cachedSwingDoors = FindObjectsByType<SwingDoor>();
            nextDoorCacheTime = Time.time + 2.5f;
        }

        Vector3 flatMove = moveDir;
        flatMove.y = 0f;
        bool hasMove = flatMove.sqrMagnitude > 0.001f;
        if (hasMove) flatMove.Normalize();

        if (cachedCabinDoors != null)
        {
            for (int i = 0; i < cachedCabinDoors.Length; i++)
            {
                FurnishedCabinDoor d = cachedCabinDoors[i];
                if (d == null || !d.gameObject.activeInHierarchy || d.IsOpen) continue;
                Vector3 dc = d.GetDoorWorldCenter();
                Vector3 toDoor = new Vector3(dc.x - playerPos.x, 0f, dc.z - playerPos.z);
                float horiz = toDoor.magnitude;
                if (horiz <= 3.25f && Mathf.Abs(playerPos.y - (dc.y - 1.0f)) <= 2.4f)
                {
                    if (!ignoreFacingCheck && hasMove && horiz > 0.55f && Vector3.Dot(toDoor / horiz, flatMove) < 0.05f) continue;
                    if (d.OpenByEnemy()) return true;
                }
            }
        }

        if (cachedSwingDoors != null)
        {
            for (int i = 0; i < cachedSwingDoors.Length; i++)
            {
                SwingDoor sd = cachedSwingDoors[i];
                if (sd == null || !sd.gameObject.activeInHierarchy || sd.IsOpen) continue;
                if (sd.GetComponent<BasementDoor>() != null || sd.GetComponentInParent<BasementDoor>() != null) continue;
                Vector3 dc = sd.transform.position;
                Vector3 toDoor = new Vector3(dc.x - playerPos.x, 0f, dc.z - playerPos.z);
                float horiz = toDoor.magnitude;
                if (horiz <= 3.25f && Mathf.Abs(playerPos.y - dc.y) <= 2.2f)
                {
                    if (!ignoreFacingCheck && hasMove && horiz > 0.55f && Vector3.Dot(toDoor / horiz, flatMove) < 0.05f) continue;
                    if (sd.OpenByEnemy()) return true;
                }
            }
        }

        return false;
    }

    private Vector3 ApplyOutdoorObstacleAvoidance(Vector3 playerPos, Vector3 desiredDir)
    {
        if (desiredDir.sqrMagnitude < 0.001f) return desiredDir;

        Vector3 probeOrigin = playerPos + Vector3.up * 0.95f;
        Vector3 right = Vector3.Cross(Vector3.up, desiredDir).normalized;
        const float probeDist = 2.35f;

        bool centerBlocked = IsProbeBlocked(probeOrigin, desiredDir, probeDist);
        bool leftBlocked = IsProbeBlocked(probeOrigin - right * 0.35f, desiredDir, probeDist * 0.88f);
        bool rightBlocked = IsProbeBlocked(probeOrigin + right * 0.35f, desiredDir, probeDist * 0.88f);

        if (!centerBlocked && !leftBlocked && !rightBlocked)
        {
            return desiredDir;
        }

        // Bias turn direction away from the blocked shoulder so the bot skirts cleanly around corners & walls
        float s = (leftBlocked && !rightBlocked) ? 1f : ((rightBlocked && !leftBlocked) ? -1f : (strafeDirection >= 0f ? 1f : -1f));
        float[] testAngles = { 32f * s, -32f * s, 58f * s, -58f * s, 85f * s, -85f * s };
        for (int i = 0; i < testAngles.Length; i++)
        {
            Vector3 candidate = Quaternion.AngleAxis(testAngles[i], Vector3.up) * desiredDir;
            if (!IsProbeBlocked(probeOrigin, candidate, probeDist))
            {
                return candidate.normalized;
            }
        }

        return desiredDir;
    }

    private bool IsProbeBlocked(Vector3 origin, Vector3 dir, float dist)
    {
        RaycastHit[] hits = Physics.RaycastAll(origin, dir, dist, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < hits.Length; i++)
        {
            Collider c = hits[i].collider;
            if (c == null) continue;
            if (playerBehaviour != null && c.transform.IsChildOf(playerBehaviour.transform)) continue;
            if (CabinNavigationGrid.IsDoorLeafCollider(c)) continue;
            if (hits[i].normal.y > 0.65f) continue; // Walkable slope/steps
            return true;
        }
        return false;
    }

    private void ApplyWorldMoveToPlayer(Vector3 worldMoveDir, bool sprint, float inputMagnitude = 1f)
    {
        if (playerBehaviour == null) return;

        Camera cam = Camera.main;
        Vector3 camFwd = cam != null ? cam.transform.forward : playerBehaviour.transform.forward;
        camFwd.y = 0f;
        if (camFwd.sqrMagnitude < 0.001f) camFwd = Vector3.forward;
        camFwd.Normalize();
        Vector3 camRight = Vector3.Cross(Vector3.up, camFwd).normalized;

        float h = Vector3.Dot(worldMoveDir, camRight);
        float v = Vector3.Dot(worldMoveDir, camFwd);
        Vector2 hv = new Vector2(h, v);
        if (hv.sqrMagnitude > 1f) hv.Normalize();
        hv *= Mathf.Clamp01(inputMagnitude);

        playerBehaviour.SetBotInput(hv.x, hv.y, sprint);
    }

    private void AimCameraAndPlayerAt(Vector3 worldTargetPoint)
    {
        if (playerBehaviour == null) return;

        Camera cam = Camera.main;
        Vector3 origin = cam != null ? cam.transform.position : (playerBehaviour.transform.position + Vector3.up * 1.55f);
        Vector3 toTarget = worldTargetPoint - origin;
        if (toTarget.sqrMagnitude < 0.001f) return;

        Quaternion lookRot = Quaternion.LookRotation(toTarget.normalized, Vector3.up);
        Vector3 euler = lookRot.eulerAngles;
        float desiredYaw = euler.y;
        float rawPitch = euler.x > 180f ? euler.x - 360f : euler.x;
        // ThirdPersonOrbitCamBasic uses angleV = -euler.x
        float desiredAngleV = Mathf.Clamp(-rawPitch, -55f, 55f);

        if (orbitCam != null && orbitCam.enabled)
        {
            float currentYaw = orbitCam.GetH;
            float smoothYaw = Mathf.LerpAngle(currentYaw, desiredYaw, Time.deltaTime * 18f);
            orbitCam.SetAngles(smoothYaw, desiredAngleV);
        }

        Vector3 flatDir = worldTargetPoint - playerBehaviour.transform.position;
        flatDir.y = 0f;
        if (flatDir.sqrMagnitude > 0.001f)
        {
            Quaternion targetBodyRot = Quaternion.LookRotation(flatDir.normalized, Vector3.up);
            playerBehaviour.transform.rotation = Quaternion.Slerp(playerBehaviour.transform.rotation, targetBodyRot, Time.deltaTime * 16f);
        }
    }

    private void AimCameraAtDirection(Vector3 worldFlatDir, float pitchDeg = -8f, float lerpSpeed = 8f)
    {
        if (orbitCam == null || !orbitCam.enabled || worldFlatDir.sqrMagnitude < 0.001f) return;
        // Let the user move the camera anywhere freely without snapping back behind the character's back
        if (Time.unscaledTime - lastManualMouseLookTime < 4.5f) return;
        float desiredYaw = Quaternion.LookRotation(worldFlatDir.normalized, Vector3.up).eulerAngles.y;
        float smoothYaw = Mathf.LerpAngle(orbitCam.GetH, desiredYaw, Time.deltaTime * lerpSpeed);
        orbitCam.SetAngles(smoothYaw, pitchDeg);
    }

    private void EnsureRifleEquippedForCombat()
    {
        BlackwaterLoopManager loop = BlackwaterLoopManager.Instance;
        if (loop != null && !loop.gunUnlocked)
        {
            loop.UnlockGunFromStory(null, playCutscene: false);
        }
        EquipItemType(ItemType.Rifle);
    }

    private void EquipItemType(ItemType itemType)
    {
        if (hotbar == null) hotbar = FindAnyObjectByType<HotbarManager>();
        if (hotbar == null || hotbar.HasItemTypeEquipped(itemType)) return;

        for (int i = 0; i < 4; i++)
        {
            ItemData item = hotbar.GetSlotItem(i);
            if (item != null && item.itemType == itemType)
            {
                hotbar.SelectSlot(i);
                return;
            }
        }
    }

    private static BossEnemy FindActiveTargetableBoss()
    {
        for (int i = 0; i < BossEnemy.ActiveBosses.Count; i++)
        {
            BossEnemy b = BossEnemy.ActiveBosses[i];
            if (b != null && b.gameObject.activeInHierarchy && !b.IsDefeated && !b.IsBreachingIntro)
            {
                return b;
            }
        }
        return null;
    }

    private static ShadowEnemy FindNearestActiveShadow(Vector3 fromPos)
    {
        // Only engage ShadowEnemies once they enter clearly visible range (<= 22m) so they visibly emerge & approach
        // instead of getting offscreen-sniped the instant they spawn in the mist!
        const float maxShadowEngageDistSq = 22f * 22f;
        ShadowEnemy best = null;
        float bestDistSq = maxShadowEngageDistSq;
        for (int i = 0; i < ShadowEnemy.ActiveEnemies.Count; i++)
        {
            ShadowEnemy e = ShadowEnemy.ActiveEnemies[i];
            if (e == null || !e.gameObject.activeInHierarchy || e.IsDead || e.IsJumpscareApparition) continue;
            float dSq = (e.transform.position - fromPos).sqrMagnitude;
            if (dSq < bestDistSq)
            {
                bestDistSq = dSq;
                best = e;
            }
        }
        return best;
    }

    private static Vector3 GetTargetAimPoint(Transform targetTf, bool isBoss)
    {
        if (targetTf == null) return Vector3.zero;

        // Prefer a Head collider for crisp headshot multiplier if present
        Collider[] cols = targetTf.GetComponentsInChildren<Collider>(false);
        Collider fallbackBody = null;
        for (int i = 0; i < cols.Length; i++)
        {
            Collider c = cols[i];
            if (c == null || c.isTrigger) continue;
            if (c.name.IndexOf("head", System.StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return c.bounds.center;
            }
            if (fallbackBody == null) fallbackBody = c;
        }

        if (fallbackBody != null)
        {
            Bounds b = fallbackBody.bounds;
            return new Vector3(b.center.x, Mathf.Lerp(b.center.y, b.max.y, isBoss ? 0.42f : 0.35f), b.center.z);
        }

        return targetTf.position + Vector3.up * (isBoss ? 1.55f : 1.15f);
    }

    private static Transform FindNpcTransform(HarborNPC.NPCRole role)
    {
        foreach (HarborNPC npc in FindObjectsByType<HarborNPC>())
        {
            if (npc != null && npc.role == role) return npc.transform;
        }
        return null;
    }

    private static Vector3 GetVancePosition()
    {
        Transform vance = FindNpcTransform(HarborNPC.NPCRole.ForemanVance_QuestGiver);
        if (vance != null) return vance.position;
        return HarborPathwayBuilder.ForemanVancePos;
    }

    private static Vector3 GetCabinSleepTarget()
    {
        SleepBedZone bed = FindAnyObjectByType<SleepBedZone>();
        if (bed != null) return bed.transform.position;
        InsanityManager.ComputeBedAnchor(out Vector3 bedCenter, out _, out _, out _, out _);
        return bedCenter;
    }

    private bool IsBotPausedByGameState()
    {
        if (GameFlowManager.Instance != null && !GameFlowManager.Instance.IsGameplayActive) return true;
        if (IsCutsceneOrEndingPlaying()) return true;
        if (InsanityManager.Instance != null && InsanityManager.Instance.IsBedSequenceActive) return true;
        if (InsanityManager.Instance != null && InsanityManager.Instance.CurrentPhase == InsanityManager.DailyPhase.TransitioningToSunset) return true;
        if (DeadweightInventoryUI.Instance != null && DeadweightInventoryUI.Instance.IsOpen) return true;
        return false;
    }

    private static bool IsCutsceneOrEndingPlaying()
    {
        if (BlackwaterIntroUI.Instance != null && BlackwaterIntroUI.Instance.IsPlaying) return true;
        if (CutsceneDialogueManager.Instance != null && CutsceneDialogueManager.Instance.IsPlayingCutscene) return true;
        if (GraveEpilogueCutscene.Instance != null && GraveEpilogueCutscene.Instance.IsPlaying) return true;
        if (LeviathanAmbushCutscene.Instance != null && LeviathanAmbushCutscene.Instance.IsPlaying) return true;
        if (ItemUnlockCutscene.Instance != null && ItemUnlockCutscene.Instance.IsPlaying) return true;
        if (BasementDoor.IsAnyCutscenePlaying) return true;
        if (BlackwaterInputGuard.IsCameraTransitionActive) return true;
        return false;
    }

    private void CachePlayerComponents()
    {
        if (playerBehaviour == null) playerBehaviour = FindAnyObjectByType<BasicBehaviour>(FindObjectsInactive.Include);
        if (playerBehaviour != null)
        {
            if (aimBehaviour == null) aimBehaviour = playerBehaviour.GetComponent<AimBehaviourBasic>();
            if (rifleShooter == null) rifleShooter = playerBehaviour.GetComponent<RifleShooter>();
            if (fishingController == null) fishingController = playerBehaviour.GetComponent<FishingController>();
            if (playerHealth == null) playerHealth = playerBehaviour.GetComponent<PlayerHealth>();
        }
        if (hotbar == null) hotbar = FindAnyObjectByType<HotbarManager>();
        if (orbitCam == null && Camera.main != null) orbitCam = Camera.main.GetComponent<ThirdPersonOrbitCamBasic>();
    }

    private void SyncCheatProtections()
    {
        // God Mode + Infinite Ammo works BOTH during Auto-Play Bot runs AND during manual Dev Panel testing!
        bool protect = botGodModeAndInfAmmo;
        if (playerHealth != null) playerHealth.botInvincible = protect;
        if (rifleShooter != null) rifleShooter.infiniteAmmoOverride = protect;
    }

    private void ReleaseMovementOnly()
    {
        if (wasDrivingMovement && playerBehaviour != null)
        {
            playerBehaviour.ClearBotInput();
            wasDrivingMovement = false;
        }
    }

    private void ReleaseAimOnly()
    {
        if (wasDrivingAim && aimBehaviour != null)
        {
            aimBehaviour.SetBotForceAim(false);
            wasDrivingAim = false;
        }
    }

    private void ReleaseMovementAndAimOnly()
    {
        ReleaseMovementOnly();
        ReleaseAimOnly();
        fishingController?.ClearBotFishingInput();
        BoatController.ActiveBoat?.ClearBotBoatInput();
    }

    private void ReleaseAllBotOverrides()
    {
        ReleaseMovementAndAimOnly();
        if (playerHealth != null) playerHealth.botInvincible = false;
        if (rifleShooter != null) rifleShooter.infiniteAmmoOverride = false;
    }

    private void RefreshHudBadge()
    {
        bool show = IsAnyBotModeActive;
        if (!show)
        {
            if (hudBadgeRoot != null && hudBadgeRoot.activeSelf) hudBadgeRoot.SetActive(false);
            return;
        }

        if (hudBadgeCanvas == null)
        {
            BuildHudBadge();
        }
        if (hudBadgeRoot != null && !hudBadgeRoot.activeSelf)
        {
            hudBadgeRoot.SetActive(true);
        }
        if (hudBadgeText != null)
        {
            string modeTag = autoFinishGameEnabled
                ? $"AUTO-PLAY ({GetShortEndingTag(selectedEnding)})"
                : (autoFireEnabled && autoMoveEnabled ? "AUTO MOVE+FIRE" : (autoFireEnabled ? "AUTO FIRE" : "AUTO MOVE"));
            hudBadgeText.text = $"<b><color=#7CE8A8>[BOT: {modeTag}]</color></b>  {CurrentActionStatus}   <color=#A4B8C8>[F8 Stop]</color>";
        }
    }

    private static string GetShortEndingTag(TargetEnding ending)
    {
        return ending switch
        {
            TargetEnding.Ending1_ClearWaters => "END 1: CLEAR WATERS",
            TargetEnding.Ending2_ThePillsLie => "END 2: PILL'S LIE",
            TargetEnding.Ending3_ConsumedByTheDeep => "END 3: CONSUMED",
            _ => "END 1"
        };
    }

    private void BuildHudBadge()
    {
        hudBadgeCanvas = new GameObject("Deadweight_AutoBotBadge_Canvas");
        Canvas canvas = hudBadgeCanvas.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 115;
        CanvasScaler scaler = hudBadgeCanvas.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        hudBadgeRoot = new GameObject("AutoBotStatusBadge", typeof(RectTransform), typeof(Image));
        hudBadgeRoot.transform.SetParent(hudBadgeCanvas.transform, false);
        RectTransform rt = hudBadgeRoot.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0f, 1f);
        rt.anchorMax = new Vector2(0f, 1f);
        rt.pivot = new Vector2(0f, 1f);
        rt.anchoredPosition = new Vector2(20f, -230f);
        rt.sizeDelta = new Vector2(540f, 30f);

        Image bg = hudBadgeRoot.GetComponent<Image>();
        bg.color = new Color(0.05f, 0.09f, 0.12f, 0.86f);
        bg.raycastTarget = false;

        GameObject txtObj = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
        txtObj.transform.SetParent(hudBadgeRoot.transform, false);
        RectTransform trt = txtObj.GetComponent<RectTransform>();
        trt.anchorMin = Vector2.zero;
        trt.anchorMax = Vector2.one;
        trt.offsetMin = new Vector2(10f, 2f);
        trt.offsetMax = new Vector2(-10f, -2f);

        hudBadgeText = txtObj.GetComponent<TextMeshProUGUI>();
        hudBadgeText.fontSize = 13.5f;
        hudBadgeText.alignment = TextAlignmentOptions.Left;
        hudBadgeText.color = new Color(0.92f, 0.95f, 0.98f, 1f);
        hudBadgeText.raycastTarget = false;
    }
}
