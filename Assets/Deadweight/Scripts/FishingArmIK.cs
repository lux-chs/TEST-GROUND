using UnityEngine;

[RequireComponent(typeof(Animator))]
public class FishingArmIK : MonoBehaviour
{
    [Header("IK Settings")]
    [SerializeField] private float blendSpeed = 8f;
    [SerializeField] private Vector3 rightHandLocalPos = new Vector3(0.14f, 1.04f, 0.34f);
    [SerializeField] private Vector3 rightHandLocalEuler = new Vector3(-25f, 0f, 0f);
    [SerializeField] private Vector3 leftHandLocalPos = new Vector3(0.08f, 1.15f, 0.50f);
    [SerializeField] private Vector3 leftHandLocalEuler = new Vector3(-25f, 15f, 0f);
    [SerializeField] private Vector3 rightElbowHintLocalPos = new Vector3(0.42f, 0.88f, 0.08f);
    [SerializeField] private Vector3 leftElbowHintLocalPos = new Vector3(-0.32f, 0.92f, 0.18f);

    private Animator animator;
    private HotbarManager hotbarManager;
    private FishingController fishingController;
    private int upperBodyLayerIndex = -1;
    private float ikWeight;
    private float castBlend;

    private void Awake()
    {
        animator = GetComponent<Animator>();
        hotbarManager = FindAnyObjectByType<HotbarManager>();
        fishingController = GetComponent<FishingController>() ?? FindAnyObjectByType<FishingController>();
        if (animator != null)
        {
            upperBodyLayerIndex = animator.GetLayerIndex("UpperBody");
        }
    }

    private void Update()
    {
        if (animator != null && upperBodyLayerIndex < 0 && animator.runtimeAnimatorController != null)
        {
            upperBodyLayerIndex = animator.GetLayerIndex("UpperBody");
        }

        // Only use procedural arm IK as a fallback when no UpperBody fishing animation layer is present.
        bool hasFishingAnimationLayer = upperBodyLayerIndex >= 0;
        bool shouldApplyIK = !hasFishingAnimationLayer &&
                             hotbarManager != null &&
                             hotbarManager.HasItemTypeEquipped(ItemType.FishingRod) &&
                             !hotbarManager.IsPlayerSprinting;

        float targetWeight = shouldApplyIK ? 1f : 0f;
        ikWeight = Mathf.MoveTowards(ikWeight, targetWeight, blendSpeed * Time.deltaTime);

        bool isCasting = fishingController != null && fishingController.CurrentState == FishingController.FishingState.Casting;
        castBlend = Mathf.MoveTowards(castBlend, isCasting ? 1f : 0f, blendSpeed * 1.5f * Time.deltaTime);
    }

    private void OnAnimatorIK(int layerIndex)
    {
        if (animator == null || ikWeight <= 0.001f) return;

        Vector3 castOffset = new Vector3(0f, 0.12f, 0.18f) * castBlend;
        Quaternion castRot = Quaternion.Euler(25f * castBlend, 0f, 0f);

        // Right hand holds the rod grip
        animator.SetIKPositionWeight(AvatarIKGoal.RightHand, ikWeight);
        animator.SetIKRotationWeight(AvatarIKGoal.RightHand, ikWeight);
        animator.SetIKPosition(AvatarIKGoal.RightHand, transform.TransformPoint(rightHandLocalPos + castOffset));
        animator.SetIKRotation(AvatarIKGoal.RightHand, transform.rotation * Quaternion.Euler(rightHandLocalEuler) * castRot);

        // Left hand supports the rod further forward
        animator.SetIKPositionWeight(AvatarIKGoal.LeftHand, ikWeight);
        animator.SetIKRotationWeight(AvatarIKGoal.LeftHand, ikWeight);
        animator.SetIKPosition(AvatarIKGoal.LeftHand, transform.TransformPoint(leftHandLocalPos + castOffset));
        animator.SetIKRotation(AvatarIKGoal.LeftHand, transform.rotation * Quaternion.Euler(leftHandLocalEuler) * castRot);

        // Elbow hints keep arms from twisting inward
        animator.SetIKHintPositionWeight(AvatarIKHint.RightElbow, ikWeight);
        animator.SetIKHintPosition(AvatarIKHint.RightElbow, transform.TransformPoint(rightElbowHintLocalPos));

        animator.SetIKHintPositionWeight(AvatarIKHint.LeftElbow, ikWeight);
        animator.SetIKHintPosition(AvatarIKHint.LeftElbow, transform.TransformPoint(leftElbowHintLocalPos));
    }
}
