using System.Collections.Generic;
using UnityEngine;

[RequireComponent(typeof(Collider))]
public class HarborNPC : MonoBehaviour
{
    public enum NPCRole
    {
        Barnaby_Shopkeeper,
        RustyPete_Gunsmith,
        SisterMara_Lighthouse,
        BoyOnPier,
        ForemanVance_QuestGiver
    }

    private static int nearbyShopNpcCount;
    public static bool IsPlayerNearShopNpc => nearbyShopNpcCount > 0;

    public NPCRole role = NPCRole.Barnaby_Shopkeeper;
    private readonly HashSet<Collider> playerColliders = new HashSet<Collider>();
    private Outline interactOutline;
    private NpcOverheadInteractBadge overheadBadge;
    private bool PlayerInRange => playerColliders.Count > 0;
    private bool IsShopNpc => role == NPCRole.Barnaby_Shopkeeper || role == NPCRole.RustyPete_Gunsmith;

    void Awake()
    {
        BlackwaterNpcFactory.EnsureNpcModelScaleAndOrientation(transform, role);
        BlackwaterNpcFactory.EnsureSolidBodyColliderOnNpc(transform, role);
        BlackwaterNpcFactory.AdaptNpcForInteriorStore(this);
        Transform legacyNameplate = transform.Find("Nameplate");
        if (legacyNameplate != null) legacyNameplate.gameObject.SetActive(false);

        interactOutline = GetComponent<Outline>();
        if (interactOutline == null) interactOutline = gameObject.AddComponent<Outline>();
        interactOutline.OutlineColor = new Color(1.0f, 0.90f, 0.42f, 0.32f);
        interactOutline.RefreshRenderers();
        interactOutline.ShowOutline(false);

        overheadBadge = NpcOverheadInteractBadge.AttachToNpc(transform, role);
    }

    System.Collections.IEnumerator Start()
    {
        BlackwaterNpcFactory.EnsureNpcModelScaleAndOrientation(transform, role);
        BlackwaterNpcFactory.GroundSnapNpcToSurface(transform);
        yield return null;
        BlackwaterNpcFactory.EnsureNpcModelScaleAndOrientation(transform, role);
        BlackwaterNpcFactory.GroundSnapNpcToSurface(transform);
        if (interactOutline != null) interactOutline.RefreshRenderers();
    }

    void Reset()
    {
        Collider col = GetComponent<Collider>();
        if (col != null) col.isTrigger = true;
    }

    void Update()
    {
        bool aboardBoat = BoatController.ActiveBoat != null && BoatController.ActiveBoat.IsPlayerAboard;
        bool canInteract = PlayerInRange && !BlackwaterInputGuard.IsUiBlockingGameplay && !aboardBoat;
        if (interactOutline != null && interactOutline.enabled != canInteract)
        {
            interactOutline.ShowOutline(canInteract);
        }
        if (overheadBadge != null)
        {
            overheadBadge.SetInInteractRange(canInteract);
        }
        if (!canInteract) return;

        InsanityManager mgr = InsanityManager.Instance;
        BlackwaterLoopManager loop = BlackwaterLoopManager.Instance;
        int day = mgr != null ? mgr.currentDay : (loop != null ? loop.currentDay : 1);

        string prompt = role switch
        {
            NPCRole.ForemanVance_QuestGiver => GetForemanPrompt(mgr, day),
            NPCRole.Barnaby_Shopkeeper => day < 3
                ? "Barnaby (Shopkeeper): [E] Sell Fish & Harbor Gear"
                : (loop != null && !loop.pillsUnlocked
                    ? "Barnaby (Shopkeeper): [E] Unlock Sanity Pills & Shop (Day 3)"
                    : "Barnaby (Shopkeeper): [E] Sell Fish, Buy Pills & Perks"),
            NPCRole.RustyPete_Gunsmith => day < 3
                ? "Rusty Pete (Gunsmith): [E] Talk"
                : (loop != null && !loop.gunUnlocked
                    ? "Rusty Pete (Gunsmith): [E] Claim Hunting Rifle (Day 3 Unlock)"
                    : "Rusty Pete (Gunsmith): [E] Upgrade Gun (Damage / Reload / Clip)"),
            NPCRole.SisterMara_Lighthouse => day < 3
                ? "Sister Mara (Lighthouse): [E] Talk  |  [B] Daily Sanity Blessing"
                : (loop != null && !loop.spotlightUnlocked
                    ? "Sister Mara (Lighthouse): [E] Unlock Boat Spotlight (Cuts Fog, Sanity Drain & Slows Shadows)  |  [B] Daily Sanity Blessing"
                    : (loop != null && loop.boatSpotlightLevel >= 2
                        ? "Sister Mara (Lighthouse): [E] Talk (Boat Spotlight MAX Lv.2)  |  [B] Daily Sanity Blessing"
                        : "Sister Mara (Lighthouse): [E] Upgrade Boat Spotlight ($160 — Cuts Fog -44%, Sanity Drain -30%, Slows Shadows)  |  [B] Daily Sanity Blessing")),
            NPCRole.BoyOnPier => "Boy on the Pier: [E] Talk",
            _ => "[E] Talk"
        };
        DeadweightHUD.Instance?.ShowPrompt(prompt);

        if (Input.GetKeyDown(KeyCode.E) && BlackwaterInputGuard.TryConsumeInteract())
        {
            DeadweightHUD.Instance?.HidePrompt();
            InteractPrimary();
        }
        else if (role == NPCRole.SisterMara_Lighthouse && Input.GetKeyDown(KeyCode.B))
        {
            DeadweightHUD.Instance?.HidePrompt();
            BlackwaterLoopManager.Instance?.TrySisterMaraBlessing();
        }
    }

