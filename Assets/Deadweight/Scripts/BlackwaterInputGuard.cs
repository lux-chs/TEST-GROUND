using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Central input-focus & single-frame action-consumption guard so keybindings
/// (Escape, Interact [E], Pickup [F], UI hotkeys) never clash or double-fire
/// on the same frame across scripts.
/// </summary>
public static class BlackwaterInputGuard
{
    private static int escapeConsumedFrame = -1;
    private static int interactConsumedFrame = -1;
    private static int pickupConsumedFrame = -1;

    /// <summary>True whenever the developer Free Cam owns the main camera (flying or parked).</summary>
    public static bool IsDevFreeCamActive { get; set; }

    /// <summary>True when developer Free Cam is actively consuming WASD/EQ/mouse flight input.</summary>
    public static bool IsDevFreeCamFlying { get; set; }

    /// <summary>True during the Genshin-style Morning-to-Sunset sky pan or other scripted camera transitions.</summary>
    public static bool IsCameraTransitionActive { get; set; }

    /// <summary>When true, DeadweightHUD keeps the Boss Health Bar visible even while camera transitions/letterbox are active.</summary>
    public static bool KeepBossBarVisibleDuringTransition { get; set; }

    /// <summary>True whenever ANY cinematic cutscene, flashback, camera transition, or bed sequence is playing.</summary>
    public static bool IsCutsceneActive
    {
        get
        {
            if (IsCameraTransitionActive) return true;
            if (BlackwaterIntroUI.Instance != null && BlackwaterIntroUI.Instance.IsPlaying) return true;
            if (CutsceneDialogueManager.Instance != null && CutsceneDialogueManager.Instance.IsPlayingCutscene) return true;
            if (GraveEpilogueCutscene.Instance != null && GraveEpilogueCutscene.Instance.IsPlaying) return true;
            if (LeviathanAmbushCutscene.Instance != null && LeviathanAmbushCutscene.Instance.IsPlaying) return true;
            if (ItemUnlockCutscene.Instance != null && ItemUnlockCutscene.Instance.IsPlaying) return true;
            if (BasementDoor.IsAnyCutscenePlaying) return true;
            if (InsanityManager.Instance != null && InsanityManager.Instance.IsBedSequenceActive) return true;
            return false;
        }
    }

    public static bool IsTypingInInputField
    {
        get
        {
            EventSystem es = EventSystem.current;
            if (es == null || es.currentSelectedGameObject == null) return false;
            TMP_InputField tmp = es.currentSelectedGameObject.GetComponent<TMP_InputField>();
            if (tmp != null && tmp.isFocused) return true;
            InputField legacy = es.currentSelectedGameObject.GetComponent<InputField>();
            if (legacy != null && legacy.isFocused) return true;
            return false;
        }
    }

    public static bool IsUiBlockingGameplay
    {
        get
        {
            if (IsTypingInInputField) return true;
            if (IsDevFreeCamFlying) return true;
            if (IsCutsceneActive) return true;
            if (Time.timeScale == 0f) return true;
            if (DeadweightMenuLobby.Instance != null && (DeadweightMenuLobby.Instance.IsAnyPanelOpen || DeadweightMenuLobby.Instance.IsDevPasswordPromptOpen)) return true;
            if (DeadweightInventoryUI.Instance != null && DeadweightInventoryUI.Instance.IsOpen) return true;
            if (PlayerInventoryUI.Instance != null && PlayerInventoryUI.Instance.IsOpen) return true;
            if (FishBoxUI.Instance != null && FishBoxUI.Instance.IsOpen) return true;
            if (DeadweightAchievementUI.Instance != null && DeadweightAchievementUI.Instance.IsOpen) return true;
            if (GameFlowManager.Instance != null && !GameFlowManager.Instance.IsGameplayActive) return true;
            return false;
        }
    }

    public static bool WasEscapeConsumedThisFrame => escapeConsumedFrame == Time.frameCount;
    public static bool WasInteractConsumedThisFrame => interactConsumedFrame == Time.frameCount;
    public static bool WasPickupConsumedThisFrame => pickupConsumedFrame == Time.frameCount;

    public static void ConsumeEscape()
    {
        escapeConsumedFrame = Time.frameCount;
    }

    public static bool TryConsumeEscape()
    {
        if (WasEscapeConsumedThisFrame) return false;
        escapeConsumedFrame = Time.frameCount;
        return true;
    }

    public static bool TryConsumeInteract()
    {
        if (WasInteractConsumedThisFrame) return false;
        interactConsumedFrame = Time.frameCount;
        return true;
    }

    public static bool TryConsumePickup()
    {
        if (WasPickupConsumedThisFrame) return false;
        pickupConsumedFrame = Time.frameCount;
        return true;
    }
}
