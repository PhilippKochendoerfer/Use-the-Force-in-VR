using UnityEngine;

public class TargetZone : MonoBehaviour
{
    [SerializeField] private Material defaultMaterial;
    [SerializeField] private Material activeMaterial;
    [SerializeField] private Material successMaterial;
    [SerializeField] private Material failMaterial;
    private Renderer _renderer;

    void Awake() => _renderer = GetComponent<Renderer>();

    public void ShowDefault() => _renderer.material = defaultMaterial;
    public void ShowActive()  => _renderer.material = activeMaterial;
    public void ShowSuccess() => _renderer.material = successMaterial;
    public void ShowFail()    => _renderer.material = failMaterial;
}
