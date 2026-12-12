using UnityEngine;

// Сам подключает эффекты при старте сцены: в Main.unity ничего добавлять не нужно.
public static class EffectsBootstrap
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Init()
    {
        var sim = Object.FindAnyObjectByType<SimulationManager>();
        if (sim == null) return;
        if (Object.FindAnyObjectByType<CinematicPost>() != null) return;

        var go = new GameObject("CinematicEffects");
        go.AddComponent<CinematicPost>();
        var atm = go.AddComponent<PlanetAtmospheres>();
        atm.sim = sim;
    }
}