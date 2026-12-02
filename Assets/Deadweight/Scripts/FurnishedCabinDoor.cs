using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 3rd-person friendly door interaction for FurnishedCabin animated doors
/// (PFB_DoorDouble, PFB_DoorSingle_Open). Replaces MoveObjectController's
/// FPS raycast/Fire1 logic with a proximity trigger + [E] key + DeadweightHUD prompt.
/// </summary>
[RequireComponent(typeof(Collider))]
public class FurnishedCabinDoor : MonoBehaviour
{
    public string doorLabel = "Cabin Door";
    public Animator doorAnimator;

    private readonly List<string> openBoolParams = new List<string>();
    private bool isOpen;
    private bool playerInRange;

    void Reset()
    {
        Collider col = GetComponent<Collider>();
        if (col != null) col.isTrigger = true;
    }

    void Awake()
    {
        if (doorAnimator == null)
        {
            doorAnimator = GetComponentInParent<Animator>() ?? GetComponentInChildren<Animator>();
        }

        DiscoverBoolParameters();
    }

    private void DiscoverBoolParameters()
    {
        openBoolParams.Clear();
        if (doorAnimator == null || doorAnimator.runtimeAnimatorController == null) return;

        foreach (AnimatorControllerParameter p in doorAnimator.parameters)
        {
            if (p.type == AnimatorControllerParameterType.Bool &&
                p.name.StartsWith("isOpen_Obj_"))
            {
                openBoolParams.Add(p.name);
            }
        }

        // Fallback to standard FurnishedCabin parameter name
        if (openBoolParams.Count == 0)
        {
            openBoolParams.Add("isOpen_Obj_1");
        }
    }

    void Update()
    {
        if (!playerInRange || Time.timeScale == 0f) return;

        DeadweightHUD.Instance?.ShowPrompt(
            isOpen ? $"Press [E] to Close {doorLabel}" : $"Press [E] to Open {doorLabel}");

        if (Input.GetKeyDown(KeyCode.E))
        {
            ToggleDoor();
        }
    }

    public void ToggleDoor()
    {
        isOpen = !isOpen;
        if (doorAnimator == null) return;

        if (!doorAnimator.enabled) doorAnimator.enabled = true;
        if (openBoolParams.Count == 0) DiscoverBoolParameters();

        foreach (string param in openBoolParams)
        {
            doorAnimator.SetBool(param, isOpen);
        }
    }

    void OnTriggerEnter(Collider other)
    {
        if (IsPlayer(other))
        {
            playerInRange = true;
        }
    }

    void OnTriggerExit(Collider other)
    {
        if (IsPlayer(other))
        {
            playerInRange = false;
            DeadweightHUD.Instance?.HidePrompt();
        }
    }

    private static bool IsPlayer(Collider other)
    {
        return other.CompareTag("Player") || other.GetComponentInParent<BasicBehaviour>() != null;
    }
}
