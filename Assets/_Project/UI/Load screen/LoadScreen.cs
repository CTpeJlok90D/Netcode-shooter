using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class LoadScreen : MonoBehaviour
{
    [SerializeField] private TMP_Text _caption;
    [SerializeField] private GameObject _progressBar;
    [SerializeField] private Image _progressFill;

    public void SetText(string text)
    {
        if (_caption != null)
        {
            _caption.text = text ?? string.Empty;
        }
    }

    public void SetProgressBarVisible(bool visible)
    {
        if (_progressBar != null)
        {
            _progressBar.SetActive(visible);
        }
    }

    // Accepts normalized progress; values outside 0-1 are clamped.
    public void SetProgress(float progress)
    {
        if (_progressFill != null)
        {
            _progressFill.fillAmount = float.IsNaN(progress) ? 0f : Mathf.Clamp01(progress);
        }
    }
}
