using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class BlackwaterIntroUI : MonoBehaviour
{
    public static BlackwaterIntroUI Instance { get; private set; }

    public GameObject introRoot;
    public TextMeshProUGUI introText;
    public CanvasGroup textCanvasGroup;

    private readonly string[] introLines =
    {
        "Day 1.",
        "People come to Blackwater for two things: to disappear, or to pay off debts they can't outrun.\nYou came for the latter.",
        "The rules of the harbor are simple. Cast your line before dusk. Catch whatever bites. Bring it back before the dark settles in.",
        "The locals say the deep water plays tricks on your mind—that if you stare into the black too long, the sea starts staring back.",
        "Keep your eyes on your bobber. Keep your pills close. And whatever you pull up from the bottom...\ndon't let it break your mind before you make it back to shore."
    };

    private bool isPlaying;

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
    }

    public void PlayIntroSequence(System.Action onComplete = null)
    {
        if (isPlaying || introRoot == null || introText == null)
        {
            onComplete?.Invoke();
            return;
        }
        StartCoroutine(IntroRoutine(onComplete));
    }

    private IEnumerator IntroRoutine(System.Action onComplete)
    {
        isPlaying = true;
        introRoot.SetActive(true);
        Time.timeScale = 0f;

        for (int i = 0; i < introLines.Length; i++)
        {
            introText.text = introLines[i];
            yield return FadeText(0f, 1f, 0.55f);

            float hold = 2.6f;
            float elapsed = 0f;
            while (elapsed < hold)
            {
                if (Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.Return) || Input.GetMouseButtonDown(0))
                {
                    break;
                }
                elapsed += Time.unscaledDeltaTime;
                yield return null;
            }

            yield return FadeText(1f, 0f, 0.4f);
        }

        introRoot.SetActive(false);
        Time.timeScale = 1f;
        isPlaying = false;
        onComplete?.Invoke();
    }

    private IEnumerator FadeText(float from, float to, float duration)
    {
        if (textCanvasGroup == null) yield break;
        float t = 0f;
        while (t < duration)
        {
            t += Time.unscaledDeltaTime;
            textCanvasGroup.alpha = Mathf.Lerp(from, to, Mathf.Clamp01(t / duration));
            yield return null;
        }
        textCanvasGroup.alpha = to;
    }
}