    private static string GetForemanPrompt(InsanityManager mgr, int day)
    {
        if (mgr == null) return "Foreman Vance (Harbor Master): [E] Talk";

        // Post-boss truth revealed -> never show stale Day 5 quota prompts!
        if (mgr.IsPeaceRestored || mgr.IsBossDefeated)
        {
            return "Foreman Vance: [E] Talk (Return to your cabin basement)";
        }

        if (mgr.IsLastDay && mgr.IsBossActive)
        {
            return "Foreman Vance: [E] Talk (Face what rose from the deep!)";
        }

        if (mgr.IsLastDay && (mgr.IsBossCatchReady || mgr.CatchesToday >= mgr.TargetCatchesToday))
        {
            return "Foreman Vance: [E] Talk (Cast your line into the black water)";
        }

        switch (mgr.CurrentPhase)
        {
            case InsanityManager.DailyPhase.Morning_FreeRoam:
                return $"Foreman Vance (Quest Giver): [E] Start Day {day} Shift (Quota: {mgr.TargetCatchesToday} Fish — Transitions to Sunset)";
            case InsanityManager.DailyPhase.Sunset_QuestActive:
                if (mgr.CanTurnInQuest)
                    return $"Foreman Vance (Quest Giver): [E] Turn In Day {day} Catch & Finish Shift";
                return $"Foreman Vance: [E] Check Day {day} Quota ({mgr.CatchesToday}/{mgr.TargetCatchesToday} Fish)";
            case InsanityManager.DailyPhase.Night_TurnInRequired:
                return $"Foreman Vance (Quest Giver): [E] Turn In Day {day} Job & Collect Pay";
            case InsanityManager.DailyPhase.Night_ReadyToSleep:
                return "Foreman Vance: [E] Talk (Job complete — head to your cabin bed to rest)";
            default:
                return "Foreman Vance: [E] Talk";
        }
    }

