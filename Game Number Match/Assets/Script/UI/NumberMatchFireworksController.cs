using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public class NumberMatchFireworksController : MonoBehaviour
{
    [Header("Tham chiếu")]
    public RectTransform spawnArea; // Để trống sẽ dùng RectTransform của object này
    public Sprite particleSprite;   // Để trống sẽ dùng sprite trắng mặc định của UI

    [Header("Burst")]
    public int bursts = 3;
    public int particlesPerBurst = 18;
    public Vector2 burstIntervalRange = new Vector2(0.12f, 0.25f);
    public Vector2 spawnXRange = new Vector2(-120f, 120f);
    public Vector2 spawnYRange = new Vector2(-20f, 40f);

    [Header("Particle")]
    public Vector2 sizeRange = new Vector2(6f, 14f);
    public Vector2 speedRange = new Vector2(120f, 320f);
    public Vector2 lifetimeRange = new Vector2(0.6f, 1.2f);
    public float gravity = -280f;
    public Vector2 startAlphaRange = new Vector2(0.8f, 1f);
    public Color[] colors = new Color[]
    {
        new Color(1f, 0.35f, 0.35f, 1f),
        new Color(1f, 0.85f, 0.2f, 1f),
        new Color(0.35f, 0.9f, 1f, 1f),
        new Color(0.55f, 1f, 0.45f, 1f),
        new Color(1f, 0.55f, 0.95f, 1f),
        new Color(1f, 1f, 1f, 1f)
    };

    [Header("Hành vi")]
    public bool playOnEnable = false;
    public bool clearOnStop = true;

    private readonly List<GameObject> spawned = new List<GameObject>();
    private Coroutine playRoutine;
    private static Sprite fallbackSprite;

    private void Awake()
    {
        if (spawnArea == null)
            spawnArea = transform as RectTransform;
    }

    private void OnEnable()
    {
        if (playOnEnable)
            Play();
    }

    private void OnDisable()
    {
        Stop();
    }

    public void Play()
    {
        Stop(false);
        if (!isActiveAndEnabled) return;
        playRoutine = StartCoroutine(PlayRoutine());
    }

    public void Stop()
    {
        Stop(clearOnStop);
    }

    public void Stop(bool clear)
    {
        if (playRoutine != null)
        {
            StopCoroutine(playRoutine);
            playRoutine = null;
        }

        if (clear)
            ClearSpawned();
    }

    public void ClearSpawned()
    {
        for (int i = spawned.Count - 1; i >= 0; i--)
        {
            if (spawned[i] != null)
                Destroy(spawned[i]);
        }
        spawned.Clear();
    }

    private IEnumerator PlayRoutine()
    {
        int burstCount = Mathf.Max(1, bursts);
        for (int b = 0; b < burstCount; b++)
        {
            SpawnBurst();
            if (b < burstCount - 1)
            {
                float delay = Random.Range(Mathf.Min(burstIntervalRange.x, burstIntervalRange.y), Mathf.Max(burstIntervalRange.x, burstIntervalRange.y));
                if (delay > 0f)
                    yield return new WaitForSecondsRealtime(delay);
            }
        }

        playRoutine = null;
    }

    private void SpawnBurst()
    {
        if (spawnArea == null)
            spawnArea = transform as RectTransform;
        if (spawnArea == null) return;

        Vector2 center = new Vector2(
            Random.Range(Mathf.Min(spawnXRange.x, spawnXRange.y), Mathf.Max(spawnXRange.x, spawnXRange.y)),
            Random.Range(Mathf.Min(spawnYRange.x, spawnYRange.y), Mathf.Max(spawnYRange.x, spawnYRange.y))
        );

        int count = Mathf.Max(1, particlesPerBurst);
        for (int i = 0; i < count; i++)
        {
            SpawnParticle(center);
        }
    }

    private void SpawnParticle(Vector2 center)
    {
        GameObject go = new GameObject("FireworkParticle", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(spawnArea, false);

        RectTransform rt = go.GetComponent<RectTransform>();
        float size = Random.Range(Mathf.Min(sizeRange.x, sizeRange.y), Mathf.Max(sizeRange.x, sizeRange.y));
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = new Vector2(size, size);
        rt.anchoredPosition = center;

        Image img = go.GetComponent<Image>();
        img.sprite = particleSprite != null ? particleSprite : GetFallbackSprite();
        img.raycastTarget = false;

        Color c = colors != null && colors.Length > 0 ? colors[Random.Range(0, colors.Length)] : Color.white;
        c.a = Random.Range(Mathf.Min(startAlphaRange.x, startAlphaRange.y), Mathf.Max(startAlphaRange.x, startAlphaRange.y));
        img.color = c;

        float angle = Random.Range(0f, 360f) * Mathf.Deg2Rad;
        float speed = Random.Range(Mathf.Min(speedRange.x, speedRange.y), Mathf.Max(speedRange.x, speedRange.y));
        Vector2 velocity = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * speed;
        float life = Random.Range(Mathf.Min(lifetimeRange.x, lifetimeRange.y), Mathf.Max(lifetimeRange.x, lifetimeRange.y));

        spawned.Add(go);
        StartCoroutine(ParticleRoutine(go, rt, img, velocity, life));
    }

    private IEnumerator ParticleRoutine(GameObject go, RectTransform rt, Image img, Vector2 velocity, float lifetime)
    {
        float t = 0f;
        float life = Mathf.Max(0.05f, lifetime);
        Vector2 pos = rt.anchoredPosition;
        Vector2 vel = velocity;
        Color baseColor = img.color;
        Vector3 baseScale = rt.localScale;

        while (t < life && go != null)
        {
            float dt = Time.unscaledDeltaTime;
            t += dt;
            vel.y += gravity * dt;
            pos += vel * dt;

            if (rt != null)
            {
                rt.anchoredPosition = pos;
                float p = Mathf.Clamp01(t / life);
                float scale = Mathf.Lerp(1f, 0.4f, p);
                rt.localScale = baseScale * scale;
            }

            if (img != null)
            {
                Color c = baseColor;
                c.a = baseColor.a * (1f - Mathf.Clamp01(t / life));
                img.color = c;
            }

            yield return null;
        }

        if (go != null)
        {
            spawned.Remove(go);
            Destroy(go);
        }
    }

    private static Sprite GetFallbackSprite()
    {
        if (fallbackSprite != null) return fallbackSprite;

        Texture2D tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        tex.SetPixels(new[] { Color.white, Color.white, Color.white, Color.white });
        tex.Apply();
        tex.filterMode = FilterMode.Bilinear;
        fallbackSprite = Sprite.Create(tex, new Rect(0, 0, 2, 2), new Vector2(0.5f, 0.5f), 100f);
        fallbackSprite.name = "FireworkFallbackSprite";
        return fallbackSprite;
    }
}
