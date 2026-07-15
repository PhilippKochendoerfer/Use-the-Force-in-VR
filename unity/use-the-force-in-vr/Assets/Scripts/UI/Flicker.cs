using UnityEngine;

public class Flicker : MonoBehaviour
{
    [SerializeField] private float baseAlpha = 1f;
    [SerializeField] private float sinAmplitude = 0.08f;
    [SerializeField] private float sinFrequency = 1.2f;
    [SerializeField] private float noiseAmplitude = 0.05f;
    [SerializeField] private float noiseSpeed = 3f;

    private CanvasGroup _group;
    private float _noiseOffset;

    void Start()
    {
        _group = GetComponent<CanvasGroup>();
        if (_group == null) _group = gameObject.AddComponent<CanvasGroup>();
        _noiseOffset = Random.Range(0f, 100f);
    }

    void Update()
    {
        float sin   = Mathf.Sin(Time.time * sinFrequency * Mathf.PI * 2f) * sinAmplitude;
        float noise = (Mathf.PerlinNoise(_noiseOffset + Time.time * noiseSpeed, 0f) - 0.5f) * noiseAmplitude * 2f;
        _group.alpha = Mathf.Clamp01(baseAlpha + sin + noise);
    }
}
