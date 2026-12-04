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
        "People come to Blackwater to disappear, or to outrun memories they can't bear to face.\nYou stay by the water because the quiet is the only thing that drowns out the silence back home.",
        "The rules of the harbor are simple. Walk the dock in the morning, speak to Foreman Vance to set sail at sunset, and bring back your daily quota before dark.",
        "The locals say the deep water plays tricks on a guilty mind—that if you stare into the black too long, the things you buried start floating back to the surface.",
        "Keep your eyes on your bobber. Keep your pills close. And whatever you pull up from the bottom...\ndon't let it break your mind before you make it back to shore."
    };

    private bool isPlaying;
    public bool IsPlaying => isPlaying;
    private bool skipRequested;
    private float skipHoldProgress;
    private UnityEngine.UI.Image skipCircleImage;
    private const float SkipHoldDuration = 0.8f;

    void Awake()
    {
        if (Instance != null && Instance != this && !Instance.gameObject.name.EndsWith("_PendingDestroy"))
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    public void ForceStopForDevPreview()
    {
        StopAllCoroutines();
        isPlaying = false;
        skipRequested = true;
        if (introRoot != null) introRoot.SetActive(false);
        Time.timeScale = 1f;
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
        skipRequested = false;
        skipHoldProgress = 0f;
        EnsureSkipCircle();
        if (skipCircleImage != null) skipCircleImage.fillAmount = 0f;

        introRoot.SetActive(true);
        Time.timeScale = 0f;

        for (int i = 0; i < introLines.Length; i++)
        {
            if (skipRequested) break;

            introText.text = introLines[i];
            yield return FadeText(0f, 1f, 0.55f);
            if (skipRequested) break;

            float hold = 2.6f;
            float elapsed = 0f;
            while (elapsed < hold)
            {
                UpdateSkipInput();
                if (skipRequested) break;

                if (Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.Return) || Input.GetMouseButtonDown(0))
                {
                    break;
                }
                elapsed += Time.unscaledDeltaTime;
                yield return null;
            }

            if (skipRequested) break;
            yield return FadeText(1f, 0f, 0.4f);
        }

        if (skipCircleImage != null) skipCircleImage.fillAmount = 0f;
        introRoot.SetActive(false);
        Time.timeScale = 1f;
        isPlaying = false;
        onComplete?.Invoke();
    }

    private void UpdateSkipInput()
    {
        if (Input.GetKey(KeyCode.E))
        {
            skipHoldProgress += Time.unscaledDeltaTime / SkipHoldDuration;
            if (skipHoldProgress >= 1f)
            {
                skipHoldProgress = 1f;
                skipRequested = true;
            }
        }
        else
        {
            skipHoldProgress = Mathf.Max(0f, skipHoldProgress - Time.unscaledDeltaTime * 2f);
        }

        if (skipCircleImage != null)
        {
            skipCircleImage.fillAmount = skipHoldProgress;
        }
    }

    private void EnsureSkipCircle()
    {
        if (skipCircleImage != null || introRoot == null) return;

        GameObject circleObj = new GameObject("SkipCircle", typeof(RectTransform), typeof(UnityEngine.UI.Image));
        circleObj.transform.SetParent(introRoot.transform, false);
        var rect = circleObj.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.5f, 0.06f);
        rect.anchorMax = new Vector2(0.5f, 0.06f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = new Vector2(36f, 36f);

        skipCircleImage = circleObj.GetComponent<UnityEngine.UI.Image>();
        skipCircleImage.type = UnityEngine.UI.Image.Type.Filled;
        skipCircleImage.fillMethod = UnityEngine.UI.Image.FillMethod.Radial360;
        skipCircleImage.fillOrigin = (int)UnityEngine.UI.Image.Origin360.Top;
        skipCircleImage.fillAmount = 0f;
        skipCircleImage.color = new Color(1f, 1f, 1f, 0.75f);
    }

    private IEnumerator FadeText(float from, float to, float duration)
    {
        if (textCanvasGroup == null) yield break;
        float t = 0f;
        while (t < duration)
        {
            UpdateSkipInput();
            if (skipRequested) yield break;
            t += Time.unscaledDeltaTime;
            textCanvasGroup.alpha = Mathf.Lerp(from, to, Mathf.Clamp01(t / duration));
            yield return null;
        }
        textCanvasGroup.alpha = to;
    }
}