    private void InteractPrimary()
    {
        InsanityManager mgr = InsanityManager.Instance;
        BlackwaterLoopManager loop = BlackwaterLoopManager.Instance;
        int day = mgr != null ? mgr.currentDay : (loop != null ? loop.currentDay : 1);
        float sanity = mgr != null ? mgr.SanityPercent : (loop != null ? loop.sanity : 100f);

        switch (role)
        {
            case NPCRole.ForemanVance_QuestGiver:
                InteractForemanVance(mgr, loop, day);
                break;

            case NPCRole.Barnaby_Shopkeeper:
                if (day >= 3 && loop != null && !loop.pillsUnlocked)
                {
                    loop.UnlockPillsFromStory(transform, playCutscene: true, onComplete: () =>
                    {
                        DeadweightInventoryUI.Instance?.Open(startOnShopPage: true, isBarnabyShop: true);
                    });
                }
                else
                {
                    ShowBarnabyDialogue(day);
                    DeadweightInventoryUI.Instance?.Open(startOnShopPage: false, isBarnabyShop: true);
                }
                break;

            case NPCRole.RustyPete_Gunsmith:
                if (day >= 3 && loop != null && !loop.gunUnlocked)
                {
                    loop.UnlockGunFromStory(transform, playCutscene: true);
                }
                else
                {
                    ShowRustyPeteDialogue(day);
                    if (day >= 3)
                    {
                        DeadweightInventoryUI.Instance?.Open(startOnShopPage: true, isBarnabyShop: false);
                    }
                }
                break;

            case NPCRole.SisterMara_Lighthouse:
                if (day >= 3 && loop != null && !loop.spotlightUnlocked)
                {
                    loop.UnlockSpotlightFromStory(transform, playCutscene: true);
                }
                else
                {
                    ShowSisterMaraDialogue(day);
                    if (day >= 3 && loop != null && loop.UpgradeSpotlight())
                    {
                        if (BoatController.ActiveBoat != null)
                        {
                            BoatController.ActiveBoat.RefreshSpotlightVisuals();
                        }
                    }
                }
                break;

            case NPCRole.BoyOnPier:
                ShowBoyOnPierDialogue(day, sanity, loop != null && loop.JumpscaredToday);
                break;
        }
    }

    private static void InteractForemanVance(InsanityManager mgr, BlackwaterLoopManager loop, int day)
    {
        if (mgr == null) return;

        // Post-boss revelation: Foreman Vance directs the player home to the Cabin Basement (never asks for fish!)
        if (mgr.IsPeaceRestored || mgr.IsBossDefeated)
        {
            DeadweightHUD.Instance?.ShowNotification(
                "Foreman Vance: \"The fog finally lifted... Go home to your cabin basement, friend. Face what you locked away.\"",
                5.5f);
            return;
        }

        if (mgr.IsLastDay && mgr.IsBossActive)
        {
            DeadweightHUD.Instance?.ShowNotification(
                "Foreman Vance: \"Don't turn back now—face what rose from the black water!\"",
                4.2f);
            return;
        }

        if (mgr.CurrentPhase == InsanityManager.DailyPhase.Morning_FreeRoam)
        {
            // Story check on Day 3+: Remind player to claim Rusty Pete's gun before heading out into monster waters!
            if (day >= 3 && loop != null && !loop.gunUnlocked)
            {
                DeadweightHUD.Instance?.ShowNotification(
                    "Foreman Vance: \"Hold on — stop by Rusty Pete's Gunsmith shop and grab the rifle he left for you before you step aboard! Things wake up at sunset now.\"",
                    day == 3 ? 8.5f : 6.2f);
                return;
            }

            string startLine = day switch
            {
                1 => "Foreman Vance: \"Done walking the dock? Sun's starting to dip—best time to cast a line and clear your head. Today's quota is 5 fish. Hop in the boat, I'll cast off the ropes.\"",
                2 => "Foreman Vance: \"Hope you stocked up while the sun was high. Fog's rolling in for sunset, and the buyers want 8 fish tonight. Ready to head out?\"",
                3 => "Foreman Vance: \"Keep that rifle from Rusty Pete close before you step aboard—things wake up at sunset now. Get me 10 fish and make it back in one piece.\"",
                4 => "Foreman Vance: \"You've got that hollow look in your eyes already. Folks are whispering about your basement—just keep your head straight. I need 12 fish before pitch-black.\"",
                _ => "Foreman Vance: \"This is it. Final sunset. Catch 10 fish, face whatever's waiting for you out in the deep, and maybe you'll finally get some peace.\""
            };
            DeadweightHUD.Instance?.ShowNotification(startLine, day == 3 ? 9.0f : 6.2f);
            mgr.BeginDailyQuestWithSunsetTransition();
            return;
        }

        if (mgr.CanTurnInQuest)
        {
            bool zeroSanityFallback = (loop != null && loop.JumpscaredToday) || mgr.SanityPercent <= 0.5f;
            int wage = mgr.TurnInDailyQuest();
            string payBreakdown = mgr.LastShiftBonus > 0
                ? $"<color=#8BE0A2>+${wage} Shift Pay</color> (${mgr.LastShiftBaseWage} base + ${mgr.LastShiftBonus} full-quota bonus)"
                : $"<color=#8BE0A2>+${wage} Hazard Pay</color>";
            string turnInLine;
            if (zeroSanityFallback)
            {
                turnInLine = day switch
                {
                    1 => $"Foreman Vance: \"You're already losing your nerve on Day 1? Pull yourself together, get some rest, and try again tomorrow.\" ({payBreakdown})",
                    2 => $"Foreman Vance: \"Look at you, pale as a ghost. Whatever you think you saw out in that fog, leave it out there. Patch up and rest.\" ({payBreakdown})",
                    3 => $"Foreman Vance: \"I heard you screaming from the pier! Buy some pills from Barnaby, clean your gun, and get some rest.\" ({payBreakdown})",
                    _ => $"Foreman Vance: \"You came limping back with wild eyes! Take your medicine and get to bed—tomorrow is your final shift.\" ({payBreakdown})"
                };
            }
            else
            {
                turnInLine = day switch
                {
                    1 => $"Foreman Vance: \"One, two, three... five. Clean catch. Here's your pay: {payBreakdown}. The job is done—go home and get some rest.\"",
                    2 => $"Foreman Vance: \"Eight fish. Wait... what are you staring at? They're just mackerel—stop looking at the bucket like you've seen a corpse. {payBreakdown}. Go rest.\"",
                    3 => $"Foreman Vance: \"Ten fish, and you're still breathing. Heard gunshots off the water. Visit Barnaby for pills if your head's spinning. {payBreakdown}—you may now rest.\"",
                    _ => $"Foreman Vance: \"Twelve on the dot. Your hands are shaking. Spend every coin you have on gun upgrades, perks, and pills tomorrow morning. {payBreakdown}—go rest.\""
                };
            }
            DeadweightHUD.Instance?.ShowNotification(turnInLine, day == 3 ? 9.0f : 6.2f);
            return;
        }

        if (mgr.CurrentPhase == InsanityManager.DailyPhase.Night_ReadyToSleep)
        {
            DeadweightHUD.Instance?.ShowNotification("Foreman Vance: \"Your shift's already logged and paid. Head back to your cabin bed and get some sleep.\"", 3.5f);
            return;
        }

        if (mgr.IsLastDay && (mgr.IsBossCatchReady || mgr.CatchesToday >= mgr.TargetCatchesToday))
        {
            DeadweightHUD.Instance?.ShowNotification("Foreman Vance: \"Something huge is thrashing beneath the black water. Cast your line and face it.\"", 4.5f);
            return;
        }

        int remaining = Mathf.Max(0, mgr.TargetCatchesToday - mgr.CatchesToday);
        if (remaining <= 0)
        {
            DeadweightHUD.Instance?.ShowNotification("Foreman Vance: \"You've caught enough for today's shift—head home and rest when you're ready.\"", 4.0f);
            return;
        }
        DeadweightHUD.Instance?.ShowNotification($"Foreman Vance: \"Still short by {remaining} fish ({mgr.CatchesToday}/{mgr.TargetCatchesToday}). Bring back the rest before you clock out.\"", 3.8f);
    }

