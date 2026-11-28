using System;
using System.Collections.Generic;
using UnityEngine;

public class CutsceneDialogueManager : MonoBehaviour
{
    [Serializable]
    public class DialogueLine
    {
        public string speaker;
        [TextArea(2, 4)]
        public string line;
    }

    public static CutsceneDialogueManager Instance { get; private set; }

    [Header("Revelation Cutscene Lines")]
    public List<DialogueLine> truthDialogueLines = new List<DialogueLine>
    {
        new DialogueLine { speaker = "His Wife", line = "Stop shaking, my love... Look at me. It isn't a monster standing in front of you." },
        new DialogueLine { speaker = "Fisherman", line = "No... the blood in the water, the hands, the basement... I thought I had done something unforgivable." },
        new DialogueLine { speaker = "His Wife", line = "You didn't hurt us. Remember that night—when the robbers broke into our home while you were still on the road." },
        new DialogueLine { speaker = "His Wife", line = "I fought back to shield our children... I did everything I could, but they showed no mercy. They shot us." },
        new DialogueLine { speaker = "Fisherman", line = "I remember walking home... Seeing the house from afar and feeling something was wrong. Then I saw the front door standing open..." },
        new DialogueLine { speaker = "Fisherman", line = "I ran inside and froze. I was too late to save you... Too late to save our kids." },
        new DialogueLine { speaker = "His Wife", line = "Your mind couldn't bear the guilt of arriving too late. Every day you fished alone, that guilt twisted into nightmares." },
        new DialogueLine { speaker = "His Wife", line = "There is no body hidden under the basement. Only the things we left behind—our photos, the children's toys, my coat—everything you locked away to hold onto us." },
        new DialogueLine { speaker = "His Wife", line = "Let go of the blame, and come say goodbye properly. Go to the basement, and bring us flowers." }
    };

    private BossEnemy activeBoss;
    private int lineIndex;
    private bool isPlayingCutscene;

    public bool IsPlayingCutscene => isPlayingCutscene;

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
    }

    void Update()
    {
        if (!isPlayingCutscene) return;

        if (Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.E) || Input.GetKeyDown(KeyCode.Return) || Input.GetMouseButtonDown(0))
        {
            AdvanceLine();
        }
    }

    public void StartTruthCutscene(BossEnemy boss)
    {
        if (isPlayingCutscene) return;
        activeBoss = boss;
        lineIndex = 0;
        isPlayingCutscene = true;

        Time.timeScale = 0f;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        ShowCurrentLine();
    }

    public void AdvanceLine()
    {
        if (!isPlayingCutscene) return;
        lineIndex++;

        if (lineIndex >= truthDialogueLines.Count)
        {
            EndCutscene();
        }
        else
        {
            ShowCurrentLine();
        }
    }

    private void ShowCurrentLine()
    {
        if (lineIndex < 0 || lineIndex >= truthDialogueLines.Count) return;
        DialogueLine current = truthDialogueLines[lineIndex];
        DeadweightHUD.Instance?.ShowDialogue(current.speaker, current.line, lineIndex + 1, truthDialogueLines.Count);
    }

    private void EndCutscene()
    {
        isPlayingCutscene = false;
        DeadweightHUD.Instance?.HideDialogue();

        Time.timeScale = 1f;
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;

        if (InsanityManager.Instance != null)
        {
            InsanityManager.Instance.CompleteTruthCutscene(activeBoss);
        }
        else if (activeBoss != null)
        {
            activeBoss.VanishAfterCutscene();
        }

        activeBoss = null;
    }
}
