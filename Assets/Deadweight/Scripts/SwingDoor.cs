using UnityEngine;

[RequireComponent(typeof(Collider))]
public class SwingDoor : MonoBehaviour
{
    [Header("Door Settings")]
    public string doorLabel = "Door";
    public Transform doorPivot;
    public Vector3 openLocalEulerAngles = new Vector3(0f, 90f, 0f);
    public float swingSpeed = 5f;
    public bool startOpen = false;

    private bool isOpen;
    private bool playerInRange;
    private Quaternion closedRotation;
    private Quaternion openRotation;

    void Reset()
    {
        Collider col = GetComponent<Collider>();
        if (col != null) col.isTrigger = true;
    }

    void Start()
    {
        if (doorPivot == null) doorPivot = transform;
        closedRotation = doorPivot.localRotation;
        openRotation = closedRotation * Quaternion.Euler(openLocalEulerAngles);
        isOpen = startOpen;
        if (isOpen) doorPivot.localRotation = openRotation;
    }

    void Update()
    {
        if (doorPivot != null)
        {
            Quaternion target = isOpen ? openRotation : closedRotation;
            doorPivot.localRotation = Quaternion.Slerp(doorPivot.localRotation, target, Time.deltaTime * swingSpeed);
        }

        if (!playerInRange || Time.timeScale == 0f) return;

        DeadweightHUD.Instance?.ShowPrompt(isOpen ? $"Press [E] to Close {doorLabel}" : $"Press [E] to Open {doorLabel}");
        if (Input.GetKeyDown(KeyCode.E))
        {
            isOpen = !isOpen;
        }
    }

    void OnTriggerEnter(Collider other)
    {
        if (other.CompareTag("Player") || other.GetComponentInParent<BasicBehaviour>() != null)
        {
            playerInRange = true;
        }
    }

    void OnTriggerExit(Collider other)
    {
        if (other.CompareTag("Player") || other.GetComponentInParent<BasicBehaviour>() != null)
        {
            playerInRange = false;
            DeadweightHUD.Instance?.HidePrompt();
        }
    }
}
