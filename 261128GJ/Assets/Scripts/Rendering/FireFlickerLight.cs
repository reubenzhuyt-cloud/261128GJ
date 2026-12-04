using UnityEngine;

namespace ExpeditionAnew.Rendering
{
    // 用噪声把点光源亮度在 min/max 之间抖动，模拟火光。
    // 直接挂在带 Light 组件的物体上即可（同物体自动取 Light，也可 Inspector 指定）。
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Light))]
    public sealed class FireFlickerLight : MonoBehaviour
    {
        [SerializeField, Range(0f, 80f)] private float minIntensity = 80f;
        [SerializeField, Range(80f, 120f)] private float maxIntensity = 120f;
        [SerializeField, Min(0.01f)] private float speed = 6f;
        [SerializeField] private bool affectRange = true;
        [SerializeField, Range(0f, 1f)] private float rangeJitter = 0.08f;

        private Light _light;
        private float _baseIntensity;
        private float _baseRange;
        private float _seed;

        private void Awake()
        {
            _light = GetComponent<Light>();
            _baseIntensity = _light.intensity;
            _baseRange = _light.range;
            _seed = Random.value * 100f;
        }

        private void OnEnable()
        {
            if (_light == null) _light = GetComponent<Light>();
            if (_baseIntensity <= 0f)
            {
                _baseIntensity = _light.intensity;
                _baseRange = _light.range;
            }
        }

        private void OnValidate()
        {
            if (minIntensity > maxIntensity) minIntensity = maxIntensity;
        }

        private void Update()
        {
            if (_light == null) return;

            float t = Time.time * speed + _seed;
            // 两个不同频率的 Perlin 叠起来，避免规律感
            float n = Mathf.PerlinNoise(t, 0.13f) * 0.65f + Mathf.PerlinNoise(t * 2.7f, 7.31f) * 0.35f;
            _light.intensity = Mathf.Lerp(minIntensity, maxIntensity, n);

            if (affectRange)
            {
                _light.range = _baseRange * (1f + (n - 0.5f) * 2f * rangeJitter);
            }
        }
    }
}