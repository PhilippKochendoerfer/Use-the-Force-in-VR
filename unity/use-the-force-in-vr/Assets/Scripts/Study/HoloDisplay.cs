using TMPro;
using UnityEngine;

public class HoloDisplay : MonoBehaviour
{
    public static HoloDisplay Instance { get; private set; }

    [SerializeField] private TMP_Text _label;

    void Awake()
    {
        Instance = this;
        gameObject.SetActive(false);
    }

    public static void Show(string text)
    {
        if (Instance == null) return;
        Instance._label.text = text;
        Instance.gameObject.SetActive(true);
    }

    public static void Hide()
    {
        if (Instance == null) return;
        Instance.gameObject.SetActive(false);
    }
}