    private static void ShowBarnabyDialogue(int day)
    {
        string line = day switch
        {
            1 => "Barnaby: \"Quiet one, aren't you? Bring me whatever you pull out of Blackwater—bass, mackerel, trout, anything. Good work keeps an idle mind busy.\"",
            2 => "Barnaby: \"You look like you didn't sleep a wink. Pull up anything strange out there? Toss it in your cooler and I'll still pay coin for it.\"",
            3 => "Barnaby: \"You're looking pale around the edges, friend. I just stocked Sanity Pills and HP Pills under the counter alongside my rods and harbor perks.\"",
            4 => "Barnaby: \"People around the dock are uneasy—saying you've been locking yourself in your basement. Buy your pills and perks before sunset.\"",
            _ => "Barnaby: \"One more shift, right? Take every pill and perk you can afford. Don't look at what's hanging off your hook when the water turns black.\""
        };
        DeadweightHUD.Instance?.ShowNotification(line, day == 3 ? 8.2f : 5.2f);
    }

    private static void ShowRustyPeteDialogue(int day)
    {
        string line = day switch
        {
            1 => "Rusty Pete: \"New regular for Vance's quota, huh? Enjoy the calm water while it lasts. Blackwater's quiet now, but she never stays asleep for long.\"",
            2 => "Rusty Pete: \"Saw shadows circling the buoys before dawn. Bigger than sharks. Come back Day 3—I'll have your gun tuned and ready.\"",
            3 => "Rusty Pete: \"Things are waking up out there at sunset. Keep your rifle loaded—upgrade damage, reload, and clip size here.\"",
            4 => "Rusty Pete: \"Heard your shots ringing across the bay last night! Bring me spare coin to tune that barrel—whatever's hunting you is coming in packs tonight.\"",
            _ => "Rusty Pete: \"A blood-red morning like this means something deep wants to be pulled up. Don't run from it. Finish your quota and settle it tonight.\""
        };
        DeadweightHUD.Instance?.ShowNotification(line, day == 3 ? 8.2f : 5.2f);
    }

