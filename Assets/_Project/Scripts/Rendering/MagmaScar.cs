using UnityEngine;

// Остаточный шрам на планете: магма остывает за несколько симулированных суток, обугленная корка остаётся.
public class MagmaScar : MonoBehaviour
{
    SimulationManager sim;
    Material mat;
    double t0;

    public void Init(SimulationManager s, Material m)
    {
        sim = s; mat = m; t0 = s.SimTime;
        mat.SetFloat("_Scar", 1f);
        mat.SetFloat("_Char", 1f);
        mat.SetFloat("_Contact", 0f);
    }

    void Update()
    {
        if (sim == null || mat == null) return;
        float days = (float)((sim.SimTime - t0) / 86400.0);
        mat.SetFloat("_Scar", Mathf.Exp(-days / 3f));
    }

    void OnDestroy() { if (mat != null) Destroy(mat); }
}