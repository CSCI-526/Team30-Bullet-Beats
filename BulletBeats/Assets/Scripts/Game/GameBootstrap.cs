using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Adds the health, menu, score and analytics hook systems to every gameplay scene (any scene with a
/// <see cref="PlayerShooter"/>) when it loads, unless the scene already has them. This keeps them
/// out of the scene and prefab files, which are in Git LFS and can't be merged. Once someone adds
/// <see cref="PlayerHealth"/> / <see cref="GameFlow"/> to the scene by hand, this does nothing.
/// </summary>
static class GameBootstrap
{
    // The first scene is already loaded by AfterSceneLoad; later loads come through sceneLoaded.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Init()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
        SetUpScene();
    }

    static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (mode == LoadSceneMode.Single) SetUpScene();
    }

    static void SetUpScene()
    {
        PlayerShooter shooter = Object.FindFirstObjectByType<PlayerShooter>();
        if (shooter == null) return;

        if (Object.FindFirstObjectByType<PlayerHealth>() == null)
            shooter.gameObject.AddComponent<PlayerHealth>();
        PlayerHealth health = Object.FindFirstObjectByType<PlayerHealth>();
        // Shields before the HUD, so the HUD finds them in Awake.
        if (health.GetComponent<BasicShield>() == null)
            health.gameObject.AddComponent<BasicShield>();
        if (health.GetComponent<SlowMo>() == null)
            health.gameObject.AddComponent<SlowMo>();
        if (health.GetComponent<Bomb>() == null)
            health.gameObject.AddComponent<Bomb>();
        if (health.GetComponent<HealthHUD>() == null)
            health.gameObject.AddComponent<HealthHUD>();
        if (health.GetComponent<ShipDamageFlash>() == null)
            health.gameObject.AddComponent<ShipDamageFlash>();
        if (health.GetComponent<ShipThrusters>() == null)
            health.gameObject.AddComponent<ShipThrusters>();

        if (Object.FindFirstObjectByType<GameFlow>() == null)
            new GameObject("GameFlow", typeof(GameFlow), typeof(GameMenus));
        if (Object.FindFirstObjectByType<AnalyticsHooks>() == null)
            Object.FindFirstObjectByType<GameFlow>().gameObject.AddComponent<AnalyticsHooks>();
        if (Object.FindFirstObjectByType<ScoreKeeper>() == null)
            Object.FindFirstObjectByType<GameFlow>().gameObject.AddComponent<ScoreKeeper>();
        // No number clock in levels any more: the song progress bar shows the time.
        if (Object.FindFirstObjectByType<LevelIntroCard>() == null)
            Object.FindFirstObjectByType<GameFlow>().gameObject.AddComponent<LevelIntroCard>();
        if (Object.FindFirstObjectByType<PauseMenu>() == null)
            Object.FindFirstObjectByType<GameFlow>().gameObject.AddComponent<PauseMenu>();
        if (Object.FindFirstObjectByType<PowerUpBanners>() == null)
            Object.FindFirstObjectByType<GameFlow>().gameObject.AddComponent<PowerUpBanners>();
        if (Object.FindFirstObjectByType<CornerMute>() == null)
            new GameObject("CornerMute", typeof(CornerMute));
    }
}