    private static void ShowSisterMaraDialogue(int day)
    {
        string line = day switch
        {
            1 => "Sister Mara: \"Blessings on your voyage, traveler. May the lighthouse beam watch over you—the deep water reflects what a man carries in his heart.\"",
            2 => "Sister Mara: \"The lighthouse beam barely cut through last night's mist. When the fog thickens, it isn't just weather—it's grief trying to blind you.\"",
            3 => "Sister Mara: \"Medicine only hides the guilt; it doesn't forgive you. Let me reinforce your boat's spotlight so you can see the truth beneath the surface.\"",
            4 => "Sister Mara: \"Can you hear it beneath the floorboards? People fear what they think you hide in your house... only you know what's really down there.\"",
            _ => "Sister Mara: \"Today the water will pull up the heaviest thing you've been carrying. Keep your light burning bright, keep your sanity above the waterline, and listen when she speaks.\""
        };
        DeadweightHUD.Instance?.ShowNotification(line, day == 3 ? 8.5f : 5.4f);
    }

    private static void ShowBoyOnPierDialogue(int day, float sanity, bool jumpscaredToday)
    {
        string line;
        if (jumpscaredToday)
        {
            line = "Boy on the Pier: \"Told you not to stay out when the water goes black... It almost got you.\"";
        }
        else if (day == 1)
        {
            line = "Boy on the Pier: \"You're the fisherman from the cabin by the shore. Don't drop your rod in the deep part—nobody ever goes down to get it.\"";
        }
        else if (day == 2)
        {
            line = "Boy on the Pier: \"The fish under the pier were whispering about you last night. They said you left the front door open.\"";
        }
        else if (day == 3)
        {
            line = sanity >= 50f
                ? "Boy on the Pier: \"Mister Pete gave you a loud boom-stick. Do you think you could have saved them if you had it back then?\""
                : "Boy on the Pier: \"Why are your hands red, mister? Everybody in town thinks you hid a body in the basement.\"";
        }
        else if (day == 4)
        {
            line = sanity >= 50f
                ? "Boy on the Pier: \"Barnaby eats his own candy pills all night long. He still cries in his sleep, though.\""
                : "Boy on the Pier: \"You were too late walking home, mister. You saw the house from far away and didn't run fast enough.\"";
        }
        else
        {
            line = sanity >= 50f
                ? "Boy on the Pier: \"Last day. Whatever's pulling on your line tonight... she's been waiting to talk to you.\""
                : "Boy on the Pier: \"She's waiting at the bottom, mister. Reel her in. See what you couldn't protect.\"";
        }
        DeadweightHUD.Instance?.ShowNotification(line, day == 3 ? 8.5f : 5.4f);
    }

    void OnTriggerEnter(Collider other)
    {
        if (IsPlayer(other) && playerColliders.Add(other) && playerColliders.Count == 1 && IsShopNpc)
        {
            nearbyShopNpcCount++;
        }
    }

    void OnTriggerExit(Collider other)
    {
        if (playerColliders.Remove(other) && playerColliders.Count == 0)
        {
            if (IsShopNpc)
            {
                nearbyShopNpcCount = Mathf.Max(0, nearbyShopNpcCount - 1);
            }
            DeadweightHUD.Instance?.HidePrompt();
        }
    }

    void OnDisable()
    {
        if (playerColliders.Count > 0)
        {
            if (IsShopNpc)
            {
                nearbyShopNpcCount = Mathf.Max(0, nearbyShopNpcCount - 1);
            }
            playerColliders.Clear();
        }
    }

    private static bool IsPlayer(Collider other)
    {
        return other.CompareTag("Player") || other.GetComponentInParent<BasicBehaviour>() != null;
    }
}
