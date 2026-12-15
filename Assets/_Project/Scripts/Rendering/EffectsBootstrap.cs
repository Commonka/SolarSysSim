using UnityEngine;
using UnityEngine.SceneManagement;

// Сам подключает эффекты при старте сцены: в Main.unity ничего добавлять не нужно.
public static class EffectsBootstrap
{
    // AfterSceneLoad срабатывает только при запуске игры. После сброса (F5 / LoadScene) сцена пересоздаётся,
    // поэтому слушаем sceneLoaded и ставим эффекты заново, иначе половина переключателей пропадает.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Hook()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
        Init();
    }

    static void OnSceneLoaded(Scene scene, LoadSceneMode mode) { Init(); }

    static void Init()
    {
        var sim = Object.FindAnyObjectByType<SimulationManager>();
        if (sim == null) return;                                         // не наша сцена

        GameObject go;
        var post = Object.FindAnyObjectByType<CinematicPost>();
        if (post != null) go = post.gameObject;                          // уже поставлено руками
        else
        {
            go = new GameObject("CinematicEffects");
            go.AddComponent<CinematicPost>();
            var atm = go.AddComponent<PlanetAtmospheres>();
            atm.sim = sim;
        }

        if (Object.FindAnyObjectByType<AtmosphereLoss>() == null)
        {
            var al = go.AddComponent<AtmosphereLoss>();
            al.sim = sim;
        }

        if (Object.FindAnyObjectByType<GravityGrid>() == null) go.AddComponent<GravityGrid>().sim = sim;
        if (Object.FindAnyObjectByType<BodyHand>() == null) go.AddComponent<BodyHand>().sim = sim;
        if (Object.FindAnyObjectByType<StellarEvolution>() == null) go.AddComponent<StellarEvolution>().sim = sim;

        if (Object.FindAnyObjectByType<EclipseSystem>() == null) go.AddComponent<EclipseSystem>().sim = sim;
        if (Object.FindAnyObjectByType<MarsWeather>() == null) go.AddComponent<MarsWeather>().sim = sim;
        if (Object.FindAnyObjectByType<AtmosphericMeteors>() == null) go.AddComponent<AtmosphericMeteors>().sim = sim;

        if (Object.FindAnyObjectByType<PlanetThermal>() == null)
        {
            var th = go.AddComponent<PlanetThermal>();
            th.sim = sim;
        }
    }
}